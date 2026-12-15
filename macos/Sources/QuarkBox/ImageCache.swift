import AppKit
import SwiftUI
import QuarkBoxCore

public final class ImageCache {
    public static let shared = ImageCache()

    private let mem = NSCache<NSString, NSImage>()
    private let session: URLSession

    private init() {
        mem.countLimit = 240
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 15
        session = URLSession(configuration: cfg)
    }

    public func image(for item: MediaItem, store: AppStore) async -> NSImage? {
        if let localUrl = store.resolveLocalCoverPath(for: item) {
            let key = localUrl.path as NSString
            if let hit = mem.object(forKey: key) { return hit }
            if let img = NSImage(contentsOf: localUrl) {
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

    public func loadRemote(urlString: String) async -> NSImage? {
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
            if let img = NSImage(data: data) {
                mem.setObject(img, forKey: key)
                return img
            }
        } catch {}
        return nil
    }
}

struct PosterImageView: View {
    let item: MediaItem
    let store: AppStore
    var cornerRadius: CGFloat = 10

    @State private var loaded: NSImage?

    var body: some View {
        ZStack {
            LinearGradient(
                colors: [CinemaTheme.surfaceElevated, CinemaTheme.surface],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            if let img = loaded {
                Image(nsImage: img)
                    .resizable()
                    .scaledToFill()
            } else {
                VStack(spacing: 8) {
                    Image(systemName: item.kind == "tv" ? "tv" : "film")
                        .font(.system(size: 26, weight: .light))
                        .foregroundColor(CinemaTheme.muted)
                    Text(item.displayTitle)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundColor(CinemaTheme.muted)
                        .multilineTextAlignment(.center)
                        .lineLimit(2)
                        .padding(.horizontal, 10)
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

struct RemoteImageView: View {
    let urlString: String
    var placeholderIcon: String = "film"

    @State private var loaded: NSImage?

    var body: some View {
        ZStack {
            CinemaTheme.surfaceElevated
            if let img = loaded {
                Image(nsImage: img)
                    .resizable()
                    .scaledToFill()
            } else {
                Image(systemName: placeholderIcon)
                    .font(.system(size: 20))
                    .foregroundColor(CinemaTheme.muted)
            }
        }
        .clipped()
        .task(id: urlString) {
            loaded = await ImageCache.shared.loadRemote(urlString: urlString)
        }
    }
}
