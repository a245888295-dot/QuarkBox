import AppKit
import SwiftUI
import QuartzCore
import OpenGL.GL3
import CLibMpvBridge
import QuarkBoxCore

private func mpvRenderUpdateCallback(_ ctx: UnsafeMutableRawPointer?) {
    guard let ctx = ctx else { return }
    let layer = Unmanaged<MpvOpenGLLayer>.fromOpaque(ctx).takeUnretainedValue()
    layer.scheduleRedraw()
}

public final class MpvOpenGLLayer: CAOpenGLLayer {
    private let renderLock = NSLock()
    private let drawLock = NSLock()
    fileprivate var mpvHandle: UnsafeMutableRawPointer?
    private var renderContext: UnsafeMutableRawPointer?
    private var isTearingDown = false
    private var glCtx: CGLContextObj?

    public override init() {
        super.init()
        isAsynchronous = false
        autoresizingMask = [.layerWidthSizable, .layerHeightSizable]
        backgroundColor = NSColor.black.cgColor
        isOpaque = true
        contentsScale = NSScreen.main?.backingScaleFactor ?? 2.0
    }

    public override init(layer: Any) {
        super.init(layer: layer)
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
    }

    public func attach(mpv: UnsafeMutableRawPointer?) {
        renderLock.lock()
        mpvHandle = mpv
        isTearingDown = false
        renderLock.unlock()
        scheduleRedraw()
    }

    public func shutdownRenderContext() {
        drawLock.lock()
        defer { drawLock.unlock() }
        renderLock.lock()
        isTearingDown = true
        let rc = renderContext
        let ctx = glCtx
        renderContext = nil
        mpvHandle = nil
        renderLock.unlock()

        if let rc = rc {
            qb_mpv_render_context_set_update_cb(rc, nil, nil)
            if let ctx = ctx {
                CGLLockContext(ctx)
                CGLSetCurrentContext(ctx)
                qb_mpv_render_context_free(rc)
                CGLSetCurrentContext(nil)
                CGLUnlockContext(ctx)
            } else {
                qb_mpv_render_context_free(rc)
            }
        }
    }

    fileprivate func scheduleRedraw() {
        DispatchQueue.main.async { [weak self] in
            guard let self = self else { return }
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            self.setNeedsDisplay()
            CATransaction.commit()
        }
    }

    public override func copyCGLPixelFormat(forDisplayMask mask: UInt32) -> CGLPixelFormatObj {
        let primaryAttrs: [CGLPixelFormatAttribute] = [
            kCGLPFAOpenGLProfile,
            CGLPixelFormatAttribute(kCGLOGLPVersion_3_2_Core.rawValue),
            kCGLPFAAccelerated,
            kCGLPFADoubleBuffer,
            kCGLPFAAllowOfflineRenderers,
            kCGLPFASupportsAutomaticGraphicsSwitching,
            CGLPixelFormatAttribute(0)
        ]
        var pix: CGLPixelFormatObj?
        var npix: GLint = 0
        if CGLChoosePixelFormat(primaryAttrs, &pix, &npix) == kCGLNoError, let pf = pix {
            return pf
        }

        let fallbackAttrs: [CGLPixelFormatAttribute] = [
            kCGLPFAOpenGLProfile,
            CGLPixelFormatAttribute(kCGLOGLPVersion_3_2_Core.rawValue),
            kCGLPFADoubleBuffer,
            CGLPixelFormatAttribute(0)
        ]
        if CGLChoosePixelFormat(fallbackAttrs, &pix, &npix) == kCGLNoError, let pf = pix {
            return pf
        }
        return super.copyCGLPixelFormat(forDisplayMask: mask)
    }

    public override func copyCGLContext(forPixelFormat pf: CGLPixelFormatObj) -> CGLContextObj {
        let ctx = super.copyCGLContext(forPixelFormat: pf)
        var swapInterval: GLint = 1
        CGLSetParameter(ctx, kCGLCPSwapInterval, &swapInterval)
        renderLock.lock()
        glCtx = ctx
        renderLock.unlock()
        return ctx
    }

    public override func canDraw(
        inCGLContext ctx: CGLContextObj,
        pixelFormat pf: CGLPixelFormatObj,
        forLayerTime t: CFTimeInterval,
        displayTime ts: UnsafePointer<CVTimeStamp>?
    ) -> Bool {
        true
    }

