import Foundation
import CryptoKit

extension String.Encoding {
    static let gb18030 = String.Encoding(
        rawValue: CFStringConvertEncodingToNSStringEncoding(
            CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue)
        )
    )
    static let big5 = String.Encoding(
        rawValue: CFStringConvertEncodingToNSStringEncoding(
            CFStringEncoding(CFStringEncodings.big5.rawValue)
        )
    )
}

public final class AppStore {
    private let lock = NSRecursiveLock()
    private let fm = FileManager.default
    private var _config: AppConfig = AppConfig()
    private var _library: [MediaItem] = []
    private var _progress: [String: ItemProgress] = [:]
    private var _playerPrefs: [String: Any] = [:]

    public let dataDir: URL
    public let coverDir: URL
    public let subDir: URL
    public let cacheDir: URL

    public var config: AppConfig {
        get { lock.lock(); defer { lock.unlock() }; return _config }
        set { lock.lock(); defer { lock.unlock() }; _config = newValue }
    }
    public var library: [MediaItem] {
        get { lock.lock(); defer { lock.unlock() }; return _library }
        set { lock.lock(); defer { lock.unlock() }; _library = newValue }
    }
    public var progress: [String: ItemProgress] {
        get { lock.lock(); defer { lock.unlock() }; return _progress }
        set { lock.lock(); defer { lock.unlock() }; _progress = newValue }
    }
    public var playerPrefs: [String: Any] {
        get { lock.lock(); defer { lock.unlock() }; return _playerPrefs }
        set { lock.lock(); defer { lock.unlock() }; _playerPrefs = newValue }
    }

    public init() {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? URL(fileURLWithPath: NSHomeDirectory()).appendingPathComponent("Library/Application Support")
        let base = appSupport.appendingPathComponent("QuarkBox", isDirectory: true)
        self.dataDir = base
        self.coverDir = base.appendingPathComponent("covers", isDirectory: true)
        self.subDir = base.appendingPathComponent("subs", isDirectory: true)
        self.cacheDir = base.appendingPathComponent("cache", isDirectory: true)

        try? fm.createDirectory(at: dataDir, withIntermediateDirectories: true)
        try? fm.createDirectory(at: coverDir, withIntermediateDirectories: true)
        try? fm.createDirectory(at: subDir, withIntermediateDirectories: true)
        try? fm.createDirectory(at: cacheDir, withIntermediateDirectories: true)

        loadAll()
    }

    public static func sha1Short(_ input: String, _ length: Int = 16) -> String {
        let digest = Insecure.SHA1.hash(data: Data(input.utf8))
        let hex = digest.map { String(format: "%02x", $0) }.joined()
        return String(hex.prefix(max(1, min(length, hex.count))))
    }

    public func log(_ message: String) {
        let fmt = ISO8601DateFormatter()
        let line = "[\(fmt.string(from: Date()))] \(message)\n"
        let logUrl = dataDir.appendingPathComponent("native.log")
        lock.lock()
        defer { lock.unlock() }
        if let data = line.data(using: .utf8) {
            if fm.fileExists(atPath: logUrl.path), let fh = try? FileHandle(forWritingTo: logUrl) {
                _ = try? fh.seekToEnd()
                try? fh.write(contentsOf: data)
                try? fh.close()
            } else {
                try? data.write(to: logUrl)
            }
        }
    }

    public func resolveLocalCoverPath(for item: MediaItem) -> URL? {
        let candidates = [item.cover, item.meta?.cover ?? ""]
        for c in candidates where !c.isEmpty {
            let trimmed = c.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            if trimmed.hasPrefix("covers/") {
                let fn = String(trimmed.dropFirst("covers/".count))
                let url = coverDir.appendingPathComponent(fn)
                if fm.fileExists(atPath: url.path) { return url }
            }
            if fm.fileExists(atPath: c) { return URL(fileURLWithPath: c) }
            let byName = coverDir.appendingPathComponent((c as NSString).lastPathComponent)
            if fm.fileExists(atPath: byName.path) { return byName }
        }
        if let did = item.meta?.doubanId, !did.isEmpty {
            let byId = coverDir.appendingPathComponent("\(did).jpg")
            if fm.fileExists(atPath: byId.path) { return byId }
        }
        return nil
    }

