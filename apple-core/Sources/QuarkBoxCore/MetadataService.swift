import Foundation

public final class MetadataService {
    private let store: AppStore
    private let session: URLSession

    public init(store: AppStore) {
        self.store = store
        let cfg = URLSessionConfiguration.ephemeral
        cfg.timeoutIntervalForRequest = 10
        cfg.httpMaximumConnectionsPerHost = 12
        self.session = URLSession(configuration: cfg)
    }

    // A single token per host. Recheck after every suspension, including backoff changes.
    private actor RequestPacer {
        private let normal: Duration
        private var last: ContinuousClock.Instant?
        private var cooldown: ContinuousClock.Instant?

        init(interval: Duration = .milliseconds(360)) { normal = interval }

        func acquire() async throws {
            while true {
                try Task.checkCancellation()
                let now = ContinuousClock.now
                let interval: Duration = cooldown == nil ? normal : .milliseconds(950)
                if let last, now < last + interval {
                    try await Task.sleep(until: last + interval, clock: .continuous)
                    continue
                }
                last = now
                return
            }
        }

        func record(_ status: Int) {
            guard normal < .milliseconds(950) else { return }
            if status == 403 || status == 429 {
                cooldown = ContinuousClock.now + .seconds(20)
            } else if (200..<300).contains(status), let until = cooldown, ContinuousClock.now >= until {
                cooldown = nil
            }
        }
    }

    private let douban = RequestPacer()
    private let suggestions = RequestPacer()
    private let wmdb = RequestPacer(interval: .milliseconds(3500))

    // Share the response bytes, never a candidate mutated by consensus or detail enrichment.
    private actor SessionMemo {
        private var requests: [URLRequest: Task<Data, Error>] = [:]
        private var waiters: [URLRequest: Int] = [:]

        func data(for request: URLRequest, load: @escaping @Sendable () async throws -> Data) async throws -> Data {
            let task: Task<Data, Error>
            if let pending = requests[request] {
                task = pending
            } else {
                task = Task { try await load() }
                requests[request] = task
            }
            waiters[request, default: 0] += 1
            do {
                let value = try await withTaskCancellationHandler {
                    try await task.value
                } onCancel: {
                    Task { await self.handleCancel(request, task: task) }
                }
                releaseWaiter(request, task: task)
                try Task.checkCancellation()
                return value
            } catch {
                releaseWaiter(request, task: task)
                throw error
            }
        }

        private func handleCancel(_ request: URLRequest, task: Task<Data, Error>) {
            guard requests[request] == task else { return }
            if (waiters[request] ?? 1) <= 1 {
                requests[request] = nil
                waiters[request] = nil
                task.cancel()
            }
        }

        private func releaseWaiter(_ request: URLRequest, task: Task<Data, Error>) {
            guard requests[request] == task else { return }
            let remaining = max(0, (waiters[request] ?? 1) - 1)
            if remaining <= 0 {
                requests[request] = nil
                waiters[request] = nil
            } else {
                waiters[request] = remaining
            }
        }

        func clear() { requests.removeAll(); waiters.removeAll() }
    }

    @TaskLocal private static var sessionMemo: SessionMemo?

    public func clearSessionMemo() async {
        await Self.sessionMemo?.clear()
    }

    func withSessionMemo<T>(_ body: () async -> T) async -> T {
        await Self.$sessionMemo.withValue(SessionMemo()) {
            await clearSessionMemo()
            let result = await body()
            await clearSessionMemo()
            return result
        }
    }

    private func metadataData(for request: URLRequest, pacer: RequestPacer? = nil,
                              retryLimited: Bool = false) async throws -> Data {
        try Task.checkCancellation()
        let load: @Sendable () async throws -> Data = { [session] in
            for attempt in 0...1 {
                try await pacer?.acquire()
                let (data, response) = try await session.data(for: request)
                if let http = response as? HTTPURLResponse {
                    let status = http.statusCode
                    await pacer?.record(status)
                    if retryLimited && attempt == 0 && (status == 403 || status == 429) {
                        try await Task.sleep(for: .milliseconds(1600))
                        continue
                    }
                    guard (200..<300).contains(status) else { throw URLError(.badServerResponse) }
                }
                return data
            }
            throw URLError(.badServerResponse)
        }
        if let memo = Self.sessionMemo { return try await memo.data(for: request, load: load) }
        return try await load()
    }

    private static let legitTrailingAcronyms: Set<String> = [
        "FA", "TV", "HD", "4K", "2K", "3D", "SP", "OVA", "OAD", "OST", "EX", "DX", "GT", "GX", "II", "III", "IV", "VI", "AI", "VR", "AR", "VIP"
    ]

    public struct MaskedCjkInfo {
        public let demaskedQuery: String
        public let anchoredRegex: NSRegularExpression
        public let anchorCount: Int

        public init(demaskedQuery: String, anchoredRegex: NSRegularExpression, anchorCount: Int) {
            self.demaskedQuery = demaskedQuery
            self.anchoredRegex = anchoredRegex
            self.anchorCount = anchorCount
        }
    }

    public static func extractMaskedCjk(_ rawTitle: String) -> MaskedCjkInfo? {
        let s = stripSeasonSuffix(rawTitle).trimmingCharacters(in: .whitespacesAndNewlines)
        guard MediaParser.hasCjk(s),
              let re = try? NSRegularExpression(pattern: "[\\u4e00-\\u9fa5\\d]+|[A-Z]{1,3}") else { return nil }
        let ms = re.matches(in: s, range: NSRange(s.startIndex..., in: s))
        let tokens: [String] = ms.compactMap { m in
            guard let r = Range(m.range, in: s) else { return nil }
            return String(s[r])
        }
        guard tokens.count >= 2 else { return nil }

        var query = ""
        var pattern = "^"
        var maskCount = 0
        var cjkChars = 0
        var anchorCount = 0

        for i in 0..<tokens.count {
            let tok = tokens[i]
            let isUpperLetters = tok.unicodeScalars.allSatisfy { $0.value >= 65 && $0.value <= 90 }
            let isTrailing = (i == tokens.count - 1)
            let prevIsCjk = i > 0 && MediaParser.hasCjk(tokens[i - 1])
            let nextIsCjk = i + 1 < tokens.count && MediaParser.hasCjk(tokens[i + 1])

            if isUpperLetters && (prevIsCjk || nextIsCjk) && !(isTrailing && legitTrailingAcronyms.contains(tok)) {
                maskCount += 1
                let maxSpan = min(4, tok.count + 2)
                pattern += ".{0,\(maxSpan)}"
            } else {
                let normTok = MediaParser.normalizeKey(tok)
                query += tok
                pattern += NSRegularExpression.escapedPattern(for: normTok)
                cjkChars += tok.unicodeScalars.filter { $0.value >= 0x4E00 && $0.value <= 0x9FFF }.count
                anchorCount += normTok.count
            }
        }
        let dq = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard maskCount > 0, cjkChars >= 2, anchorCount >= 2, dq.count >= 2,
              let anchored = try? NSRegularExpression(pattern: pattern + "$", options: [.caseInsensitive]) else { return nil }
        return MaskedCjkInfo(demaskedQuery: dq, anchoredRegex: anchored, anchorCount: anchorCount)
    }