    public override func draw(
        inCGLContext ctx: CGLContextObj,
        pixelFormat pf: CGLPixelFormatObj,
        forLayerTime t: CFTimeInterval,
        displayTime ts: UnsafePointer<CVTimeStamp>?
    ) {
        drawLock.lock()
        defer { drawLock.unlock() }
        CGLLockContext(ctx)
        CGLSetCurrentContext(ctx)

        renderLock.lock()
        if renderContext == nil, !isTearingDown, let mpv = mpvHandle {
            var created: UnsafeMutableRawPointer?
            if qb_mpv_render_context_create_gl(mpv, &created) >= 0, let rc = created {
                renderContext = rc
                qb_mpv_render_context_set_update_cb(
                    rc,
                    mpvRenderUpdateCallback,
                    Unmanaged.passUnretained(self).toOpaque()
                )
            }
        }
        let rc = renderContext
        let tearingDown = isTearingDown
        renderLock.unlock()

        if let rc = rc, !tearingDown {
            _ = qb_mpv_render_context_update(rc)
            var fbo: GLint = 0
            glGetIntegerv(GLenum(GL_DRAW_FRAMEBUFFER_BINDING), &fbo)

            var viewport: [GLint] = [0, 0, 0, 0]
            glGetIntegerv(GLenum(GL_VIEWPORT), &viewport)
            var width = Int32(viewport[2])
            var height = Int32(viewport[3])
            if width <= 0 || height <= 0 {
                let scale = max(1.0, contentsScale)
                width = max(1, Int32((bounds.width * scale).rounded()))
                height = max(1, Int32((bounds.height * scale).rounded()))
            }

            _ = qb_mpv_render_gl(rc, Int32(fbo), width, height, 1)
            glFlush()
            qb_mpv_render_context_report_swap(rc)
        } else {
            glClearColor(0.035, 0.039, 0.059, 1.0)
            glClear(GLbitfield(GL_COLOR_BUFFER_BIT))
            glFlush()
        }

        CGLUnlockContext(ctx)
        super.draw(inCGLContext: ctx, pixelFormat: pf, forLayerTime: t, displayTime: ts)
    }
}

public final class MpvVideoNSView: NSView {
    public let mpvLayer: MpvOpenGLLayer

    public init(layer: MpvOpenGLLayer) {
        self.mpvLayer = layer
        super.init(frame: .zero)
        self.layer = layer
        wantsLayer = true
        layerContentsRedrawPolicy = .duringLiveResize
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    public override func makeBackingLayer() -> CALayer {
        mpvLayer
    }

    public override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        updateScale()
    }

    public override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        updateScale()
    }

    public override func setFrameSize(_ newSize: NSSize) {
        super.setFrameSize(newSize)
        mpvLayer.frame = bounds
        mpvLayer.setNeedsDisplay()
    }

    private func updateScale() {
        let scale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        mpvLayer.contentsScale = scale
        mpvLayer.setNeedsDisplay()
    }
}

struct MpvVideoRepresentable: NSViewRepresentable {
    let engine: MpvPlayerEngine

    func makeNSView(context: Context) -> MpvVideoNSView {
        MpvVideoNSView(layer: engine.glLayer)
    }

    func updateNSView(_ nsView: MpvVideoNSView, context: Context) {
        nsView.mpvLayer.setNeedsDisplay()
    }
}

public final class MpvPlayerEngine: ObservableObject {
    public let glLayer = MpvOpenGLLayer()
    private var mpv: UnsafeMutableRawPointer?

    @Published public private(set) var isReady: Bool = false
    @Published public private(set) var initError: String = ""
    @Published public private(set) var loadedDylibPath: String = ""

    public init() {
        initializeEngine()
    }

    deinit {
        shutdown()
    }

