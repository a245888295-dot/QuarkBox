import Foundation

public struct GroupingResult {
    public var items: [MediaItem]
    public var filteredNoiseCount: Int

    public init(items: [MediaItem], filteredNoiseCount: Int) {
        self.items = items
        self.filteredNoiseCount = filteredNoiseCount
    }
}

public enum MediaParser {
    private static let videoExts: Set<String> = [
        "mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "m4v", "ts", "m2ts", "rmvb", "mpg", "mpeg", "vob"
    ]
    private static let subExts: Set<String> = ["ass", "ssa", "srt", "vtt", "sup", "idx", "sub", "smi", "ttml"]
    private static let resolutionNums: Set<Int> = [480, 720, 1020, 1080, 2160]

    private static let extraNoisePattern =
        "(\\b(sample|trailer|teaser|featurette|behind[._\\-\\s]*the[._\\-\\s]*scenes?|deleted[._\\-\\s]*scenes?|making[._\\-\\s]*of|bonus|extras?|promo|interview|ncop|nced|creditless)\\b|预告片?|先导片?|花絮|彩蛋|幕后|制作特辑|访谈|宣传片|片花|试看|样片|菜单|片头|片尾|广告|防走失|加群|公众号|关注|扫码|免责声明)"
    private static let shortOpEdPattern = "(^|[\\s._\\-\\[\\(])(pv|cm|sp|op|ed)\\d{0,2}($|[\\s._\\-\\]\\)])"
    private static let personalFilePattern = "^(VID|IMG|MOV|PXL|DCIM|WX|MMexport|wx_camera|ScreenRecord|Screenshot|RPReplay|Record|Camera|douyin|kuaishou|bili|lv_0)[_\\-\\s]?\\d+"
    private static let personalPathPattern = "(微信视频|手机备份|相册备份|相机胶卷|录屏|屏幕录制|行车记录|监控录像|直播回放|抖音|快手|小红书|教程|网课|培训|讲座|公开课|考研|考公|真题|课件|作业|会议录像|演示视频|素材库|剪辑素材|模板|短视频)"
    private static let courseEpPattern = "第\\s*\\d{1,3}\\s*[讲节课章]"
    private static let genericDirPattern = "^(来自[：:]分享|我的网盘|全部文件|夸克全部文件|115\\s*全部文件|115\\s*根目录|夸克根目录|网盘根目录|我的资源|影视库|影视资源|电影合集|剧集合集|电视剧合集|动漫合集|综艺合集|纪录片合集|电影|电视剧|剧集|连续剧|美剧|韩剧|日剧|英剧|国剧|国产剧|港剧|台剧|动漫|动画|番剧|国漫|日漫|纪录片|记录片|综艺|合集|全集|系列|全系列|正片|视频|影视|资源|收藏|下载|未分类|新建文件夹|高分电影|蓝光|原盘|国语|粤语|英语|双语|中字|外挂字幕|内嵌字幕|内封字幕|字幕|未删减|修复版|高码率|剧场版|真人版|cctv(?:\\s*-?\\s*\\d{1,2}|纪录|记录)?|央视(?:纪录|一套|九套)?|中央电视台|bbc(?:\\s*earth)?|nhk|discovery|natgeo|国家地理|探索频道|hbo|netflix|quarkbox|media|movies?|tv\\s*shows?|series|anime|videos?|downloads?|bdmv|stream|video_ts|extras?|bonus|specials?|sp|4k|2k|1080p|1020p|720p|hdr|sdr|uhd)$"
    private static let genericFileStemPattern = "^(movie|video|film|main|feature|clip|media|play|stream|full|hd|uhd|bd|raw|cctv(?:-?\\d{1,2})?|bbc|nhk|hbo|netflix|discovery|natgeo|央视|中央电视台|国家地理|探索频道|正片|全集|主视频|视频|电影|完整版|未删减|高码率|蓝光|原盘|国语|粤语|英语|双语|中字)$"
    private static let osIsoBlacklistPattern = "(?<![a-z])(?:windows|win\\s*(?:7|8|1[01])|ubuntu|debian|centos|fedora|archlinux|kali|manjaro|macos|office|winpe|wepe|firpe|msdn|ghost|vmware|esxi|proxmox|driver|setup|install|boot|recovery)(?![a-z])"
    private static let discPathHintPattern = "(movie|film|bluray|blu-ray|bdmv|remux|4k|2160p|1080p|uhd|hdr|dovi|电影|原盘|蓝光|影视)"
    private static let channelPrefixPattern = "^(?:CCTV(?:-?\\s?\\d{1,2}|纪录|记录)?|央视(?:纪录|一套|九套)?|中央电视台|BBC(?:\\s*Earth)?|NHK|Discovery|National\\s*Geographic|NatGeo|国家地理|探索频道|HBO|Netflix|Apple\\s*TV\\+?|B站|哔哩哔哩|腾讯视频|爱奇艺|优酷|芒果TV|纪录片|记录片)[\\s._\\-:：·]+"
    private static let docPathHintPattern = "(纪录片|记录片|documentary|bbc|国家地理|探索频道|discovery|nhk)"
    private static let varietyPathHintPattern = "(综艺|真人秀|脱口秀|晚会|演唱会|concert|variety)"
    private static let movieCollectionDirPattern = "(电影|影史|豆瓣|top\\s*\\d+|排行榜|佳片|经典|片单|合集|全系列|系列|导演作品)"
    private static let seasonDirPattern = "^(?:[Ss](?:eason)?\\s*0?(\\d{1,2})|第\\s*(\\d{1,2}|[一二三四五六七八九十]+)\\s*季)$"
    private static let sequelPartPattern = "第\\s*(\\d{1,2}|[一二三四五六七八九十]+)\\s*部"
    private static let collectionBundlePattern = "(全系列|合集|全\\d+-\\d+部|全\\d+部|\\+[^+]+\\+)"

    private static let sandwichedMaskPattern = "[\\u4e00-\\u9fa5](?!(?:AI|VR|AR|DNA|UFO|NBA|BBC|NHK|HBO|VIP|CEO|APP|CPU|GPU|USB|KTV|ATM|SOS|DIY|PK)(?:$|[^\\u4e00-\\u9fa5A-Z]))[A-Z]{1,3}[\\u4e00-\\u9fa5]"
    private static let leadingIndexMaskPattern = "^[A-Za-z]\\s+[\\u4e00-\\u9fa5]{1,8}[A-Z](?:$|[\\s(（])"
    private static let hyphenObfuscatedPattern = "[\\u4e00-\\u9fa5]-[\\u4e00-\\u9fa5]-[\\u4e00-\\u9fa5]|--"
    private static let spacedCjkPattern = "(?:^|[\\s/])[\\u4e00-\\u9fa5](?:\\s+[\\u4e00-\\u9fa5]){2,}(?:$|[\\s/])"
    private static let twoCharSpacedCjkPattern = "^[\\u4e00-\\u9fa5]\\s+[\\u4e00-\\u9fa5]$"
    private static let cjkAntiCensorSepPattern = "(?<=[\\u4e00-\\u9fa5])\\s*[丨丶丿乀乁乚乛亅\\|｜¦‖╱╲★☆※➕✚✖✕]\\s*(?=[\\u4e00-\\u9fa5])"

    private static let editionTokenPattern =
        "((?:全|无)?弹幕版?|(?:内嵌|内封|外挂|软|硬|特效|人工|官方|原版|双语|简英|繁英|中英|中日|简中|繁中|简体|繁体|多国|纯英|国英|国粤|国语|粤语|英语|中文){1,5}(?:字幕|中字|双字|音轨|配音|简中|繁中)?|(?:4K|2K|AI|深度|高清)?修复版?|(?:蓝光|原盘|高清|纯净|无水印|限定|加长|未删减|重制|重映|珍藏|收藏|导演剪辑|真人)版?|字幕不遮挡原视频|高码率|已更新|全\\d+-\\d+部(?:合集)?|全\\d+集|共\\d+集|\\d+-\\d+季|\\d+\\s*部|合集|全系列|剧场版|\\d+(?:\\.\\d+)?\\s*(?:GB|MB|G)\\b|\\b(?:3840x2160|1920x1080|1280x720|2160p|1440p|1080[pi]|1020p|720p|480p|4k|2k|uhd|hdr10?\\+?|sdr|dovi|dv|blu-?ray|bdrip|bdremux|web-?dl|webrip|remux|extended|directors?\\.?cut|uncut|unrated|x\\.?265|x\\.?264|h\\.?265|h\\.?264|hevc|avc|10bit|8bit|atmos|truehd|flac|aac\\d*(?:\\.\\d+)?|dts(?:-?hd)?|ddp\\d*(?:\\.\\d+)?|ac3|2audio|v\\d+(?:\\.\\d+)?)\\b)"
    private static let tvPathHintPattern = "(电视剧|剧集|美剧|韩剧|日剧|英剧|国剧|国产剧|港剧|台剧|全\\s*\\d+\\s*集|共\\s*\\d+\\s*集|\\d+-\\d+季)"

    public static func isVideo(_ name: String) -> Bool {
        videoExts.contains((name as NSString).pathExtension.lowercased())
    }

    public static func isPlayableDisc(_ name: String) -> Bool {
        (name as NSString).pathExtension.lowercased() == "iso"
    }

    public static func isVideoOrDisc(_ name: String) -> Bool {
        isVideo(name) || isBlurayIso(name)
    }

    public static func isBlurayIso(_ name: String, size: Int64 = 0, path: String = "") -> Bool {
        guard isPlayableDisc(name) else { return false }
        let target = path.isEmpty ? name : path
        if matches(osIsoBlacklistPattern, in: target) { return false }
        return size == 0 || size >= 1_500_000_000 || matches(discPathHintPattern, in: target)
    }

    public static func isSubtitle(_ name: String) -> Bool {
        subExts.contains((name as NSString).pathExtension.lowercased())
    }

    public static func hasCjk(_ s: String) -> Bool {
        s.unicodeScalars.contains { $0.value >= 0x4E00 && $0.value <= 0x9FFF }
    }

    public static func isObfuscatedText(_ raw: String) -> Bool {
        let s = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if s.isEmpty { return false }
        return matches(sandwichedMaskPattern, in: s, caseInsensitive: false)
            || matches(leadingIndexMaskPattern, in: s, caseInsensitive: false)
            || matches(hyphenObfuscatedPattern, in: s, caseInsensitive: false)
            || matches(spacedCjkPattern, in: s, caseInsensitive: false)
            || matches(cjkAntiCensorSepPattern, in: s, caseInsensitive: false)
    }

