import Foundation

public struct QuarkUser: Equatable {
    public var nickname: String = "夸克用户"
    public var avatar: String = ""
    public var mobile: String = ""
    public var memberType: String = ""

    public init(nickname: String = "夸克用户", avatar: String = "", mobile: String = "", memberType: String = "") {
        self.nickname = nickname
        self.avatar = avatar
        self.mobile = mobile
        self.memberType = memberType
    }
}

public struct QuarkMember: Equatable {
    public var memberType: String = ""
    public var totalCapacity: Int64 = 0
    public var useCapacity: Int64 = 0

    public init(memberType: String = "", totalCapacity: Int64 = 0, useCapacity: Int64 = 0) {
        self.memberType = memberType
        self.totalCapacity = totalCapacity
        self.useCapacity = useCapacity
    }
}

public struct ScanRoot: Identifiable, Equatable {
    public var id: String { "\(provider):\(fid)" }
    public var fid: String = ""
    public var name: String = ""
    public var path: String = ""
    public var provider: String = "quark" // "quark" | "115"

    public init(fid: String = "", name: String = "", path: String = "", provider: String = "quark") {
        self.fid = fid
        self.name = name
        self.path = path
        self.provider = provider
    }
}

public struct AppConfig {
    public var cookies: String = ""
    public var user: QuarkUser?
    public var member: QuarkMember?
    public var cookies115: String = ""
    public var user115: QuarkUser?
    public var member115: QuarkMember?
    public var scanRoots: [ScanRoot] = []
    public var autoMatch: Bool = true
    public var preferOriginalStream: Bool = false
    public var lastScanAt: Int64 = 0
    public var tmdbApiKey: String = ""
    public var tmdbApiBase: String = "https://api.tmdb.org/3"
    public var tmdbImageBase: String = "https://image.tmdb.org/t/p/w500"
    public var preferTmdbScraper: Bool = true
    public var autoCloudSync: Bool = true
    public var lastCloudSyncAt: Int64 = 0

    public init(
        cookies: String = "",
        user: QuarkUser? = nil,
        member: QuarkMember? = nil,
        cookies115: String = "",
        user115: QuarkUser? = nil,
        member115: QuarkMember? = nil,
        scanRoots: [ScanRoot] = [],
        autoMatch: Bool = true,
        preferOriginalStream: Bool = false,
        lastScanAt: Int64 = 0,
        tmdbApiKey: String = "",
        tmdbApiBase: String = "https://api.tmdb.org/3",
        tmdbImageBase: String = "https://image.tmdb.org/t/p/w500",
        preferTmdbScraper: Bool = true,
        autoCloudSync: Bool = true,
        lastCloudSyncAt: Int64 = 0
    ) {
        self.cookies = cookies
        self.user = user
        self.member = member
        self.cookies115 = cookies115
        self.user115 = user115
        self.member115 = member115
        self.scanRoots = scanRoots
        self.autoMatch = autoMatch
        self.preferOriginalStream = preferOriginalStream
        self.lastScanAt = lastScanAt
        self.tmdbApiKey = tmdbApiKey
        self.tmdbApiBase = tmdbApiBase
        self.tmdbImageBase = tmdbImageBase
        self.preferTmdbScraper = preferTmdbScraper
        self.autoCloudSync = autoCloudSync
        self.lastCloudSyncAt = lastCloudSyncAt
    }
}

public struct MediaQuality: Equatable, Sendable {
    public var resolution: String = ""
    public var source: String = ""
    public var hdr: Bool = false
    public var codec: String = ""
    public var label: String = ""

    public init(resolution: String = "", source: String = "", hdr: Bool = false, codec: String = "", label: String = "") {
        self.resolution = resolution
        self.source = source
        self.hdr = hdr
        self.codec = codec
        self.label = label
    }
}

public struct MediaFile: Identifiable, Equatable, Sendable {
    public var id: String { fid }
    public var fid: String = ""
    public var name: String = ""
    public var path: String = ""
    public var size: Int64 = 0
    public var season: Int?
    public var episode: Int?
    public var quality: MediaQuality = MediaQuality()
    public var ext: String = ""
    public var updatedAt: Int64 = 0
    public var provider: String = "quark"
    public var pickCode: String = ""