    /* ==================== Bulletproof Subtitle Encoding & Cache ==================== */

    public func saveSubtitleUtf8(fid: String, fileName: String, rawData: Data) -> URL {
        try? fm.createDirectory(at: subDir, withIntermediateDirectories: true)
        var ext = (fileName as NSString).pathExtension.lowercased()
        if ext.isEmpty { ext = "srt" }
        let dest = subDir.appendingPathComponent("\(Self.sha1Short(fid, 16)).\(ext)")
        let text = Self.decodeSubtitleData(rawData)
        var out = Data([0xEF, 0xBB, 0xBF]) // UTF-8 BOM guarantees libass parses as UTF-8
        out.append(Data(text.utf8))
        try? out.write(to: dest, options: .atomic)
        return dest
    }

    public func getCachedSubtitleUrl(fid: String, fileName: String) -> URL? {
        var ext = (fileName as NSString).pathExtension.lowercased()
        if ext.isEmpty { ext = "srt" }
        let dest = subDir.appendingPathComponent("\(Self.sha1Short(fid, 16)).\(ext)")
        guard fm.fileExists(atPath: dest.path) else { return nil }
        if let raw = try? Data(contentsOf: dest) {
            let hasBom = raw.count >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF
            let decoded = Self.decodeSubtitleData(raw)
            var needsRewrite = !hasBom
            if !needsRewrite, let existing = String(data: raw.dropFirst(3), encoding: .utf8), existing != decoded {
                needsRewrite = true
            }
            if needsRewrite {
                var out = Data([0xEF, 0xBB, 0xBF])
                out.append(Data(decoded.utf8))
                try? out.write(to: dest, options: .atomic)
            }
        }
        return dest
    }

    public static func decodeSubtitleData(_ data: Data) -> String {
        guard !data.isEmpty else { return "" }
        let bytes = [UInt8](data)

        // 1. UTF-8 BOM
        if bytes.count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF {
            if let s = String(data: data.dropFirst(3), encoding: .utf8) {
                return repairLatin1Mojibake(s)
            }
        }
        // 2. UTF-16 LE / BE BOM
        if bytes.count >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE {
            if let s = String(data: data.dropFirst(2), encoding: .utf16LittleEndian) { return s }
        }
        if bytes.count >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF {
            if let s = String(data: data.dropFirst(2), encoding: .utf16BigEndian) { return s }
        }

        // 3. BOM-less UTF-16 detection
        let checkLen = min(bytes.count, 4096)
        var nulEven = 0
        var nulOdd = 0
        for i in 0..<checkLen {
            if bytes[i] == 0 {
                if (i & 1) == 0 { nulEven += 1 } else { nulOdd += 1 }
            }
        }
        if nulOdd > checkLen / 8 && nulEven < nulOdd / 4 {
            if let s = String(data: data, encoding: .utf16LittleEndian) { return s }
        }
        if nulEven > checkLen / 8 && nulOdd < nulEven / 4 {
            if let s = String(data: data, encoding: .utf16BigEndian) { return s }
        }

        // 4. Strict UTF-8 (Swift's String(data:encoding:.utf8) returns nil on any invalid UTF-8 byte sequence)
        if let strictUtf8 = String(data: data, encoding: .utf8) {
            return repairLatin1Mojibake(strictUtf8)
        }

        // 5. GB18030 (covers GBK / GB2312 / Chinese ASS/SSA/SRT)
        if let gb = String(data: data, encoding: .gb18030) {
            return gb
        }

        // 6. Big5 fallback (Traditional Chinese)
        if let b5 = String(data: data, encoding: .big5) {
            return b5
        }

        return String(decoding: data, as: UTF8.self)
    }

