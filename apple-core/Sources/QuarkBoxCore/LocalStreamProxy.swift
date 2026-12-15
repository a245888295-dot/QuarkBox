import Foundation
import Network

/// Built-in zero-privilege localhost multi-connection HTTP Range streaming accelerator (macOS / iOS shared).
/// Converts throttled single-connection cloud direct links into adaptive multi-connection 1MB streams
/// with streaming-first-chunk, straggler hedging, instant seek preemption, and expired-URL auto-renewal.
public final class LocalStreamProxy: @unchecked Sendable {
    public static let shared = LocalStreamProxy()

    private let chunkSize: Int64 = 1 * 1024 * 1024 // 1 MB bounded Range chunks
    private let minConcurrency = 2
    private let maxActiveStreams = 4
    #if os(macOS)
    private let baseConcurrency = 6
    private let maxConcurrency = 10
    private let maxCachedChunks = 96
    private let diskQueue = DispatchQueue(label: "com.quarkbox.streamproxy.cache", qos: .utility)
    private let cacheRoot = FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)
        .first?.appendingPathComponent("qb_stream_cache", isDirectory: true)
    // Accessed exclusively on diskQueue. Each slot is at most one MiB across all streams.
    private var diskOrder: [(entry: StreamEntry, idx: Int64)] = []
    private let maxDiskChunks = 384
    #else
    private let baseConcurrency = 5
    private let maxConcurrency = 8
    private let maxCachedChunks = 36
    #endif

    private func initialConcurrency(_ size: Int64) -> Int {
        #if os(macOS)
        if size > 2 * 1024 * 1024 * 1024 { return 8 }
        #endif
        return baseConcurrency
    }

    // Called with entry.lock held. Keep a RAM-only window small enough to avoid refetch loops.
    private func prefetchAhead(_ entry: StreamEntry) -> Int64 {
        #if os(macOS)
        if entry.diskAvailable { return entry.totalSize > 2 * 1024 * 1024 * 1024 ? 224 : 160 }
        return Int64(maxCachedChunks - 2)
        #else
        return 30
        #endif
    }

    private struct UpstreamStatusError: Error {
        let code: Int
        let retryMs: Int64

        init(_ http: HTTPURLResponse?) {
            code = http?.statusCode ?? 0
            let value = http?.value(forHTTPHeaderField: "Retry-After")?.trimmingCharacters(in: .whitespaces) ?? ""
            var seconds = Double(value) ?? 0
            if !value.isEmpty && Double(value) == nil {
                let formatter = DateFormatter()
                formatter.locale = Locale(identifier: "en_US_POSIX")
                formatter.timeZone = TimeZone(secondsFromGMT: 0)
                formatter.dateFormat = "EEE, dd MMM yyyy HH:mm:ss zzz"
                seconds = formatter.date(from: value)?.timeIntervalSinceNow ?? 0
            }
            retryMs = seconds.isFinite ? Int64(ceil(min(10, max(0, seconds)) * 1000)) : 0
        }
    }

    private static func contentRange(_ http: HTTPURLResponse) -> (start: Int64, end: Int64, total: Int64?)? {
        guard let raw = http.value(forHTTPHeaderField: "Content-Range") else { return nil }
        let fields = raw.split(separator: " ")
        guard fields.count == 2, fields[0].lowercased() == "bytes" else { return nil }
        let parts = fields[1].split(separator: "/", omittingEmptySubsequences: false)
        guard parts.count == 2 else { return nil }
        let bounds = parts[0].split(separator: "-", omittingEmptySubsequences: false)
        guard bounds.count == 2, let start = Int64(bounds[0]), let end = Int64(bounds[1]),
              start >= 0, end >= start else { return nil }
        let total = Int64(parts[1])
        guard parts[1] == "*" || (total ?? 0) > end else { return nil }
        return (start, end, total)
    }
    private final class StreamTaskDelegate: NSObject, URLSessionDataDelegate, @unchecked Sendable {
        let continuation: AsyncThrowingStream<Data, Error>.Continuation
        private let start: Int64
        private let end: Int64
        private let total: Int64
        private var rejected = false
        private var received: Int64 = 0

        init(continuation: AsyncThrowingStream<Data, Error>.Continuation, start: Int64, end: Int64, total: Int64) {
            self.continuation = continuation
            self.start = start
            self.end = end
            self.total = total
        }

        func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive response: URLResponse, completionHandler: @escaping (URLSession.ResponseDisposition) -> Void) {
            if let http = response as? HTTPURLResponse {
                let length = http.expectedContentLength
                let validLength = length < 0 || length == end - start + 1
                if validLength, http.statusCode == 206, let range = LocalStreamProxy.contentRange(http),
                   range.start == start, range.end == end, range.total == nil || range.total == total {
                    completionHandler(.allow)
                    return
                }
                if validLength, http.statusCode == 200, start == 0, end == total - 1 {
                    completionHandler(.allow)
                    return
                }
            }
            rejected = true
            continuation.finish(throwing: UpstreamStatusError(response as? HTTPURLResponse))
            completionHandler(.cancel)
        }

        func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
            if !rejected && !data.isEmpty {
                received += Int64(data.count)
                guard received <= end - start + 1 else {
                    rejected = true
                    continuation.finish(throwing: URLError(.badServerResponse))
                    dataTask.cancel()
                    return
                }
                continuation.yield(data)
            }
        }

        func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
            if rejected { return }
            if let err = error {
                continuation.finish(throwing: err)
            } else {
                continuation.finish()
            }
        }
    }

    private actor ChunkStreamSink {
        private let conn: NWConnection
        private let sendFn: (NWConnection, Data) async -> Bool
        private let maxRelPos: Int
        private(set) var committedOffset: Int
        private(set) var active: Bool = true
        private var sending = false
        private(set) var aborted: Bool = false

        init(conn: NWConnection, startOffset: Int, maxRelPos: Int, sendFn: @escaping (NWConnection, Data) async -> Bool) {
            self.conn = conn
            self.committedOffset = startOffset
            self.maxRelPos = maxRelPos
            self.sendFn = sendFn
        }

        func emit(chunkRelPos: Int, data: Data) async {
            // Only one send may be outstanding. The completed chunk fills any skipped tail.
            guard active, !aborted, !sending, chunkRelPos <= committedOffset else { return }
            let end = min(chunkRelPos + data.count, maxRelPos)
            guard end > committedOffset else { return }
            let slice = data.subdata(in: (committedOffset - chunkRelPos)..<(end - chunkRelPos))
            sending = true
            committedOffset = end
            if !(await sendFn(conn, slice)) {
                aborted = true
                active = false
            }
            sending = false
        }

        func finish() -> Int {
            active = false
            return committedOffset
        }
    }

    private actor UrlRefreshCoordinator {
        private var pending: Task<Bool, Never>?

        func refresh(entry: StreamEntry, revision: Int) async -> Bool {
            if let pending = pending { return await pending.value }
            if entry.lock.withLock({ entry.authRevision != revision }) { return true }
            let task = Task<Bool, Never> {
                let auth: (url: String, cookie: String)
                if let refresh = entry.refreshAuth {
                    guard let result = await refresh() else { return false }
                    auth = result
                } else {
                    guard let url = await entry.refreshUrl?() else { return false }
                    auth = (url, entry.lock.withLock { entry.cookie })
                }
                guard !auth.url.isEmpty, let url = URL(string: auth.url) else { return false }
                return entry.lock.withLock {
                    guard !entry.cancelled else { return false }
                    entry.remoteUrl = url
                    entry.cookie = auth.cookie
                    entry.authRevision += 1
                    entry.consecutive429 = 0
                    return true
                }
            }
            pending = task
            let ok = await task.value
            pending = nil
            return ok
        }
    }

    private final class InFlightItem: @unchecked Sendable {
        var task: Task<Data?, Never>?
        var isPriority: Bool
        var sink: ChunkStreamSink?
        var receivedBytes = false
        var rescued = false

        init(isPriority: Bool, sink: ChunkStreamSink?) {
            self.isPriority = isPriority
            self.sink = sink
        }
    }

    private final class StreamEntry: @unchecked Sendable {
        let token: String
        let createdAtMs: Int64 = JsonHelper.nowMs()
        var remoteUrl: URL
        var cookie: String
        var authRevision = 0
        let refreshAuth: (@Sendable () async -> (url: String, cookie: String)?)?
        let userAgent: String
        let referer: String
        let origin: String
        var contentType: String
        var totalSize: Int64
        var lastReadChunk: Int64 = -1
        var cancelled = false
        var failedPrefetch: Int64?
        var activeConcurrency: Int
        var fastChunkStreak: Int = 0
        var backoffUntilMs: Int64 = 0
        var retryAfterMs: Int64 = 0
        var consecutive429 = 0
        var diskChunks: Set<Int64> = []
        #if os(macOS)
        var diskAvailable = true
        #endif
        let refreshUrl: (@Sendable () async -> String?)?
        let refresher = UrlRefreshCoordinator()
        var chunks: [Int64: Data] = [:]
        var inFlight: [Int64: InFlightItem] = [:]
        var lru: [Int64] = []
        let lock = NSLock()

        init(token: String, remoteUrl: URL, cookie: String, userAgent: String, referer: String,
             origin: String, contentType: String, totalSize: Int64, activeConcurrency: Int,
             refreshUrl: (@Sendable () async -> String?)?,
             refreshAuth: (@Sendable () async -> (url: String, cookie: String)?)?) {
            self.refreshAuth = refreshAuth
            self.token = token
            self.remoteUrl = remoteUrl
            self.cookie = cookie
            self.userAgent = userAgent
            self.referer = referer
            self.origin = origin
            self.contentType = contentType
            self.totalSize = totalSize
            self.activeConcurrency = activeConcurrency
            self.refreshUrl = refreshUrl
        }
    }

    private let queue = DispatchQueue(label: "com.quarkbox.streamproxy", qos: .userInitiated, attributes: .concurrent)
    private let stateLock = NSLock()
    private var listener: NWListener?
    private var port: UInt16 = 0
    private var entries: [String: StreamEntry] = [:]
    private let urlSession: URLSession

    private var bytesWindow: Int64 = 0
    private var windowStartMs: Int64 = JsonHelper.nowMs()
    private var lastSpeedBps: Double = 0

    private init() {
        let cfg = URLSessionConfiguration.ephemeral
        cfg.httpMaximumConnectionsPerHost = 24
        cfg.timeoutIntervalForRequest = 20
        cfg.timeoutIntervalForResource = 60
        cfg.requestCachePolicy = .reloadIgnoringLocalCacheData
        cfg.urlCache = nil
        self.urlSession = URLSession(configuration: cfg)
        #if os(macOS)
        if let root = cacheRoot {
            diskQueue.async { try? FileManager.default.removeItem(at: root) }
        }
        #endif
    }

    public var currentSpeedBytesPerSec: Double {
        stateLock.lock()
        defer { stateLock.unlock() }
        if JsonHelper.nowMs() - windowStartMs > 5000 { return 0 }
        return lastSpeedBps
    }

    private func recordBytes(_ count: Int) {
        guard count > 0 else { return }
        stateLock.lock()
        bytesWindow += Int64(count)
        let now = JsonHelper.nowMs()
        let elapsed = now - windowStartMs
        if elapsed >= 1200 {
            lastSpeedBps = Double(bytesWindow) * 1000.0 / Double(max(100, elapsed))
            bytesWindow = 0
            windowStartMs = now
        } else if elapsed >= 300 {
            lastSpeedBps = Double(bytesWindow) * 1000.0 / Double(elapsed)
        }
        stateLock.unlock()
    }

    public func ensureStarted() -> UInt16 {
        stateLock.lock()
        if port > 0 && listener != nil {
            let p = port
            stateLock.unlock()
            return p
        }
        stateLock.unlock()

        let params = NWParameters.tcp
        params.requiredLocalEndpoint = NWEndpoint.hostPort(host: .ipv4(.loopback), port: .any)
        guard let newListener = try? NWListener(using: params) else { return 0 }

        let readySem = DispatchSemaphore(value: 0)
        var boundPort: UInt16 = 0

        newListener.stateUpdateHandler = { state in
            if case .ready = state, let p = newListener.port?.rawValue {
                boundPort = p
                readySem.signal()
            } else if case .failed = state {
                self.stateLock.lock()
                if self.listener === newListener {
                    self.listener = nil
                    self.port = 0
                }
                self.stateLock.unlock()
                readySem.signal()
            } else if case .cancelled = state {
                self.stateLock.lock()
                if self.listener === newListener {
                    self.listener = nil
                    self.port = 0
                }
                self.stateLock.unlock()
                readySem.signal()
            }
        }
        newListener.newConnectionHandler = { [weak self] conn in
            self?.handleConnection(conn)
        }
        newListener.start(queue: queue)
        _ = readySem.wait(timeout: .now() + 2.0)

        stateLock.lock()
        if port > 0 && listener != nil {
            let existing = port
            stateLock.unlock()
            newListener.cancel()
            return existing
        }
        if boundPort > 0 {
            self.listener = newListener
            self.port = boundPort
            let finalPort = self.port
            stateLock.unlock()
            return finalPort
        }
        stateLock.unlock()
        newListener.cancel()
        return 0
    }

    public func registerStream(
        remoteUrl: String,
        cookie: String,
        userAgent: String,
        referer: String,
        origin: String,
        knownSize: Int64 = 0,
        ext: String = "mkv",
        refreshUrl: (@Sendable () async -> String?)? = nil,
        refreshAuth: (@Sendable () async -> (url: String, cookie: String)?)? = nil
    ) -> String? {
        guard let url = URL(string: remoteUrl) else { return nil }
        let p = ensureStarted()
        guard p > 0 else { return nil }

        stateLock.lock()
        while entries.count >= maxActiveStreams,
              let oldestKey = entries.min(by: { $0.value.createdAtMs < $1.value.createdAtMs })?.key,
              let old = entries.removeValue(forKey: oldestKey) {
            cancelStream(old)
        }

        let cleanExt = ext.trimmingCharacters(in: CharacterSet(charactersIn: " .")).lowercased()
        let finalExt = (cleanExt.isEmpty || cleanExt.count > 6) ? "mkv" : cleanExt
        let token = String(UUID().uuidString.replacingOccurrences(of: "-", with: "").prefix(14))
        let entry = StreamEntry(
            token: token,
            remoteUrl: url,
            cookie: cookie,
            userAgent: userAgent.isEmpty ? QuarkClient.pcClientUA : userAgent,
            referer: referer.isEmpty ? "https://pan.quark.cn/" : referer,
            origin: origin,
            contentType: Self.guessContentType(finalExt),
            totalSize: knownSize > 0 ? knownSize : -1,
            activeConcurrency: initialConcurrency(knownSize),
            refreshUrl: refreshUrl,
            refreshAuth: refreshAuth
        )
        entries[token] = entry
        stateLock.unlock()

        return "http://127.0.0.1:\(p)/s/\(token).\(finalExt)"
    }

    public func unregisterStream(_ proxyUrlOrToken: String) {
        let name = URL(string: proxyUrlOrToken)?.lastPathComponent ?? proxyUrlOrToken
        guard let token = name.split(separator: ".").first else { return }
        if let entry = stateLock.withLock({ entries.removeValue(forKey: String(token)) }) {
            cancelStream(entry)
        }
    }

    private func cancelStream(_ entry: StreamEntry) {
        let tasks = entry.lock.withLock {
            entry.cancelled = true
            let tasks = entry.inFlight.values.compactMap { $0.task }
            entry.inFlight.removeAll()
            entry.chunks.removeAll()
            entry.lru.removeAll()
            entry.diskChunks.removeAll()
            return tasks
        }
        for task in tasks { task.cancel() }
        #if os(macOS)
        diskQueue.async { [self] in
            diskOrder.removeAll { $0.entry === entry }
            if let dir = cacheRoot?.appendingPathComponent(entry.token, isDirectory: true) {
                try? FileManager.default.removeItem(at: dir)
            }
        }
        #endif
    }

    private var currentEntry: StreamEntry? {
        stateLock.withLock { entries.values.max { $0.createdAtMs < $1.createdAtMs } }
    }

    public var currentBufferedAheadBytes: Int64 {
        guard let entry = currentEntry else { return 0 }
        return entry.lock.withLock {
            guard entry.lastReadChunk >= 0 else { return 0 }
            var idx = entry.lastReadChunk + 1
            let start = idx * chunkSize
            while entry.chunks[idx] != nil || entry.diskChunks.contains(idx) { idx += 1 }
            return max(0, min(idx * chunkSize, entry.totalSize) - start)
        }
    }

    public var isThrottled: Bool {
        guard let entry = currentEntry else { return false }
        return entry.lock.withLock { JsonHelper.nowMs() < entry.backoffUntilMs }
    }
    private static func guessContentType(_ ext: String) -> String {
        switch ext {
        case "mp4", "m4v": return "video/mp4"
        case "mkv": return "video/x-matroska"
        case "webm": return "video/webm"
        case "ts", "m2ts": return "video/mp2t"
        case "mov": return "video/quicktime"
        default: return "application/octet-stream"
        }
    }

    private func handleConnection(_ conn: NWConnection) {
        conn.start(queue: queue)
        receiveHeaders(conn: conn, buffer: Data())
    }

    private func receiveHeaders(conn: NWConnection, buffer: Data) {
        conn.receive(minimumIncompleteLength: 1, maximumLength: 8192) { [weak self] data, _, isComplete, error in
            guard let self = self else { conn.cancel(); return }
            if error != nil { conn.cancel(); return }
            var acc = buffer
            if let d = data { acc.append(d) }
            if let str = String(data: acc, encoding: .utf8), let endRange = str.range(of: "\r\n\r\n") {
                let headerBlock = String(str[..<endRange.lowerBound])
                Task.detached(priority: .userInitiated) {
                    await self.serveRequest(conn: conn, headerBlock: headerBlock)
                }
            } else if isComplete || acc.count > 16384 {
                conn.cancel()
            } else {
                self.receiveHeaders(conn: conn, buffer: acc)
            }
        }
    }

    private func sendData(_ conn: NWConnection, _ data: Data) async -> Bool {
        await withCheckedContinuation { cont in
            conn.send(content: data, completion: .contentProcessed { err in
                cont.resume(returning: err == nil)
            })
        }
    }

    private func serveRequest(conn: NWConnection, headerBlock: String) async {
        defer { conn.cancel() }
        let lines = headerBlock.components(separatedBy: "\r\n")
        guard let first = lines.first else { return }
        let parts = first.split(separator: " ")
        guard parts.count >= 2 else { return }
        let method = String(parts[0]).uppercased()
        var path = String(parts[1])
        if let q = path.firstIndex(of: "?") { path = String(path[..<q]) }
        guard path.hasPrefix("/s/") else {
            _ = await sendData(conn, Data("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".utf8))
            return
        }
        let seg = String(path.dropFirst(3))
        let token = seg.split(separator: ".").first.map(String.init) ?? seg

        let entry = stateLock.withLock { entries[token] }
        guard let entry = entry else {
            _ = await sendData(conn, Data("HTTP/1.1 404 Expired\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".utf8))
            return
        }

        var rangeHeader: String?
        for line in lines.dropFirst() {
            if let colon = line.firstIndex(of: ":") {
                let key = line[..<colon].trimmingCharacters(in: .whitespaces).lowercased()
                if key == "range" {
                    rangeHeader = line[line.index(after: colon)...].trimmingCharacters(in: .whitespaces)
                    break
                }
            }
        }

        if entry.lock.withLock({ entry.totalSize <= 0 }) {
            if !(await probeSize(entry: entry)) {
                _ = await sendData(conn, Data("HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".utf8))
                return
            }
        }

        let (total, contentType) = entry.lock.withLock { (entry.totalSize, entry.contentType) }
        var rangeStart: Int64 = 0
        var rangeEnd: Int64 = total - 1
        var isRange = false

        if let rh = rangeHeader, rh.lowercased().hasPrefix("bytes=") {
            let spec = rh.dropFirst(6).split(separator: ",").first.map(String.init) ?? ""
            let dashParts = spec.split(separator: "-", omittingEmptySubsequences: false)
            if dashParts.count == 2 {
                let sStr = dashParts[0].trimmingCharacters(in: .whitespaces)
                let eStr = dashParts[1].trimmingCharacters(in: .whitespaces)
                if sStr.isEmpty, let suf = Int64(eStr), suf > 0 {
                    rangeStart = max(0, total - suf)
                    rangeEnd = total - 1
                    isRange = true
                } else if let s = Int64(sStr) {
                    rangeStart = s
                    isRange = true
                    if let e = Int64(eStr) {
                        rangeEnd = min(total - 1, e)
                    } else {
                        rangeEnd = total - 1
                    }
                }
            }
        }

        if rangeStart < 0 || rangeStart >= total || rangeEnd < rangeStart {
            _ = await sendData(conn, Data("HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */\(total)\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".utf8))
            return
        }

        let contentLen = rangeEnd - rangeStart + 1
        var resp = isRange
            ? "HTTP/1.1 206 Partial Content\r\nContent-Range: bytes \(rangeStart)-\(rangeEnd)/\(total)\r\n"
            : "HTTP/1.1 200 OK\r\n"
        resp += "Content-Type: \(contentType)\r\nAccept-Ranges: bytes\r\nContent-Length: \(contentLen)\r\nConnection: close\r\n\r\n"
        guard await sendData(conn, Data(resp.utf8)) else { return }
        if method == "HEAD" { return }

        // Tiny metadata probes should not move the playback prefetch window.
        let nearEof = rangeStart > total - 2 * chunkSize && total > 8 * chunkSize
        if contentLen <= 512 * 1024 || nearEof {
            let idx = rangeStart / chunkSize
            let available = entry.lock.withLock {
                entry.chunks[idx] != nil || entry.diskChunks.contains(idx) || entry.inFlight[idx] != nil
            }
            if !available {
                let end = min(rangeEnd, rangeStart + chunkSize - 1)
                let item = InFlightItem(isPriority: true, sink: nil)
                guard let direct = await fetchSingleAttempt(entry: entry, start: rangeStart, end: end, item: item),
                      await sendData(conn, direct) else { return }
                rangeStart += Int64(direct.count)
            }
        }

        var pos = rangeStart
        while pos <= rangeEnd {
            let isCancelled = entry.lock.withLock { entry.cancelled }
            if isCancelled || Task.isCancelled { break }

            let chunkIdx = pos / chunkSize
            preemptStaleOnJump(entry: entry, chunkIdx: chunkIdx)

            let offset = Int(pos - chunkIdx * chunkSize)
            let chunkEndByte = min(total - 1, chunkIdx * chunkSize + chunkSize - 1)
            let maxRelPos = Int(min(chunkEndByte - chunkIdx * chunkSize + 1, rangeEnd - chunkIdx * chunkSize + 1))
            let sink = ChunkStreamSink(conn: conn, startOffset: offset, maxRelPos: maxRelPos) { [weak self] c, d in
                guard let self = self else { return false }
                return await self.sendData(c, d)
            }

            let chunkData = await getOrFetchChunk(entry: entry, idx: chunkIdx, sink: sink)
            var writtenUpTo = await sink.finish()
            if await sink.aborted { break }

            guard let chunkData = chunkData, !chunkData.isEmpty else {
                if writtenUpTo > offset { pos += Int64(writtenUpTo - offset) }
                break
            }
            let actualMax = min(maxRelPos, chunkData.count)
            if writtenUpTo < actualMax {
                let slice = chunkData[writtenUpTo..<actualMax]
                guard await sendData(conn, Data(slice)) else { break }
                writtenUpTo = actualMax
            }
            if writtenUpTo <= offset { break }
            pos += Int64(writtenUpTo - offset)
        }
    }

    private func buildRequest(entry: StreamEntry, start: Int64, end: Int64) -> (URLRequest, Int) {
        let (url, cookie, revision) = entry.lock.withLock { (entry.remoteUrl, entry.cookie, entry.authRevision) }
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("bytes=\(start)-\(end)", forHTTPHeaderField: "Range")
        req.setValue("identity", forHTTPHeaderField: "Accept-Encoding")
        if !entry.userAgent.isEmpty { req.setValue(entry.userAgent, forHTTPHeaderField: "User-Agent") }
        if !entry.referer.isEmpty { req.setValue(entry.referer, forHTTPHeaderField: "Referer") }
        if !entry.origin.isEmpty { req.setValue(entry.origin, forHTTPHeaderField: "Origin") }
        if !cookie.isEmpty { req.setValue(cookie, forHTTPHeaderField: "Cookie") }
        return (req, revision)
    }

    // Share the server's retry deadline across all workers, including newly promoted reads.
    private func waitForRetry(entry: StreamEntry, attempt: Int) async -> Bool {
        let jitter = attempt == 0 ? 0 : (Int64(250) << (attempt - 1)) + Int64.random(in: 50...350)
        let earliest = JsonHelper.nowMs() + jitter
        while !Task.isCancelled {
            let (cancelled, deadline) = entry.lock.withLock { (entry.cancelled, entry.retryAfterMs) }
            if cancelled { return false }
            let delay = max(earliest, deadline) - JsonHelper.nowMs()
            if delay <= 0 { return true }
            do { try await Task.sleep(nanoseconds: UInt64(delay) * 1_000_000) }
            catch { return false }
        }
        return false
    }

    private func needsRefresh(_ error: UpstreamStatusError, entry: StreamEntry, revision: Int) -> Bool {
        entry.lock.withLock {
            if error.code == 429 || error.code == 503 {
                let now = JsonHelper.nowMs()
                entry.activeConcurrency = max(minConcurrency, entry.activeConcurrency / 2)
                entry.fastChunkStreak = 0
                entry.retryAfterMs = max(entry.retryAfterMs, now + max(500, error.retryMs))
                entry.backoffUntilMs = max(entry.backoffUntilMs, now + 20_000 + error.retryMs)
            }
            if revision != entry.authRevision { return false }
            entry.consecutive429 = error.code == 429 ? entry.consecutive429 + 1 : 0
            return error.code == 403 || error.code == 410 || entry.consecutive429 >= 2
        }
    }

    private func probeSize(entry: StreamEntry) async -> Bool {
        var refreshed = false
        for attempt in 0..<3 {
            guard await waitForRetry(entry: entry, attempt: attempt) else { return false }
            let (req, revision) = buildRequest(entry: entry, start: 0, end: 65535)
            // Inspect headers only, even if the origin ignores Range for a multi-GB file.
            guard let (_, response) = try? await urlSession.bytes(for: req),
                  let http = response as? HTTPURLResponse else { continue }
            let total: Int64
            if http.statusCode == 206, let range = Self.contentRange(http),
               range.start == 0, range.end <= 65535, let size = range.total {
                total = size
            } else if http.statusCode == 200, http.expectedContentLength > 0 {
                total = http.expectedContentLength
            } else {
                let error = UpstreamStatusError(http)
                if needsRefresh(error, entry: entry, revision: revision) {
                    if !refreshed {
                        refreshed = true
                        if await entry.refresher.refresh(entry: entry, revision: revision) { continue }
                    }
                    return false
                }
                if error.code == 429 || error.code == 503 { continue }
                return false
            }
            return entry.lock.withLock {
                guard !entry.cancelled else { return false }
                if entry.totalSize <= 0 {
                    entry.totalSize = total
                    entry.consecutive429 = 0
                    if JsonHelper.nowMs() >= entry.backoffUntilMs {
                        entry.activeConcurrency = initialConcurrency(total)
                    }
                    if let type = http.value(forHTTPHeaderField: "Content-Type"), !type.isEmpty {
                        entry.contentType = type
                    }
                }
                return true
            }
        }
        return false
    }

    private func preemptStaleOnJump(entry: StreamEntry, chunkIdx: Int64) {
        var toCancel: [Task<Data?, Never>] = []
        entry.lock.withLock {
            let prev = entry.lastReadChunk
            entry.lastReadChunk = chunkIdx
            if let failed = entry.failedPrefetch, failed <= chunkIdx { entry.failedPrefetch = nil }
            if prev >= 0 && abs(chunkIdx - prev) > 4 {
                entry.failedPrefetch = nil
                let last = chunkIdx + prefetchAhead(entry)
                for (k, item) in entry.inFlight where k < chunkIdx || k > last {
                    if let task = item.task { toCancel.append(task) }
                    entry.inFlight.removeValue(forKey: k)
                }
            }
        }
        for task in toCancel { task.cancel() }
    }

    #if os(macOS)
    // Disk I/O never holds entry.lock. Cleanup, reads and atomic publication share one queue.
    private func readDisk(_ entry: StreamEntry, idx: Int64, length: Int) async -> Data? {
        await withCheckedContinuation { (cont: CheckedContinuation<Data?, Never>) in
            diskQueue.async {
                let result: Data? = {
                    guard entry.lock.withLock({ entry.diskChunks.contains(idx) }),
                          let root = cacheRoot else { return nil }
                    let file = root.appendingPathComponent(entry.token).appendingPathComponent("\(idx).chk")
                    if let data = try? Data(contentsOf: file), data.count == length { return data }
                    try? FileManager.default.removeItem(at: file)
                    diskOrder.removeAll { $0.entry === entry && $0.idx == idx }
                    entry.lock.withLock { _ = entry.diskChunks.remove(idx) }
                    return nil
                }()
                cont.resume(returning: result)
            }
        }
    }

    private func writeDisk(_ data: Data, entry: StreamEntry, idx: Int64, item: InFlightItem) async {
        await withCheckedContinuation { (cont: CheckedContinuation<Void, Never>) in
            diskQueue.async {
                defer { cont.resume() }
                guard entry.lock.withLock({ entry.diskAvailable && !entry.cancelled &&
                    entry.inFlight[idx] === item && !entry.diskChunks.contains(idx) }) else { return }
                let fm = FileManager.default
                var saved = false
                defer {
                    if !saved { entry.lock.withLock { entry.diskAvailable = false } }
                }
                guard let root = cacheRoot else { return }
                let dir = root.appendingPathComponent(entry.token, isDirectory: true)
                let tmp = dir.appendingPathComponent("\(idx).tmp")
                do {
                    try fm.createDirectory(at: dir, withIntermediateDirectories: true)
                    let volume = try dir.resourceValues(forKeys: [.volumeAvailableCapacityKey])
                    guard let free = volume.volumeAvailableCapacity, free >= 256 * 1024 * 1024 else { return }
                    while diskOrder.count >= maxDiskChunks {
                        let old = diskOrder[0]
                        let file = root.appendingPathComponent(old.entry.token).appendingPathComponent("\(old.idx).chk")
                        if fm.fileExists(atPath: file.path) { try fm.removeItem(at: file) }
                        diskOrder.removeFirst()
                        old.entry.lock.withLock { _ = old.entry.diskChunks.remove(old.idx) }
                    }
                    try data.write(to: tmp)
                    try fm.moveItem(at: tmp, to: dir.appendingPathComponent("\(idx).chk"))
                    diskOrder.append((entry, idx))
                    entry.lock.withLock { _ = entry.diskChunks.insert(idx) }
                    saved = true
                } catch {
                    try? fm.removeItem(at: tmp)
                }
            }
        }
    }
    #endif

    private func triggerPrefetch(entry: StreamEntry, currentChunk: Int64) {
        entry.lock.withLock {
            guard !entry.cancelled, entry.totalSize > 0, currentChunk == entry.lastReadChunk else { return }
            var conc = max(minConcurrency, min(maxConcurrency, entry.activeConcurrency))
            if JsonHelper.nowMs() < entry.backoffUntilMs { conc = minConcurrency }
            let maxChunk = (entry.totalSize - 1) / chunkSize
            for off in 1...prefetchAhead(entry) {
                let idx = currentChunk + off
                if idx > maxChunk || entry.inFlight.count >= conc { break }
                if idx == entry.failedPrefetch { continue }
                if entry.chunks[idx] != nil || entry.diskChunks.contains(idx) || entry.inFlight[idx] != nil { continue }
                let item = InFlightItem(isPriority: false, sink: nil)
                entry.inFlight[idx] = item
                item.task = startChunkLocked(entry: entry, idx: idx, item: item)
            }
        }
    }

    // Caller reserves the slot and installs its task in the same critical section.
    private func startChunkLocked(entry: StreamEntry, idx: Int64, item: InFlightItem) -> Task<Data?, Never> {
        let start = idx * chunkSize
        let end = min(entry.totalSize - 1, start + chunkSize - 1)
        let onDisk = entry.diskChunks.contains(idx)
        return Task.detached(priority: item.isPriority ? .userInitiated : .utility) { [self] in
            var data: Data?
            #if os(macOS)
            if onDisk { data = await readDisk(entry, idx: idx, length: Int(end - start + 1)) }
            #endif
            if data == nil {
                data = await fetchSingleAttempt(entry: entry, start: start, end: end, item: item)
                #if os(macOS)
                if let data = data, !Task.isCancelled { await writeDisk(data, entry: entry, idx: idx, item: item) }
                #endif
            }
            storeChunkInCache(entry: entry, idx: idx, item: item, data: data)
            return Task.isCancelled ? nil : data
        }
    }

    private func storeChunkInCache(entry: StreamEntry, idx: Int64, item: InFlightItem, data: Data?) {
        let current: Int64? = entry.lock.withLock {
            guard entry.inFlight[idx] === item else { return nil }
            entry.inFlight.removeValue(forKey: idx)
            guard !entry.cancelled, !Task.isCancelled else { return nil }
            guard let data = data, !data.isEmpty else {
                // Do not restart an exhausted retry budget on every neighboring completion.
                if idx > entry.lastReadChunk { entry.failedPrefetch = min(entry.failedPrefetch ?? idx, idx) }
                return nil
            }
            entry.chunks[idx] = data
            entry.lru.removeAll { $0 == idx }
            entry.lru.append(idx)
            if entry.chunks.count > maxCachedChunks {
                let first = entry.lastReadChunk
                let last = first + prefetchAhead(entry)
                let evict = entry.lru.first { $0 < first || $0 > last }
                    ?? entry.lru.first { entry.diskChunks.contains($0) }
                    ?? entry.lru.max() ?? idx
                entry.lru.removeAll { $0 == evict }
                entry.chunks.removeValue(forKey: evict)
            }
            return entry.lastReadChunk >= 0 ? entry.lastReadChunk : nil
        }
        if let current = current {
            queue.async { [self] in triggerPrefetch(entry: entry, currentChunk: current) }
        }
    }

    private func getOrFetchChunk(entry: StreamEntry, idx: Int64, sink: ChunkStreamSink) async -> Data? {
        var pending: Task<Data?, Never>?
        let cached: Data? = entry.lock.withLock {
            guard !entry.cancelled else { return nil }
            if let data = entry.chunks[idx] {
                entry.lru.removeAll { $0 == idx }
                entry.lru.append(idx)
                return data
            }
            if let item = entry.inFlight[idx] {
                item.isPriority = true
                item.sink = sink
                pending = item.task
            } else {
                let item = InFlightItem(isPriority: true, sink: sink)
                entry.inFlight[idx] = item
                item.task = startChunkLocked(entry: entry, idx: idx, item: item)
                pending = item.task
            }
            return nil
        }
        triggerPrefetch(entry: entry, currentChunk: idx)
        if let cached = cached { return cached }
        return await pending?.value
    }

    private enum DownloadResult: Sendable {
        case data(Data)
        case failed(UpstreamStatusError?)
        case skipped
    }

    private func download(entry: StreamEntry, request: URLRequest, start: Int64, end: Int64,
                          item: InFlightItem) async -> DownloadResult {
        let total = entry.lock.withLock { entry.totalSize }
        let expected = Int(end - start + 1)
        guard expected > 0, expected <= Int(chunkSize), !Task.isCancelled else { return .failed(nil) }
        let stream = AsyncThrowingStream<Data, Error> { continuation in
            let delegate = StreamTaskDelegate(continuation: continuation, start: start, end: end, total: total)
            let task = urlSession.dataTask(with: request)
            task.delegate = delegate
            continuation.onTermination = { @Sendable [weak task] _ in task?.cancel() }
            task.resume()
        }
        var acc = Data()
        acc.reserveCapacity(expected)
        do {
            for try await packet in stream {
                guard !Task.isCancelled, packet.count <= Int(chunkSize) + 65536 - acc.count,
                      packet.count <= expected - acc.count else { return .failed(nil) }
                let (cancelled, sink) = entry.lock.withLock {
                    item.receivedBytes = true
                    return (entry.cancelled, item.sink)
                }
                if cancelled { return .failed(nil) }
                let offset = acc.count
                acc.append(packet)
                recordBytes(packet.count)
                if let sink = sink {
                    await sink.emit(chunkRelPos: offset, data: packet)
                    if await sink.aborted { return .failed(nil) }
                }
            }
            if acc.count == expected && !Task.isCancelled { return .data(acc) }
        } catch let error as UpstreamStatusError {
            return .failed(error)
        } catch {
            return .failed(nil)
        }
        return .failed(nil)
    }

    private func fetchSingleAttempt(entry: StreamEntry, start: Int64, end: Int64, item: InFlightItem) async -> Data? {
        var attempts = 0
        var bonusAttempts = 0
        while !Task.isCancelled {
            let limit = entry.lock.withLock { (item.isPriority ? 5 : 3) + bonusAttempts }
            guard attempts < limit, await waitForRetry(entry: entry, attempt: attempts) else { return nil }
            if let sink = entry.lock.withLock({ item.sink }), await sink.aborted { return nil }
            let (req, revision) = buildRequest(entry: entry, start: start, end: end)
            let started = JsonHelper.nowMs()
            attempts += 1
            let canRescue = entry.lock.withLock { !item.rescued && !item.receivedBytes && attempts < 5 }
            let result = await withTaskGroup(of: DownloadResult.self, returning: DownloadResult.self) { group in
                group.addTask { await self.download(entry: entry, request: req, start: start, end: end, item: item) }
                if canRescue {
                    group.addTask {
                        do { try await Task.sleep(nanoseconds: 6_100_000_000) }
                        catch { return .skipped }
                        // A promoted prefetch uses the same budget. Never race a retry sleep.
                        let rescue = entry.lock.withLock {
                            guard !Task.isCancelled, !entry.cancelled, item.isPriority, !item.receivedBytes,
                                  !item.rescued, revision == entry.authRevision,
                                  JsonHelper.nowMs() >= entry.retryAfterMs else { return false }
                            item.rescued = true
                            return true
                        }
                        guard rescue else { return .skipped }
                        return await self.download(entry: entry, request: req, start: start, end: end, item: item)
                    }
                }
                defer { group.cancelAll() }
                while let next = await group.next() {
                    switch next {
                    case .skipped: continue
                    case .failed(nil) where canRescue && entry.lock.withLock({ item.rescued }): continue
                    default: return next
                    }
                }
                return .failed(nil)
            }
            if canRescue && entry.lock.withLock({ item.rescued }) { attempts += 1 }
            if Task.isCancelled { return nil }
            switch result {
            case .data(let data):
                entry.lock.withLock {
                    let now = JsonHelper.nowMs()
                    if revision == entry.authRevision { entry.consecutive429 = 0 }
                    if now - started < 2000 && now >= entry.backoffUntilMs {
                        entry.fastChunkStreak += 1
                        if entry.fastChunkStreak >= 4 {
                            entry.activeConcurrency = min(maxConcurrency, entry.activeConcurrency + 1)
                            entry.fastChunkStreak = 0
                        }
                    } else {
                        entry.fastChunkStreak = 0
                    }
                }
                return data
            case .failed(let error?):
                if needsRefresh(error, entry: entry, revision: revision) {
                    if await entry.refresher.refresh(entry: entry, revision: revision),
                       attempts >= limit, bonusAttempts == 0 {
                        bonusAttempts = 1
                    }
                }
            default: break
            }
        }
        return nil
    }
}
