import SwiftUI
import AppKit
import QuarkBoxCore

public enum AppTab: String, CaseIterable {
    case home = "精选"
    case library = "片库"
    case settings = "设置"
}

public struct PlaybackSession: Equatable {
    public var item: MediaItem
    public var file: MediaFile
}

public struct ContinueWatchingEntry: Identifiable {
    public var id: String { item.id }
    public let item: MediaItem
    public let file: MediaFile
    public let progress: FileProgress
}

@MainActor
public final class AppState: ObservableObject {
    public let store: AppStore
    public let quark: QuarkClient
    public let net115: Netdisk115Client
    public let metaService: MetadataService
    public let scanner: LibraryScanner

    @Published public var isLoggedIn: Bool = false
    @Published public var quarkLoggedIn: Bool = false
    @Published public var net115LoggedIn: Bool = false
    @Published public var checkingAuth: Bool = true
    @Published public var user: QuarkUser?
    @Published public var member: QuarkMember?
    @Published public var user115: QuarkUser?
    @Published public var member115: QuarkMember?
    @Published public var scanRoots: [ScanRoot] = []
    @Published public var autoMatch: Bool = true
    @Published public var preferOriginalStream: Bool = false
    @Published public var autoCloudSync: Bool = true

    @Published public var items: [MediaItem] = []
    @Published public var progressMap: [String: ItemProgress] = [:]

    @Published public var activeTab: AppTab = .home
    @Published public var selectedItem: MediaItem?
    @Published public var playingSession: PlaybackSession?

    @Published public var scanProgress: ScanProgress = ScanProgress()
    @Published public var toastMessage: String = ""
    @Published public var showSearch: Bool = false
    @Published public var showFolderPicker: Bool = false
    @Published public var folderPickerProvider: String = "quark"
    @Published public var showCookieSheet: Bool = false
    @Published public var cookieSheetProvider: String = "quark"
    @Published public var show115QrSheet: Bool = false
    @Published public var rematchTarget: MediaItem?
    @Published public var checkingUpdate: Bool = false
    @Published public var availableUpdate: AppUpdateInfo?
    @Published public var latestDetectedUpdate: AppUpdateInfo?

    private var scanTask: Task<Void, Never>?
    private var scanGeneration: UInt64 = 0
    private var toastTask: Task<Void, Never>?
    private var lastAutoUpdateCheck: Date = .distantPast
    private var autoPromptedVersion: String = ""

    public init() {
        let s = AppStore()
        let q = QuarkClient(store: s)
        let n115 = Netdisk115Client(store: s)
        let m = MetadataService(store: s)
        let sc = LibraryScanner(store: s, quark: q, net115: n115, meta: m)
        self.store = s
        self.quark = q
        self.net115 = n115
        self.metaService = m
        self.scanner = sc

        self.user = s.config.user
        self.member = s.config.member
        self.user115 = s.config.user115
        self.member115 = s.config.member115
        self.scanRoots = s.config.scanRoots
        self.autoMatch = s.config.autoMatch
        self.preferOriginalStream = s.config.preferOriginalStream
        self.autoCloudSync = s.config.autoCloudSync
        self.items = s.library
        self.progressMap = s.progress
        self.quarkLoggedIn = q.hasCookie
        self.net115LoggedIn = n115.hasAuth
        self.isLoggedIn = q.hasCookie || n115.hasAuth
    }

