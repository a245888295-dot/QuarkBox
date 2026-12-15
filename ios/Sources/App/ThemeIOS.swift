import SwiftUI
import UIKit
import CoreImage.CIFilterBuiltins
import QuarkBoxCore

public enum CinemaTheme {
    public static let bg = Color(hex: 0x090A0F)
    public static let surface = Color(hex: 0x121520)
    public static let surfaceElevated = Color(hex: 0x1A1E2E)
    public static let card = Color(hex: 0x1D2233)
    public static let amber = Color(hex: 0xF5B547)
    public static let amberBright = Color(hex: 0xFFD27A)
    public static let amberSoft = Color(hex: 0xF5B547).opacity(0.18)
    public static let ivory = Color(hex: 0xF5F7FA)
    public static let text = Color(hex: 0xD7DCE8)
    public static let muted = Color(hex: 0x9099AD)
    public static let muted2 = Color(hex: 0x626B80)
    public static let line = Color.white.opacity(0.09)
    public static let lineStrong = Color.white.opacity(0.18)
    public static let success = Color(hex: 0x34D399)
    public static let danger = Color(hex: 0xF87171)
    public static let info = Color(hex: 0x60A5FA)
}

public extension Color {
    init(hex: UInt32, alpha: Double = 1.0) {
        self.init(
            .sRGB,
            red: Double((hex >> 16) & 0xFF) / 255.0,
            green: Double((hex >> 8) & 0xFF) / 255.0,
            blue: Double(hex & 0xFF) / 255.0,
            opacity: alpha
        )
    }
}

public final class ImageCache {
    public static let shared = ImageCache()
    private let mem = NSCache<NSString, UIImage>()
    private let session: URLSession

    private init() {
        mem.countLimit = 200
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 15
        session = URLSession(configuration: cfg)
    }

    public func image(for item: MediaItem, store: AppStore) async -> UIImage? {
        if let localUrl = store.resolveLocalCoverPath(for: item) {
            let key = localUrl.path as NSString
            if let hit = mem.object(forKey: key) { return hit }
            if let img = UIImage(contentsOfFile: localUrl.path) {
                mem.setObject(img, forKey: key)
                return img
            }
        }
        let remote = !item.coverRemote.isEmpty ? item.coverRemote : (item.meta?.coverRemote ?? item.meta?.coverUrl ?? "")
        if !remote.isEmpty {
            return await loadRemote(urlString: remote)
        }
        return nil
    }

    public func loadRemote(urlString: String) async -> UIImage? {
        guard !urlString.isEmpty, let url = URL(string: urlString) else { return nil }
        let key = urlString as NSString
        if let hit = mem.object(forKey: key) { return hit }

        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        if urlString.contains("doubanio.com") {
            req.setValue("https://movie.douban.com/", forHTTPHeaderField: "Referer")
        } else if urlString.contains("quark.cn") {
            req.setValue("https://pan.quark.cn/", forHTTPHeaderField: "Referer")
        }

        do {
            let (data, resp) = try await session.data(for: req)
            if let http = resp as? HTTPURLResponse, http.statusCode >= 400 { return nil }
            if let img = UIImage(data: data) {
                mem.setObject(img, forKey: key)
                return img
            }
        } catch {}
        return nil
    }
}

public struct PosterImageView: View {
    let item: MediaItem
    let store: AppStore
    var cornerRadius: CGFloat = 12

    @State private var loaded: UIImage?

    public var body: some View {
        ZStack {
            LinearGradient(
                colors: [CinemaTheme.surfaceElevated, CinemaTheme.surface],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            if let img = loaded {
                Image(uiImage: img)
                    .resizable()
                    .scaledToFill()
            } else {
                VStack(spacing: 8) {
                    Image(systemName: item.kind == "tv" ? "tv" : "film")
                        .font(.system(size: 24, weight: .light))
                        .foregroundColor(CinemaTheme.amber.opacity(0.6))
                    Text(item.displayTitle)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundColor(CinemaTheme.muted)
                        .multilineTextAlignment(.center)
                        .lineLimit(3)
                        .padding(.horizontal, 8)
                }
            }
        }
        .clipped()
        .clipShape(RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
        .task(id: "\(item.id):\(item.cover):\(item.coverRemote)") {
            loaded = await ImageCache.shared.image(for: item, store: store)
        }
    }
}

public struct RemoteImageView: View {
    let urlString: String
    var cornerRadius: CGFloat = 8
    @State private var loaded: UIImage?

    public var body: some View {
        ZStack {
            CinemaTheme.surfaceElevated
            if let img = loaded {
                Image(uiImage: img)
                    .resizable()
                    .scaledToFill()
            } else {
                Image(systemName: "film")
                    .foregroundColor(CinemaTheme.muted2)
            }
        }
        .clipped()
        .clipShape(RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
        .task(id: urlString) {
            loaded = await ImageCache.shared.loadRemote(urlString: urlString)
        }
    }
}

public struct QRCodeImageView: View {
    let content: String
    var size: CGFloat = 210

    public var body: some View {
        if let uiImg = generateQR(from: content) {
            Image(uiImage: uiImg)
                .interpolation(.none)
                .resizable()
                .scaledToFit()
                .frame(width: size, height: size)
                .padding(14)
                .background(Color.white)
                .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        } else {
            ProgressView().tint(CinemaTheme.amber).frame(width: size, height: size)
        }
    }

    private func generateQR(from string: String) -> UIImage? {
        let context = CIContext()
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(string.utf8)
        filter.correctionLevel = "M"
        guard let output = filter.outputImage else { return nil }
        let scaled = output.transformed(by: CGAffineTransform(scaleX: 8, y: 8))
        guard let cg = context.createCGImage(scaled, from: scaled.extent) else { return nil }
        return UIImage(cgImage: cg)
    }
}
