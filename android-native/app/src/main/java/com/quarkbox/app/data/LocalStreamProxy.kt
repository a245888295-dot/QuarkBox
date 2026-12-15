package com.quarkbox.app.data

import android.content.Context
import android.content.Intent
import android.net.Uri
import kotlinx.coroutines.runBlocking
import okhttp3.Call
import okhttp3.ConnectionPool
import okhttp3.Dispatcher
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import java.io.File
import java.util.concurrent.ExecutorCompletionService
import kotlin.random.Random
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.OutputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import java.util.concurrent.Future
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicLong
import kotlin.math.abs

/**
 * Built-in zero-privilege localhost multi-connection HTTP Range streaming accelerator for Android / Android TV.
 * 1) Turns throttled single-connection Quark/115 direct URLs (~100 KB/s) into adaptive multi-connection 1MB streams
 *    with streaming-first-chunk, straggler hedging, instant seek preemption, and expired-URL auto-renewal.
 * 2) Allows external TV/Projector players (Kodi / Nova / MX Player / VLC / Dangbei) to play Quark & 115 raw streams
 *    via http://127.0.0.1:<port>/s/<token>.mkv with full Cookie/UA/Referer injection handled transparently!
 */
object LocalStreamProxy {
    private const val CHUNK_SIZE = 1 * 1024 * 1024L // 1 MB bounded Range chunks
    private const val MIN_CONCURRENCY = 2
    private const val BASE_CONCURRENCY = 6
    private const val MAX_CONCURRENCY = 10
    private const val MAX_RAM_CHUNKS = 32
    private const val MAX_DISK_CHUNKS = 288
    private const val MIN_FREE_BYTES = 256L * 1024 * 1024
    private const val LARGE_STREAM = 2L * 1024 * 1024 * 1024
    private const val MAX_ACTIVE_STREAMS = 4        // Keep concurrent player + external handoff streams alive

    private class ChunkStreamSink(
        private val out: OutputStream,
        startOffset: Int,
        private val maxRelPos: Int
    ) {
        @Volatile var committedOffset: Int = startOffset
        @Volatile var active: Boolean = true
        @Volatile var aborted: Boolean = false
        private val lock = Any()

        fun emit(chunkRelPos: Int, buf: ByteArray, count: Int) {
            if (!active || aborted || count <= 0 || chunkRelPos >= maxRelPos) return
            synchronized(lock) {
                if (!active || aborted) return
                if (chunkRelPos > committedOffset) return
                val endAvail = minOf(chunkRelPos + count, maxRelPos)
                if (endAvail > committedOffset) {
                    val from = maxOf(chunkRelPos, committedOffset)
                    val writeCount = endAvail - from
                    val bufOff = from
                    if (writeCount > 0 && bufOff >= 0 && bufOff + writeCount <= buf.size) {
                        try {
                            out.write(buf, bufOff, writeCount)
                            out.flush()
                            committedOffset = endAvail
                        } catch (_: Exception) {
                            aborted = true
                            active = false
                        }
                    }
                }
            }
        }

        fun finish(): Int {
            synchronized(lock) {
                active = false
                return committedOffset
            }
        }
    }

    private class InFlightItem {
        val aborted = AtomicBoolean(false)
        var readers = 0
        var independent = false
        @Volatile var isPriority: Boolean = false
        @Volatile var sink: ChunkStreamSink? = null
        @Volatile var future: Future<ByteArray?>? = null
        @Volatile var primaryCall: Call? = null
        @Volatile var hedgeCall: Call? = null
        fun cancelNow() {
            aborted.set(true)
            runCatching { primaryCall?.cancel() }
            runCatching { hedgeCall?.cancel() }
            runCatching { future?.cancel(true) }
        }
    }

    private class StreamEntry(
        val token: String,
        @Volatile var remoteUrl: String,
        @Volatile var cookie: String,
        val userAgent: String,
        val referer: String,
        val origin: String,
        @Volatile var contentType: String,
        @Volatile var totalSize: Long,
        val refreshUrl: (suspend () -> String?)?,
        val refreshAuth: (suspend () -> Pair<String, String>?)?
    ) {
        val createdAtMs = System.currentTimeMillis()
        @Volatile var lastReadChunk = -1L
        var readerId = -1L
        var prefetchAhead = if (totalSize > LARGE_STREAM) 192L else 96L
        var activeConcurrency = if (totalSize > LARGE_STREAM) 8 else BASE_CONCURRENCY
        var fastChunkStreak = 0
        @Volatile var backoffUntilMs = 0L
        @Volatile var retryAfterUntilMs = 0L
        var lastRefreshMs = 0L
        var authVersion = 0L
        val refreshLock = Any()
        val probeLock = Any()
        val probe = InFlightItem()
        val cancelled = AtomicBoolean(false)
        val lock = Any()
        val chunks = LinkedHashMap<Long, ByteArray>(MAX_RAM_CHUNKS, 0.75f, true)
        val diskDir = cacheRoot?.let { File(it, token) }
        val diskLock = Any()
        val disk = LinkedHashMap<Long, Int>(MAX_DISK_CHUNKS, 0.75f, true)
        var diskAvailable = diskDir != null
        val failedPrefetch = HashSet<Long>()
        val inFlight = HashMap<Long, InFlightItem>()
    }