    public func bootstrap() async {
        checkingAuth = true
        if quark.hasCookie {
            quarkLoggedIn = true
            do {
                let (u, m) = try await quark.validateAndSave()
                user = u
                member = m
            } catch QuarkError.authExpired(let msg) {
                quarkLoggedIn = false
                showToast(msg)
            } catch {
                // Keep cached session when offline
            }
        } else {
            quarkLoggedIn = false
        }

        if net115.hasAuth {
            net115LoggedIn = true
            do {
                let (u115, m115) = try await net115.validateAndSave()
                user115 = u115
                member115 = m115
            } catch Netdisk115Error.authExpired(let msg) {
                net115LoggedIn = false
                showToast(msg)
            } catch {
                // Keep cached session when offline
            }
        } else {
            net115LoggedIn = false
        }

        isLoggedIn = quarkLoggedIn || net115LoggedIn
        checkingAuth = false
        if quarkLoggedIn && store.config.autoCloudSync {
            if let res = await LibrarySyncService.pullFromQuarkCloud(store: store, quark: quark),
               res.mergedItems > 0 || res.mergedProgress > 0 {
                items = store.library
                progressMap = store.progress
                scanRoots = store.config.scanRoots
                refreshSelectedItem()
                showToast("已自动同步夸克云端片库（\(res.mergedItems) 部影视 / \(res.mergedProgress) 条进度）")
            }
        }
        if isLoggedIn && autoMatch && !items.isEmpty {
            let hasMissing = items.contains { !$0.manualLocked && ($0.meta == nil || store.resolveLocalCoverPath(for: $0) == nil) }
            if hasMissing {
                enrichUnmatched()
            }
        }
        Task { [weak self] in
            try? await Task.sleep(nanoseconds: 2_200_000_000)
            await MainActor.run {
                self?.checkForUpdate(silent: true)
            }
        }
    }

    public func onLoginSuccess(provider: String = "quark") {
        user = store.config.user
        member = store.config.member
        user115 = store.config.user115
        member115 = store.config.member115
        scanRoots = store.config.scanRoots
        quarkLoggedIn = quark.hasCookie
        net115LoggedIn = net115.hasAuth
        isLoggedIn = quarkLoggedIn || net115LoggedIn
        activeTab = .home
        if provider == "115" {
            showToast("115 网盘已连接，欢迎 \(user115?.nickname ?? "115 用户")")
        } else {
            showToast("欢迎回来，\(user?.nickname ?? "夸克用户")")
        }
        if items.isEmpty {
            if quarkLoggedIn && store.config.autoCloudSync {
                Task { [weak self] in
                    guard let self = self else { return }
                    if let res = await LibrarySyncService.pullFromQuarkCloud(store: self.store, quark: self.quark),
                       res.mergedItems > 0 || res.mergedProgress > 0 {
                        self.items = self.store.library
                        self.progressMap = self.store.progress
                        self.scanRoots = self.store.config.scanRoots
                        self.refreshSelectedItem()
                        self.showToast("已从夸克账号恢复 \(res.mergedItems) 部影视与 \(res.mergedProgress) 条进度")
                    }
                    if self.items.isEmpty {
                        if self.scanRoots.isEmpty {
                            self.folderPickerProvider = provider
                            self.showFolderPicker = true
                        } else {
                            self.startScan()
                        }
                    }
                }
            } else if scanRoots.isEmpty {
                folderPickerProvider = provider
                showFolderPicker = true
            } else {
                startScan()
            }
        } else if provider == "quark" && quarkLoggedIn && store.config.autoCloudSync {
            Task { [weak self] in
                guard let self = self else { return }
                if let res = await LibrarySyncService.pullFromQuarkCloud(store: self.store, quark: self.quark),
                   res.mergedItems > 0 || res.mergedProgress > 0 {
                    self.items = self.store.library
                    self.progressMap = self.store.progress
                    self.scanRoots = self.store.config.scanRoots
                    self.refreshSelectedItem()
                    self.showToast("已自动同步夸克云端片库（\(res.mergedItems) 部影视 / \(res.mergedProgress) 条进度）")
                }
            }
        }
    }

    public func loginWithCookie(_ rawCookie: String, provider: String = "quark") async throws {
        let trimmed = rawCookie.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { throw QuarkError.apiError("Cookie 不能为空") }
        if provider == "115" {
            net115.setCookie(trimmed, persist: true)
            do {
                let (u, m) = try await net115.validateAndSave()
                user115 = u
                member115 = m
                net115LoggedIn = true
                isLoggedIn = true
                showCookieSheet = false
                onLoginSuccess(provider: "115")
            } catch {
                net115.clearAuth()
                throw error
            }
        } else {
            quark.setCookie(trimmed, persist: true)
            do {
                let (u, m) = try await quark.validateAndSave()
                user = u
                member = m
                quarkLoggedIn = true
                isLoggedIn = true
                showCookieSheet = false
                onLoginSuccess(provider: "quark")
            } catch {
                quark.clearAuth()
                throw error
            }
        }
    }