    private static func repairLatin1Mojibake(_ text: String) -> String {
        guard !text.isEmpty else { return text }
        var cjk = 0
        var latinExt = 0
        var count = 0
        for scalar in text.unicodeScalars {
            let v = scalar.value
            if v >= 0x4E00 && v <= 0x9FFF { cjk += 1 }
            else if v >= 0x00A1 && v <= 0x00FF { latinExt += 1 }
            count += 1
            if count >= 16000 { break }
        }
        if cjk < 5 && latinExt >= 24 {
            if let latinData = text.data(using: .isoLatin1),
               let candidate = String(data: latinData, encoding: .gb18030) {
                var candCjk = 0
                var candRep = 0
                var c = 0
                for scalar in candidate.unicodeScalars {
                    let v = scalar.value
                    if v >= 0x4E00 && v <= 0x9FFF { candCjk += 1 }
                    else if v == 0xFFFD { candRep += 1 }
                    c += 1
                    if c >= 16000 { break }
                }
                if candCjk > latinExt / 4 && candRep < max(1, candCjk / 5) {
                    return candidate
                }
            }
        }
        return text
    }

    /* ==================== JSON Persistence (100% Windows/Web Compatible) ==================== */

    private func loadAll() {
        loadConfig()
        loadLibrary()
        loadProgress()
        loadPrefs()
    }

    private func readJsonDict(_ url: URL) -> [String: Any]? {
        guard fm.fileExists(atPath: url.path) else { return nil }
        do {
            let data = try Data(contentsOf: url)
            guard !data.isEmpty else { return nil }
            return try JSONSerialization.jsonObject(with: data) as? [String: Any]
        } catch {
            log("readJsonDict failed \(url.lastPathComponent): \(error.localizedDescription)")
            return nil
        }
    }

    private func writeJsonAtomic(_ url: URL, _ obj: Any) {
        lock.lock()
        defer { lock.unlock() }
        do {
            try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            let data = try JSONSerialization.data(withJSONObject: obj, options: [.prettyPrinted])
            try data.write(to: url, options: .atomic)
        } catch {
            log("writeJsonAtomic failed \(url.lastPathComponent): \(error.localizedDescription)")
        }
    }

    private func loadConfig() {
        guard let d = readJsonDict(dataDir.appendingPathComponent("config.json")) else { return }
        var cfg = AppConfig()
        cfg.cookies = JsonHelper.str(d, "cookies")
        cfg.cookies115 = JsonHelper.str(d, "cookies115")
        cfg.lastScanAt = JsonHelper.int64Val(d, "lastScanAt")
        if let s = JsonHelper.dict(d, "settings") {
            if s["autoMatch"] != nil { cfg.autoMatch = JsonHelper.boolVal(s, "autoMatch", true) }
            if s["preferOriginalStream"] != nil { cfg.preferOriginalStream = JsonHelper.boolVal(s, "preferOriginalStream", false) }
        } else if d["autoMatch"] != nil {
            cfg.autoMatch = JsonHelper.boolVal(d, "autoMatch", true)
        }
        if d["preferOriginalStream"] != nil {
            cfg.preferOriginalStream = JsonHelper.boolVal(d, "preferOriginalStream", cfg.preferOriginalStream)
        }
        cfg.tmdbApiKey = JsonHelper.str(d, "tmdbApiKey")
        let tApi = JsonHelper.str(d, "tmdbApiBase")
        if !tApi.isEmpty { cfg.tmdbApiBase = tApi }
        let tImg = JsonHelper.str(d, "tmdbImageBase")
        if !tImg.isEmpty { cfg.tmdbImageBase = tImg }
        if d["preferTmdbScraper"] != nil {
            cfg.preferTmdbScraper = JsonHelper.boolVal(d, "preferTmdbScraper", true)
        } else if let s = JsonHelper.dict(d, "settings"), s["preferTmdbScraper"] != nil {
            cfg.preferTmdbScraper = JsonHelper.boolVal(s, "preferTmdbScraper", true)
        }
        if d["autoCloudSync"] != nil {
            cfg.autoCloudSync = JsonHelper.boolVal(d, "autoCloudSync", true)
        }
        cfg.lastCloudSyncAt = JsonHelper.int64Val(d, "lastCloudSyncAt")

        if let u = JsonHelper.dict(d, "user") {
            let raw = JsonHelper.dict(u, "raw")
            var av = JsonHelper.str(u, "avatar")
            if av.isEmpty, let r = raw { av = JsonHelper.str(r, "avatarUri") }
            cfg.user = QuarkUser(
                nickname: JsonHelper.str(u, "nickname", "夸克用户"),
                avatar: av,
                mobile: JsonHelper.str(u, "mobile"),
                memberType: JsonHelper.str(u, "memberType")
            )
        }

        if let m = JsonHelper.dict(d, "member") {
            cfg.member = QuarkMember(
                memberType: JsonHelper.str(m, "memberType"),
                totalCapacity: JsonHelper.int64Val(m, "totalCapacity", JsonHelper.int64Val(m, "total_capacity")),
                useCapacity: JsonHelper.int64Val(m, "useCapacity", JsonHelper.int64Val(m, "use_capacity"))
            )
        }

        if let u115 = JsonHelper.dict(d, "user115") {
            cfg.user115 = QuarkUser(
                nickname: JsonHelper.str(u115, "nickname", "115 用户"),
                avatar: JsonHelper.str(u115, "avatar"),
                mobile: JsonHelper.str(u115, "mobile"),
                memberType: JsonHelper.str(u115, "memberType")
            )
        }

        if let m115 = JsonHelper.dict(d, "member115") {
            cfg.member115 = QuarkMember(
                memberType: JsonHelper.str(m115, "memberType"),
                totalCapacity: JsonHelper.int64Val(m115, "totalCapacity"),
                useCapacity: JsonHelper.int64Val(m115, "useCapacity")
            )
        }

        for rObj in JsonHelper.list(d, "scanRoots") {
            guard let rd = rObj as? [String: Any] else { continue }
            let fid = JsonHelper.str(rd, "fid")
            if !fid.isEmpty {
                let prov = JsonHelper.str(rd, "provider", "quark")
                cfg.scanRoots.append(ScanRoot(
                    fid: fid,
                    name: JsonHelper.str(rd, "name", fid),
                    path: JsonHelper.str(rd, "path"),
                    provider: prov.isEmpty ? "quark" : prov
                ))
            }
        }
        config = cfg
    }