    public static func matchesWildcardMask(maskedLocalTitle: String, candTitle: String) -> Bool {
        guard let info = extractMaskedCjk(maskedLocalTitle) else { return false }
        let normCand = MediaParser.normalizeKey(stripSeasonSuffix(candTitle))
        guard normCand.count >= info.anchorCount + 1 else { return false }
        return info.anchoredRegex.firstMatch(in: normCand, range: NSRange(normCand.startIndex..., in: normCand)) != nil
    }

    public static func expandChineseAlias(_ raw: String) -> String {
        var t = raw
        if t.contains("复联") { t = t.replacingOccurrences(of: "复联", with: "复仇者联盟") }
        if t.contains("钢炼") { t = t.replacingOccurrences(of: "钢炼", with: "钢之炼金术师") }
        if t.contains("权游") { t = t.replacingOccurrences(of: "权游", with: "权力的游戏") }
        return t
    }

    public static func buildQueryVariants(_ rawTitle: String, altTitle: String = "") -> [String] {
        var list: [String] = []
        var seen: Set<String> = []
        func add(_ q: String) {
            var t = q.trimmingCharacters(in: CharacterSet(charactersIn: " -_.:：/|"))
            if let re = try? NSRegularExpression(pattern: "\\s{2,}") {
                t = re.stringByReplacingMatches(in: t, range: NSRange(t.startIndex..., in: t), withTemplate: " ")
            }
            let key = t.lowercased()
            if t.count >= 2 && !seen.contains(key) {
                seen.insert(key)
                list.append(t)
            }
        }

        let baseQ = rawTitle.trimmingCharacters(in: .whitespacesAndNewlines)
        var clean = baseQ
        if let re1 = try? NSRegularExpression(pattern: "\\[[^\\]]*\\]|【[^】]*】|「[^」]*」|『[^』]*』|\\([^\\)]*\\)|（[^）]*）") {
            clean = re1.stringByReplacingMatches(in: clean, range: NSRange(clean.startIndex..., in: clean), withTemplate: " ")
        }
        if let re2 = try? NSRegularExpression(pattern: "(限定版|加长版|导演剪辑版|未删减版?|重映版|修复版|珍藏版|国英双语|国粤双语|中英双字|特效字幕)", options: [.caseInsensitive]) {
            clean = re2.stringByReplacingMatches(in: clean, range: NSRange(clean.startIndex..., in: clean), withTemplate: " ")
        }
        clean = MediaParser.collapseSpacedCjk(clean.trimmingCharacters(in: .whitespacesAndNewlines))

        if let masked = extractMaskedCjk(clean) {
            add(masked.demaskedQuery)
        }
        let expanded = expandChineseAlias(clean)
        if expanded != clean { add(expanded) }
        add(clean)

        if let cnRe = try? NSRegularExpression(pattern: "^([\\u4e00-\\u9fa5][\\u4e00-\\u9fa5\\d：:·\\-\\s]{1,32})\\s+[A-Za-z]"),
           let m = cnRe.firstMatch(in: clean, range: NSRange(clean.startIndex..., in: clean)),
           let r = Range(m.range(at: 1), in: clean) {
            add(String(clean[r]))
        }

        if let colon = clean.firstIndex(where: { $0 == ":" || $0 == "：" }) {
            if let expColon = expanded.firstIndex(where: { $0 == ":" || $0 == "：" }) {
                let expPrefix = String(expanded[..<expColon])
                if expPrefix.count >= 2 { add(expPrefix) }
            }
            let prefix = String(clean[..<colon])
            if prefix.count >= 2 { add(prefix) }
            add(expanded.replacingOccurrences(of: ":", with: " ").replacingOccurrences(of: "：", with: " "))
            add(clean.replacingOccurrences(of: ":", with: " ").replacingOccurrences(of: "：", with: " "))
        }

        if !altTitle.isEmpty { add(altTitle) }

        if let enRe = try? NSRegularExpression(pattern: "([A-Za-z][A-Za-z0-9\\s:'\\-]{3,})"),
           let m = enRe.firstMatch(in: clean, range: NSRange(clean.startIndex..., in: clean)),
           let r = Range(m.range(at: 1), in: clean) {
            let en = String(clean[r]).trimmingCharacters(in: .whitespacesAndNewlines)
            add(en)
            if let wre = try? NSRegularExpression(pattern: "[A-Za-z0-9]+") {
                let ws = wre.matches(in: en, range: NSRange(en.startIndex..., in: en)).compactMap { wm -> String? in
                    guard let wr = Range(wm.range, in: en) else { return nil }
                    return String(en[wr])
                }
                if ws.count >= 3 {
                    let prefix2 = "\(ws[0]) \(ws[1])"
                    if prefix2.count >= 5 { add(prefix2) }
                }
            }
        }

        add(baseQ)
        return list
    }

    public func search(query: String, altTitle: String = "") async -> [MetaSearchResult] {
        let cfg = store.config
        let tmdbKey = cfg.tmdbApiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        let useTmdb = cfg.preferTmdbScraper && !tmdbKey.isEmpty
        let variants = Self.buildQueryVariants(query, altTitle: altTitle)
        var collected: [MetaSearchResult] = []
        var seen: Set<String> = []

        func absorb(_ items: [MetaSearchResult]) {
            for r in items {
                let k = "\(r.source):\(r.id):\(MediaParser.normalizeKey(r.title))"
                if !seen.contains(k) {
                    seen.insert(k)
                    collected.append(r)
                }
            }
        }

        for q in variants {
            if Task.isCancelled { return collected }
            let needCrossLangEnrich = !MediaParser.hasCjk(q) || !altTitle.isEmpty

            if useTmdb {
                let tmdb = await searchTmdb(q, apiKey: tmdbKey, apiBase: cfg.tmdbApiBase, imageBase: cfg.tmdbImageBase)
                absorb(tmdb)
                if collected.contains(where: {
                    Self.titleSimilarity(localTitle: query, altTitle: altTitle, candTitle: $0.title, candOrig: $0.originalTitle) >= 0.78
                }) {
                    return collected
                }
            }

            if !useTmdb {
                async let direct = searchDouban(q)
                async let suggest = searchDoubanSuggest(q)
                async let maoyan = searchMaoyan(q)
                // Preserve the source order even when slower responses arrive last.
                absorb(await direct)
                absorb(await suggest)
                absorb(await maoyan)
            } else {
                let direct = await searchDouban(q)
                absorb(direct)
                func hasStrongMatch() -> Bool {
                    collected.contains {
                        Self.titleSimilarity(localTitle: query, altTitle: altTitle, candTitle: $0.title, candOrig: $0.originalTitle) >= 0.78
                    }
                }
                if direct.isEmpty || needCrossLangEnrich || !hasStrongMatch() {
                    absorb(await searchDoubanSuggest(q))
                }
                if direct.isEmpty || needCrossLangEnrich || !hasStrongMatch() {
                    absorb(await searchMaoyan(q))
                }
            }

            Self.crossEnrichOriginalTitles(&collected)

            if collected.contains(where: {
                Self.titleSimilarity(localTitle: query, altTitle: altTitle, candTitle: $0.title, candOrig: $0.originalTitle) >= 0.78
            }) {
                return collected
            }

            if collected.isEmpty {
                let wmdb = await searchWmdb(q)
                absorb(wmdb)
                Self.crossEnrichOriginalTitles(&collected)
            }
        }
        return collected
    }