    private val clientPool = Executors.newCachedThreadPool()
    private val fetchPool = Executors.newCachedThreadPool()
    private val http: OkHttpClient = OkHttpClient.Builder()
        .dispatcher(Dispatcher().apply {
            maxRequests = 64
            maxRequestsPerHost = 24
        })
        .connectionPool(ConnectionPool(24, 90, TimeUnit.SECONDS))
        .connectTimeout(20, TimeUnit.SECONDS)
        .readTimeout(35, TimeUnit.SECONDS)
        .followRedirects(true)
        .followSslRedirects(true)
        .build()

    private val entries = ConcurrentHashMap<String, StreamEntry>()
    private val startLock = Any()
    @Volatile private var serverSocket: ServerSocket? = null
    @Volatile private var boundPort: Int = 0

    @Volatile private var cacheRoot: File? = null
    @Volatile private var activeEntry: StreamEntry? = null
    private val readerIds = AtomicLong()
    private val contentRange = Regex("""bytes (\d+)-(\d+)/(\d+|\*)""", RegexOption.IGNORE_CASE)
    private val retryDelays = longArrayOf(400L, 900L, 1800L, 3200L)

    fun initCacheDir(cacheDir: File) {
        val root = File(cacheDir, "qb_stream_cache")
        runCatching {
            if (!root.isDirectory && !root.mkdirs()) return
            // Snapshot before registrations, then remove stale directories off the main thread.
            val stale = root.listFiles().orEmpty()
            cacheRoot = root
            clientPool.execute { stale.forEach { runCatching { it.deleteRecursively() } } }
        }
    }

    val currentBufferedAheadBytes: Long
        get() {
            val entry = activeEntry ?: return 0L
            synchronized(entry.lock) {
                if (entry.cancelled.get() || entry.lastReadChunk < 0) return 0L
                var bytes = 0L
                // Count contiguous playable bytes once, including a short final chunk.
                for (idx in entry.lastReadChunk + 1..entry.lastReadChunk + entry.prefetchAhead) {
                    if (idx !in entry.chunks && idx !in entry.disk) break
                    bytes += minOf(CHUNK_SIZE, entry.totalSize - idx * CHUNK_SIZE)
                }
                return bytes
            }
        }

    val isThrottled: Boolean
        get() = System.currentTimeMillis() < (activeEntry?.backoffUntilMs ?: 0L)

    private val bytesWindow = AtomicLong(0L)
    private val windowStartMs = AtomicLong(System.currentTimeMillis())
    @Volatile private var lastSpeedBps: Double = 0.0

    val currentSpeedBytesPerSec: Double
        get() {
            val elapsed = System.currentTimeMillis() - windowStartMs.get()
            if (elapsed > 5000L) return 0.0
            return lastSpeedBps
        }

    private fun recordBytes(count: Int) {
        if (count <= 0) return
        val total = bytesWindow.addAndGet(count.toLong())
        val now = System.currentTimeMillis()
        val start = windowStartMs.get()
        val elapsed = now - start
        if (elapsed >= 1200L) {
            if (windowStartMs.compareAndSet(start, now)) {
                val snap = bytesWindow.getAndSet(0L)
                lastSpeedBps = (snap * 1000.0) / elapsed.coerceAtLeast(100L)
            }
        } else if (elapsed >= 300L) {
            lastSpeedBps = (total * 1000.0) / elapsed
        }
    }

    private fun ensureStarted(): Int {
        if (boundPort > 0 && serverSocket?.isClosed == false) return boundPort
        synchronized(startLock) {
            if (boundPort > 0 && serverSocket?.isClosed == false) return boundPort
            val ss = ServerSocket(0, 32, InetAddress.getByName("127.0.0.1"))
            serverSocket = ss
            boundPort = ss.localPort
            clientPool.execute { acceptLoop(ss) }
            return boundPort
        }
    }

    @Synchronized
    fun unregisterStream(proxyUrlOrToken: String) {
        val token = proxyUrlOrToken.substringBefore('?').substringAfterLast('/').substringBefore('.')
        val entry = entries.remove(token) ?: return
        entry.cancelled.set(true)
        if (activeEntry === entry) activeEntry = entries.values.maxByOrNull { it.createdAtMs }
        val pending = synchronized(entry.lock) {
            entry.chunks.clear()
            entry.disk.clear()
            entry.inFlight.values.toList().also { entry.inFlight.clear() }
        }
        entry.probe.cancelNow()
        pending.forEach { it.cancelNow() }
        clientPool.execute {
            synchronized(entry.diskLock) { entry.diskDir?.deleteRecursively() }
        }
    }