    public func saveConfig() {
        var payload: [String: Any] = [
            "cookies": config.cookies,
            "cookies115": config.cookies115,
            "lastScanAt": config.lastScanAt,
            "tmdbApiKey": config.tmdbApiKey,
            "tmdbApiBase": config.tmdbApiBase.isEmpty ? "https://api.tmdb.org/3" : config.tmdbApiBase,
            "tmdbImageBase": config.tmdbImageBase.isEmpty ? "https://image.tmdb.org/t/p/w500" : config.tmdbImageBase,
            "preferTmdbScraper": config.preferTmdbScraper,
            "autoCloudSync": config.autoCloudSync,
            "lastCloudSyncAt": config.lastCloudSyncAt,
            "settings": [
                "autoMatch": config.autoMatch,
                "preferOriginalStream": config.preferOriginalStream,
                "preferTmdbScraper": config.preferTmdbScraper
            ],
            "scanRoots": config.scanRoots.map { r -> [String: Any] in
                ["fid": r.fid, "name": r.name, "path": r.path, "provider": r.provider.isEmpty ? "quark" : r.provider]
            }
        ]
        if let u = config.user {
            payload["user"] = [
                "nickname": u.nickname,
                "avatar": u.avatar,
                "mobile": u.mobile,
                "memberType": u.memberType
            ]
        }
        if let m = config.member {
            payload["member"] = [
                "memberType": m.memberType,
                "totalCapacity": m.totalCapacity,
                "useCapacity": m.useCapacity
            ]
        }
        if let u115 = config.user115 {
            payload["user115"] = [
                "nickname": u115.nickname,
                "avatar": u115.avatar,
                "mobile": u115.mobile,
                "memberType": u115.memberType
            ]
        }
        if let m115 = config.member115 {
            payload["member115"] = [
                "memberType": m115.memberType,
                "totalCapacity": m115.totalCapacity,
                "useCapacity": m115.useCapacity
            ]
        }
        writeJsonAtomic(dataDir.appendingPathComponent("config.json"), payload)
    }

