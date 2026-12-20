import SwiftUI
import UIKit
import WebKit
import QuarkBoxCore

struct CloudBrowserViewIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @State private var provider: String = "quark"
    @State private var breadcrumbs: [ScanRoot] = [ScanRoot(fid: "0", name: "夸克全部文件", path: "/", provider: "quark")]
    @State private var entries: [QuarkFileEntry] = []
    @State private var selectedMap: [String: ScanRoot] = [:]
    @State private var loading: Bool = false
    @State private var errText: String = ""

    private var currentDir: ScanRoot {
        breadcrumbs.last ?? ScanRoot(fid: "0", name: "全部文件", path: "/", provider: provider)
    }

    private var providerLoggedIn: Bool {
        provider == "115" ? app.net115LoggedIn : app.quarkLoggedIn
    }

    var body: some View {
        VStack(spacing: 10) {
            Picker("网盘", selection: $provider) {
                Text("夸克网盘").tag("quark")
                Text("115 网盘").tag("115")
            }
            .pickerStyle(.segmented)
            .padding(.horizontal, 16)
            .onChange(of: provider) { newProv in
                breadcrumbs = [ScanRoot(fid: "0", name: newProv == "115" ? "115 全部文件" : "夸克全部文件", path: "/", provider: newProv)]
                loadCurrent()
            }

            if !providerLoggedIn {
                Spacer()
                VStack(spacing: 14) {
                    Image(systemName: "icloud.slash").font(.system(size: 38)).foregroundColor(CinemaTheme.muted)
                    Text(provider == "115" ? "尚未连接 115 网盘" : "尚未连接夸克网盘")
                        .font(.system(size: 16, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                    Button("立即登录") {
                        app.loginInitialProvider = provider
                        app.showLoginSheet = true
                    }
                    .font(.system(size: 14, weight: .bold))
                    .foregroundColor(CinemaTheme.bg)
                    .padding(.horizontal, 20)
                    .padding(.vertical, 10)
                    .background(CinemaTheme.amber)
                    .clipShape(Capsule())
                }
                Spacer()
            } else {
                // Breadcrumb bar
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(Array(breadcrumbs.enumerated()), id: \.offset) { idx, b in
                            Button(b.name) {
                                breadcrumbs = Array(breadcrumbs.prefix(idx + 1))
                                loadCurrent()
                            }
                            .font(.system(size: 12.5, weight: idx == breadcrumbs.count - 1 ? .bold : .regular))
                            .foregroundColor(idx == breadcrumbs.count - 1 ? CinemaTheme.amberBright : CinemaTheme.muted)
                            if idx < breadcrumbs.count - 1 {
                                Text("/").foregroundColor(CinemaTheme.muted2)
                            }
                        }
                    }
                    .padding(.horizontal, 16)
                }

                if loading {
                    Spacer()
                    ProgressView("读取网盘目录…").tint(CinemaTheme.amber)
                    Spacer()
                } else if !errText.isEmpty {
                    Spacer()
                    Text(errText).foregroundColor(CinemaTheme.danger).padding()
                    Button("重试") { loadCurrent() }.foregroundColor(CinemaTheme.amber)
                    Spacer()
                } else {
                    List(entries) { entry in
                        let rk = "\(provider):\(entry.fid)"
                        let isSelected = selectedMap[rk] != nil
                        HStack(spacing: 12) {
                            Image(systemName: entry.isDir ? "folder.fill" : "film")
                                .foregroundColor(entry.isDir ? CinemaTheme.amber : CinemaTheme.info)
                            VStack(alignment: .leading, spacing: 2) {
                                Text(entry.name)
                                    .font(.system(size: 14, weight: .medium))
                                    .foregroundColor(CinemaTheme.ivory)
                                    .lineLimit(1)
                                if !entry.isDir && entry.size > 0 {
                                    Text(JsonHelper.formatBytes(entry.size))
                                        .font(.system(size: 11.5))
                                        .foregroundColor(CinemaTheme.muted)
                                }
                            }
                            Spacer()
                            if entry.isDir {
                                Button {
                                    if isSelected {
                                        selectedMap.removeValue(forKey: rk)
                                    } else {
                                        let prefix = currentDir.path == "/" ? "" : currentDir.path
                                        selectedMap[rk] = ScanRoot(fid: entry.fid, name: entry.name, path: "\(prefix)/\(entry.name)", provider: provider)
                                    }
                                } label: {
                                    Image(systemName: isSelected ? "checkmark.circle.fill" : "circle")
                                        .foregroundColor(isSelected ? CinemaTheme.amber : CinemaTheme.muted2)
                                        .font(.system(size: 20))
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        .contentShape(Rectangle())
                        .onTapGesture {
                            if entry.isDir {
                                let prefix = currentDir.path == "/" ? "" : currentDir.path
                                breadcrumbs.append(ScanRoot(fid: entry.fid, name: entry.name, path: "\(prefix)/\(entry.name)", provider: provider))
                                loadCurrent()
                            }
                        }
                        .listRowBackground(CinemaTheme.surface)
                    }
                    .scrollContentBackground(.hidden)
                }

                // Bottom Save & Scan Bar
                HStack {
                    Text(selectedMap.isEmpty ? "未指定目录（默认扫描全盘）" : "已选 \(selectedMap.count) 个同步目录")
                        .font(.system(size: 12.5))
                        .foregroundColor(CinemaTheme.muted)
                    Spacer()
                    Button("保存并同步片库") {
                        app.activeTab = .home
                        app.startScan(customRoots: Array(selectedMap.values))
                    }
                    .font(.system(size: 13.5, weight: .bold))
                    .foregroundColor(CinemaTheme.bg)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 9)
                    .background(CinemaTheme.amber)
                    .clipShape(Capsule())
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 10)
                .background(CinemaTheme.surface)
            }
        }
        .background(CinemaTheme.bg.ignoresSafeArea())
        .navigationTitle("双网盘目录")
        .navigationBarTitleDisplayMode(.inline)
        .onAppear {
            var map: [String: ScanRoot] = [:]
            for r in app.scanRoots {
                let p = r.provider.isEmpty ? "quark" : r.provider
                map["\(p):\(r.fid)"] = r
            }
            selectedMap = map
            if !app.quarkLoggedIn && app.net115LoggedIn { provider = "115" }
            loadCurrent()
        }
    }

    private func loadCurrent() {
        guard providerLoggedIn else { return }
        loading = true
        errText = ""
        let dir = currentDir
        let prov = provider
        Task {
            do {
                let raw = prov == "115"
                    ? try await app.net115.listDir(cid: dir.fid)
                    : try await app.quark.listDir(fid: dir.fid)
                entries = raw.filter { $0.isDir || MediaParser.isVideoOrDisc($0.name) }
                loading = false
            } catch {
                errText = error.localizedDescription
                loading = false
            }
        }
    }
}

struct SettingsViewIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @State private var tmdbApiKeyInput = ""
    @State private var tmdbApiBaseInput = "https://api.tmdb.org/3"
    @State private var tmdbImageBaseInput = "https://image.tmdb.org/t/p/w500"
    @State private var preferTmdb = true
    @State private var tmdbStatusMsg = ""
    @State private var testingTmdb = false
    @State private var cookieExport: CookieExportPayload?

    var body: some View {
        List {
            Section("云盘账号联动（夸克 + 115 自动同片合并）") {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("夸克网盘").font(.system(size: 15, weight: .bold)).foregroundColor(CinemaTheme.ivory)
                        Text(app.quarkLoggedIn ? (app.user?.nickname ?? "已连接") : "未连接")
                            .font(.system(size: 12.5))
                            .foregroundColor(app.quarkLoggedIn ? CinemaTheme.success : CinemaTheme.muted)
                    }
                    Spacer()
                    if app.quarkLoggedIn {
                        Button("退出", role: .destructive) { app.logoutQuark() }
                    } else {
                        Button("连接") {
                            app.loginInitialProvider = "quark"
                            app.showLoginSheet = true
                        }.foregroundColor(CinemaTheme.amber)
                    }
                }
                .listRowBackground(CinemaTheme.surface)

                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("115 网盘").font(.system(size: 15, weight: .bold)).foregroundColor(CinemaTheme.ivory)
                        Text(app.net115LoggedIn ? (app.user115?.nickname ?? "已连接") : "未连接")
                            .font(.system(size: 12.5))
                            .foregroundColor(app.net115LoggedIn ? CinemaTheme.success : CinemaTheme.muted)
                    }
                    Spacer()
                    if app.net115LoggedIn {
                        Button("断开", role: .destructive) { app.logout115() }
                    } else {
                        Button("连接") {
                            app.loginInitialProvider = "115"
                            app.showLoginSheet = true
                        }.foregroundColor(CinemaTheme.amber)
                    }
                }
                .listRowBackground(CinemaTheme.surface)
            }

            Section(header: Text("Cookie 导出"), footer: Text("网页登录成功后 Cookie 会自动保存，可在这里复制或另存为 .txt，供 OpenList 等第三方工具使用。Cookie 等同账号凭证，请勿泄露。").font(.system(size: 11.5)).foregroundColor(CinemaTheme.muted)) {
                Button {
                    cookieExport = CookieExportPayload(provider: "quark", title: "夸克网盘 Cookie", cookie: app.quark.cookie)
                } label: {
                    HStack(spacing: 10) {
                        Image(systemName: "square.and.arrow.up").foregroundColor(CinemaTheme.amber)
                        Text("导出夸克 Cookie").foregroundColor(CinemaTheme.ivory)
                        Spacer()
                        Text(app.quarkLoggedIn ? "\(app.quark.cookie.count) 字符" : "未连接")
                            .font(.system(size: 12))
                            .foregroundColor(app.quarkLoggedIn ? CinemaTheme.muted : CinemaTheme.muted2)
                    }
                }
                .disabled(!app.quarkLoggedIn)
                .listRowBackground(CinemaTheme.surface)

                Button {
                    cookieExport = CookieExportPayload(provider: "115", title: "115 网盘 Cookie", cookie: app.net115.cookie)
                } label: {
                    HStack(spacing: 10) {
                        Image(systemName: "square.and.arrow.up").foregroundColor(CinemaTheme.amber)
                        Text("导出 115 Cookie").foregroundColor(CinemaTheme.ivory)
                        Spacer()
                        Text(app.net115LoggedIn ? "\(app.net115.cookie.count) 字符" : "未连接")
                            .font(.system(size: 12))
                            .foregroundColor(app.net115LoggedIn ? CinemaTheme.muted : CinemaTheme.muted2)
                    }
                }
                .disabled(!app.net115LoggedIn)
                .listRowBackground(CinemaTheme.surface)
            }

            Section("播放与加速") {
                Toggle(isOn: Binding(
                    get: { app.preferOriginalStream },
                    set: { app.setPreferOriginalStream($0) }
                )) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("优先播放「原画直链」").foregroundColor(CinemaTheme.ivory)
                        Text("自动启用内置本地多线程分片加速，保留 HDR 与高码率原片")
                            .font(.system(size: 11.5))
                            .foregroundColor(CinemaTheme.muted)
                    }
                }
                .tint(CinemaTheme.amber)
                .listRowBackground(CinemaTheme.surface)
            }

            Section("多端云端互通与刮削") {
                Toggle(isOn: Binding(
                    get: { app.autoCloudSync },
                    set: { app.setAutoCloudSync($0) }
                )) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("夸克账号多端自动互通").foregroundColor(CinemaTheme.ivory)
                        Text("启动/登录自动拉取，扫描/改名/播放进度自动上传至 QuarkBox同步 目录")
                            .font(.system(size: 11.5))
                            .foregroundColor(CinemaTheme.muted)
                    }
                }
                .tint(CinemaTheme.amber)
                .listRowBackground(CinemaTheme.surface)

                Button("立即云端双向同步") {
                    Task { await app.cloudSyncNow() }
                }
                .disabled(!app.quarkLoggedIn)
                .foregroundColor(CinemaTheme.amberBright)
                .listRowBackground(CinemaTheme.surface)
            }

            Section("TMDB CN 优化刮削器（免 Host 国内直连）") {
                Toggle("优先使用 TMDB CN 中文刮削", isOn: $preferTmdb)
                    .tint(CinemaTheme.amber)
                    .foregroundColor(CinemaTheme.ivory)
                    .listRowBackground(CinemaTheme.surface)
                TextField("TMDB API Key (v3) 或 Token (v4)", text: $tmdbApiKeyInput)
                    .autocorrectionDisabled()
                    .foregroundColor(CinemaTheme.ivory)
                    .listRowBackground(CinemaTheme.surface)
                TextField("API Base (https://api.tmdb.org/3)", text: $tmdbApiBaseInput)
                    .autocorrectionDisabled()
                    .foregroundColor(CinemaTheme.ivory)
                    .listRowBackground(CinemaTheme.surface)
                TextField("Image Base (https://image.tmdb.org/t/p/w500)", text: $tmdbImageBaseInput)
                    .autocorrectionDisabled()
                    .foregroundColor(CinemaTheme.ivory)
                    .listRowBackground(CinemaTheme.surface)
                if !tmdbStatusMsg.isEmpty {
                    Text(tmdbStatusMsg)
                        .font(.system(size: 12))
                        .foregroundColor(tmdbStatusMsg.contains("成功") ? CinemaTheme.success : CinemaTheme.amber)
                        .listRowBackground(CinemaTheme.surface)
                }
                HStack {
                    Button("保存 TMDB 配置") {
                        app.store.config.tmdbApiKey = tmdbApiKeyInput.trimmingCharacters(in: .whitespacesAndNewlines)
                        app.store.config.tmdbApiBase = tmdbApiBaseInput.trimmingCharacters(in: .whitespacesAndNewlines)
                        app.store.config.tmdbImageBase = tmdbImageBaseInput.trimmingCharacters(in: .whitespacesAndNewlines)
                        app.store.config.preferTmdbScraper = preferTmdb
                        app.store.saveConfig()
                        tmdbStatusMsg = "已保存 TMDB 配置"
                    }
                    .foregroundColor(CinemaTheme.amberBright)
                    Spacer()
                    Button(testingTmdb ? "测试中…" : "测试连通性") {
                        testingTmdb = true
                        let k = tmdbApiKeyInput
                        let b = tmdbApiBaseInput
                        Task {
                            let (_, msg) = await app.meta.testTmdbConnection(apiKey: k, apiBase: b)
                            await MainActor.run {
                                tmdbStatusMsg = msg
                                testingTmdb = false
                            }
                        }
                    }
                    .disabled(testingTmdb)
                    .foregroundColor(CinemaTheme.ivory)
                }
                .listRowBackground(CinemaTheme.surface)
            }
            .onAppear {
                tmdbApiKeyInput = app.store.config.tmdbApiKey
                tmdbApiBaseInput = app.store.config.tmdbApiBase
                tmdbImageBaseInput = app.store.config.tmdbImageBase
                preferTmdb = app.store.config.preferTmdbScraper
            }

            Section("片库管理") {
                Button("立即同步网盘片库") { app.startScan() }
                    .foregroundColor(CinemaTheme.amberBright)
                    .listRowBackground(CinemaTheme.surface)
                Button("补全缺失海报与简介") { app.enrichMissingPosters() }
                    .foregroundColor(CinemaTheme.ivory)
                    .listRowBackground(CinemaTheme.surface)
                Button("清理本地海报缓存") { app.clearCovers() }
                    .foregroundColor(CinemaTheme.muted)
                    .listRowBackground(CinemaTheme.surface)
                Button("清空本地片库 (\(app.library.count))", role: .destructive) { app.clearLibrary() }
                    .listRowBackground(CinemaTheme.surface)
            }

            Section("关于与更新") {
                if let upd = app.latestDetectedUpdate, upd.hasUpdate {
                    Button {
                        app.updateInfo = upd
                    } label: {
                        HStack {
                            VStack(alignment: .leading, spacing: 3) {
                                Text("发现新版本 v\(upd.latestVersion)")
                                    .font(.system(size: 14.5, weight: .bold))
                                    .foregroundColor(CinemaTheme.amberBright)
                                Text(upd.assetName.isEmpty ? "点击查看版本说明与下载链接" : "点击查看更新并下载 \(upd.assetName)")
                                    .font(.system(size: 11.5))
                                    .foregroundColor(CinemaTheme.muted)
                            }
                            Spacer()
                            Image(systemName: "arrow.down.circle.fill")
                                .font(.system(size: 18))
                                .foregroundColor(CinemaTheme.amber)
                        }
                    }
                    .listRowBackground(CinemaTheme.surface)
                }

                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("QuarkBox iOS Native v\(UpdateServiceIOS.currentVersion)")
                            .font(.system(size: 14.5, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                        Text("MIT 开源 · 零服务器 · 夸克 & 115 私人影院")
                            .font(.system(size: 11.5))
                            .foregroundColor(CinemaTheme.muted)
                    }
                    Spacer()
                    Button(app.checkingUpdate ? "检查中…" : "检查更新") {
                        app.checkUpdate()
                    }
                    .disabled(app.checkingUpdate)
                    .foregroundColor(CinemaTheme.amber)
                }
                .listRowBackground(CinemaTheme.surface)
            }
        }
        .scrollContentBackground(.hidden)
        .scrollDismissesKeyboard(.interactively)
        .background(CinemaTheme.bg.ignoresSafeArea())
        .navigationTitle("设置")
        .sheet(item: $cookieExport) { payload in
            CookieExportSheet(payload: payload)
        }
    }
}