    @Synchronized
    fun registerStream(
        remoteUrl: String,
        cookie: String,
        userAgent: String,
        referer: String,
        origin: String,
        knownSize: Long = 0L,
        ext: String = "mkv",
        refreshUrl: (suspend () -> String?)? = null,
        refreshAuth: (suspend () -> Pair<String, String>?)? = null,
        isExternal: Boolean = false
    ): String {
        val port = ensureStarted()
        while (entries.size >= MAX_ACTIVE_STREAMS) {
            val oldest = entries.values.minByOrNull { it.createdAtMs } ?: break
            unregisterStream(oldest.token)
        }
        val cleanExt = ext.trim().trimStart('.').lowercase().takeIf { it.isNotEmpty() && it.length <= 6 } ?: "mkv"
        val token = UUID.randomUUID().toString().replace("-", "").take(14)
        val entry = StreamEntry(
            token = token,
            remoteUrl = remoteUrl,
            cookie = cookie,
            userAgent = userAgent.ifBlank { QuarkClient.PC_CLIENT_UA },
            referer = referer.ifBlank { "https://pan.quark.cn/" },
            origin = origin,
            contentType = guessContentType(cleanExt),
            totalSize = if (knownSize > 0L) knownSize else -1L,
            refreshUrl = refreshUrl,
            refreshAuth = refreshAuth
        )
        entries[token] = entry
        if (!isExternal) activeEntry = entry
        return "http://127.0.0.1:$port/s/$token.$cleanExt"
    }

    private fun guessContentType(ext: String): String = when (ext) {
        "mp4", "m4v" -> "video/mp4"
        "mkv" -> "video/x-matroska"
        "webm" -> "video/webm"
        "ts", "m2ts" -> "video/mp2t"
        "mov" -> "video/quicktime"
        else -> "application/octet-stream"
    }

    private fun acceptLoop(ss: ServerSocket) {
        while (!ss.isClosed) {
            try {
                val sock = ss.accept()
                sock.tcpNoDelay = true
                sock.sendBufferSize = 512 * 1024
                val readerId = readerIds.incrementAndGet()
                clientPool.execute { handleClient(sock, readerId) }
            } catch (_: Exception) {
                if (ss.isClosed) break
            }
        }
    }