    private func loadLibrary() {
        guard let d = readJsonDict(dataDir.appendingPathComponent("library.json")) else { return }
        var list: [MediaItem] = []
        for obj in JsonHelper.list(d, "items") {
            guard let idict = obj as? [String: Any] else { continue }
            list.append(parseMediaItem(idict))
        }
        library = list
    }

    public func parseMediaItem(_ d: [String: Any]) -> MediaItem {
        var item = MediaItem()
        item.id = JsonHelper.str(d, "id")
        item.key = JsonHelper.str(d, "key")
        let prov = JsonHelper.str(d, "provider", "quark")
        item.provider = prov.isEmpty ? "quark" : prov
        item.manualLocked = JsonHelper.boolVal(d, "manualLocked", false)
        item.kind = JsonHelper.str(d, "kind", "movie")
        item.category = JsonHelper.str(d, "category")
        item.title = JsonHelper.str(d, "title")
        item.rawTitle = JsonHelper.str(d, "rawTitle")
        item.altTitle = JsonHelper.str(d, "altTitle")
        item.year = JsonHelper.nullableInt(d, "year")
        item.season = JsonHelper.nullableInt(d, "season")
        item.defaultFid = JsonHelper.str(d, "defaultFid")
        item.cover = JsonHelper.str(d, "cover")
        item.coverRemote = JsonHelper.str(d, "coverRemote")
        item.addedAt = JsonHelper.int64Val(d, "addedAt")
        item.updatedAt = JsonHelper.int64Val(d, "updatedAt")
        item.defaultSubtitle = JsonHelper.str(d, "defaultSubtitle")

        if let src = JsonHelper.dict(d, "source") {
            item.sourceRootName = JsonHelper.str(src, "rootName")
            item.sourcePath = JsonHelper.str(src, "path")
        }

        for fo in JsonHelper.list(d, "files") {
            guard let fd = fo as? [String: Any] else { continue }
            let qd = JsonHelper.dict(fd, "quality")
            let q = qd == nil ? MediaQuality() : MediaQuality(
                resolution: JsonHelper.str(qd, "resolution"),
                source: JsonHelper.str(qd, "source"),
                hdr: JsonHelper.boolVal(qd, "hdr"),
                codec: JsonHelper.str(qd, "codec"),
                label: JsonHelper.str(qd, "label")
            )
            let fp = JsonHelper.str(fd, "provider", item.provider)
            item.files.append(MediaFile(
                fid: JsonHelper.str(fd, "fid"),
                name: JsonHelper.str(fd, "name"),
                path: JsonHelper.str(fd, "path"),
                size: JsonHelper.int64Val(fd, "size"),
                season: JsonHelper.nullableInt(fd, "season"),
                episode: JsonHelper.nullableInt(fd, "episode"),
                quality: q,
                ext: JsonHelper.str(fd, "ext"),
                updatedAt: JsonHelper.int64Val(fd, "updatedAt"),
                provider: fp.isEmpty ? "quark" : fp,
                pickCode: JsonHelper.str(fd, "pickCode")
            ))
        }

        for so in JsonHelper.list(d, "subtitles") {
            guard let sd = so as? [String: Any] else { continue }
            let sp = JsonHelper.str(sd, "provider", item.provider)
            item.subtitles.append(SubtitleTrack(
                fid: JsonHelper.str(sd, "fid"),
                name: JsonHelper.str(sd, "name"),
                path: JsonHelper.str(sd, "path"),
                ext: JsonHelper.str(sd, "ext"),
                isDefault: JsonHelper.boolVal(sd, "default"),
                provider: sp.isEmpty ? "quark" : sp,
                pickCode: JsonHelper.str(sd, "pickCode")
            ))
        }

        if let md = JsonHelper.dict(d, "meta") {
            item.meta = MediaMeta(
                doubanId: JsonHelper.str(md, "doubanId"),
                isTv: JsonHelper.boolVal(md, "isTv"),
                title: JsonHelper.str(md, "title"),
                originalTitle: JsonHelper.str(md, "originalTitle"),
                year: JsonHelper.nullableInt(md, "year"),
                rating: JsonHelper.doubleVal(md, "rating"),
                ratingCount: JsonHelper.intVal(md, "ratingCount"),
                genres: JsonHelper.strList(md, "genres"),
                countries: JsonHelper.strList(md, "countries"),
                intro: JsonHelper.str(md, "intro"),
                coverUrl: JsonHelper.str(md, "coverUrl"),
                cover: JsonHelper.str(md, "cover"),
                coverRemote: JsonHelper.str(md, "coverRemote"),
                directors: JsonHelper.strList(md, "directors"),
                actors: JsonHelper.strList(md, "actors"),
                durations: JsonHelper.strList(md, "durations"),
                episodesCount: JsonHelper.intVal(md, "episodesCount"),
                detailLoaded: JsonHelper.boolVal(md, "detailLoaded"),
                source: JsonHelper.str(md, "source"),
                collectionName: JsonHelper.str(md, "collectionName")
            )
        }
        return item
    }

