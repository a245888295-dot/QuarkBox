import SwiftUI
import QuarkBoxCore

@main
public struct QuarkBoxIOSApp: App {
    @StateObject private var app = AppStateIOS()

    public init() {}

    public var body: some Scene {
        WindowGroup {
            RootIOSView()
                .environmentObject(app)
                .preferredColorScheme(.dark)
                .tint(CinemaTheme.amber)
        }
    }
}

struct RootIOSView: View {
    @EnvironmentObject var app: AppStateIOS
    @Environment(\.horizontalSizeClass) private var hSize
    @Environment(\.scenePhase) private var scenePhase

    var body: some View {
        ZStack(alignment: .bottom) {
            if hSize == .regular {
                // iPadOS wide cinema sidebar navigation
                NavigationSplitView {
                    List(IOSTab.allCases, selection: Binding(
                        get: { app.activeTab },
                        set: { if let v = $0 { app.activeTab = v } }
                    )) { tab in
                        HStack {
                            Label(tab.rawValue, systemImage: tab.icon)
                            if tab == .settings && app.latestDetectedUpdate != nil {
                                Spacer()
                                Text("新")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(CinemaTheme.bg)
                                    .padding(.horizontal, 6)
                                    .padding(.vertical, 2)
                                    .background(CinemaTheme.amber)
                                    .clipShape(Capsule())
                            }
                        }
                        .tag(tab)
                    }
                    .navigationTitle("QuarkBox")
                    .scrollContentBackground(.hidden)
                    .background(CinemaTheme.surface)
                } detail: {
                    tabContent(for: app.activeTab)
                }
                .background(CinemaTheme.bg)
            } else {
                // iPhone compact Obsidian TabView
                TabView(selection: $app.activeTab) {
                    ForEach(IOSTab.allCases) { tab in
                        let updBadge: String? = (tab == .settings && app.latestDetectedUpdate != nil) ? "新" : nil
                        tabContent(for: tab)
                            .tabItem {
                                Label(tab.rawValue, systemImage: tab.icon)
                            }
                            .badge(updBadge)
                            .tag(tab)
                    }
                }
                .tint(CinemaTheme.amber)
            }

            if let msg = app.toastMessage {
                Text(msg)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundColor(CinemaTheme.ivory)
                    .padding(.horizontal, 18)
                    .padding(.vertical, 10)
                    .background(CinemaTheme.surfaceElevated.opacity(0.95))
                    .clipShape(Capsule())
                    .overlay(Capsule().stroke(CinemaTheme.amber.opacity(0.55), lineWidth: 1))
                    .shadow(color: Color.black.opacity(0.5), radius: 14, y: 6)
                    .padding(.bottom, hSize == .regular ? 28 : 66)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
                    .allowsHitTesting(false)
            }
        }
        .sheet(isPresented: $app.showLoginSheet) {
            LoginSheetIOS(initialProvider: app.loginInitialProvider)
                .environmentObject(app)
        }
        .fullScreenCover(item: $app.playingSession) { session in
            PlayerViewIOS(session: session)
                .environmentObject(app)
        }
        .sheet(item: $app.updateInfo) { info in
            UpdateSheetIOS(info: info) {
                app.updateInfo = nil
            }
            .presentationDetents([.medium, .large])
        }
        .onChange(of: scenePhase) { newPhase in
            if newPhase == .active {
                app.checkUpdateOnForegroundIfNeeded()
            }
        }
    }

    @ViewBuilder
    private func tabContent(for tab: IOSTab) -> some View {
        NavigationStack {
            switch tab {
            case .home: HomeViewIOS()
            case .library: LibraryViewIOS()
            case .cloud: CloudBrowserViewIOS()
            case .settings: SettingsViewIOS()
            }
        }
    }
}

struct UpdateSheetIOS: View {
    let info: AppUpdateInfo
    let onDismiss: () -> Void

    private var isDirectIpa: Bool {
        info.assetUrl.lowercased().hasSuffix(".ipa")
    }

    var body: some View {
        NavigationStack {
            VStack(alignment: .leading, spacing: 14) {
                HStack(spacing: 10) {
                    Text("发现新版本")
                        .font(.system(size: 20, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                    Text("v\(info.currentVersion) → v\(info.latestVersion)")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(CinemaTheme.amberBright)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(CinemaTheme.amberSoft)
                        .clipShape(Capsule())
                    Spacer()
                }

                VStack(alignment: .leading, spacing: 4) {
                    Text(info.releaseName)
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundColor(CinemaTheme.text)
                        .lineLimit(2)
                    if !info.assetName.isEmpty {
                        let sizeStr = info.assetSize > 0 ? " · \(JsonHelper.formatBytes(info.assetSize))" : ""
                        Text("\(info.assetName)\(sizeStr)")
                            .font(.system(size: 12))
                            .foregroundColor(isDirectIpa ? CinemaTheme.amber : CinemaTheme.muted)
                    }
                }

                ScrollView {
                    Text(info.releaseNotes.isEmpty
                         ? "本次更新包含功能升级与体验优化。若下载了 .ipa 安装包，可通过巨魔 TrollStore / AltStore / SideStore / Sideloadly 直接覆盖安装。"
                         : info.releaseNotes)
                        .font(.system(size: 13))
                        .foregroundColor(CinemaTheme.text)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(12)
                }
                .background(CinemaTheme.bg)
                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).stroke(CinemaTheme.line, lineWidth: 1))

                Button {
                    let target = !info.assetUrl.isEmpty ? info.assetUrl : info.htmlUrl
                    UpdateServiceIOS.openReleasePage(target)
                } label: {
                    HStack {
                        Image(systemName: isDirectIpa ? "arrow.down.app.fill" : "arrow.up.right.square.fill")
                        Text(isDirectIpa ? "直接下载 .ipa 安装包" : "前往下载最新版本")
                    }
                    .font(.system(size: 15, weight: .bold))
                    .foregroundColor(CinemaTheme.bg)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 13)
                    .background(CinemaTheme.amber)
                    .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                }

                HStack(spacing: 12) {
                    Button {
                        UpdateServiceIOS.openReleasePage(info.htmlUrl)
                    } label: {
                        Text("前往 GitHub 发布页")
                            .font(.system(size: 13.5, weight: .semibold))
                            .foregroundColor(CinemaTheme.ivory)
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 10)
                            .background(CinemaTheme.surfaceElevated)
                            .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                    }

                    Button {
                        onDismiss()
                    } label: {
                        Text("暂不更新")
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundColor(CinemaTheme.muted)
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 10)
                            .background(CinemaTheme.surfaceElevated)
                            .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                    }
                }
            }
            .padding(20)
            .background(CinemaTheme.surface.ignoresSafeArea())
            .navigationBarTitleDisplayMode(.inline)
        }
    }
}
