using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace QuarkBoxNative
{
    /// <summary>
    /// Built-in zero-privilege localhost multi-connection HTTP Range & HLS streaming proxy.
    /// Converts single-connection throttled cloud direct links and authenticated M3U8 playlists into
    /// resilient local HTTP/1.1 streams with automatic Direct/Proxy upstream fallback for libmpv & PotPlayer.
    /// </summary>
    public sealed class LocalStreamProxy : IDisposable
    {
        private const int CHUNK_SIZE = 1 * 1024 * 1024; // 1 MB bounded Range chunks
        private const int BASE_CONCURRENCY = 8;
        private const int LARGE_CONCURRENCY = 12;
        private const int MAX_CONCURRENCY = 16;
        private const int MIN_CONCURRENCY = 2;
        private const int DEFAULT_PREFETCH_AHEAD = 96;  // 96 MB lookahead
        private const int LARGE_PREFETCH_AHEAD = 192;   // 192 MB lookahead for >2GB 4K streams
        private const int MAX_CACHED_CHUNKS = 64;       // ~64 MB hot RAM LRU ceiling per active stream
        private const int MAX_ACTIVE_STREAMS = 8;       // Allow concurrent internal mpv + external PotPlayer streams
        private const int PRIORITY_MAX_ATTEMPTS = 5;
        private const int PREFETCH_MAX_ATTEMPTS = 3;
        private const int MIN_BACKOFF_MS = 20000;
        private const long MIN_FREE_DISK_BYTES = 256L * 1024 * 1024;
        private const long MAX_DISK_SPOOL_PER_STREAM = 384L * 1024 * 1024;
        private static readonly string DiskSpoolDir = Path.Combine(Path.GetTempPath(), "QuarkBox_stream_cache");

        private sealed class InFlightItem
        {
            public Task<byte[]> Task;
            public CancellationTokenSource Cts;
            public volatile bool IsPriority;
            public volatile ChunkStreamSink Sink;
            public int Waiters;
        }

        private sealed class ChunkStreamSink
        {
            public readonly NetworkStream Net;
            public readonly SemaphoreSlim WriteSem = new SemaphoreSlim(1, 1);
            public readonly int MaxRelPos;
            public int CommittedOffset;
            public bool Active = true;
            public bool Aborted;

            public ChunkStreamSink(NetworkStream net, int startOffset, int maxRelPos)
            {
                Net = net;
                CommittedOffset = startOffset;
                MaxRelPos = maxRelPos;
            }

            public async Task EmitAsync(int chunkRelPos, byte[] buf, int count, CancellationToken ct)
            {
                if (!Active || Aborted || count <= 0) return;
                if (chunkRelPos >= MaxRelPos) return;
                bool acquired = false;
                try
                {
                    await WriteSem.WaitAsync(ct).ConfigureAwait(false);
                    acquired = true;
                    if (!Active || Aborted) return;
                    if (chunkRelPos > CommittedOffset) return;
                    int endAvail = Math.Min(chunkRelPos + count, MaxRelPos);
                    if (endAvail > CommittedOffset)
                    {
                        int from = Math.Max(chunkRelPos, CommittedOffset);
                        int writeCount = endAvail - from;
                        int bufOff = from - chunkRelPos;
                        if (writeCount > 0 && bufOff >= 0 && bufOff + writeCount <= buf.Length)
                        {
                            await Net.WriteAsync(buf, bufOff, writeCount, ct).ConfigureAwait(false);
                            CommittedOffset = endAvail;
                        }
                    }
                }
                catch
                {
                    Aborted = true;
                    Active = false;
                }
                finally
                {
                    if (acquired) { try { WriteSem.Release(); } catch { } }
                }
            }

            public async Task<int> FinishAsync()
            {
                bool acquired = false;
                try
                {
                    await WriteSem.WaitAsync().ConfigureAwait(false);
                    acquired = true;
                    Active = false;
                    return CommittedOffset;
                }
                catch
                {
                    Active = false;
                    return CommittedOffset;
                }
                finally
                {
                    if (acquired) { try { WriteSem.Release(); } catch { } }
                }
            }
        }

        private sealed class StreamEntry
        {
            public string Token;
            public string RemoteUrl;
            public string Cookie;
            public string UserAgent;
            public string Referer;
            public string Origin;
            public string Ext = "mkv";
            public string ContentType;
            public long TotalSize;
            public long CreatedAtMs;
            public long LastAccessMs;
            public long LastReadChunk = -1;
            public int PrefetchAhead = DEFAULT_PREFETCH_AHEAD;
            public int ActiveConcurrency = BASE_CONCURRENCY;
            public int FastChunkStreak;
            public long BackoffUntilMs;
            public double EmaBps;
            public Func<CancellationToken, Task<string>> RefreshUrl;
            public Func<CancellationToken, Task<Tuple<string, string>>> RefreshAuth;
            public long DiskSpoolBytes;
            public long LastRefreshMs;
            public readonly SemaphoreSlim RefreshSem = new SemaphoreSlim(1, 1);
            public byte[] HeaderCache;
            public readonly object CacheLock = new object();
            public readonly Dictionary<long, byte[]> Chunks = new Dictionary<long, byte[]>();
            public readonly Dictionary<long, InFlightItem> InFlight = new Dictionary<long, InFlightItem>();
            public readonly LinkedList<long> Lru = new LinkedList<long>();
            public readonly CancellationTokenSource Cts = new CancellationTokenSource();
        }

        private sealed class HlsEntry
        {
            public string Token;
            public string RemoteUrl;
            public string Cookie;
            public string UserAgent;
            public string Referer;
            public string Origin;
            public long CreatedAtMs;
            public readonly CancellationTokenSource Cts = new CancellationTokenSource();
        }

        private static readonly Lazy<LocalStreamProxy> _lazy = new Lazy<LocalStreamProxy>(() => new LocalStreamProxy());
        public static LocalStreamProxy Instance { get { return _lazy.Value; } }

        private readonly HttpClient _http;
        private readonly HttpClient _proxyHttp;
        private readonly SemaphoreSlim _netSlots = new SemaphoreSlim(MAX_CONCURRENCY, MAX_CONCURRENCY);
        private readonly ConcurrentDictionary<string, StreamEntry> _entries = new ConcurrentDictionary<string, StreamEntry>(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, HlsEntry> _hlsEntries = new ConcurrentDictionary<string, HlsEntry>(StringComparer.Ordinal);
        private readonly object _startLock = new object();
        private readonly Random _jitter = new Random();
        private readonly object _jitterLock = new object();

        public Action<string> Logger;

        private TcpListener _listener;
        private CancellationTokenSource _serverCts;
        private int _port;
        private bool _disposed;
        private volatile bool _preferProxy;

        private long _bytesWindow;
        private long _windowStartMs;
        private double _lastSpeedBps;

        private LocalStreamProxy()
        {
            try { ServicePointManager.DefaultConnectionLimit = 64; } catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
            try { ServicePointManager.UseNagleAlgorithm = false; } catch { }

            _http = CreateUpstreamClient(false);
            _proxyHttp = CreateUpstreamClient(true);
            _windowStartMs = JsonHelper.NowMs();
            CleanupDiskSpoolDir();
        }

        private int NextJitter(int min, int max)
        {
            lock (_jitterLock) { return _jitter.Next(min, max); }
        }

        private static void CleanupDiskSpoolDir()
        {
            try
            {
                if (!Directory.Exists(DiskSpoolDir)) return;
                foreach (var f in Directory.GetFiles(DiskSpoolDir))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            catch { }
        }

        private static bool HasEnoughDiskSpace()
        {
            try
            {
                string root = Path.GetPathRoot(DiskSpoolDir);
                if (string.IsNullOrEmpty(root)) return false;
                var di = new DriveInfo(root);
                return di.IsReady && di.AvailableFreeSpace >= MIN_FREE_DISK_BYTES;
            }
            catch { return false; }
        }

        private static string SpoolPath(string token, long chunkIdx)
        {
            return Path.Combine(DiskSpoolDir, token + "_" + chunkIdx + ".bin");
        }

        private void WriteChunkToSpool(StreamEntry entry, long chunkIdx, byte[] data)
        {
            if (entry == null || data == null || data.Length == 0) return;
            if (entry.DiskSpoolBytes + data.Length > MAX_DISK_SPOOL_PER_STREAM) return;
            try
            {
                if (!HasEnoughDiskSpace()) return;
                Directory.CreateDirectory(DiskSpoolDir);
                string p = SpoolPath(entry.Token, chunkIdx);
                if (File.Exists(p)) return;
                File.WriteAllBytes(p, data);
                Interlocked.Add(ref entry.DiskSpoolBytes, data.Length);
            }
            catch { }
        }

        private static byte[] TryReadChunkFromSpool(StreamEntry entry, long chunkIdx)
        {
            try
            {
                if (entry == null) return null;
                string p = SpoolPath(entry.Token, chunkIdx);
                if (!File.Exists(p)) return null;
                byte[] data = File.ReadAllBytes(p);
                return data != null && data.Length > 0 ? data : null;
            }
            catch { return null; }
        }

        private static void DeleteSpoolForToken(string token)
        {
            try
            {
                if (string.IsNullOrEmpty(token) || !Directory.Exists(DiskSpoolDir)) return;
                foreach (var f in Directory.GetFiles(DiskSpoolDir, token + "_*.bin"))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            catch { }
        }

        private static void TuneServicePoint(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                var sp = ServicePointManager.FindServicePoint(new Uri(url));
                if (sp != null)
                {
                    if (sp.ConnectionLimit < 64) sp.ConnectionLimit = 64;
                    sp.Expect100Continue = false;
                    sp.UseNagleAlgorithm = false;
                }
            }
            catch { }
        }

        private static HttpClient CreateUpstreamClient(bool useProxy)
        {
            var handler = new HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.None,
                UseProxy = useProxy
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(35) };
        }

        private void Log(string msg)
        {
            Action<string> cb = Logger;
            if (cb != null)
            {
                try { cb("[LocalStreamProxy] " + msg); } catch { }
            }
        }

        public double CurrentSpeedBytesPerSec
        {
            get
            {
                long now = JsonHelper.NowMs();
                long elapsed = now - Interlocked.Read(ref _windowStartMs);
                if (elapsed > 5000) return 0;
                return _lastSpeedBps;
            }
        }

        private void RecordBytes(int count)
        {
            if (count <= 0) return;
            long total = Interlocked.Add(ref _bytesWindow, count);
            long now = JsonHelper.NowMs();
            long start = Interlocked.Read(ref _windowStartMs);
            long elapsed = now - start;
            if (elapsed >= 1200)
            {
                if (Interlocked.CompareExchange(ref _windowStartMs, now, start) == start)
                {
                    long snap = Interlocked.Exchange(ref _bytesWindow, 0);
                    _lastSpeedBps = (snap * 1000.0) / Math.Max(100, elapsed);
                }
            }
            else if (elapsed >= 300)
            {
                _lastSpeedBps = (total * 1000.0) / elapsed;
            }
        }

        public void EnsureStarted()
        {
            if (_listener != null && _port > 0) return;
            lock (_startLock)
            {
                if (_listener != null && _port > 0) return;
                _serverCts = new CancellationTokenSource();
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start(64);
                _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                Task.Run(() => AcceptLoopAsync(_serverCts.Token));
            }
        }

        public string RegisterStream(
            string remoteUrl,
            string cookie,
            string userAgent,
            string referer,
            string origin,
            long knownSize = 0,
            string ext = "mkv",
            Func<CancellationToken, Task<string>> refreshUrl = null,
            Func<CancellationToken, Task<Tuple<string, string>>> refreshAuth = null)
        {
            EnsureStarted();
            EvictOldStreamsIfNeeded();
            TuneServicePoint(remoteUrl);

            string cleanExt = string.IsNullOrWhiteSpace(ext) ? "mkv" : ext.Trim().TrimStart('.').ToLowerInvariant();
            if (cleanExt.Length > 6) cleanExt = "mkv";
            bool isLarge = knownSize > 2L * 1024L * 1024L * 1024L;
            string token = Guid.NewGuid().ToString("N").Substring(0, 14);
            long nowMs = JsonHelper.NowMs();
            var entry = new StreamEntry
            {
                Token = token,
                RemoteUrl = remoteUrl,
                Cookie = cookie ?? "",
                UserAgent = string.IsNullOrEmpty(userAgent) ? QuarkClient.PC_CLIENT_UA : userAgent,
                Referer = string.IsNullOrEmpty(referer) ? "https://pan.quark.cn/" : referer,
                Origin = origin ?? "",
                Ext = cleanExt,
                ContentType = GuessContentType(cleanExt),
                TotalSize = knownSize > 0 ? knownSize : -1,
                PrefetchAhead = isLarge ? LARGE_PREFETCH_AHEAD : DEFAULT_PREFETCH_AHEAD,
                ActiveConcurrency = isLarge ? LARGE_CONCURRENCY : BASE_CONCURRENCY,
                RefreshUrl = refreshUrl,
                RefreshAuth = refreshAuth,
                CreatedAtMs = nowMs,
                LastAccessMs = nowMs
            };
            _entries[token] = entry;
            return "http://127.0.0.1:" + _port + "/s/" + token + "." + cleanExt;
        }

        public void UnregisterStream(string proxyUrl)
        {
            if (string.IsNullOrEmpty(proxyUrl)) return;
            string token = ExtractToken(proxyUrl);
            if (string.IsNullOrEmpty(token)) return;
            StreamEntry old;
            if (_entries.TryRemove(token, out old))
            {
                try { old.Cts.Cancel(); } catch { }
                lock (old.CacheLock)
                {
                    foreach (var kv in old.InFlight)
                    {
                        try { kv.Value.Cts.Cancel(); } catch { }
                    }
                    old.Chunks.Clear();
                    old.InFlight.Clear();
                    old.Lru.Clear();
                    old.HeaderCache = null;
                }
                DeleteSpoolForToken(token);
                return;
            }
            HlsEntry oldHls;
            if (_hlsEntries.TryRemove(token, out oldHls))
            {
                try { oldHls.Cts.Cancel(); } catch { }
            }
        }

        public string RegisterHlsStream(
            string remoteUrl,
            string cookie,
            string userAgent,
            string referer,
            string origin)
        {
            EnsureStarted();
            EvictOldHlsIfNeeded();

            string token = Guid.NewGuid().ToString("N").Substring(0, 14);
            var entry = new HlsEntry
            {
                Token = token,
                RemoteUrl = remoteUrl,
                Cookie = cookie ?? "",
                UserAgent = string.IsNullOrEmpty(userAgent) ? QuarkClient.WEB_UA : userAgent,
                Referer = string.IsNullOrEmpty(referer) ? "https://pan.quark.cn/" : referer,
                Origin = origin ?? "",
                CreatedAtMs = JsonHelper.NowMs()
            };
            _hlsEntries[token] = entry;
            return "http://127.0.0.1:" + _port + "/hls/" + token + "/index.m3u8";
        }

        private void EvictOldStreamsIfNeeded()
        {
            while (_entries.Count >= MAX_ACTIVE_STREAMS)
            {
                string oldestKey = null;
                long oldestTs = long.MaxValue;
                foreach (var kv in _entries)
                {
                    if (kv.Value.LastAccessMs < oldestTs)
                    {
                        oldestTs = kv.Value.LastAccessMs;
                        oldestKey = kv.Key;
                    }
                }
                if (oldestKey == null) break;
                StreamEntry old;
                if (_entries.TryRemove(oldestKey, out old))
                {
                    try { old.Cts.Cancel(); } catch { }
                    lock (old.CacheLock)
                    {
                        foreach (var kv in old.InFlight)
                        {
                            try { kv.Value.Cts.Cancel(); } catch { }
                        }
                        old.Chunks.Clear();
                        old.InFlight.Clear();
                        old.Lru.Clear();
                        old.HeaderCache = null;
                    }
                    DeleteSpoolForToken(old.Token);
                }
            }
        }

        private void EvictOldHlsIfNeeded()
        {
            while (_hlsEntries.Count >= MAX_ACTIVE_STREAMS)
            {
                string oldestKey = null;
                long oldestTs = long.MaxValue;
                foreach (var kv in _hlsEntries)
                {
                    if (kv.Value.CreatedAtMs < oldestTs)
                    {
                        oldestTs = kv.Value.CreatedAtMs;
                        oldestKey = kv.Key;
                    }
                }
                if (oldestKey == null) break;
                HlsEntry old;
                if (_hlsEntries.TryRemove(oldestKey, out old))
                {
                    try { old.Cts.Cancel(); } catch { }
                }
            }
        }

        public static string ExtractToken(string tokenOrProxyUrl)
        {
            if (string.IsNullOrEmpty(tokenOrProxyUrl)) return "";
            string s = tokenOrProxyUrl.Trim();
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try { s = new Uri(s).AbsolutePath; } catch { }
            }
            if (s.StartsWith("/s/", StringComparison.OrdinalIgnoreCase)) s = s.Substring(3);
            else if (s.StartsWith("/hls/", StringComparison.OrdinalIgnoreCase)) s = s.Substring(5);
            int slash = s.IndexOf('/');
            if (slash >= 0) s = s.Substring(0, slash);
            int dot = s.IndexOf('.');
            if (dot >= 0) s = s.Substring(0, dot);
            return s;
        }

        public async Task<Tuple<bool, string>> ProbeStreamAsync(string tokenOrUrl, CancellationToken ct = default(CancellationToken))
        {
            string token = ExtractToken(tokenOrUrl);
            StreamEntry entry;
            if (!_entries.TryGetValue(token, out entry))
                return Tuple.Create(false, "本地代理流不存在或已过期");
            entry.LastAccessMs = JsonHelper.NowMs();

            string err = "";
            int maxAttempts = PRIORITY_MAX_ATTEMPTS;
            for (int refreshTry = 0; refreshTry < 2; refreshTry++)
            {
                for (int clientIdx = 0; clientIdx < 2; clientIdx++)
                {
                    bool useProxy = clientIdx == 0 ? _preferProxy : !_preferProxy;
                    HttpClient client = useProxy ? _proxyHttp : _http;
                    string usedUrl = entry.RemoteUrl;
                    bool authExpired = false;
                    long backoffUntil = 0;
                    try
                    {
                        using (var req = BuildUpstreamRequest(entry, 0, 65535))
                        using (var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            int code = (int)res.StatusCode;
                            if (code == 403 || code == 410)
                            {
                                err = "HTTP " + code;
                                authExpired = (entry.RefreshUrl != null && refreshTry == 0);
                                if (authExpired) break;
                                continue;
                            }
                            if (code == 429 || code == 503)
                            {
                                long until = ParseRetryAfterMs(res, JsonHelper.NowMs());
                                if (until > 0) backoffUntil = until;
                                err = "HTTP " + code + " 限流";
                                Log("ProbeStream throttled HTTP " + code + " (proxy=" + useProxy + ")");
                                continue;
                            }
                            if (!res.IsSuccessStatusCode)
                            {
                                err = "HTTP " + code + " " + res.ReasonPhrase;
                                Log("ProbeStream upstream HTTP " + code + " (proxy=" + useProxy + ")");
                                continue;
                            }
                            long rangeTotal = 0;
                            if (res.StatusCode == HttpStatusCode.PartialContent)
                            {
                                var cr = res.Content.Headers.ContentRange;
                                if (cr == null || !cr.Length.HasValue || !string.Equals(cr.Unit, "bytes", StringComparison.OrdinalIgnoreCase))
                                {
                                    err = "上游 206 响应缺少有效 Content-Range";
                                    Log("ProbeStream invalid 206 Content-Range (proxy=" + useProxy + ")");
                                    continue;
                                }
                                rangeTotal = cr.Length.Value;
                            }
                            else if (res.StatusCode != HttpStatusCode.OK)
                            {
                                err = "上游响应状态异常：" + code;
                                continue;
                            }
                            byte[] headBytes = await ReadBoundedAsync(res, 256 * 1024, ct).ConfigureAwait(false);
                            if (headBytes == null || headBytes.Length == 0)
                            {
                                err = "上游返回空内容";
                                Log("ProbeStream empty body (proxy=" + useProxy + ")");
                                continue;
                            }
                            if (LooksLikeErrorPayload(headBytes))
                            {
                                err = "上游返回错误页或鉴权失败";
                                Log("ProbeStream upstream error payload (proxy=" + useProxy + ")");
                                continue;
                            }

                            if (rangeTotal > 0)
                                entry.TotalSize = rangeTotal;
                            else if (entry.TotalSize <= 0 && res.Content.Headers.ContentLength.HasValue && res.Content.Headers.ContentLength.Value > headBytes.Length)
                                entry.TotalSize = res.Content.Headers.ContentLength.Value;
                            else if (entry.TotalSize <= 0 && res.StatusCode == HttpStatusCode.OK)
                                entry.TotalSize = headBytes.Length;

                            if (res.Content.Headers.ContentType != null && !string.IsNullOrEmpty(res.Content.Headers.ContentType.MediaType))
                            {
                                string mt = res.Content.Headers.ContentType.MediaType.ToLowerInvariant();
                                if (!mt.Contains("html") && !mt.Contains("json"))
                                    entry.ContentType = mt;
                            }
                            if (entry.TotalSize <= 0) entry.TotalSize = headBytes.Length;
                            bool isLarge = entry.TotalSize > 2L * 1024L * 1024L * 1024L;
                            entry.PrefetchAhead = isLarge ? LARGE_PREFETCH_AHEAD : DEFAULT_PREFETCH_AHEAD;
                            entry.ActiveConcurrency = isLarge ? LARGE_CONCURRENCY : BASE_CONCURRENCY;
                            lock (entry.CacheLock) { entry.HeaderCache = headBytes; }
                            _preferProxy = useProxy;
                            entry.LastAccessMs = JsonHelper.NowMs();
                            return Tuple.Create(true, "");
                        }
                    }
                    catch (Exception ex)
                    {
                        err = ex.Message;
                        Log("ProbeStream exception (proxy=" + useProxy + "): " + ex.Message);
                        if (ct.IsCancellationRequested) break;
                    }
                    if (backoffUntil > JsonHelper.NowMs())
                    {
                        int wait = (int)Math.Min(backoffUntil - JsonHelper.NowMs(), MIN_BACKOFF_MS);
                        try { await Task.Delay(Math.Max(200, wait), ct).ConfigureAwait(false); } catch { }
                    }
                    if (authExpired)
                    {
                        bool refreshed = await TryRefreshEntryUrlAsync(entry, usedUrl, ct).ConfigureAwait(false);
                        if (!refreshed) break;
                    }
                }
                if (entry.RefreshUrl == null) break;
                if (refreshTry == 0 && !await TryRefreshEntryUrlAsync(entry, entry.RemoteUrl, ct).ConfigureAwait(false)) break;
            }
            return Tuple.Create(false, string.IsNullOrEmpty(err) ? "上游无法访问" : err);
        }

        private static long ParseRetryAfterMs(HttpResponseMessage res, long nowMs)
        {
            try
            {
                if (res == null) return 0;
                var ra = res.Headers.RetryAfter;
                if (ra != null)
                {
                    if (ra.Delta.HasValue)
                        return nowMs + Math.Max(MIN_BACKOFF_MS, (long)ra.Delta.Value.TotalMilliseconds);
                    if (ra.Date.HasValue)
                    {
                        long target = (long)(ra.Date.Value.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                        return Math.Max(nowMs + MIN_BACKOFF_MS, target);
                    }
                }
                IEnumerable<string> raw;
                if (res.Headers.TryGetValues("Retry-After", out raw))
                {
                    foreach (var v in raw)
                    {
                        string s = (v ?? "").Trim();
                        if (s.Length == 0) continue;
                        int secs;
                        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out secs))
                            return nowMs + Math.Max(MIN_BACKOFF_MS, secs * 1000L);
                        DateTime dt;
                        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt))
                        {
                            long target = (long)(dt.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                            return Math.Max(nowMs + MIN_BACKOFF_MS, target);
                        }
                    }
                }
            }
            catch { }
            return nowMs + MIN_BACKOFF_MS;
        }

        private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage res, int maxBytes, CancellationToken ct)
        {
            if (res == null || maxBytes <= 0) return null;
            using (var stream = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var ms = new MemoryStream())
            {
                var buf = new byte[Math.Min(65536, maxBytes)];
                int total = 0;
                while (total < maxBytes)
                {
                    int want = Math.Min(buf.Length, maxBytes - total);
                    int n = await stream.ReadAsync(buf, 0, want, ct).ConfigureAwait(false);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                    total += n;
                }
                return ms.ToArray();
            }
        }

        public async Task<Tuple<bool, string>> ProbeHlsAsync(string tokenOrUrl, CancellationToken ct = default(CancellationToken))
        {
            string token = ExtractToken(tokenOrUrl);
            HlsEntry entry;
            if (!_hlsEntries.TryGetValue(token, out entry))
                return Tuple.Create(false, "HLS 代理流不存在或已过期");

            var tup = await FetchTextWithFallbackAsync(entry.RemoteUrl, entry.Cookie, entry.UserAgent, entry.Referer, entry.Origin, ct).ConfigureAwait(false);
            if (tup.Item1 != null && tup.Item1.IndexOf("#EXTM3U", StringComparison.OrdinalIgnoreCase) >= 0)
                return Tuple.Create(true, "");
            return Tuple.Create(false, string.IsNullOrEmpty(tup.Item2) ? "M3U8 列表拉取失败" : tup.Item2);
        }

        private static bool LooksLikeErrorPayload(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 16384) return false;
            string s = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 512)).TrimStart().ToLowerInvariant();
            return s.StartsWith("<html") || s.StartsWith("<!doctype") || s.StartsWith("{\"status\":") || s.StartsWith("{\"code\":") || s.StartsWith("<?xml");
        }

        private static string GuessContentType(string ext)
        {
            switch (ext)
            {
                case "mp4":
                case "m4v": return "video/mp4";
                case "mkv": return "video/x-matroska";
                case "webm": return "video/webm";
                case "ts":
                case "m2ts": return "video/mp2t";
                case "mov": return "video/quicktime";
                case "avi": return "video/x-msvideo";
                default: return "application/octet-stream";
            }
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client = null;
                bool failed = false;
                try
                {
                    client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    client.NoDelay = true;
                    client.SendBufferSize = 512 * 1024;
                    var captured = client;
                    var _ = Task.Run(() => HandleClientAsync(captured, ct));
                }
                catch
                {
                    if (client != null) { try { client.Close(); } catch { } }
                    failed = true;
                }
                if (failed)
                {
                    if (ct.IsCancellationRequested) break;
                    try { await Task.Delay(50, ct).ConfigureAwait(false); } catch { break; }
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken serverCt)
        {
            using (client)
            using (var net = client.GetStream())
            {
                try
                {
                    string reqHead = await ReadHttpHeadersAsync(net, serverCt).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(reqHead)) return;

                    string[] lines = reqHead.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length == 0) return;
                    string[] reqLine = lines[0].Split(' ');
                    if (reqLine.Length < 2) return;
                    string method = reqLine[0].ToUpperInvariant();
                    string rawTarget = reqLine[1];

                    // Support absolute proxy-form URLs sent by some WinINet/HTTP players
                    if (rawTarget.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        rawTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var u = new Uri(rawTarget);
                            rawTarget = u.PathAndQuery;
                        }
                        catch { }
                    }

                    string query = "";
                    string path = rawTarget;
                    int qIdx = rawTarget.IndexOf('?');
                    if (qIdx >= 0)
                    {
                        path = rawTarget.Substring(0, qIdx);
                        query = rawTarget.Substring(qIdx + 1);
                    }

                    string rangeHdr = null;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int colon = lines[i].IndexOf(':');
                        if (colon > 0 && lines[i].Substring(0, colon).Trim().Equals("Range", StringComparison.OrdinalIgnoreCase))
                        {
                            rangeHdr = lines[i].Substring(colon + 1).Trim();
                            break;
                        }
                    }

                    if (method == "OPTIONS")
                    {
                        string opt = "HTTP/1.1 200 OK\r\nAllow: GET, HEAD, OPTIONS\r\nAccept-Ranges: bytes\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                        byte[] ob = Encoding.ASCII.GetBytes(opt);
                        await net.WriteAsync(ob, 0, ob.Length, serverCt).ConfigureAwait(false);
                        await net.FlushAsync(serverCt).ConfigureAwait(false);
                        return;
                    }

                    if (path.StartsWith("/hls/", StringComparison.OrdinalIgnoreCase))
                    {
                        await HandleHlsRequestAsync(net, method, path, query, rangeHdr, serverCt).ConfigureAwait(false);
                        await FlushAndShutdownAsync(client, net, serverCt).ConfigureAwait(false);
                        return;
                    }

                    if (!path.StartsWith("/s/", StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteErrorAsync(net, 404, "Not Found").ConfigureAwait(false);
                        await FlushAndShutdownAsync(client, net, serverCt).ConfigureAwait(false);
                        return;
                    }

                    string seg = path.Substring(3);
                    int slashIdx = seg.IndexOf('/');
                    if (slashIdx >= 0) seg = seg.Substring(0, slashIdx);
                    int dotIdx = seg.IndexOf('.');
                    string token = dotIdx > 0 ? seg.Substring(0, dotIdx) : seg;

                    StreamEntry entry;
                    if (!_entries.TryGetValue(token, out entry))
                    {
                        await WriteErrorAsync(net, 404, "Stream Expired").ConfigureAwait(false);
                        await FlushAndShutdownAsync(client, net, serverCt).ConfigureAwait(false);
                        return;
                    }

                    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(serverCt, entry.Cts.Token))
                    {
                        var ct = linked.Token;
                        if (entry.TotalSize <= 0)
                        {
                            var pr = await ProbeStreamAsync(token, ct).ConfigureAwait(false);
                            if (!pr.Item1 || entry.TotalSize <= 0)
                            {
                                await WriteErrorAsync(net, 502, "Upstream Unavailable").ConfigureAwait(false);
                                await FlushAndShutdownAsync(client, net, serverCt).ConfigureAwait(false);
                                return;
                            }
                        }

                        long total = entry.TotalSize;
                        long rangeStart = 0;
                        long rangeEnd = total - 1;
                        bool isRange = false;

                        if (!string.IsNullOrEmpty(rangeHdr) && rangeHdr.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                        {
                            string spec = rangeHdr.Substring(6).Trim();
                            int comma = spec.IndexOf(',');
                            if (comma >= 0) spec = spec.Substring(0, comma).Trim();
                            int dash = spec.IndexOf('-');
                            if (dash >= 0)
                            {
                                string sPart = spec.Substring(0, dash).Trim();
                                string ePart = spec.Substring(dash + 1).Trim();
                                if (sPart.Length == 0 && ePart.Length > 0)
                                {
                                    long suffix;
                                    if (long.TryParse(ePart, out suffix) && suffix > 0)
                                    {
                                        rangeStart = Math.Max(0, total - suffix);
                                        rangeEnd = total - 1;
                                        isRange = true;
                                    }
                                }
                                else if (long.TryParse(sPart, out rangeStart))
                                {
                                    isRange = true;
                                    if (ePart.Length > 0 && long.TryParse(ePart, out rangeEnd))
                                    {
                                        if (rangeEnd >= total) rangeEnd = total - 1;
                                    }
                                    else
                                    {
                                        rangeEnd = total - 1;
                                    }
                                }
                            }
                        }

                        if (rangeStart < 0 || rangeStart >= total || rangeEnd < rangeStart)
                        {
                            string hdr416 = "HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */" + total + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                            byte[] b416 = Encoding.ASCII.GetBytes(hdr416);
                            await net.WriteAsync(b416, 0, b416.Length, ct).ConfigureAwait(false);
                            await FlushAndShutdownAsync(client, net, ct).ConfigureAwait(false);
                            return;
                        }

                        long contentLen = rangeEnd - rangeStart + 1;

                        // Pre-verify initial bytes BEFORE committing 200/206 HTTP headers so external players never see empty 200 OK
                        byte[] preBytes = null;
                        if (method != "HEAD")
                        {
                            if (rangeStart == 0)
                            {
                                byte[] cachedHead = null;
                                byte[] chunk0 = null;
                                lock (entry.CacheLock)
                                {
                                    entry.Chunks.TryGetValue(0, out chunk0);
                                    cachedHead = entry.HeaderCache;
                                }
                                if (chunk0 != null && chunk0.Length > 0)
                                {
                                    preBytes = chunk0;
                                }
                                else if (cachedHead != null && cachedHead.Length > 0)
                                {
                                    TriggerPrefetch(entry, -1);
                                    preBytes = cachedHead;
                                }
                                else
                                {
                                    TriggerPrefetch(entry, -1);
                                    long headEnd = Math.Min(rangeEnd, 131071);
                                    preBytes = await FetchRangeWithHedgingAsync(entry, 0, headEnd, true, null, null, ct).ConfigureAwait(false);
                                    if (preBytes != null && preBytes.Length > 0)
                                    {
                                        lock (entry.CacheLock) { entry.HeaderCache = preBytes; }
                                    }
                                }
                                if (preBytes == null || preBytes.Length == 0)
                                {
                                    Log("Failed to fetch initial bytes for token " + token);
                                    await WriteErrorAsync(net, 502, "Upstream Read Failed").ConfigureAwait(false);
                                    await FlushAndShutdownAsync(client, net, ct).ConfigureAwait(false);
                                    return;
                                }
                            }
                            else
                            {
                                bool nearEofSeek = rangeStart > total - (2 * 1024 * 1024) && total > 8 * 1024 * 1024;
                                if (contentLen <= 512 * 1024 || nearEofSeek)
                                {
                                    preBytes = await FetchRangeWithHedgingAsync(entry, rangeStart, Math.Min(rangeEnd, rangeStart + (1024 * 1024) - 1), true, null, null, ct).ConfigureAwait(false);
                                    if (preBytes == null || preBytes.Length == 0)
                                    {
                                        await WriteErrorAsync(net, 502, "Upstream Seek Read Failed").ConfigureAwait(false);
                                        await FlushAndShutdownAsync(client, net, ct).ConfigureAwait(false);
                                        return;
                                    }
                                }
                            }
                        }

                        var sb = new StringBuilder();
                        if (isRange)
                        {
                            sb.Append("HTTP/1.1 206 Partial Content\r\n");
                            sb.Append("Content-Range: bytes ").Append(rangeStart).Append('-').Append(rangeEnd).Append('/').Append(total).Append("\r\n");
                        }
                        else
                        {
                            sb.Append("HTTP/1.1 200 OK\r\n");
                        }
                        sb.Append("Content-Type: ").Append(entry.ContentType).Append("\r\n");
                        sb.Append("Content-Disposition: inline; filename=\"stream.").Append(entry.Ext).Append("\"\r\n");
                        sb.Append("Accept-Ranges: bytes\r\n");
                        sb.Append("Cache-Control: no-store\r\n");
                        sb.Append("Content-Length: ").Append(contentLen).Append("\r\n");
                        sb.Append("Connection: close\r\n\r\n");
                        byte[] headBytes = Encoding.ASCII.GetBytes(sb.ToString());
                        await net.WriteAsync(headBytes, 0, headBytes.Length, ct).ConfigureAwait(false);

                        if (method == "HEAD")
                        {
                            await FlushAndShutdownAsync(client, net, ct).ConfigureAwait(false);
                            return;
                        }

                        if (preBytes != null && preBytes.Length > 0)
                        {
                            int toWrite = (int)Math.Min(preBytes.Length, contentLen);
                            await net.WriteAsync(preBytes, 0, toWrite, ct).ConfigureAwait(false);
                            if (toWrite == contentLen)
                            {
                                await FlushAndShutdownAsync(client, net, ct).ConfigureAwait(false);
                                return;
                            }
                            rangeStart += toWrite;
                        }

                        long pos = rangeStart;
                        while (pos <= rangeEnd && !ct.IsCancellationRequested)
                        {
                            long chunkIdx = pos / CHUNK_SIZE;
                            PreemptStaleOnJump(entry, chunkIdx, rangeStart, contentLen);
                            TriggerPrefetch(entry, chunkIdx);

                            int offsetInChunk = (int)(pos - (chunkIdx * CHUNK_SIZE));
                            long chunkEndByte = Math.Min(total - 1, (chunkIdx * CHUNK_SIZE) + CHUNK_SIZE - 1);
                            int maxRelPos = (int)Math.Min(chunkEndByte - (chunkIdx * CHUNK_SIZE) + 1, (rangeEnd - (chunkIdx * CHUNK_SIZE)) + 1);
                            var sink = new ChunkStreamSink(net, offsetInChunk, maxRelPos);

                            byte[] chunkData = await GetOrFetchChunkAsync(entry, chunkIdx, true, sink, ct).ConfigureAwait(false);
                            int writtenUpTo = await sink.FinishAsync().ConfigureAwait(false);
                            if (sink.Aborted) break;

                            if (chunkData == null || chunkData.Length == 0)
                            {
                                if (writtenUpTo > offsetInChunk)
                                    pos += (writtenUpTo - offsetInChunk);
                                break;
                            }

                            int actualMax = Math.Min(maxRelPos, chunkData.Length);
                            if (writtenUpTo < actualMax)
                            {
                                int rem = actualMax - writtenUpTo;
                                await net.WriteAsync(chunkData, writtenUpTo, rem, ct).ConfigureAwait(false);
                                writtenUpTo = actualMax;
                            }
                            if (writtenUpTo <= offsetInChunk) break;
                            pos += (writtenUpTo - offsetInChunk);
                        }
                        await FlushAndShutdownAsync(client, net, ct).ConfigureAwait(false);
                    }
                }
                catch
                {
                    // Normal when player aborts Range connection during seek or stop
                }
            }
        }

        private async Task HandleHlsRequestAsync(
            NetworkStream net,
            string method,
            string path,
            string query,
            string rangeHdr,
            CancellationToken serverCt)
        {
            string rest = path.Substring(5); // after "/hls/"
            int slash = rest.IndexOf('/');
            if (slash <= 0)
            {
                await WriteErrorAsync(net, 404, "Bad HLS Path").ConfigureAwait(false);
                return;
            }
            string token = rest.Substring(0, slash);
            string sub = rest.Substring(slash + 1).ToLowerInvariant();

            HlsEntry entry;
            if (!_hlsEntries.TryGetValue(token, out entry))
            {
                await WriteErrorAsync(net, 404, "HLS Stream Expired").ConfigureAwait(false);
                return;
            }

            string targetRemote = entry.RemoteUrl;
            string uParam = ExtractQueryParam(query, "u");
            if (!string.IsNullOrEmpty(uParam))
            {
                string decoded = DecodeBase64Url(uParam);
                if (!string.IsNullOrEmpty(decoded)) targetRemote = decoded;
            }

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(serverCt, entry.Cts.Token))
            {
                var ct = linked.Token;
                if (sub == "index.m3u8" || sub == "m3u8")
                {
                    var res = await FetchTextWithFallbackAsync(targetRemote, entry.Cookie, entry.UserAgent, entry.Referer, entry.Origin, ct).ConfigureAwait(false);
                    if (res.Item1 == null)
                    {
                        await WriteErrorAsync(net, 502, "M3U8 Fetch Failed").ConfigureAwait(false);
                        return;
                    }
                    string rewritten = RewriteM3u8Playlist(res.Item1, targetRemote, token, _port);
                    byte[] body = Encoding.UTF8.GetBytes(rewritten);
                    string hdr = "HTTP/1.1 200 OK\r\nContent-Type: application/vnd.apple.mpegurl; charset=utf-8\r\nCache-Control: no-store\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                    byte[] hb = Encoding.ASCII.GetBytes(hdr);
                    await net.WriteAsync(hb, 0, hb.Length, ct).ConfigureAwait(false);
                    if (method != "HEAD")
                        await net.WriteAsync(body, 0, body.Length, ct).ConfigureAwait(false);
                    return;
                }

                if (sub == "seg" || sub == "key")
                {
                    var segRes = await FetchRawWithFallbackAsync(targetRemote, entry.Cookie, entry.UserAgent, entry.Referer, entry.Origin, rangeHdr, ct).ConfigureAwait(false);
                    if (segRes == null)
                    {
                        await WriteErrorAsync(net, 502, "Segment Fetch Failed").ConfigureAwait(false);
                        return;
                    }
                    byte[] data = segRes.Item2;
                    string ctype = !string.IsNullOrEmpty(segRes.Item3) ? segRes.Item3 : "video/mp2t";
                    int statusCode = segRes.Item1;
                    string statusText = statusCode == 206 ? "206 Partial Content" : "200 OK";
                    var sb = new StringBuilder();
                    sb.Append("HTTP/1.1 ").Append(statusText).Append("\r\n");
                    sb.Append("Content-Type: ").Append(ctype).Append("\r\n");
                    if (!string.IsNullOrEmpty(segRes.Item4))
                        sb.Append("Content-Range: ").Append(segRes.Item4).Append("\r\n");
                    sb.Append("Accept-Ranges: bytes\r\n");
                    sb.Append("Cache-Control: no-store\r\n");
                    sb.Append("Content-Length: ").Append(data.Length).Append("\r\n");
                    sb.Append("Connection: close\r\n\r\n");
                    byte[] hb = Encoding.ASCII.GetBytes(sb.ToString());
                    await net.WriteAsync(hb, 0, hb.Length, ct).ConfigureAwait(false);
                    if (method != "HEAD" && data.Length > 0)
                        await net.WriteAsync(data, 0, data.Length, ct).ConfigureAwait(false);
                    return;
                }

                await WriteErrorAsync(net, 404, "Unknown HLS Endpoint").ConfigureAwait(false);
            }
        }

        private static string RewriteM3u8Playlist(string playlistText, string playlistUrl, string token, int port)
        {
            Uri baseUri = null;
            try { baseUri = new Uri(playlistUrl); } catch { }
            string prefix = "http://127.0.0.1:" + port + "/hls/" + token + "/";
            var sb = new StringBuilder();
            bool nextIsPlaylist = false;

            using (var sr = new StringReader(playlistText ?? ""))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0)
                    {
                        sb.Append("\n");
                        continue;
                    }
                    if (trimmed.StartsWith("#"))
                    {
                        if (trimmed.StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
                            nextIsPlaylist = true;

                        if (trimmed.IndexOf("URI=\"", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            bool isMediaPlaylistTag = trimmed.StartsWith("#EXT-X-MEDIA", StringComparison.OrdinalIgnoreCase);
                            string replaced = Regex.Replace(trimmed, "URI=\"([^\"]+)\"", delegate(Match m)
                            {
                                string resolved = ResolveAbsoluteUrl(baseUri, m.Groups[1].Value);
                                bool isM3u8 = isMediaPlaylistTag || IsM3u8Url(resolved);
                                string endpoint = isM3u8 ? "m3u8" : "seg";
                                return "URI=\"" + prefix + endpoint + "?u=" + EncodeBase64Url(resolved) + "\"";
                            }, RegexOptions.IgnoreCase);
                            sb.Append(replaced).Append("\n");
                        }
                        else
                        {
                            sb.Append(trimmed).Append("\n");
                        }
                        continue;
                    }

                    string abs = ResolveAbsoluteUrl(baseUri, trimmed);
                    bool asPlaylist = nextIsPlaylist || IsM3u8Url(abs);
                    nextIsPlaylist = false;
                    string ep = asPlaylist ? "m3u8" : "seg";
                    sb.Append(prefix).Append(ep).Append("?u=").Append(EncodeBase64Url(abs)).Append("\n");
                }
            }
            return sb.ToString();
        }

        private static bool IsM3u8Url(string url)
        {
            try
            {
                return new Uri(url).AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return (url ?? "").IndexOf(".m3u8", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        private static string ResolveAbsoluteUrl(Uri baseUri, string rel)
        {
            if (string.IsNullOrEmpty(rel)) return "";
            if (rel.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return rel;
            if (baseUri != null)
            {
                try { return new Uri(baseUri, rel).ToString(); } catch { }
            }
            return rel;
        }

        private static string ExtractQueryParam(string query, string key)
        {
            if (string.IsNullOrEmpty(query)) return "";
            foreach (var part in query.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq);
                if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return "";
        }

        private static string EncodeBase64Url(string text)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? ""))
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private static string DecodeBase64Url(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            string s = b64.Replace('-', '+').Replace('_', '/');
            int mod = s.Length % 4;
            if (mod == 2) s += "==";
            else if (mod == 3) s += "=";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return ""; }
        }

        private async Task<Tuple<string, string>> FetchTextWithFallbackAsync(
            string url, string cookie, string ua, string referer, string origin, CancellationToken ct)
        {
            string err = "";
            for (int clientIdx = 0; clientIdx < 2; clientIdx++)
            {
                bool useProxy = clientIdx == 0 ? _preferProxy : !_preferProxy;
                HttpClient client = useProxy ? _proxyHttp : _http;
                try
                {
                    using (var req = BuildGenericRequest(url, cookie, ua, referer, origin, null))
                    using (var res = await client.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
                    {
                        if (!res.IsSuccessStatusCode)
                        {
                            err = "HTTP " + (int)res.StatusCode;
                            Log("HLS text upstream " + err + " (proxy=" + useProxy + ")");
                            continue;
                        }
                        string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!string.IsNullOrEmpty(txt))
                        {
                            _preferProxy = useProxy;
                            return Tuple.Create(txt, "");
                        }
                    }
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                    if (ct.IsCancellationRequested) break;
                }
            }
            return Tuple.Create<string, string>(null, err);
        }

        private async Task<Tuple<int, byte[], string, string>> FetchRawWithFallbackAsync(
            string url, string cookie, string ua, string referer, string origin, string rangeHdr, CancellationToken ct)
        {
            for (int clientIdx = 0; clientIdx < 2; clientIdx++)
            {
                bool useProxy = clientIdx == 0 ? _preferProxy : !_preferProxy;
                HttpClient client = useProxy ? _proxyHttp : _http;
                try
                {
                    using (var req = BuildGenericRequest(url, cookie, ua, referer, origin, rangeHdr))
                    using (var res = await client.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false))
                    {
                        if (!res.IsSuccessStatusCode) continue;
                        byte[] bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        string ctype = res.Content.Headers.ContentType != null ? res.Content.Headers.ContentType.ToString() : "video/mp2t";
                        string crange = res.Content.Headers.ContentRange != null ? res.Content.Headers.ContentRange.ToString() : "";
                        RecordBytes(bytes.Length);
                        _preferProxy = useProxy;
                        return Tuple.Create((int)res.StatusCode, bytes, ctype, crange);
                    }
                }
                catch
                {
                    if (ct.IsCancellationRequested) break;
                }
            }
            return null;
        }

        private static HttpRequestMessage BuildGenericRequest(
            string url, string cookie, string ua, string referer, string origin, string rangeHdr)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(ua)) req.Headers.TryAddWithoutValidation("User-Agent", ua);
            if (!string.IsNullOrEmpty(referer)) req.Headers.TryAddWithoutValidation("Referer", referer);
            if (!string.IsNullOrEmpty(origin)) req.Headers.TryAddWithoutValidation("Origin", origin);
            if (!string.IsNullOrEmpty(cookie)) req.Headers.TryAddWithoutValidation("Cookie", cookie);
            if (!string.IsNullOrEmpty(rangeHdr)) req.Headers.TryAddWithoutValidation("Range", rangeHdr);
            return req;
        }

        private static async Task FlushAndShutdownAsync(TcpClient client, NetworkStream net, CancellationToken ct)
        {
            try { await net.FlushAsync(ct).ConfigureAwait(false); } catch { }
            try { client.Client.Shutdown(SocketShutdown.Send); } catch { }
        }

        private static async Task<string> ReadHttpHeadersAsync(NetworkStream net, CancellationToken ct)
        {
            var ms = new MemoryStream();
            var buf = new byte[2048];
            int total = 0;
            while (total < 16384)
            {
                int n = await net.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);
                if (n <= 0) break;
                ms.Write(buf, 0, n);
                total += n;
                string s = Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                int end = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end >= 0) return s.Substring(0, end);
            }
            return "";
        }

        private static async Task WriteErrorAsync(NetworkStream net, int code, string reason)
        {
            byte[] b = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " " + reason + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            try { await net.WriteAsync(b, 0, b.Length).ConfigureAwait(false); } catch { }
        }

        private HttpRequestMessage BuildUpstreamRequest(StreamEntry entry, long start, long end)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, entry.RemoteUrl);
            if (!string.IsNullOrEmpty(entry.UserAgent)) req.Headers.TryAddWithoutValidation("User-Agent", entry.UserAgent);
            if (!string.IsNullOrEmpty(entry.Referer)) req.Headers.TryAddWithoutValidation("Referer", entry.Referer);
            if (!string.IsNullOrEmpty(entry.Origin)) req.Headers.TryAddWithoutValidation("Origin", entry.Origin);
            if (!string.IsNullOrEmpty(entry.Cookie)) req.Headers.TryAddWithoutValidation("Cookie", entry.Cookie);
            req.Headers.Range = new RangeHeaderValue(start, end);
            return req;
        }

        private void PreemptStaleOnJump(StreamEntry entry, long chunkIdx, long rangeStart = 0, long contentLen = long.MaxValue)
        {
            entry.LastAccessMs = JsonHelper.NowMs();
            // Tiny head probes (mpv / ffprobe opening the file) must never steal or cancel prefetch work.
            if (rangeStart == 0 && contentLen <= CHUNK_SIZE / 2) return;
            List<CancellationTokenSource> toCancel = null;
            lock (entry.CacheLock)
            {
                long prev = entry.LastReadChunk;
                entry.LastReadChunk = chunkIdx;
                if (prev >= 0 && Math.Abs(chunkIdx - prev) > 4)
                {
                    int ahead = entry.PrefetchAhead;
                    var keys = new List<long>(entry.InFlight.Keys);
                    for (int i = 0; i < keys.Count; i++)
                    {
                        long k = keys[i];
                        if (k < chunkIdx || k > chunkIdx + ahead)
                        {
                            InFlightItem item;
                            if (entry.InFlight.TryGetValue(k, out item))
                            {
                                // Never cancel priority chunks with active readers or shared promoted fetches.
                                if (item.IsPriority || item.Waiters > 1) continue;
                                entry.InFlight.Remove(k);
                                if (toCancel == null) toCancel = new List<CancellationTokenSource>();
                                toCancel.Add(item.Cts);
                            }
                        }
                    }
                }
            }
            if (toCancel != null)
            {
                for (int i = 0; i < toCancel.Count; i++)
                {
                    try { toCancel[i].Cancel(); } catch { }
                }
            }
        }

        private void TriggerPrefetch(StreamEntry entry, long currentChunk)
        {
            if (entry.TotalSize <= 0) return;
            long maxChunk = (entry.TotalSize - 1) / CHUNK_SIZE;
            int ahead = entry.PrefetchAhead;
            int conc = Math.Max(MIN_CONCURRENCY, Math.Min(MAX_CONCURRENCY, entry.ActiveConcurrency));
            if (JsonHelper.NowMs() < entry.BackoffUntilMs) conc = Math.Min(conc, MIN_CONCURRENCY);

            for (long offset = 1; offset <= ahead; offset++)
            {
                long idx = currentChunk + offset;
                if (idx > maxChunk) break;
                bool needed = false;
                lock (entry.CacheLock)
                {
                    if (!entry.Chunks.ContainsKey(idx) && !entry.InFlight.ContainsKey(idx) && entry.InFlight.Count < conc)
                        needed = true;
                }
                if (needed)
                {
                    long captured = idx;
                    var _ = GetOrFetchChunkAsync(entry, captured, false, null, entry.Cts.Token);
                }
            }
        }

        private Task<byte[]> GetOrFetchChunkAsync(
            StreamEntry entry,
            long chunkIdx,
            bool isPriority,
            ChunkStreamSink sink,
            CancellationToken ct)
        {
            entry.LastAccessMs = JsonHelper.NowMs();
            byte[] spooled = TryReadChunkFromSpool(entry, chunkIdx);
            if (spooled != null)
            {
                lock (entry.CacheLock)
                {
                    entry.Chunks[chunkIdx] = spooled;
                    entry.Lru.Remove(chunkIdx);
                    entry.Lru.AddLast(chunkIdx);
                    while (entry.Chunks.Count > MAX_CACHED_CHUNKS && entry.Lru.First != null)
                    {
                        long evict = entry.Lru.First.Value;
                        entry.Lru.RemoveFirst();
                        entry.Chunks.Remove(evict);
                    }
                }
                return Task.FromResult(spooled);
            }
            InFlightItem promoted = null;
            lock (entry.CacheLock)
            {
                byte[] cached;
                if (entry.Chunks.TryGetValue(chunkIdx, out cached))
                {
                    entry.Lru.Remove(chunkIdx);
                    entry.Lru.AddLast(chunkIdx);
                    return Task.FromResult(cached);
                }
                InFlightItem existing;
                if (entry.InFlight.TryGetValue(chunkIdx, out existing))
                {
                    Interlocked.Increment(ref existing.Waiters);
                    var sharedTask = existing.Task;
                    sharedTask.ContinueWith(delegate
                    {
                        try { Interlocked.Decrement(ref existing.Waiters); } catch { }
                    });
                    if (isPriority)
                    {
                        if (sink != null) existing.Sink = sink;
                        if (!existing.IsPriority)
                        {
                            existing.IsPriority = true;
                            promoted = existing;
                        }
                    }
                    if (promoted == null) return sharedTask;
                }
                else
                {
                    long start = chunkIdx * CHUNK_SIZE;
                    long end = Math.Min(entry.TotalSize - 1, start + CHUNK_SIZE - 1);
                    var itemCts = CancellationTokenSource.CreateLinkedTokenSource(entry.Cts.Token);
                    var item = new InFlightItem { Cts = itemCts, IsPriority = isPriority, Sink = sink, Waiters = 1 };
                    item.Task = FetchAndStoreChunkAsync(entry, chunkIdx, start, end, isPriority, sink, item, itemCts);
                    entry.InFlight[chunkIdx] = item;
                    return item.Task;
                }
            }
            return AwaitPromotedChunkWithHedgeAsync(entry, chunkIdx, promoted, ct);
        }

        private async Task<byte[]> AwaitPromotedChunkWithHedgeAsync(
            StreamEntry entry,
            long chunkIdx,
            InFlightItem existing,
            CancellationToken ct)
        {
            Task<byte[]> waitExisting = existing.Task;
            Task timeout = Task.Delay(1500, ct);
            Task firstDone = await Task.WhenAny(waitExisting, timeout).ConfigureAwait(false);
            if (firstDone == waitExisting || ct.IsCancellationRequested || entry.Cts.IsCancellationRequested)
            {
                return await waitExisting.ConfigureAwait(false);
            }

            long start = chunkIdx * CHUNK_SIZE;
            long end = Math.Min(entry.TotalSize - 1, start + CHUNK_SIZE - 1);
            Log("Promoting slow prefetched chunk " + chunkIdx + " with priority hedge");
            Task<byte[]> hedge = FetchSingleAttemptAsync(entry, start, end, !_preferProxy, true, null, existing, null, entry.Cts.Token);

            var racers = new List<Task<byte[]>> { waitExisting, hedge };
            while (racers.Count > 0)
            {
                Task<byte[]> winner = await Task.WhenAny(racers).ConfigureAwait(false);
                racers.Remove(winner);
                byte[] bytes = await winner.ConfigureAwait(false);
                if (bytes != null && bytes.Length > 0)
                {
                    if (winner == hedge)
                    {
                        // Do not cancel a shared promoted CTS while another waiter still awaits it.
                        if (existing.Waiters <= 1)
                        {
                            try { existing.Cts.Cancel(); } catch { }
                        }
                        StoreChunkInCache(entry, chunkIdx, existing, bytes);
                    }
                    return bytes;
                }
            }
            return null;
        }

        private void StoreChunkInCache(StreamEntry entry, long chunkIdx, InFlightItem item, byte[] data)
        {
            lock (entry.CacheLock)
            {
                InFlightItem cur;
                if (entry.InFlight.TryGetValue(chunkIdx, out cur) && cur == item)
                    entry.InFlight.Remove(chunkIdx);

                if (data != null && data.Length > 0)
                {
                    entry.Chunks[chunkIdx] = data;
                    entry.Lru.Remove(chunkIdx);
                    entry.Lru.AddLast(chunkIdx);
                    while (entry.Chunks.Count > MAX_CACHED_CHUNKS && entry.Lru.First != null)
                    {
                        long evict = entry.Lru.First.Value;
                        int ahead = entry.PrefetchAhead;
                        if (evict >= entry.LastReadChunk && evict <= entry.LastReadChunk + ahead)
                        {
                            var node = entry.Lru.First;
                            long bestEvict = evict;
                            while (node != null)
                            {
                                if (node.Value < entry.LastReadChunk || node.Value > entry.LastReadChunk + ahead + 2)
                                {
                                    bestEvict = node.Value;
                                    break;
                                }
                                node = node.Next;
                            }
                            evict = bestEvict;
                        }
                        entry.Lru.Remove(evict);
                        entry.Chunks.Remove(evict);
                    }
                }
            }
            if (data != null && data.Length > 0)
                WriteChunkToSpool(entry, chunkIdx, data);
        }

        private async Task<byte[]> FetchAndStoreChunkAsync(
            StreamEntry entry,
            long chunkIdx,
            long start,
            long end,
            bool isPriority,
            ChunkStreamSink sink,
            InFlightItem selfItem,
            CancellationTokenSource itemCts)
        {
            try
            {
                byte[] data = await FetchRangeWithHedgingAsync(entry, start, end, isPriority, sink, selfItem, itemCts.Token).ConfigureAwait(false);
                if (!itemCts.IsCancellationRequested)
                {
                    StoreChunkInCache(entry, chunkIdx, selfItem, data);
                    if (data != null && data.Length > 0)
                        TriggerPrefetch(entry, chunkIdx);
                }
                else
                {
                    lock (entry.CacheLock)
                    {
                        InFlightItem cur;
                        if (entry.InFlight.TryGetValue(chunkIdx, out cur) && cur == selfItem)
                            entry.InFlight.Remove(chunkIdx);
                    }
                }
                return data;
            }
            catch
            {
                lock (entry.CacheLock)
                {
                    InFlightItem cur;
                    if (entry.InFlight.TryGetValue(chunkIdx, out cur) && cur == selfItem)
                        entry.InFlight.Remove(chunkIdx);
                }
                return null;
            }
            finally
            {
                try { itemCts.Dispose(); } catch { }
            }
        }

        private async Task<bool> TryRefreshEntryUrlAsync(StreamEntry entry, string failedUrl, CancellationToken ct)
        {
            if (entry.RefreshUrl == null && entry.RefreshAuth == null) return false;
            bool acquired = false;
            try
            {
                await entry.RefreshSem.WaitAsync(ct).ConfigureAwait(false);
                acquired = true;
                if (!string.Equals(entry.RemoteUrl, failedUrl, StringComparison.Ordinal))
                    return true;
                long now = JsonHelper.NowMs();
                if (now - entry.LastRefreshMs < 15000)
                    return false;
                string newUrl = null;
                if (entry.RefreshAuth != null)
                {
                    var pair = await entry.RefreshAuth(ct).ConfigureAwait(false);
                    if (pair != null)
                    {
                        newUrl = pair.Item1;
                        if (!string.IsNullOrEmpty(pair.Item2))
                            entry.Cookie = pair.Item2;
                    }
                }
                if (string.IsNullOrEmpty(newUrl) && entry.RefreshUrl != null)
                    newUrl = await entry.RefreshUrl(ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(newUrl))
                {
                    entry.RemoteUrl = newUrl;
                    entry.LastRefreshMs = JsonHelper.NowMs();
                    TuneServicePoint(newUrl);
                    Log("Auto-refreshed expired stream URL for token " + entry.Token);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log("RefreshUrl failed: " + ex.Message);
            }
            finally
            {
                if (acquired) { try { entry.RefreshSem.Release(); } catch { } }
            }
            return false;
        }

        private async Task<byte[]> FetchRangeWithHedgingAsync(
            StreamEntry entry,
            long start,
            long end,
            bool isPriority,
            ChunkStreamSink sink,
            InFlightItem item,
            CancellationToken ct)
        {
            if (!isPriority)
            {
                return await FetchSingleAttemptAsync(entry, start, end, _preferProxy, false, sink, item, null, ct).ConfigureAwait(false);
            }

            long startMs = JsonHelper.NowMs();
            long lastProgMs = startMs;
            long gotBytes = 0;

            using (var winnerCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                Action<int> onProg = delegate(int b)
                {
                    Interlocked.Exchange(ref lastProgMs, JsonHelper.NowMs());
                    Interlocked.Add(ref gotBytes, b);
                };

                Task<byte[]> primary = FetchSingleAttemptAsync(entry, start, end, _preferProxy, true, sink, item, onProg, winnerCts.Token);
                Task<byte[]> hedge = null;
                bool rescueUsed = false;

                while (!primary.IsCompleted && !ct.IsCancellationRequested)
                {
                    Task delayTask = Task.Delay(350, ct);
                    Task completed = null;
                    bool canceled = false;
                    try
                    {
                        completed = await Task.WhenAny(primary, delayTask).ConfigureAwait(false);
                    }
                    catch
                    {
                        canceled = true;
                    }
                    if (canceled || primary.IsCompleted) break;

                    long now = JsonHelper.NowMs();
                    long elapsed = now - startMs;
                    long sinceProg = now - Interlocked.Read(ref lastProgMs);
                    long curBytes = Interlocked.Read(ref gotBytes);
                    double curRate = (curBytes * 1000.0) / Math.Max(1, elapsed);
                    double ema = entry.EmaBps;
                    double slowThreshold = Math.Max(80.0 * 1024.0, ema * 0.25);

                    bool inBackoff = now < entry.BackoffUntilMs;
                    if (inBackoff)
                    {
                        // Suppress hedging during 429/503 backoff, except one rescue attempt after >6s zero progress.
                        if (!rescueUsed && sinceProg > 6000)
                        {
                            rescueUsed = true;
                            Log("Backoff rescue hedge for range " + start + "-" + end + " (zero progress " + sinceProg + "ms)");
                            hedge = FetchSingleAttemptAsync(entry, start, end, !_preferProxy, true, sink, item, null, winnerCts.Token);
                            break;
                        }
                        continue;
                    }

                    if (elapsed >= 1500 && (sinceProg >= 2200 || (curBytes < (end - start + 1) && curRate < slowThreshold)))
                    {
                        Log("Triggering straggler hedge for range " + start + "-" + end + " (elapsed=" + elapsed + "ms, rate=" + (long)curRate + " B/s)");
                        hedge = FetchSingleAttemptAsync(entry, start, end, !_preferProxy, true, sink, item, null, winnerCts.Token);
                        break;
                    }
                }

                if (hedge == null)
                {
                    return await primary.ConfigureAwait(false);
                }

                var racers = new List<Task<byte[]>> { primary, hedge };
                while (racers.Count > 0)
                {
                    Task<byte[]> done = await Task.WhenAny(racers).ConfigureAwait(false);
                    racers.Remove(done);
                    byte[] bytes = await done.ConfigureAwait(false);
                    if (bytes != null && bytes.Length > 0)
                    {
                        try { winnerCts.Cancel(); } catch { }
                        return bytes;
                    }
                }
                return null;
            }
        }

        private async Task<byte[]> FetchSingleAttemptAsync(
            StreamEntry entry,
            long start,
            long end,
            bool startUseProxy,
            bool isPriorityOrHedge,
            ChunkStreamSink sink,
            InFlightItem item,
            Action<int> onProgress,
            CancellationToken ct)
        {
            bool acquired = false;
            if (!isPriorityOrHedge)
            {
                await _netSlots.WaitAsync(ct).ConfigureAwait(false);
                acquired = true;
            }
            try
            {
                int maxAttempts = isPriorityOrHedge ? PRIORITY_MAX_ATTEMPTS : PREFETCH_MAX_ATTEMPTS;
                for (int attempt = 0; attempt < maxAttempts; attempt++)
                {
                    bool useProxy = (attempt % 2 == 0) ? startUseProxy : !startUseProxy;
                    HttpClient client = useProxy ? _proxyHttp : _http;
                    bool shouldRetry = false;
                    bool throttled = false;
                    string usedUrl = entry.RemoteUrl;
                    long reqStartMs = JsonHelper.NowMs();
                    try
                    {
                        using (var req = BuildUpstreamRequest(entry, start, end))
                        using (var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            int status = (int)res.StatusCode;
                            if (status == 403 || status == 410)
                            {
                                Log("FetchRange HTTP " + status + " expired, trying URL refresh");
                                bool refreshed = await TryRefreshEntryUrlAsync(entry, usedUrl, ct).ConfigureAwait(false);
                                if (refreshed)
                                {
                                    shouldRetry = true;
                                }
                                else if (attempt < maxAttempts - 1)
                                {
                                    shouldRetry = true;
                                }
                            }
                            else if (status == 429 || status == 503)
                            {
                                throttled = true;
                                long nowMs = JsonHelper.NowMs();
                                long retryAt = ParseRetryAfterMs(res, nowMs);
                                long backoffUntil = Math.Max(nowMs + MIN_BACKOFF_MS, retryAt);
                                Log("FetchRange throttled HTTP " + status + ", backing off concurrency");
                                lock (entry.CacheLock)
                                {
                                    entry.ActiveConcurrency = Math.Max(MIN_CONCURRENCY, entry.ActiveConcurrency / 2);
                                    entry.FastChunkStreak = 0;
                                    if (backoffUntil > entry.BackoffUntilMs) entry.BackoffUntilMs = backoffUntil;
                                }
                                if (attempt < maxAttempts - 1)
                                {
                                    if (attempt >= 1)
                                    {
                                        bool rr = await TryRefreshEntryUrlAsync(entry, usedUrl, ct).ConfigureAwait(false);
                                        if (!rr && attempt == maxAttempts - 1) break;
                                    }
                                    shouldRetry = true;
                                }
                            }
                            else if (!res.IsSuccessStatusCode)
                            {
                                Log("FetchRange HTTP " + status + " (proxy=" + useProxy + ")");
                                shouldRetry = (attempt < maxAttempts - 1);
                            }
                            else
                            {
                                int expected = (int)Math.Min(CHUNK_SIZE, end - start + 1);
                                bool validRange = false;
                                if (res.StatusCode == HttpStatusCode.PartialContent)
                                {
                                    var cr = res.Content.Headers.ContentRange;
                                    if (cr != null && cr.HasRange)
                                    {
                                        string rawCr = cr.ToString() ?? "";
                                        string expectPrefix = "bytes " + start + "-";
                                        if (rawCr.StartsWith(expectPrefix, StringComparison.OrdinalIgnoreCase) &&
                                            string.Equals(cr.Unit, "bytes", StringComparison.OrdinalIgnoreCase) &&
                                            cr.From.HasValue && cr.From.Value == start)
                                        {
                                            validRange = true;
                                        }
                                    }
                                }
                                else if (res.StatusCode == HttpStatusCode.OK)
                                {
                                    // Only accept a 200 OK when it is a small complete chunk from byte 0.
                                    long cl = res.Content.Headers.ContentLength ?? -1;
                                    if (start == 0 && cl > 0 && cl <= CHUNK_SIZE && cl == expected)
                                        validRange = true;
                                }
                                if (!validRange)
                                {
                                    Log("FetchRange invalid partial response status=" + status + " range=" + start + "-" + end);
                                    shouldRetry = (attempt < maxAttempts - 1);
                                }
                                else
                                {
                                using (var stream = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                using (var ms = new MemoryStream(expected))
                                {
                                    var buf = new byte[65536];
                                    int relPos = 0;
                                    int n;
                                    while (relPos < expected)
                                    {
                                        int want = Math.Min(buf.Length, expected - relPos);
                                        n = await stream.ReadAsync(buf, 0, want, ct).ConfigureAwait(false);
                                        if (n <= 0) break;
                                        ms.Write(buf, 0, n);
                                        RecordBytes(n);
                                        if (onProgress != null) onProgress(n);
                                        ChunkStreamSink curSink = item != null ? item.Sink : sink;
                                        if (curSink != null && curSink.Active && !curSink.Aborted)
                                        {
                                            await curSink.EmitAsync(relPos, buf, n, ct).ConfigureAwait(false);
                                        }
                                        relPos += n;
                                    }
                                    byte[] arr = ms.ToArray();
                                    if (arr.Length == expected)
                                    {
                                        _preferProxy = useProxy;
                                        long durMs = Math.Max(10, JsonHelper.NowMs() - reqStartMs);
                                        double bps = (arr.Length * 1000.0) / durMs;
                                        lock (entry.CacheLock)
                                        {
                                            entry.EmaBps = entry.EmaBps <= 0 ? bps : (entry.EmaBps * 0.7 + bps * 0.3);
                                            if (durMs < 2000 && JsonHelper.NowMs() >= entry.BackoffUntilMs)
                                            {
                                                entry.FastChunkStreak++;
                                                if (entry.FastChunkStreak >= 4 && entry.ActiveConcurrency < MAX_CONCURRENCY)
                                                {
                                                    entry.ActiveConcurrency = Math.Min(MAX_CONCURRENCY, entry.ActiveConcurrency + 2);
                                                    entry.FastChunkStreak = 0;
                                                }
                                            }
                                            else if (durMs > 5000)
                                            {
                                                entry.FastChunkStreak = 0;
                                            }
                                        }
                                        return arr;
                                    }
                                    shouldRetry = (attempt < maxAttempts - 1);
                                }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (ct.IsCancellationRequested) return null;
                        Log("FetchRange err (proxy=" + useProxy + "): " + ex.Message);
                        if (attempt >= maxAttempts - 1) return null;
                        shouldRetry = true;
                    }
                    if (shouldRetry)
                    {
                        int delayMs = 120;
                        if (throttled)
                        {
                            long nowMs = JsonHelper.NowMs();
                            long waitUntil = entry.BackoffUntilMs;
                            if (waitUntil > nowMs)
                                delayMs = (int)Math.Min(waitUntil - nowMs, 30000);
                            else
                                delayMs = NextJitter(800, 1800);
                            delayMs += NextJitter(200, 1200);
                        }
                        else if (attempt > 0)
                        {
                            delayMs = NextJitter(200, 600) * (attempt + 1);
                        }
                        bool delayFailed = false;
                        try { await Task.Delay(Math.Max(80, delayMs), ct).ConfigureAwait(false); } catch { delayFailed = true; }
                        if (delayFailed) return null;
                    }
                    else
                    {
                        return null;
                    }
                }
                return null;
            }
            finally
            {
                if (acquired) { try { _netSlots.Release(); } catch { } }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { if (_serverCts != null) _serverCts.Cancel(); } catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            foreach (var kv in _entries)
            {
                try { kv.Value.Cts.Cancel(); } catch { }
            }
            foreach (var kv in _hlsEntries)
            {
                try { kv.Value.Cts.Cancel(); } catch { }
            }
            _entries.Clear();
            _hlsEntries.Clear();
            CleanupDiskSpoolDir();
            try { _http.Dispose(); } catch { }
            try { _proxyHttp.Dispose(); } catch { }
        }
    }
}