    public static func stripCjkAntiCensorSeparators(_ s: String) -> String {
        guard !s.isEmpty else { return "" }
        var cur = s
        for _ in 0..<6 {
            let next = replaceRegex(cjkAntiCensorSepPattern, in: cur, with: "", caseInsensitive: false)
            if next == cur { break }
            cur = next
        }
        return cur
    }

    public static func collapseSpacedCjk(_ s: String) -> String {
        guard !s.isEmpty else { return "" }
        let t = stripCjkAntiCensorSeparators(s)
        let trimmed = t.trimmingCharacters(in: .whitespacesAndNewlines)
        if matches(spacedCjkPattern, in: t, caseInsensitive: false)
            || matches(twoCharSpacedCjkPattern, in: trimmed, caseInsensitive: false) {
            return replaceRegex("(?<=[\\u4e00-\\u9fa5])\\s+(?=[\\u4e00-\\u9fa5])", in: t, with: "")
        }
        return t
    }

    private static func extractTitleFromBrackets(_ raw: String) -> String {
        guard !raw.isEmpty,
              let re = try? NSRegularExpression(pattern: "[\\[【「『《]([^\\]】」』》]+)[\\]】」』》]") else { return "" }
        let ms = re.matches(in: raw, range: NSRange(raw.startIndex..., in: raw))
        var fallbackEn = ""
        for m in ms {
            guard let r = Range(m.range(at: 1), in: raw) else { continue }
            let v = String(raw[r]).trimmingCharacters(in: .whitespacesAndNewlines)
            if v.count < 2 { continue }
            if v.allSatisfy({ $0.isNumber }) { continue }
            if matches(seasonDirPattern, in: v) || matches(genericDirPattern, in: v) { continue }
            var stripped = replaceRegex(editionTokenPattern, in: v, with: " ")
            stripped = replaceRegex("[\\s\\p{P}\\p{S}\\d]+", in: stripped, with: "")
            if stripped.count < 2 || matches(genericDirPattern, in: stripped) { continue }
            if matches("^(?:压制|字幕组|官译|国英|国粤|中英|双语|简英|繁英|内嵌|内封|外挂|特效|弹幕|高码|修复|未删减|蓝光|原盘|杜比|无水印|限定|粉丝|自制|特供)", in: v) {
                continue
            }
            if hasCjk(v) { return v }
            if fallbackEn.isEmpty { fallbackEn = v }
        }
        return fallbackEn
    }

    public static func isTechnicalOrEditionOnly(_ folderName: String) -> Bool {
        let s = folderName.trimmingCharacters(in: .whitespacesAndNewlines)
        if s.isEmpty { return true }
        if matches(genericDirPattern, in: s) || matches(seasonDirPattern, in: s) { return true }
        if matches("^(?:[Ee][Pp]?0*\\d{1,4}|[Ss]0*\\d{1,2}[Ee][Pp]?0*\\d{1,4}|0*\\d{1,3}\\s*[集话話])$", in: s) { return true }
        var stripped = replaceRegex("\\[[^\\]]*\\]|【[^】]*】|「[^」]*」|『[^』]*』|\\([^\\)]*\\)|（[^）]*）", in: s, with: " ")
        stripped = replaceRegex(editionTokenPattern, in: stripped, with: " ")
        let keepDigits = replaceRegex("[\\s\\p{P}\\p{S}]+", in: stripped, with: "")
        if matches("^(?:19|20)\\d{2}$", in: keepDigits),
           let yrRe = try? NSRegularExpression(pattern: "(?<!\\d)(?:19|20)\\d{2}(?!\\d)") {
            let yrCount = yrRe.numberOfMatches(in: s, range: NSRange(s.startIndex..., in: s))
            if matches("[\\(（]\\s*(?:19|20)\\d{2}\\s*[\\)）]", in: s) || yrCount >= 2 { return false }
        }
        stripped = replaceRegex("[\\s\\p{P}\\p{S}\\d]+", in: stripped, with: "")
        if stripped.count >= 2 && !matches(genericDirPattern, in: stripped) { return false }
        return extractTitleFromBrackets(s).count < 2
    }