    private fun handleClient(sock: Socket, readerId: Long) {
        sock.use { s ->
            try {
                val input = BufferedInputStream(s.getInputStream(), 8192)
                val out = s.getOutputStream()
                val headerBlock = readHeaders(input)
                if (headerBlock.isBlank()) return
                val lines = headerBlock.split("\r\n").filter { it.isNotBlank() }
                if (lines.isEmpty()) return
                val parts = lines[0].split(' ')
                if (parts.size < 2) return
                val method = parts[0].uppercase()
                val path = parts[1].substringBefore('?')
                if (!path.startsWith("/s/")) {
                    writeStatus(out, 404, "Not Found")
                    return
                }
                val token = path.removePrefix("/s/").substringBefore('.')
                val entry = entries[token]
                if (entry == null) {
                    writeStatus(out, 404, "Stream Expired")
                    return
                }

                var rangeHdr: String? = null
                for (i in 1 until lines.size) {
                    val colon = lines[i].indexOf(':')
                    if (colon > 0 && lines[i].substring(0, colon).trim().equals("Range", ignoreCase = true)) {
                        rangeHdr = lines[i].substring(colon + 1).trim()
                        break
                    }
                }

                if (entry.totalSize <= 0L && !probeSize(entry)) {
                    writeStatus(out, 502, "Upstream Error")
                    return
                }

                val total = entry.totalSize
                var rangeStart = 0L
                var rangeEnd = total - 1L
                var isRange = false

                if (!rangeHdr.isNullOrBlank() && rangeHdr.lowercase().startsWith("bytes=")) {
                    val spec = rangeHdr.substring(6).substringBefore(',').trim()
                    val dash = spec.indexOf('-')
                    if (dash >= 0) {
                        val sPart = spec.substring(0, dash).trim()
                        val ePart = spec.substring(dash + 1).trim()
                        if (sPart.isEmpty() && ePart.isNotEmpty()) {
                            val suf = ePart.toLongOrNull() ?: 0L
                            if (suf > 0L) {
                                rangeStart = (total - suf).coerceAtLeast(0L)
                                rangeEnd = total - 1L
                                isRange = true
                            }
                        } else {
                            val st = sPart.toLongOrNull()
                            if (st != null) {
                                rangeStart = st
                                isRange = true
                                val en = ePart.toLongOrNull()
                                rangeEnd = if (en != null) en.coerceAtMost(total - 1L) else (total - 1L)
                            }
                        }
                    }
                }

                if (rangeStart < 0L || rangeStart >= total || rangeEnd < rangeStart) {
                    out.write("HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */$total\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".toByteArray())
                    out.flush()
                    return
                }

                val contentLen = rangeEnd - rangeStart + 1L
                val head = buildString {
                    if (isRange) {
                        append("HTTP/1.1 206 Partial Content\r\n")
                        append("Content-Range: bytes $rangeStart-$rangeEnd/$total\r\n")
                    } else {
                        append("HTTP/1.1 200 OK\r\n")
                    }
                    append("Content-Type: ${entry.contentType}\r\n")
                    append("Accept-Ranges: bytes\r\n")
                    append("Content-Length: $contentLen\r\n")
                    append("Connection: close\r\n\r\n")
                }
                out.write(head.toByteArray(Charsets.US_ASCII))
                out.flush()
                if (method == "HEAD") return

                // Metadata and tail probes share the cache without stealing the playback window.
                val probe = contentLen <= CHUNK_SIZE / 2
                var pos = rangeStart
                while (pos <= rangeEnd && !entry.cancelled.get()) {
                    val chunkIdx = pos / CHUNK_SIZE
                    val leading = preemptStaleOnJump(entry, chunkIdx, readerId, pos == rangeStart, probe)
                    val off = (pos - chunkIdx * CHUNK_SIZE).toInt()
                    val chunkEndByte = minOf(total - 1L, chunkIdx * CHUNK_SIZE + (CHUNK_SIZE - 1L))
                    val maxRelPos = minOf(chunkEndByte - chunkIdx * CHUNK_SIZE + 1L, rangeEnd - chunkIdx * CHUNK_SIZE + 1L).toInt()
                    val sink = ChunkStreamSink(out, off, maxRelPos)

                    val data = getOrFetchChunk(entry, chunkIdx, leading, sink)
                    val writtenUpTo = sink.finish()
                    if (sink.aborted) break

                    if (data == null || data.isEmpty()) {
                        if (writtenUpTo > off) pos += (writtenUpTo - off)
                        break
                    }
                    val actualMax = minOf(maxRelPos, data.size)
                    if (writtenUpTo < actualMax) {
                        out.write(data, writtenUpTo, actualMax - writtenUpTo)
                    }
                    if (actualMax <= off) break
                    pos += (actualMax - off)
                }
                out.flush()
            } catch (_: Exception) {
                // Normal on player seek/close
            }
        }
    }

    private fun readHeaders(input: BufferedInputStream): String {
        val baos = ByteArrayOutputStream()
        var prev3 = 0
        var prev2 = 0
        var prev1 = 0
        while (baos.size() < 16384) {
            val b = input.read()
            if (b < 0) break
            baos.write(b)
            if (prev3 == '\r'.code && prev2 == '\n'.code && prev1 == '\r'.code && b == '\n'.code) {
                return baos.toString("US-ASCII").dropLast(4)
            }
            prev3 = prev2
            prev2 = prev1
            prev1 = b
        }
        return ""
    }

    private fun writeStatus(out: OutputStream, code: Int, msg: String) {
        runCatching {
            out.write("HTTP/1.1 $code $msg\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".toByteArray())
            out.flush()
        }
    }

    private fun buildRequest(entry: StreamEntry, start: Long, end: Long): Request =
        synchronized(entry.lock) {
            Request.Builder()
                .url(entry.remoteUrl)
                .tag(Long::class.javaObjectType, entry.authVersion)
                .header("Range", "bytes=$start-$end")
                .header("Accept-Encoding", "identity")
                .header("User-Agent", entry.userAgent)
                .header("Referer", entry.referer)
                .apply {
                    if (entry.origin.isNotBlank()) header("Origin", entry.origin)
                    if (entry.cookie.isNotBlank()) header("Cookie", entry.cookie)
                }.build()
        }

    private fun refresh(entry: StreamEntry, request: Request) {
        if (entry.refreshAuth == null && entry.refreshUrl == null) return
        synchronized(entry.refreshLock) {
            if (entry.cancelled.get() || Thread.currentThread().isInterrupted ||
                request.tag(Long::class.javaObjectType) != entry.authVersion ||
                System.currentTimeMillis() - entry.lastRefreshMs < 15_000L) return
            val auth = runBlocking {
                entry.refreshAuth?.invoke() ?: entry.refreshUrl?.invoke()?.let { it to entry.cookie }
            } ?: return
            if (auth.first.isBlank()) return
            synchronized(entry.lock) {
                entry.remoteUrl = auth.first
                entry.cookie = auth.second
                entry.authVersion++
                entry.lastRefreshMs = System.currentTimeMillis()
            }
        }
    }