struct CookieExportPayload: Identifiable {
    let id = UUID()
    let provider: String
    let title: String
    let cookie: String

    var fileName: String {
        provider == "115" ? "115_cookie.txt" : "quark_cookie.txt"
    }
}

private struct CookieShareItem: Identifiable {
    let id = UUID()
    let url: URL
}

struct CookieExportSheet: View {
    @Environment(\.dismiss) private var dismiss
    let payload: CookieExportPayload
    @State private var copied = false
    @State private var shareItem: CookieShareItem?
    @State private var exportError = ""

    private var hasPuus: Bool {
        payload.cookie.contains("__puus=") || payload.cookie.contains("__pus=")
    }

    var body: some View {
        NavigationView {
            VStack(alignment: .leading, spacing: 12) {
                HStack(spacing: 8) {
                    Image(systemName: hasPuus ? "checkmark.circle.fill" : "exclamationmark.triangle.fill")
                        .foregroundColor(hasPuus ? CinemaTheme.success : CinemaTheme.amber)
                    Text("共 \(payload.cookie.count) 字符 · \(hasPuus ? "包含 __puus 登录态" : "未检测到 __puus，可能已失效")")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(CinemaTheme.ivory)
                }

                ScrollView {
                    Text(payload.cookie)
                        .font(.system(size: 11.5, design: .monospaced))
                        .foregroundColor(CinemaTheme.text)
                        .textSelection(.enabled)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(12)
                }
                .background(CinemaTheme.surfaceElevated)
                .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))

                if !exportError.isEmpty {
                    Text(exportError)
                        .font(.system(size: 12))
                        .foregroundColor(CinemaTheme.danger)
                }

                HStack(spacing: 10) {
                    Button {
                        UIPasteboard.general.string = payload.cookie
                        copied = true
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: copied ? "checkmark" : "doc.on.doc")
                            Text(copied ? "已复制" : "复制全部")
                        }
                        .font(.system(size: 14.5, weight: .bold))
                        .foregroundColor(CinemaTheme.bg)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 12)
                        .background(CinemaTheme.amber)
                        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                    }

                    Button {
                        prepareShare()
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: "square.and.arrow.up")
                            Text("分享 / 存为文件")
                        }
                        .font(.system(size: 14.5, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 12)
                        .background(CinemaTheme.surfaceElevated)
                        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                    }
                }

                Text("「分享」里选择「存储到文件」即可导出为 \(payload.fileName)，也可直接发给其他设备。")
                    .font(.system(size: 11.5))
                    .foregroundColor(CinemaTheme.muted)
            }
            .padding(16)
            .background(CinemaTheme.bg.ignoresSafeArea())
            .navigationTitle(payload.title)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .navigationBarLeading) {
                    Button("关闭") { dismiss() }
                }
            }
            .sheet(item: $shareItem) { item in
                ActivityView(items: [item.url])
            }
        }
    }

    private func prepareShare() {
        exportError = ""
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(payload.fileName)
        do {
            try payload.cookie.write(to: url, atomically: true, encoding: .utf8)
            shareItem = CookieShareItem(url: url)
        } catch {
            exportError = "写入临时文件失败：\(error.localizedDescription)"
        }
    }
}

