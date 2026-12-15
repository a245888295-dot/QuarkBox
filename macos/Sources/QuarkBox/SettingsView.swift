import SwiftUI
import AppKit
import QuarkBoxCore

struct SettingsView: View {
    @EnvironmentObject var app: AppState
    @State private var confirmClear = false
    @State private var confirmLogout = false
    @State private var confirmLogout115 = false
    @State private var tmdbApiKeyInput = ""
    @State private var tmdbApiBaseInput = "https://api.tmdb.org/3"
    @State private var tmdbImageBaseInput = "https://image.tmdb.org/t/p/w500"
    @State private var preferTmdb = true
    @State private var tmdbStatusMsg = ""
    @State private var testingTmdb = false
    @State private var tmdbTestSeq: UInt64 = 0

    private struct TmdbSnapshot: Equatable {
        let key: String
        let apiBase: String
        let imageBase: String
        let preferred: Bool
    }

    private var tmdbSnapshot: TmdbSnapshot {
        TmdbSnapshot(key: tmdbApiKeyInput, apiBase: tmdbApiBaseInput,
                     imageBase: tmdbImageBaseInput, preferred: preferTmdb)
    }

    private func invalidateTmdbTest() {
        tmdbTestSeq &+= 1
        testingTmdb = false
        tmdbStatusMsg = ""
    }

    private func testTmdb() {
        tmdbTestSeq &+= 1
        let seq = tmdbTestSeq
        let snapshot = tmdbSnapshot
        testingTmdb = true
        tmdbStatusMsg = ""
        Task { @MainActor in
            let (_, msg) = await app.metaService.testTmdbConnection(
                apiKey: snapshot.key.trimmingCharacters(in: .whitespacesAndNewlines),
                apiBase: snapshot.apiBase.trimmingCharacters(in: .whitespacesAndNewlines)
            )
            guard seq == tmdbTestSeq, snapshot == tmdbSnapshot else { return }
            tmdbStatusMsg = msg
            testingTmdb = false
        }
    }

    private var movieCount: Int { app.items.filter { $0.kind == "movie" }.count }
    private var tvCount: Int { app.items.filter { $0.kind == "tv" }.count }
    private var matchedCount: Int { app.items.filter { $0.meta != nil }.count }