    private static func crossEnrichOriginalTitles(_ list: inout [MetaSearchResult]) {
        var origByTitleYear: [String: String] = [:]
        var origByTitle: [String: String] = [:]
        for r in list {
            if r.originalTitle.isEmpty { continue }
            let nt = MediaParser.normalizeKey(stripSeasonSuffix(r.title))
            if nt.isEmpty { continue }
            if let y = r.year, origByTitleYear["\(nt):\(y)"] == nil {
                origByTitleYear["\(nt):\(y)"] = r.originalTitle
            }
            if origByTitle[nt] == nil {
                origByTitle[nt] = r.originalTitle
            }
        }
        for i in 0..<list.count {
            if !list[i].originalTitle.isEmpty { continue }
            let nt = MediaParser.normalizeKey(stripSeasonSuffix(list[i].title))
            if nt.isEmpty { continue }
            if let y = list[i].year, let found = origByTitleYear["\(nt):\(y)"] {
                list[i].originalTitle = found
            } else if let found = origByTitle[nt] {
                list[i].originalTitle = found
            }
        }
    }

    private static func upgradeDoubanPosterUrl(_ url: String) -> String {
        guard !url.isEmpty,
              let re = try? NSRegularExpression(pattern: "/h/\\d+/") else { return url }
        return re.stringByReplacingMatches(in: url, range: NSRange(url.startIndex..., in: url), withTemplate: "/h/800/")
    }

    public static func isPlaceholderPosterUrl(_ url: String) -> Bool {
        let low = url.lowercased()
        return low.contains("movie_default") ||
            low.contains("tv_default") ||
            low.contains("default_large") ||
            low.contains("default_medium") ||
            low.contains("subject_default")
    }

    public static func isValidImageHeader(_ data: Data) -> Bool {
        guard data.count >= 4 else { return false }
        let b0 = data[data.startIndex]
        let b1 = data[data.index(data.startIndex, offsetBy: 1)]
        let b2 = data[data.index(data.startIndex, offsetBy: 2)]
        let b3 = data[data.index(data.startIndex, offsetBy: 3)]
        if b0 == 0xFF && b1 == 0xD8 { return true } // JPEG
        if b0 == 0x89 && b1 == 0x50 && b2 == 0x4E && b3 == 0x47 { return true } // PNG
        if data.count >= 12 && b0 == 0x52 && b1 == 0x49 && b2 == 0x46 && b3 == 0x46 {
            let b8 = data[data.index(data.startIndex, offsetBy: 8)]
            let b9 = data[data.index(data.startIndex, offsetBy: 9)]
            let b10 = data[data.index(data.startIndex, offsetBy: 10)]
            let b11 = data[data.index(data.startIndex, offsetBy: 11)]
            if b8 == 0x57 && b9 == 0x45 && b10 == 0x42 && b11 == 0x50 { return true } // WebP
        }
        return false
    }

    private static func isTmdbBearer(_ key: String) -> Bool {
        let t = key.trimmingCharacters(in: .whitespacesAndNewlines)
        return t.count > 48 || t.contains(".")
    }

    private static func cleanTmdbBase(_ base: String) -> String {
        var t = base.trimmingCharacters(in: .whitespacesAndNewlines)
        while t.hasSuffix("/") { t.removeLast() }
        return t.isEmpty ? "https://api.tmdb.org/3" : t
    }

    private static func buildTmdbImageUrl(_ posterPath: String, imageBase: String) -> String {
        let p = posterPath.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !p.isEmpty else { return "" }
        if p.hasPrefix("http://") || p.hasPrefix("https://") { return p }
        var b = imageBase.trimmingCharacters(in: .whitespacesAndNewlines)
        while b.hasSuffix("/") { b.removeLast() }
        if b.isEmpty { b = "https://image.tmdb.org/t/p/w500" }
        return p.hasPrefix("/") ? "\(b)\(p)" : "\(b)/\(p)"
    }

    private func buildTmdbRequest(_ urlString: String, apiKey: String) -> URLRequest? {
        let key = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        let bearer = Self.isTmdbBearer(key)
        let finalStr: String
        if bearer {
            finalStr = urlString
        } else {
            let sep = urlString.contains("?") ? "&" : "?"
            let encKey = key.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? key
            finalStr = "\(urlString)\(sep)api_key=\(encKey)"
        }
        guard let url = URL(string: finalStr) else { return nil }
        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        if bearer {
            req.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization")
        }
        return req
    }

    public func testTmdbConnection(apiKey: String, apiBase: String) async -> (Bool, String) {
        let key = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !key.isEmpty else { return (false, "请先填写 TMDB API Key 或 Token") }
        let base = Self.cleanTmdbBase(apiBase)
        guard let req = buildTmdbRequest("\(base)/configuration", apiKey: key) else {
            return (false, "TMDB API 地址格式无效")
        }
        do {
            let (_, resp) = try await session.data(for: req)
            if let http = resp as? HTTPURLResponse {
                if http.statusCode >= 200 && http.statusCode < 300 {
                    return (true, "连接成功（TMDB CN 优化直连可用）")
                } else if http.statusCode == 401 {
                    return (false, "鉴权失败（401）：请检查 API Key / Token")
                }
                return (false, "连接异常（HTTP \(http.statusCode)）")
            }
            return (false, "无响应")
        } catch {
            return (false, "网络不可达：\(error.localizedDescription)")
        }
    }

    private func searchTmdb(_ query: String, apiKey: String, apiBase: String, imageBase: String) async -> [MetaSearchResult] {
        let base = Self.cleanTmdbBase(apiBase)
        let encQ = query.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? query
        guard let req = buildTmdbRequest("\(base)/search/multi?language=zh-CN&include_adult=false&query=\(encQ)", apiKey: apiKey) else {
            return []
        }
        do {
            let data = try await metadataData(for: req)
            guard let json = try JSONSerialization.jsonObject(with: data) as? [String: Any] else { return [] }
            var results: [MetaSearchResult] = []
            for o in JsonHelper.list(json, "results") {
                guard let it = o as? [String: Any] else { continue }
                let mt = JsonHelper.str(it, "media_type").lowercased()
                guard mt == "movie" || mt == "tv" else { continue }
                let isTv = mt == "tv"
                let numId = JsonHelper.int64Val(it, "id")
                guard numId > 0 else { continue }
                var title = JsonHelper.str(it, isTv ? "name" : "title").trimmingCharacters(in: .whitespacesAndNewlines)
                if title.isEmpty { title = JsonHelper.str(it, isTv ? "title" : "name").trimmingCharacters(in: .whitespacesAndNewlines) }
                guard !title.isEmpty else { continue }
                let orig = JsonHelper.str(it, isTv ? "original_name" : "original_title").trimmingCharacters(in: .whitespacesAndNewlines)
                let dateStr = JsonHelper.str(it, isTv ? "first_air_date" : "release_date")
                let year = dateStr.count >= 4 ? Int(String(dateStr.prefix(4))) : nil
                let img = Self.buildTmdbImageUrl(JsonHelper.str(it, "poster_path"), imageBase: imageBase)
                let rating = (JsonHelper.doubleVal(it, "vote_average") * 10.0).rounded() / 10.0
                results.append(MetaSearchResult(
                    id: (isTv ? "tmdb-tv-" : "tmdb-movie-") + "\(numId)",
                    title: title,
                    originalTitle: orig.caseInsensitiveCompare(title) == .orderedSame ? "" : orig,
                    year: year,
                    img: img,
                    isTv: isTv,
                    rating: rating,
                    ratingCount: JsonHelper.intVal(it, "vote_count"),
                    intro: JsonHelper.str(it, "overview").trimmingCharacters(in: .whitespacesAndNewlines),
                    source: "tmdb"
                ))
            }
            return results
        } catch {
            return []
        }
    }