    public init(
        fid: String = "",
        name: String = "",
        path: String = "",
        size: Int64 = 0,
        season: Int? = nil,
        episode: Int? = nil,
        quality: MediaQuality = MediaQuality(),
        ext: String = "",
        updatedAt: Int64 = 0,
        provider: String = "quark",
        pickCode: String = ""
    ) {
        self.fid = fid
        self.name = name
        self.path = path
        self.size = size
        self.season = season
        self.episode = episode
        self.quality = quality
        self.ext = ext
        self.updatedAt = updatedAt
        self.provider = provider
        self.pickCode = pickCode
    }

    public var episodeLabel: String {
        if let e = episode {
            if let s = season {
                return String(format: "S%02dE%02d", s, e)
            }
            return "第 \(e) 集"
        }
        return (name as NSString).deletingPathExtension
    }
}

public struct SubtitleTrack: Identifiable, Equatable, Sendable {
    public var id: String { fid }
    public var fid: String = ""
    public var name: String = ""
    public var path: String = ""
    public var ext: String = ""
    public var isDefault: Bool = false
    public var localPath: String = ""
    public var provider: String = "quark"
    public var pickCode: String = ""

    public init(
        fid: String = "",
        name: String = "",
        path: String = "",
        ext: String = "",
        isDefault: Bool = false,
        localPath: String = "",
        provider: String = "quark",
        pickCode: String = ""
    ) {
        self.fid = fid
        self.name = name
        self.path = path
        self.ext = ext
        self.isDefault = isDefault
        self.localPath = localPath
        self.provider = provider
        self.pickCode = pickCode
    }
}

public struct MediaMeta: Equatable, Sendable {
    public var doubanId: String = ""
    public var isTv: Bool = false
    public var title: String = ""
    public var originalTitle: String = ""
    public var year: Int?
    public var rating: Double = 0
    public var ratingCount: Int = 0
    public var genres: [String] = []
    public var countries: [String] = []
    public var intro: String = ""
    public var coverUrl: String = ""
    public var cover: String = ""
    public var coverRemote: String = ""
    public var directors: [String] = []
    public var actors: [String] = []
    public var durations: [String] = []
    public var episodesCount: Int = 0
    public var detailLoaded: Bool = false
    public var source: String = ""
    public var collectionName: String = ""

    public init(
        doubanId: String = "",
        isTv: Bool = false,
        title: String = "",
        originalTitle: String = "",
        year: Int? = nil,
        rating: Double = 0,
        ratingCount: Int = 0,
        genres: [String] = [],
        countries: [String] = [],
        intro: String = "",
        coverUrl: String = "",
        cover: String = "",
        coverRemote: String = "",
        directors: [String] = [],
        actors: [String] = [],
        durations: [String] = [],
        episodesCount: Int = 0,
        detailLoaded: Bool = false,
        source: String = "",
        collectionName: String = ""
    ) {
        self.doubanId = doubanId
        self.isTv = isTv
        self.title = title
        self.originalTitle = originalTitle
        self.year = year
        self.rating = rating
        self.ratingCount = ratingCount
        self.genres = genres
        self.countries = countries
        self.intro = intro
        self.coverUrl = coverUrl
        self.cover = cover
        self.coverRemote = coverRemote
        self.directors = directors
        self.actors = actors
        self.durations = durations
        self.episodesCount = episodesCount
        self.detailLoaded = detailLoaded
        self.source = source
        self.collectionName = collectionName
    }
}

public struct MediaItem: Identifiable, Equatable, Sendable {
    public var id: String = ""
    public var key: String = ""
    public var provider: String = "quark"
    public var manualLocked: Bool = false
    public var kind: String = "movie" // movie | tv
    public var category: String = ""  // movie | tv | anime | documentary | variety
    public var title: String = ""
    public var rawTitle: String = ""
    public var altTitle: String = ""
    public var year: Int?
    public var season: Int?
    public var files: [MediaFile] = []
    public var defaultFid: String = ""
    public var cover: String = ""
    public var coverRemote: String = ""
    public var meta: MediaMeta?
    public var addedAt: Int64 = 0
    public var updatedAt: Int64 = 0
    public var sourceRootName: String = ""
    public var sourcePath: String = ""
    public var subtitles: [SubtitleTrack] = []
    public var defaultSubtitle: String = ""

