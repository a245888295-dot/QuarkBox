import Foundation

public struct OnlineSubtitleCandidate: Identifiable, Equatable, Sendable {
    public var id: String { url }
    public var name: String
    public var simpleName: String
    public var url: String
    public var ext: String
    public var language: String
    public var source: String
    public var durationSec: Double
    public var apiScore: Int
    public var score: Int

    public init(
        name: String,
        url: String,
        ext: String,
        language: String,
        source: String,
        simpleName: String = "",
        durationSec: Double = 0.0,
        apiScore: Int = 0,
        score: Int = 0
    ) {
        self.name = name
        self.simpleName = simpleName
        self.url = url
        self.ext = ext
        self.language = language
        self.source = source
        self.durationSec = durationSec
        self.apiScore = apiScore
        self.score = score
    }
}

public struct SubtitleTimelineReport {
    public var cueCount: Int = 0
    public var firstCueSec: Double = 0.0
    public var lastCueSec: Double = 0.0
    public var isValid: Bool = false
    public var probeTimesSec: [Double] = []

    public init(
        cueCount: Int = 0,
        firstCueSec: Double = 0.0,
        lastCueSec: Double = 0.0,
        isValid: Bool = false,
        probeTimesSec: [Double] = []
    ) {
        self.cueCount = cueCount
        self.firstCueSec = firstCueSec
        self.lastCueSec = lastCueSec
        self.isValid = isValid
        self.probeTimesSec = probeTimesSec
    }
}

public enum OnlineSubtitleService {
    private static let allowedExts: Set<String> = ["srt", "ass", "ssa", "vtt"]
    private static let knownGroups = ["SPARKS", "FGT", "HDH", "WIKI", "CMCT", "FRDS", "CHD", "MTEAM", "NTB", "FLUX", "EVO", "RARBG", "YTS", "SWTYBLZ", "AMIABLE", "GECKOS", "HDBITS"]

    private static let session: URLSession = {
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 8
        cfg.timeoutIntervalForResource = 12
        return URLSession(configuration: cfg)
    }()

    private static func regexReplace(_ text: String, _ pattern: String, with replacement: String = "", options: NSRegularExpression.Options = []) -> String {
        guard let re = try? NSRegularExpression(pattern: pattern, options: options) else { return text }
        let range = NSRange(text.startIndex..., in: text)
        return re.stringByReplacingMatches(in: text, options: [], range: range, withTemplate: replacement)
    }

    private static func regexMatches(_ text: String, _ pattern: String, options: NSRegularExpression.Options = []) -> [[String]] {
        guard let re = try? NSRegularExpression(pattern: pattern, options: options) else { return [] }
        let range = NSRange(text.startIndex..., in: text)
        return re.matches(in: text, options: [], range: range).map { m in
            (0..<m.numberOfRanges).map { idx in
                let r = m.range(at: idx)
                if r.location != NSNotFound, let sr = Range(r, in: text) {
                    return String(text[sr])
                }
                return ""
            }
        }
    }

    private static func regexHasMatch(_ text: String, _ pattern: String, options: NSRegularExpression.Options = []) -> Bool {
        guard let re = try? NSRegularExpression(pattern: pattern, options: options) else { return false }
        let range = NSRange(text.startIndex..., in: text)
        return re.firstMatch(in: text, options: [], range: range) != nil
    }

    private static func fetchData(_ urlString: String, ua: String = "", referer: String = "", cookie: String = "") async -> Data? {
        guard let url = URL(string: urlString) else { return nil }
        var req = URLRequest(url: url)
        req.setValue(ua.isEmpty ? "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36" : ua, forHTTPHeaderField: "User-Agent")
        if !referer.isEmpty { req.setValue(referer, forHTTPHeaderField: "Referer") }
        if !cookie.isEmpty { req.setValue(cookie, forHTTPHeaderField: "Cookie") }
        guard let (data, resp) = try? await session.data(for: req),
              let http = resp as? HTTPURLResponse,
              (200...299).contains(http.statusCode),
              !data.isEmpty else {
            return nil
        }
        return data
    }