struct ActivityView: UIViewControllerRepresentable {
    let items: [Any]

    func makeUIViewController(context: Context) -> UIActivityViewController {
        UIActivityViewController(activityItems: items, applicationActivities: nil)
    }

    func updateUIViewController(_ uiViewController: UIActivityViewController, context: Context) {}
}

struct LoginSheetIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @Environment(\.dismiss) private var dismiss
    let initialProvider: String

    @State private var provider: String = "quark"
    @State private var tab: Int = 0 // 0=WebView, 1=QR, 2=Cookie
    @State private var cookieInput: String = ""
    @State private var statusMsg: String = ""
    @State private var qrUrl: String = ""
    @State private var validating: Bool = false

    var body: some View {
        NavigationStack {
            VStack(spacing: 12) {
                Picker("网盘", selection: $provider) {
                    Text("夸克网盘").tag("quark")
                    Text("115 网盘").tag("115")
                }
                .pickerStyle(.segmented)
                .padding(.horizontal, 16)

                Picker("方式", selection: $tab) {
                    Text("网页登录").tag(0)
                    Text("扫码登录").tag(1)
                    Text("Cookie").tag(2)
                }
                .pickerStyle(.segmented)
                .padding(.horizontal, 16)

                if tab == 0 {
                    CloudWebLoginView(
                        url: URL(string: provider == "115" ? "https://115.com/" : "https://pan.quark.cn/")!,
                        provider: provider
                    ) { capturedCookie in
                        validateAndSave(cookie: capturedCookie)
                    }
                    .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .padding(.horizontal, 12)
                } else if tab == 1 {
                    VStack(spacing: 14) {
                        Spacer()
                        if !qrUrl.isEmpty {
                            QRCodeImageView(content: qrUrl, size: 220)
                        } else {
                            ProgressView("正在生成登录二维码…").tint(CinemaTheme.amber)
                        }
                        Text(statusMsg.isEmpty ? "请使用手机 \(provider == "115" ? "115" : "夸克") App 扫码授权" : statusMsg)
                            .font(.system(size: 13.5))
                            .foregroundColor(CinemaTheme.text)
                            .multilineTextAlignment(.center)
                            .padding(.horizontal, 24)
                        Button("刷新二维码") { startQrFlow() }
                            .foregroundColor(CinemaTheme.amber)
                        Spacer()
                    }
                    .task(id: "\(provider)-\(tab)") {
                        if tab == 1 { startQrFlow() }
                    }
                } else {
                    VStack(alignment: .leading, spacing: 12) {
                        Text("粘贴浏览器 \(provider == "115" ? "115.com (含 UID/CID/SEID)" : "pan.quark.cn (含 __puus)") Cookie：")
                            .font(.system(size: 13))
                            .foregroundColor(CinemaTheme.muted)
                        TextEditor(text: $cookieInput)
                            .frame(height: 150)
                            .scrollContentBackground(.hidden)
                            .padding(8)
                            .background(CinemaTheme.surfaceElevated)
                            .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                        Button {
                            validateAndSave(cookie: cookieInput)
                        } label: {
                            Text(validating ? "正在校验…" : "验证并连接")
                                .font(.system(size: 15, weight: .bold))
                                .foregroundColor(CinemaTheme.bg)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 12)
                                .background(CinemaTheme.amber)
                                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                        }
                        .disabled(validating || cookieInput.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                        if !statusMsg.isEmpty {
                            Text(statusMsg).font(.system(size: 12.5)).foregroundColor(CinemaTheme.amberBright)
                        }
                        Spacer()
                    }
                    .padding(16)
                }
            }
            .padding(.top, 10)
            .background(CinemaTheme.bg.ignoresSafeArea())
            .navigationTitle(provider == "115" ? "连接 115 网盘" : "连接夸克网盘")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .navigationBarLeading) {
                    Button("关闭") { dismiss() }
                }
            }
            .onAppear { provider = initialProvider }
        }
    }

    private func validateAndSave(cookie: String) {
        let clean = cookie.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !clean.isEmpty, !validating else { return }
        validating = true
        statusMsg = "正在校验账号…"
        let prov = provider
        Task {
            do {
                if prov == "115" {
                    app.net115.setCookie(clean)
                    _ = try await app.net115.validateAndSave()
                } else {
                    app.quark.setCookie(clean)
                    _ = try await app.quark.validateAndSave()
                }
                app.syncFromStore()
                validating = false
                app.showToast("\(prov == "115" ? "115 网盘" : "夸克网盘")已连接")
                dismiss()
                if prov != "115" && app.store.config.autoCloudSync {
                    Task { await app.pullCloudSyncIfAvailable() }
                }
            } catch {
                validating = false
                statusMsg = "校验失败：\(error.localizedDescription)"
            }
        }
    }

    private func startQrFlow() {
        qrUrl = ""
        statusMsg = "正在获取登录二维码…"
        let prov = provider
        Task {
            do {
                if prov == "115" {
                    let sess = try await app.net115.startQrLogin()
                    qrUrl = sess.qrUrl
                    statusMsg = "请用 115 App 扫码确认登录"
                    for _ in 0..<75 {
                        try? await Task.sleep(nanoseconds: 2_000_000_000)
                        let res = await app.net115.pollQrLogin(sess)
                        if res.status == "success" {
                            _ = try? await app.net115.validateAndSave()
                            app.syncFromStore()
                            app.showToast("115 网盘扫码登录成功")
                            dismiss()
                            return
                        } else if res.status == "expired" {
                            statusMsg = "二维码已过期，请点击刷新"
                            return
                        } else if !res.message.isEmpty {
                            statusMsg = res.message
                        }
                    }
                } else {
                    let sess = try await app.quark.startQrLogin()
                    qrUrl = sess.qrUrl
                    statusMsg = "请用夸克 App 扫码确认登录"
                    for _ in 0..<75 {
                        try? await Task.sleep(nanoseconds: 2_000_000_000)
                        let res = await app.quark.pollQrLogin(token: sess.token)
                        if res.status == "success" {
                            _ = try? await app.quark.validateAndSave()
                            app.syncFromStore()
                            app.showToast("夸克网盘扫码登录成功")
                            dismiss()
                            if app.store.config.autoCloudSync {
                                Task { await app.pullCloudSyncIfAvailable() }
                            }
                            return
                        } else if res.status == "expired" {
                            statusMsg = "二维码已过期，请点击刷新"
                            return
                        }
                    }
                }
            } catch {
                statusMsg = "获取二维码失败：\(error.localizedDescription)"
            }
        }
    }
}