    public init(
        id: String = "",
        key: String = "",
        provider: String = "quark",
        manualLocked: Bool = false,
        kind: String = "movie",
        category: String = "",
        title: String = "",
        rawTitle: String = "",
        altTitle: String = "",
        year: Int? = nil,
        season: Int? = nil,
        files: [MediaFile] = [],
        defaultFid: String = "",
        cover: String = "",
        coverRemote: String = "",
        meta: MediaMeta? = nil,
        addedAt: Int64 = 0,
        updatedAt: Int64 = 0,
        sourceRootName: String = "",
        sourcePath: String = "",
        subtitles: [SubtitleTrack] = [],
        defaultSubtitle: String = ""
    ) {
        self.id = id
        self.key = key
        self.provider = provider
        self.manualLocked = manualLocked
        self.kind = kind
        self.category = category
        self.title = title
        self.rawTitle = rawTitle
        self.altTitle = altTitle
        self.year = year
        self.season = season
        self.files = files
        self.defaultFid = defaultFid
        self.cover = cover
        self.coverRemote = coverRemote
        self.meta = meta
        self.addedAt = addedAt
        self.updatedAt = updatedAt
        self.sourceRootName = sourceRootName
        self.sourcePath = sourcePath
        self.subtitles = subtitles
        self.defaultSubtitle = defaultSubtitle
    }

    public var displayTitle: String {
        if !title.isEmpty { return title }
        if let mt = meta?.title, !mt.isEmpty { return mt }
        return title
    }

    public var displayYear: Int? {
        meta?.year ?? year
    }

    public var displayRating: Double {
        meta?.rating ?? 0
    }

    public var primaryQuality: MediaQuality {
        files.first?.quality ?? MediaQuality()
    }

    public var defaultFile: MediaFile? {
        if let found = files.first(where: { $0.fid == defaultFid }) { return found }
        return files.first
    }

    public var hasQuark: Bool {
        if !files.isEmpty { return files.contains { $0.provider.lowercased() != "115" } }
        return provider.lowercased() != "115"
    }

    public var has115: Bool {
        if !files.isEmpty { return files.contains { $0.provider.lowercased() == "115" } }
        return provider.lowercased() == "115"
    }

    public var hasMultipleProviders: Bool { hasQuark && has115 }

    public var providerBadgeLabel: String {
        if hasQuark && has115 { return "夸克 · 115" }
        if has115 { return "115" }
        return ""
    }

    public var distinctEpisodeCount: Int {
        guard kind == "tv", !files.isEmpty else { return files.count }
        var seen = Set<String>()
        var unnumbered = 0
        for f in files {
            if let ep = f.episode { seen.insert("\(f.season ?? 1):\(ep)") }
            else { unnumbered += 1 }
        }
        return seen.count + unnumbered
    }

    public func displayFiles(providerFilter: String = "all") -> [MediaFile] {
        let pool: [MediaFile]
        switch providerFilter.lowercased() {
        case "115": pool = files.filter { $0.provider.lowercased() == "115" }
        case "quark": pool = files.filter { $0.provider.lowercased() != "115" }
        default: pool = files
        }
        if kind != "tv" || providerFilter.lowercased() != "all" { return pool }
        return MediaParser.collapseBestEpisodeAcrossProviders(pool)
    }
}

public struct MovieCollection: Identifiable, Equatable, Sendable {
    public var id: String
    public var title: String
    public var items: [MediaItem]

    public init(id: String, title: String, items: [MediaItem]) {
        self.id = id
        self.title = title
        self.items = items
    }

    public var coverItem: MediaItem? {
        items.first(where: { !$0.cover.isEmpty || !$0.coverRemote.isEmpty }) ?? items.first
    }

    public var bestRating: Double {
        items.map(\.displayRating).max() ?? 0
    }

    public var yearSpan: String {
        let years = items.compactMap(\.displayYear).filter { $0 > 1800 }
        guard let minY = years.min(), let maxY = years.max() else { return "\(items.count) 部影片" }
        return minY == maxY ? "\(minY) · \(items.count) 部" : "\(minY)–\(maxY) · \(items.count) 部"
    }
}

