import SwiftUI
import AppKit
import UniformTypeIdentifiers
import QuarkBoxCore

private struct CenterFeedbackState: Equatable {
    let id = UUID()
    let icon: String
    let label: String
}

private struct PulsingCinemaDots: View {
    @State private var pulse = false

    var body: some View {
        HStack(spacing: 6) {
            ForEach(0..<3, id: \.self) { idx in
                Circle()
                    .fill(CinemaTheme.amber)
                    .frame(width: 8, height: 8)
                    .scaleEffect(pulse ? 1.15 : 0.72)
                    .opacity(pulse ? 1.0 : 0.3)
                    .animation(
                        .easeInOut(duration: 0.55)
                            .repeatForever(autoreverses: true)
                            .delay(Double(idx) * 0.16),
                        value: pulse
                    )
            }
        }
        .onAppear { pulse = true }
    }
}

struct PlayerView: View {
    @EnvironmentObject var app: AppState
    let session: PlaybackSession

    enum ActivePopup: Equatable {
        case none, quality, subtitle, speed, audio, settings, episodes
    }

    @StateObject private var engine = MpvPlayerEngine()

    @State private var currentItem: MediaItem
    @State private var currentFile: MediaFile
    @State private var streamInfo: PlayStreamInfo?
    @State private var currentVariant: VideoVariant?

    @State private var loadingText: String = "正在获取夸克视频流…"
    @State private var errorMessage: String = ""
    @State private var playerToast: String = ""
    @State private var toastWorkItem: DispatchWorkItem?

    // Playback state polled cleanly from libmpv
    @State private var timePos: Double = 0
    @State private var duration: Double = 0
    @State private var cacheTime: Double = 0
    @State private var isPaused: Bool = false
    @State private var isBuffering: Bool = true
    @State private var volume: Double = 100
    @State private var isMuted: Bool = false
    @State private var speed: Double = 1.0
    @State private var vidBrightness: Double = 0
    @State private var vidContrast: Double = 0
    @State private var vidSaturation: Double = 0
    @State private var vidGamma: Double = 0
    @State private var aspectMode: String = "auto"
    @State private var hwdecEnabled: Bool = true
    @State private var statsVisible: Bool = false
    @State private var statsText: String = "正在读取媒体流参数…"
    @State private var statsPollCount: Int = 0
    @State private var tracks: [MpvTrackInfo] = []
    @State private var clockText: String = PlayerView.currentClock()

    // Subtitles
    @State private var cloudSubs: [SubtitleTrack] = []
    @State private var onlineSubs: [OnlineSubtitleCandidate] = []
    @State private var activeCloudSubFid: String = ""
    @State private var activeOnlineSubUrl: String = ""
    @State private var activeExternalSubPath: String = ""
    @State private var externalSubIsAutoOnline: Bool = false
    @State private var userManualSubOverride: Bool = false
    @State private var detectedHardsub: Bool = false
    @State private var hardsubGuardRunning: Bool = false
    @State private var onlineSubSearched: Bool = false
    @State private var onlineSubSearching: Bool = false
    @State private var subEnabled: Bool = true
    @State private var subScale: Double = 1.0
    @State private var subDelay: Double = 0.0
    @State private var subPos: Double = 100
    @State private var subAlignX: String = "center"
    @State private var hoveringSubtitle = false
    @State private var subtitleDragStart: (pos: Double, alignment: Int)?
    @State private var subtitleDragAnchorIndex: Int?

    // HUD & cinema micro-interactions
    @State private var hudVisible: Bool = true
    @State private var activePopup: ActivePopup = .none
    @State private var isDraggingSeek: Bool = false
    @State private var isHoveringSeek: Bool = false
    @State private var dragSeekPos: Double = 0
    @State private var hoverSeekRatio: Double?
    @State private var activeProxyUrl: String?
    @State private var subtitleRevision = 0
    @State private var audioRevision = 0
    @State private var pendingAudioKey: String?
    @State private var audioRecheckAt: Int64 = 0
    @State private var loadGeneration: Int = 0
    @State private var lastProgressSaveMs: Int64 = 0
    @State private var eofHandled: Bool = false
    @State private var hideHudWorkItem: DispatchWorkItem?
    @State private var keyMonitor: Any?

    @State private var centerFeedback: CenterFeedbackState?
    @State private var centerFeedbackWork: DispatchWorkItem?
    @State private var showVolHud: Bool = false
    @State private var volHudWork: DispatchWorkItem?

    private let pollTimer = Timer.publish(every: 0.25, on: .main, in: .common).autoconnect()

    init(session: PlaybackSession) {
        self.session = session
        _currentItem = State(initialValue: session.item)
        _currentFile = State(initialValue: session.file)
    }

    private static func currentClock() -> String {
        let f = DateFormatter()
        f.dateFormat = "HH:mm"
        return f.string(from: Date())
    }

    private var audioTracks: [MpvTrackInfo] { tracks.filter { $0.type == "audio" } }
    private var mpvSubTracks: [MpvTrackInfo] { tracks.filter { $0.type == "sub" } }
    private var isExternalSubtitleActive: Bool {
        subEnabled && (!activeExternalSubPath.isEmpty || mpvSubTracks.first(where: { $0.selected })?.external == true)
    }
    private var showEpisodeDrawer: Bool { activePopup == .episodes }
    private var showControls: Bool { hudVisible || activePopup != .none || isPaused }

    var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()

            if engine.isReady {
                MpvVideoRepresentable(engine: engine)
                    .ignoresSafeArea()
                    .onTapGesture(count: 2) {
                        toggleFullscreen()
                    }
                    .onTapGesture(count: 1) {
                        if activePopup != .none {
                            withAnimation(.easeOut(duration: 0.18)) { activePopup = .none }
                        } else {
                            togglePlayPauseWithFeedback()
                        }
                    }
                if isExternalSubtitleActive && activePopup == .none && !showEpisodeDrawer {
                    subtitleDragArea
                }
            } else {
                missingMpvView
            }

            // Pulsing Amber Cinema Loader
            if !loadingText.isEmpty && errorMessage.isEmpty && engine.isReady {
                HStack(spacing: 14) {
                    PulsingCinemaDots()
                    Text(loadingText)
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundColor(CinemaTheme.ivory)
                }
                .padding(.horizontal, 24)
                .padding(.vertical, 16)
                .background(CinemaTheme.surface.opacity(0.9))
                .clipShape(Capsule())
                .overlay(Capsule().stroke(CinemaTheme.amber.opacity(0.42), lineWidth: 1))
                .shadow(color: Color.black.opacity(0.6), radius: 24, y: 8)
                .transition(.opacity.combined(with: .scale(scale: 0.92)))
            }