    public func saveLibrary() {
        let items: [[String: Any]] = library.map { serializeMediaItem($0) }
        let payload: [String: Any] = [
            "version": 2,
            "updatedAt": JsonHelper.nowMs(),
            "items": items
        ]
        writeJsonAtomic(dataDir.appendingPathComponent("library.json"), payload)
    }

    public func serializeMediaItem(_ it: MediaItem) -> [String: Any] {
            let files: [[String: Any]] = it.files.map { f in
                var fd: [String: Any] = [
                    "fid": f.fid,
                    "name": f.name,
                    "path": f.path,
                    "size": f.size,
                    "ext": f.ext,
                    "updatedAt": f.updatedAt,
                    "provider": f.provider.isEmpty ? "quark" : f.provider,
                    "pickCode": f.pickCode,
                    "quality": [
                        "resolution": f.quality.resolution,
                        "source": f.quality.source,
                        "hdr": f.quality.hdr,
                        "codec": f.quality.codec,
                        "label": f.quality.label
                    ]
                ]
                if let s = f.season { fd["season"] = s }
                if let e = f.episode { fd["episode"] = e }
                return fd
            }
            let subs: [[String: Any]] = it.subtitles.map { s in
                [
                    "fid": s.fid,
                    "name": s.name,
                    "path": s.path,
                    "ext": s.ext,
                    "default": s.isDefault,
                    "provider": s.provider.isEmpty ? "quark" : s.provider,
                    "pickCode": s.pickCode
                ]
            }
            var dict: [String: Any] = [
                "id": it.id,
                "key": it.key,
                "provider": it.provider.isEmpty ? "quark" : it.provider,
                "manualLocked": it.manualLocked,
                "kind": it.kind,
                "category": it.category,
                "title": it.title,
                "rawTitle": it.rawTitle,
                "altTitle": it.altTitle,
                "files": files,
                "defaultFid": it.defaultFid,
                "cover": it.cover,
                "coverRemote": it.coverRemote,
                "addedAt": it.addedAt,
                "updatedAt": it.updatedAt,
                "source": ["rootName": it.sourceRootName, "path": it.sourcePath],
                "subtitles": subs,
                "defaultSubtitle": it.defaultSubtitle
            ]
            if let y = it.year { dict["year"] = y }
            if let s = it.season { dict["season"] = s }
            if let m = it.meta {
                var md: [String: Any] = [
                    "doubanId": m.doubanId,
                    "isTv": m.isTv,
                    "title": m.title,
                    "originalTitle": m.originalTitle,
                    "rating": m.rating,
                    "ratingCount": m.ratingCount,
                    "genres": m.genres,
                    "countries": m.countries,
                    "intro": m.intro,
                    "coverUrl": m.coverUrl,
                    "cover": m.cover,
                    "coverRemote": m.coverRemote,
                    "directors": m.directors,
                    "actors": m.actors,
                    "durations": m.durations,
                    "episodesCount": m.episodesCount,
                    "detailLoaded": m.detailLoaded,
                    "source": m.source,
                    "collectionName": m.collectionName
                ]
                if let y = m.year { md["year"] = y }
                dict["meta"] = md
            }
            return dict
    }