    var body: some View {
        ScrollView(.vertical, showsIndicators: true) {
            VStack(alignment: .leading, spacing: 24) {
                Text("设置与片库管理")
                    .font(.system(size: 26, weight: .bold))
                    .foregroundColor(CinemaTheme.ivory)

                // Account & Cloud Storage Card
                sectionCard(title: "夸克网盘账号") {
                    HStack(spacing: 16) {
                        RemoteImageView(urlString: app.user?.avatar ?? "", placeholderIcon: "person.fill")
                            .frame(width: 54, height: 54)
                            .clipShape(Circle())
                            .overlay(Circle().stroke(CinemaTheme.amber.opacity(0.6), lineWidth: 1.5))

                        VStack(alignment: .leading, spacing: 4) {
                            HStack(spacing: 8) {
                                Text(app.user?.nickname ?? "夸克用户")
                                    .font(.system(size: 17, weight: .bold))
                                    .foregroundColor(CinemaTheme.ivory)
                                if let mt = app.member?.memberType, !mt.isEmpty {
                                    Text(mt.uppercased())
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(Color(hex: 0x090A0F))
                                        .padding(.horizontal, 7)
                                        .padding(.vertical, 2)
                                        .background(CinemaTheme.amber)
                                        .clipShape(Capsule())
                                }
                            }
                            if let m = app.member, m.totalCapacity > 0 {
                                let pct = min(1.0, max(0.0, Double(m.useCapacity) / Double(m.totalCapacity)))
                                VStack(alignment: .leading, spacing: 5) {
                                    Text("网盘空间：\(JsonHelper.formatBytes(m.useCapacity)) / \(JsonHelper.formatBytes(m.totalCapacity))")
                                        .font(.system(size: 12.5))
                                        .foregroundColor(CinemaTheme.muted)
                                    GeometryReader { geo in
                                        ZStack(alignment: .leading) {
                                            Capsule().fill(Color.white.opacity(0.1))
                                            Capsule().fill(CinemaTheme.amber).frame(width: geo.size.width * CGFloat(pct))
                                        }
                                    }
                                    .frame(width: 280, height: 5)
                                }
                            }
                        }

                        Spacer()

                        if app.quarkLoggedIn {
                            Button {
                                confirmLogout = true
                            } label: {
                                Label("退出登录", systemImage: "rectangle.portrait.and.arrow.right")
                            }
                            .buttonStyle(GlassPillButtonStyle(compact: true))
                        } else {
                            Button {
                                app.cookieSheetProvider = "quark"
                                app.showCookieSheet = true
                            } label: {
                                Label("连接夸克", systemImage: "link")
                            }
                            .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                        }
                    }
                }

                // 115 Cloud Drive Account Card
                sectionCard(title: "115 网盘账号（双云盘共存）") {
                    HStack(spacing: 16) {
                        RemoteImageView(urlString: app.user115?.avatar ?? "", placeholderIcon: "person.fill")
                            .frame(width: 54, height: 54)
                            .clipShape(Circle())
                            .overlay(Circle().stroke(CinemaTheme.amber.opacity(0.6), lineWidth: 1.5))

                        VStack(alignment: .leading, spacing: 4) {
                            HStack(spacing: 8) {
                                Text(app.net115LoggedIn ? (app.user115?.nickname ?? "115 用户") : "未连接 115 网盘")
                                    .font(.system(size: 17, weight: .bold))
                                    .foregroundColor(CinemaTheme.ivory)
                                if let mt = app.member115?.memberType, !mt.isEmpty, app.net115LoggedIn {
                                    Text(mt.uppercased())
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(Color(hex: 0x090A0F))
                                        .padding(.horizontal, 7)
                                        .padding(.vertical, 2)
                                        .background(CinemaTheme.amber)
                                        .clipShape(Capsule())
                                }
                            }
                            if app.net115LoggedIn, let m = app.member115, m.totalCapacity > 0 {
                                Text("115 空间：\(JsonHelper.formatBytes(m.useCapacity)) / \(JsonHelper.formatBytes(m.totalCapacity))")
                                    .font(.system(size: 12.5))
                                    .foregroundColor(CinemaTheme.muted)
                            } else {
                                Text(app.net115LoggedIn
                                     ? "已连接 115 网盘 · 支持 M115 加密原画直链与云端转码流"
                                     : "支持 115 App 扫码或 Cookie 登录，可与夸克网盘同库共存")
                                    .font(.system(size: 12.5))
                                    .foregroundColor(CinemaTheme.muted)
                            }
                        }

                        Spacer()

                        if app.net115LoggedIn {
                            Button {
                                confirmLogout115 = true
                            } label: {
                                Label("断开 115", systemImage: "rectangle.portrait.and.arrow.right")
                            }
                            .buttonStyle(GlassPillButtonStyle(compact: true))
                        } else {
                            Button {
                                app.show115QrSheet = true
                            } label: {
                                Label("扫码连接", systemImage: "qrcode")
                            }
                            .buttonStyle(PrimaryAmberButtonStyle(compact: true))

                            Button {
                                app.cookieSheetProvider = "115"
                                app.showCookieSheet = true
                            } label: {
                                Label("Cookie", systemImage: "key")
                            }
                            .buttonStyle(GlassPillButtonStyle(compact: true))
                        }
                    }
                }

                // Scan Folders Card
                sectionCard(title: "网盘片库目录") {
                    VStack(alignment: .leading, spacing: 12) {
                        if app.scanRoots.isEmpty {
                            Text("尚未指定目录（默认扫描已登录网盘的根目录「全部文件」）")
                                .font(.system(size: 13))
                                .foregroundColor(CinemaTheme.muted)
                        } else {
                            ForEach(app.scanRoots) { root in
                                HStack {
                                    Image(systemName: "folder.fill")
                                        .foregroundColor(CinemaTheme.amber)
                                    Text(root.provider.lowercased() == "115" ? "115" : "夸克")
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(Color(hex: 0x090A0F))
                                        .padding(.horizontal, 6)
                                        .padding(.vertical, 2)
                                        .background(CinemaTheme.amber.opacity(0.9))
                                        .clipShape(Capsule())
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(root.name)
                                            .font(.system(size: 13.5, weight: .semibold))
                                            .foregroundColor(CinemaTheme.ivory)
                                        if !root.path.isEmpty {
                                            Text(root.path)
                                                .font(.system(size: 11.5))
                                                .foregroundColor(CinemaTheme.muted2)
                                        }
                                    }
                                    Spacer()
                                    Button {
                                        app.removeScanRoot(id: root.id)
                                    } label: {
                                        Image(systemName: "trash")
                                            .foregroundColor(CinemaTheme.danger)
                                    }
                                    .buttonStyle(.plain)
                                }
                                .padding(10)
                                .background(CinemaTheme.bg.opacity(0.55))
                                .clipShape(RoundedRectangle(cornerRadius: 8))
                            }
                        }

                        HStack(spacing: 12) {
                            if app.quarkLoggedIn {
                                Button {
                                    app.folderPickerProvider = "quark"
                                    app.showFolderPicker = true
                                } label: {
                                    Label("添加夸克目录", systemImage: "folder.badge.plus")
                                }
                                .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                            }

                            if app.net115LoggedIn {
                                Button {
                                    app.folderPickerProvider = "115"
                                    app.showFolderPicker = true
                                } label: {
                                    Label("添加 115 目录", systemImage: "folder.badge.plus")
                                }
                                .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                            }

                            if app.scanProgress.running {
                                Button {
                                    app.cancelScan()
                                } label: {
                                    Label("停止扫描", systemImage: "stop.circle")
                                }
                                .buttonStyle(GlassPillButtonStyle(compact: true))
                            } else {
                                Button {
                                    app.startScan()
                                } label: {
                                    Label("立即扫描片库", systemImage: "arrow.triangle.2.circlepath")
                                }
                                .buttonStyle(GlassPillButtonStyle(compact: true))
                            }
                        }
                    }
                }

                // Library & Metadata Card
                sectionCard(title: "片库统计与刮削") {
                    VStack(alignment: .leading, spacing: 14) {
                        HStack(spacing: 14) {
                            statBox(label: "总作品数", value: "\(app.items.count)")
                            statBox(label: "电影", value: "\(movieCount)")
                            statBox(label: "剧集", value: "\(tvCount)")
                            statBox(label: "已匹配海报", value: "\(matchedCount)")
                        }

                        Toggle(isOn: Binding(
                            get: { app.autoMatch },
                            set: { app.setAutoMatch($0) }
                        )) {
                            Text("扫描时自动匹配豆瓣 / WMDB 海报、评分与简介")
                                .font(.system(size: 13.5))
                                .foregroundColor(CinemaTheme.text)
                        }
                        .toggleStyle(.switch)

                        Toggle(isOn: Binding(
                            get: { app.preferOriginalStream },
                            set: { app.setPreferOriginalStream($0) }
                        )) {
                            Text("默认优先「原画直链」播放（保留 MKV 内嵌字幕、多音轨与杜比视界原画）")
                                .font(.system(size: 13.5))
                                .foregroundColor(CinemaTheme.text)
                        }
                        .toggleStyle(.switch)

                        Toggle(isOn: Binding(
                            get: { app.autoCloudSync },
                            set: { app.setAutoCloudSync($0) }
                        )) {
                            Text("夸克账号多端云端互通（存入网盘 QuarkBox同步 目录，不含任何 Cookie / Key）")
                                .font(.system(size: 13.5))
                                .foregroundColor(CinemaTheme.text)
                        }
                        .toggleStyle(.switch)

                        HStack(spacing: 12) {
                            Button {
                                Task { await app.cloudSyncNow() }
                            } label: {
                                Label("立即云端同步", systemImage: "icloud.and.arrow.up")
                            }
                            .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                            .disabled(!app.quarkLoggedIn || app.scanProgress.running)
                            Button {
                                app.enrichUnmatched()
                            } label: {
                                Label("补全未匹配海报", systemImage: "wand.and.stars")
                            }
                            .buttonStyle(GlassPillButtonStyle(compact: true))
                            .disabled(app.scanProgress.running)

                            Button {
                                NSWorkspace.shared.open(app.store.dataDir)
                            } label: {
                                Label("在 Finder 中打开数据目录", systemImage: "folder")
                            }
                            .buttonStyle(GlassPillButtonStyle(compact: true))

                            Spacer()

                            Button {
                                confirmClear = true
                            } label: {
                                Text("清空本地片库")
                                    .font(.system(size: 12.5, weight: .medium))
                                    .foregroundColor(CinemaTheme.danger)
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                // TMDB CN Scraper Optimizer Card
                sectionCard(title: "TMDB CN 优化刮削器（免 Host 国内直连）") {
                    VStack(alignment: .leading, spacing: 12) {
                        Toggle(isOn: $preferTmdb) {
                            Text("优先使用 TMDB CN 中文刮削（支持电影合集自动归集与 4x 并发）")
                                .font(.system(size: 13.5))
                                .foregroundColor(CinemaTheme.text)
                        }
                        .toggleStyle(.switch)

                        TextField("TMDB API Key (v3) 或 Read Access Token (v4)", text: $tmdbApiKeyInput)
                            .textFieldStyle(.roundedBorder)
                        HStack(spacing: 10) {
                            TextField("API Base (https://api.tmdb.org/3)", text: $tmdbApiBaseInput)
                                .textFieldStyle(.roundedBorder)
                            TextField("Image Base (https://image.tmdb.org/t/p/w500)", text: $tmdbImageBaseInput)
                                .textFieldStyle(.roundedBorder)
                        }
                        if !tmdbStatusMsg.isEmpty {
                            Text(tmdbStatusMsg)
                                .font(.system(size: 12))
                                .foregroundColor(tmdbStatusMsg.contains("成功") ? CinemaTheme.success : CinemaTheme.amber)
                        }
                        HStack(spacing: 12) {
                            Button("保存 TMDB 设置") {
                                invalidateTmdbTest()
                                app.store.config.tmdbApiKey = tmdbApiKeyInput.trimmingCharacters(in: .whitespacesAndNewlines)
                                app.store.config.tmdbApiBase = tmdbApiBaseInput.trimmingCharacters(in: .whitespacesAndNewlines)
                                app.store.config.tmdbImageBase = tmdbImageBaseInput.trimmingCharacters(in: .whitespacesAndNewlines)
                                app.store.config.preferTmdbScraper = preferTmdb
                                app.store.saveConfig()
                                tmdbStatusMsg = "已保存 TMDB 配置"
                            }
                            .buttonStyle(PrimaryAmberButtonStyle(compact: true))

                            Button(testingTmdb ? "测试中…" : "测试连通性", action: testTmdb)
                            .buttonStyle(GlassPillButtonStyle(compact: true))
                            .disabled(testingTmdb)
                        }
                    }
                    .onAppear {
                        tmdbApiKeyInput = app.store.config.tmdbApiKey
                        tmdbApiBaseInput = app.store.config.tmdbApiBase
                        tmdbImageBaseInput = app.store.config.tmdbImageBase
                        preferTmdb = app.store.config.preferTmdbScraper
                    }
                    .onChange(of: tmdbSnapshot) { _ in invalidateTmdbTest() }
                    .onDisappear(perform: invalidateTmdbTest)
                }

                // Native Engine & Auto-Update Info Card
                sectionCard(title: "软件版本与更新") {
                    HStack(alignment: .center, spacing: 16) {
                        let pendingUpd = app.latestDetectedUpdate
                        let hasPendingUpd = pendingUpd?.hasUpdate == true
                        VStack(alignment: .leading, spacing: 6) {
                            Text("QuarkBox v\(UpdateService.currentVersion) · Apple Silicon 原生架构（SwiftUI + AppKit + libmpv VideoToolbox）")
                                .font(.system(size: 13.5, weight: .semibold))
                                .foregroundColor(CinemaTheme.ivory)
                            Text(hasPendingUpd
                                 ? "发现新版本 v\(pendingUpd!.latestVersion)，点击右侧按钮一键下载校验并更新，保留全部片库与登录数据。"
                                 : "从 GitHub Releases 自动检查最新版本，确认后一键下载校验并更新，保留全部片库与登录数据。")
                                .font(.system(size: 12.5))
                                .foregroundColor(hasPendingUpd ? CinemaTheme.amberBright : CinemaTheme.muted)
                            Text("数据目录：\(app.store.dataDir.path)")
                                .font(.system(size: 11.5))
                                .foregroundColor(CinemaTheme.muted2)
                        }
                        Spacer()
                        Button {
                            if let upd = pendingUpd, upd.hasUpdate {
                                app.availableUpdate = upd
                            } else {
                                app.checkForUpdate()
                            }
                        } label: {
                            if app.checkingUpdate {
                                Label("检查中…", systemImage: "hourglass")
                            } else if hasPendingUpd {
                                Label("更新 v\(pendingUpd!.latestVersion)", systemImage: "arrow.down.circle.fill")
                            } else {
                                Label("检查更新", systemImage: "arrow.down.circle")
                            }
                        }
                        .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                        .disabled(app.checkingUpdate)
                    }
                }
            }
            .padding(.horizontal, 36)
            .padding(.top, 84)
            .padding(.bottom, 56)
            .frame(maxWidth: 920, alignment: .leading)
        }
        .background(CinemaTheme.bg)
        .alert("确认清空本地片库？", isPresented: $confirmClear) {
            Button("取消", role: .cancel) {}
            Button("清空", role: .destructive) { app.clearLibrary() }
        } message: {
            Text("仅清空本地索引缓存，不会删除您夸克网盘中的任何视频文件。")
        }
        .alert("确认退出当前夸克账号？", isPresented: $confirmLogout) {
            Button("取消", role: .cancel) {}
            Button("退出登录", role: .destructive) { app.logout() }
        } message: {
            Text("退出后需要重新扫码或输入 Cookie 登录。")
        }
        .alert("确认断开 115 网盘？", isPresented: $confirmLogout115) {
            Button("取消", role: .cancel) {}
            Button("断开连接", role: .destructive) { app.logout115() }
        } message: {
            Text("断开后将移除 115 同步目录，本地已缓存的夸克片库不受影响。")
        }
    }

    private func sectionCard<Content: View>(title: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(title)
                .font(.system(size: 15, weight: .bold))
                .foregroundColor(CinemaTheme.amber)
            content()
        }
        .padding(20)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(CinemaTheme.surface)
        .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 16, style: .continuous)
                .stroke(CinemaTheme.line, lineWidth: 1)
        )
    }

    private func statBox(label: String, value: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(value)
                .font(.system(size: 22, weight: .bold, design: .rounded))
                .foregroundColor(CinemaTheme.ivory)
            Text(label)
                .font(.system(size: 12))
                .foregroundColor(CinemaTheme.muted)
        }
        .padding(.vertical, 12)
        .padding(.horizontal, 16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(CinemaTheme.bg.opacity(0.6))
        .clipShape(RoundedRectangle(cornerRadius: 10))
    }
}