    private fun throttle(entry: StreamEntry, res: Response) {
        val now = System.currentTimeMillis()
        val retryMs = res.header("Retry-After")?.trim()?.toLongOrNull()?.coerceIn(0L, 10L)?.times(1000L)
            ?: res.headers.getDate("Retry-After")?.let { (it.time - now).coerceIn(0L, 10_000L) }
            ?: 0L
        synchronized(entry.lock) {
            entry.activeConcurrency = maxOf(MIN_CONCURRENCY, entry.activeConcurrency / 2)
            entry.fastChunkStreak = 0
            entry.retryAfterUntilMs = maxOf(entry.retryAfterUntilMs, now + retryMs)
            entry.backoffUntilMs = maxOf(entry.backoffUntilMs, now + 20_000L + retryMs)
        }
    }

    private fun waitForRetry(entry: StreamEntry, item: InFlightItem, attempt: Int): Boolean {
        val delay = if (attempt == 0) 0L else retryDelays[attempt - 1] + Random.nextLong(0L, 180L)
        val until = System.currentTimeMillis() + delay
        while (!entry.cancelled.get() && !item.aborted.get() && !Thread.currentThread().isInterrupted) {
            val left = maxOf(until, entry.retryAfterUntilMs) - System.currentTimeMillis()
            if (left <= 0L) return true
            Thread.sleep(minOf(100L, left))
        }
        return false
    }

    private fun probeSize(entry: StreamEntry): Boolean = synchronized(entry.probeLock) {
        if (entry.totalSize > 0) return true
        val item = entry.probe
        var previous429 = false
        for (attempt in 0 until 3) {
            if (!waitForRetry(entry, item, attempt)) break
            val req = buildRequest(entry, 0, 0)
            var status = 0
            runCatching {
                val call = http.newCall(req)
                item.primaryCall = call
                if (entry.cancelled.get()) return false
                call.execute().use { res ->
                    status = res.code
                    val size = when (status) {
                        206 -> {
                            val parts = contentRange.matchEntire(res.header("Content-Range").orEmpty())?.groupValues
                            if (parts == null || parts[1] != "0" || parts[2] != "0") return@use
                            parts[3].toLongOrNull()
                        }
                        200 -> res.header("Content-Length")?.toLongOrNull()
                        429, 503 -> { throttle(entry, res); null }
                        else -> null
                    } ?: return@use
                    if (size <= 0L) return@use
                    res.header("Content-Type")?.takeIf { it.isNotBlank() }?.let { entry.contentType = it }
                    if (size > LARGE_STREAM) {
                        entry.prefetchAhead = 192L
                        if (System.currentTimeMillis() >= entry.backoffUntilMs) entry.activeConcurrency = 8
                    }
                    entry.totalSize = size
                    return true
                }
                if (status == 403 || status == 410 || (status == 429 && previous429)) refresh(entry, req)
            }
            previous429 = status == 429
        }
        false
    }

    private fun preemptStaleOnJump(
        entry: StreamEntry, idx: Long, readerId: Long, first: Boolean, probe: Boolean
    ): Boolean {
        val stale = ArrayList<InFlightItem>()
        synchronized(entry.lock) {
            val prev = entry.lastReadChunk
            if (entry.cancelled.get() || readerId < entry.readerId) return false
            if (readerId != entry.readerId && prev >= 0 && (probe || (!first && idx <= prev))) return false
            entry.readerId = readerId
            entry.lastReadChunk = idx
            activeEntry = entry
            entry.failedPrefetch.removeAll { it <= idx || it > idx + entry.prefetchAhead }
            if (first && !probe && prev >= 0 && abs(idx - prev) > 4L) {
                val iterator = entry.inFlight.iterator()
                while (iterator.hasNext()) {
                    val (key, item) = iterator.next()
                    if (key !in idx..idx + entry.prefetchAhead && item.readers <= 1 && !item.independent) {
                        iterator.remove()
                        stale.add(item)
                    }
                }
            }
        }
        stale.forEach { it.cancelNow() }
        return true
    }

    private fun triggerPrefetch(entry: StreamEntry, currentChunk: Long) {
        synchronized(entry.lock) {
            if (entry.cancelled.get() || currentChunk < 0 || currentChunk != entry.lastReadChunk) return
            val conc = if (System.currentTimeMillis() < entry.backoffUntilMs) MIN_CONCURRENCY
                else entry.activeConcurrency.coerceIn(MIN_CONCURRENCY, MAX_CONCURRENCY)
            val ahead = if (entry.diskAvailable) entry.prefetchAhead else MAX_RAM_CHUNKS - 1L
            val last = minOf((entry.totalSize - 1) / CHUNK_SIZE, currentChunk + ahead)
            for (idx in currentChunk + 1..last) {
                if (entry.inFlight.size >= conc) break
                if (idx in entry.chunks || idx in entry.disk || idx in entry.inFlight || idx in entry.failedPrefetch) continue
                scheduleFetchLocked(entry, idx, null)
            }
        }
    }