    public static func expandChineseAlias(_ title: String) -> String {
        var s = title.trimmingCharacters(in: .whitespacesAndNewlines)
        if s.isEmpty { return s }
        for (k, v) in SharedRules.current.chineseAliasMap {
            if k == "复联" {
                s = regexReplace(s, "复联(?=[0-9一二三四\\s：:·]|$)", with: v)
            } else if k == "钢炼" {
                s = regexReplace(s, "钢炼(?=[0-9A-Za-z\\s：:·]|$)", with: v)
            } else if k == "权游" {
                s = regexReplace(s, "权游(?=[0-9一二三四五六七八\\s：:·]|$)", with: v)
            } else {
                s = s.replacingOccurrences(of: k, with: v)
            }
        }
        return s
    }

    public static func cleanFilenameForSubQuery(_ fileName: String) -> String {
        var stem = (fileName as NSString).deletingPathExtension
        stem = regexReplace(stem, "「[^」]*」|『[^』]*』|\\[[^\\]]*(?:压制|字幕|音轨|修复|高码|版)[^\\]]*\\]|【[^】]*】", with: " ")
        stem = regexReplace(stem, "[._]+", with: " ")
        stem = expandChineseAlias(stem)
        stem = regexReplace(stem, "\\s{2,}", with: " ").trimmingCharacters(in: .whitespacesAndNewlines)
        if stem.count > 60 {
            stem = regexReplace(stem, "\\b(?:x\\.?26[45]|h\\.?26[45]|hevc|avc|10bit|8bit|dts(?:-?hd)?|truehd|atmos|ddp[\\d.]*|aac[\\d.]*|flac|bluray|bdrip|remux|web-?dl|webrip)\\b.*$", with: "", options: .caseInsensitive)
                .trimmingCharacters(in: .whitespacesAndNewlines)
        }
        if stem.count > 60 {
            return String(stem.prefix(60)).trimmingCharacters(in: .whitespacesAndNewlines)
        }
        return stem
    }

    private static func buildSearchQueries(item: MediaItem?, file: MediaFile?) -> [String] {
        var queries: [String] = []
        var seen = Set<String>()
        func add(_ q: String) {
            let t = regexReplace(expandChineseAlias(q).trimmingCharacters(in: .whitespacesAndNewlines), "\\s{2,}", with: " ")
            if t.count >= 2 && seen.insert(t.lowercased()).inserted {
                queries.append(t)
            }
        }

        let cleanFile = cleanFilenameForSubQuery(file?.name ?? "")
        let isTv = item?.kind == "tv"
        let title = (item?.displayTitle.isEmpty == false ? item?.displayTitle : item?.title) ?? ""
        let origTitle = item?.meta?.originalTitle ?? ""

        if isTv, let ep = file?.episode {
            let s = max(1, file?.season ?? 1)
            let epTag = String(format: " S%02dE%02d", s, ep)
            if !cleanFile.isEmpty && regexHasMatch(cleanFile, "[Ss]\\d{1,2}\\s*[Ee]\\d{1,4}") {
                add(cleanFile)
            }
            if !origTitle.isEmpty { add(origTitle + epTag) }
            if !title.isEmpty { add(title + epTag) }
            if !cleanFile.isEmpty { add(cleanFile) }
        } else {
            if !cleanFile.isEmpty { add(cleanFile) }
            if !origTitle.isEmpty {
                if let yr = item?.year, !origTitle.contains(String(yr)) { add("\(origTitle) \(yr)") }
                add(origTitle)
            }
            if !title.isEmpty {
                if let yr = item?.year, title.count <= 12, !title.contains(String(yr)) { add("\(title) \(yr)") }
                add(title)
            }
        }
        return Array(queries.prefix(4))
    }