    private func enrichTmdbDetail(_ r: inout MetaSearchResult) async {
        let cfg = store.config
        let apiKey = cfg.tmdbApiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard r.source == "tmdb", !apiKey.isEmpty else { return }
        let endpoint: String
        let numId: String
        if r.id.hasPrefix("tmdb-tv-") {
            endpoint = "tv"
            numId = String(r.id.dropFirst("tmdb-tv-".count))
        } else if r.id.hasPrefix("tmdb-movie-") {
            endpoint = "movie"
            numId = String(r.id.dropFirst("tmdb-movie-".count))
        } else {
            return
        }
        let base = Self.cleanTmdbBase(cfg.tmdbApiBase)
        guard let req = buildTmdbRequest("\(base)/\(endpoint)/\(numId)?language=zh-CN&append_to_response=credits", apiKey: apiKey) else { return }
        do {
            let data = try await metadataData(for: req)
            guard let d = try JSONSerialization.jsonObject(with: data) as? [String: Any] else { return }
            let genres = JsonHelper.list(d, "genres").compactMap { ($0 as? [String: Any]).map { JsonHelper.str($0, "name") } }.filter { !$0.isEmpty }
            if !genres.isEmpty { r.genres = genres }
            var countries = JsonHelper.list(d, "production_countries").compactMap { ($0 as? [String: Any]).map { JsonHelper.str($0, "name") } }.filter { !$0.isEmpty }
            if countries.isEmpty { countries = JsonHelper.strList(d, "origin_country") }
            if !countries.isEmpty { r.countries = countries }
            var dirs = JsonHelper.list(d, "created_by").compactMap { ($0 as? [String: Any]).map { JsonHelper.str($0, "name") } }.filter { !$0.isEmpty }
            if let credits = JsonHelper.dict(d, "credits") {
                for cw in JsonHelper.list(credits, "crew") {
                    guard let cwd = cw as? [String: Any] else { continue }
                    if JsonHelper.str(cwd, "job").caseInsensitiveCompare("Director") == .orderedSame {
                        let n = JsonHelper.str(cwd, "name").trimmingCharacters(in: .whitespaces)
                        if !n.isEmpty && !dirs.contains(n) { dirs.append(n) }
                    }
                }
                let acts = JsonHelper.list(credits, "cast").prefix(8).compactMap { ($0 as? [String: Any]).map { JsonHelper.str($0, "name") } }.filter { !$0.isEmpty }
                if !acts.isEmpty { r.actors = acts }
            }
            if !dirs.isEmpty { r.directors = Array(dirs.prefix(5)) }
            let rt = JsonHelper.intVal(d, "runtime")
            if rt > 0 { r.durations = ["\(rt)分钟"] }
            else if let ert = (d["episode_run_time"] as? [Any])?.first, let ev = ert as? Int, ev > 0 {
                r.durations = ["\(ev)分钟"]
            }
            let eps = JsonHelper.intVal(d, "number_of_episodes")
            if eps > 0 { r.episodesCount = eps }
            let intro = JsonHelper.str(d, "overview").trimmingCharacters(in: .whitespacesAndNewlines)
            if !intro.isEmpty { r.intro = intro }
            let orig = JsonHelper.str(d, r.isTv ? "original_name" : "original_title").trimmingCharacters(in: .whitespaces)
            if !orig.isEmpty && orig.caseInsensitiveCompare(r.title) != .orderedSame { r.originalTitle = orig }
            let poster = Self.buildTmdbImageUrl(JsonHelper.str(d, "poster_path"), imageBase: cfg.tmdbImageBase)
            if !poster.isEmpty { r.img = poster }
            if let btc = JsonHelper.dict(d, "belongs_to_collection") {
                let cn = JsonHelper.str(btc, "name").trimmingCharacters(in: .whitespacesAndNewlines)
                if !cn.isEmpty { r.collectionName = cn }
            }
        } catch {}
    }

    private func searchDoubanSuggest(_ query: String) async -> [MetaSearchResult] {
        var comps = URLComponents(string: "https://movie.douban.com/j/subject_suggest")!
        comps.queryItems = [URLQueryItem(name: "q", value: query)]
        guard let url = comps.url else { return [] }
        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        req.setValue("https://movie.douban.com/", forHTTPHeaderField: "Referer")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        do {
            let data = try await metadataData(for: req, pacer: suggestions)
            guard let arr = try JSONSerialization.jsonObject(with: data) as? [Any] else { return [] }
            var out: [MetaSearchResult] = []
            for o in arr {
                guard let it = o as? [String: Any] else { continue }
                let tt = JsonHelper.str(it, "type").lowercased()
                guard tt == "movie" || tt == "tv" else { continue }
                let id = JsonHelper.str(it, "id").trimmingCharacters(in: .whitespaces)
                let title = JsonHelper.str(it, "title").trimmingCharacters(in: .whitespaces)
                guard !id.isEmpty, !title.isEmpty else { continue }
                let rawImg = JsonHelper.str(it, "img").trimmingCharacters(in: .whitespaces)
                out.append(MetaSearchResult(
                    id: id,
                    title: title,
                    originalTitle: JsonHelper.str(it, "sub_title").trimmingCharacters(in: .whitespaces),
                    year: Int(JsonHelper.str(it, "year").trimmingCharacters(in: .whitespaces)),
                    img: Self.isPlaceholderPosterUrl(rawImg) ? "" : rawImg,
                    isTv: tt == "tv",
                    source: "douban"
                ))
            }
            return out
        } catch {
            return []
        }
    }

    private func searchDouban(_ query: String) async -> [MetaSearchResult] {
        var comps = URLComponents(string: "https://m.douban.com/rexxar/api/v2/search")!
        comps.queryItems = [
            URLQueryItem(name: "q", value: query),
            URLQueryItem(name: "count", value: "12")
        ]
        guard let url = comps.url else { return [] }

        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        req.setValue("https://m.douban.com/search/", forHTTPHeaderField: "Referer")
        req.setValue("application/json", forHTTPHeaderField: "Accept")

        do {
            let data = try await metadataData(for: req, pacer: douban, retryLimited: true)
            guard let json = try JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let subj = JsonHelper.dict(json, "subjects") else { return [] }

            var results: [MetaSearchResult] = []
            for o in JsonHelper.list(subj, "items") {
                guard let it = o as? [String: Any] else { continue }
                let tt = JsonHelper.str(it, "target_type")
                guard tt == "movie" || tt == "tv",
                      let target = JsonHelper.dict(it, "target") else { continue }
                let rating = JsonHelper.dict(target, "rating")
                var r = MetaSearchResult(
                    id: JsonHelper.str(target, "id"),
                    title: JsonHelper.str(target, "title"),
                    originalTitle: "",
                    year: JsonHelper.nullableInt(target, "year"),
                    img: Self.upgradeDoubanPosterUrl(JsonHelper.str(target, "cover_url")),
                    isTv: tt == "tv",
                    rating: JsonHelper.doubleVal(rating, "value"),
                    ratingCount: JsonHelper.intVal(rating, "count"),
                    episodesCount: JsonHelper.intVal(target, "episodes_count"),
                    source: "douban"
                )
                parseCardSubtitle(JsonHelper.str(target, "card_subtitle"), into: &r)
                results.append(r)
            }
            return results
        } catch {
            return []
        }
    }