    // Serialize disk writes and cleanup without holding the lock used by the stats UI.
    private fun spool(entry: StreamEntry, idx: Long, data: ByteArray): Boolean {
        val dir = entry.diskDir ?: return false
        synchronized(entry.diskLock) {
            if (entry.cancelled.get() || (dir.parentFile?.usableSpace ?: 0L) < MIN_FREE_BYTES) return false
            if (!dir.isDirectory && !dir.mkdirs()) return false
            val victim = synchronized(entry.lock) {
                if (entry.disk.size < MAX_DISK_CHUNKS) null else {
                    entry.disk.keys.firstOrNull {
                        it < entry.lastReadChunk || it > entry.lastReadChunk + entry.prefetchAhead
                    } ?: entry.disk.keys.first()
                }
            }
            if (victim != null) {
                val old = File(dir, "$victim.chk")
                if (!old.delete() && old.exists()) return false
                synchronized(entry.lock) { entry.disk.remove(victim) }
            }
            val tmp = File(dir, "$idx.tmp")
            try {
                tmp.writeBytes(data)
                if (entry.cancelled.get() || !tmp.renameTo(File(dir, "$idx.chk"))) return false
                synchronized(entry.lock) {
                    if (!entry.cancelled.get()) entry.disk[idx] = data.size
                }
                return true
            } finally {
                tmp.delete()
            }
        }
    }

    private fun putRamLocked(entry: StreamEntry, idx: Long, data: ByteArray) {
        entry.chunks[idx] = data
        while (entry.chunks.size > MAX_RAM_CHUNKS) {
            val victim = entry.chunks.keys.firstOrNull {
                it in entry.disk || it <= entry.lastReadChunk || it > entry.lastReadChunk + MAX_RAM_CHUNKS - 1L
            } ?: entry.chunks.keys.first()
            entry.chunks.remove(victim)
        }
    }

    private fun cacheChunkLocked(entry: StreamEntry, idx: Long, item: InFlightItem, data: ByteArray?) {
        val saved = data != null && !item.aborted.get() && runCatching { spool(entry, idx, data) }.getOrDefault(false)
        synchronized(entry.lock) {
            if (entry.inFlight[idx] !== item) return
            entry.inFlight.remove(idx)
            if (entry.cancelled.get() || item.aborted.get()) return
            if (data == null) {
                // Do not requeue an exhausted speculative range on every neighboring completion.
                if (!item.isPriority) entry.failedPrefetch.add(idx)
                return
            }
            entry.diskAvailable = saved
            putRamLocked(entry, idx, data)
        }
        if (!entry.cancelled.get() && entry.lastReadChunk >= 0) {
            fetchPool.execute { triggerPrefetch(entry, entry.lastReadChunk) }
        }
    }

    private fun scheduleFetchLocked(entry: StreamEntry, idx: Long, sink: ChunkStreamSink?): InFlightItem {
        val start = idx * CHUNK_SIZE
        val end = minOf(entry.totalSize - 1, start + (CHUNK_SIZE - 1))
        val item = InFlightItem().apply {
            this.isPriority = sink != null
            this.sink = sink
        }
        entry.inFlight[idx] = item
        item.future = fetchPool.submit<ByteArray?> {
            var data: ByteArray? = null
            try {
                data = fetchSingleAttempt(entry, start, end, item)
                data
            } finally {
                cacheChunkLocked(entry, idx, item, data)
            }
        }
        return item
    }

    private fun getOrFetchChunk(entry: StreamEntry, idx: Long, leading: Boolean, sink: ChunkStreamSink): ByteArray? {
        val size = synchronized(entry.lock) {
            if (entry.cancelled.get()) return null
            entry.chunks[idx]?.let {
                if (leading) triggerPrefetch(entry, idx)
                return it
            }
            entry.disk[idx]
        }
        if (size != null) {
            val bytes = runCatching {
                val file = File(entry.diskDir, "$idx.chk")
                if (file.length() == size.toLong()) file.readBytes().takeIf { it.size == size } else null
            }.getOrNull()
            synchronized(entry.lock) {
                if (entry.cancelled.get()) return null
                if (bytes != null) {
                    putRamLocked(entry, idx, bytes)
                    if (leading) triggerPrefetch(entry, idx)
                    return bytes
                }
                entry.disk.remove(idx)
            }
        }
        val item = synchronized(entry.lock) {
            if (entry.cancelled.get()) return null
            entry.chunks[idx]?.let { return it }
            val task = entry.inFlight[idx] ?: scheduleFetchLocked(entry, idx, sink)
            task.isPriority = true
            task.readers++
            if (!leading) task.independent = true
            if (task.sink == null) task.sink = sink
            if (leading) triggerPrefetch(entry, idx)
            task
        }
        return try {
            item.future?.get()
        } catch (_: Exception) {
            null
        } finally {
            synchronized(entry.lock) { item.readers-- }
        }
    }