    private static func extractCandSeasonEpisode(_ name: String) -> (Int?, Int?)? {
        if let m = regexMatches(name, "[Ss](\\d{1,2})\\s*[Ee][Pp]?(\\d{1,4})").first, m.count >= 3 {
            return (Int(m[1]), Int(m[2]))
        }
        if let m = regexMatches(name, "(?:^|[\\s._\\-\\[\\(【])[Ee][Pp]?0*(\\d{1,3})(?:$|[\\s._\\-\\]\\)】\\u4e00-\\u9fa5])").first, m.count >= 2 {
            let ep = Int(m[1])
            let sm = regexMatches(name, "(?:^|[\\s._\\-\\[\\(])[Ss]0?(\\d{1,2})(?:$|[\\s._\\-\\]\\)])").first
            return (sm.flatMap { $0.count >= 2 ? Int($0[1]) : nil }, ep)
        }
        if let m = regexMatches(name, "第\\s*0*(\\d{1,4})\\s*[集话話期]").first, m.count >= 2 {
            let ep = Int(m[1])
            let sm = regexMatches(name, "第\\s*0*(\\d{1,2})\\s*季").first
            return (sm.flatMap { $0.count >= 2 ? Int($0[1]) : nil }, ep)
        }
        return nil
    }

    private static func normalizeSubExt(_ rawExt: String, name: String, url: String) -> String {
        let e1 = rawExt.trimmingCharacters(in: CharacterSet(charactersIn: ". ")).lowercased()
        if allowedExts.contains(e1) { return e1 }
        let e2 = (name as NSString).pathExtension.lowercased()
        if allowedExts.contains(e2) { return e2 }
        let cleanUrl = url.components(separatedBy: "?").first ?? url
        let e3 = (cleanUrl as NSString).pathExtension.lowercased()
        if allowedExts.contains(e3) { return e3 }
        return ""
    }

    private static func extractMovieSequelTokens(item: MediaItem?, file: MediaFile?) -> Set<String> {
        var tokens = Set<String>()
        let combined = [
            expandChineseAlias(item?.displayTitle ?? ""),
            expandChineseAlias(item?.title ?? ""),
            item?.meta?.originalTitle ?? "",
            expandChineseAlias(file?.name ?? "")
        ].joined(separator: " ")
        let matches = regexMatches(combined, "(?:^|[\\s._\\-:：\\(（\\[【])((?:19[6-9]\\d|20[0-3]\\d)|[2-9]|1\\d|(?:II|III|IV|VI|VII|VIII|IX))\\b", options: .caseInsensitive)
        for m in matches where m.count >= 2 {
            let t = m[1].trimmingCharacters(in: .whitespaces)
            if t.isEmpty { continue }
            if t == "264" || t == "265" || t == "10" || t == "5" || t == "7" ||
                (t == "4" && regexHasMatch(combined, "\\b4K\\b", options: .caseInsensitive) && !regexHasMatch(combined, "(?:复联|复仇者联盟|第?\\s*4\\s*部|\\s4(?:\\s|$|：|:))")) {
                continue
            }
            if regexHasMatch(t, "^(19[6-9]\\d|20[0-3]\\d)$") {
                let disp = "\(item?.displayTitle ?? "") \(item?.meta?.originalTitle ?? "")"
                if disp.contains(t) { tokens.insert(t.lowercased()) }
            } else {
                tokens.insert(t.lowercased())
            }
        }
        if let yr = item?.year, (item?.displayTitle ?? "").contains(String(yr)) {
            tokens.insert(String(yr))
        }
        return tokens
    }

    private static func extractTitleMatchTokens(item: MediaItem?, file: MediaFile?) -> [String] {
        let combined = [
            expandChineseAlias(item?.displayTitle ?? ""),
            expandChineseAlias(item?.title ?? ""),
            item?.altTitle ?? "",
            item?.meta?.originalTitle ?? "",
            cleanFilenameForSubQuery(file?.name ?? "")
        ].joined(separator: " ").lowercased()
        let skip: Set<String> = ["1080p", "2160p", "720p", "x265", "x264", "h264", "h265", "web", "bluray"]
        var out: [String] = []
        var seen = Set<String>()
        for m in regexMatches(combined, "[\\u4e00-\\u9fa5]{2,}|[a-z0-9]{3,}") where !m.isEmpty {
            let tok = m[0]
            if !skip.contains(tok) && seen.insert(tok).inserted {
                out.append(tok)
            }
        }
        return out
    }