    private func initializeEngine() {
        if qb_mpv_load(nil) == 0 {
            let err = qb_mpv_last_error().map { String(cString: $0) } ?? "未找到 libmpv.2.dylib"
            initError = "未能加载 libmpv 原生播放引擎：\(err)"
            return
        }
        if let p = qb_mpv_loaded_path() {
            loadedDylibPath = String(cString: p)
        }

        guard let handle = qb_mpv_create() else {
            initError = "无法创建 libmpv 实例"
            return
        }
        self.mpv = handle

        // Video output via OpenGL render API + Apple Silicon VideoToolbox hardware decoding + HDR/DV tone mapping
        setOption("vo", "libmpv")
        setOption("hwdec", "videotoolbox")
        setOption("hwdec-codecs", "all")
        setOption("tone-mapping", "auto")
        setOption("hdr-compute-peak", "yes")
        setOption("keep-open", "yes")
        setOption("idle", "yes")
        setOption("osc", "no")
        setOption("osd-level", "0")
        setOption("input-default-bindings", "no")
        setOption("input-vo-keyboard", "no")

        // Quark 4K CDN streaming optimization
        setOption("user-agent", QuarkClient.webUA)
        setOption("referrer", "https://pan.quark.cn/")
        setOption("cache", "yes")
        setOption("demuxer-max-bytes", "512MiB")
        setOption("demuxer-max-back-bytes", "64MiB")
        setOption("demuxer-readahead-secs", "240")
        setOption("cache-secs", "240")
        setOption("cache-pause-wait", "3")
        setOption("network-timeout", "45")
        setOption("stream-lavf-o", "reconnect=1,reconnect_streamed=1,reconnect_delay_max=5")
        setOption("tls-verify", "no")

        // Native libass + PGS embedded & external Chinese subtitle rendering
        setOption("sub-auto", "no")
        setOption("sub-visibility", "yes")
        setOption("secondary-sid", "no")
        setOption("embeddedfonts", "yes")
        setOption("sub-fix-timing", "yes")
        setOption("sub-ass-override", "no")
        setOption("sub-font", "PingFang SC")
        setOption("sub-font-size", "46")
        setOption("sub-bold", "yes")
        setOption("sub-back-color", "#00000000")
        setOption("sub-border-style", "outline-and-shadow")
        setOption("sub-border-size", "2.0")
        setOption("sub-border-color", "#CC000000")
        setOption("sub-shadow-offset", "1.0")
        setOption("sub-shadow-color", "#80000000")
        setOption("sub-margin-y", "48")
        setOption("sub-codepage", "gb18030")
        setOption("slang", "zh,chi,chs,cht,sc,tc,zho,cmn,en,eng")
        setOption("alang", "zh,chi,cmn,en,eng")
        setOption("audio-channels", "auto-safe")
        setOption("reset-on-next-file", "aid")

        let rc = qb_mpv_initialize(handle)
        if rc < 0 {
            let msg = qb_mpv_error_string(rc).map { String(cString: $0) } ?? "error \(rc)"
            initError = "libmpv 启动失败：\(msg)"
            qb_mpv_terminate_destroy(handle)
            self.mpv = nil
            return
        }

        glLayer.attach(mpv: handle)
        isReady = true
    }

    public func shutdown() {
        glLayer.shutdownRenderContext()
        if let handle = mpv {
            mpv = nil
            isReady = false
            qb_mpv_terminate_destroy(handle)
        }
    }

    private func setOption(_ name: String, _ value: String) {
        guard let h = mpv else { return }
        _ = name.withCString { n in
            value.withCString { v in
                qb_mpv_set_option_string(h, n, v)
            }
        }
    }

    @discardableResult
    public func command(_ args: [String], asyncCall: Bool = false) -> Int32 {
        guard let h = mpv else { return -1 }
        let dupPtrs: [UnsafeMutablePointer<CChar>?] = args.map { strdup($0) }
        defer {
            for p in dupPtrs { if let p = p { free(p) } }
        }
        var cArgs: [UnsafePointer<CChar>?] = dupPtrs.map { $0.map { UnsafePointer($0) } }
        cArgs.append(nil)
        return cArgs.withUnsafeBufferPointer { buf in
            qb_mpv_command(h, asyncCall ? 1 : 0, buf.baseAddress)
        }
    }

    public func setCookieHeaders(
        _ cookie: String,
        referer: String = "https://pan.quark.cn/",
        origin: String = "https://pan.quark.cn",
        userAgent: String = QuarkClient.webUA
    ) {
        guard isReady else { return }
        command(["change-list", "http-header-fields", "clr", ""])
        if !cookie.isEmpty {
            command(["change-list", "http-header-fields", "append", "Cookie: \(cookie)"])
        }
        if !origin.isEmpty {
            command(["change-list", "http-header-fields", "append", "Origin: \(origin)"])
        }
        setPropertyString("referrer", referer)
        setPropertyString("user-agent", userAgent.isEmpty ? QuarkClient.webUA : userAgent)
    }

