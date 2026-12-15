import Foundation
import UIKit
import QuarkBoxCore

public enum ExternalIOSPlayer: String, CaseIterable, Identifiable {
    case infuse = "Infuse"
    case vidhub = "VidHub"
    case senplayer = "SenPlayer"
    case vlc = "VLC"
    case nplayer = "nPlayer"

    public var id: String { rawValue }

    public var schemePrefix: String {
        switch self {
        case .infuse: return "infuse://"
        case .vidhub: return "vidhub://"
        case .senplayer: return "senplayer://"
        case .vlc: return "vlc-x-callback://"
        case .nplayer: return "nplayer-"
        }
    }

    public func buildLaunchURL(streamUrl: String, title: String) -> URL? {
        let encUrl = streamUrl.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? streamUrl
        let encTitle = title.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? title
        switch self {
        case .infuse:
            return URL(string: "infuse://x-callback-url/play?url=\(encUrl)")
        case .vidhub:
            return URL(string: "vidhub://x-callback-url/open?url=\(encUrl)&title=\(encTitle)")
        case .senplayer:
            return URL(string: "senplayer://x-callback-url/play?url=\(encUrl)")
        case .vlc:
            return URL(string: "vlc-x-callback://x-callback-url/stream?url=\(encUrl)&filename=\(encTitle)")
        case .nplayer:
            return URL(string: "nplayer-\(streamUrl)")
        }
    }

    @MainActor
    public func isInstalled() -> Bool {
        let probe: String
        switch self {
        case .nplayer: probe = "nplayer-http://"
        default: probe = schemePrefix
        }
        guard let url = URL(string: probe) else { return false }
        return UIApplication.shared.canOpenURL(url)
    }

    @MainActor
    public func launch(
        remoteUrl: String,
        title: String,
        cookie: String,
        userAgent: String,
        referer: String,
        origin: String,
        knownSize: Int64 = 0,
        ext: String = "mkv",
        isDirectRaw: Bool = true
    ) -> Bool {
        // Route raw cloud direct URLs via LocalStreamProxy so Infuse/VLC/VidHub automatically inherit Cookies & PC UA!
        let finalStreamUrl: String
        if isDirectRaw, let proxied = LocalStreamProxy.shared.registerStream(
            remoteUrl: remoteUrl,
            cookie: cookie,
            userAgent: userAgent,
            referer: referer,
            origin: origin,
            knownSize: knownSize,
            ext: ext
        ) {
            finalStreamUrl = proxied
        } else {
            finalStreamUrl = remoteUrl
        }
        guard let target = buildLaunchURL(streamUrl: finalStreamUrl, title: title) else { return false }
        UIApplication.shared.open(target, options: [:], completionHandler: nil)
        return true
    }
}