    private static func extractExplicitYears(_ text: String, titleSkipText: String) -> [Int] {
        var out: [Int] = []
        for m in regexMatches(text, "(?:^|[^0-9])(19[2-9]\\d|20[0-3]\\d)(?:$|[^0-9])") where m.count >= 2 {
            if let yr = Int(m[1]), !titleSkipText.contains(String(yr)), !out.contains(yr) {
                out.append(yr)
            }
        }
        return out
    }

    private static func extractMoviePartTokens(item: MediaItem?) -> [String] {
        let disp = expandChineseAlias(item?.displayTitle ?? item?.title ?? "")
        guard let m = regexMatches(disp, "(?:[：:]|\\b(?:新剧场版|剧场版|完结篇|特别篇|终章)\\b\\s*|\\s{1,})(.{2,})$").first, m.count >= 2 else {
            return []
        }
        let skip: Set<String> = ["完结篇", "剧场版", "新剧场版", "特别篇"]
        var out: [String] = []
        for tm in regexMatches(m[1], "[\\u4e00-\\u9fa5]{2,}|[A-Za-z0-9]{4,}") where !tm.isEmpty {
            let v = tm[0].lowercased()
            if !skip.contains(v) && !out.contains(v) { out.append(v) }
        }
        return out
    }

    private static func detectCutTag(_ s: String) -> String {
        let lo = s.lowercased()
        if regexHasMatch(lo, "(director'?s[\\s._\\-]*cut|directors[\\s._\\-]*cut|导演剪辑|导剪)") { return "directors" }
        if regexHasMatch(lo, "(\\bextended\\b|加长版)") { return "extended" }
        if regexHasMatch(lo, "(\\bunrated\\b|未分级)") { return "unrated" }
        if regexHasMatch(lo, "\\bimax\\b") { return "imax" }
        if regexHasMatch(lo, "(final[\\s._\\-]*cut|终极剪辑)") { return "finalcut" }
        return ""
    }

    private static func detectReleaseSource(_ s: String) -> String {
        let lo = s.lowercased()
        if regexHasMatch(lo, "(bluray|blu-ray|bdrip|remux|\\bbd\\b)") { return "bluray" }
        if regexHasMatch(lo, "(web-?dl|webrip|\\bweb\\b)") { return "web" }
        if regexHasMatch(lo, "\\bhdtv\\b") { return "hdtv" }
        return ""
    }

    private static func detectReleaseGroup(_ s: String) -> String {
        let up = s.uppercased()
        for g in knownGroups {
            if regexHasMatch(up, "(?:^|[^A-Z0-9])\(g)(?:$|[^A-Z0-9])") { return g }
        }
        if let m = regexMatches(s, "-([A-Za-z0-9]{2,14})(?:\\.[A-Za-z0-9]{2,4})?$").first, m.count >= 2 {
            let g = m[1].uppercased()
            if !["SRT", "ASS", "SSA", "VTT", "CHS", "CHT", "ENG", "CHN", "SC", "TC"].contains(g) { return g }
        }
        return ""
    }