struct CloudWebLoginView: UIViewRepresentable {
    let url: URL
    let provider: String
    let onCaptured: (String) -> Void

    func makeCoordinator() -> Coordinator { Coordinator(provider: provider, onCaptured: onCaptured) }

    func makeUIView(context: Context) -> WKWebView {
        let cfg = WKWebViewConfiguration()
        cfg.websiteDataStore = .default()
        let wv = WKWebView(frame: .zero, configuration: cfg)
        wv.navigationDelegate = context.coordinator
        wv.customUserAgent = QuarkClient.webUA
        wv.load(URLRequest(url: url))
        return wv
    }

    func updateUIView(_ uiView: WKWebView, context: Context) {
        if context.coordinator.provider != provider {
            context.coordinator.provider = provider
            context.coordinator.didCapture = false
            uiView.load(URLRequest(url: url))
        }
    }

    final class Coordinator: NSObject, WKNavigationDelegate {
        var provider: String
        let onCaptured: (String) -> Void
        var didCapture = false

        init(provider: String, onCaptured: @escaping (String) -> Void) {
            self.provider = provider
            self.onCaptured = onCaptured
        }

        func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
            guard !didCapture else { return }
            webView.configuration.websiteDataStore.httpCookieStore.getAllCookies { [weak self] cookies in
                guard let self = self, !self.didCapture else { return }
                let targetDomain = self.provider == "115" ? "115.com" : "quark.cn"
                let matched = cookies.filter { $0.domain.contains(targetDomain) }
                let str = matched.map { "\($0.name)=\($0.value)" }.joined(separator: "; ")
                let ok = self.provider == "115"
                    ? (str.contains("UID=") && (str.contains("CID=") || str.contains("SEID=") || str.contains("KID=")))
                    : (str.contains("__puus=") || str.contains("__pus="))
                if ok {
                    self.didCapture = true
                    DispatchQueue.main.async { self.onCaptured(str) }
                }
            }
        }
    }
}