public struct LibraryDisplayEntry: Identifiable, Equatable, Sendable {
    public var item: MediaItem?
    public var collection: MovieCollection?
    public var isCollection: Bool { collection != nil }
    public var id: String { collection?.id ?? ("item:" + (item?.id ?? "")) }

    public init(item: MediaItem? = nil, collection: MovieCollection? = nil) {
        self.item = item
        self.collection = collection
    }
}

public struct FileProgress: Equatable {
    public var time: Double = 0
    public var duration: Double = 0
    public var at: Int64 = 0

    public init(time: Double = 0, duration: Double = 0, at: Int64 = 0) {
        self.time = time
        self.duration = duration
        self.at = at
    }
}

public struct ItemProgress: Equatable {
    public var lastFid: String = ""
    public var lastAt: Int64 = 0
    public var files: [String: FileProgress] = [:]

    public init(lastFid: String = "", lastAt: Int64 = 0, files: [String: FileProgress] = [:]) {
        self.lastFid = lastFid
        self.lastAt = lastAt
        self.files = files
    }
}

public struct QuarkFileEntry: Identifiable, Equatable {
    public var id: String { "\(provider):\(fid)" }
    public var fid: String = ""
    public var name: String = ""
    public var size: Int64 = 0
    public var isDir: Bool = false
    public var category: Int = 0
    public var updatedAt: Int64 = 0
    public var path: String = ""
    public var provider: String = "quark"
    public var pickCode: String = ""

    public init(
        fid: String = "",
        name: String = "",
        size: Int64 = 0,
        isDir: Bool = false,
        category: Int = 0,
        updatedAt: Int64 = 0,
        path: String = "",
        provider: String = "quark",
        pickCode: String = ""
    ) {
        self.fid = fid
        self.name = name
        self.size = size
        self.isDir = isDir
        self.category = category
        self.updatedAt = updatedAt
        self.path = path
        self.provider = provider
        self.pickCode = pickCode
    }
}

public struct VideoVariant: Identifiable, Equatable {
    public var id: String { "\(resolution):\(width)x\(height)" }
    public var resolution: String = "" // raw, 4k, 2k, super, high, normal, low, direct
    public var url: String = ""
    public var width: Int = 0
    public var height: Int = 0
    public var duration: Double = 0
    public var size: Int64 = 0
    public var format: String = ""
    public var codec: String = ""
    public var audioCodec: String = ""
    public var bitrate: Int64 = 0
    public var userAgent: String = ""
    public var cookie: String = ""
    public var referer: String = ""

    public init(
        resolution: String = "",
        url: String = "",
        width: Int = 0,
        height: Int = 0,
        duration: Double = 0,
        size: Int64 = 0,
        format: String = "",
        codec: String = "",
        audioCodec: String = "",
        bitrate: Int64 = 0,
        userAgent: String = "",
        cookie: String = "",
        referer: String = ""
    ) {
        self.resolution = resolution
        self.url = url
        self.width = width
        self.height = height
        self.duration = duration
        self.size = size
        self.format = format
        self.codec = codec
        self.audioCodec = audioCodec
        self.bitrate = bitrate
        self.userAgent = userAgent
        self.cookie = cookie
        self.referer = referer
    }

    public var isOriginal: Bool {
        let r = resolution.lowercased()
        return r == "raw" || r == "direct" || r == "original"
    }

    public var displayLabel: String {
        switch resolution.lowercased() {
        case "4k": return "4K 超高清"
        case "2k": return "2K 臻彩"
        case "super": return "超清 1080P"
        case "high": return "高清 720P"
        case "normal": return "标清"
        case "low": return "流畅"
        case "raw", "direct", "original": return "原画直链"
        default: return resolution.uppercased()
        }
    }

    public var shortLabel: String {
        switch resolution.lowercased() {
        case "4k": return "4K"
        case "2k": return "2K"
        case "super": return "超清"
        case "high": return "高清"
        case "normal": return "标清"
        case "low": return "流畅"
        case "raw", "direct", "original": return "原画"
        default: return resolution.isEmpty ? "自动" : resolution.uppercased()
        }
    }
}