    public static func scoreCandidate(
        _ c: OnlineSubtitleCandidate,
        item: MediaItem?,
        file: MediaFile?,
        videoDurationSec: Double = 0.0
    ) -> Int {
        guard !c.url.isEmpty && allowedExts.contains(c.ext.lowercased()) else { return -5000 }
        var score = 0
        let name = c.name
        let combinedCand = "\(name) \(c.simpleName)"
        let lowName = combinedCand.lowercased()
        let lang = c.language.lowercased()
        let isTv = item?.kind == "tv"

        if c.source == "115云字幕" { score += 400 }

        let rCfg = SharedRules.current
        if videoDurationSec > 180.0 && c.durationSec > 30.0 {
            if c.durationSec > videoDurationSec + rCfg.maxRuntimeOverSec || c.durationSec < videoDurationSec * rCfg.minRuntimeRatio {
                return -2000
            }
        }

        if isTv, let targetEp = file?.episode {
            let targetSeason = max(1, file?.season ?? 1)
            if let (candSeason, candEp) = extractCandSeasonEpisode(name) {
                if let ce = candEp, ce != targetEp { return -2000 }
                if let cs = candSeason, cs != targetSeason { return -2000 }
                if candSeason == targetSeason && candEp == targetEp {
                    score += 600
                } else if candEp == targetEp {
                    score += (targetSeason == 1 ? 380 : 280)
                }
            } else {
                score -= 220
            }
        } else {
            if let itemYear = item?.year {
                let titleWords = "\(item?.displayTitle ?? "") \(item?.meta?.originalTitle ?? "")"
                let candYears = extractExplicitYears(combinedCand, titleSkipText: titleWords)
                if !candYears.isEmpty {
                    let exactYr = candYears.contains(itemYear)
                    let closeYr = candYears.contains { abs($0 - itemYear) <= 1 }
                    if !exactYr && !closeYr { return -2000 }
                    if exactYr { score += rCfg.exactYearBonus }
                }
            }

            let orig = item?.meta?.originalTitle ?? ""
            let genericOrigWords: Set<String> = ["blade", "runner", "avengers", "resident", "fullmetal", "alchemist"]
            let seqTokens = extractMovieSequelTokens(item: item, file: file)
            if !seqTokens.isEmpty {
                let matchedSeq = seqTokens.contains { st in
                    regexHasMatch(combinedCand, "(?:^|[^0-9A-Za-z])" + NSRegularExpression.escapedPattern(for: st) + "(?:$|[^0-9A-Za-z])", options: .caseInsensitive)
                }
                let hasOrigKeyword = regexMatches(orig.lowercased(), "[a-z]{5,}")
                    .compactMap { $0.first }
                    .filter { !genericOrigWords.contains($0) }
                    .contains { lowName.contains($0) }
                if matchedSeq { score += 320 }
                else if hasOrigKeyword { score += 160 }
                else { score -= 550 }
            }

            let partTokens = extractMoviePartTokens(item: item)
            if !partTokens.isEmpty && c.source != "115云字幕" {
                let matchedPart = partTokens.contains { lowName.contains($0) }
                let matchedOrigWord = regexMatches(orig.lowercased(), "[a-z]{5,}")
                    .compactMap { $0.first }
                    .filter { !genericOrigWords.contains($0) }
                    .contains { lowName.contains($0) }
                let matchedItemYear = item?.year.map { combinedCand.contains(String($0)) } ?? false
                if !matchedPart && !matchedOrigWord && !matchedItemYear { return -2000 }
                if matchedPart || matchedOrigWord { score += 140 }
            }
        }

        let fileRaw = "\(file?.name ?? "") \(item?.displayTitle ?? "")"
        let fileCut = detectCutTag(fileRaw)
        let candCut = detectCutTag(combinedCand)
        if !fileCut.isEmpty {
            if candCut == fileCut { score += 200 }
            else if !candCut.isEmpty { score -= 350 }
        } else if !candCut.isEmpty {
            score -= 250
        }

        if regexHasMatch(lowName, "(\\bcam\\b|\\bhdcam\\b|\\bts\\b|\\bhdts\\b|\\btc\\b|\\bhdtc\\b|[\\s._\\-\\[]hc[\\s._\\-\\]]|\\bhdrip\\b|\\bdvdscr\\b|\\bscr\\b|枪版|抢先|韩版|试看)") {
            score -= 450
        }

        let fileSrc = detectReleaseSource(fileRaw)
        let candSrc = detectReleaseSource(combinedCand)
        if !fileSrc.isEmpty {
            if candSrc == fileSrc { score += 160 }
            else if !candSrc.isEmpty { score -= 60 }
        } else if candSrc == "bluray" || candSrc == "web" {
            score += 90
        }

        let fileGrp = detectReleaseGroup(file?.name ?? "")
        let candGrp = detectReleaseGroup(name)
        if !fileGrp.isEmpty && candGrp.caseInsensitiveCompare(fileGrp) == .orderedSame {
            score += 240
        }

        let matchTokens = extractTitleMatchTokens(item: item, file: file)
        let hits = matchTokens.filter { lowName.contains($0) }.count
        score += min(200, hits * 45)
        if !matchTokens.isEmpty && hits == 0 && c.source != "115云字幕" {
            score -= 260
        }

        let langText = "\(lang) \(lowName)"
        let hasCjkLang = regexHasMatch(langText, "(双语|中英|简英|繁英|chs.?eng|chs&eng|简|繁|中|zh|chi|chs|cht|sc|tc)")
        let isBilingual = regexHasMatch(langText, "(双语|中英|简英|繁英|chs.?eng|chs&eng)")
        let isSimp = regexHasMatch(langText, "(简体|简中|chs|\\bsc\\b)")
        let isTrad = regexHasMatch(langText, "(繁体|繁中|cht|\\btc\\b)")
        let isEng = regexHasMatch(langText, "(\\beng\\b|english|英文)")

        if isBilingual { score += 240 }
        else if isSimp { score += 200 }
        else if regexHasMatch(langText, "(中文|中字|zh|chi)") { score += 180 }
        else if isTrad { score += 140 }
        else if isEng && !hasCjkLang { score += 30 }
        else if !hasCjkLang { score -= 40 }

        switch c.ext.lowercased() {
        case "ass", "ssa": score += 20
        case "srt": score += 15
        default: break
        }
        if c.apiScore > 0 { score += min(100, c.apiScore) }
        return score
    }