            // Center Play/Pause & Seek Micro-Interaction Badge
            if let fb = centerFeedback {
                HStack(spacing: 10) {
                    Image(systemName: fb.icon)
                        .font(.system(size: 24, weight: .bold))
                        .foregroundColor(CinemaTheme.amber)
                    Text(fb.label)
                        .font(.system(size: 15, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                }
                .padding(.horizontal, 24)
                .frame(height: 76)
                .background(CinemaTheme.surface.opacity(0.86))
                .clipShape(Capsule())
                .overlay(Capsule().stroke(CinemaTheme.amber.opacity(0.55), lineWidth: 1.2))
                .shadow(color: Color.black.opacity(0.6), radius: 26, y: 8)
                .allowsHitTesting(false)
                .transition(.opacity.combined(with: .scale(scale: 0.8)))
                .id(fb.id)
            }

            // Top-center Animated Volume HUD Capsule
            if showVolHud {
                VStack {
                    HStack(spacing: 10) {
                        Image(systemName: (isMuted || volume <= 0.1) ? "speaker.slash.fill" : "speaker.wave.2.fill")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(CinemaTheme.amber)
                        GeometryReader { geo in
                            let pct = isMuted ? 0.0 : max(0.0, min(1.0, volume / 100.0))
                            ZStack(alignment: .leading) {
                                Capsule().fill(Color.white.opacity(0.2))
                                Capsule().fill(CinemaTheme.amber)
                                    .frame(width: geo.size.width * CGFloat(pct))
                            }
                        }
                        .frame(width: 112, height: 5)
                        Text(isMuted ? "静音" : "\(Int(volume.rounded()))%")
                            .font(.system(size: 12, weight: .bold, design: .monospaced))
                            .foregroundColor(CinemaTheme.ivory)
                            .frame(width: 38, alignment: .trailing)
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 9)
                    .background(CinemaTheme.surface.opacity(0.9))
                    .clipShape(Capsule())
                    .overlay(Capsule().stroke(CinemaTheme.lineStrong, lineWidth: 1))
                    .shadow(color: Color.black.opacity(0.5), radius: 16, y: 6)
                    .padding(.top, 76)
                    Spacer()
                }
                .allowsHitTesting(false)
                .transition(.opacity.combined(with: .offset(y: -8)))
            }

            // Error overlay
            if !errorMessage.isEmpty {
                VStack(spacing: 14) {
                    Image(systemName: "exclamationmark.triangle.fill")
                        .font(.system(size: 32))
                        .foregroundColor(CinemaTheme.danger)
                    Text("播放失败")
                        .font(.system(size: 18, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                    Text(errorMessage)
                        .font(.system(size: 13))
                        .foregroundColor(CinemaTheme.muted)
                        .multilineTextAlignment(.center)
                        .frame(maxWidth: 420)
                    HStack(spacing: 12) {
                        Button("重试") { openMedia(item: currentItem, file: currentFile) }
                            .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                        Button("返回片库") { closeAndCleanup() }
                            .buttonStyle(GlassPillButtonStyle(compact: true))
                    }
                }
                .padding(28)
                .background(CinemaTheme.surface.opacity(0.96))
                .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
            }

            // Animated Toast inside player
            if !playerToast.isEmpty {
                VStack {
                    Spacer()
                    HStack {
                        Text(playerToast)
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundColor(CinemaTheme.amber)
                            .padding(.horizontal, 16)
                            .padding(.vertical, 9)
                            .background(CinemaTheme.surface.opacity(0.92))
                            .clipShape(Capsule())
                            .overlay(Capsule().stroke(CinemaTheme.amber.opacity(0.5), lineWidth: 1))
                            .shadow(color: Color.black.opacity(0.5), radius: 16, y: 6)
                        Spacer()
                    }
                    .padding(.leading, 34)
                    .padding(.bottom, 134)
                }
                .allowsHitTesting(false)
                .transition(.opacity.combined(with: .offset(y: 10)))
            }

            // Backdrop to dismiss popups on outside click
            if activePopup != .none {
                Color.black.opacity(0.01)
                    .ignoresSafeArea()
                    .onTapGesture {
                        withAnimation(.easeOut(duration: 0.18)) { activePopup = .none }
                        wakeHud()
                    }
            }

            // Top Header & Floating Cinema Glass Dock with smooth slide + fade transitions
            VStack(spacing: 0) {
                topBar
                    .opacity(showControls ? 1.0 : 0.0)
                    .offset(y: showControls ? 0 : -18)
                    .allowsHitTesting(showControls)
                    .animation(.easeOut(duration: 0.26), value: showControls)

                Spacer()

                floatingBottomDock
                    .opacity(showControls ? 1.0 : 0.0)
                    .offset(y: showControls ? 0 : 22)
                    .allowsHitTesting(showControls)
                    .animation(.easeOut(duration: 0.28), value: showControls)
            }

            // Live Video Info & Bitrate HUD Card (Top-Left)
            if statsVisible {
                VStack {
                    HStack {
                        VStack(alignment: .leading, spacing: 8) {
                            HStack {
                                Text("视频参数与实时码率  (按 I 切换)")
                                    .font(.system(size: 12, weight: .bold))
                                    .foregroundColor(CinemaTheme.amber)
                                Spacer()
                                Button {
                                    withAnimation(.easeOut(duration: 0.16)) { statsVisible = false }
                                } label: {
                                    Image(systemName: "xmark")
                                        .font(.system(size: 11, weight: .bold))
                                        .foregroundColor(CinemaTheme.muted)
                                }
                                .buttonStyle(.plain)
                            }
                            Divider().background(CinemaTheme.line)
                            Text(statsText)
                                .font(.system(size: 11.5, design: .monospaced))
                                .foregroundColor(CinemaTheme.ivory)
                                .lineSpacing(5)
                        }
                        .padding(14)
                        .frame(minWidth: 310, maxWidth: 410, alignment: .leading)
                        .background(CinemaTheme.surface.opacity(0.88))
                        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14, style: .continuous)
                                .stroke(CinemaTheme.amber.opacity(0.42), lineWidth: 1)
                        )
                        .shadow(color: Color.black.opacity(0.65), radius: 22, y: 8)
                        .padding(.leading, 26)
                        .padding(.top, 88)
                        Spacer()
                    }
                    Spacer()
                }
                .transition(.opacity.combined(with: .offset(y: -8)))
            }

            // Floating Animated Popups (bottom-right)
            if activePopup != .none && activePopup != .episodes {
                VStack {
                    Spacer()
                    HStack {
                        Spacer()
                        popupPanel
                            .padding(.trailing, 32)
                            .padding(.bottom, 118)
                    }
                }
                .transition(
                    .opacity
                        .combined(with: .scale(scale: 0.94, anchor: .bottomTrailing))
                        .combined(with: .offset(y: 12))
                )
            }

            // Animated Episode Drawer (right side)
            if showEpisodeDrawer {
                HStack {
                    Spacer()
                    episodeDrawer
                }
                .transition(.move(edge: .trailing).combined(with: .opacity))
            }
        }
        .animation(.easeOut(duration: 0.22), value: activePopup)
        .animation(.easeOut(duration: 0.22), value: playerToast)
        .animation(.easeOut(duration: 0.2), value: showVolHud)
        .animation(.easeOut(duration: 0.2), value: centerFeedback)
        .onContinuousHover { phase in
            switch phase {
            case .active: wakeHud()
            case .ended: break
            }
        }
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            handleDroppedSubtitle(providers: providers)
        }
        .onAppear {
            volume = app.store.getPrefDouble("volume", fallback: 100)
            speed = app.store.getPrefDouble("speed", fallback: 1.0)
            subScale = app.store.getPrefDouble("subScale", fallback: 1.0)
            subPos = max(5, min(100, app.store.getPrefDouble("subPos", fallback: 100)))
            subAlignX = MpvPlayerEngine.normalizedSubAlignX(app.store.getPrefStr("subAlignX", fallback: "center"))
            vidBrightness = app.store.getPrefDouble("videoBrightness", fallback: 0)
            vidContrast = app.store.getPrefDouble("videoContrast", fallback: 0)
            vidSaturation = app.store.getPrefDouble("videoSaturation", fallback: 0)
            vidGamma = app.store.getPrefDouble("videoGamma", fallback: 0)
            aspectMode = app.store.getPrefStr("aspectMode", fallback: "auto")
            hwdecEnabled = app.store.getPrefDouble("hwdecEnabled", fallback: 1.0) >= 0.5
            installKeyMonitor()
            if engine.isReady {
                openMedia(item: currentItem, file: currentFile)
            }
        }
        .onDisappear {
            removeKeyMonitor()
            saveProgressNow()
            loadGeneration += 1
            releaseProxyStream()
            engine.stopPlayback()
            engine.shutdown()
        }
        .onReceive(pollTimer) { _ in
            pollPlayback()
        }
    }

    private var subtitleDragArea: some View {
        GeometryReader { geo in
            let size = geo.size
            let alignments = ["left", "center", "right"]
            let index = alignments.firstIndex(of: subAlignX) ?? 1
            let anchorIndex = subtitleDragAnchorIndex ?? index
            let highlighted = hoveringSubtitle || subtitleDragStart != nil
            // Keep the handle reachable above the transport controls at 100%.
            let inset = min(size.height / 2, showControls ? 120 : 38)
            let y = max(inset, min(size.height - inset, size.height * CGFloat(subPos / 100) - 38))
            Color.clear
                .frame(width: min(size.width * 0.42, 460), height: 60)
                .contentShape(Rectangle())
                .overlay {
                    if highlighted {
                        RoundedRectangle(cornerRadius: 10)
                            .stroke(CinemaTheme.amber.opacity(0.5), lineWidth: 1)
                            .overlay(alignment: .top) {
                                Text("按住拖动外挂字幕 · 双击复位")
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(CinemaTheme.amber)
                                    .padding(.horizontal, 10).padding(.vertical, 4)
                                    .background(CinemaTheme.surface.opacity(0.85), in: Capsule())
                                    .offset(y: -11)
                            }
                            .allowsHitTesting(false)
                    }
                }
                .onHover { hoveringSubtitle = $0 }
                .gesture(
                    DragGesture(minimumDistance: 6, coordinateSpace: .global)
                        .onChanged { value in
                            guard size.height > 0, size.width > 0 else { return }
                            let anchor = subtitleDragAnchorIndex ?? index
                            subtitleDragAnchorIndex = anchor
                            let start = subtitleDragStart ?? (pos: subPos, alignment: anchor)
                            subtitleDragStart = start
                            subPos = max(5, min(100, start.pos + 100 * Double(value.translation.height / size.height)))
                            engine.setSubPos(subPos)
                            let steps = Int((value.translation.width / max(80, size.width * 0.2)).rounded())
                            let next = alignments[max(0, min(2, anchor + steps))]
                            if next != subAlignX {
                                subAlignX = next
                                engine.setSubAlignX(subAlignX)
                            }
                        }
                        .onEnded { _ in
                            subtitleDragStart = nil
                            subtitleDragAnchorIndex = nil
                            saveSubtitlePosition()
                        }
                )
                .onTapGesture(count: 2) { resetSubtitlePosition() }
                .onTapGesture { wakeHud() }
                .position(x: size.width * (0.32 + 0.18 * CGFloat(anchorIndex)), y: y)
        }
        .onDisappear {
            hoveringSubtitle = false
            subtitleDragStart = nil
            subtitleDragAnchorIndex = nil
        }
    }

    private func configureSelectedSubtitle(external: Bool) {
        engine.setSubVisible(true)
        engine.setSubScale(subScale)
        engine.setSubDelay(subDelay)
        applySubtitlePosition(external: external)
    }

    private func applySubtitlePosition(external: Bool) {
        if external {
            engine.setSubPos(subPos)
            engine.setSubAlignX(subAlignX)
            if abs(subPos - 100) > 0.5 || subAlignX != "center" {
                engine.setSubAssOverride("force")
            } else {
                engine.setSubAssOverride("no")
            }
        } else {
            engine.setSubPos(100)
            engine.setSubAlignX("center")
            engine.setSubAssOverride("no")
        }
    }

    private func saveSubtitlePosition() {
        app.store.savePref("subPos", subPos)
        app.store.savePref("subAlignX", subAlignX)
    }

    private func adjustSubtitlePosition(_ delta: Double) {
        subPos = max(5, min(100, subPos + delta))
        engine.setSubPos(subPos)
        saveSubtitlePosition()
    }

    private func resetSubtitlePosition() {
        subPos = 100
        subAlignX = "center"
        applySubtitlePosition(external: true)
        saveSubtitlePosition()
        showPlayerToast("已重置字幕位置")
    }

    private var missingMpvView: some View {
        VStack(spacing: 16) {
            Image(systemName: "film.circle")
                .font(.system(size: 48))
                .foregroundColor(CinemaTheme.amber)
            Text("未检测到 libmpv 原生解码引擎")
                .font(.system(size: 20, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
            Text(engine.initError)
                .font(.system(size: 13))
                .foregroundColor(CinemaTheme.muted)
                .multilineTextAlignment(.center)
                .frame(maxWidth: 460)
            Text("brew install mpv")
                .font(.system(size: 14, weight: .bold, design: .monospaced))
                .foregroundColor(CinemaTheme.amber)
                .padding(.horizontal, 16)
                .padding(.vertical, 8)
                .background(CinemaTheme.surface)
                .clipShape(RoundedRectangle(cornerRadius: 8))
            Button("返回片库") { closeAndCleanup() }
                .buttonStyle(GlassPillButtonStyle())
        }
        .padding(32)
    }

    /* ==================== Top Bar & Signature Floating Cinema Dock ==================== */

    private var topBar: some View {
        HStack(spacing: 14) {
            Button {
                closeAndCleanup()
            } label: {
                Label("返回", systemImage: "chevron.left")
            }
            .buttonStyle(GlassPillButtonStyle(compact: true))

            Text(currentItem.kind == "tv" ? "\(currentItem.displayTitle) · \(currentFile.episodeLabel)" : currentItem.displayTitle)
                .font(.system(size: 16, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
                .lineLimit(1)

            Spacer()

            if let v = currentVariant {
                let text = (v.width > 0 && v.height > 0) ? "\(v.shortLabel) · \(v.width)×\(v.height)" : v.displayLabel
                Button {
                    toggleStatsOverlay()
                } label: {
                    Text(text)
                        .font(.system(size: 11.5, weight: .bold))
                        .foregroundColor(CinemaTheme.amber)
                        .padding(.horizontal, 11)
                        .padding(.vertical, 5)
                        .background(CinemaTheme.surface.opacity(0.75))
                        .clipShape(Capsule())
                        .overlay(Capsule().stroke(CinemaTheme.amber.opacity(0.55), lineWidth: 1))
                }
                .buttonStyle(.plain)
                .help("点击查看视频信息与实时码率 (I)")
            }

            hudPill("信息", icon: "info.circle", active: statsVisible) {
                toggleStatsOverlay()
            }

            Text(clockText)
                .font(.system(size: 12, weight: .semibold, design: .monospaced))
                .foregroundColor(CinemaTheme.muted)
                .padding(.horizontal, 10)
                .padding(.vertical, 5)
                .background(CinemaTheme.surface.opacity(0.65))
                .clipShape(Capsule())
                .overlay(Capsule().stroke(CinemaTheme.line, lineWidth: 1))
        }
        .padding(.horizontal, 26)
        .padding(.top, 36)
        .padding(.bottom, 26)
        .background(
            LinearGradient(
                colors: [Color.black.opacity(0.84), Color.clear],
                startPoint: .top,
                endPoint: .bottom
            )
        )
    }

    private var floatingBottomDock: some View {
        ZStack(alignment: .bottom) {
            LinearGradient(
                colors: [Color.clear, Color.black.opacity(0.78)],
                startPoint: .top,
                endPoint: .bottom
            )
            .frame(height: 160)
            .allowsHitTesting(false)

            VStack(spacing: 11) {
                seekBar

                HStack(spacing: 12) {
                    Button {
                        togglePlayPauseWithFeedback()
                    } label: {
                        Image(systemName: isPaused ? "play.fill" : "pause.fill")
                            .font(.system(size: 17, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                            .frame(width: 34, height: 34)
                            .background(Color.white.opacity(0.08))
                            .clipShape(Circle())
                    }
                    .buttonStyle(.plain)

                    Button("-10s") { seekWithFeedback(-10) }
                        .buttonStyle(.plain)
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(CinemaTheme.muted)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 4)

                    Button("+10s") { seekWithFeedback(10) }
                        .buttonStyle(.plain)
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(CinemaTheme.muted)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 4)

                    if currentItem.kind == "tv" && nextEpisode() != nil {
                        Button {
                            if let next = nextEpisode() { openMedia(item: currentItem, file: next) }
                        } label: {
                            Image(systemName: "forward.end.fill")
                                .font(.system(size: 15))
                                .foregroundColor(CinemaTheme.ivory)
                        }
                        .buttonStyle(.plain)
                        .help("下一集")
                    }

                    // Volume
                    HStack(spacing: 8) {
                        Button {
                            isMuted.toggle()
                            engine.setMute(isMuted)
                            triggerVolumeHud()
                        } label: {
                            Image(systemName: (isMuted || volume <= 0.1) ? "speaker.slash.fill" : "speaker.wave.2.fill")
                                .font(.system(size: 14))
                                .foregroundColor(CinemaTheme.ivory)
                        }
                        .buttonStyle(.plain)

                        Slider(value: Binding(
                            get: { isMuted ? 0 : volume },
                            set: { v in
                                volume = v
                                isMuted = v <= 0.1
                                engine.setMute(isMuted)
                                engine.setVolume(v)
                                app.store.savePref("volume", v)
                            }
                        ), in: 0...100)
                        .tint(CinemaTheme.amber)
                        .frame(width: 80)
                    }

                    let shownPos = isDraggingSeek ? dragSeekPos : timePos
                    HStack(spacing: 8) {
                        Text("\(JsonHelper.formatTime(shownPos)) / \(JsonHelper.formatTime(duration))")
                            .font(.system(size: 12.5, weight: .semibold, design: .monospaced))
                            .foregroundColor(CinemaTheme.ivory)
                        if duration > shownPos + 1 {
                            Text("剩余 \(JsonHelper.formatTime(duration - shownPos))")
                                .font(.system(size: 11.5, design: .monospaced))
                                .foregroundColor(CinemaTheme.muted2)
                        }
                    }

                    Spacer()

                    if currentItem.kind == "tv" && currentItem.files.count > 1 {
                        hudPill("选集", active: activePopup == .episodes) {
                            togglePopup(.episodes)
                        }
                    }

                    if !audioTracks.isEmpty {
                        hudPill("音轨", active: activePopup == .audio) {
                            togglePopup(.audio)
                        }
                    }

                    hudPill(String(format: "%g×", speed), active: activePopup == .speed) {
                        togglePopup(.speed)
                    }

                    let subActive = subEnabled && (mpvSubTracks.contains(where: { $0.selected }) || !activeExternalSubPath.isEmpty)
                    hudPill("字幕", icon: "captions.bubble", active: activePopup == .subtitle || subActive) {
                        togglePopup(.subtitle)
                    }

                    hudPill(currentVariant?.shortLabel ?? "画质", active: activePopup == .quality) {
                        togglePopup(.quality)
                    }

                    let pictureCustom = abs(vidBrightness) >= 0.5 || abs(vidContrast) >= 0.5
                        || abs(vidSaturation) >= 0.5 || abs(vidGamma) >= 0.5
                        || aspectMode != "auto" || !hwdecEnabled
                    hudPill("画面", icon: "slider.horizontal.3", active: activePopup == .settings || pictureCustom) {
                        togglePopup(.settings)
                    }

                    Button {
                        toggleFullscreen()
                    } label: {
                        Image(systemName: "arrow.up.left.and.arrow.down.right")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(CinemaTheme.ivory)
                            .frame(width: 30, height: 30)
                    }
                    .buttonStyle(.plain)
                    .help("全屏 (F)")
                }
            }
            .padding(.horizontal, 22)
            .padding(.top, 12)
            .padding(.bottom, 14)
            .background(
                RoundedRectangle(cornerRadius: 20, style: .continuous)
                    .fill(CinemaTheme.surface.opacity(0.86))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 20, style: .continuous)
                    .stroke(Color.white.opacity(0.16), lineWidth: 1)
            )
            .shadow(color: Color.black.opacity(0.65), radius: 28, y: 10)
            .padding(.horizontal, 26)
            .padding(.bottom, 20)
        }
    }

    private var seekBar: some View {
        GeometryReader { geo in
            let w = max(1, geo.size.width)
            let displayTime = isDraggingSeek ? dragSeekPos : timePos
            let pct = duration > 0 ? max(0, min(1, displayTime / duration)) : 0
            let bufPct = duration > 0 ? max(0, min(1, cacheTime / duration)) : 0
            let barH: CGFloat = (isHoveringSeek || isDraggingSeek) ? 7 : 4

            ZStack(alignment: .leading) {
                if let hr = hoverSeekRatio, duration > 0 {
                    Text(JsonHelper.formatTime(hr * duration))
                        .font(.system(size: 11.5, weight: .bold, design: .monospaced))
                        .foregroundColor(CinemaTheme.amber)
                        .padding(.horizontal, 9)
                        .padding(.vertical, 4)
                        .background(CinemaTheme.surface.opacity(0.95))
                        .clipShape(RoundedRectangle(cornerRadius: 7))
                        .overlay(RoundedRectangle(cornerRadius: 7).stroke(CinemaTheme.amber.opacity(0.45), lineWidth: 1))
                        .position(x: max(30, min(w - 30, CGFloat(hr) * w)), y: -15)
                }

                Capsule().fill(Color.white.opacity(0.22)).frame(height: barH)
                Capsule().fill(Color.white.opacity(0.4)).frame(width: w * CGFloat(bufPct), height: barH)
                Capsule()
                    .fill(
                        LinearGradient(
                            colors: [CinemaTheme.amberGlow, CinemaTheme.amber, Color(hex: 0xFFD580)],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                    .frame(width: w * CGFloat(pct), height: barH)

                Circle()
                    .fill(CinemaTheme.amber)
                    .frame(width: 14, height: 14)
                    .shadow(color: CinemaTheme.amber.opacity(0.75), radius: 8)
                    .opacity((isHoveringSeek || isDraggingSeek) ? 1.0 : 0.0)
                    .offset(x: max(0, min(w - 14, w * CGFloat(pct) - 7)))
            }
            .animation(.easeOut(duration: 0.16), value: isHoveringSeek)
            .frame(height: 22)
            .contentShape(Rectangle())
            .onContinuousHover { phase in
                switch phase {
                case .active(let loc):
                    isHoveringSeek = true
                    hoverSeekRatio = max(0, min(1, Double(loc.x / w)))
                    wakeHud()
                case .ended:
                    isHoveringSeek = false
                    hoverSeekRatio = nil
                }
            }
            .gesture(
                DragGesture(minimumDistance: 0)
                    .onChanged { val in
                        guard duration > 0 else { return }
                        isDraggingSeek = true
                        let r = max(0, min(1, Double(val.location.x / w)))
                        dragSeekPos = r * duration
                        wakeHud()
                    }
                    .onEnded { val in
                        guard duration > 0 else { return }
                        let r = max(0, min(1, Double(val.location.x / w)))
                        let target = r * duration
                        timePos = target
                        isDraggingSeek = false
                        engine.seekAbsolute(target)
                    }
            )
        }
        .frame(height: 22)
    }

    private func hudPill(_ title: String, icon: String? = nil, active: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 5) {
                if let ic = icon {
                    Image(systemName: ic).font(.system(size: 12))
                }
                Text(title).font(.system(size: 12.5, weight: .semibold))
            }
            .foregroundColor(active ? CinemaTheme.amber : CinemaTheme.ivory)
            .padding(.horizontal, 12)
            .padding(.vertical, 6)
            .background(active ? CinemaTheme.amberSoft : Color.white.opacity(0.09))
            .clipShape(Capsule())
            .overlay(
                Capsule().stroke(active ? CinemaTheme.amber.opacity(0.75) : Color.white.opacity(0.16), lineWidth: 1)
            )
        }
        .buttonStyle(.plain)
    }

    /* ==================== Popups ==================== */

    @ViewBuilder
    private var popupPanel: some View {
        VStack(alignment: .leading, spacing: 6) {
            switch activePopup {
            case .quality: qualityPopupContent
            case .subtitle: subtitlePopupContent
            case .speed: speedPopupContent
            case .audio: audioPopupContent
            case .settings: settingsPopupContent
            default: EmptyView()
            }
        }
        .padding(14)
        .frame(width: (activePopup == .subtitle || activePopup == .settings) ? 300 : 230)
        .background(CinemaTheme.surface.opacity(0.96))
        .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 16, style: .continuous)
                .stroke(CinemaTheme.lineStrong, lineWidth: 1)
        )
        .shadow(color: Color.black.opacity(0.65), radius: 26, y: 10)
    }

    @ViewBuilder
    private var qualityPopupContent: some View {
        popupHeader("清晰度切换")
        if let list = streamInfo?.all, !list.isEmpty {
            ForEach(list) { v in
                let active = currentVariant?.resolution == v.resolution
                let sub = v.isOriginal
                    ? "含内嵌字幕/多音轨/杜比视界"
                    : (v.height > 0 ? "\(v.width)×\(v.height)" : v.format.uppercased())
                popupItem(title: v.displayLabel, badge: sub, active: active) {
                    switchResolution(to: v)
                }
            }
        } else {
            Text("当前片源无其他分辨率")
                .font(.system(size: 12.5))
                .foregroundColor(CinemaTheme.muted)
                .padding(8)
        }
    }

    @ViewBuilder
    private var subtitlePopupContent: some View {
        popupHeader("字幕轨道")

        let embeddedSubs = mpvSubTracks.filter { !$0.external }
        if let curVar = currentVariant, !curVar.isOriginal, embeddedSubs.isEmpty,
           let rawVar = streamInfo?.all.first(where: { $0.isOriginal }) {
            VStack(alignment: .leading, spacing: 6) {
                Text("提示：网盘云端转码流会剥离 MKV 内嵌字幕")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(CinemaTheme.amber)
                    Button {
                        subEnabled = true
                        activeCloudSubFid = ""
                        activeOnlineSubUrl = ""
                        activeExternalSubPath = ""
                        switchResolution(to: rawVar)
                    } label: {
                        Text("一键切换「原画直链」加载内嵌字幕")
                            .font(.system(size: 12, weight: .bold))
                            .frame(maxWidth: .infinity)
                    }
                    .buttonStyle(PrimaryAmberButtonStyle(compact: true))
            }
            .padding(8)
            .background(CinemaTheme.amberSoft)
            .clipShape(RoundedRectangle(cornerRadius: 8))
            .overlay(RoundedRectangle(cornerRadius: 8).stroke(CinemaTheme.amber.opacity(0.45), lineWidth: 1))
        }

        let anySelected = subEnabled && mpvSubTracks.contains(where: { $0.selected })
        popupItem(title: "关闭字幕", badge: "", active: !anySelected) {
            subtitleRevision += 1
            subEnabled = false
            userManualSubOverride = true
            externalSubIsAutoOnline = false
            activeCloudSubFid = ""
            activeOnlineSubUrl = ""
            activeExternalSubPath = ""
            engine.setSubTrack(0)
            engine.setSubVisible(false)
            engine.removeExternalSubtitles()
            showPlayerToast("已关闭字幕")
            activePopup = .none
        }

        if detectedHardsub {
            Text("已检测到画面内嵌硬字幕（已自动停用重叠外挂，仍可手动切换）")
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(CinemaTheme.amber)
                .padding(.horizontal, 8)
                .padding(.vertical, 4)
        }

        let isTvItem = currentItem.kind == "tv"
        let orderedCloudSubs = MediaParser.sortSubtitlesForFile(cloudSubs, file: currentFile, isTv: isTvItem)
        ScrollView(.vertical, showsIndicators: true) {
            VStack(alignment: .leading, spacing: 4) {
                ForEach(orderedCloudSubs) { cs in
                    let active = subEnabled && activeCloudSubFid == cs.fid && anySelected
                    let sc = MediaParser.scoreSubtitleForFile(cs, file: currentFile, isTv: isTvItem)
                    let shortName = (cs.name as NSString).deletingPathExtension
                    let tag = (isTvItem && sc >= 450 ? "本集 · " : "网盘 · ") + cs.ext.uppercased()
                    popupItem(title: shortName, badge: tag, active: active) {
                        activePopup = .none
                        showPlayerToast("正在加载网盘字幕…")
                        let gen = loadGeneration
                        let revision = beginManualSubtitle()
                        Task { await attachCloudSubtitle(cs, generation: gen, silent: false, manualRevision: revision) }
                    }
                }

                ForEach(mpvSubTracks) { ms in
                    if !(ms.external && !activeExternalSubPath.isEmpty && ms.externalFilename == activeExternalSubPath) {
                        popupItem(title: ms.displayName, badge: ms.external ? "本地" : "内挂", active: subEnabled && ms.selected) {
                            subtitleRevision += 1
                            subEnabled = true
                            userManualSubOverride = true
                            externalSubIsAutoOnline = false
                            UserDefaults.standard.removeObject(forKey: "qb_hardsub_\(currentFile.fid)")
                            activeCloudSubFid = ""
                            activeOnlineSubUrl = ""
                            activeExternalSubPath = ms.external ? ms.externalFilename : ""
                            if !ms.external { engine.removeExternalSubtitles() }
                            engine.setSubTrack(ms.id)
                            configureSelectedSubtitle(external: ms.external)
                            tracks = engine.getTracks()
                            showPlayerToast("已切换字幕：\(ms.displayName)")
                            activePopup = .none
                        }
                    }
                }

                if !onlineSubs.isEmpty {
                    Divider().background(CinemaTheme.line).padding(.vertical, 4)
                    ForEach(onlineSubs.prefix(10)) { os in
                        let shortName = (os.name as NSString).deletingPathExtension
                        let badge = "在线 · \(os.language) · \(os.ext.uppercased())"
                        popupItem(title: shortName, badge: badge, active: subEnabled && activeOnlineSubUrl == os.url && anySelected) {
                            activePopup = .none
                            showPlayerToast("正在下载在线字幕…")
                            let gen = loadGeneration
                            let revision = beginManualSubtitle()
                            Task { await attachOnlineSubtitle(os, generation: gen, silent: false, manualRevision: revision) }
                        }
                    }
                }
            }
        }
        .frame(maxHeight: isExternalSubtitleActive ? 216 : 280)

        popupItem(title: onlineSubSearching ? "正在搜索在线字幕…" : "搜索 / 刷新在线字幕", badge: "115 / 迅雷", active: false) {
            let gen = loadGeneration
            Task { await ensureOnlineSubtitleFallback(generation: gen, autoAttach: false, forceRefresh: true) }
        }

        popupItem(title: "+ 加载本地字幕文件…", badge: "SRT / ASS", active: false) {
            activePopup = .none
            pickLocalSubtitle()
        }

        Divider().background(CinemaTheme.line).padding(.vertical, 4)

        tuneRow(label: "字号", valueText: "\(Int((subScale * 100).rounded()))%") {
            subScale = max(0.5, ((subScale - 0.1) * 10).rounded() / 10)
            engine.setSubScale(subScale)
            app.store.savePref("subScale", subScale)
        } onPlus: {
            subScale = min(2.2, ((subScale + 0.1) * 10).rounded() / 10)
            engine.setSubScale(subScale)
            app.store.savePref("subScale", subScale)
        }

        tuneRow(label: "同步", valueText: String(format: "%@%.1fs", subDelay >= 0 ? "+" : "", subDelay)) {
            subDelay = ((subDelay - 0.5) * 10).rounded() / 10
            engine.setSubDelay(subDelay)
        } onPlus: {
            subDelay = ((subDelay + 0.5) * 10).rounded() / 10
            engine.setSubDelay(subDelay)
        }

        if isExternalSubtitleActive {
            tuneRow(label: "位置", valueText: "\(Int(subPos.rounded()))%") {
                adjustSubtitlePosition(-5)
            } onPlus: {
                adjustSubtitlePosition(5)
            }
            Button("重置位置") { resetSubtitlePosition() }
                .buttonStyle(GlassPillButtonStyle(compact: true))
                .padding(.horizontal, 6)
        }

        Text("提示：也可以直接把本地 .ass / .srt 字幕拖入播放画面")
            .font(.system(size: 11))
            .foregroundColor(CinemaTheme.muted2)
            .padding(.horizontal, 6)
            .padding(.top, 2)
    }

    @ViewBuilder
    private var speedPopupContent: some View {
        popupHeader("播放倍速")
        ForEach([0.5, 0.75, 1.0, 1.25, 1.5, 2.0], id: \.self) { sp in
            popupItem(title: String(format: "%g×", sp), badge: sp == 1.0 ? "正常" : "", active: abs(speed - sp) < 0.01) {
                speed = sp
                engine.setSpeed(sp)
                app.store.savePref("speed", sp)
                showPlayerToast(String(format: "播放速度 %g×", sp))
                activePopup = .none
            }
        }
    }

    @ViewBuilder
    private var audioPopupContent: some View {
        popupHeader("音轨与声道设置")
        ForEach(audioTracks) { a in
            popupItem(title: a.displayName, badge: a.codec.uppercased(), active: a.selected) {
                audioRevision += 1
                pendingAudioKey = nil
                engine.setAudioTrack(a.id)
                showPlayerToast("已切换音轨：\(a.displayName)")
                activePopup = .none
            }
        }
        let stereoOn = app.store.getPrefStr("audioChannels", fallback: "auto-safe") == "stereo"
        popupItem(title: "多声道转立体声 (修复无声)", badge: stereoOn ? "已开启" : "关闭", active: stereoOn) {
            let next = stereoOn ? "auto-safe" : "stereo"
            engine.setAudioChannels(next)
            app.store.savePref("audioChannels", next)
            showPlayerToast(stereoOn ? "已恢复自动声道布局" : "已强制下混为 2.0 立体声")
            activePopup = .none
        }
    }

    @ViewBuilder
    private var settingsPopupContent: some View {
        popupHeader("播放与画面调节")

        eqSliderRow(label: "亮度", value: $vidBrightness) { v in
            engine.setBrightness(v)
            app.store.savePref("videoBrightness", v)
        }
        eqSliderRow(label: "对比度", value: $vidContrast) { v in
            engine.setContrast(v)
            app.store.savePref("videoContrast", v)
        }
        eqSliderRow(label: "饱和度", value: $vidSaturation) { v in
            engine.setSaturation(v)
            app.store.savePref("videoSaturation", v)
        }
        eqSliderRow(label: "伽马", value: $vidGamma) { v in
            engine.setGamma(v)
            app.store.savePref("videoGamma", v)
        }

        Button {
            vidBrightness = 0; vidContrast = 0; vidSaturation = 0; vidGamma = 0
            engine.setBrightness(0); engine.setContrast(0); engine.setSaturation(0); engine.setGamma(0)
            app.store.savePref("videoBrightness", 0)
            app.store.savePref("videoContrast", 0)
            app.store.savePref("videoSaturation", 0)
            app.store.savePref("videoGamma", 0)
            showPlayerToast("画面参数已恢复默认")
        } label: {
            Text("重置画面参数为默认 (0)")
                .font(.system(size: 12, weight: .semibold))
                .frame(maxWidth: .infinity)
        }
        .buttonStyle(GlassPillButtonStyle(compact: true))
        .padding(.vertical, 4)

        Divider().background(CinemaTheme.line).padding(.vertical, 2)

        Text("画面比例")
            .font(.system(size: 11.5, weight: .bold))
            .foregroundColor(CinemaTheme.muted2)
            .padding(.horizontal, 6)

        HStack(spacing: 6) {
            ForEach([("auto", "自动"), ("fill", "铺满"), ("16:9", "16:9"), ("21:9", "21:9"), ("4:3", "4:3")], id: \.0) { code, label in
                let active = aspectMode == code
                Button(label) {
                    aspectMode = code
                    engine.setAspectMode(code)
                    app.store.savePref("aspectMode", code)
                    showPlayerToast("画面比例：\(label)")
                }
                .buttonStyle(.plain)
                .font(.system(size: 11.5, weight: active ? .bold : .medium))
                .foregroundColor(active ? CinemaTheme.bg : CinemaTheme.ivory)
                .padding(.horizontal, 8)
                .padding(.vertical, 5)
                .background(active ? CinemaTheme.amber : Color.white.opacity(0.08))
                .clipShape(Capsule())
            }
        }
        .padding(.horizontal, 4)
        .padding(.bottom, 4)

        Divider().background(CinemaTheme.line).padding(.vertical, 2)

        popupItem(title: "VideoToolbox 硬件解码", badge: hwdecEnabled ? "已开启" : "软件解码", active: hwdecEnabled) {
            hwdecEnabled.toggle()
            engine.setHwdec(hwdecEnabled)
            app.store.savePref("hwdecEnabled", hwdecEnabled ? 1.0 : 0.0)
            showPlayerToast(hwdecEnabled ? "已开启 VideoToolbox 硬件解码" : "已切换为软件解码")
        }

        popupItem(title: "显示视频信息与码率", badge: statsVisible ? "显示中 (I)" : "隐藏 (I)", active: statsVisible) {
            toggleStatsOverlay()
        }
    }

    private func eqSliderRow(label: String, value: Binding<Double>, onChange: @escaping (Double) -> Void) -> some View {
        HStack(spacing: 8) {
            Text(label)
                .font(.system(size: 12.5))
                .foregroundColor(CinemaTheme.muted)
                .frame(width: 42, alignment: .leading)
            Slider(value: Binding(
                get: { value.wrappedValue },
                set: { v in
                    let rounded = v.rounded()
                    value.wrappedValue = rounded
                    onChange(rounded)
                }
            ), in: -50...50, step: 1)
            .tint(CinemaTheme.amber)
            Text(String(format: "%@%d", value.wrappedValue > 0 ? "+" : "", Int(value.wrappedValue.rounded())))
                .font(.system(size: 11.5, weight: .semibold, design: .monospaced))
                .foregroundColor(abs(value.wrappedValue) >= 0.5 ? CinemaTheme.amber : CinemaTheme.muted2)
                .frame(width: 34, alignment: .trailing)
        }
        .padding(.horizontal, 4)
    }

    @MainActor
    private func toggleStatsOverlay() {
        withAnimation(.easeOut(duration: 0.18)) {
            statsVisible.toggle()
        }
        if statsVisible {
            statsPollCount = 0
            refreshStatsText()
        }
    }

    private static func cleanVideoCodec(_ rawCodec: String, _ rawFmt: String) -> String {
        let lo = (rawCodec + " " + rawFmt).lowercased()
        if lo.contains("hevc") || lo.contains("h265") || lo.contains("h.265") { return "H.265 (HEVC)" }
        if lo.contains("h264") || lo.contains("h.264") || lo.contains("avc") { return "H.264 (AVC)" }
        if lo.contains("av01") || lo.contains("av1") { return "AV1" }
        if lo.contains("vp9") { return "VP9" }
        if !rawCodec.isEmpty { return rawCodec.count > 26 ? String(rawCodec.prefix(26)) + "…" : rawCodec }
        return rawFmt.isEmpty ? "读取中…" : rawFmt.uppercased()
    }

    private static func formatBitDepth(_ pixFmt: String, _ hwPixFmt: String) -> String {
        let p = pixFmt.trimmingCharacters(in: .whitespacesAndNewlines)
        let hw = hwPixFmt.trimmingCharacters(in: .whitespacesAndNewlines)
        let loP = p.lowercased()
        let eff = (!hw.isEmpty && (loP == "videotoolbox" || loP == "d3d11" || loP == "cuda" || loP == "vulkan")) ? hw : p
        if eff.isEmpty { return "" }
        let lo = eff.lowercased()
        if lo.contains("p010") || lo.contains("10le") || lo.contains("10be") || lo.contains("p10") { return "10-bit (\(eff))" }
        if lo.contains("p016") || lo.contains("12le") || lo.contains("12be") { return "12-bit (\(eff))" }
        if lo.contains("nv12") || lo.contains("yuv420p") { return "8-bit (\(eff))" }
        return eff
    }

    private static func normalizeBitrateBps(_ rawBitrate: Int64) -> Double {
        guard rawBitrate > 0 else { return 0 }
        return rawBitrate < 100_000 ? Double(rawBitrate) * 1000.0 : Double(rawBitrate)
    }

    @MainActor
    private func refreshStatsText() {
        guard engine.isReady else { return }
        let vw = engine.getInt64("video-params/w")
        let vh = engine.getInt64("video-params/h")
        let fps = engine.getDouble("container-fps")
        let vfFps = engine.getDouble("estimated-vf-fps")
        let vCodec = Self.cleanVideoCodec(engine.getString("video-codec"), engine.getString("video-format"))
        let pixTag = Self.formatBitDepth(engine.getString("video-params/pixelformat"), engine.getString("video-params/hw-pixelformat"))
        let prim = engine.getString("video-params/primaries")
        let gamma = engine.getString("video-params/gamma")
        let vBps = engine.getDouble("video-bitrate")
        let hlsBps = engine.getDouble("hls-bitrate")
        let aBps = engine.getDouble("audio-bitrate")
        let mpvFileBytes = engine.getInt64("file-size")
        let origFileBytes = currentFile.size > 0 ? currentFile.size : 0
        let varBytes = (currentVariant?.size ?? 0) > 0 ? (currentVariant?.size ?? 0) : 0
        let isRaw = currentVariant == nil
            || currentVariant?.resolution.lowercased() == "raw"
            || currentVariant?.format.lowercased() == "direct"
        let dur = max(engine.getDuration(), duration)
        let aCodec = engine.getString("audio-codec-name")
        let aCh = engine.getString("audio-params/channels")
        let aRate = engine.getInt64("audio-params/samplerate")
        let hwdec = engine.getString("hwdec-current")
        let drops = engine.getInt64("frame-drop-count") + engine.getInt64("decoder-frame-drop-count")
        let cacheSpeed = engine.getDouble("cache-speed")
        let cacheDur = engine.getDouble("demuxer-cache-duration")

        let fileProv = currentFile.provider.isEmpty ? (currentItem.provider.isEmpty ? "quark" : currentItem.provider) : currentFile.provider
        let provLabel = fileProv.lowercased() == "115" ? "115网盘" : "夸克网盘"
        let varLabel = currentVariant?.displayLabel ?? "默认流"
        let streamTag = isRaw ? "\(varLabel)（多线程加速）" : "\(varLabel)（云端转码）"
        var sizeStr = ""
        if isRaw {
            let sz = mpvFileBytes > 0 ? mpvFileBytes : origFileBytes
            if sz > 0 { sizeStr = " · \(Self.formatBytes(sz))" }
        } else {
            if varBytes > 0 { sizeStr = " · 转码 \(Self.formatBytes(varBytes))" }
            if origFileBytes > 0 { sizeStr += " · 原片 \(Self.formatBytes(origFileBytes))" }
        }

        var colorTag = "SDR"
        if gamma.lowercased() == "pq" { colorTag = "HDR10 / PQ" }
        else if gamma.lowercased() == "hlg" { colorTag = "HDR HLG" }
        else if gamma.lowercased().contains("dovi") { colorTag = "Dolby Vision" }
        if !prim.isEmpty { colorTag += " · \(prim.uppercased())" }

        let apiBps = Self.normalizeBitrateBps(currentVariant?.bitrate ?? 0)
        let vBitrateStr: String
        if vBps > 1000 {
            vBitrateStr = "\(Self.formatBitrate(vBps))（实时视频码率）"
        } else if hlsBps > 1000 {
            vBitrateStr = "\(Self.formatBitrate(hlsBps))（HLS 流码率）"
        } else if apiBps > 1000 {
            vBitrateStr = "\(Self.formatBitrate(apiBps))\(isRaw ? "（原片码率）" : "（转码档位码率）")"
        } else if isRaw && (mpvFileBytes > 0 || origFileBytes > 0) && dur > 1 {
            let sz = mpvFileBytes > 0 ? mpvFileBytes : origFileBytes
            vBitrateStr = "~\(Self.formatBitrate(Double(sz) * 8.0 / dur))（原片平均总码率）"
        } else if !isRaw && varBytes > 0 && dur > 1 {
            vBitrateStr = "~\(Self.formatBitrate(Double(varBytes) * 8.0 / dur))（转码流平均码率）"
        } else if !isRaw && origFileBytes > 0 && dur > 1 {
            vBitrateStr = "原片均码 ~\(Self.formatBitrate(Double(origFileBytes) * 8.0 / dur))（当前转码流受限）"
        } else {
            vBitrateStr = "读取中…"
        }

        let fpsStr: String
        if fps > 0 {
            fpsStr = String(format: "%.2f fps", fps) + (vfFps > 0 ? String(format: "（实测 %.1f）", vfFps) : "")
        } else if vfFps > 0 {
            fpsStr = String(format: "%.2f fps", vfFps)
        } else {
            fpsStr = "—"
        }

        let audioLine: String
        if aCodec.isEmpty {
            audioLine = "无音轨"
        } else {
            var parts = [aCodec.uppercased()]
            if !aCh.isEmpty { parts.append(aCh) }
            if aRate > 0 { parts.append(String(format: "%.1f kHz", Double(aRate) / 1000.0)) }
            if aBps > 1000 { parts.append(Self.formatBitrate(aBps)) }
            audioLine = parts.joined(separator: " · ")
        }
        let hwLine = (hwdec.isEmpty || hwdec == "no") ? "软件解码" : "硬解 \(hwdec.uppercased())"
        let proxySpeed = isRaw ? LocalStreamProxy.shared.currentSpeedBytesPerSec : 0
        let effSpeed = max(cacheSpeed, proxySpeed)
        let speedStr = effSpeed > 1024 ? "\(Self.formatBytes(Int64(effSpeed)))/s" : "空闲"

        var lines = [
            "片源通道：\(provLabel) · \(streamTag)\(sizeStr)",
            "画面规格：\(vw > 0 ? "\(vw)×\(vh)" : "—") · \(fpsStr)",
            "视频编码：\(vCodec)\(pixTag.isEmpty ? "" : " · \(pixTag)")",
            "色彩动态：\(colorTag)",
            "视频码率：\(vBitrateStr)",
            "音频参数：\(audioLine)",
            "解码渲染：\(hwLine) · 丢帧 \(drops)",
            String(format: "网络缓冲：%.1fs · %@", cacheDur, speedStr)
        ]
        if activeProxyUrl != nil {
            let ahead = LocalStreamProxy.shared.currentBufferedAheadBytes
            let status = LocalStreamProxy.shared.isThrottled ? " · 限流退避中，已降低并发" : ""
            lines.append("代理预读：\(ahead > 0 ? Self.formatBytes(ahead) : "0 B")\(status)")
        } else if !isRaw {
            lines.append("提示：云端转码会压低码率并转为 SDR/立体声，切换「清晰度 → 原画直链」可享原片高码率")
        }
        statsText = lines.joined(separator: "\n")
    }

    private static func formatBitrate(_ bps: Double) -> String {
        if bps >= 1_000_000 { return String(format: "%.2f Mbps", bps / 1_000_000.0) }
        return "\(Int((bps / 1000.0).rounded())) Kbps"
    }

    private static func formatBytes(_ bytes: Int64) -> String {
        if bytes >= 1_073_741_824 { return String(format: "%.2f GB", Double(bytes) / 1_073_741_824.0) }
        if bytes >= 1_048_576 { return String(format: "%.1f MB", Double(bytes) / 1_048_576.0) }
        return "\(bytes / 1024) KB"
    }

    private var episodeDrawer: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text("选集（共 \(currentItem.files.count) 集）")
                    .font(.system(size: 16, weight: .bold))
                    .foregroundColor(CinemaTheme.ivory)
                Spacer()
                Button { activePopup = .none } label: {
                    Image(systemName: "xmark").foregroundColor(CinemaTheme.muted)
                }
                .buttonStyle(.plain)
            }
            Divider().background(CinemaTheme.line)
            ScrollView {
                LazyVStack(spacing: 8) {
                    let eps = currentItem.displayFiles(providerFilter: "all")
                    ForEach(eps) { f in
                        let playing = f.fid == currentFile.fid || (f.episode != nil && f.episode == currentFile.episode && (f.season ?? 1) == (currentFile.season ?? 1))
                        Button {
                            activePopup = .none
                            openMedia(item: currentItem, file: f)
                        } label: {
                            HStack {
                                VStack(alignment: .leading, spacing: 3) {
                                    Text(f.episodeLabel)
                                        .font(.system(size: 13.5, weight: .semibold))
                                        .foregroundColor(playing ? CinemaTheme.amber : CinemaTheme.ivory)
                                    Text(f.name)
                                        .font(.system(size: 11))
                                        .foregroundColor(CinemaTheme.muted2)
                                        .lineLimit(1)
                                }
                                Spacer()
                                if playing {
                                    Image(systemName: "waveform")
                                        .foregroundColor(CinemaTheme.amber)
                                }
                            }
                            .padding(10)
                            .background(playing ? CinemaTheme.amberSoft : CinemaTheme.bg.opacity(0.6))
                            .clipShape(RoundedRectangle(cornerRadius: 8))
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
        }
        .padding(18)
        .frame(width: 310)
        .frame(maxHeight: .infinity)
        .background(CinemaTheme.surface.opacity(0.96))
        .overlay(Rectangle().fill(CinemaTheme.lineStrong).frame(width: 1), alignment: .leading)
    }

    private func popupHeader(_ title: String) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.system(size: 11.5, weight: .bold))
                .foregroundColor(CinemaTheme.muted2)
                .padding(.horizontal, 8)
            Divider().background(CinemaTheme.line)
        }
    }

    private func popupItem(title: String, badge: String, active: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 8) {
                Text(title)
                    .font(.system(size: 13, weight: active ? .bold : .regular))
                    .foregroundColor(active ? CinemaTheme.amber : CinemaTheme.text)
                    .lineLimit(1)
                Spacer()
                if !badge.isEmpty {
                    Text(badge)
                        .font(.system(size: 11))
                        .foregroundColor(CinemaTheme.muted2)
                }
                if active {
                    Image(systemName: "checkmark")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(CinemaTheme.amber)
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 7)
            .background(active ? CinemaTheme.amberSoft : Color.clear)
            .clipShape(RoundedRectangle(cornerRadius: 8))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private func tuneRow(label: String, valueText: String, onMinus: @escaping () -> Void, onPlus: @escaping () -> Void) -> some View {
        HStack {
            Text(label)
                .font(.system(size: 12.5))
                .foregroundColor(CinemaTheme.muted)
            Spacer()
            Button("-") { onMinus() }
                .buttonStyle(GlassPillButtonStyle(compact: true))
            Text(valueText)
                .font(.system(size: 12.5, weight: .semibold, design: .monospaced))
                .foregroundColor(CinemaTheme.ivory)
                .frame(width: 54, alignment: .center)
            Button("+") { onPlus() }
                .buttonStyle(GlassPillButtonStyle(compact: true))
        }
        .padding(.horizontal, 6)
    }

    /* ==================== Playback & Micro-Feedback Logic ==================== */

    @MainActor
    private func togglePlayPauseWithFeedback() {
        let willPause = !engine.getPaused()
        engine.togglePause()
        triggerCenterFeedback(icon: willPause ? "pause.fill" : "play.fill", label: willPause ? "已暂停" : "继续播放")
        wakeHud()
    }

    @MainActor
    private func seekWithFeedback(_ delta: Double) {
        engine.seekRelative(delta)
        let label = delta > 0 ? "+\(Int(delta))s" : "\(Int(delta))s"
        triggerCenterFeedback(icon: delta > 0 ? "goforward.10" : "gobackward.10", label: label)
        wakeHud()
    }

    @MainActor
    private func triggerCenterFeedback(icon: String, label: String) {
        centerFeedbackWork?.cancel()
        centerFeedback = CenterFeedbackState(icon: icon, label: label)
        let work = DispatchWorkItem {
            Task { @MainActor in centerFeedback = nil }
        }
        centerFeedbackWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.65, execute: work)
    }

    @MainActor
    private func triggerVolumeHud() {
        volHudWork?.cancel()
        showVolHud = true
        let work = DispatchWorkItem {
            Task { @MainActor in showVolHud = false }
        }
        volHudWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5, execute: work)
    }

    @MainActor
    private func openMedia(item: MediaItem, file: MediaFile) {
        saveProgressNow()
        releaseProxyStream()
        pendingAudioKey = nil
        currentItem = item
        currentFile = file
        cloudSubs = item.subtitles
        onlineSubs = []
        activeCloudSubFid = ""
        activeOnlineSubUrl = ""
        activeExternalSubPath = ""
        externalSubIsAutoOnline = false
        userManualSubOverride = false
        detectedHardsub = UserDefaults.standard.string(forKey: "qb_hardsub_\(file.fid)") == "1"
        hardsubGuardRunning = false
        subDelay = 0.0
        onlineSubSearched = false
        onlineSubSearching = false
        subEnabled = true
        eofHandled = false
        errorMessage = ""
        timePos = 0
        duration = 0
        cacheTime = 0
        let fileProvider = file.provider.isEmpty ? (item.provider.isEmpty ? "quark" : item.provider) : file.provider
        let is115 = fileProvider.lowercased() == "115"
        loadingText = is115 ? "正在获取 115 高清片源…" : "正在获取夸克高清片源…"
        wakeHud()

        loadGeneration += 1
        let gen = loadGeneration
        let prefer = app.store.getPrefStr("quality", fallback: "auto")

        Task {
            do {
                var info: PlayStreamInfo?
                if is115 {
                    let pc = file.pickCode.isEmpty ? file.fid : file.pickCode
                    info = try await app.net115.getPlayStream(pickCode: pc, prefer: prefer)
                } else {
                    info = try await app.quark.getTranscodeStream(fid: file.fid, prefer: prefer)
                }
                guard gen == loadGeneration else { return }

                if !is115 && (info == nil || info?.selected == nil) {
                    let dlUrl = try await app.quark.getDownloadUrl(fid: file.fid)
                    guard gen == loadGeneration else { return }
                    let direct = VideoVariant(resolution: "raw", url: dlUrl, format: file.ext, userAgent: QuarkClient.pcClientUA, referer: "https://pan.quark.cn/")
                    info = PlayStreamInfo(fid: file.fid, selected: direct, all: [direct])
                }

                guard let finalInfo = info, let picked = finalInfo.selected else {
                    errorMessage = "无法解析视频播放地址"
                    loadingText = ""
                    return
                }

                streamInfo = finalInfo
                currentVariant = picked

                var startSec: Double = 0
                if let saved = app.store.getFileProgress(itemId: item.id, fid: file.fid),
                   saved.time > 20,
                   saved.duration <= 0 || saved.time < saved.duration - 20 {
                    startSec = saved.time
                    showPlayerToast("已从 \(JsonHelper.formatTime(startSec)) 继续播放")
                }

                applyHeaders(for: picked, is115: is115)
                engine.setVolume(volume)
                engine.setMute(isMuted)
                engine.setSpeed(speed)
                engine.setSubScale(subScale)
                engine.setSubDelay(subDelay)
                applySubtitlePosition(external: false)
                engine.setBrightness(vidBrightness)
                engine.setContrast(vidContrast)
                engine.setSaturation(vidSaturation)
                engine.setGamma(vidGamma)
                engine.setAspectMode(aspectMode)
                let audCh = app.store.getPrefStr("audioChannels", fallback: "auto-safe")
                engine.setAudioChannels(audCh)
                engine.setHwdec(hwdecEnabled)
                engine.loadMedia(url: resolvePlayableUrl(for: picked, is115: is115), startSeconds: startSec)

                await ensureBestEmbeddedSubtitle(generation: gen)
            } catch {
                guard gen == loadGeneration else { return }
                loadingText = ""
                errorMessage = error.localizedDescription
            }
        }
    }

    @MainActor
    private func releaseProxyStream() {
        if let url = activeProxyUrl {
            LocalStreamProxy.shared.unregisterStream(url)
            activeProxyUrl = nil
        }
    }

    @MainActor
    private func resolvePlayableUrl(for variant: VideoVariant, is115: Bool) -> String {
        releaseProxyStream()
        let isRaw = variant.isOriginal || variant.format.lowercased() == "direct"
        guard isRaw else { return variant.url }
        let ck = is115 ? (variant.cookie.isEmpty ? app.net115.cookie : variant.cookie) : app.quark.cookie
        let ua = is115
            ? (variant.userAgent.isEmpty ? Netdisk115Client.ua115Browser : variant.userAgent)
            : (variant.userAgent.isEmpty ? QuarkClient.pcClientUA : variant.userAgent)
        let ref = is115
            ? (variant.referer.isEmpty ? Netdisk115Client.referer115 : variant.referer)
            : (variant.referer.isEmpty ? "https://pan.quark.cn/" : variant.referer)
        let orig = is115 ? Netdisk115Client.origin115 : "https://pan.quark.cn"
        let sz = variant.size > 0 ? variant.size : currentFile.size
        let fidSnap = currentFile.fid
        let pcSnap = currentFile.pickCode
        let qClient = app.quark
        let n115Client = app.net115
        let refresh: @Sendable () async -> (url: String, cookie: String)? = {
            if is115 {
                let code = pcSnap.isEmpty ? fidSnap : pcSnap
                guard !code.isEmpty,
                      let result = try? await n115Client.getDownloadUrlWithCookie(pickCode: code, force: true) else { return nil }
                return (result.url, result.cookie.isEmpty ? n115Client.cookie : result.cookie)
            }
            guard !fidSnap.isEmpty, let url = try? await qClient.getDownloadUrl(fid: fidSnap, force: true) else { return nil }
            return (url, qClient.cookie)
        }
        let proxy = LocalStreamProxy.shared.registerStream(
            remoteUrl: variant.url,
            cookie: ck,
            userAgent: ua,
            referer: ref,
            origin: orig,
            knownSize: sz,
            ext: currentFile.ext.isEmpty ? "mkv" : currentFile.ext,
            refreshAuth: refresh
        )
        activeProxyUrl = proxy
        return proxy ?? variant.url
    }

    private func applyHeaders(for variant: VideoVariant, is115: Bool) {
        if is115 {
            engine.setCookieHeaders(
                variant.cookie.isEmpty ? app.net115.cookie : variant.cookie,
                referer: variant.referer.isEmpty ? Netdisk115Client.referer115 : variant.referer,
                origin: Netdisk115Client.origin115,
                userAgent: variant.userAgent.isEmpty ? Netdisk115Client.ua115Browser : variant.userAgent
            )
        } else {
            engine.setCookieHeaders(
                app.quark.cookie,
                referer: variant.referer.isEmpty ? "https://pan.quark.cn/" : variant.referer,
                origin: "https://pan.quark.cn",
                userAgent: variant.userAgent.isEmpty ? QuarkClient.webUA : variant.userAgent
            )
        }
    }

    @MainActor
    private func beginManualSubtitle() -> Int {
        subtitleRevision += 1
        userManualSubOverride = true
        return subtitleRevision
    }

    @MainActor
    private func canAttachSubtitle(_ gen: Int, manualRevision: Int? = nil) -> Bool {
        guard gen == loadGeneration else { return false }
        if let revision = manualRevision {
            // A new manual selection can re-enable previously disabled subtitles.
            return userManualSubOverride && revision == subtitleRevision
        }
        return subEnabled && !userManualSubOverride && !detectedHardsub && activeExternalSubPath.isEmpty
    }

    @MainActor
    private func ensureBestEmbeddedSubtitle(generation gen: Int) async {
        for _ in 0..<24 {
            guard canAttachSubtitle(gen) else { return }
            if engine.getDuration() > 0 && engine.getInt64("video-params/w") > 0 { break }
            try? await Task.sleep(nanoseconds: 250_000_000)
        }
        guard canAttachSubtitle(gen) else { return }

        var embSubs = engine.getTracks().filter { $0.type == "sub" && !$0.external }
        for _ in 0..<5 where embSubs.isEmpty {
            try? await Task.sleep(nanoseconds: 250_000_000)
            guard canAttachSubtitle(gen) else { return }
            embSubs = engine.getTracks().filter { $0.type == "sub" && !$0.external }
        }

        if !embSubs.isEmpty {
            let chosen = embSubs.first(where: { isChineseSubTrack($0) }) ?? embSubs.first(where: { $0.selected }) ?? embSubs[0]
            engine.removeExternalSubtitles()
            engine.setSubTrack(chosen.id)
            configureSelectedSubtitle(external: false)
            tracks = engine.getTracks()
            return
        }

        if let defSub = pickBestSubtitle(for: currentFile) {
            await attachCloudSubtitle(defSub, generation: gen, silent: true)
            return
        }

        await ensureOnlineSubtitleFallback(generation: gen, autoAttach: true)
    }

    @MainActor
    private func attachOnlineSubtitle(_ sub: OnlineSubtitleCandidate, generation gen: Int, silent: Bool, manualRevision: Int) async {
        for _ in 0..<40 {
            guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
            if engine.getDuration() > 0 && engine.getInt64("video-params/w") > 0 { break }
            try? await Task.sleep(nanoseconds: 250_000_000)
        }
        guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
        let vidDur = engine.getDuration()
        guard let localUrl = await OnlineSubtitleService.downloadToLocal(store: app.store, sub: sub, videoDurationSec: vidDur) else {
            if !silent && canAttachSubtitle(gen, manualRevision: manualRevision) { showPlayerToast("在线字幕文件无效或时间轴不匹配") }
            return
        }
        guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
        UserDefaults.standard.removeObject(forKey: "qb_hardsub_\(currentFile.fid)")
        externalSubIsAutoOnline = false
        activeExternalSubPath = localUrl.path
        activeOnlineSubUrl = sub.url
        activeCloudSubFid = ""
        subEnabled = true

        engine.removeExternalSubtitles()
        engine.addSubtitle(localPath: localUrl.path, select: true)
        configureSelectedSubtitle(external: true)
        tracks = engine.getTracks()
        let cleanName = (sub.name as NSString).deletingPathExtension
        showPlayerToast(silent ? "已自动匹配在线字幕：\(cleanName)" : "已切换在线字幕：\(cleanName)")
    }

    private func captureAndAnalyzePair(generation gen: Int, tag: String) async -> HardsubPairResult? {
        guard gen == loadGeneration, engine.isReady else { return nil }
        let tmp = NSTemporaryDirectory()
        let p1 = (tmp as NSString).appendingPathComponent("qb_hs_\(tag)_a.png")
        let p2 = (tmp as NSString).appendingPathComponent("qb_hs_\(tag)_b.png")
        defer {
            try? FileManager.default.removeItem(atPath: p1)
            try? FileManager.default.removeItem(atPath: p2)
        }
        guard engine.captureRawVideoFrame(to: p1),
              let f1 = HardsubDetector.decodeImageFile(at: p1) else { return nil }
        try? await Task.sleep(nanoseconds: 360_000_000)
        guard gen == loadGeneration, engine.isReady,
              engine.captureRawVideoFrame(to: p2),
              let f2 = HardsubDetector.decodeImageFile(at: p2) else { return nil }
        return HardsubDetector.compareFramePair(f1, f2)
    }

    @MainActor
    private func confirmDetectedHardsub(generation gen: Int, fid: String) {
        guard gen == loadGeneration, !userManualSubOverride else { return }
        detectedHardsub = true
        UserDefaults.standard.set("1", forKey: "qb_hardsub_\(fid)")
        if externalSubIsAutoOnline {
            activeExternalSubPath = ""
            activeOnlineSubUrl = ""
            activeCloudSubFid = ""
            externalSubIsAutoOnline = false
            subEnabled = false
            engine.setSubTrack(0)
            engine.setSubVisible(false)
            engine.removeExternalSubtitles()
            tracks = engine.getTracks()
            showPlayerToast("检测到视频内嵌硬字幕，已自动关闭重叠的在线字幕")
        }
    }

    @MainActor
    private func detachAutoOnlineOnCaptureFailure(generation gen: Int) {
        guard gen == loadGeneration, !userManualSubOverride else { return }
        if externalSubIsAutoOnline {
            activeExternalSubPath = ""
            activeOnlineSubUrl = ""
            activeCloudSubFid = ""
            externalSubIsAutoOnline = false
            subEnabled = false
            engine.setSubTrack(0)
            engine.setSubVisible(false)
            engine.removeExternalSubtitles()
            tracks = engine.getTracks()
            showPlayerToast("当前画面无法检测硬字幕，已取消自动在线字幕以避免重叠，可在字幕菜单手动选择")
        }
    }

    @MainActor
    private func runHardsubGuard(generation gen: Int, fid: String, attachedPath: String) {
        guard !hardsubGuardRunning, !fid.isEmpty else { return }
        hardsubGuardRunning = true
        Task {
            defer { Task { @MainActor in hardsubGuardRunning = false } }
            let probeTimes = OnlineSubtitleService.extractDialogueProbeTimes(from: attachedPath)
            var samples = 0
            var captureFailures = 0
            var firstFullFrame: HardsubPairResult?
            var firstFullFrameSec: Double = -1

            while gen == loadGeneration && samples < 6 && !userManualSubOverride && externalSubIsAutoOnline {
                try? await Task.sleep(nanoseconds: 3_500_000_000)
                guard gen == loadGeneration, !userManualSubOverride, externalSubIsAutoOnline else { return }
                guard engine.isReady, !engine.getPaused(), engine.getDuration() > 0 else { continue }
                let pos = engine.getTimePos()
                if pos < 8.0 { continue }
                if let nextProbe = probeTimes.first(where: { ($0 - pos) > 0.3 && ($0 - pos) <= 2.2 }) {
                    try? await Task.sleep(nanoseconds: UInt64((nextProbe - pos) * 1_000_000_000))
                }
                guard gen == loadGeneration, !userManualSubOverride, externalSubIsAutoOnline, !engine.getPaused() else { continue }
                samples += 1
                guard let pair = await captureAndAnalyzePair(generation: gen, tag: "\(gen)_\(samples)") else {
                    guard gen == loadGeneration, !userManualSubOverride, externalSubIsAutoOnline else { return }
                    captureFailures += 1
                    if captureFailures >= 2 {
                        detachAutoOnlineOnCaptureFailure(generation: gen)
                        return
                    }
                    continue
                }
                captureFailures = 0
                if pair.confirmedLetterbox {
                    confirmDetectedHardsub(generation: gen, fid: fid)
                    return
                }
                if pair.hasFullFrameCandidate {
                    let nowPos = engine.getTimePos()
                    if firstFullFrame == nil {
                        firstFullFrame = pair
                        firstFullFrameSec = nowPos
                    } else if abs(nowPos - firstFullFrameSec) >= 2.5 &&
                        HardsubDetector.hasSubtitleChangedBetween(firstFullFrame, pair) {
                        confirmDetectedHardsub(generation: gen, fid: fid)
                        return
                    }
                }
            }
            if gen == loadGeneration && samples >= 6 && !detectedHardsub && !userManualSubOverride {
                let k = "qb_hardsub_\(fid)"
                if UserDefaults.standard.string(forKey: k) == nil {
                    UserDefaults.standard.set("0", forKey: k)
                }
            }
        }
    }

    @MainActor
    private func ensureOnlineSubtitleFallback(generation gen: Int, autoAttach: Bool, forceRefresh: Bool = false) async {
        for _ in 0..<24 {
            guard gen == loadGeneration else { return }
            if engine.getDuration() > 0 && engine.getInt64("video-params/w") > 0 { break }
            try? await Task.sleep(nanoseconds: 250_000_000)
        }
        guard gen == loadGeneration else { return }

        let vidDur = engine.getDuration()
        let hsKey = "qb_hardsub_\(currentFile.fid)"
        let cachedHs = UserDefaults.standard.string(forKey: hsKey) ?? ""
        if autoAttach && !userManualSubOverride {
            if cachedHs == "1" {
                detectedHardsub = true
                subEnabled = false
                return
            }
            if HardsubDetector.hasExplicitHardsubFilename(currentFile.name) && cachedHs != "0" {
                detectedHardsub = true
                UserDefaults.standard.set("1", forKey: hsKey)
                subEnabled = false
                showPlayerToast("检测到内嵌硬字幕片源，已跳过在线字幕")
                return
            }
        }

        if (!onlineSubSearched || forceRefresh) && !onlineSubSearching {
            onlineSubSearching = true
            let itemSnap = currentItem
            let fileSnap = currentFile
            let n115Snap = app.net115
            let found = await OnlineSubtitleService.search(item: itemSnap, file: fileSnap, net115: n115Snap, videoDurationSec: vidDur)
            onlineSubSearching = false
            guard gen == loadGeneration else { return }
            onlineSubs = found
            onlineSubSearched = true
        }
        if autoAttach && gen == loadGeneration && subEnabled && !userManualSubOverride && !detectedHardsub && activeExternalSubPath.isEmpty && !onlineSubs.isEmpty {
            if cachedHs != "0" && engine.getTimePos() > 6.0 && !engine.getPaused() {
                let prePair = await captureAndAnalyzePair(generation: gen, tag: "pre_\(gen)")
                guard canAttachSubtitle(gen), !detectedHardsub else { return }
                guard let validPre = prePair else {
                    subEnabled = false
                    showPlayerToast("当前画面无法检测硬字幕，已暂不自动挂载在线字幕，可在字幕菜单手动选择")
                    return
                }
                if validPre.confirmedLetterbox {
                    detectedHardsub = true
                    UserDefaults.standard.set("1", forKey: hsKey)
                    subEnabled = false
                    showPlayerToast("检测到视频内嵌硬字幕，已跳过在线字幕")
                    return
                }
            }
            for cand in onlineSubs.prefix(3) {
                guard gen == loadGeneration && subEnabled && !userManualSubOverride && activeExternalSubPath.isEmpty else { break }
                if let localUrl = await OnlineSubtitleService.downloadToLocal(store: app.store, sub: cand, videoDurationSec: vidDur) {
                    guard canAttachSubtitle(gen), !detectedHardsub else { return }
                    activeExternalSubPath = localUrl.path
                    activeOnlineSubUrl = cand.url
                    activeCloudSubFid = ""
                    externalSubIsAutoOnline = true
                    engine.removeExternalSubtitles()
                    engine.addSubtitle(localPath: localUrl.path, select: true)
                    configureSelectedSubtitle(external: true)
                    tracks = engine.getTracks()
                    let cleanName = (cand.name as NSString).deletingPathExtension
                    showPlayerToast("已自动匹配在线字幕：\(cleanName)")
                    if cachedHs != "0" {
                        runHardsubGuard(generation: gen, fid: currentFile.fid, attachedPath: localUrl.path)
                    }
                    break
                }
            }
        }
    }

    private func isChineseSubTrack(_ t: MpvTrackInfo) -> Bool {
        let s = "\(t.lang) \(t.title)".lowercased()
        return s.contains("zh") || s.contains("chi") || s.contains("chs") || s.contains("cht")
            || s.contains("zho") || s.contains("cmn") || s.contains("中文") || s.contains("简")
            || s.contains("繁") || s.contains("双语") || s.contains("国语")
    }

    private func pickBestSubtitle(for file: MediaFile) -> SubtitleTrack? {
        MediaParser.pickBestSubtitleForFile(cloudSubs, file: file, isTv: currentItem.kind == "tv")
    }

    @MainActor
    private func attachCloudSubtitle(_ sub: SubtitleTrack, generation gen: Int, silent: Bool, manualRevision: Int? = nil) async {
        guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
        do {
            let localUrl: URL
            if sub.provider.lowercased() == "115" {
                localUrl = try await app.net115.downloadSubtitleToLocal(sub)
            } else {
                localUrl = try await app.quark.downloadSubtitleToLocal(sub)
            }
            for _ in 0..<40 {
                guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
                if engine.getDuration() > 0 && engine.getInt64("video-params/w") > 0 { break }
                try? await Task.sleep(nanoseconds: 250_000_000)
            }
            guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
            if manualRevision != nil {
                UserDefaults.standard.removeObject(forKey: "qb_hardsub_\(currentFile.fid)")
            }
            externalSubIsAutoOnline = false
            activeExternalSubPath = localUrl.path
            activeCloudSubFid = sub.fid
            activeOnlineSubUrl = ""
            subEnabled = true

            engine.removeExternalSubtitles()
            engine.addSubtitle(localPath: localUrl.path, select: true)
            configureSelectedSubtitle(external: true)
            tracks = engine.getTracks()
            let cleanName = (sub.name as NSString).deletingPathExtension
            showPlayerToast(silent ? "已加载字幕：\(cleanName)" : "已切换字幕：\(cleanName)")
        } catch {
            guard canAttachSubtitle(gen, manualRevision: manualRevision) else { return }
            if !silent { showPlayerToast("字幕加载失败：\(error.localizedDescription)") }
        }
    }

    @MainActor
    private func restoreAudio(_ key: String, from available: [MpvTrackInfo]) {
        if !key.isEmpty, let match = available.first(where: { "\($0.lang)|\($0.title)" == key }) {
            if !match.selected { engine.setAudioTrack(match.id) }
        } else if let first = available.first, !available.contains(where: { $0.selected }) {
            engine.setAudioTrack(first.id)
        }
    }

    @MainActor
    private func switchResolution(to target: VideoVariant) {
        guard streamInfo != nil else { return }
        activePopup = .none

        let keepTime = max(engine.getTimePos(), timePos)
        let wasPaused = engine.getPaused()

        // Snapshot active audio & embedded subtitle selection before stream reload
        let preTracks = engine.getTracks()
        let activeAudio = preTracks.first(where: { $0.type == "audio" && $0.selected })
        let activeEmbSub = preTracks.first(where: { $0.type == "sub" && $0.selected && !$0.external })
        let keepAudioKey: String
        if let activeAudio = activeAudio, (!activeAudio.lang.isEmpty || !activeAudio.title.isEmpty) {
            keepAudioKey = "\(activeAudio.lang)|\(activeAudio.title)"
        } else {
            keepAudioKey = ""
        }
        let keepEmbSubKey = (activeExternalSubPath.isEmpty ? activeEmbSub.map { "\($0.lang)|\($0.title)" } : nil) ?? ""
        let wasAutoOnline = externalSubIsAutoOnline && !userManualSubOverride

        currentVariant = target
        app.store.savePref("quality", target.resolution)
        loadingText = "正在切换至 \(target.displayLabel)…"

        loadGeneration += 1
        let gen = loadGeneration
        let subRevision = subtitleRevision
        let savedAudioRevision = audioRevision
        pendingAudioKey = nil
        let needReattachSub = !activeExternalSubPath.isEmpty
        let subPathCopy = activeExternalSubPath
        let subOnCopy = subEnabled

        let fileProv = currentFile.provider.isEmpty ? (currentItem.provider.isEmpty ? "quark" : currentItem.provider) : currentFile.provider
        let is115 = fileProv.lowercased() == "115"
        let pc = currentFile.pickCode.isEmpty ? currentFile.fid : currentFile.pickCode

        Task {
            do {
                if let si = streamInfo, si.expiresAt - JsonHelper.nowMs() < 60_000 {
                    let refreshed: PlayStreamInfo? = is115
                        ? try await app.net115.getPlayStream(pickCode: pc, prefer: target.resolution, forceRefresh: true)
                        : try await app.quark.getTranscodeStream(fid: currentFile.fid, prefer: target.resolution, forceRefresh: true)
                    if let refreshed = refreshed {
                        guard gen == loadGeneration else { return }
                        streamInfo = refreshed
                        if let sel = refreshed.selected { currentVariant = sel }
                    }
                }

                guard gen == loadGeneration, let activeVar = currentVariant else { return }
                applyHeaders(for: activeVar, is115: is115)
                let targetUrl = resolvePlayableUrl(for: activeVar, is115: is115)
                engine.loadMedia(url: targetUrl, startSeconds: keepTime)
                if wasPaused { engine.setPaused(true) }

                try? await Task.sleep(nanoseconds: 350_000_000)
                for idx in 0..<64 {
                    guard gen == loadGeneration else { return }
                    try? await Task.sleep(nanoseconds: 250_000_000)
                    if (engine.getString("path") == targetUrl || idx >= 4) && engine.getDuration() > 0 && engine.getInt64("video-params/w") > 0 {
                        try? await Task.sleep(nanoseconds: 450_000_000)
                        guard gen == loadGeneration else { return }
                        engine.setSpeed(speed)
                        if savedAudioRevision == audioRevision {
                            restoreAudio(keepAudioKey, from: engine.getTracks().filter { $0.type == "audio" })
                            pendingAudioKey = keepAudioKey
                            audioRecheckAt = JsonHelper.nowMs() + 1200
                        }
                        guard subRevision == subtitleRevision else {
                            tracks = engine.getTracks()
                            loadingText = ""
                            break
                        }
                        let postSubs = engine.getTracks().filter { $0.type == "sub" && !$0.external }
                        if !subOnCopy && (userManualSubOverride || postSubs.isEmpty) {
                            engine.setSubTrack(0)
                            engine.setSubVisible(false)
                        } else if !postSubs.isEmpty && (!subOnCopy || wasAutoOnline || subPathCopy.isEmpty) {
                            if !subOnCopy && detectedHardsub {
                                engine.setSubTrack(0)
                                engine.setSubVisible(false)
                            } else {
                                subEnabled = true
                                activeExternalSubPath = ""
                                activeOnlineSubUrl = ""
                                externalSubIsAutoOnline = false
                                engine.removeExternalSubtitles()
                                if !keepEmbSubKey.isEmpty,
                                   let matchSub = postSubs.first(where: { "\($0.lang)|\($0.title)" == keepEmbSubKey }) {
                                    engine.setSubTrack(matchSub.id)
                                    configureSelectedSubtitle(external: false)
                                } else if let autoSub = postSubs.first(where: { isChineseSubTrack($0) }) ?? postSubs.first {
                                    engine.setSubTrack(autoSub.id)
                                    configureSelectedSubtitle(external: false)
                                }
                            }
                        } else if needReattachSub {
                            engine.removeExternalSubtitles()
                            engine.addSubtitle(localPath: subPathCopy, select: true)
                            configureSelectedSubtitle(external: true)
                        } else if let defSub = pickBestSubtitle(for: currentFile) {
                            await attachCloudSubtitle(defSub, generation: gen, silent: true)
                        } else if !detectedHardsub {
                            await ensureOnlineSubtitleFallback(generation: gen, autoAttach: true)
                        }

                        guard gen == loadGeneration else { return }
                        tracks = engine.getTracks()
                        loadingText = ""
                        break
                    }
                }

                guard gen == loadGeneration else { return }
                showPlayerToast("已切换至 \(activeVar.displayLabel)" + (activeVar.height > 0 ? " (\(activeVar.height)p)" : ""))
            } catch {
                guard gen == loadGeneration else { return }
                loadingText = ""
                showPlayerToast("画质切换失败：\(error.localizedDescription)")
            }
        }
    }

    @MainActor
    private func pickLocalSubtitle() {
        let panel = NSOpenPanel()
        panel.title = "选择本地字幕文件"
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.allowedContentTypes = [
            UTType(filenameExtension: "srt") ?? .plainText,
            UTType(filenameExtension: "ass") ?? .plainText,
            UTType(filenameExtension: "ssa") ?? .plainText,
            UTType(filenameExtension: "vtt") ?? .plainText
        ]
        if panel.runModal() == .OK, let url = panel.url {
            loadLocalSubtitle(url: url)
        }
    }

    private func handleDroppedSubtitle(providers: [NSItemProvider]) -> Bool {
        for provider in providers {
            if provider.canLoadObject(ofClass: URL.self) {
                let gen = loadGeneration
                let revision = subtitleRevision
                _ = provider.loadObject(ofClass: URL.self) { url, _ in
                    guard let url = url, MediaParser.isSubtitle(url.lastPathComponent) else { return }
                    Task { @MainActor in
                        guard gen == loadGeneration, revision == subtitleRevision else { return }
                        self.loadLocalSubtitle(url: url)
                    }
                }
                return true
            }
        }
        return false
    }

    @MainActor
    private func loadLocalSubtitle(url: URL) {
        do {
            let data = try Data(contentsOf: url)
            let saved = app.store.saveSubtitleUtf8(fid: "local:\(url.path)", fileName: url.lastPathComponent, rawData: data)
            subtitleRevision += 1
            userManualSubOverride = true
            externalSubIsAutoOnline = false
            UserDefaults.standard.removeObject(forKey: "qb_hardsub_\(currentFile.fid)")
            activeExternalSubPath = saved.path
            activeCloudSubFid = ""
            activeOnlineSubUrl = ""
            subEnabled = true
            engine.removeExternalSubtitles()
            engine.addSubtitle(localPath: saved.path, select: true)
            configureSelectedSubtitle(external: true)
            tracks = engine.getTracks()
            showPlayerToast("已加载本地字幕：\(url.lastPathComponent)")
        } catch {
            showPlayerToast("加载字幕失败：\(error.localizedDescription)")
        }
    }

    @MainActor
    private func pollPlayback() {
        guard engine.isReady else { return }
        let pos = engine.getTimePos()
        let dur = engine.getDuration()
        let cache = engine.getCacheDuration()
        let paused = engine.getPaused()
        let buf = engine.isBuffering()

        if !isDraggingSeek { timePos = pos }
        duration = dur
        cacheTime = cache
        isPaused = paused
        isBuffering = buf
        tracks = engine.getTracks()
        if let key = pendingAudioKey, JsonHelper.nowMs() >= audioRecheckAt {
            let available = audioTracks
            let matched = !key.isEmpty && available.contains { "\($0.lang)|\($0.title)" == key }
            if !available.isEmpty && (key.isEmpty || matched || JsonHelper.nowMs() >= audioRecheckAt + 4000) {
                pendingAudioKey = nil
                restoreAudio(key, from: available)
            }
        }
        clockText = Self.currentClock()
        if statsVisible {
            statsPollCount += 1
            if statsPollCount >= 3 {
                statsPollCount = 0
                refreshStatsText()
            }
        }

        if dur > 0 && (!buf || paused) && !loadingText.isEmpty {
            loadingText = ""
        } else if dur > 0 && buf && !paused && loadingText.isEmpty {
            loadingText = "缓冲中…"
        }

        let now = JsonHelper.nowMs()
        if dur > 30 && pos > 5 && now - lastProgressSaveMs >= 5000 {
            lastProgressSaveMs = now
            app.recordProgress(itemId: currentItem.id, fid: currentFile.fid, time: pos, duration: dur)
        }

        if engine.isEofReached() && !eofHandled && dur > 10 {
            eofHandled = true
            saveProgressNow()
            if let next = nextEpisode() {
                showPlayerToast("即将播放下一集…")
                openMedia(item: currentItem, file: next)
            } else {
                wakeHud()
            }
        }
    }

    private func nextEpisode() -> MediaFile? {
        guard currentItem.kind == "tv" else { return nil }
        let ordered = currentItem.displayFiles(providerFilter: "all")
        guard let idx = ordered.firstIndex(where: {
            $0.fid == currentFile.fid || ($0.episode != nil && $0.episode == currentFile.episode && ($0.season ?? 1) == (currentFile.season ?? 1))
        }), idx + 1 < ordered.count else { return nil }
        let target = ordered[idx + 1]
        let curProv = currentFile.provider.isEmpty ? "quark" : currentFile.provider.lowercased()
        if let ep = target.episode,
           let sameProv = currentItem.files.first(where: {
               ($0.provider.isEmpty ? "quark" : $0.provider.lowercased()) == curProv &&
               ($0.season ?? 1) == (target.season ?? 1) && $0.episode == ep
           }) {
            return sameProv
        }
        return target
    }

    @MainActor
    private func saveProgressNow() {
        let pos = max(engine.getTimePos(), timePos)
        let dur = max(engine.getDuration(), duration)
        if dur > 20 && pos > 5 {
            app.recordProgress(itemId: currentItem.id, fid: currentFile.fid, time: pos, duration: dur)
        }
    }

    @MainActor
    private func closeAndCleanup() {
        saveProgressNow()
        if let win = NSApp.keyWindow, win.styleMask.contains(.fullScreen) {
            win.toggleFullScreen(nil)
        }
        loadGeneration += 1
        releaseProxyStream()
        engine.stopPlayback()
        app.closePlayer()
    }

    @MainActor
    private func toggleFullscreen() {
        NSApp.keyWindow?.toggleFullScreen(nil)
    }

    @MainActor
    private func togglePopup(_ kind: ActivePopup) {
        withAnimation(.easeOut(duration: 0.2)) {
            activePopup = (activePopup == kind) ? .none : kind
        }
        wakeHud()
    }

    @MainActor
    private func wakeHud() {
        hudVisible = true
        hideHudWorkItem?.cancel()
        let work = DispatchWorkItem {
            Task { @MainActor in
                if !isPaused && activePopup == .none && !isDraggingSeek {
                    hudVisible = false
                }
            }
        }
        hideHudWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 3.0, execute: work)
    }

    @MainActor
    private func showPlayerToast(_ msg: String) {
        toastWorkItem?.cancel()
        playerToast = msg
        let work = DispatchWorkItem {
            Task { @MainActor in playerToast = "" }
        }
        toastWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.4, execute: work)
    }

    @MainActor
    private func installKeyMonitor() {
        guard keyMonitor == nil else { return }
        keyMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if NSApp.keyWindow?.firstResponder is NSTextView {
                return event
            }
            switch event.keyCode {
            case 49: // Space
                Task { @MainActor in togglePlayPauseWithFeedback() }
                return nil
            case 123: // Left arrow
                Task { @MainActor in seekWithFeedback(-10) }
                return nil
            case 124: // Right arrow
                Task { @MainActor in seekWithFeedback(10) }
                return nil
            case 126: // Up arrow
                Task { @MainActor in
                    volume = min(100, volume + 5)
                    isMuted = false
                    engine.setMute(false)
                    engine.setVolume(volume)
                    triggerVolumeHud()
                    wakeHud()
                }
                return nil
            case 125: // Down arrow
                Task { @MainActor in
                    volume = max(0, volume - 5)
                    engine.setVolume(volume)
                    triggerVolumeHud()
                    wakeHud()
                }
                return nil
            case 53: // Esc
                Task { @MainActor in
                    if activePopup != .none {
                        activePopup = .none
                    } else if let win = NSApp.keyWindow, win.styleMask.contains(.fullScreen) {
                        win.toggleFullScreen(nil)
                    } else {
                        closeAndCleanup()
                    }
                }
                return nil
            default:
                break
            }

            if let ch = event.charactersIgnoringModifiers?.lowercased() {
                if ch == "f" {
                    Task { @MainActor in toggleFullscreen() }
                    return nil
                } else if ch == "m" {
                    Task { @MainActor in
                        isMuted.toggle()
                        engine.setMute(isMuted)
                        triggerVolumeHud()
                    }
                    return nil
                } else if ch == "i" {
                    Task { @MainActor in toggleStatsOverlay() }
                    return nil
                }
            }
            return event
        }
    }

    private func removeKeyMonitor() {
        if let m = keyMonitor {
            NSEvent.removeMonitor(m)
            keyMonitor = nil
        }
    }
}