    private static func matches(_ pattern: String, in text: String, caseInsensitive: Bool = true) -> Bool {
        let opts: NSRegularExpression.Options = caseInsensitive ? [.caseInsensitive] : []
        guard let re = try? NSRegularExpression(pattern: pattern, options: opts) else { return false }
        return re.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)) != nil
    }

    private static func firstGroups(_ pattern: String, in text: String, caseInsensitive: Bool = true) -> [String]? {
        let opts: NSRegularExpression.Options = caseInsensitive ? [.caseInsensitive] : []
        guard let re = try? NSRegularExpression(pattern: pattern, options: opts),
              let m = re.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)) else { return nil }
        var out: [String] = []
        for i in 0..<m.numberOfRanges {
            if let r = Range(m.range(at: i), in: text) {
                out.append(String(text[r]))
            } else {
                out.append("")
            }
        }
        return out
    }

    private static func replaceRegex(_ pattern: String, in text: String, with replacement: String, caseInsensitive: Bool = true) -> String {
        let opts: NSRegularExpression.Options = caseInsensitive ? [.caseInsensitive] : []
        guard let re = try? NSRegularExpression(pattern: pattern, options: opts) else { return text }
        return re.stringByReplacingMatches(in: text, range: NSRange(text.startIndex..., in: text), withTemplate: replacement)
    }

    public static func parseQuality(_ name: String, parentFolder: String = "") -> MediaQuality {
        var q = parseQualitySingle(name)
        if q.resolution.isEmpty && !parentFolder.isEmpty && !parentFolder.contains("+") {
            let pq = parseQualitySingle(parentFolder)
            if !pq.resolution.isEmpty { q.resolution = pq.resolution }
            if q.source.isEmpty && !pq.source.isEmpty { q.source = pq.source }
            if !q.hdr && pq.hdr { q.hdr = true }
            var parts: [String] = []
            if !q.resolution.isEmpty { parts.append(q.resolution) }
            if !q.source.isEmpty { parts.append(q.source) }
            if q.hdr { parts.append("HDR") }
            q.label = parts.joined(separator: " ")
        }
        return q
    }

    private static func parseQualitySingle(_ name: String) -> MediaQuality {
        var q = MediaQuality()
        if matches("(3840x2160|2160p|4k|uhd)", in: name) { q.resolution = "4K" }
        else if matches("(2560x1440|1440p|2k)", in: name) { q.resolution = "2K" }
        else if matches("(1920x1080|1080[pi])", in: name) { q.resolution = "1080P" }
        else if matches("(1280x720|720p)", in: name) { q.resolution = "720P" }

        if isPlayableDisc(name) || matches("\\bbd-?iso\\b", in: name) { q.source = "BD-ISO" }
        else if matches("(remux)", in: name) { q.source = "REMUX" }
        else if matches("(blu-?ray|bdrip|bdremux|\\bbd\\b)", in: name) { q.source = "BluRay" }
        else if matches("(web-?dl|webrip)", in: name) { q.source = "WEB-DL" }

        q.hdr = matches("(hdr|dovi|dolby\\.?vision|\\bdv\\b)", in: name)
        if matches("(hevc|x\\.?265|h\\.?265)", in: name) { q.codec = "H.265" }
        else if matches("(avc|x\\.?264|h\\.?264)", in: name) { q.codec = "H.264" }

        var parts: [String] = []
        if !q.resolution.isEmpty { parts.append(q.resolution) }
        if !q.source.isEmpty { parts.append(q.source) }
        if q.hdr { parts.append("HDR") }
        q.label = parts.joined(separator: " ")
        return q
    }

    public static func groupMedia(videos: [QuarkFileEntry], subs: [QuarkFileEntry], rootName: String) -> [MediaItem] {
        groupMediaWithIntent(videos: videos, subs: subs, rootName: rootName, smartIntentFilter: true).items
    }

    public static func groupMediaWithIntent(
        videos: [QuarkFileEntry],
        subs: [QuarkFileEntry],
        rootName: String,
        smartIntentFilter: Bool = true
    ) -> GroupingResult {
        var filteredNoise = 0

        // Step 1: Collapse Blu-ray BDMV / DVD VIDEO_TS fragments -> retain ONLY main feature stream per disc
        var discCollapsed: [QuarkFileEntry] = []
        var discBuckets: [String: [QuarkFileEntry]] = [:]
        for vf in videos {
            let lp = vf.path.lowercased()
            if let r = lp.range(of: "/bdmv/") {
                discBuckets[String(lp[..<r.lowerBound]), default: []].append(vf)
            } else if let r = lp.range(of: "/video_ts/") {
                discBuckets[String(lp[..<r.lowerBound]), default: []].append(vf)
            } else {
                discCollapsed.append(vf)
            }
        }
        for (_, bucket) in discBuckets {
            if let main = bucket.max(by: { $0.size < $1.size }), main.size == 0 || main.size >= 150 * 1024 * 1024 {
                discCollapsed.append(main)
                filteredNoise += max(0, bucket.count - 1)
            } else {
                filteredNoise += bucket.count
            }
        }

        // Step 2: Filter non-cinema noise
        var cleanVideos: [QuarkFileEntry] = []
        for vf in discCollapsed {
            if isPlayableDisc(vf.name) && !isBlurayIso(vf.name, size: vf.size, path: vf.path) {
                filteredNoise += 1
                continue
            }
            if vf.size > 0 && vf.size < 5 * 1024 * 1024 {
                filteredNoise += 1
                continue
            }
            if smartIntentFilter && isNonCinemaNoise(vf) {
                filteredNoise += 1
                continue
            }
            cleanVideos.append(vf)
        }

        // Step 3: Sibling directory cluster intent analysis (messy bare-numbered TV folders)
        var byDir: [String: [QuarkFileEntry]] = [:]
        for vf in cleanVideos {
            byDir[dirOf(vf.path), default: []].append(vf)
        }
        var tvClusterDirs: [String: [String: Int]] = [:]
        for (d, list) in byDir where list.count >= 2 {
            let rawDir = dirOfRaw(list[0].path)
            if let inferred = inferDirectoryEpisodeCluster(list, dirPath: rawDir) {
                tvClusterDirs[d] = inferred
            } else if matches(docPathHintPattern, in: rawDir),
                      !list.contains(where: { isPlayableDisc($0.name) }),
                      !matches(collectionBundlePattern, in: (rawDir as NSString).lastPathComponent) {
                let docYears = Set(list.compactMap { parseYearFromSingle(($0.name as NSString).deletingPathExtension) })
                let sortedDoc = list.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
                let cleanStems = sortedDoc.map { normalizeKey(cleanTitleCandidate(($0.name as NSString).deletingPathExtension)) }.filter { $0.count >= 2 }
                let docParent = (rawDir as NSString).lastPathComponent
                let hasSpecificParent = !docParent.isEmpty && !isTechnicalOrEditionOnly(docParent)
                var sharePrefix = false
                if cleanStems.count >= 2 {
                    let first = cleanStems[0]
                    let prefixStr = String(first.prefix(min(3, first.count)))
                    let hits = cleanStems.filter { $0.hasPrefix(prefixStr) }.count
                    sharePrefix = Double(hits) >= Double(cleanStems.count) * 0.7
                }
                if docYears.count <= 1 && (hasSpecificParent || sharePrefix) {
                    var docMap: [String: Int] = [:]
                    for (idx, f) in sortedDoc.enumerated() { docMap[f.fid] = idx + 1 }
                    tvClusterDirs[d] = docMap
                }
            }
        }

        // Step 4: Drop standalone tiny clips (<25MB) not in TV cluster
        var eligible: [QuarkFileEntry] = []
        for vf in cleanVideos {
            let d = dirOf(vf.path)
            let base = (vf.name as NSString).deletingPathExtension
            let (hasExp, _, _) = parseExplicitSeasonEpisode(base, fullPath: vf.path)
            if smartIntentFilter && tvClusterDirs[d] == nil && !hasExp && vf.size > 0 && vf.size < 25 * 1024 * 1024 {
                filteredNoise += 1
                continue
            }
            eligible.append(vf)
        }

        // Step 5: Smart multi-signal title extraction + grouping
        var groups: [String: MediaItem] = [:]
        let now = JsonHelper.nowMs()

        for vf in eligible {
            let baseName = (vf.name as NSString).deletingPathExtension
            let ext = (vf.name as NSString).pathExtension.lowercased()
            let d = dirOf(vf.path)
            let parentFolderName = (dirOfRaw(vf.path) as NSString).lastPathComponent

            var (isTv, season, episode) = parseExplicitSeasonEpisode(baseName, fullPath: vf.path)
            if !isTv, let clusterEp = tvClusterDirs[d]?[vf.fid] {
                isTv = true
                episode = clusterEp
                season = extractSeasonFromPath(vf.path) ?? 1
            }
            if !isTv, let (singleEp, singlePre) = parseLooseEpisodeNumber(baseName), singlePre.isEmpty {
                let pathSeason = extractSeasonFromPath(vf.path)
                if pathSeason != nil || matches(tvPathHintPattern, in: vf.path) {
                    isTv = true
                    episode = singleEp
                    season = pathSeason ?? 1
                }
            }

            let year = parseBestYear(baseName, fullPath: vf.path)
            let (rawPrimary, enAlias) = extractBestTitleAndAlias(baseName, fullPath: vf.path, isTv: isTv, rootName: rootName)
            let title = rawPrimary.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? baseName : rawPrimary

            let kind = isTv ? "tv" : "movie"
            let cat = inferCategory(vf.path, isTv: isTv)
            let normTitle = normalizeKey(title)
            let key = "\(kind):\(normTitle):\(isTv ? "" : (year.map(String.init) ?? ""))"

            var item = groups[key] ?? MediaItem(
                id: (isTv ? "t_" : "m_") + AppStore.sha1Short(key, 14),
                key: key,
                provider: vf.provider.isEmpty ? "quark" : vf.provider,
                manualLocked: false,
                kind: kind,
                category: cat,
                title: title,
                rawTitle: title,
                altTitle: enAlias,
                year: year,
                season: season,
                addedAt: vf.updatedAt > 0 ? vf.updatedAt : now,
                updatedAt: now,
                sourceRootName: rootName,
                sourcePath: vf.path
            )
            if item.altTitle.isEmpty && !enAlias.isEmpty { item.altTitle = enAlias }
            if let y = year {
                if item.year == nil || (isTv && y < item.year!) { item.year = y }
            }

            item.files.append(MediaFile(
                fid: vf.fid,
                name: vf.name,
                path: vf.path,
                size: vf.size,
                season: season,
                episode: episode,
                quality: parseQuality(vf.name, parentFolder: parentFolderName),
                ext: ext,
                updatedAt: vf.updatedAt,
                provider: vf.provider.isEmpty ? "quark" : vf.provider,
                pickCode: vf.pickCode
            ))
            groups[key] = item
        }

        var result = Array(groups.values)
        for i in 0..<result.count {
            if result[i].kind == "tv" {
                result[i].files = deduplicateTvEpisodes(result[i].files)
                result[i].files.sort { a, b in
                    let sa = a.season ?? 1, sb = b.season ?? 1
                    if sa != sb { return sa < sb }
                    let ea = a.episode ?? 0, eb = b.episode ?? 0
                    if ea != eb { return ea < eb }
                    return a.name.localizedCaseInsensitiveCompare(b.name) == .orderedAscending
                }
            } else {
                result[i].files.sort { $0.size > $1.size }
            }
            if let first = result[i].files.first {
                result[i].defaultFid = first.fid
            }
        }

        attachSubtitlesByPath(&result, subs: subs)
        return GroupingResult(items: result, filteredNoiseCount: filteredNoise)
    }

    public static func deduplicateTvEpisodes(_ files: [MediaFile]) -> [MediaFile] {
        guard files.count > 1 else { return files }
        var bestByKey: [String: MediaFile] = [:]
        var order: [String] = []
        var noSe: [MediaFile] = []

        for f in files {
            guard let ep = f.episode else {
                noSe.append(f)
                continue
            }
            let prov = f.provider.isEmpty ? "quark" : f.provider.lowercased()
            let k = "\(prov):\(f.season ?? 1):\(ep)"
            if let cur = bestByKey[k] {
                if scoreTvEditionFile(f) > scoreTvEditionFile(cur) {
                    bestByKey[k] = f
                }
            } else {
                bestByKey[k] = f
                order.append(k)
            }
        }
        return order.compactMap { bestByKey[$0] } + noSe
    }

    public static func collapseBestEpisodeAcrossProviders(_ files: [MediaFile]) -> [MediaFile] {
        guard files.count > 1 else { return files }
        var bestBySe: [String: MediaFile] = [:]
        var noSe: [MediaFile] = []
        for f in files {
            guard let ep = f.episode else {
                noSe.append(f)
                continue
            }
            let k = "\(f.season ?? 1):\(ep)"
            if let cur = bestBySe[k] {
                if scoreTvEditionFile(f) > scoreTvEditionFile(cur) { bestBySe[k] = f }
            } else {
                bestBySe[k] = f
            }
        }
        return (Array(bestBySe.values) + noSe).sorted { a, b in
            let sa = a.season ?? 1, sb = b.season ?? 1
            if sa != sb { return sa < sb }
            let ea = a.episode ?? 0, eb = b.episode ?? 0
            if ea != eb { return ea < eb }
            return a.name.localizedCaseInsensitiveCompare(b.name) == .orderedAscending
        }
    }

    public static func scoreTvEditionFile(_ f: MediaFile) -> Int {
        var sc = 0
        switch f.quality.resolution {
        case "4K": sc += 45
        case "2K": sc += 32
        case "1080P": sc += 22
        case "720P": sc += 10
        default: break
        }
        switch f.quality.source {
        case "REMUX": sc += 12
        case "BluRay": sc += 8
        case "WEB-DL": sc += 5
        default: break
        }
        if !f.path.contains("弹幕") { sc += 18 }
        if f.quality.hdr { sc += 4 }
        sc += Int(min(12, f.size / (250 * 1024 * 1024)))
        return sc
    }

    private static func isNonCinemaNoise(_ vf: QuarkFileEntry) -> Bool {
        let base = (vf.name as NSString).deletingPathExtension
        let parent = (dirOfRaw(vf.path) as NSString).lastPathComponent
        if matches(personalFilePattern, in: base) { return true }
        if matches(personalPathPattern, in: vf.path) { return true }
        if matches(courseEpPattern, in: base) && !matches(tvPathHintPattern, in: vf.path) { return true }
        if matches(extraNoisePattern, in: base) || matches(extraNoisePattern, in: parent) {
            if vf.size == 0 || vf.size < 900 * 1024 * 1024 { return true }
        }
        if matches(shortOpEdPattern, in: base) && (vf.size == 0 || vf.size < 450 * 1024 * 1024) { return true }
        return false
    }

    private static func inferDirectoryEpisodeCluster(_ dirFiles: [QuarkFileEntry], dirPath: String) -> [String: Int]? {
        if dirFiles.contains(where: { matches(sequelPartPattern, in: $0.name) }) { return nil }
        let distinctYears = Set(dirFiles.compactMap { parseYearFromSingle(($0.name as NSString).deletingPathExtension) })
        if distinctYears.count >= 2 { return nil }

        var extracted: [String: Int] = [:]
        var prefixes: [String] = []
        var explicitCount = 0

        for vf in dirFiles {
            let base = (vf.name as NSString).deletingPathExtension
            let (isExp, _, ep) = parseExplicitSeasonEpisode(base, fullPath: vf.path)
            if isExp, let e = ep {
                explicitCount += 1
                extracted[vf.fid] = e
                continue
            }
            if let (n, pre) = parseLooseEpisodeNumber(base) {
                extracted[vf.fid] = n
                prefixes.append(normalizeKey(pre))
            }
        }

        if explicitCount >= 2 && Double(extracted.count) >= Double(dirFiles.count) * 0.6 {
            return extracted
        }
        if extracted.count >= 2 && Double(extracted.count) >= Double(dirFiles.count) * 0.7 {
            let uniq = Set(extracted.values)
            if uniq.count < 2 { return nil }
            guard let minEp = uniq.min(), let maxEp = uniq.max(), minEp >= 0, minEp <= 500, maxEp <= 1500 else { return nil }
            let nonEmpty = prefixes.filter { !$0.isEmpty }
            if nonEmpty.isEmpty { return extracted }
            var counts: [String: Int] = [:]
            for p in nonEmpty { counts[p, default: 0] += 1 }
            let dominant = counts.values.max() ?? 0
            if Double(dominant) >= Double(nonEmpty.count) * 0.65 { return extracted }

            let parentLeaf = (dirPath as NSString).lastPathComponent
            let hasSeasonOrTvHint = extractSeasonFromPath(dirPath) != nil
                || matches(tvPathHintPattern, in: dirPath)
                || matches(docPathHintPattern, in: dirPath)
                || matches(varietyPathHintPattern, in: dirPath)
            let isSpecificShowDir = !parentLeaf.isEmpty
                && !isTechnicalOrEditionOnly(parentLeaf)
                && !matches(collectionBundlePattern, in: parentLeaf)
                && !matches(movieCollectionDirPattern, in: parentLeaf)
            let isContiguousSeq = uniq.count >= 3 && minEp <= 2 && maxEp <= uniq.count + 4
            if (hasSeasonOrTvHint && minEp <= 5) || (isSpecificShowDir && isContiguousSeq) {
                return extracted
            }
        }
        return nil
    }

    private static func parseLooseEpisodeNumber(_ baseName: String) -> (Int, String)? {
        let cleanedTags = replaceRegex("[\\[【\\(（][^\\]】\\)）]*(?:4k|2k|1080[pi]|720p|hdr|sdr|hevc|x265|x264|中字|双语|国语|粤语|字幕|修复|未删减|高码|蓝光|原盘|WEB)[^\\]】\\)）]*[\\]】\\)）]", in: baseName, with: " ")
        let stripped = stripTechnicalTags(cleanedTags).trimmingCharacters(in: CharacterSet(charactersIn: " \t\r\n-_.·"))
        if stripped.isEmpty { return nil }
        if let g = firstGroups("^0*(\\d{1,3})$", in: stripped), let n = Int(g[1]), n >= 1, n <= 999, !resolutionNums.contains(n) {
            return (n, "")
        }
        if let g = firstGroups("^(.*?)[\\s._\\-\\(\\[【（]+0*(\\d{1,3})[\\)\\]】）]?$", in: stripped),
           let n = Int(g[2]), n >= 1, n <= 999, !resolutionNums.contains(n) {
            let pre = g[1].trimmingCharacters(in: .whitespacesAndNewlines)
            if !pre.hasSuffix("第") { return (n, pre) }
        }
        if let g = firstGroups("^0*(\\d{1,3})[\\s._\\-]+(.+)$", in: stripped),
           let n = Int(g[1]), n >= 1, n <= 999, !resolutionNums.contains(n) {
            return (n, g[2].trimmingCharacters(in: .whitespacesAndNewlines))
        }
        return nil
    }

    private static func extractBestTitleAndAlias(_ baseName: String, fullPath: String, isTv: Bool, rootName: String) -> (String, String) {
        let fileCand = cleanTitleCandidate(baseName)
        let segs = fullPath.split(separator: "/").map(String.init)
        let normRoot = normalizeKey(rootName)
        var folderCand = ""
        var folderRaw = ""
        var folderScore = -999
        var rootFallbackCand = ""
        var rootFallbackRaw = ""
        if segs.count >= 2 {
            let lastDir = segs.count - 2
            let lowerBound = max(0, lastDir - 4)
            for i in stride(from: lastDir, through: lowerBound, by: -1) {
                let seg = segs[i].trimmingCharacters(in: .whitespacesAndNewlines)
                if isTechnicalOrEditionOnly(seg) { continue }
                let cleaned = cleanFolderCandidate(seg, isTv: isTv)
                let cleanedIsYearTitle = cleaned.count == 4 && cleaned.allSatisfy({ $0.isNumber }) && (cleaned.hasPrefix("19") || cleaned.hasPrefix("20"))
                if cleaned.count < 2 || (!cleanedIsYearTitle && isTechnicalOrEditionOnly(cleaned)) { continue }
                if i == 0 && segs.count >= 3 && !normRoot.isEmpty && normalizeKey(seg) == normRoot {
                    rootFallbackCand = cleaned
                    rootFallbackRaw = seg
                    continue
                }
                let depthFromFile = lastDir - i
                let sc = scoreTitleCandidate(cleaned, raw: seg) - depthFromFile * 4
                if sc > folderScore {
                    folderScore = sc
                    folderCand = cleaned
                    folderRaw = seg
                }
            }
        }
        if folderCand.isEmpty && !rootFallbackCand.isEmpty {
            folderCand = rootFallbackCand
            folderRaw = rootFallbackRaw
            folderScore = scoreTitleCandidate(folderCand, raw: folderRaw)
        }

        let fileScore = scoreTitleCandidate(fileCand, raw: baseName)
        let allDigits = !fileCand.isEmpty && fileCand.allSatisfy { $0.isNumber }
        let isYearTitle = allDigits && fileCand.count == 4 && (fileCand.hasPrefix("19") || fileCand.hasPrefix("20"))
        let isGenericOrEmptyFile = fileCand.count < 2
            || (allDigits && !isYearTitle)
            || matches(genericFileStemPattern, in: fileCand)
            || isTechnicalOrEditionOnly(fileCand)
        let isBareEpPrefixedTvFile = isTv && matches("^0*\\d{1,3}(?:[\\s._\\-]+|$)", in: baseName.trimmingCharacters(in: .whitespacesAndNewlines))

        let chosenRaw: String
        if isGenericOrEmptyFile || (isBareEpPrefixedTvFile && !folderCand.isEmpty) {
            chosenRaw = folderCand.isEmpty ? fileCand : folderCand
        } else if isTv && !folderCand.isEmpty && folderScore >= fileScore + 15 {
            chosenRaw = folderCand
        } else if !folderCand.isEmpty && fileScore < 10 && folderScore > fileScore {
            chosenRaw = folderCand
        } else {
            chosenRaw = fileCand
        }

        var (primary, enAlias) = splitBilingualTitle(chosenRaw)
        if !hasCjk(primary) && hasCjk(folderCand) && !isObfuscatedText(folderRaw) && !matches(collectionBundlePattern, in: folderRaw) {
            let (fPrim, _) = splitBilingualTitle(folderCand)
            if fPrim.count >= 2 {
                if enAlias.isEmpty && !matches(genericFileStemPattern, in: primary) { enAlias = primary }
                if (!isTv && !matches(sequelPartPattern, in: fPrim)) || isTv {
                    primary = fPrim
                }
            }
        }
        return (primary.isEmpty ? chosenRaw : primary, enAlias)
    }

    private static func scoreTitleCandidate(_ cleaned: String, raw: String) -> Int {
        if cleaned.count < 2 { return -100 }
        let allDigits = cleaned.allSatisfy({ $0.isNumber })
        let isYearTitle = allDigits && cleaned.count == 4 && (cleaned.hasPrefix("19") || cleaned.hasPrefix("20"))
        if allDigits && !isYearTitle { return -90 }
        if !isYearTitle && (matches(genericFileStemPattern, in: cleaned) || isTechnicalOrEditionOnly(cleaned)) { return -85 }
        var sc = 20
        if isObfuscatedText(raw) { sc -= 60 }
        if matches(collectionBundlePattern, in: raw) { sc -= 55 }
        if hasCjk(cleaned) { sc += 25 }
        if cleaned.count >= 2 && cleaned.count <= 28 { sc += 10 }
        if cleaned.count > 40 { sc -= 15 }
        return sc
    }

    private static func splitBilingualTitle(_ title: String) -> (String, String) {
        let t = title.trimmingCharacters(in: .whitespacesAndNewlines)
        if let g = firstGroups("^([\\u4e00-\\u9fa5][\\u4e00-\\u9fa5\\d：:·\\-\\s]{0,30})\\s+([A-Za-z][A-Za-z0-9\\s:'\\-]{2,})$", in: t, caseInsensitive: false) {
            let cn = g[1].trimmingCharacters(in: .whitespacesAndNewlines)
            let en = g[2].trimmingCharacters(in: .whitespacesAndNewlines)
            if cn.count >= 2 { return (cn, en) }
        }
        if let g = firstGroups("^([A-Za-z][A-Za-z0-9\\s:'\\-]{2,})\\s+([\\u4e00-\\u9fa5][\\u4e00-\\u9fa5\\d：:·\\-\\s]{1,30})$", in: t, caseInsensitive: false) {
            let en = g[1].trimmingCharacters(in: .whitespacesAndNewlines)
            let cn = g[2].trimmingCharacters(in: .whitespacesAndNewlines)
            if cn.count >= 2 { return (cn, en) }
        }
        return (t, hasCjk(t) ? "" : t)
    }

    private static func inferCategory(_ fullPath: String, isTv: Bool) -> String {
        if matches("(纪录片|记录片|documentary|bbc|国家地理|探索频道|discovery|nhk)", in: fullPath) { return "documentary" }
        if matches("(综艺|真人秀|脱口秀|晚会|演唱会|concert|variety)", in: fullPath) { return "variety" }
        if matches("(动漫|动画|番剧|国漫|日漫|anime|ova|oad)", in: fullPath) { return "anime" }
        return isTv ? "tv" : "movie"
    }

    private static func parseChineseEpisodeNum(_ raw: String) -> Int? {
        let t = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if t.isEmpty { return nil }
        if let n = Int(t) { return (1...999).contains(n) ? n : nil }
        if t == "十" { return 10 }
        if t == "百" { return 100 }
        let digits: [Character: Int] = ["零": 0, "一": 1, "二": 2, "两": 2, "三": 3, "四": 4, "五": 5, "六": 6, "七": 7, "八": 8, "九": 9]
        var total = 0
        var cur = 0
        var saw = false
        for ch in t {
            if let d = digits[ch] {
                cur = d
                saw = true
            } else if ch == "十" {
                total += ((cur == 0 && !saw) ? 1 : cur) * 10
                cur = 0
                saw = true
            } else if ch == "百" {
                total += ((cur == 0 && !saw) ? 1 : cur) * 100
                cur = 0
                saw = true
            } else {
                return nil
            }
        }
        let res = total + cur
        return (1...999).contains(res) ? res : nil
    }

    private static func parseExplicitSeasonEpisode(_ name: String, fullPath: String) -> (Bool, Int?, Int?) {
        if let g = firstGroups("[Ss](\\d{1,2})\\s*[Ee][Pp]?(\\d{1,4})", in: name, caseInsensitive: false),
           let s = Int(g[1]), let e = Int(g[2]) {
            return (true, s, e)
        }
        if let g = firstGroups("第\\s*([一二三四五六七八九十百\\d]{1,4})\\s*[集话話期回篇]", in: name),
           let e = parseChineseEpisodeNum(g[1]) {
            let s = extractSeasonFromPath(fullPath.isEmpty ? name : fullPath) ?? 1
            return (true, s, e)
        }
        if let g = firstGroups("(?:^|[\\s._\\-\\[\\(【（])0*(\\d{1,3})\\s*[集话話期](?:$|[\\s._\\-\\]\\)】）])", in: name),
           let e = Int(g[1]) {
            let s = extractSeasonFromPath(fullPath.isEmpty ? name : fullPath) ?? 1
            return (true, s, e)
        }
        if let g = firstGroups("(?:^|[\\s._\\-\\[\\(【（])[Ee][Pp]?0*(\\d{1,3})(?:$|[\\s._\\-\\]\\)】）\\u4e00-\\u9fa5])", in: name),
           let e = Int(g[1]) {
            let s = extractSeasonFromPath(fullPath.isEmpty ? name : fullPath) ?? 1
            return (true, s, e)
        }
        if matches(docPathHintPattern, in: fullPath) || matches(docPathHintPattern, in: name) || matches(varietyPathHintPattern, in: fullPath) {
            if let g = firstGroups("(?:\\b(?:Part|Pt)\\.?\\s*0*(\\d{1,2})\\b|(?:^|[\\s._\\-\\[\\(【（])[Pp]0*(\\d{1,2})(?:$|[\\s._\\-\\]\\)】）\\u4e00-\\u9fa5]))", in: name) {
                let rawEp = g[1].isEmpty ? g[2] : g[1]
                if let e = Int(rawEp) {
                    let s = extractSeasonFromPath(fullPath.isEmpty ? name : fullPath) ?? 1
                    return (true, s, e)
                }
            }
        }
        return (false, nil, nil)
    }

    private static func extractSeasonFromPath(_ path: String) -> Int? {
        let segs = path.split(separator: "/").map(String.init)
        for seg in segs.reversed() {
            guard let g = firstGroups("第\\s*(\\d{1,2}|[一二三四五六七八九十]+)\\s*季|[Ss]eason\\s*0?(\\d{1,2})|(?:^|[\\s._\\-\\[])[Ss]0?(\\d{1,2})(?:$|[\\s._\\-\\]])", in: seg) else {
                continue
            }
            for idx in 1..<g.count {
                let raw = g[idx]
                if raw.isEmpty { continue }
                if let v = Int(raw) { return v }
                let cnMap = ["一": 1, "二": 2, "三": 3, "四": 4, "五": 5, "六": 6, "七": 7, "八": 8, "九": 9, "十": 10]
                if let v = cnMap[raw] { return v }
            }
        }
        return nil
    }

    private static func parseBestYear(_ baseName: String, fullPath: String) -> Int? {
        if let y = parseYearFromSegment(baseName) { return y }
        let segs = fullPath.split(separator: "/").map(String.init)
        guard segs.count >= 2 else { return nil }
        var sawSpecificChild = false
        for i in stride(from: segs.count - 2, through: 0, by: -1) {
            let seg = segs[i].trimmingCharacters(in: .whitespacesAndNewlines)
            if sawSpecificChild && matches(collectionBundlePattern, in: seg) { break }
            if let y = parseYearFromSegment(seg) { return y }
            if !isTechnicalOrEditionOnly(seg) { sawSpecificChild = true }
        }
        return nil
    }

    private static func parseYearFromSegment(_ s: String) -> Int? {
        guard !s.isEmpty else { return nil }
        if let g = firstGroups("[\\(（]\\s*(19[4-9]\\d|20[0-3]\\d)(?:-\\d{1,2})?\\s*[\\)）]", in: s), let y = Int(g[1]) {
            return y
        }
        return parseYearFromSingle(s)
    }

    private static func parseYearFromSingle(_ s: String) -> Int? {
        guard !s.isEmpty else { return nil }
        let cleaned = replaceRegex("(19|20)\\d{2}年(?:重新|修复|重制|重映|4k)", in: s, with: "")
        guard let re = try? NSRegularExpression(pattern: "(?<!\\d)(19[4-9]\\d|20[0-3]\\d)(?!\\d)") else { return nil }
        let all = re.matches(in: cleaned, range: NSRange(cleaned.startIndex..., in: cleaned))
        guard let last = all.last, let r = Range(last.range(at: 1), in: cleaned) else { return nil }
        return Int(cleaned[r])
    }

    private static func stripTechnicalTags(_ raw: String) -> String {
        var s = replaceRegex("\\b(3840x2160|1920x1080|1280x720|2160p|1440p|1080[pi]|1020p|720p|480p|4k|2k|uhd|hdr10?\\+?|sdr|dovi|dv|blu-?ray|bdrip|bdremux|web-?dl|webrip|remux|extended|directors?\\.?cut|uncut|unrated|x\\.?265|x\\.?264|h\\.?265|h\\.?264|hevc|avc|10bit|8bit|atmos|truehd|flac|aac\\d*(?:\\.\\d+)?|dts(?:-?hd)?|ddp\\d*(?:\\.\\d+)?|ac3|2audio|v\\d+(?:\\.\\d+)?)\\b.*$", in: raw, with: "")
        s = replaceRegex("((?:全|无)?弹幕版?|(?:内嵌|内封|外挂|软|硬|特效|人工|官方|原版)(?:双语|简英|繁英|中英|中日|简中|繁中|简体|繁体|多国|纯英|国英|国粤)?(?:字幕|中字|双字|简中|繁中)?|限定版|加长版|导演剪辑版|未删减版?|蓝光原盘|修复版|深度修复|4K修复|珍藏版|收藏版|高码率|国英双语|国粤双语|国英多音轨|中英双字|简英双语字幕|英语中字|已更新|全\\d+集|共\\d+集|全\\d+季|共\\d+季|全?\\d+-\\d+季|\\d+(?:\\.\\d+)?G).*$", in: s, with: "")
        return s
    }

    private static func cleanTitleCandidate(_ baseName: String) -> String {
        var s = baseName
        if s.hasPrefix("["), let re = try? NSRegularExpression(pattern: "\\[([^\\]]+)\\]") {
            let ms = re.matches(in: s, range: NSRange(s.startIndex..., in: s))
            for m in ms {
                if let r = Range(m.range(at: 1), in: s), let fullR = Range(m.range(at: 0), in: s) {
                    let v = String(s[r]).trimmingCharacters(in: .whitespacesAndNewlines)
                    if hasCjk(v) && !matches("(合集|全系列|字幕|音轨|蓝光|原盘|杜比|压制|国英|中字|4K|HDR|修复|高码率)", in: v) {
                        var after = String(s[fullR.upperBound...])
                        after = replaceRegex("\\[[^\\]]*\\]|【[^】]*】", in: after, with: " ")
                        after = replaceRegex("[Ss]\\d{1,2}\\s*[Ee][Pp]?\\d{1,4}.*$", in: after, with: "")
                        after = replaceRegex("(?<!\\d)(19[4-9]\\d|20[0-3]\\d)(?!\\d).*$", in: after, with: "")
                        after = stripTechnicalTags(replaceRegex("[._]+", in: after, with: " "))
                            .trimmingCharacters(in: CharacterSet(charactersIn: " -_.:："))
                        return (after.count >= 4 && !hasCjk(after)) ? "\(v) \(after)" : v
                    }
                }
            }
        }

        s = replaceRegex("《([^》]+)》", in: s, with: "$1 ")
        s = replaceRegex("\\[[^\\]]*\\]|【[^】]*】|「[^」]*」|『[^』]*』", in: s, with: " ")
        s = replaceRegex("[\\(（][^\\)）]*(3840|1920|2160|1080|1020|720|4k|hdr|sdr|bluray|bdrip|\\bbd\\b|web|x\\.?265|x\\.?264|hevc|flac|aac|atmos|truehd|国语|中字|字幕|限定|加长|未删减|已更新|修复|弹幕)[^\\)）]*[\\)）]", in: s, with: " ")
        s = replaceRegex("[\\(（]\\s*(19[4-9]\\d|20[0-3]\\d)(?:-\\d{1,2})?\\s*[\\)）].*$", in: s, with: "")
        s = replaceRegex("[Ss]\\d{1,2}\\s*[Ee][Pp]?\\d{1,4}.*$", in: s, with: "")
        s = replaceRegex("第\\s*[一二三四五六七八九十百\\d]{1,4}\\s*[集话話期回篇].*$", in: s, with: "")
        s = replaceRegex("(?:^|[\\s._\\-])0*\\d{1,3}\\s*[集话話期](?:$|[\\s._\\-].*$)", in: s, with: "")
        s = replaceRegex("(?:^|[\\s._\\-])[Ee][Pp]?0*\\d{1,4}(?:$|[\\s._\\-\\u4e00-\\u9fa5].*$)", in: s, with: "")
        s = replaceRegex("(?<=\\S)\\s*(?<!\\d)(19[4-9]\\d|20[0-3]\\d)(?!\\d).*$", in: s, with: "")
        s = stripTechnicalTags(s)
        s = replaceRegex("[._]+", in: s, with: " ")
        s = collapseSpacedCjk(s)
        let resTitle = replaceRegex("\\s+", in: s, with: " ").trimmingCharacters(in: CharacterSet(charactersIn: " -_.：:·(（"))
        let withoutCh = replaceRegex(channelPrefixPattern, in: resTitle, with: "").trimmingCharacters(in: CharacterSet(charactersIn: " -_.：:·(（"))
        return withoutCh.count >= 2 ? withoutCh : resTitle
    }

    private static func cleanFolderCandidate(_ folderName: String, isTv: Bool) -> String {
        let rawTrim = folderName.trimmingCharacters(in: .whitespacesAndNewlines)
        var s = rawTrim
        s = replaceRegex("^[A-Za-z]\\s+(?=[\\u4e00-\\u9fa5《\\[【])", in: s, with: "", caseInsensitive: false)
        s = replaceRegex("《([^》]+)》", in: s, with: "$1 ")
        s = replaceRegex("\\[[^\\]]*\\]|【[^】]*】|「[^」]*」|『[^』]*』", in: s, with: " ")
        s = replaceRegex("[\\(（]\\s*(19[4-9]\\d|20[0-3]\\d)(?:-\\d{1,2})?\\s*[\\)）].*$", in: s, with: "")
        s = replaceRegex("[\\(（][^\\)）]*(已更新|全\\d+集|共\\d+集|全\\d+季|共\\d+季|全?\\d+-\\d+季|4k|1080|1020|hdr|未删减|修复|字幕|弹幕)[^\\)）]*[\\)）]", in: s, with: " ")
        s = stripTechnicalTags(s)
        s = replaceRegex("(?<=\\S)\\s*(?<!\\d)(19[4-9]\\d|20[0-3]\\d)(?!\\d).*$", in: s, with: "").trimmingCharacters(in: .whitespacesAndNewlines)
        if isTv {
            s = replaceRegex("[\\s·:：\\-]*(?:第\\s*(?:\\d{1,2}|[一二三四五六七八九十]+)\\s*季|Season\\s*\\d{1,2}|S0?\\d{1,2})\\s*$", in: s, with: "")
        }
        s = replaceRegex("[._]+", in: s, with: " ")
        s = collapseSpacedCjk(s)
        var cleaned = replaceRegex("\\s+", in: s, with: " ").trimmingCharacters(in: CharacterSet(charactersIn: " -_.：:·(（"))
        let withoutCh = replaceRegex(channelPrefixPattern, in: cleaned, with: "").trimmingCharacters(in: CharacterSet(charactersIn: " -_.：:·(（"))
        if withoutCh.count >= 2 { cleaned = withoutCh }
        if cleaned.count < 2 || isTechnicalOrEditionOnly(cleaned) {
            let fromBracket = extractTitleFromBrackets(rawTrim)
            if fromBracket.count >= 2 {
                var b = stripTechnicalTags(fromBracket)
                b = replaceRegex("(?<=\\S)\\s*(?<!\\d)(19[4-9]\\d|20[0-3]\\d)(?!\\d).*$", in: b, with: "").trimmingCharacters(in: .whitespacesAndNewlines)
                if isTv {
                    b = replaceRegex("[\\s·:：\\-]*(?:第\\s*(?:\\d{1,2}|[一二三四五六七八九十]+)\\s*季|Season\\s*\\d{1,2}|S0?\\d{1,2})\\s*$", in: b, with: "")
                }
                b = collapseSpacedCjk(replaceRegex("[._]+", in: b, with: " "))
                b = replaceRegex("\\s+", in: b, with: " ").trimmingCharacters(in: CharacterSet(charactersIn: " -_.：:·(（"))
                if b.count >= 2 { return b }
            }
        }
        return cleaned
    }

    public static func normalizeKey(_ s: String) -> String {
        let lower = stripCjkAntiCensorSeparators(s).lowercased()
        return replaceRegex("[\\s\\p{P}\\p{S}丨丶丿乀乁乚乛亅]+", in: lower, with: "")
    }

    private static func dirOf(_ path: String) -> String {
        dirOfRaw(path).lowercased()
    }

    private static func dirOfRaw(_ path: String) -> String {
        guard let idx = path.lastIndex(of: "/") else { return "" }
        return String(path[..<idx])
    }

    private static func attachSubtitlesByPath(_ items: inout [MediaItem], subs: [QuarkFileEntry]) {
        guard !subs.isEmpty else { return }
        var subsByDir: [String: [QuarkFileEntry]] = [:]
        for sub in subs {
            let d = dirOf(sub.path).lowercased()
            subsByDir[d, default: []].append(sub)
        }

        for i in 0..<items.count {
            var matched: [QuarkFileEntry] = []
            var seen: Set<String> = []

            var videoDirs: Set<String> = []
            var parentDirs: Set<String> = []
            var dirs: Set<String> = []
            for f in items[i].files {
                let d = dirOf(f.path).lowercased()
                videoDirs.insert(d)
                dirs.insert(d)
                let prefix = d == "/" ? "" : d
                dirs.insert(prefix + "/sub")
                dirs.insert(prefix + "/subs")
                dirs.insert(prefix + "/subtitles")
                dirs.insert(prefix + "/subtitle")
                dirs.insert(prefix + "/字幕")
                if !d.isEmpty && d != "/" {
                    let parent = dirOf(d)
                    dirs.insert(parent)
                    if !parent.isEmpty && parent != "/" { parentDirs.insert(parent) }
                    let pPrefix = parent == "/" ? "" : parent
                    dirs.insert(pPrefix + "/sub")
                    dirs.insert(pPrefix + "/subs")
                    dirs.insert(pPrefix + "/subtitles")
                    dirs.insert(pPrefix + "/subtitle")
                    dirs.insert(pPrefix + "/字幕")
                }
            }
            let subFolderRe = try? NSRegularExpression(pattern: "(sub|字幕|外挂|特效|简繁|双语|srt|ass|sup|idx|vtt)", options: [.caseInsensitive])
            for dirKey in subsByDir.keys {
                if dirs.contains(dirKey) { continue }
                var matchedDir = videoDirs.contains(where: { vd in
                    vd != "/" && dirKey.hasPrefix((vd.hasSuffix("/") ? vd : vd + "/"))
                })
                if !matchedDir, let re = subFolderRe {
                    matchedDir = parentDirs.contains(where: { pd in
                        let pBase = pd.hasSuffix("/") ? pd : pd + "/"
                        if dirKey.hasPrefix(pBase) {
                            let rel = String(dirKey.dropFirst(pBase.count))
                            let firstSeg = rel.split(separator: "/").first.map(String.init) ?? rel
                            return re.firstMatch(in: firstSeg, range: NSRange(location: 0, length: (firstSeg as NSString).length)) != nil
                        }
                        return false
                    })
                }
                if !matchedDir, let re = subFolderRe {
                    let pDir = dirOf(dirKey)
                    let leaf = (dirKey as NSString).lastPathComponent
                    if dirs.contains(pDir) && re.firstMatch(in: leaf, range: NSRange(location: 0, length: (leaf as NSString).length)) != nil {
                        matchedDir = true
                    }
                }
                if matchedDir { dirs.insert(dirKey) }
            }

            for d in dirs {
                guard let list = subsByDir[d] else { continue }
                for sf in list {
                    if !seen.contains(sf.fid) {
                        seen.insert(sf.fid)
                        matched.append(sf)
                    }
                }
            }

            matched.sort {
                let sa = scoreSub($0.name), sb = scoreSub($1.name)
                return sa != sb ? sa > sb : ($0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending)
            }

            for (idx, sf) in matched.enumerated() {
                let ext = (sf.name as NSString).pathExtension.lowercased()
                items[i].subtitles.append(SubtitleTrack(
                    fid: sf.fid,
                    name: sf.name,
                    path: sf.path,
                    ext: ext,
                    isDefault: idx == 0,
                    provider: sf.provider.isEmpty ? "quark" : sf.provider,
                    pickCode: sf.pickCode
                ))
            }
            if let first = items[i].subtitles.first {
                items[i].defaultSubtitle = first.fid
            }
        }
    }

    private static func scoreSub(_ name: String) -> Int {
        let s = name.lowercased()
        var score = 0
        if s.contains("双语") || s.contains("中英") || s.contains("简英") || s.contains("chs&eng") || s.contains("chs.eng") { score += 40 }
        else if s.contains("简体") || s.contains("chs") || s.contains(".sc.") || s.contains("zh") || s.contains("中文") { score += 25 }
        if s.hasSuffix(".ass") || s.hasSuffix(".ssa") { score += 10 }
        else if s.hasSuffix(".srt") || s.hasSuffix(".vtt") { score += 5 }
        return score
    }

    private static let subLangSuffixPat = "(?:[.\\-_ ](?:zh(?:-cn|-tw|-hans|-hant)?|chs|cht|sc|tc|cn|gb|big5|chi|zho|cmn|en|eng|jp|jpn|kor|bilingual|dual|default|forced|sdh|简体|繁体|简中|繁中|双语|中英|简英|繁英|中文|特效))+$"

    private static func parseCnOrNumInt(_ raw: String, maxVal: Int) -> Int? {
        let t = raw.trimmingCharacters(in: .whitespaces)
        guard !t.isEmpty else { return nil }
        if let n = Int(t) { return (1...maxVal).contains(n) ? n : nil }
        let digits: [Character: Int] = ["零": 0, "〇": 0, "一": 1, "二": 2, "两": 2, "三": 3, "四": 4, "五": 5, "六": 6, "七": 7, "八": 8, "九": 9]
        var total = 0
        var cur = 0
        for ch in t {
            if ch == "十" {
                total += (cur > 0 ? cur : 1) * 10
                cur = 0
            } else if ch == "百" {
                total += (cur > 0 ? cur : 1) * 100
                cur = 0
            } else if let d = digits[ch] {
                cur = d
            } else {
                return nil
            }
        }
        total += cur
        return (1...maxVal).contains(total) ? total : nil
    }

    private static func extractSubSeasonEpisode(_ sub: SubtitleTrack) -> (Int?, Int?) {
        let stem = (sub.name as NSString).deletingPathExtension
        let ns = stem as NSString
        var cleanStem = stem
        if let re = try? NSRegularExpression(pattern: subLangSuffixPat, options: [.caseInsensitive]) {
            cleanStem = re.stringByReplacingMatches(in: stem, range: NSRange(location: 0, length: ns.length), withTemplate: "").trimmingCharacters(in: .whitespaces)
        }
        var season: Int?
        var ep: Int?

        let sePatterns = [
            "(?:^|[^a-zA-Z0-9])S0?(\\d{1,2})[\\s._\\-x]*E[Pp]?0?(\\d{1,3})(?!\\d)",
            "(?:^|[^a-zA-Z0-9])(\\d{1,2})[xX]0?(\\d{1,3})(?!\\d)"
        ]
        for pat in sePatterns {
            if let re = try? NSRegularExpression(pattern: pat, options: [.caseInsensitive]),
               let m = re.firstMatch(in: stem, range: NSRange(location: 0, length: ns.length)) {
                season = Int(ns.substring(with: m.range(at: 1)))
                ep = Int(ns.substring(with: m.range(at: 2)))
                break
            }
        }
        let sOnlyPat = "(?:(?:^|[^a-zA-Z0-9])(?:S|Season[\\s._\\-]*)0?(\\d{1,2})(?=$|[^a-zA-Z0-9])|第\\s*([一二三四五六七八九十\\d]{1,2})\\s*季)"
        let eOnlyPat = "(?:(?:^|[^a-zA-Z0-9])E[Pp]?0?(\\d{1,3})(?!\\d)|第\\s*([零〇一二三四五六七八九十百\\d]{1,4})\\s*[集话話期回])"
        if season == nil && ep == nil {
            if let re = try? NSRegularExpression(pattern: sOnlyPat, options: [.caseInsensitive]),
               let m = re.firstMatch(in: stem, range: NSRange(location: 0, length: ns.length)) {
                let g1 = m.range(at: 1).location != NSNotFound ? ns.substring(with: m.range(at: 1)) : ""
                let g2 = m.range(at: 2).location != NSNotFound ? ns.substring(with: m.range(at: 2)) : ""
                season = parseCnOrNumInt(!g1.isEmpty ? g1 : g2, maxVal: 40)
            }
            if let re = try? NSRegularExpression(pattern: eOnlyPat, options: [.caseInsensitive]),
               let m = re.firstMatch(in: stem, range: NSRange(location: 0, length: ns.length)) {
                for g in 1...2 {
                    if m.range(at: g).location != NSNotFound {
                        ep = parseCnOrNumInt(ns.substring(with: m.range(at: g)), maxVal: 1999)
                        break
                    }
                }
            }
        }
        if !sub.path.isEmpty {
            let dir = dirOf(sub.path)
            let dns = dir as NSString
            if season == nil,
               let re = try? NSRegularExpression(pattern: sOnlyPat, options: [.caseInsensitive]),
               let m = re.firstMatch(in: dir, range: NSRange(location: 0, length: dns.length)) {
                let g1 = m.range(at: 1).location != NSNotFound ? dns.substring(with: m.range(at: 1)) : ""
                let g2 = m.range(at: 2).location != NSNotFound ? dns.substring(with: m.range(at: 2)) : ""
                season = parseCnOrNumInt(!g1.isEmpty ? g1 : g2, maxVal: 40)
            }
            if ep == nil {
                let leafDir = (dir as NSString).lastPathComponent
                let lns = leafDir as NSString
                for pat in sePatterns {
                    if let re = try? NSRegularExpression(pattern: pat, options: [.caseInsensitive]),
                       let md = re.firstMatch(in: leafDir, range: NSRange(location: 0, length: lns.length)) {
                        if season == nil { season = Int(lns.substring(with: md.range(at: 1))) }
                        ep = Int(lns.substring(with: md.range(at: 2)))
                        break
                    }
                }
                if ep == nil,
                   let re = try? NSRegularExpression(pattern: eOnlyPat, options: [.caseInsensitive]),
                   let med = re.firstMatch(in: leafDir, range: NSRange(location: 0, length: lns.length)) {
                    for g in 1...2 {
                        if med.range(at: g).location != NSNotFound {
                            ep = parseCnOrNumInt(lns.substring(with: med.range(at: g)), maxVal: 1999)
                            break
                        }
                    }
                }
            }
        }
        let cns = cleanStem as NSString
        if ep == nil, let re = try? NSRegularExpression(pattern: "[\\[\\(【]\\s*0?(\\d{1,3})(?:v\\d)?\\s*[\\]\\)】]", options: [.caseInsensitive]) {
            let matches = re.matches(in: cleanStem, range: NSRange(location: 0, length: cns.length))
            for m in matches.reversed() {
                if let n = Int(cns.substring(with: m.range(at: 1))),
                   (1...999).contains(n), ![264, 265, 480, 576, 720].contains(n) {
                    ep = n
                    break
                }
            }
        }
        if ep == nil, let re = try? NSRegularExpression(pattern: "(?:^|[\\s._\\-])0?(\\d{1,3})(?:v\\d)?$", options: [.caseInsensitive]),
           let tm = re.firstMatch(in: cleanStem, range: NSRange(location: 0, length: cns.length)),
           let n = Int(cns.substring(with: tm.range(at: 1))),
           (1...999).contains(n), ![264, 265, 480, 576, 720].contains(n) {
            ep = n
        }
        return (season, ep)
    }

    public static func scoreSubtitleForFile(_ sub: SubtitleTrack, file: MediaFile?, isTv: Bool) -> Int {
        let sStem = (sub.name as NSString).deletingPathExtension.lowercased()
        var sCleanStem = sStem
        if let re = try? NSRegularExpression(pattern: subLangSuffixPat, options: [.caseInsensitive]) {
            sCleanStem = re.stringByReplacingMatches(in: sStem, range: NSRange(location: 0, length: (sStem as NSString).length), withTemplate: "").trimmingCharacters(in: .whitespaces)
        }

        var score = scoreSub(sub.name)
        guard let file = file else { return score }
        let vStem = (file.name as NSString).deletingPathExtension.lowercased()

        var exactStemMatch = false
        if vStem.count >= 4 && (sCleanStem == vStem || sStem == vStem || sStem.hasPrefix(vStem + ".") || sStem.hasPrefix(vStem + "_") || sStem.hasPrefix(vStem + "-")) {
            score += 1200
            exactStemMatch = true
        } else if vStem.count >= 10 && sCleanStem.count >= 10 && (sCleanStem.hasPrefix(vStem) || vStem.hasPrefix(sCleanStem)) {
            score += 850
            exactStemMatch = true
        }

        if !sub.path.isEmpty && !file.path.isEmpty {
            let vDir = dirOf(file.path).lowercased()
            let sDir = dirOf(sub.path).lowercased()
            if vDir == sDir { score += 140 }
            else if sDir.hasPrefix(vDir + "/") { score += 110 }
        }

        if isTv, let targetEp = file.episode {
            let (subSeason, subEp) = extractSubSeasonEpisode(sub)
            let targetSeason = file.season ?? 1
            if let ss = subSeason {
                if ss != targetSeason { score -= 10000 }
                else { score += 320 }
            }
            if let se = subEp {
                if se == targetEp { score += 520 }
                else { score -= 10000 }
            } else if !exactStemMatch {
                score -= 400
            }
        }
        return score
    }

    public static func pickBestSubtitleForFile(_ subs: [SubtitleTrack], file: MediaFile?, isTv: Bool) -> SubtitleTrack? {
        guard !subs.isEmpty else { return nil }
        var best: SubtitleTrack?
        var bestScore = Int.min
        for s in subs {
            let sc = scoreSubtitleForFile(s, file: file, isTv: isTv)
            if sc > bestScore {
                bestScore = sc
                best = s
            }
        }
        if isTv, file?.episode != nil {
            return bestScore >= 450 ? best : nil
        }
        if let b = best, bestScore > 0 { return b }
        return subs.first(where: { $0.isDefault }) ?? subs.first
    }

    public static func sortSubtitlesForFile(_ subs: [SubtitleTrack], file: MediaFile?, isTv: Bool) -> [SubtitleTrack] {
        subs.sorted { a, b in
            let sa = scoreSubtitleForFile(a, file: file, isTv: isTv)
            let sb = scoreSubtitleForFile(b, file: file, isTv: isTv)
            return sa != sb ? sa > sb : (a.name.localizedCaseInsensitiveCompare(b.name) == .orderedAscending)
        }
    }

    /* ==================== Movie Series / Franchise Collection Grouping ==================== */

    private static let genericCollectionStopStems: Set<String> = [
        "我的", "我们", "一个", "世界", "中国", "大话", "最后的", "关于", "爱在", "重返", "再见", "你好", "寻找", "逃离", "走进", "回到",
        "超越", "少年", "爱情", "死亡", "生命", "时间", "人间", "秘密", "黑色", "白色", "红色", "蓝色", "金色", "暗黑", "电影", "合集",
        "系列", "全集", "精选", "经典", "高分", "奥斯卡", "豆瓣", "欧美", "华语", "日韩", "科幻", "动作", "喜剧", "恐怖", "悬疑", "动画",
        "the", "movie", "movies", "film", "films", "collection", "series", "trilogy", "saga", "boxset"
    ]

    private static let folderSeriesHintPattern = "(系列|合集|全集|三部曲|四部曲|五部曲|六部曲|七部曲|八部曲|宇宙|Collection|Trilogy|Saga|Series|Franchise|Anthology|Boxset)"
    private static let genericCategoryFolderPattern = "^(?:电影|影片|剧集|电视剧|动漫|动画|动画电影|科幻|科幻电影|动作|动作电影|喜剧|恐怖|悬疑|纪录片|华语|华语电影|欧美|欧美电影|日韩|日韩电影|高分|高分电影|经典|经典电影|奥斯卡|豆瓣.*|top\\s*\\d+|4k.*|1080p.*|蓝光.*|原盘.*|remux.*|电影合集|电影系列|影视|影视库|影视合集|资源|收藏|精选|未分类|夸克全部文件|115\\s*全部文件|全部文件|我的网盘|来自[:：].*|movies?|films?|videos?|downloads?|share|collections?|series)$"
    private static let sequelSuffixPattern = "(?:\\s*(?:第[一二三四五六七八九十\\d]{1,2}[部集章回]|Part\\s*(?:\\d{1,2}|[IVX]{1,4})|Chapter\\s*(?:\\d{1,2}|[IVX]{1,4})|Episode\\s*(?:\\d{1,2}|[IVX]{1,4})|Vol\\.?\\s*\\d{1,2}|前篇|后篇|中篇|终章|最终章|终结篇|上集|下集|上部|下部|外传|前传|续集|番外篇?)|\\s+[IVX]{1,4}|\\s+(?:19|20)\\d{2}|(?<=[\\u4e00-\\u9fa5])(?:19|20)\\d{2}|\\s*\\d{1,2})\\s*$"
    private static let chapterArcSuffixPattern = "(?:\\s*(?:新剧场版|剧场版|电影版|完结篇|特别篇|番外篇|外传|前篇|后篇|上篇|下篇|终章|最终章|重制版|重启版|前传|OVA|SP))+$"
    private static let spaceSubtitleChapterStartPattern = "^(?:新剧场版|剧场版|电影版|完结篇|特别篇|番外篇|外传|前篇|后篇|上篇|下篇|终章|最终章|重制版|重启版|前传|特别行动|圣诞特别篇|第[一二三四五六七八九十\\d]+[部季章回篇]|\\d+(?:\\b|[^年])|[IVX]+\\b|Part\\b|Vol\\b|Chapter\\b|OVA\\b|SP\\b)"

    private static func stripSequelAndChapter(_ s: String) -> String {
        var cur = s.trimmingCharacters(in: .whitespacesAndNewlines)
        for _ in 0..<3 {
            var next = regexReplace(cur, pattern: sequelSuffixPattern, with: "").trimmingCharacters(in: .whitespaces)
            next = regexReplace(next, pattern: chapterArcSuffixPattern, with: "").trimmingCharacters(in: .whitespaces)
            if next == cur || !isValidSeriesStem(next) { break }
            cur = next
        }
        return cur
    }

    private static func regexReplace(_ text: String, pattern: String, with template: String = "") -> String {
        guard let re = try? NSRegularExpression(pattern: pattern, options: [.caseInsensitive]) else { return text }
        return re.stringByReplacingMatches(in: text, range: NSRange(location: 0, length: (text as NSString).length), withTemplate: template)
    }

    private static func regexMatches(_ text: String, pattern: String) -> Bool {
        guard let re = try? NSRegularExpression(pattern: pattern, options: [.caseInsensitive]) else { return false }
        return re.firstMatch(in: text, range: NSRange(location: 0, length: (text as NSString).length)) != nil
    }

    private static func cleanSeriesFolderName(_ folder: String) -> String {
        var s = folder.trimmingCharacters(in: .whitespacesAndNewlines)
        s = regexReplace(s, pattern: "\\[[^\\]]*\\]|【[^】]*】|\\([^)]*\\)|（[^）]*）", with: " ")
        s = regexReplace(s, pattern: "(?:4K|2160P|1080P|720P|HDR\\d*|DV|杜比视界|蓝光|原盘|Remux|高码率|国英双语|国粤双语|中英双字|特效字幕|未删减版?|收藏版|全\\d+部|\\d{4}\\s*[-–~至]\\s*\\d{4})", with: " ")
        return regexReplace(s, pattern: "[\\s._\\-]+", with: " ").trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private static func isValidSeriesStem(_ stem: String) -> Bool {
        let trimmed = stem.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty { return false }
        let norm = normalizeKey(trimmed)
        if norm.isEmpty { return false }
        if genericCollectionStopStems.contains(trimmed.lowercased()) || genericCollectionStopStems.contains(norm) { return false }
        if hasCjk(trimmed) {
            let cjkCount = trimmed.unicodeScalars.filter { $0.value >= 0x4E00 && $0.value <= 0x9FFF }.count
            return cjkCount >= 2
        }
        return norm.count >= 4 && !norm.allSatisfy(\.isNumber)
    }

    private static func extractExplicitFolderSeriesName(_ movie: MediaItem) -> String {
        let rawPath = !movie.sourcePath.isEmpty ? movie.sourcePath : (movie.files.first?.path ?? "")
        guard !rawPath.isEmpty else { return "" }
        let segs = rawPath.replacingOccurrences(of: "\\", with: "/").split(separator: "/").map(String.init).filter { !$0.isEmpty }
        var end = segs.count
        if end > 0 && isVideoOrDisc(segs[end - 1]) { end -= 1 }
        var i = end - 1
        let minIdx = max(0, end - 3)
        while i >= minIdx {
            let seg = segs[i].trimmingCharacters(in: .whitespacesAndNewlines)
            if !seg.isEmpty && !regexMatches(seg, pattern: genericCategoryFolderPattern) && !isTechnicalOrEditionOnly(seg) {
                if regexMatches(seg, pattern: folderSeriesHintPattern) {
                    let cleaned = cleanSeriesFolderName(seg)
                    let baseCheck = regexReplace(cleaned, pattern: folderSeriesHintPattern, with: "").trimmingCharacters(in: .whitespaces)
                    if isValidSeriesStem(baseCheck) { return cleaned }
                }
            }
            i -= 1
        }
        return ""
    }

    private static func extractTitleSeriesStem(_ movie: MediaItem) -> String {
        var cur = movie.displayTitle.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cur.isEmpty else { return "" }
        for _ in 0..<2 {
            let stripped = regexReplace(cur, pattern: "\\s*(?:\\([^)]*\\)|（[^）]*）|\\[[^\\]]*\\]|【[^】]*】)\\s*$", with: "").trimmingCharacters(in: .whitespaces)
            if stripped.count >= 2 { cur = stripped }
        }
        if let idx = cur.firstIndex(where: { $0 == ":" || $0 == "：" }) {
            let beforeColon = String(cur[..<idx]).trimmingCharacters(in: .whitespaces)
            if beforeColon.count >= 2 {
                let afterStrip = stripSequelAndChapter(beforeColon)
                if isValidSeriesStem(afterStrip) { return afterStrip }
                if isValidSeriesStem(beforeColon) { return beforeColon }
            }
        }
        let noSeq = stripSequelAndChapter(cur)
        if noSeq != cur && isValidSeriesStem(noSeq) { return noSeq }

        if hasCjk(cur),
           let wsRe = try? NSRegularExpression(pattern: "\\s+"),
           let wm = wsRe.firstMatch(in: cur, range: NSRange(cur.startIndex..., in: cur)),
           let wr = Range(wm.range, in: cur) {
            let rawHead = String(cur[..<wr.lowerBound]).trimmingCharacters(in: .whitespaces)
            let rest = String(cur[wr.upperBound...]).trimmingCharacters(in: .whitespaces)
            if rawHead.count >= 2 {
                let head = stripSequelAndChapter(rawHead)
                let cjkCount = head.unicodeScalars.filter { $0.value >= 0x4E00 && $0.value <= 0x9FFF }.count
                if isValidSeriesStem(head) && (cjkCount >= 3 || (cjkCount >= 2 && regexMatches(rest, pattern: spaceSubtitleChapterStartPattern))) {
                    return head
                }
            }
        }

        if let re = try? NSRegularExpression(pattern: "^([\\u4e00-\\u9fa5·]{2,14})[与之]"),
           let m = re.firstMatch(in: cur, range: NSRange(location: 0, length: (cur as NSString).length)) {
            let prefix = (cur as NSString).substring(with: m.range(at: 1)).trimmingCharacters(in: .whitespaces)
            if isValidSeriesStem(prefix) { return prefix }
        }
        return isValidSeriesStem(cur) ? cur : ""
    }

    public static func buildLibraryDisplayEntries(_ filtered: [MediaItem], groupMovieCollections: Bool) -> [LibraryDisplayEntry] {
        guard !filtered.isEmpty else { return [] }
        if !groupMovieCollections {
            return filtered.map { LibraryDisplayEntry(item: $0, collection: nil) }
        }

        var metaColGroups: [String: [MediaItem]] = [:]
        var metaColLabels: [String: String] = [:]
        var folderGroups: [String: [MediaItem]] = [:]
        var folderLabels: [String: String] = [:]
        var stemGroups: [String: [MediaItem]] = [:]
        var stemLabels: [String: String] = [:]

        var itemMetaColKey: [String: String] = [:]
        var itemFolderKey: [String: String] = [:]
        var itemStemKey: [String: String] = [:]

        for it in filtered where it.kind != "tv" {
            let rawMetaCol = it.meta?.collectionName.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            if !rawMetaCol.isEmpty {
                let cleanedCol = cleanSeriesFolderName(rawMetaCol)
                let baseColRaw = regexReplace(cleanedCol, pattern: folderSeriesHintPattern, with: "").trimmingCharacters(in: .whitespaces)
                let baseCol = baseColRaw.isEmpty ? cleanedCol : baseColRaw
                let mk = normalizeKey(baseCol)
                if !mk.isEmpty {
                    itemMetaColKey[it.id] = mk
                    metaColGroups[mk, default: []].append(it)
                    if metaColLabels[mk] == nil {
                        metaColLabels[mk] = regexMatches(cleanedCol, pattern: folderSeriesHintPattern) ? cleanedCol : "\(baseCol) 系列"
                    }
                }
            }
            let fName = extractExplicitFolderSeriesName(it)
            if !fName.isEmpty {
                let fBase = regexReplace(fName, pattern: folderSeriesHintPattern, with: "").trimmingCharacters(in: .whitespaces)
                let fk = normalizeKey(fBase.isEmpty ? fName : fBase)
                if !fk.isEmpty {
                    itemFolderKey[it.id] = fk
                    folderGroups[fk, default: []].append(it)
                    if folderLabels[fk] == nil { folderLabels[fk] = fName }
                }
            }
            let stem = extractTitleSeriesStem(it)
            if !stem.isEmpty {
                let sk = normalizeKey(stem)
                if !sk.isEmpty {
                    itemStemKey[it.id] = sk
                    stemGroups[sk, default: []].append(it)
                    if let prev = stemLabels[sk] {
                        if stem.count < prev.count { stemLabels[sk] = stem }
                    } else {
                        stemLabels[sk] = stem
                    }
                }
            }
        }

        var collectionsByKey: [String: [MediaItem]] = [:]
        var collectionTitle: [String: String] = [:]
        var itemToColKey: [String: String] = [:]

        for it in filtered where it.kind != "tv" {
            var chosenKey: String?
            var chosenLabel: String?
            if let mk = itemMetaColKey[it.id], (metaColGroups[mk]?.count ?? 0) >= 2 {
                chosenKey = "col:" + mk
                chosenLabel = metaColLabels[mk] ?? mk
            } else if let fk = itemFolderKey[it.id], (folderGroups[fk]?.count ?? 0) >= 2 {
                chosenKey = "col:" + fk
                chosenLabel = folderLabels[fk] ?? fk
            } else if let sk = itemStemKey[it.id], (metaColGroups[sk]?.count ?? 0) >= 2 {
                chosenKey = "col:" + sk
                chosenLabel = metaColLabels[sk] ?? sk
            } else if let sk = itemStemKey[it.id], (stemGroups[sk]?.count ?? 0) >= 2 {
                if (folderGroups[sk]?.count ?? 0) >= 2 {
                    chosenKey = "col:" + sk
                    chosenLabel = folderLabels[sk] ?? sk
                } else {
                    let lbl = stemLabels[sk] ?? sk
                    chosenKey = "col:" + sk
                    chosenLabel = regexMatches(lbl, pattern: folderSeriesHintPattern) ? lbl : "\(lbl) 系列"
                }
            }
            if let ck = chosenKey, let cl = chosenLabel {
                collectionsByKey[ck, default: []].append(it)
                if collectionTitle[ck] == nil { collectionTitle[ck] = cl }
                itemToColKey[it.id] = ck
            }
        }

        // Prefix Absorption Pass: merge remaining ungrouped movies matching an existing 2+ movie collection stem
        let activeCols: [(String, String)] = collectionsByKey.compactMap { entry in
            guard entry.value.count >= 2 else { return nil }
            let rawTitle = collectionTitle[entry.key] ?? ""
            let baseStem = regexReplace(rawTitle, pattern: folderSeriesHintPattern, with: "").trimmingCharacters(in: .whitespaces)
            return isValidSeriesStem(baseStem) ? (baseStem, entry.key) : nil
        }.sorted { $0.0.count > $1.0.count }

        if !activeCols.isEmpty {
            let chapterBoundaryRe = "^(?:新?剧场版|电影版|完结篇|特别篇|番外篇|外传|前篇|后篇|上篇|下篇|终章|最终章|前传)"
            for it in filtered where it.kind != "tv" && itemToColKey[it.id] == nil {
                let title = it.displayTitle.trimmingCharacters(in: .whitespacesAndNewlines)
                for (stem, colKey) in activeCols {
                    if title.count <= stem.count { continue }
                    if !title.lowercased().hasPrefix(stem.lowercased()) { continue }
                    let rem = String(title.dropFirst(stem.count))
                    guard let c0 = rem.first else { continue }
                    let boundaryOk = c0.isWhitespace || c0 == ":" || c0 == "：" || c0 == "·" || c0 == "-" || c0 == "_" ||
                        c0.isNumber || c0 == "之" || c0 == "与" || regexMatches(rem, pattern: chapterBoundaryRe)
                    if boundaryOk {
                        collectionsByKey[colKey, default: []].append(it)
                        itemToColKey[it.id] = colKey
                        break
                    }
                }
            }
        }

        var finalCollections: [String: MovieCollection] = [:]
        for (key, list) in collectionsByKey where list.count >= 2 {
            let sorted = list.sorted { a, b in
                let ya = a.displayYear ?? 9999
                let yb = b.displayYear ?? 9999
                return ya != yb ? ya < yb : (a.displayTitle.localizedCaseInsensitiveCompare(b.displayTitle) == .orderedAscending)
            }
            finalCollections[key] = MovieCollection(id: key, title: collectionTitle[key] ?? "系列合集", items: sorted)
        }

        var emitted: Set<String> = []
        var out: [LibraryDisplayEntry] = []
        for it in filtered {
            if let ck = itemToColKey[it.id], let col = finalCollections[ck] {
                if emitted.insert(col.id).inserted {
                    out.append(LibraryDisplayEntry(item: nil, collection: col))
                }
            } else {
                out.append(LibraryDisplayEntry(item: it, collection: nil))
            }
        }
        return out
    }
}