    private static func applyDurationConsensusClustering(_ list: inout [OnlineSubtitleCandidate]) {
        let rCfg = SharedRules.current
        let withDur = list.filter { $0.durationSec > 30.0 }
        guard withDur.count >= 2 else { return }
        var bestMedian = 0.0
        var bestCount = 0
        for c in withDur {
            let matches = withDur.filter { abs($0.durationSec - c.durationSec) <= rCfg.clusterTightSec }
            if matches.count > bestCount {
                bestCount = matches.count
                bestMedian = matches.reduce(0.0) { $0 + $1.durationSec } / Double(matches.count)
            }
        }
        guard bestCount >= 2 else { return }
        for i in list.indices {
            if list[i].durationSec <= 30.0 { continue }
            let diff = abs(list[i].durationSec - bestMedian)
            if diff <= rCfg.clusterTightSec { list[i].score += rCfg.clusterTightBonus }
            else if diff <= rCfg.clusterWideSec { list[i].score += rCfg.clusterWideBonus }
            else if bestCount >= 3 && diff > rCfg.outlierSec { list[i].score -= rCfg.outlierPenalty }
        }
    }

    public static func search(
        item: MediaItem?,
        file: MediaFile?,
        net115: Netdisk115Client? = nil,
        videoDurationSec: Double = 0.0
    ) async -> [OnlineSubtitleCandidate] {
        var raw: [OnlineSubtitleCandidate] = []

        // 1. 115 authenticated movie/episode smart subtitles
        if let f = file, f.provider.lowercased() == "115", let n115 = net115, n115.hasAuth {
            let pc = f.pickCode.isEmpty ? f.fid : f.pickCode
            if !pc.isEmpty, let enc = pc.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
               let data = await fetchData("https://webapi.115.com/movies/subtitle?pickcode=\(enc)",
                                          ua: Netdisk115Client.ua115Browser,
                                          referer: Netdisk115Client.referer115,
                                          cookie: n115.cookie),
               let json = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
               let arr = json["data"] as? [[String: Any]] {
                for o in arr {
                    let url = JsonHelper.str(o, "url")
                    let name = JsonHelper.str(o, "name").isEmpty ? (JsonHelper.str(o, "file_name").isEmpty ? JsonHelper.str(o, "title") : JsonHelper.str(o, "file_name")) : JsonHelper.str(o, "name")
                    let ext = normalizeSubExt(JsonHelper.str(o, "ext"), name: name, url: url)
                    if url.isEmpty || ext.isEmpty { continue }
                    let lang = JsonHelper.str(o, "lang_desc").isEmpty ? (JsonHelper.str(o, "language").isEmpty ? "115云字幕" : JsonHelper.str(o, "language")) : JsonHelper.str(o, "lang_desc")
                    raw.append(OnlineSubtitleCandidate(name: name.isEmpty ? "115字幕.\(ext)" : name, url: url, ext: ext, language: lang, source: "115云字幕"))
                }
            }
        }

        // 2. Thunder public subtitle index
        for q in buildSearchQueries(item: item, file: file) {
            guard let enc = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
                  let data = await fetchData("https://api-shoulei-ssl.xunlei.com/oracle/subtitle?name=\(enc)"),
                  let json = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                  let arr = json["data"] as? [[String: Any]] else { continue }
            for o in arr {
                let url = JsonHelper.str(o, "url")
                let name = JsonHelper.str(o, "name")
                let simpleName = JsonHelper.str(o, "simple_name")
                let ext = normalizeSubExt(JsonHelper.str(o, "ext"), name: name, url: url)
                if url.isEmpty || ext.isEmpty { continue }
                let durMs = JsonHelper.int64Val(o, "duration", 0)
                let apiSc = JsonHelper.intVal(o, "score", 0) + JsonHelper.intVal(o, "fingerprintf_score", 0)
                let langs = (o["languages"] as? [Any])?.compactMap { "\($0)".trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty } ?? []
                raw.append(OnlineSubtitleCandidate(
                    name: name.isEmpty ? "在线字幕.\(ext)" : name,
                    url: url,
                    ext: ext,
                    language: langs.isEmpty ? "在线" : langs.joined(separator: "/"),
                    source: "迅雷字幕",
                    simpleName: simpleName,
                    durationSec: durMs > 0 ? Double(durMs) / 1000.0 : 0.0,
                    apiScore: apiSc
                ))
            }
        }

        var byUrl: [String: OnlineSubtitleCandidate] = [:]
        for c in raw {
            let sc = scoreCandidate(c, item: item, file: file, videoDurationSec: videoDurationSec)
            if sc < -100 { continue }
            let k = c.url.lowercased()
            if byUrl[k] == nil || sc > byUrl[k]!.score {
                var copy = c
                copy.score = sc
                byUrl[k] = copy
            }
        }
        var list = Array(byUrl.values)
        applyDurationConsensusClustering(&list)
        return Array(list.sorted { $0.score > $1.score }.prefix(15))
    }