    private data class Attempt(val status: Int = 0, val data: ByteArray? = null)

    private fun validRange(res: Response, start: Long, end: Long, total: Long): Boolean {
        val length = res.header("Content-Length")?.toLongOrNull()
        if (length != null && length != end - start + 1) return false
        if (res.code == 200) return start == 0L && end == total - 1 && length == total
        if (res.code != 206) return false
        val parts = contentRange.matchEntire(res.header("Content-Range").orEmpty())?.groupValues ?: return false
        return parts[1].toLongOrNull() == start && parts[2].toLongOrNull() == end &&
            (parts[3] == "*" || parts[3].toLongOrNull() == total)
    }

    private fun readChunk(
        entry: StreamEntry, item: InFlightItem, call: Call, start: Long, end: Long, progressed: AtomicBoolean
    ): Attempt {
        if (entry.cancelled.get() || item.aborted.get() || call.isCanceled()) return Attempt()
        return try {
            call.execute().use { res ->
                if (res.code == 429 || res.code == 503) throttle(entry, res)
                if (!validRange(res, start, end, entry.totalSize)) return Attempt(res.code)
                val body = res.body?.byteStream() ?: return Attempt()
                val data = ByteArray((end - start + 1).toInt())
                var offset = 0
                while (offset < data.size) {
                    if (item.aborted.get() || entry.cancelled.get() || call.isCanceled() ||
                        (item.sink?.aborted == true && item.readers <= 1)) return Attempt()
                    val n = body.read(data, offset, minOf(65536, data.size - offset))
                    if (n <= 0) return Attempt()
                    progressed.set(true)
                    recordBytes(n)
                    item.sink?.emit(offset, data, n)
                    offset += n
                }
                Attempt(res.code, data)
            }
        } catch (_: Exception) {
            Attempt()
        }
    }

    // A promoted prefetch uses the same request budget and the same single rescue as a foreground read.
    private fun fetchSingleAttempt(entry: StreamEntry, start: Long, end: Long, item: InFlightItem): ByteArray? {
        var attempts = 0
        var round = 0
        var consecutive429 = 0
        var rescued = false
        val progressed = AtomicBoolean(false)
        while (attempts < (if (item.isPriority) 5 else 3)) {
            if (!waitForRetry(entry, item, round++)) return null
            val request = buildRequest(entry, start, end)
            val started = System.currentTimeMillis()
            val results = ExecutorCompletionService<Attempt>(fetchPool)
            val primary = http.newCall(request)
            item.primaryCall = primary
            if (item.aborted.get() || entry.cancelled.get()) return null
            val first = results.submit { readChunk(entry, item, primary, start, end, progressed) }
            attempts++
            var rescue: Future<Attempt>? = null
            var pending = 1
            var renew = false
            try {
                while (pending > 0 && !item.aborted.get() && !entry.cancelled.get()) {
                    val done = results.poll(250, TimeUnit.MILLISECONDS)
                    val now = System.currentTimeMillis()
                    if (done == null) {
                        val waitMs = if (now < entry.backoffUntilMs) 6000L else 2200L
                        if (item.isPriority && !rescued && attempts < 5 && !progressed.get() &&
                            !first.isDone && now - started > waitMs && now >= entry.retryAfterUntilMs) {
                            rescued = true
                            val call = http.newCall(request)
                            item.hedgeCall = call
                            rescue = results.submit { readChunk(entry, item, call, start, end, progressed) }
                            attempts++
                            pending++
                        }
                        continue
                    }
                    pending--
                    val result = done.get()
                    consecutive429 = if (result.status == 429) consecutive429 + 1 else 0
                    if (result.status == 403 || result.status == 410 || consecutive429 >= 2) renew = true
                    synchronized(entry.lock) {
                        if (result.data != null && now - started < 2000L && now >= entry.backoffUntilMs) {
                            if (++entry.fastChunkStreak >= 4) {
                                entry.activeConcurrency = minOf(MAX_CONCURRENCY, entry.activeConcurrency + 1)
                                entry.fastChunkStreak = 0
                            }
                        } else {
                            entry.fastChunkStreak = 0
                        }
                    }
                    if (result.data != null) return result.data
                }
            } finally {
                if (!first.isDone) primary.cancel()
                if (rescue?.isDone == false) item.hedgeCall?.cancel()
            }
            if (renew && !item.aborted.get() && !entry.cancelled.get()) {
                runCatching { refresh(entry, request) }
            }
        }
        return null
    }
}

/**
 * Hands off a Quark / 115 stream directly to third-party Android / TV players
 * (Zidoo built-in player, Kodi, Nova Video Player, MX Player, VLC, Dangbei Player, mpv)
 * via LocalStreamProxy so Cookies, PC-Client UA, and multi-connection acceleration work seamlessly!
 */
