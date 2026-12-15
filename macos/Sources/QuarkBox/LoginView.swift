import SwiftUI
import AppKit
import QuarkBoxCore

struct LoginView: View {
    @EnvironmentObject var app: AppState

    @State private var provider: String = "quark" // "quark" | "115"
    @State private var qrImage: NSImage?
    @State private var statusText: String = "正在获取登录二维码…"
    @State private var isExpired: Bool = false
    @State private var remainingSec: Int = 300
    @State private var loadingQr: Bool = true
    @State private var pollTask: Task<Void, Never>?

    private var is115: Bool { provider == "115" }

    var body: some View {
        ZStack {
            CinemaTheme.bg.ignoresSafeArea()
            RadialGradient(
                colors: [CinemaTheme.amber.opacity(0.14), Color.clear],
                center: .topLeading,
                startRadius: 20,
                endRadius: 620
            )
            .ignoresSafeArea()

            HStack(spacing: 56) {
                // Left Hero Branding
                VStack(alignment: .leading, spacing: 20) {
                    HStack(spacing: 12) {
                        BrandMarkView(size: 40)
                        VStack(alignment: .leading, spacing: 2) {
                            Text("QuarkBox")
                                .font(.system(size: 26, weight: .bold, design: .rounded))
                                .foregroundColor(CinemaTheme.ivory)
                            Text("MACOS APPLE SILICON NATIVE")
                                .font(.system(size: 10.5, weight: .semibold))
                                .tracking(2.0)
                                .foregroundColor(CinemaTheme.amber)
                        }
                    }

                    Text("夸克 · 115 双网盘\n私人杜比影院")
                        .font(.system(size: 38, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                        .lineSpacing(6)

                    Text("纯原生 SwiftUI + libmpv 硬件解码，专为 Apple Silicon 打造。支持夸克与 115 双网盘共存、原画直链内嵌字幕、本地手动改名锁定及 4K HDR 杜比视界流畅播放。")
                        .font(.system(size: 14.5))
                        .foregroundColor(CinemaTheme.muted)
                        .lineSpacing(5)
                        .frame(maxWidth: 400, alignment: .leading)

                    VStack(alignment: .leading, spacing: 10) {
                        featureRow(icon: "cpu", text: "M1/M2/M3/M4 VideoToolbox 零负担硬解 4K HDR")
                        featureRow(icon: "captions.bubble", text: "原生 libass 字幕渲染，支持云端/内挂/本地拖拽")
                        featureRow(icon: "sparkles.tv", text: "智能识别剧集分季、豆瓣海报与断点续播")
                    }
                    .padding(.top, 6)
                }
                .frame(maxWidth: 420)

                // Right QR Card
                VStack(spacing: 16) {
                    HStack(spacing: 8) {
                        Button("夸克网盘") {
                            if provider != "quark" {
                                provider = "quark"
                                startQrFlow()
                            }
                        }
                        .buttonStyle(GlassPillButtonStyle(active: !is115, compact: true))

                        Button("115 网盘") {
                            if provider != "115" {
                                provider = "115"
                                startQrFlow()
                            }
                        }
                        .buttonStyle(GlassPillButtonStyle(active: is115, compact: true))
                    }

                    Text(is115 ? "115 App 扫码登录" : "夸克 App 扫码登录")
                        .font(.system(size: 18, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)

                    ZStack {
                        RoundedRectangle(cornerRadius: 16, style: .continuous)
                            .fill(Color.white)
                            .frame(width: 224, height: 224)

                        if let img = qrImage {
                            Image(nsImage: img)
                                .interpolation(.none)
                                .resizable()
                                .scaledToFit()
                                .frame(width: 196, height: 196)
                                .opacity(isExpired ? 0.18 : 1.0)
                        } else if loadingQr {
                            ProgressView()
                                .scaleEffect(1.1)
                                .tint(Color.black)
                        }

                        if isExpired {
                            VStack(spacing: 10) {
                                Text("二维码已失效")
                                    .font(.system(size: 14, weight: .bold))
                                    .foregroundColor(.black)
                                Button("点击刷新") {
                                    startQrFlow()
                                }
                                .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                            }
                        }
                    }
                    .shadow(color: Color.black.opacity(0.45), radius: 20, y: 8)

                    VStack(spacing: 4) {
                        Text(statusText)
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundColor(isExpired ? CinemaTheme.danger : CinemaTheme.amber)
                        if !isExpired && qrImage != nil {
                            Text("打开手机\(is115 ? " 115 " : "夸克") App 扫一扫 · 剩余 \(remainingSec)s")
                                .font(.system(size: 12))
                                .foregroundColor(CinemaTheme.muted2)
                        }
                    }

                    Divider().background(CinemaTheme.line)

                    HStack(spacing: 12) {
                        Button {
                            startQrFlow()
                        } label: {
                            Label("刷新二维码", systemImage: "arrow.clockwise")
                        }
                        .buttonStyle(GlassPillButtonStyle(compact: true))

                        Button {
                            app.cookieSheetProvider = provider
                            app.showCookieSheet = true
                        } label: {
                            Label("Cookie 登录", systemImage: "key")
                        }
                        .buttonStyle(GlassPillButtonStyle(compact: true))
                    }
                }
                .padding(32)
                .frame(width: 340)
                .background(
                    RoundedRectangle(cornerRadius: 22, style: .continuous)
                        .fill(CinemaTheme.surface)
                )
                .overlay(
                    RoundedRectangle(cornerRadius: 22, style: .continuous)
                        .stroke(CinemaTheme.lineStrong, lineWidth: 1)
                )
            }
            .padding(48)
        }
        .onAppear { startQrFlow() }
        .onDisappear { pollTask?.cancel() }
    }

    private func featureRow(icon: String, text: String) -> some View {
        HStack(spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 13, weight: .semibold))
                .foregroundColor(CinemaTheme.amber)
                .frame(width: 24, height: 24)
                .background(CinemaTheme.amberSoft)
                .clipShape(Circle())
            Text(text)
                .font(.system(size: 13.5))
                .foregroundColor(CinemaTheme.text.opacity(0.9))
        }
    }

    private func startQrFlow() {
        pollTask?.cancel()
        loadingQr = true
        isExpired = false
        qrImage = nil
        let targetProvider = provider
        statusText = targetProvider == "115" ? "正在获取 115 登录二维码…" : "正在获取夸克登录二维码…"

        pollTask = Task {
            do {
                if targetProvider == "115" {
                    let session = try await app.net115.startQrLogin()
                    guard !Task.isCancelled else { return }
                    let img = CinemaTheme.generateQRCode(from: session.qrUrl)
                    await MainActor.run {
                        self.qrImage = img
                        self.loadingQr = false
                        self.statusText = "等待手机 115 App 扫码确认…"
                    }

                    while !Task.isCancelled {
                        let left = Int((session.expiresAt - JsonHelper.nowMs()) / 1000)
                        if left <= 0 {
                            await MainActor.run {
                                self.isExpired = true
                                self.remainingSec = 0
                                self.statusText = "二维码已过期，请刷新"
                            }
                            break
                        }
                        await MainActor.run { self.remainingSec = left }

                        let res = await app.net115.pollQrLogin(session)
                        guard !Task.isCancelled else { return }

                        if res.status == "success" {
                            await MainActor.run {
                                self.statusText = "登录成功，正在进入影院…"
                                app.onLoginSuccess(provider: "115")
                            }
                            break
                        } else if res.status == "expired" || res.status == "failed" {
                            await MainActor.run {
                                self.isExpired = true
                                self.statusText = res.message
                            }
                            break
                        } else {
                            await MainActor.run { self.statusText = res.message }
                        }
                        try? await Task.sleep(nanoseconds: 2_000_000_000)
                    }
                    return
                }

                let session = try await app.quark.startQrLogin()
                guard !Task.isCancelled else { return }
                let img = CinemaTheme.generateQRCode(from: session.qrUrl)
                await MainActor.run {
                    self.qrImage = img
                    self.loadingQr = false
                    self.statusText = "等待手机扫码确认…"
                }

                while !Task.isCancelled {
                    let left = Int((session.expiresAt - JsonHelper.nowMs()) / 1000)
                    if left <= 0 {
                        await MainActor.run {
                            self.isExpired = true
                            self.remainingSec = 0
                            self.statusText = "二维码已过期，请刷新"
                        }
                        break
                    }
                    await MainActor.run { self.remainingSec = left }

                    let res = await app.quark.pollQrLogin(token: session.token)
                    guard !Task.isCancelled else { return }

                    if res.status == "success" {
                        await MainActor.run {
                            self.statusText = "登录成功，正在进入影院…"
                            app.onLoginSuccess(provider: "quark")
                        }
                        break
                    } else if res.status == "expired" || res.status == "failed" {
                        await MainActor.run {
                            self.isExpired = true
                            self.statusText = res.message
                        }
                        break
                    } else {
                        await MainActor.run { self.statusText = res.message }
                    }
                    try? await Task.sleep(nanoseconds: 2_000_000_000)
                }
            } catch {
                guard !Task.isCancelled else { return }
                await MainActor.run {
                    self.loadingQr = false
                    self.isExpired = true
                    self.statusText = "获取失败：\(error.localizedDescription)"
                }
            }
        }
    }
}