    private static func looksLikeValidSubtitleText(_ text: String) -> Bool {
        if text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || text.count < 16 { return false }
        let head = String(text.prefix(2048))
        let low = head.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if low.hasPrefix("<html") || low.hasPrefix("<!doctype") || low.hasPrefix("{") { return false }
        if text.contains("-->") || text.contains("Dialogue:") || text.contains("[Script Info]") { return true }
        return regexHasMatch(head, "\\d{1,2}:\\d{2}:\\d{2}[,.]\\d{2,3}")
    }

    private static func parseTimeSec(_ h: String, _ m: String, _ s: String, _ frac: String, isAss: Bool) -> Double {
        let hv = Double(h) ?? 0
        let mv = Double(m) ?? 0
        let sv = Double(s) ?? 0
        let fv = Double(frac) ?? 0
        let dec = isAss ? (fv / 100.0) : (frac.count == 2 ? fv / 100.0 : fv / 1000.0)
        return hv * 3600.0 + mv * 60.0 + sv + dec
    }

    public static func inspectSubtitleTimeline(_ text: String, videoDurationSec: Double = 0.0) -> SubtitleTimelineReport {
        var rep = SubtitleTimelineReport()
        let lines = text.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\r", with: "\n").components(separatedBy: "\n")
        var minCue = Double.greatestFiniteMagnitude
        var maxCue = 0.0
        var probes: [Double] = []
        let creditPattern = "(字幕组|伪射手|仅供学习|禁止|严禁|翻译|校对|时间轴|ragbear|subhd|zimuku|shooter|www\\.|\\.com|\\.cn|\\.net)"

        if text.contains("-->") {
            let pat = "(\\d{1,2}):(\\d{2}):(\\d{2})[,.](\\d{2,3})\\s*-->\\s*(\\d{1,2}):(\\d{2}):(\\d{2})[,.](\\d{2,3})"
            for i in 0..<lines.count {
                guard let m = regexMatches(lines[i], pat).first, m.count >= 9 else { continue }
                let st = parseTimeSec(m[1], m[2], m[3], m[4], isAss: false)
                let ed = parseTimeSec(m[5], m[6], m[7], m[8], isAss: false)
                if ed <= st { continue }
                rep.cueCount += 1
                if st < minCue { minCue = st }
                if ed > maxCue { maxCue = ed }
                var bodyParts: [String] = []
                var j = i + 1
                while j < lines.count && !lines[j].trimmingCharacters(in: .whitespaces).isEmpty {
                    bodyParts.append(lines[j])
                    j += 1
                }
                let cleaned = regexReplace(bodyParts.joined(separator: " "), "<[^>]+>|\\{[^}]+\\}", with: "").trimmingCharacters(in: .whitespaces)
                if cleaned.count >= 2 && !regexHasMatch(cleaned, creditPattern, options: .caseInsensitive) && st >= 10.0 {
                    probes.append((st + min(ed, st + 6.0)) * 0.5)
                }
            }
        } else {
            let pat = "^Dialogue:\\s*\\d+,(\\d+):(\\d{2}):(\\d{2})\\.(\\d{2}),(\\d+):(\\d{2}):(\\d{2})\\.(\\d{2}),[^,]*,[^,]*,\\d+,\\d+,\\d+,[^,]*,(.*)$"
            for line in lines {
                guard let m = regexMatches(line, pat).first, m.count >= 10 else { continue }
                let st = parseTimeSec(m[1], m[2], m[3], m[4], isAss: true)
                let ed = parseTimeSec(m[5], m[6], m[7], m[8], isAss: true)
                if ed <= st { continue }
                rep.cueCount += 1
                if st < minCue { minCue = st }
                if ed > maxCue { maxCue = ed }
                let cleaned = regexReplace(m[9], "\\{[^}]+\\}|\\\\[Nn]", with: " ").trimmingCharacters(in: .whitespaces)
                if cleaned.count >= 2 && !regexHasMatch(cleaned, creditPattern, options: .caseInsensitive) && st >= 10.0 {
                    probes.append((st + min(ed, st + 6.0)) * 0.5)
                }
            }
        }

        rep.firstCueSec = rep.cueCount > 0 ? minCue : 0.0
        rep.lastCueSec = rep.cueCount > 0 ? maxCue : 0.0
        var durOk = true
        if videoDurationSec > 180.0 {
            if rep.lastCueSec > videoDurationSec + 90.0 || rep.lastCueSec < videoDurationSec * 0.50 { durOk = false }
        }
        rep.isValid = rep.cueCount >= 10 && durOk

        var picked: [Double] = []
        var lastT = -999.0
        for t in probes where t - lastT >= 4.0 {
            picked.append(t)
            lastT = t
            if picked.count >= 6 { break }
        }
        rep.probeTimesSec = picked
        return rep
    }

