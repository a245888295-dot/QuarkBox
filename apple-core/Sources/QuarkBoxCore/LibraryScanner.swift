import Foundation

public final class LibraryScanner {
    private let store: AppStore
    private let quark: QuarkClient
    private let net115: Netdisk115Client
    private let meta: MetadataService

    public init(store: AppStore, quark: QuarkClient, net115: Netdisk115Client, meta: MetadataService) {
        self.store = store
        self.quark = quark
        self.net115 = net115
        self.meta = meta
    }

    // Validate the generation and commit in the same actor turn as cancelScan().
    @MainActor
    private func commit(
        _ items: [MediaItem],
        initialScan: Bool = false,
        isCurrent: @MainActor @Sendable () -> Bool,
        onLibraryUpdate: @Sendable ([MediaItem]) -> Void
    ) -> Bool {
        guard !Task.isCancelled, isCurrent() else { return false }
        store.library = items
        store.saveLibrary()
        if initialScan {
            store.config.lastScanAt = JsonHelper.nowMs()
            store.saveConfig()
        }
        onLibraryUpdate(items)
        return true
    }

    public func scanAll(
        isCurrent: @escaping @MainActor @Sendable () -> Bool = { true },
        onProgress: @escaping @Sendable (ScanProgress) -> Void,
        onLibraryUpdate: @escaping @Sendable ([MediaItem]) -> Void
    ) async throws -> [MediaItem] {
        guard !Task.isCancelled, await isCurrent() else { throw CancellationError() }
        var progress = ScanProgress(running: true, phase: "正在准备扫描…", detail: "")
        onProgress(progress)

        var roots = store.config.scanRoots
        if roots.isEmpty {
            if quark.hasCookie { roots.append(ScanRoot(fid: "0", name: "夸克全部文件", path: "/", provider: "quark")) }
            if net115.hasAuth { roots.append(ScanRoot(fid: "0", name: "115 全部文件", path: "/", provider: "115")) }
            if roots.isEmpty { roots = [ScanRoot(fid: "0", name: "全部文件", path: "/", provider: "quark")] }
        }

        var oldByKey: [String: MediaItem] = [:]
        var oldByFile: [String: MediaItem] = [:]
        func fileKey(_ file: MediaFile) -> String {
            "\(file.provider.isEmpty ? "quark" : file.provider.lowercased()):\(file.fid)"
        }
        for it in store.library {
            oldByKey[it.key] = it
            for f in it.files where !f.fid.isEmpty {
                oldByFile[fileKey(f)] = it
            }
        }

        var allVideos: [QuarkFileEntry] = []
        var allSubs: [QuarkFileEntry] = []
        var visited: Set<String> = []

        for root in roots {
            try Task.checkCancellation()
            let prov = root.provider.isEmpty ? "quark" : root.provider
            let provPrefix = prov == "115" ? "[115] " : ""
            progress.phase = "正在扫描\(provPrefix)「\(root.name)」"
            onProgress(progress)

            let trimmedPath = root.path == "/" ? "" : root.path.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            let startPath = !trimmedPath.isEmpty ? ("/" + trimmedPath) : (root.fid != "0" && !root.name.isEmpty ? ("/" + root.name) : "")
            var queue: [(fid: String, path: String, depth: Int)] = [(root.fid, startPath, 0)]

            while !queue.isEmpty {
                try Task.checkCancellation()
                let cur = queue.removeFirst()
                if cur.depth > 8 { continue }
                let vKey = "\(prov):\(cur.fid)"
                if visited.contains(vKey) { continue }
                visited.insert(vKey)

                progress.detail = cur.path
                onProgress(progress)

                let entries = prov == "115"
                    ? try await net115.listDir(cid: cur.fid)
                    : try await quark.listDir(fid: cur.fid)
                guard !Task.isCancelled, await isCurrent() else { throw CancellationError() }
                for var entry in entries {
                    entry.path = cur.path + "/" + entry.name
                    entry.provider = prov
                    if entry.isDir {
                        if entry.name.caseInsensitiveCompare(QuarkClient.syncFolderName) == .orderedSame { continue }
                        queue.append((entry.fid, entry.path, cur.depth + 1))
                    } else {
                        progress.scannedFiles += 1
                        if MediaParser.isVideoOrDisc(entry.name) {
                            allVideos.append(entry)
                            progress.videosFound += 1
                        } else if MediaParser.isSubtitle(entry.name) {
                            allSubs.append(entry)
                        }
                    }
                }
                onProgress(progress)
            }
        }

        let rootName = roots.count == 1 ? roots[0].name : "多个目录"
        let grpRes = MediaParser.groupMediaWithIntent(videos: allVideos, subs: allSubs, rootName: rootName, smartIntentFilter: true)
        let totalFilteredNoise = grpRes.filteredNoiseCount
        // Restore locks and source IDs before any title-based merge.
        var finalList = grpRes.items
        for i in 0..<finalList.count {
            var it = finalList[i]
            let matches = it.files.compactMap { oldByFile[fileKey($0)] }
            let previous = matches.first(where: { $0.manualLocked }) ?? matches.first ?? oldByKey[it.key]
            if let prev = previous, prev.manualLocked {
                it.manualLocked = true
                if !prev.title.isEmpty { it.title = prev.title }
                if !prev.kind.isEmpty { it.kind = prev.kind }
                if !prev.category.isEmpty { it.category = prev.category }
                if let py = prev.year { it.year = py }
                it.meta = prev.meta
                if !prev.cover.isEmpty { it.cover = prev.cover }
                if !prev.coverRemote.isEmpty { it.coverRemote = prev.coverRemote }
            } else if let prev = previous, let pm = prev.meta,
                      MetadataService.isMetaConsistentWithLocal(item: it, meta: pm) {
                it.meta = pm
                if !prev.cover.isEmpty { it.cover = prev.cover }
                if !prev.coverRemote.isEmpty { it.coverRemote = prev.coverRemote }
                let seasons = Set(it.files.compactMap { $0.season })
                let disp = (it.kind == "tv" && seasons.count >= 2) ? MetadataService.stripSeasonSuffix(pm.title) : pm.title
                if !disp.isEmpty { it.title = disp }
                if let my = pm.year { it.year = my }
            }
            finalList[i] = it
        }
        finalList = Self.mergeDuplicatesByMeta(finalList)
        finalList.sort { $0.addedAt > $1.addedAt }
        progress.totalItems = finalList.count

        // Persist & display scanned items immediately before matching posters
        guard await commit(finalList, initialScan: true, isCurrent: isCurrent, onLibraryUpdate: onLibraryUpdate)
        else { throw CancellationError() }

        if store.config.autoMatch {
            progress.phase = "正在精准匹配影视海报…"
            guard await enrichBatch(&finalList, progress: &progress, isCurrent: isCurrent,
                                    onProgress: onProgress, onLibraryUpdate: onLibraryUpdate)
            else { throw CancellationError() }
        }

        guard !Task.isCancelled, await isCurrent() else { throw CancellationError() }
        progress.running = false
        progress.phase = "智能归类完成"
        progress.detail = totalFilteredNoise > 0
            ? "共归类 \(finalList.count) 部影视（自动过滤 \(totalFilteredNoise) 个花絮/非影视/碎片）"
            : "共收录 \(finalList.count) 部影视作品"
        onProgress(progress)
        return finalList
    }