    public func logout() {
        cancelScan()
        playingSession = nil
        selectedItem = nil
        quark.clearAuth()
        user = nil
        member = nil
        scanRoots = store.config.scanRoots
        quarkLoggedIn = false
        isLoggedIn = quarkLoggedIn || net115LoggedIn
        showToast("已退出当前夸克账号")
    }

    public func logout115() {
        cancelScan()
        playingSession = nil
        selectedItem = nil
        net115.clearAuth()
        user115 = nil
        member115 = nil
        scanRoots = store.config.scanRoots
        net115LoggedIn = false
        isLoggedIn = quarkLoggedIn || net115LoggedIn
        showToast("已断开 115 网盘")
    }

    public func showToast(_ msg: String) {
        toastTask?.cancel()
        toastMessage = msg
        toastTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 2_800_000_000)
            guard !Task.isCancelled else { return }
            self?.toastMessage = ""
        }
    }

    public func checkUpdateOnForegroundIfNeeded() {
        guard !checkingUpdate else { return }
        guard Date().timeIntervalSince(lastAutoUpdateCheck) >= 6 * 3600 else { return }
        checkForUpdate(silent: true)
    }

    public func checkForUpdate(silent: Bool = false) {
        guard !checkingUpdate else { return }
        checkingUpdate = true
        if !silent { showToast("正在检查 GitHub 最新版本…") }
        Task { [weak self] in
            guard let self = self else { return }
            do {
                let info = try await UpdateService.checkForUpdate()
                self.lastAutoUpdateCheck = Date()
                self.checkingUpdate = false
                if info.hasUpdate {
                    self.latestDetectedUpdate = info
                    if !silent || (self.playingSession == nil && self.autoPromptedVersion != info.latestVersion) {
                        self.autoPromptedVersion = info.latestVersion
                        self.availableUpdate = info
                    }
                } else {
                    self.latestDetectedUpdate = nil
                    if !silent {
                        self.showToast("当前已是最新版本 (v\(UpdateService.currentVersion))")
                    }
                }
            } catch {
                self.checkingUpdate = false
                if !silent {
                    self.showToast("检查更新失败：\(error.localizedDescription)")
                }
            }
        }
    }

    public func startScan() {
        runScan(enrichOnly: false)
    }

    public func enrichUnmatched() {
        runScan(enrichOnly: true)
    }

    private func runScan(enrichOnly: Bool) {
        guard scanTask == nil, !scanProgress.running else { return }
        scanGeneration &+= 1
        let generation = scanGeneration
        let isCurrent: @MainActor @Sendable () -> Bool = { [weak self] in
            guard let self else { return false }
            return !Task.isCancelled && self.scanGeneration == generation && self.scanTask != nil
        }
        scanProgress = ScanProgress(running: true, phase: enrichOnly ? "正在自动补全海报…" : "正在准备扫描…", detail: "")
        scanTask = Task { [weak self] in
            guard let self, isCurrent() else { return }
            defer {
                if self.scanGeneration == generation {
                    self.scanTask = nil
                    self.scanProgress.running = false
                }
            }
            let onProgress: @Sendable (ScanProgress) -> Void = { progress in
                Task { @MainActor in
                    guard isCurrent() else { return }
                    self.scanProgress = progress
                }
            }
            let onLibraryUpdate: @Sendable ([MediaItem]) -> Void = { liveItems in
                Task { @MainActor in
                    guard isCurrent() else { return }
                    self.items = liveItems
                    self.refreshSelectedItem()
                }
            }
            do {
                let updated: [MediaItem]
                if enrichOnly {
                    updated = await self.scanner.enrichUnmatched(
                        isCurrent: isCurrent, onProgress: onProgress, onLibraryUpdate: onLibraryUpdate
                    )
                } else {
                    updated = try await self.scanner.scanAll(
                        isCurrent: isCurrent, onProgress: onProgress, onLibraryUpdate: onLibraryUpdate
                    )
                }
                guard isCurrent() else { return }
                self.items = updated
                self.refreshSelectedItem()
                if enrichOnly {
                    self.showToast("海报与资料补全完成")
                    return
                }
                self.showToast("扫描完成，共 \(updated.count) 部影视")
                if self.quarkLoggedIn && self.store.config.autoCloudSync {
                    Task { [weak self] in
                        guard let self = self else { return }
                        _ = await LibrarySyncService.pushToQuarkCloud(store: self.store, quark: self.quark)
                    }
                }
            } catch is CancellationError {
                guard isCurrent() else { return }
                self.showToast("已取消扫描")
            } catch {
                guard isCurrent() else { return }
                self.showToast("扫描失败：\(error.localizedDescription)")
            }
        }
    }

    public func cancelScan() {
        scanGeneration &+= 1
        let wasScanning = scanTask != nil
        scanTask?.cancel()
        scanTask = nil
        scanProgress.running = false
        if wasScanning { showToast("已取消扫描") }
    }

    public func setAutoMatch(_ enabled: Bool) {
        autoMatch = enabled
        store.config.autoMatch = enabled
        store.saveConfig()
    }

    public func setPreferOriginalStream(_ enabled: Bool) {
        preferOriginalStream = enabled
        store.config.preferOriginalStream = enabled
        store.saveConfig()
    }

    public func setAutoCloudSync(_ enabled: Bool) {
        autoCloudSync = enabled
        store.config.autoCloudSync = enabled
        store.saveConfig()
    }

    public func cloudSyncNow() async {
        guard quarkLoggedIn else {
            showToast("请先登录夸克网盘账号")
            return
        }
        showToast("正在双向同步夸克云端片库与进度…")
        let pull = await LibrarySyncService.pullFromQuarkCloud(store: store, quark: quark)
        let pushed = await LibrarySyncService.pushToQuarkCloud(store: store, quark: quark, forceIfEmpty: true)
        items = store.library
        progressMap = store.progress
        scanRoots = store.config.scanRoots
        refreshSelectedItem()
        let mi = pull?.mergedItems ?? 0
        let mp = pull?.mergedProgress ?? 0
        if pushed {
            showToast("云端同步完成：合并 \(mi) 部影视 / \(mp) 条进度并已更新云端快照")
        } else if pull != nil {
            showToast("云端推送失败，本地已合并 \(mi) 部影视 / \(mp) 条进度")
        } else {
            showToast("云端推送失败，请稍后重试")
        }
    }

    public func addScanRoot(_ root: ScanRoot) {
        if !scanRoots.contains(where: { $0.provider == root.provider && $0.fid == root.fid }) {
            scanRoots.append(root)
            store.config.scanRoots = scanRoots
            store.saveConfig()
            showToast("已添加目录「\(root.name)」")
        }
    }

    public func removeScanRoot(id: String) {
        scanRoots.removeAll { $0.id == id }
        store.config.scanRoots = scanRoots
        store.saveConfig()
    }

    public func clearLibrary() {
        cancelScan()
        items = []
        selectedItem = nil
        store.library = []
        store.saveLibrary()
        showToast("已清空本地片库缓存")
    }

    public func applyManualTitleLock(itemId: String, title: String, year: Int?, kind: String) {
        guard let idx = items.firstIndex(where: { $0.id == itemId }) else { return }
        var target = items[idx]
        target.title = title
        if let y = year { target.year = y }
        target.kind = kind
        target.category = (kind == "tv") ? "tv" : "movie"
        target.manualLocked = true
        target.updatedAt = JsonHelper.nowMs()
        items[idx] = target
        store.library = items
        store.saveLibrary()
        refreshSelectedItem()
        showToast("已保存本地片名《\(target.displayTitle)》并永久锁定")
        LibrarySyncService.scheduleCloudPush(store: store, quark: quark)
    }

    public func unlockManualItem(itemId: String) {
        guard let idx = items.firstIndex(where: { $0.id == itemId }) else { return }
        items[idx].manualLocked = false
        items[idx].updatedAt = JsonHelper.nowMs()
        store.library = items
        store.saveLibrary()
        refreshSelectedItem()
        showToast("已解除手动锁定")
    }

    public func applyRematch(itemId: String, result: MetaSearchResult, kindOverride: String? = nil) async {
        guard var target = items.first(where: { $0.id == itemId }) else { return }
        if let k = kindOverride, !k.isEmpty { target.kind = k }
        await metaService.applySearchResult(result, to: &target)
        guard !Task.isCancelled, let idx = items.firstIndex(where: { $0.id == itemId }) else { return }
        if let k = kindOverride, !k.isEmpty { target.kind = k }
        target.manualLocked = true
        items[idx] = target
        store.library = items
        store.saveLibrary()
        refreshSelectedItem()
        showToast("已更新并锁定为《\(target.displayTitle)》")
        Task { [weak self] in
            guard let self = self else { return }
            _ = await LibrarySyncService.pushToQuarkCloud(store: self.store, quark: self.quark)
        }
    }

    public func refreshItemMeta(_ item: MediaItem) async {
        let itemId = item.id
        guard var target = items.first(where: { $0.id == itemId }) else { return }
        showToast("正在重新匹配《\(target.title)》…")
        let ok = await metaService.matchAndApply(item: &target)
        guard !Task.isCancelled, let idx = items.firstIndex(where: { $0.id == itemId }) else { return }
        if ok {
            items[idx] = target
            store.library = items
            store.saveLibrary()
            refreshSelectedItem()
            showToast("资料已刷新")
            Task { [weak self] in
                guard let self = self else { return }
                _ = await LibrarySyncService.pushToQuarkCloud(store: self.store, quark: self.quark)
            }
        } else {
            showToast("未找到匹配结果，可尝试手动搜索")
        }
    }

    public func openItem(_ item: MediaItem) {
        selectedItem = item
    }

    public func play(item: MediaItem, file: MediaFile? = nil) {
        let picked: MediaFile?
        if let f = file {
            picked = f
        } else if let lastFid = progressMap[item.id]?.lastFid,
                  let lastFile = item.files.first(where: { $0.fid == lastFid }) {
            picked = lastFile
        } else {
            picked = item.defaultFile
        }
        guard let targetFile = picked else {
            showToast("该条目没有可播放的视频文件")
            return
        }
        playingSession = PlaybackSession(item: item, file: targetFile)
    }

    public func recordProgress(itemId: String, fid: String, time: Double, duration: Double) {
        store.saveProgress(itemId: itemId, fid: fid, time: time, duration: duration)
        progressMap = store.progress
    }

    public func closePlayer() {
        playingSession = nil
        progressMap = store.progress
        LibrarySyncService.scheduleCloudPush(store: store, quark: quark)
    }

    public var continueWatching: [ContinueWatchingEntry] {
        var out: [ContinueWatchingEntry] = []
        for it in items {
            guard let ip = progressMap[it.id],
                  let fp = ip.files[ip.lastFid],
                  fp.time > 15,
                  fp.duration <= 0 || fp.time < fp.duration - 25,
                  let file = it.files.first(where: { $0.fid == ip.lastFid }) ?? it.defaultFile else {
                continue
            }
            out.append(ContinueWatchingEntry(item: it, file: file, progress: fp))
        }
        out.sort { $0.progress.at > $1.progress.at }
        return out
    }

    private func refreshSelectedItem() {
        if let cur = selectedItem, let updated = items.first(where: { $0.id == cur.id }) {
            selectedItem = updated
        }
    }
}