    public static func extractDialogueProbeTimes(from path: String) -> [Double] {
        guard let txt = try? String(contentsOfFile: path, encoding: .utf8) else { return [] }
        return inspectSubtitleTimeline(txt, videoDurationSec: 0).probeTimesSec
    }

    public static func downloadToLocal(store: AppStore, sub: OnlineSubtitleCandidate, videoDurationSec: Double = 0.0) async -> URL? {
        guard !sub.url.isEmpty else { return nil }
        let cacheKey = "online_" + AppStore.sha1Short(sub.url, 16)
        let ext = sub.ext.isEmpty ? "srt" : sub.ext
        let fileName = sub.name.contains(".") ? sub.name : "\(sub.name).\(ext)"
        if let cached = store.getCachedSubtitleUrl(fid: cacheKey, fileName: fileName) {
            if let txt = try? String(contentsOf: cached, encoding: .utf8),
               inspectSubtitleTimeline(txt, videoDurationSec: videoDurationSec).isValid {
                return cached
            }
            return nil
        }
        guard let data = await fetchData(sub.url), data.count >= 16 else { return nil }
        let decoded = AppStore.decodeSubtitleData(data)
        guard looksLikeValidSubtitleText(decoded) else { return nil }
        guard inspectSubtitleTimeline(decoded, videoDurationSec: videoDurationSec).isValid else { return nil }
        return store.saveSubtitleUtf8(fid: cacheKey, fileName: fileName, rawData: data)
    }
}