    private func enrichDoubanDetail(_ r: inout MetaSearchResult) async {
        guard r.source == "douban", !r.id.isEmpty else { return }
        let endpoint = r.isTv ? "tv" : "movie"
        guard let url = URL(string: "https://m.douban.com/rexxar/api/v2/\(endpoint)/\(r.id)") else { return }
        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        req.setValue("https://m.douban.com/movie/subject/\(r.id)/", forHTTPHeaderField: "Referer")
        req.setValue("application/json", forHTTPHeaderField: "Accept")

        do {
            let data = try await metadataData(for: req, pacer: douban)
            guard let d = try JSONSerialization.jsonObject(with: data) as? [String: Any] else { return }

            let intro = JsonHelper.str(d, "intro").trimmingCharacters(in: .whitespacesAndNewlines)
            if !intro.isEmpty { r.intro = intro }
            let orig = JsonHelper.str(d, "original_title").trimmingCharacters(in: .whitespacesAndNewlines)
            if !orig.isEmpty { r.originalTitle = orig }
            if let pic = JsonHelper.dict(d, "pic") {
                let large = JsonHelper.str(pic, "large")
                if !large.isEmpty { r.img = large }
            }
            let genres = JsonHelper.strList(d, "genres")
            if !genres.isEmpty { r.genres = genres }
            let countries = JsonHelper.strList(d, "countries")
            if !countries.isEmpty { r.countries = countries }
            let durs = JsonHelper.strList(d, "durations")
            if !durs.isEmpty { r.durations = durs }
            let eps = JsonHelper.intVal(d, "episodes_count")
            if eps > 0 { r.episodesCount = eps }

            let dirs = extractDoubanPeople(JsonHelper.list(d, "directors"), max: 5)
            if !dirs.isEmpty { r.directors = dirs }
            let acts = extractDoubanPeople(JsonHelper.list(d, "actors"), max: 12)
            if !acts.isEmpty { r.actors = acts }
        } catch {}
    }

    private func extractDoubanPeople(_ arr: [Any], max: Int) -> [String] {
        var out: [String] = []
        for o in arr {
            guard let d = o as? [String: Any] else { continue }
            let name = JsonHelper.str(d, "name").trimmingCharacters(in: .whitespacesAndNewlines)
            if !name.isEmpty && out.count < max { out.append(name) }
        }
        return out
    }