    public func loadMedia(url: String, startSeconds: Double = 0) {
        guard isReady, !url.isEmpty else { return }
        resetAudioTrack()
        if startSeconds > 2 {
            let opt = String(format: "start=%.2f", startSeconds)
            let res = command(["loadfile", url, "replace", "-1", opt])
            if res < 0 {
                command(["loadfile", url, "replace"])
            }
        } else {
            command(["loadfile", url, "replace"])
        }
        setPaused(false)
    }

    public func stopPlayback() {
        guard isReady else { return }
        command(["stop"])
    }

    @discardableResult
    public func captureRawVideoFrame(to outputPath: String) -> Bool {
        guard isReady, !outputPath.isEmpty else { return false }
        let fm = FileManager.default
        let dir = (outputPath as NSString).deletingLastPathComponent
        if !dir.isEmpty {
            try? fm.createDirectory(atPath: dir, withIntermediateDirectories: true)
        }
        if fm.fileExists(atPath: outputPath) {
            try? fm.removeItem(atPath: outputPath)
        }
        let rc = command(["screenshot-to-file", outputPath, "video"])
        return rc >= 0 && fm.fileExists(atPath: outputPath)
    }

    public func removeExternalSubtitles() {
        guard isReady else { return }
        for t in getTracks() where t.type == "sub" && t.external {
            command(["sub-remove", "\(t.id)"])
        }
    }

    public func addSubtitle(localPath: String, select: Bool = true) {
        guard isReady, FileManager.default.fileExists(atPath: localPath) else { return }
        setPropertyString("secondary-sid", "no")
        // Avoid stacking duplicate external subtitle tracks if already attached to current stream
        if let existing = getTracks().first(where: {
            $0.type == "sub" && $0.external && $0.externalFilename.caseInsensitiveCompare(localPath) == .orderedSame
        }) {
            if select {
                setSubTrack(existing.id)
                setSubVisible(true)
            }
            return
        }
        command(["sub-add", localPath, select ? "select" : "auto"])
        if select {
            setPropertyString("secondary-sid", "no")
            setSubVisible(true)
        }
    }

    public func setSubTrack(_ id: Int) {
        guard isReady else { return }
        setPropertyString("secondary-sid", "no")
        if id <= 0 {
            setPropertyString("sid", "no")
        } else {
            setPropertyString("sid", "\(id)")
            setSubVisible(true)
        }
    }

    public func setSubVisible(_ visible: Bool) {
        setPropertyFlag("sub-visibility", visible)
    }

    public func setSubScale(_ scale: Double) {
        setPropertyDouble("sub-scale", max(0.4, min(2.5, scale)))
    }

    public func setSubDelay(_ delay: Double) {
        setPropertyDouble("sub-delay", delay)
    }

    public func setSubPos(_ pos: Double) {
        let clamped = max(5.0, min(100.0, pos))
        setPropertyDouble("sub-pos", clamped)
    }

    static func normalizedSubAlignX(_ align: String) -> String {
        switch align.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() {
        case "left": return "left"
        case "right": return "right"
        default: return "center"
        }
    }

    public func setSubAlignX(_ align: String) {
        let normalized = Self.normalizedSubAlignX(align)
        setPropertyString("sub-align-x", normalized)
    }

    public func setSubAssOverride(_ mode: String) {
        setPropertyString("sub-ass-override", mode)
    }

    public func setAudioTrack(_ id: Int) {
        guard isReady, id > 0 else { return }
        setPropertyString("aid", "\(id)")
    }

    public func resetAudioTrack() {
        guard isReady else { return }
        setPropertyString("aid", "auto")
    }

    public func setAudioChannels(_ channels: String) {
        guard isReady, !channels.isEmpty else { return }
        setPropertyString("audio-channels", channels)
    }

    public func setPaused(_ paused: Bool) {
        setPropertyFlag("pause", paused)
    }

    public func togglePause() {
        guard isReady else { return }
        command(["cycle", "pause"])
    }

    public func seekAbsolute(_ seconds: Double) {
        guard isReady else { return }
        command(["seek", String(format: "%.2f", max(0, seconds)), "absolute"], asyncCall: true)
    }

    public func seekRelative(_ delta: Double) {
        guard isReady else { return }
        command(["seek", String(format: "%.1f", delta), "relative"], asyncCall: true)
    }

    public func setVolume(_ vol: Double) {
        setPropertyDouble("volume", max(0, min(150, vol)))
    }

    public func setMute(_ muted: Bool) {
        setPropertyFlag("mute", muted)
    }

    public func setSpeed(_ speed: Double) {
        setPropertyDouble("speed", max(0.25, min(3.0, speed)))
    }