public struct PlayStreamInfo {
    public var fid: String = ""
    public var selected: VideoVariant?
    public var all: [VideoVariant] = []
    public var defaultResolution: String = ""
    public var expiresAt: Int64 = 0

    public init(fid: String = "", selected: VideoVariant? = nil, all: [VideoVariant] = [], defaultResolution: String = "", expiresAt: Int64 = 0) {
        self.fid = fid
        self.selected = selected
        self.all = all
        self.defaultResolution = defaultResolution
        self.expiresAt = expiresAt
    }
}

public struct MpvTrackInfo: Identifiable, Equatable {
    public var id: Int = 0
    public var type: String = "" // video | audio | sub
    public var title: String = ""
    public var lang: String = ""
    public var codec: String = ""
    public var selected: Bool = false
    public var external: Bool = false
    public var externalFilename: String = ""

    public init(
        id: Int = 0,
        type: String = "",
        title: String = "",
        lang: String = "",
        codec: String = "",
        selected: Bool = false,
        external: Bool = false,
        externalFilename: String = ""
    ) {
        self.id = id
        self.type = type
        self.title = title
        self.lang = lang
        self.codec = codec
        self.selected = selected
        self.external = external
        self.externalFilename = externalFilename
    }

    public var displayName: String {
        if !title.isEmpty {
            return lang.isEmpty ? title : "\(title) (\(lang))"
        }
        if !lang.isEmpty {
            return "\(type == "audio" ? "音轨" : "字幕") \(id) (\(lang))"
        }
        return "\(type == "audio" ? "音轨" : "字幕") #\(id)"
    }
}

public struct MetaSearchResult: Identifiable, Equatable {
    public var id: String = ""
    public var title: String = ""
    public var originalTitle: String = ""
    public var year: Int?
    public var img: String = ""
    public var isTv: Bool = false
    public var rating: Double = 0
    public var ratingCount: Int = 0
    public var genres: [String] = []
    public var countries: [String] = []
    public var directors: [String] = []
    public var actors: [String] = []
    public var durations: [String] = []
    public var episodesCount: Int = 0
    public var intro: String = ""
    public var source: String = "douban"
    public var collectionName: String = ""

    public init(
        id: String = "",
        title: String = "",
        originalTitle: String = "",
        year: Int? = nil,
        img: String = "",
        isTv: Bool = false,
        rating: Double = 0,
        ratingCount: Int = 0,
        genres: [String] = [],
        countries: [String] = [],
        directors: [String] = [],
        actors: [String] = [],
        durations: [String] = [],
        episodesCount: Int = 0,
        intro: String = "",
        source: String = "douban",
        collectionName: String = ""
    ) {
        self.id = id
        self.title = title
        self.originalTitle = originalTitle
        self.year = year
        self.img = img
        self.isTv = isTv
        self.rating = rating
        self.ratingCount = ratingCount
        self.genres = genres
        self.countries = countries
        self.directors = directors
        self.actors = actors
        self.durations = durations
        self.episodesCount = episodesCount
        self.intro = intro
        self.source = source
        self.collectionName = collectionName
    }
}

public struct QrSessionInfo {
    public var token: String = ""
    public var qrUrl: String = ""
    public var expiresAt: Int64 = 0

    public init(token: String = "", qrUrl: String = "", expiresAt: Int64 = 0) {
        self.token = token
        self.qrUrl = qrUrl
        self.expiresAt = expiresAt
    }
}

public struct QrPollResult {
    public var status: String = "waiting" // waiting | success | expired | failed
    public var message: String = ""

    public init(status: String = "waiting", message: String = "") {
        self.status = status
        self.message = message
    }
}

public struct ScanProgress: Equatable, Sendable {
    public var running: Bool = false
    public var phase: String = ""
    public var detail: String = ""
    public var scannedFiles: Int = 0
    public var videosFound: Int = 0
    public var matchedCount: Int = 0
    public var totalItems: Int = 0