    private static func canMerge(_ a: MediaItem, _ b: MediaItem) -> Bool {
        guard !a.manualLocked, !b.manualLocked, a.kind == b.kind else { return false }
        guard let ma = a.meta, let mb = b.meta,
              !ma.doubanId.isEmpty, !mb.doubanId.isEmpty else { return true }
        // doubanId also stores IDs returned by other metadata providers.
        if !ma.source.isEmpty, !mb.source.isEmpty, ma.source != mb.source { return false }
        return ma.doubanId.caseInsensitiveCompare(mb.doubanId) == .orderedSame
    }

    private static func mergeDuplicatesByMeta(_ items: [MediaItem]) -> [MediaItem] {
        guard items.count > 1 else { return items }

        // Pass 0: Title / RawTitle / AltTitle + compatible-year unification (merges Quark + 115 pre-metadata!)
        var titleWork = items
        var titleAbsorbed: Set<Int> = []
        for i in 0..<titleWork.count {
            if titleAbsorbed.contains(i) || titleWork[i].manualLocked { continue }
            var keysA = extractComparableTitleKeys(titleWork[i])
            if keysA.isEmpty { continue }
            for j in (i + 1)..<titleWork.count {
                if titleAbsorbed.contains(j) || !canMerge(titleWork[i], titleWork[j]) { continue }
                if !areYearsCompatibleForMerge(titleWork[i], titleWork[j]) { continue }
                let keysB = extractComparableTitleKeys(titleWork[j])
                if keysA.isDisjoint(with: keysB) { continue }
                mergeIntoTarget(&titleWork[i], from: titleWork[j])
                keysA.formUnion(keysB)
                titleAbsorbed.insert(j)
            }
        }
        var working: [MediaItem] = []
        for idx in 0..<titleWork.count where !titleAbsorbed.contains(idx) {
            working.append(titleWork[idx])
        }
        var absorbed: Set<Int> = []

        // Pass 1: Sibling obfuscated mask unification (never absorb manually locked items)
        for i in 0..<working.count {
            if working[i].meta != nil || working[i].manualLocked { continue }
            let raw = working[i].rawTitle.isEmpty ? working[i].title : working[i].rawTitle
            for j in 0..<working.count {
                if i == j || absorbed.contains(j) { continue }
                guard let tMeta = working[j].meta, !tMeta.title.isEmpty,
                      canMerge(working[j], working[i]),
                      MetadataService.matchesWildcardMask(maskedLocalTitle: raw, candTitle: tMeta.title) else { continue }
                if let uy = working[i].year, let ty = working[j].year, abs(uy - ty) > 6 { continue }
                if working[i].kind == "tv" && hasSeasonOverlap(working[j], working[i]) && !hasDifferentCloudProvider(working[j], working[i]) { continue }
                mergeIntoTarget(&working[j], from: working[i])
                absorbed.insert(i)
                break
            }
        }

        // Pass 2: Merge by DoubanId OR canonical Meta.Title/OriginalTitle across Douban/Maoyan & Quark/115
        var idxByMeta: [String: Int] = [:]
        var idxByCanon: [String: [Int]] = [:]
        var out: [MediaItem] = []

        for i in 0..<working.count {
            if absorbed.contains(i) { continue }
            let it = working[i]
            if it.manualLocked {
                out.append(it)
                continue
            }
            let mid = it.meta?.doubanId.lowercased() ?? ""
            let mk = mid.isEmpty ? "" : "\(it.kind):\(it.meta?.source ?? ""):\(mid)"
            if !mk.isEmpty, let existingIdx = idxByMeta[mk], canMerge(out[existingIdx], it) {
                mergeIntoTarget(&out[existingIdx], from: it)
                continue
            }

            let canonKeys = extractCanonicalMetaKeys(it)
            var canonTargetIdx: Int?
            for ck in canonKeys {
                guard let bucket = idxByCanon[ck] else { continue }
                for candIdx in bucket {
                    let cand = out[candIdx]
                    if !canMerge(cand, it) { continue }
                    if !areYearsCompatibleForMerge(cand, it) { continue }
                    if it.kind == "tv" && hasSeasonOverlap(cand, it) && !hasDifferentCloudProvider(cand, it) {
                        let mtA = cand.meta.map { MediaParser.normalizeKey(MetadataService.stripSeasonSuffix($0.title)) } ?? ""
                        let mtB = it.meta.map { MediaParser.normalizeKey(MetadataService.stripSeasonSuffix($0.title)) } ?? ""
                        if mtA.count < 2 || mtA != mtB { continue }
                    }
                    canonTargetIdx = candIdx
                    break
                }
                if canonTargetIdx != nil { break }
            }

            if let tIdx = canonTargetIdx {
                mergeIntoTarget(&out[tIdx], from: it)
                if !mk.isEmpty && idxByMeta[mk] == nil { idxByMeta[mk] = tIdx }
                continue
            }

            let newIdx = out.count
            if !mk.isEmpty { idxByMeta[mk] = newIdx }
            for ck in canonKeys {
                idxByCanon[ck, default: []].append(newIdx)
            }
            out.append(it)
        }
        return out
    }