    private func searchMaoyan(_ query: String) async -> [MetaSearchResult] {
        var comps = URLComponents(string: "https://m.maoyan.com/ajax/search")!
        comps.queryItems = [
            URLQueryItem(name: "kw", value: query),
            URLQueryItem(name: "cityId", value: "1"),
            URLQueryItem(name: "stype", value: "-1")
        ]
        guard let url = comps.url else { return [] }
        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        req.setValue("https://m.maoyan.com/", forHTTPHeaderField: "Referer")
        req.setValue("application/json", forHTTPHeaderField: "Accept")

        do {
            let data = try await metadataData(for: req)
            guard let json = try JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let movies = JsonHelper.dict(json, "movies") else { return [] }

            var results: [MetaSearchResult] = []
            for o in JsonHelper.list(movies, "list") {
                guard let m = o as? [String: Any] else { continue }
                let nm = JsonHelper.str(m, "nm").trimmingCharacters(in: .whitespacesAndNewlines)
                if nm.isEmpty { continue }

                let img = JsonHelper.str(m, "img").replacingOccurrences(of: "/w.h/", with: "/464.644/")
                let rt = JsonHelper.str(m, "rt", JsonHelper.str(m, "pubDesc"))
                var yr: Int?
                if let re = try? NSRegularExpression(pattern: "(19|20)\\d{2}"),
                   let match = re.firstMatch(in: rt, range: NSRange(rt.startIndex..., in: rt)),
                   let r = Range(match.range, in: rt) {
                    yr = Int(rt[r])
                }
                let dur = JsonHelper.intVal(m, "dur")
                let pubDesc = JsonHelper.str(m, "pubDesc")
                var hasSeasonInName = false
                if let sre = try? NSRegularExpression(pattern: "第[一二三四五六七八九十\\d]+季") {
                    hasSeasonInName = sre.firstMatch(in: nm, range: NSRange(nm.startIndex..., in: nm)) != nil
                }
                let isTv = pubDesc.contains("开播") || JsonHelper.intVal(m, "type") == 2 || hasSeasonInName

                let splitSet = CharacterSet(charactersIn: ",，/")
                results.append(MetaSearchResult(
                    id: "my_\(JsonHelper.str(m, "id"))",
                    title: nm,
                    originalTitle: JsonHelper.str(m, "enm"),
                    year: yr,
                    img: img,
                    isTv: isTv,
                    rating: JsonHelper.doubleVal(m, "sc"),
                    genres: JsonHelper.str(m, "cat").components(separatedBy: splitSet).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty },
                    countries: JsonHelper.str(m, "fra").components(separatedBy: splitSet).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty },
                    directors: Array(JsonHelper.str(m, "dir").components(separatedBy: splitSet).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.prefix(5)),
                    actors: Array(JsonHelper.str(m, "star").components(separatedBy: splitSet).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.prefix(10)),
                    durations: dur > 0 ? ["\(dur)分钟"] : [],
                    source: "maoyan"
                ))
            }
            return results
        } catch {
            return []
        }
    }

    private func parseCardSubtitle(_ card: String, into r: inout MetaSearchResult) {
        let trimmed = card.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        let parts = trimmed.components(separatedBy: " / ")
        if parts.count > 0 { r.countries = parts[0].split(separator: " ").map(String.init) }
        if parts.count > 1 { r.genres = parts[1].split(separator: " ").map(String.init) }
        if parts.count > 2 { r.directors = parts[2].split(separator: " ").map(String.init) }
        if parts.count > 3 { r.actors = parts[3].split(separator: " ").map(String.init) }
    }

    private func searchWmdb(_ query: String) async -> [MetaSearchResult] {
        var comps = URLComponents(string: "https://api.wmdb.tv/api/v1/movie/search")!
        comps.queryItems = [
            URLQueryItem(name: "q", value: query),
            URLQueryItem(name: "limit", value: "8")
        ]
        guard let url = comps.url else { return [] }
        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        req.setValue("https://wmdb.tv/", forHTTPHeaderField: "Referer")

        do {
            let data = try await metadataData(for: req, pacer: wmdb)
            let parsed = try JSONSerialization.jsonObject(with: data)
            var arr: [Any] = []
            if let direct = parsed as? [Any] { arr = direct }
            else if let wrapped = parsed as? [String: Any] { arr = JsonHelper.list(wrapped, "data") }

            var results: [MetaSearchResult] = []
            for o in arr {
                guard let it = o as? [String: Any],
                      let dataList = it["data"] as? [Any],
                      let firstData = dataList.first as? [String: Any] else { continue }
                let yrStr = JsonHelper.str(it, "year")
                var yr: Int?
                if let re = try? NSRegularExpression(pattern: "(19|20)\\d{2}"),
                   let m = re.firstMatch(in: yrStr, range: NSRange(yrStr.startIndex..., in: yrStr)),
                   let r = Range(m.range, in: yrStr) {
                    yr = Int(yrStr[r])
                }
                let dur = JsonHelper.intVal(it, "duration")
                var res = MetaSearchResult(
                    id: JsonHelper.str(it, "doubanId", JsonHelper.str(it, "imdbId")),
                    title: JsonHelper.str(firstData, "name", JsonHelper.str(it, "originalName")),
                    originalTitle: JsonHelper.str(it, "originalName"),
                    year: yr,
                    img: JsonHelper.str(firstData, "poster"),
                    isTv: JsonHelper.str(it, "type") == "TVSeries",
                    rating: JsonHelper.doubleVal(it, "doubanRating"),
                    ratingCount: JsonHelper.intVal(it, "doubanVotes"),
                    genres: JsonHelper.str(firstData, "genre").split(separator: "/").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty },
                    countries: JsonHelper.str(firstData, "country").split(separator: "/").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty },
                    directors: flattenWmdbNames(JsonHelper.list(it, "director")),
                    actors: flattenWmdbNames(JsonHelper.list(it, "actor")),
                    durations: dur > 0 ? ["\(Int((Double(dur) / 60.0).rounded()))分钟"] : [],
                    episodesCount: JsonHelper.intVal(it, "episodes"),
                    intro: JsonHelper.str(firstData, "description").trimmingCharacters(in: .whitespacesAndNewlines),
                    source: "wmdb"
                )
                if res.id.isEmpty { res.id = AppStore.sha1Short(res.title, 10) }
                results.append(res)
            }
            return results
        } catch {
            return []
        }
    }

    private func flattenWmdbNames(_ entries: [Any]) -> [String] {
        var out: [String] = []
        for o in entries {
            guard let d = o as? [String: Any] else { continue }
            for inner in JsonHelper.list(d, "data") {
                if let idict = inner as? [String: Any] {
                    let name = JsonHelper.str(idict, "name")
                    if !name.isEmpty && out.count < 14 { out.append(name) }
                }
            }
        }
        return out
    }

    public static func stripSeasonSuffix(_ s: String) -> String {
        let trimmed = s.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let re = try? NSRegularExpression(
            pattern: "[\\s·:：\\-]*(?:第\\s*(?:\\d{1,2}|[一二三四五六七八九十]+)\\s*季|Season\\s*\\d{1,2}|S0?\\d{1,2})$",
            options: [.caseInsensitive]
        ) else { return trimmed }
        return re.stringByReplacingMatches(in: trimmed, range: NSRange(trimmed.startIndex..., in: trimmed), withTemplate: "")
            .trimmingCharacters(in: .whitespacesAndNewlines)
    }

    public static func titleSimilarity(localTitle: String, altTitle: String, candTitle: String, candOrig: String) -> Double {
        let s1 = stripSeasonSuffix(localTitle)
        let s1Exp = expandChineseAlias(s1)
        var locals: [String] = []
        for s in [s1, s1Exp, stripSeasonSuffix(altTitle)] where !s.isEmpty && !locals.contains(s) {
            locals.append(s)
        }
        let cands = [stripSeasonSuffix(candTitle), stripSeasonSuffix(candOrig)].filter { !$0.isEmpty }
        var best = 0.0
        for a in locals {
            for b in cands {
                best = max(best, pairSimilarity(a, b))
            }
        }
        return best
    }

    private static func pairSimilarity(_ aRaw: String, _ bRaw: String) -> Double {
        let a = MediaParser.normalizeKey(aRaw)
        let b = MediaParser.normalizeKey(bRaw)
        if a.isEmpty || b.isEmpty { return 0 }
        if a == b { return 1.0 }
        let isShortAscii: (String) -> Bool = { s in
            s.count <= 5 && s.unicodeScalars.allSatisfy { ($0.value >= 97 && $0.value <= 122) || ($0.value >= 48 && $0.value <= 57) }
        }
        if (isShortAscii(a) && MediaParser.hasCjk(b)) || (isShortAscii(b) && MediaParser.hasCjk(a)) {
            return 0
        }
        if a.contains(b) || b.contains(a) {
            let ratio = Double(min(a.count, b.count)) / Double(max(a.count, b.count))
            return 0.62 + 0.35 * ratio
        }
        if MediaParser.hasCjk(a) && MediaParser.hasCjk(b) {
            let sh = a.count <= b.count ? a : b
            let lo = a.count <= b.count ? b : a
            if sh.count >= 3 && isSubsequence(sh, lo) {
                let ratio = Double(sh.count) / Double(lo.count)
                if ratio >= 0.45 { return 0.55 + 0.35 * ratio }
            }
            return diceBigram(a, b)
        }
        let stop: Set<String> = ["the", "a", "an", "of", "in", "on", "to", "and", "or", "at", "for"]
        let wa = englishWords(aRaw, stop: stop)
        let wb = englishWords(bRaw, stop: stop)
        if wa.isEmpty || wb.isEmpty { return diceBigram(a, b) }
        let inter = wa.intersection(wb).count
        let union = wa.union(wb).count
        return union > 0 ? Double(inter) / Double(union) : 0
    }

    private static func englishWords(_ s: String, stop: Set<String>) -> Set<String> {
        let lower = s.lowercased()
        guard let re = try? NSRegularExpression(pattern: "[a-z0-9]+") else { return [] }
        let ms = re.matches(in: lower, range: NSRange(lower.startIndex..., in: lower))
        var out: Set<String> = []
        for m in ms {
            if let r = Range(m.range, in: lower) {
                let w = String(lower[r])
                if !stop.contains(w) { out.insert(w) }
            }
        }
        return out
    }

    private static func isSubsequence(_ sh: String, _ lo: String) -> Bool {
        let sc = Array(sh)
        var i = 0
        for c in lo {
            if i < sc.count && c == sc[i] { i += 1 }
        }
        return i == sc.count
    }

    private static func diceBigram(_ a: String, _ b: String) -> Double {
        let ac = Array(a), bc = Array(b)
        if ac.count < 2 || bc.count < 2 { return a == b ? 1.0 : 0.0 }
        var map: [String: Int] = [:]
        for i in 0..<(ac.count - 1) {
            let g = String(ac[i...i+1])
            map[g, default: 0] += 1
        }
        var overlap = 0
        for i in 0..<(bc.count - 1) {
            let g = String(bc[i...i+1])
            if let cnt = map[g], cnt > 0 {
                overlap += 1
                map[g] = cnt - 1
            }
        }
        return Double(2 * overlap) / Double((ac.count - 1) + (bc.count - 1))
    }

    public static func isMetaConsistentWithLocal(item: MediaItem, meta: MediaMeta) -> Bool {
        let local = item.rawTitle.isEmpty ? item.title : item.rawTitle
        if MediaParser.hasCjk(local) && !MediaParser.hasCjk(meta.title) {
            let enSim = item.altTitle.isEmpty ? 0.0 : pairSimilarity(item.altTitle, meta.title)
            if enSim < 0.80 { return false }
        }
        var sim = titleSimilarity(localTitle: local, altTitle: item.altTitle, candTitle: meta.title, candOrig: meta.originalTitle)
        if sim < 0.42 {
            let maskOk = matchesWildcardMask(maskedLocalTitle: local, candTitle: meta.title)
                && item.year != nil && meta.year != nil && abs(item.year! - meta.year!) <= 2
            if !maskOk { return false }
            sim = 0.84
        }
        if let iy = item.year, let my = meta.year, abs(iy - my) >= 5, sim < 0.96 {
            return false
        }
        return true
    }

    private static func effectiveSimilarity(item: MediaItem, c: MetaSearchResult, hasConsensus: Bool) -> Double {
        let local = item.rawTitle.isEmpty ? item.title : item.rawTitle
        var sim = titleSimilarity(localTitle: local, altTitle: item.altTitle, candTitle: c.title, candOrig: c.originalTitle)
        let wantTv = item.kind == "tv"

        if sim < 0.80 && matchesWildcardMask(maskedLocalTitle: local, candTitle: c.title) {
            if c.isTv == wantTv, let iy = item.year, let cy = c.year, abs(iy - cy) <= 1 {
                sim = max(sim, 0.84)
            }
        }

        if sim < 0.72 && hasConsensus && MediaParser.hasCjk(local) && MediaParser.hasCjk(c.title) {
            let na = MediaParser.normalizeKey(local)
            let nb = MediaParser.normalizeKey(stripSeasonSuffix(c.title))
            if c.isTv == wantTv, let iy = item.year, let cy = c.year, iy == cy,
               na.count >= 2 && na.count <= 8 && abs(na.count - nb.count) <= 1 {
                sim = max(sim, 0.78)
            }
        }
        return sim
    }

    private static func scoreCandidate(item: MediaItem, c: MetaSearchResult, hasConsensus: Bool) -> Int {
        let local = item.rawTitle.isEmpty ? item.title : item.rawTitle
        if MediaParser.hasCjk(local) && !MediaParser.hasCjk(c.title) {
            let enSim = item.altTitle.isEmpty ? 0.0 : pairSimilarity(item.altTitle, c.title)
            if enSim < 0.80 { return -500 }
        }
        let sim = effectiveSimilarity(item: item, c: c, hasConsensus: hasConsensus)
        if sim < 0.35 { return -500 }

        var sc = Int((sim * 85.0).rounded())
        let wantTv = item.kind == "tv"
        sc += (c.isTv == wantTv) ? 20 : -12
        if let iy = item.year, let cy = c.year {
            let diff = abs(iy - cy)
            if diff == 0 { sc += 35 }
            else if diff == 1 { sc += 18 }
            else if diff > 3 { sc -= min(45, diff * 6) }
        }
        if !c.img.isEmpty && !isPlaceholderPosterUrl(c.img) { sc += 6 }
        if c.rating > 0 { sc += 4 }
        if c.source == "tmdb" { sc += 10 }
        else if c.source == "douban" { sc += 8 }
        return sc
    }

    private static func findCrossEngineConsensusKeys(_ results: [MetaSearchResult]) -> Set<String> {
        var doubanKeys: Set<String> = []
        var maoyanKeys: Set<String> = []
        for r in results {
            guard let yr = r.year else { continue }
            let k = "\(MediaParser.normalizeKey(stripSeasonSuffix(r.title))):\(yr)"
            if r.source == "douban" { doubanKeys.insert(k) }
            else if r.source == "maoyan" { maoyanKeys.insert(k) }
        }
        return doubanKeys.intersection(maoyanKeys)
    }

    private static func pickBestCandidate(
        item: MediaItem,
        results: [MetaSearchResult],
        consensusKeys: Set<String>
    ) -> (MetaSearchResult?, Int, Double) {
        var best: MetaSearchResult?
        var bestScore = Int.min
        var bestSim = 0.0

        var doubanEarliest: [String: Int] = [:]
        var maoyanLatest: [String: Int] = [:]
        for r in results {
            guard let yr = r.year else { continue }
            let k = "\(MediaParser.normalizeKey(stripSeasonSuffix(r.title)))|\(r.isTv)"
            if r.source == "douban" {
                if let prev = doubanEarliest[k] { if yr < prev { doubanEarliest[k] = yr } }
                else { doubanEarliest[k] = yr }
            } else if r.source == "maoyan" {
                if let prev = maoyanLatest[k] { if yr > prev { maoyanLatest[k] = yr } }
                else { maoyanLatest[k] = yr }
            }
        }

        for c in results {
            let ck = c.year.map { "\(MediaParser.normalizeKey(stripSeasonSuffix(c.title))):\($0)" } ?? ""
            let hasConsensus = !ck.isEmpty && consensusKeys.contains(ck)
            var sc = scoreCandidate(item: item, c: c, hasConsensus: hasConsensus)
            if item.year == nil, let cy = c.year, sc > -100 {
                let mk = "\(MediaParser.normalizeKey(stripSeasonSuffix(c.title)))|\(c.isTv)"
                if c.source == "douban", let mMax = maoyanLatest[mk], mMax > cy { sc += 25 }
                else if c.source == "maoyan", let dMin = doubanEarliest[mk], dMin < cy { sc -= 25 }
            }
            if sc > bestScore {
                bestScore = sc
                best = c
                bestSim = effectiveSimilarity(item: item, c: c, hasConsensus: hasConsensus)
            }
        }
        return (best, bestScore, bestSim)
    }

    private static func completeDoubanCard(_ r: MetaSearchResult) -> Bool {
        guard !r.id.isEmpty, !r.title.isEmpty, r.year != nil, r.rating > 0,
              !r.genres.isEmpty, !r.countries.isEmpty, !r.directors.isEmpty, !r.actors.isEmpty,
              !r.isTv || r.episodesCount > 0,
              !isPlaceholderPosterUrl(r.img), let url = URL(string: r.img), url.host != nil else { return false }
        let path = url.path.lowercased()
        return path.contains("/h/800/") || path.contains("/large/") || path.contains("/l_ratio_poster/")
    }

    private func enrichTmdbDetail(_ candidate: MetaSearchResult) async -> MetaSearchResult {
        var copy = candidate
        await enrichTmdbDetail(&copy)
        return copy
    }

    public func matchAndApply(item: inout MediaItem, fastBatchMode: Bool = false) async -> Bool {
        let queryTitle = item.rawTitle.isEmpty ? item.title : item.rawTitle
        var results = await search(query: queryTitle, altTitle: item.altTitle)
        if results.isEmpty && !item.altTitle.isEmpty {
            results = await search(query: item.altTitle)
        }
        guard !results.isEmpty else { return false }

        let consensusKeys = Self.findCrossEngineConsensusKeys(results)
        var (best, bestScore, bestSim) = Self.pickBestCandidate(item: item, results: results, consensusKeys: consensusKeys)

        if (best == nil || bestScore < 58 || bestSim < 0.42) && (!MediaParser.hasCjk(queryTitle) || !item.altTitle.isEmpty) {
            let wantTv = item.kind == "tv"
            let toVerify = results.indices
                .filter { results[$0].source == "douban" && results[$0].originalTitle.isEmpty }
                .sorted { a, b in
                    let ra = results[a], rb = results[b]
                    let da = (item.year != nil && ra.year != nil ? abs(item.year! - ra.year!) : 50) + (ra.isTv == wantTv ? 0 : 20)
                    let db = (item.year != nil && rb.year != nil ? abs(item.year! - rb.year!) : 50) + (rb.isTv == wantTv ? 0 : 20)
                    return da < db
                }
                .prefix(2)
            for idx in toVerify {
                await enrichDoubanDetail(&results[idx])
            }
            if !toVerify.isEmpty {
                (best, bestScore, bestSim) = Self.pickBestCandidate(item: item, results: results, consensusKeys: consensusKeys)
            }
        }

        guard var chosen = best, bestScore >= 58 && bestSim >= 0.42 else { return false }

        guard !Task.isCancelled else { return false }
        let searchThumb = chosen.img
        var prefetched = ""
        if chosen.source == "tmdb" {
            let candidate = chosen
            async let detail = enrichTmdbDetail(candidate)
            async let poster = downloadCover(id: candidate.id, urlString: searchThumb)
            (chosen, prefetched) = await (detail, poster)
        } else if chosen.source == "douban" && chosen.intro.isEmpty &&
                    !(fastBatchMode && Self.completeDoubanCard(chosen)) {
            await enrichDoubanDetail(&chosen)
        }
        guard !Task.isCancelled else { return false }
        await applyResolved(chosen, to: &item, fallbackImg: searchThumb, prefetched: prefetched)
        return !Task.isCancelled
    }

    public func applySearchResult(_ r: MetaSearchResult, to item: inout MediaItem, fallbackImg: String = "") async {
        var resolved = r
        if resolved.source == "tmdb" && (resolved.actors.isEmpty || resolved.intro.isEmpty || resolved.collectionName.isEmpty) {
            await enrichTmdbDetail(&resolved)
        } else if resolved.source == "douban" && resolved.intro.isEmpty {
            await enrichDoubanDetail(&resolved)
        }
        await applyResolved(resolved, to: &item, fallbackImg: fallbackImg, prefetched: "")
    }

    private func applyResolved(_ resolved: MetaSearchResult, to item: inout MediaItem,
                               fallbackImg: String, prefetched: String) async {
        let primaryImg = Self.isPlaceholderPosterUrl(resolved.img) ? "" : resolved.img
        let cleanFallback = Self.isPlaceholderPosterUrl(fallbackImg) ? "" : fallbackImg
        var localCover = prefetched
        if !primaryImg.isEmpty && (prefetched.isEmpty || primaryImg != cleanFallback) {
            let path = await downloadCover(id: resolved.id, urlString: primaryImg, refresh: !prefetched.isEmpty)
            if !path.isEmpty { localCover = path }
        }
        if localCover.isEmpty && !cleanFallback.isEmpty && cleanFallback != primaryImg {
            localCover = await downloadCover(id: resolved.id, urlString: cleanFallback)
        }
        guard !Task.isCancelled else { return }
        item.meta = MediaMeta(
            doubanId: resolved.id,
            isTv: resolved.isTv,
            title: resolved.title,
            originalTitle: resolved.originalTitle,
            year: resolved.year ?? item.year,
            rating: resolved.rating,
            ratingCount: resolved.ratingCount,
            genres: resolved.genres,
            countries: resolved.countries,
            intro: resolved.intro,
            coverUrl: primaryImg,
            cover: localCover,
            coverRemote: primaryImg,
            directors: resolved.directors,
            actors: resolved.actors,
            durations: resolved.durations,
            episodesCount: resolved.episodesCount,
            detailLoaded: !resolved.intro.isEmpty || !resolved.actors.isEmpty,
            source: resolved.source,
            collectionName: resolved.collectionName
        )
        let seasons = Set(item.files.compactMap { $0.season })
        let dispTitle = (item.kind == "tv" && seasons.count >= 2) ? Self.stripSeasonSuffix(resolved.title) : resolved.title
        if !dispTitle.isEmpty { item.title = dispTitle }
        else if !resolved.title.isEmpty { item.title = resolved.title }
        if let y = resolved.year { item.year = y }
        if !localCover.isEmpty { item.cover = localCover }
        if !primaryImg.isEmpty { item.coverRemote = primaryImg }
        else if !cleanFallback.isEmpty { item.coverRemote = cleanFallback }
        else if Self.isPlaceholderPosterUrl(item.coverRemote) { item.coverRemote = "" }
        item.updatedAt = JsonHelper.nowMs()
    }

    static func remoteCovers(for item: MediaItem) -> [String] {
        var seen = Set<String>()
        return [item.coverRemote, item.meta?.coverRemote ?? "", item.meta?.coverUrl ?? ""]
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter {
                guard let url = URL(string: $0), let scheme = url.scheme?.lowercased(),
                      scheme == "https" || scheme == "http", url.host != nil else { return false }
                return !isPlaceholderPosterUrl($0) && seen.insert($0).inserted
            }
    }

    public func ensureCoverDownloaded(item: inout MediaItem) async -> Bool {
        guard !Task.isCancelled, !item.manualLocked, let metadata = item.meta else { return false }
        if store.resolveLocalCoverPath(for: item) != nil { return true }
        for remote in Self.remoteCovers(for: item) {
            let local = await downloadCover(id: metadata.doubanId, urlString: remote)
            guard !Task.isCancelled else { return false }
            if local.isEmpty { continue }
            item.cover = local
            item.meta?.cover = local
            item.coverRemote = remote
            item.meta?.coverRemote = remote
            item.updatedAt = JsonHelper.nowMs()
            return true
        }
        return false
    }

    private actor CoverDownloads {
        private var active: [URL: Task<String, Never>] = [:]

        func run(_ dest: URL, load: @escaping @Sendable () async -> String) async -> String {
            if let pending = active[dest] { return await pending.value }
            let task = Task { await load() }
            active[dest] = task
            defer { active[dest] = nil }
            return await task.value
        }
    }

    private static let downloads = CoverDownloads()

    public func downloadCover(id: String, urlString: String) async -> String {
        await downloadCover(id: id, urlString: urlString, refresh: false)
    }

    private func downloadCover(id: String, urlString: String, refresh: Bool) async -> String {
        guard !Task.isCancelled, !urlString.isEmpty, !Self.isPlaceholderPosterUrl(urlString),
              let url = URL(string: urlString) else { return "" }
        let safeId = id.isEmpty ? AppStore.sha1Short(urlString, 12) : id.replacingOccurrences(of: "/", with: "_")
        let dest = store.coverDir.appendingPathComponent("\(safeId).jpg")
        return await Self.downloads.run(dest) { [session] in
            await Self.fetchCover(url: url, dest: dest, session: session, refresh: refresh)
        }
    }

    private static func fetchCover(url: URL, dest: URL, session: URLSession, refresh: Bool) async -> String {
        let path = "/covers/\(dest.lastPathComponent)"
        if !refresh, let cached = try? Data(contentsOf: dest, options: .mappedIfSafe),
           cached.count > 1500, isValidImageHeader(cached) {
            return path
        }

        let urlString = url.absoluteString
        var req = URLRequest(url: url)
        req.setValue(QuarkClient.webUA, forHTTPHeaderField: "User-Agent")
        if urlString.contains("douban") {
            req.setValue("https://movie.douban.com/", forHTTPHeaderField: "Referer")
        } else if urlString.contains("pipi.cn") || urlString.contains("meituan") {
            req.setValue("https://m.maoyan.com/", forHTTPHeaderField: "Referer")
        }
        do {
            let (data, resp) = try await session.data(for: req)
            if let http = resp as? HTTPURLResponse, http.statusCode >= 400 { return "" }
            guard data.count > 1500, Self.isValidImageHeader(data) else { return "" }
            // Foundation writes a sibling temporary file and atomically replaces the destination.
            try data.write(to: dest, options: .atomic)
            return path
        } catch {
            return ""
        }
    }
}