    public func saveProgressMap() {
        var ser: [String: Any] = [:]
        for (k, v) in progress {
            var fObj: [String: Any] = [:]
            for (fk, fp) in v.files {
                fObj[fk] = ["time": fp.time, "duration": fp.duration, "at": fp.at]
            }
            ser[k] = ["lastFid": v.lastFid, "lastAt": v.lastAt, "files": fObj]
        }
        writeJsonAtomic(dataDir.appendingPathComponent("progress.json"), ["version": 2, "items": ser])
    }

    @discardableResult
    public func removeMediaItem(_ itemId: String) -> Bool {
        guard !itemId.isEmpty else { return false }
        let before = library.count
        library.removeAll { $0.id == itemId }
        guard library.count < before else { return false }
        progress.removeValue(forKey: itemId)
        saveLibrary()
        var ser: [String: Any] = [:]
        for (k, v) in progress {
            var fObj: [String: Any] = [:]
            for (fk, fp) in v.files {
                fObj[fk] = ["time": fp.time, "duration": fp.duration, "at": fp.at]
            }
            ser[k] = ["lastFid": v.lastFid, "lastAt": v.lastAt, "files": fObj]
        }
        writeJsonAtomic(dataDir.appendingPathComponent("progress.json"), ["version": 2, "items": ser])
        return true
    }

    private func loadProgress() {
        guard let d = readJsonDict(dataDir.appendingPathComponent("progress.json")) else { return }
        let items = JsonHelper.dict(d, "items") ?? d
        var map: [String: ItemProgress] = [:]
        for (k, v) in items {
            guard let entry = v as? [String: Any] else { continue }
            var ip = ItemProgress(
                lastFid: JsonHelper.str(entry, "lastFid"),
                lastAt: JsonHelper.int64Val(entry, "lastAt"),
                files: [:]
            )
            if let files = JsonHelper.dict(entry, "files") {
                for (fk, fv) in files {
                    guard let fd = fv as? [String: Any] else { continue }
                    ip.files[fk] = FileProgress(
                        time: JsonHelper.doubleVal(fd, "time"),
                        duration: JsonHelper.doubleVal(fd, "duration"),
                        at: JsonHelper.int64Val(fd, "at")
                    )
                }
            }
            map[k] = ip
        }
        progress = map
    }

    public func saveProgress(itemId: String, fid: String, time: Double, duration: Double) {
        guard !itemId.isEmpty, !fid.isEmpty else { return }
        let now = JsonHelper.nowMs()
        var ip = progress[itemId] ?? ItemProgress()
        ip.lastFid = fid
        ip.lastAt = now
        ip.files[fid] = FileProgress(time: time, duration: duration, at: now)
        progress[itemId] = ip

        var ser: [String: Any] = [:]
        for (k, v) in progress {
            var fObj: [String: Any] = [:]
            for (fk, fp) in v.files {
                fObj[fk] = ["time": fp.time, "duration": fp.duration, "at": fp.at]
            }
            ser[k] = ["lastFid": v.lastFid, "lastAt": v.lastAt, "files": fObj]
        }
        writeJsonAtomic(dataDir.appendingPathComponent("progress.json"), ["version": 2, "items": ser])
    }

    public func getFileProgress(itemId: String, fid: String) -> FileProgress? {
        progress[itemId]?.files[fid]
    }

    private func loadPrefs() {
        if let d = readJsonDict(dataDir.appendingPathComponent("prefs.json")) {
            playerPrefs = d
        }
    }

    public func savePref(_ key: String, _ value: Any) {
        playerPrefs[key] = value
        writeJsonAtomic(dataDir.appendingPathComponent("prefs.json"), playerPrefs)
    }

    public func getPrefDouble(_ key: String, fallback: Double) -> Double {
        JsonHelper.doubleVal(playerPrefs, key, fallback)
    }

    public func getPrefStr(_ key: String, fallback: String) -> String {
        JsonHelper.str(playerPrefs, key, fallback)
    }
}