    private static func areYearsCompatibleForMerge(_ a: MediaItem, _ b: MediaItem) -> Bool {
        let ya = a.year ?? a.meta?.year
        let yb = b.year ?? b.meta?.year
        guard let y1 = ya, let y2 = yb else { return true }
        let maxDiff = a.kind == "tv" ? 8 : 1
        return abs(y1 - y2) <= maxDiff
    }

    private static func hasDifferentCloudProvider(_ a: MediaItem, _ b: MediaItem) -> Bool {
        (a.hasQuark && b.has115) || (a.has115 && b.hasQuark)
    }

    private static func extractComparableTitleKeys(_ item: MediaItem) -> Set<String> {
        var keys = Set<String>()
        func add(_ raw: String?, minLen: Int) {
            guard let r = raw, !r.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return }
            let k = MediaParser.normalizeKey(MetadataService.stripSeasonSuffix(r))
            if k.count >= minLen { keys.insert(k) }
        }
        add(item.title, minLen: 2)
        add(item.rawTitle, minLen: 2)
        add(item.altTitle, minLen: 3)
        add(item.meta?.title, minLen: 2)
        add(item.meta?.originalTitle, minLen: 4)
        return keys
    }

    private static func extractCanonicalMetaKeys(_ item: MediaItem) -> [String] {
        var keys: [String] = []
        var seen = Set<String>()
        func add(_ raw: String?, minLen: Int) {
            guard let r = raw, !r.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return }
            let k = MediaParser.normalizeKey(MetadataService.stripSeasonSuffix(r))
            if k.count >= minLen {
                let typed = "\(item.kind):\(k)"
                if seen.insert(typed).inserted { keys.append(typed) }
            }
        }
        add(item.meta?.title, minLen: 2)
        add(item.meta?.originalTitle, minLen: 4)
        add(item.title, minLen: 2)
        add(item.altTitle, minLen: 4)
        return keys
    }

    private static func hasSeasonOverlap(_ a: MediaItem, _ b: MediaItem) -> Bool {
        let sa = Set(a.files.compactMap { $0.season })
        return b.files.contains { if let s = $0.season { return sa.contains(s) } else { return false } }
    }

    private static func mergeIntoTarget(_ target: inout MediaItem, from src: MediaItem) {
        let preferSrcMeta: Bool
        if let sm = src.meta {
            if let tm = target.meta {
                // Keep a known ID so a later title match cannot bridge conflicting IDs.
                if sm.doubanId.isEmpty != tm.doubanId.isEmpty {
                    preferSrcMeta = !sm.doubanId.isEmpty
                } else {
                    preferSrcMeta = (sm.source == "douban" && tm.source != "douban") || (sm.detailLoaded && !tm.detailLoaded)
                }
            } else {
                preferSrcMeta = true
            }
        } else {
            preferSrcMeta = false
        }
        if preferSrcMeta {
            target.meta = src.meta
            if !src.cover.isEmpty { target.cover = src.cover }
            if !src.coverRemote.isEmpty { target.coverRemote = src.coverRemote }
        }
        if target.altTitle.isEmpty && !src.altTitle.isEmpty { target.altTitle = src.altTitle }

        var seenFiles = Set(target.files.map { "\($0.provider.isEmpty ? "quark" : $0.provider.lowercased()):\($0.fid)" })
        for f in src.files {
            let fk = "\(f.provider.isEmpty ? "quark" : f.provider.lowercased()):\(f.fid)"
            if seenFiles.insert(fk).inserted { target.files.append(f) }
        }
        if target.kind == "tv" {
            target.files = MediaParser.deduplicateTvEpisodes(target.files)
            target.files.sort { a, b in
                let sa = a.season ?? 1, sb = b.season ?? 1
                if sa != sb { return sa < sb }
                let ea = a.episode ?? 0, eb = b.episode ?? 0
                if ea != eb { return ea < eb }
                let scA = MediaParser.scoreTvEditionFile(a), scB = MediaParser.scoreTvEditionFile(b)
                if scA != scB { return scA > scB }
                return a.name.localizedCaseInsensitiveCompare(b.name) == .orderedAscending
            }
            let seasons = Set(target.files.compactMap { $0.season })
            if seasons.count >= 2, let mt = target.meta?.title, !mt.isEmpty {
                let stripped = MetadataService.stripSeasonSuffix(mt)
                if !stripped.isEmpty { target.title = stripped }
            } else if preferSrcMeta, let mt = target.meta?.title, !mt.isEmpty {
                target.title = mt
            } else if !MediaParser.hasCjk(target.title) && MediaParser.hasCjk(src.title) {
                target.title = src.title
            }
            if let sy = src.year {
                if target.year == nil || sy < target.year! { target.year = sy }
            }
        } else {
            target.files.sort { a, b in
                let scA = MediaParser.scoreTvEditionFile(a), scB = MediaParser.scoreTvEditionFile(b)
                if scA != scB { return scA > scB }
                return a.size > b.size
            }
            if !MediaParser.hasCjk(target.title) && MediaParser.hasCjk(src.title) {
                target.title = src.title
            }
            if target.year == nil, let sy = src.year { target.year = sy }
        }
        if let first = target.files.first {
            target.defaultFid = first.fid
            target.provider = first.provider.isEmpty ? "quark" : first.provider
        }

        var seenSubs = Set(target.subtitles.map { "\($0.provider.isEmpty ? "quark" : $0.provider.lowercased()):\($0.fid)" })
        for s in src.subtitles {
            let sk = "\(s.provider.isEmpty ? "quark" : s.provider.lowercased()):\(s.fid)"
            if seenSubs.insert(sk).inserted { target.subtitles.append(s) }
        }
        if target.defaultSubtitle.isEmpty, let firstSub = target.subtitles.first {
            target.defaultSubtitle = firstSub.fid
        }
    }

    private enum BatchEvent: Sendable {
        case completed(Int, MediaItem, Bool)
        case flush
        case stopped
    }

    private func enrichBatch(
        _ items: inout [MediaItem],
        progress: inout ScanProgress,
        isCurrent: @escaping @MainActor @Sendable () -> Bool,
        onProgress: @escaping @Sendable (ScanProgress) -> Void,
        onLibraryUpdate: @escaping @Sendable ([MediaItem]) -> Void
    ) async -> Bool {
        guard !Task.isCancelled, await isCurrent() else { return false }
        var covers = [Int]()
        var matches = [Int]()
        for index in items.indices {
            guard !Task.isCancelled else { return false }
            let item = items[index]
            if item.manualLocked { continue }
            if let existing = item.meta, MetadataService.isMetaConsistentWithLocal(item: item, meta: existing) {
                if store.resolveLocalCoverPath(for: item) != nil { continue }
                if !MetadataService.remoteCovers(for: item).isEmpty {
                    covers.append(index)
                    continue
                }
            }
            matches.append(index)
        }

        let total = covers.count + matches.count
        guard total > 0 else { return true }
        let config = store.config
        let useTmdb = config.preferTmdbScraper && !config.tmdbApiKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        let matchLimit = useTmdb ? 8 : 4
        let coverLimit = 8
        progress.totalItems = total
        progress.matchedCount = 0
        guard !Task.isCancelled, await isCurrent() else { return false }
        onProgress(progress)

        let meta = self.meta
        let finished = await meta.withSessionMemo {
            await withTaskGroup(of: BatchEvent.self, returning: Bool.self) { group in
                defer { group.cancelAll() }
                var coverQueue = covers.makeIterator()
                var matchQueue = matches.makeIterator()
                var pending = 0
                var deadline = ContinuousClock.now + .milliseconds(800)
                var timerActive = false

                // Only the parent writes results back. Refill the same lane on completion.
                func enqueue(coverOnly: Bool) {
                    guard !Task.isCancelled,
                          let index = (coverOnly ? coverQueue.next() : matchQueue.next()) else { return }
                    let original = items[index]
                    group.addTask {
                        guard !Task.isCancelled, await isCurrent() else { return .stopped }
                        var copy = original
                        if coverOnly {
                            _ = await meta.ensureCoverDownloaded(item: &copy)
                        } else {
                            if let existing = copy.meta, !MetadataService.isMetaConsistentWithLocal(item: copy, meta: existing) {
                                if !copy.rawTitle.isEmpty { copy.title = copy.rawTitle }
                                copy.meta = nil
                                copy.cover = ""
                                copy.coverRemote = ""
                            }
                            _ = await meta.matchAndApply(item: &copy, fastBatchMode: true)
                        }
                        guard !Task.isCancelled, await isCurrent() else { return .stopped }
                        return .completed(index, copy, coverOnly)
                    }
                }

                for _ in 0..<min(coverLimit, covers.count) { enqueue(coverOnly: true) }
                for _ in 0..<min(matchLimit, matches.count) { enqueue(coverOnly: false) }
                while progress.matchedCount < total {
                    guard let event = await group.next(), !Task.isCancelled, await isCurrent() else { return false }
                    switch event {
                    case .stopped:
                        return false
                    case .flush:
                        timerActive = false
                    case let .completed(index, copy, coverOnly):
                        items[index] = copy
                        progress.matchedCount += 1
                        progress.detail = "(\(progress.matchedCount)/\(total)) \(copy.title)"
                        pending += 1
                        enqueue(coverOnly: coverOnly)
                    }

                    if progress.matchedCount == total { break }
                    if pending > 0 && (pending >= 4 || ContinuousClock.now >= deadline) {
                        guard await self.commit(items, isCurrent: isCurrent, onLibraryUpdate: onLibraryUpdate)
                        else { return false }
                        pending = 0
                        deadline = ContinuousClock.now + .milliseconds(800)
                        guard !Task.isCancelled, await isCurrent() else { return false }
                        onProgress(progress)
                    }
                    // A slow request must not hold earlier results past the deadline.
                    if pending > 0 && !timerActive {
                        timerActive = true
                        let wake = deadline
                        group.addTask {
                            try? await Task.sleep(until: wake, clock: .continuous)
                            return .flush
                        }
                    }
                }
                return true
            }
        }

        guard finished, !Task.isCancelled, await isCurrent() else { return false }
        items = Self.mergeDuplicatesByMeta(items)
        return await commit(items, isCurrent: isCurrent, onLibraryUpdate: onLibraryUpdate)
    }

    public func enrichUnmatched(
        isCurrent: @escaping @MainActor @Sendable () -> Bool = { true },
        onProgress: @escaping @Sendable (ScanProgress) -> Void,
        onLibraryUpdate: @escaping @Sendable ([MediaItem]) -> Void
    ) async -> [MediaItem] {
        guard !Task.isCancelled, await isCurrent() else { return store.library }
        var list = store.library
        var progress = ScanProgress(running: true, phase: "正在自动补全海报…", detail: "")
        guard await enrichBatch(&list, progress: &progress, isCurrent: isCurrent,
                                onProgress: onProgress, onLibraryUpdate: onLibraryUpdate),
              !Task.isCancelled, await isCurrent() else { return store.library }
        progress.running = false
        progress.phase = "海报补全完成"
        onProgress(progress)
        return list
    }
}
