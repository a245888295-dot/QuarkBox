import SwiftUI
import AppKit

final class AppDelegate: NSObject, NSApplicationDelegate {
    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
        DispatchQueue.main.async {
            for win in NSApp.windows {
                win.titlebarAppearsTransparent = true
                win.titleVisibility = .hidden
                win.backgroundColor = CinemaTheme.nsBg
                win.isMovableByWindowBackground = false
            }
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}

@main
struct QuarkBoxApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    @StateObject private var app = AppState()

    var body: some Scene {
        WindowGroup("QuarkBox") {
            RootShellView()
                .environmentObject(app)
                .preferredColorScheme(.dark)
                .frame(minWidth: 1024, minHeight: 660)
                .task {
                    await app.bootstrap()
                }
        }
        .windowStyle(.hiddenTitleBar)
        .defaultSize(width: 1360, height: 860)
        .commands {
            CommandGroup(after: .appInfo) {
                Button("检查更新…") {
                    app.checkForUpdate()
                }
            }
            CommandGroup(after: .textEditing) {
                Button("搜索片库") {
                    if app.isLoggedIn && app.playingSession == nil {
                        app.showSearch.toggle()
                    }
                }
                .keyboardShortcut("k", modifiers: .command)

                Button("扫描夸克网盘") {
                    if app.isLoggedIn { app.startScan() }
                }
                .keyboardShortcut("r", modifiers: .command)
            }
        }
    }
}

struct RootShellView: View {
    @EnvironmentObject var app: AppState

    var body: some View {
        ZStack {
            CinemaTheme.bg.ignoresSafeArea()

            if let session = app.playingSession {
                PlayerView(session: session)
                    .id(session.file.fid)
                    .transition(.opacity)
            } else if !app.isLoggedIn {
                LoginView()
                    .transition(.opacity)
            } else {
                ZStack(alignment: .top) {
                    Group {
                        if let detail = app.selectedItem {
                            DetailView(item: detail)
                                .id("detail-\(detail.id)")
                                .transition(.opacity.combined(with: .scale(scale: 0.975)).combined(with: .offset(y: 12)))
                        } else {
                            switch app.activeTab {
                            case .home:
                                HomeView()
                                    .transition(.opacity.combined(with: .offset(y: 10)))
                            case .library:
                                LibraryView()
                                    .transition(.opacity.combined(with: .offset(y: 10)))
                            case .settings:
                                SettingsView()
                                    .transition(.opacity.combined(with: .offset(y: 10)))
                            }
                        }
                    }
                    .animation(.spring(response: 0.34, dampingFraction: 0.86), value: app.selectedItem?.id)
                    .animation(.easeOut(duration: 0.24), value: app.activeTab)

                    floatingTopBar
                }
                .transition(.opacity)
            }

            if app.showSearch {
                SearchOverlayView()
                    .transition(.opacity.combined(with: .scale(scale: 0.96)))
            }

            // Global Toast
            if !app.toastMessage.isEmpty && app.playingSession == nil {
                VStack {
                    Spacer()
                    Text(app.toastMessage)
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundColor(CinemaTheme.ivory)
                        .padding(.horizontal, 18)
                        .padding(.vertical, 10)
                        .background(CinemaTheme.surfaceElevated)
                        .clipShape(Capsule())
                        .overlay(Capsule().stroke(CinemaTheme.amber.opacity(0.5), lineWidth: 1))
                        .shadow(color: Color.black.opacity(0.5), radius: 14, y: 6)
                        .padding(.bottom, 28)
                }
                .allowsHitTesting(false)
                .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .animation(.easeOut(duration: 0.24), value: app.playingSession != nil)
        .animation(.easeOut(duration: 0.2), value: app.showSearch)
        .animation(.spring(response: 0.32, dampingFraction: 0.85), value: app.toastMessage)
        .sheet(isPresented: $app.showCookieSheet) {
            CookieLoginSheet(provider: app.cookieSheetProvider).environmentObject(app)
        }
        .sheet(isPresented: $app.show115QrSheet) {
            Qr115LoginSheet().environmentObject(app)
        }
        .sheet(isPresented: $app.showFolderPicker) {
            FolderPickerSheet(provider: app.folderPickerProvider).environmentObject(app)
        }
        .sheet(item: $app.rematchTarget) { target in
            RematchSheet(target: target).environmentObject(app)
        }
        .sheet(item: $app.availableUpdate) { info in
            UpdatePromptSheet(info: info).environmentObject(app)
        }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            app.checkUpdateOnForegroundIfNeeded()
        }
    }

    private var floatingTopBar: some View {
        HStack(spacing: 18) {
            // Leave room for macOS traffic light buttons
            Spacer().frame(width: 66)

            HStack(spacing: 10) {
                BrandMarkView(size: 26)
                Text("QuarkBox")
                    .font(.system(size: 16, weight: .bold, design: .rounded))
                    .foregroundColor(CinemaTheme.ivory)
            }
            .onTapGesture {
                app.selectedItem = nil
                app.activeTab = .home
            }

            HStack(spacing: 6) {
                ForEach(AppTab.allCases, id: \.self) { tab in
                    let active = app.selectedItem == nil && app.activeTab == tab
                    Button(tab.rawValue) {
                        app.selectedItem = nil
                        app.activeTab = tab
                    }
                    .buttonStyle(GlassPillButtonStyle(active: active, compact: true))
                }
            }
            .padding(.leading, 10)

            Spacer()

            if let upd = app.latestDetectedUpdate, upd.hasUpdate {
                Button {
                    app.availableUpdate = upd
                } label: {
                    Label("新版本 v\(upd.latestVersion)", systemImage: "arrow.down.circle.fill")
                }
                .buttonStyle(PrimaryAmberButtonStyle(compact: true))
            }

            if app.scanProgress.running {
                HStack(spacing: 8) {
                    ProgressView().scaleEffect(0.65).tint(CinemaTheme.amber)
                    Text("\(app.scanProgress.phase) \(app.scanProgress.detail)")
                        .font(.system(size: 12))
                        .foregroundColor(CinemaTheme.amber)
                        .lineLimit(1)
                        .frame(maxWidth: 220, alignment: .leading)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 5)
                .background(CinemaTheme.amberSoft)
                .clipShape(Capsule())
            }

            Button {
                app.showSearch = true
            } label: {
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                    Text("搜索 ⌘K")
                }
            }
            .buttonStyle(GlassPillButtonStyle(compact: true))

            Button {
                if app.scanProgress.running { app.cancelScan() } else { app.startScan() }
            } label: {
                Label(app.scanProgress.running ? "停止" : "同步网盘", systemImage: app.scanProgress.running ? "stop.fill" : "arrow.triangle.2.circlepath")
            }
            .buttonStyle(GlassPillButtonStyle(compact: true))
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 12)
        .background(
            LinearGradient(
                colors: [CinemaTheme.bg.opacity(0.92), CinemaTheme.bg.opacity(0.65), Color.clear],
                startPoint: .top,
                endPoint: .bottom
            )
        )
    }
}