    public func setBrightness(_ val: Double) {
        setPropertyDouble("brightness", max(-100, min(100, val)))
    }

    public func setContrast(_ val: Double) {
        setPropertyDouble("contrast", max(-100, min(100, val)))
    }

    public func setSaturation(_ val: Double) {
        setPropertyDouble("saturation", max(-100, min(100, val)))
    }

    public func setGamma(_ val: Double) {
        setPropertyDouble("gamma", max(-100, min(100, val)))
    }

    public func setAspectMode(_ mode: String) {
        guard isReady else { return }
        switch mode.lowercased() {
        case "fill":
            setPropertyString("video-aspect-override", "-1")
            setPropertyDouble("panscan", 1.0)
        case "16:9", "4:3", "21:9":
            setPropertyString("video-aspect-override", mode)
            setPropertyDouble("panscan", 0.0)
        default:
            setPropertyString("video-aspect-override", "-1")
            setPropertyDouble("panscan", 0.0)
        }
    }

    public func setHwdec(_ enabled: Bool) {
        guard isReady else { return }
        setPropertyString("hwdec", enabled ? "videotoolbox" : "no")
    }

    public func setPropertyString(_ name: String, _ value: String) {
        guard let h = mpv else { return }
        _ = name.withCString { n in
            value.withCString { v in
                qb_mpv_set_property_string(h, n, v)
            }
        }
    }

    public func setPropertyDouble(_ name: String, _ value: Double) {
        guard let h = mpv else { return }
        _ = name.withCString { qb_mpv_set_property_double(h, $0, value) }
    }

    public func setPropertyFlag(_ name: String, _ value: Bool) {
        guard let h = mpv else { return }
        _ = name.withCString { qb_mpv_set_property_flag(h, $0, value ? 1 : 0) }
    }

    public func getDouble(_ name: String, fallback: Double = 0) -> Double {
        guard let h = mpv else { return fallback }
        var v: Double = fallback
        let rc = name.withCString { qb_mpv_get_property_double(h, $0, &v) }
        return rc >= 0 ? v : fallback
    }

    public func getInt64(_ name: String, fallback: Int64 = 0) -> Int64 {
        guard let h = mpv else { return fallback }
        var v: Int64 = fallback
        let rc = name.withCString { qb_mpv_get_property_int64(h, $0, &v) }
        return rc >= 0 ? v : fallback
    }

    public func getBool(_ name: String, fallback: Bool = false) -> Bool {
        guard let h = mpv else { return fallback }
        var v: Int32 = fallback ? 1 : 0
        let rc = name.withCString { qb_mpv_get_property_flag(h, $0, &v) }
        return rc >= 0 ? (v != 0) : fallback
    }

    public func getString(_ name: String) -> String {
        guard let h = mpv else { return "" }
        guard let ptr = name.withCString({ qb_mpv_get_property_string(h, $0) }) else { return "" }
        defer { qb_mpv_free(ptr) }
        return String(cString: ptr)
    }

    public func getTimePos() -> Double { getDouble("time-pos", fallback: 0) }
    public func getDuration() -> Double { getDouble("duration", fallback: 0) }
    public func getCacheDuration() -> Double { getDouble("demuxer-cache-time", fallback: 0) }
    public func getPaused() -> Bool { getBool("pause", fallback: false) }
    public func isBuffering() -> Bool { getBool("paused-for-cache", fallback: false) || getBool("core-idle", fallback: false) }
    public func isEofReached() -> Bool { getBool("eof-reached", fallback: false) }

    public func getTracks() -> [MpvTrackInfo] {
        let jsonStr = getString("track-list")
        guard !jsonStr.isEmpty,
              let data = jsonStr.data(using: .utf8),
              let arr = try? JSONSerialization.jsonObject(with: data) as? [Any] else {
            return []
        }
        return arr.compactMap { obj in
            guard let d = obj as? [String: Any] else { return nil }
            return MpvTrackInfo(
                id: JsonHelper.intVal(d, "id"),
                type: JsonHelper.str(d, "type"),
                title: JsonHelper.str(d, "title"),
                lang: JsonHelper.str(d, "lang"),
                codec: JsonHelper.str(d, "codec"),
                selected: JsonHelper.boolVal(d, "selected"),
                external: JsonHelper.boolVal(d, "external"),
                externalFilename: JsonHelper.str(d, "external-filename")
            )
        }
    }
}