data class ExternalPlayerOption(
    val packageName: String,
    val label: String,
    val priority: Int
)

object ExternalPlayerLauncher {
    private fun isZidooDevice(): Boolean {
        val m = android.os.Build.MANUFACTURER.orEmpty()
        val b = android.os.Build.BRAND.orEmpty()
        val model = android.os.Build.MODEL.orEmpty()
        return m.contains("zidoo", true) || b.contains("zidoo", true) || model.contains("zidoo", true)
    }

    fun detectInstalledPlayers(context: android.content.Context): List<ExternalPlayerOption> {
        val pm = context.packageManager
        val found = LinkedHashMap<String, ExternalPlayerOption>()
        val zidoo = isZidooDevice()

        val known = listOf(
            ExternalPlayerOption("com.zidoo.player", "芝杜内置播放器", 100),
            ExternalPlayerOption("com.zidoo.videoplayer", "芝杜影院播放器", 99),
            ExternalPlayerOption("org.xbmc.kodi", "Kodi", 90),
            ExternalPlayerOption("org.courville.nova", "Nova Video Player", 85),
            ExternalPlayerOption("com.mxtech.videoplayer.pro", "MX Player Pro", 80),
            ExternalPlayerOption("com.mxtech.videoplayer.ad", "MX Player", 79),
            ExternalPlayerOption("org.videolan.vlc", "VLC", 75),
            ExternalPlayerOption("com.dangbei.leard.player", "当贝播放器", 72),
            ExternalPlayerOption("is.xyz.mpv", "mpv", 70)
        )

        for (opt in known) {
            val installed = runCatching { pm.getPackageInfo(opt.packageName, 0) != null }.getOrDefault(false)
            if (installed) found[opt.packageName] = opt
        }

        if (zidoo || found.containsKey("com.zidoo.player") || found.containsKey("com.zidoo.videoplayer")) {
            val galleryInstalled = runCatching { pm.getPackageInfo("com.android.gallery3d", 0) != null }.getOrDefault(false)
            if (galleryInstalled) {
                found["com.android.gallery3d"] = ExternalPlayerOption("com.android.gallery3d", "芝杜原盘播放器", 98)
            }
        }

        // Also include any other video/* handler reported via <queries>
        val queryIntent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(Uri.parse("http://127.0.0.1/video.mkv"), "video/*")
        }
        val resolved = runCatching { pm.queryIntentActivities(queryIntent, 0) }.getOrDefault(emptyList())
        for (ri in resolved) {
            val pkg = ri.activityInfo?.packageName.orEmpty()
            if (pkg.isBlank() || pkg == context.packageName || found.containsKey(pkg)) continue
            val lbl = runCatching { ri.loadLabel(pm).toString() }.getOrDefault(pkg).ifBlank { pkg }
            found[pkg] = ExternalPlayerOption(pkg, lbl, 50)
        }

        return found.values.sortedByDescending { it.priority }
    }

    fun launch(
        context: android.content.Context,
        title: String,
        remoteUrl: String,
        cookie: String,
        userAgent: String,
        referer: String,
        origin: String,
        knownSize: Long = 0L,
        ext: String = "mkv",
        isDirectRaw: Boolean = true,
        preferredPackage: String = "",
        subtitleUrl: String = ""
    ): Result<Unit> = runCatching {
        val playUrl = if (isDirectRaw) {
            LocalStreamProxy.registerStream(
                remoteUrl = remoteUrl,
                cookie = cookie,
                userAgent = userAgent,
                referer = referer,
                origin = origin,
                knownSize = knownSize,
                ext = ext,
                isExternal = true
            )
        } else remoteUrl

        val headersList = ArrayList<String>().apply {
            if (userAgent.isNotBlank()) { add("User-Agent"); add(userAgent) }
            if (referer.isNotBlank()) { add("Referer"); add(referer) }
            if (origin.isNotBlank()) { add("Origin"); add(origin) }
            if (cookie.isNotBlank()) { add("Cookie"); add(cookie) }
        }
        val intent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(Uri.parse(playUrl), "video/*")
            putExtra("title", title)
            putExtra("headers", headersList.toTypedArray())
            putExtra("secure_uri", true)
            putExtra("return_result", false)
            if (subtitleUrl.isNotBlank()) {
                val subUris = arrayOf(Uri.parse(subtitleUrl))
                putExtra("subs", subUris)
                putExtra("subs.enable", subUris)
            }
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }

        if (preferredPackage.isNotBlank()) {
            val targeted = Intent(intent).setPackage(preferredPackage)
            val tried = runCatching { context.startActivity(targeted) }
            if (tried.isSuccess) return@runCatching
        }

        val chooser = Intent.createChooser(intent, "选择外部播放器（芝杜 / Kodi / Nova / MX / VLC）").apply {
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(chooser)
    }
}