    public init(
        running: Bool = false,
        phase: String = "",
        detail: String = "",
        scannedFiles: Int = 0,
        videosFound: Int = 0,
        matchedCount: Int = 0,
        totalItems: Int = 0
    ) {
        self.running = running
        self.phase = phase
        self.detail = detail
        self.scannedFiles = scannedFiles
        self.videosFound = videosFound
        self.matchedCount = matchedCount
        self.totalItems = totalItems
    }
}

public enum JsonHelper {
    public static func nowMs() -> Int64 {
        Int64(Date().timeIntervalSince1970 * 1000.0)
    }

    public static func str(_ dict: [String: Any]?, _ key: String, _ fallback: String = "") -> String {
        guard let v = dict?[key], !(v is NSNull) else { return fallback }
        if let s = v as? String { return s }
        if let n = v as? NSNumber { return n.stringValue }
        return "\(v)"
    }

    public static func intVal(_ dict: [String: Any]?, _ key: String, _ fallback: Int = 0) -> Int {
        guard let v = dict?[key], !(v is NSNull) else { return fallback }
        if let i = v as? Int { return i }
        if let n = v as? NSNumber { return n.intValue }
        if let s = v as? String, let parsed = Int(s) { return parsed }
        return fallback
    }

    public static func nullableInt(_ dict: [String: Any]?, _ key: String) -> Int? {
        guard let v = dict?[key], !(v is NSNull) else { return nil }
        if let i = v as? Int { return i }
        if let n = v as? NSNumber { return n.intValue }
        if let s = v as? String, let parsed = Int(s) { return parsed }
        return nil
    }

    public static func int64Val(_ dict: [String: Any]?, _ key: String, _ fallback: Int64 = 0) -> Int64 {
        guard let v = dict?[key], !(v is NSNull) else { return fallback }
        if let i = v as? Int64 { return i }
        if let i = v as? Int { return Int64(i) }
        if let n = v as? NSNumber { return n.int64Value }
        if let s = v as? String, let parsed = Int64(s) { return parsed }
        return fallback
    }

    public static func doubleVal(_ dict: [String: Any]?, _ key: String, _ fallback: Double = 0) -> Double {
        guard let v = dict?[key], !(v is NSNull) else { return fallback }
        if let d = v as? Double { return d }
        if let n = v as? NSNumber { return n.doubleValue }
        if let s = v as? String, let parsed = Double(s) { return parsed }
        return fallback
    }

    public static func boolVal(_ dict: [String: Any]?, _ key: String, _ fallback: Bool = false) -> Bool {
        guard let v = dict?[key], !(v is NSNull) else { return fallback }
        if let b = v as? Bool { return b }
        if let n = v as? NSNumber { return n.intValue != 0 }
        if let s = v as? String {
            return s.lowercased() == "true" || s == "1"
        }
        return fallback
    }

    public static func dict(_ d: [String: Any]?, _ key: String) -> [String: Any]? {
        d?[key] as? [String: Any]
    }

    public static func list(_ d: [String: Any]?, _ key: String) -> [Any] {
        d?[key] as? [Any] ?? []
    }

    public static func strList(_ d: [String: Any]?, _ key: String) -> [String] {
        guard let arr = d?[key] as? [Any] else { return [] }
        return arr.compactMap { v in
            if v is NSNull { return nil }
            let s = "\(v)".trimmingCharacters(in: .whitespacesAndNewlines)
            return s.isEmpty ? nil : s
        }
    }

    public static func formatBytes(_ bytes: Int64) -> String {
        if bytes <= 0 { return "0 B" }
        let units = ["B", "KB", "MB", "GB", "TB"]
        var val = Double(bytes)
        var idx = 0
        while val >= 1024 && idx < units.count - 1 {
            val /= 1024.0
            idx += 1
        }
        return idx >= 2 ? String(format: "%.2f %@", val, units[idx]) : String(format: "%.0f %@", val, units[idx])
    }

    public static func formatTime(_ seconds: Double) -> String {
        guard seconds.isFinite && seconds > 0 else { return "0:00" }
        let total = Int(seconds)
        let h = total / 3600
        let m = (total % 3600) / 60
        let s = total % 60
        if h > 0 {
            return String(format: "%d:%02d:%02d", h, m, s)
        }
        return String(format: "%d:%02d", m, s)
    }
}
