$ErrorActionPreference = 'Stop'

$passed = 0
$failed = 0
function Assert-True($cond, $msg) {
    if ($cond) {
        $script:passed++
        Write-Host "[PASS] $msg"
    } else {
        $script:failed++
        Write-Host "[FAIL] $msg" -ForegroundColor Red
    }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $repoRoot 'release\QuarkBox-Native\QuarkBox.exe'
$asm = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($exe))

Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuarkBoxTestMock
{
    public sealed class MockTestServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public readonly byte[] StreamPayload;
        public readonly ConcurrentDictionary<string, int> HitCounts = new ConcurrentDictionary<string, int>();
        public readonly ConcurrentDictionary<string, string> UploadedFiles = new ConcurrentDictionary<string, string>();
        public readonly ConcurrentDictionary<string, string> UploadedMime = new ConcurrentDictionary<string, string>();
        public sealed class SyncFileRecord
        {
            public string Fid;
            public string Name;
            public string ObjKey;
            public long UpdatedAt;
        }

        public readonly ConcurrentDictionary<string, SyncFileRecord> SyncFolderFiles = new ConcurrentDictionary<string, SyncFileRecord>();
        public readonly List<string> DeletedFids = new List<string>();
        public string SyncFolderFid = "";
        public string LatestSyncFid = "";
        public long LatestSyncUpdatedAt = 0;
        public bool ReturnExtraCallbackField = false;
        public bool ReturnNullCallback = false;
        public string LastAuthMeta = "";
        public string LastOssCallbackHeader = "";
        public bool SawOssCallbackHeader = false;
        public int Port { get; private set; }
        public string BaseUrl { get { return "http://127.0.0.1:" + Port; } }

        private int _hedgeSlowDone = 0;
        private int _prefetchSlowDone = 0;
        public bool RefreshInvoked = false;

        public Func<CancellationToken, Task<string>> MakeRefreshCallback()
        {
            return (ct) => {
                RefreshInvoked = true;
                return Task.FromResult(BaseUrl + "/stream_fresh");
            };
        }

        public MockTestServer(int streamBytes)
        {
            StreamPayload = new byte[streamBytes];
            for (int i = 0; i < streamBytes; i++)
            {
                StreamPayload[i] = (byte)((i * 131 + (i >> 8) * 17 + (i >> 16) * 53) & 0xFF);
            }
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start(64);
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Task.Run(() => AcceptLoopAsync(_cts.Token));
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var cli = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    var _ = Task.Run(() => HandleClientAsync(cli));
                }
                catch { break; }
            }
        }

        private async Task HandleClientAsync(TcpClient cli)
        {
            using (cli)
            {
                try
                {
                    cli.ReceiveTimeout = 10000;
                    cli.SendTimeout = 15000;
                    var ns = cli.GetStream();
                    byte[] buf = new byte[16384];
                    int read = 0;
                    int headerEnd = -1;
                    while (read < buf.Length)
                    {
                        int n = await ns.ReadAsync(buf, read, buf.Length - read).ConfigureAwait(false);
                        if (n <= 0) break;
                        read += n;
                        string s = Encoding.ASCII.GetString(buf, 0, read);
                        headerEnd = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                        if (headerEnd >= 0) break;
                    }
                    if (headerEnd < 0) return;

                    string headStr = Encoding.ASCII.GetString(buf, 0, headerEnd);
                    int bodyOffset = headerEnd + 4;
                    var lines = headStr.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    var reqParts = lines[0].Split(' ');
                    if (reqParts.Length < 2) return;
                    string method = reqParts[0].ToUpperInvariant();
                    string rawTarget = reqParts[1];
                    string path = rawTarget;
                    int qIdx = path.IndexOf('?');
                    if (qIdx >= 0) path = path.Substring(0, qIdx);

                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int c = lines[i].IndexOf(':');
                        if (c > 0) headers[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
                    }

                    int contentLen = 0;
                    if (headers.ContainsKey("Content-Length")) int.TryParse(headers["Content-Length"], out contentLen);
                    byte[] bodyBytes = new byte[contentLen];
                    int haveBody = Math.Max(0, read - bodyOffset);
                    if (haveBody > 0 && contentLen > 0)
                        Buffer.BlockCopy(buf, bodyOffset, bodyBytes, 0, Math.Min(haveBody, contentLen));
                    int pos = Math.Min(haveBody, contentLen);
                    while (pos < contentLen)
                    {
                        int n = await ns.ReadAsync(bodyBytes, pos, contentLen - pos).ConfigureAwait(false);
                        if (n <= 0) break;
                        pos += n;
                    }
                    string bodyText = contentLen > 0 ? Encoding.UTF8.GetString(bodyBytes, 0, pos) : "";

                    HitCounts.AddOrUpdate(path, 1, (_, v) => v + 1);

                    // Stream endpoints
                    if (path == "/stream_ok" || path == "/stream_hedge" || path == "/stream_prefetch_stall" || path == "/stream_fresh")
                    {
                        await ServeStreamAsync(ns, method, path, headers).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/stream_expired")
                    {
                        byte[] errHdr = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        await ns.WriteAsync(errHdr, 0, errHdr.Length).ConfigureAwait(false);
                        return;
                    }

                    // OSS upload endpoints
                    if (path.StartsWith("/oss/"))
                    {
                        string key = path.Substring(5);
                        if (method == "PUT")
                        {
                            UploadedFiles[key] = bodyText;
                            byte[] putHdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nETag: \"MOCK-ETAG-1\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                            await ns.WriteAsync(putHdr, 0, putHdr.Length).ConfigureAwait(false);
                            return;
                        }
                        if (method == "POST")
                        {
                            SawOssCallbackHeader = headers.ContainsKey("x-oss-callback");
                            LastOssCallbackHeader = SawOssCallbackHeader ? headers["x-oss-callback"] : "";
                            byte[] postHdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok");
                            await ns.WriteAsync(postHdr, 0, postHdr.Length).ConfigureAwait(false);
                            return;
                        }
                    }

                    // Mock Quark Drive endpoints
                    if (path == "/file/sort")
                    {
                        string pdir = GetQueryParam(rawTarget, "pdir_fid");
                        var list = new List<Dictionary<string, object>>();
                        if (pdir == "0" && !string.IsNullOrEmpty(SyncFolderFid))
                        {
                            list.Add(new Dictionary<string, object> {
                                { "fid", SyncFolderFid }, { "file_name", "QuarkBox同步" }, { "dir", true },
                                { "file", false }, { "size", 0 }, { "updated_at", LatestSyncUpdatedAt }
                            });
                        }
                        else if (!string.IsNullOrEmpty(SyncFolderFid) && pdir == SyncFolderFid)
                        {
                            foreach (var rec in SyncFolderFiles.Values)
                            {
                                list.Add(new Dictionary<string, object> {
                                    { "fid", rec.Fid }, { "file_name", rec.Name }, { "dir", false },
                                    { "file", true }, { "size", (UploadedFiles.ContainsKey(rec.ObjKey) ? UploadedFiles[rec.ObjKey].Length : 10) },
                                    { "updated_at", rec.UpdatedAt }
                                });
                            }
                        }
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 }, { "status", 200 },
                            { "data", new Dictionary<string, object> { { "list", list } } }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file" && method == "POST")
                    {
                        SyncFolderFid = "mock_sync_dir_001";
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 }, { "data", new Dictionary<string, object> { { "fid", SyncFolderFid } } }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file/upload/pre")
                    {
                        var preBody = _json.Deserialize<Dictionary<string, object>>(bodyText);
                        string reqName = (preBody != null && preBody.ContainsKey("file_name")) ? preBody["file_name"].ToString() : "library_sync_v1.json";
                        // Simulate real Quark Drive auto-renaming on duplicate filename in the same folder
                        bool dup = false;
                        foreach (var r in SyncFolderFiles.Values)
                        {
                            if (string.Equals(r.Name, reqName, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                        }
                        string finalName = dup ? (Path.GetFileNameWithoutExtension(reqName) + " (1)" + Path.GetExtension(reqName)) : reqName;
                        string newFid = "sync_file_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                        string objKey = ReturnExtraCallbackField ? ("/obj_sync_" + newFid) : ("obj_sync_" + newFid);
                        string cleanKey = objKey.TrimStart('/');
                        LatestSyncFid = newFid;
                        LatestSyncUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        SyncFolderFiles[newFid] = new SyncFileRecord { Fid = newFid, Name = finalName, ObjKey = cleanKey, UpdatedAt = LatestSyncUpdatedAt };

                        object cbPayload = null;
                        if (!ReturnNullCallback)
                        {
                            var cbDict = new Dictionary<string, object> {
                                { "callbackUrl", "https://drive.quark.cn/cb" },
                                { "callbackBody", "ok" }
                            };
                            if (ReturnExtraCallbackField) cbDict["callbackBodyType"] = "application/x-www-form-urlencoded";
                            cbPayload = cbDict;
                        }
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 },
                            { "data", new Dictionary<string, object> {
                                { "task_id", "task_1" },
                                { "fid", newFid },
                                { "finish", false },
                                { "upload_id", "up_1" },
                                { "obj_key", objKey },
                                { "upload_url", BaseUrl + "/oss" },
                                { "bucket", "mock-bucket" },
                                { "auth_info", "ai_1" },
                                { "callback", cbPayload }
                            } }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file/update/hash")
                    {
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 }, { "data", new Dictionary<string, object> { { "finish", false } } }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file/upload/auth")
                    {
                        var ab = _json.Deserialize<Dictionary<string, object>>(bodyText);
                        if (ab != null && ab.ContainsKey("auth_meta")) LastAuthMeta = ab["auth_meta"].ToString();
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 }, { "data", new Dictionary<string, object> { { "auth_key", "OSS mock:sig" } } }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file/upload/finish")
                    {
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 }, { "data", new Dictionary<string, object> { { "finish", true } } }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file/delete")
                    {
                        var bd = _json.Deserialize<Dictionary<string, object>>(bodyText);
                        if (bd != null && bd.ContainsKey("filelist"))
                        {
                            var fl = bd["filelist"] as System.Collections.IEnumerable;
                            if (fl != null)
                            {
                                lock (DeletedFids)
                                {
                                    foreach (var x in fl)
                                    {
                                        string df = x.ToString();
                                        DeletedFids.Add(df);
                                        SyncFileRecord ignored;
                                        SyncFolderFiles.TryRemove(df, out ignored);
                                    }
                                }
                            }
                        }
                        await SendJsonAsync(ns, new Dictionary<string, object> { { "code", 0 }, { "data", new Dictionary<string, object>() } }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/file/download")
                    {
                        string reqFid = LatestSyncFid;
                        var bd = _json.Deserialize<Dictionary<string, object>>(bodyText);
                        if (bd != null && bd.ContainsKey("fids"))
                        {
                            var fl = bd["fids"] as System.Collections.IEnumerable;
                            if (fl != null) { foreach (var x in fl) { reqFid = x.ToString(); break; } }
                        }
                        var dlList = new List<Dictionary<string, object>> {
                            new Dictionary<string, object> {
                                { "fid", reqFid },
                                { "download_url", BaseUrl + "/dl/sync.json?fid=" + Uri.EscapeDataString(reqFid) }
                            }
                        };
                        await SendJsonAsync(ns, new Dictionary<string, object> {
                            { "code", 0 }, { "data", dlList }
                        }).ConfigureAwait(false);
                        return;
                    }
                    if (path == "/dl/sync.json")
                    {
                        string qFid = GetQueryParam(rawTarget, "fid");
                        SyncFileRecord rec;
                        string key = (!string.IsNullOrEmpty(qFid) && SyncFolderFiles.TryGetValue(qFid, out rec)) ? rec.ObjKey : "";
                        string content = (!string.IsNullOrEmpty(key) && UploadedFiles.ContainsKey(key)) ? UploadedFiles[key] : "{}";
                        byte[] b = Encoding.UTF8.GetBytes(content);
                        byte[] hdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + b.Length + "\r\nConnection: close\r\n\r\n");
                        await ns.WriteAsync(hdr, 0, hdr.Length).ConfigureAwait(false);
                        await ns.WriteAsync(b, 0, b.Length).ConfigureAwait(false);
                        return;
                    }

                    byte[] nf = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await ns.WriteAsync(nf, 0, nf.Length).ConfigureAwait(false);
                }
                catch { }
            }
        }

        private async Task ServeStreamAsync(NetworkStream ns, string method, string path, Dictionary<string, string> headers)
        {
            long total = StreamPayload.Length;
            long start = 0;
            long end = total - 1;
            bool isRange = false;
            if (headers.ContainsKey("Range"))
            {
                string rh = headers["Range"];
                if (rh.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = rh.Substring(6).Split('-');
                    long.TryParse(parts[0], out start);
                    if (parts.Length > 1 && !string.IsNullOrEmpty(parts[1])) long.TryParse(parts[1], out end);
                    end = Math.Min(total - 1, end);
                    isRange = true;
                }
            }
            if (path == "/stream_hedge" && start >= 1048576 && start < 2097152)
            {
                if (Interlocked.CompareExchange(ref _hedgeSlowDone, 1, 0) == 0)
                {
                    await Task.Delay(3500).ConfigureAwait(false);
                }
            }
            if (path == "/stream_prefetch_stall" && start >= 2097152 && start < 3145728)
            {
                if (Interlocked.CompareExchange(ref _prefetchSlowDone, 1, 0) == 0)
                {
                    await Task.Delay(3500).ConfigureAwait(false);
                }
            }
            long len = Math.Max(0, end - start + 1);
            var sb = new StringBuilder();
            if (isRange)
            {
                sb.Append("HTTP/1.1 206 Partial Content\r\n");
                sb.AppendFormat("Content-Range: bytes {0}-{1}/{2}\r\n", start, end, total);
            }
            else
            {
                sb.Append("HTTP/1.1 200 OK\r\n");
            }
            sb.AppendFormat("Content-Length: {0}\r\n", len);
            sb.Append("Content-Type: video/x-matroska\r\nAccept-Ranges: bytes\r\nConnection: close\r\n\r\n");
            byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
            await ns.WriteAsync(hdr, 0, hdr.Length).ConfigureAwait(false);
            if (method != "HEAD" && len > 0)
            {
                await ns.WriteAsync(StreamPayload, (int)start, (int)len).ConfigureAwait(false);
            }
        }

        private async Task SendJsonAsync(NetworkStream ns, Dictionary<string, object> obj)
        {
            byte[] b = Encoding.UTF8.GetBytes(_json.Serialize(obj));
            byte[] hdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + b.Length + "\r\nConnection: close\r\n\r\n");
            await ns.WriteAsync(hdr, 0, hdr.Length).ConfigureAwait(false);
            await ns.WriteAsync(b, 0, b.Length).ConfigureAwait(false);
        }

        private static string GetQueryParam(string raw, string key)
        {
            int q = raw.IndexOf('?');
            if (q < 0) return "";
            foreach (var kv in raw.Substring(q + 1).Split('&'))
            {
                int eq = kv.IndexOf('=');
                if (eq > 0 && kv.Substring(0, eq) == key)
                    return Uri.UnescapeDataString(kv.Substring(eq + 1));
            }
            return "";
        }

        public void Dispose()
        {
            try { _cts.Cancel(); } catch { }
            try { _listener.Stop(); } catch { }
        }
    }
}
'@ -ReferencedAssemblies System.Web.Extensions

$tmpRoot = Join-Path $env:TEMP ('qb_sync_proxy_test_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$dirA = Join-Path $tmpRoot 'storeA'
$dirB = Join-Path $tmpRoot 'storeB'
New-Item -ItemType Directory -Force -Path $dirA, (Join-Path $dirA 'covers'), (Join-Path $dirA 'subs') | Out-Null
New-Item -ItemType Directory -Force -Path $dirB, (Join-Path $dirB 'covers'), (Join-Path $dirB 'subs') | Out-Null

function New-IsoStore($dir) {
    $st = New-Object QuarkBoxNative.AppStore
    $t = $st.GetType()
    $t.GetProperty('DataDir').SetValue($st, $dir, $null)
    $t.GetProperty('CoverDir').SetValue($st, (Join-Path $dir 'covers'), $null)
    $t.GetProperty('SubDir').SetValue($st, (Join-Path $dir 'subs'), $null)
    $st.Library.Clear()
    $st.Progress.Clear()
    $st.Config.Cookies = ''
    $st.Config.Cookies115 = ''
    $st.Config.TmdbApiKey = ''
    $st.Config.ScanRoots.Clear()
    return $st
}

function Compare-BytesSlice([byte[]]$actual, [byte[]]$expected, [int]$offset) {
    if ($actual.Length -le 0) { return $false }
    for ($i = 0; $i -lt $actual.Length; $i++) {
        if ($actual[$i] -ne $expected[$offset + $i]) { return $false }
    }
    return $true
}

$mock = New-Object QuarkBoxTestMock.MockTestServer(4718592) # 4.5 MB synthetic stream
$proxy = [QuarkBoxNative.LocalStreamProxy]::Instance
$lanSrv = $null

try {
    # ==================== 1. SharedRules & parity_fixtures.json ====================
    $rulesCfg = [QuarkBoxNative.SharedRules]::LoadFromFile((Join-Path $repoRoot 'release\QuarkBox-Native\rules.json'))
    $fixtures = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'parity_fixtures.json') | ConvertFrom-Json
    $exp = $fixtures.expectedThresholds
    Assert-True ($rulesCfg.LoadedFromFile) "SharedRules loaded rules.json ($($rulesCfg.LoadedPath))"
    Assert-True ($rulesCfg.LetterboxDarkLum -eq [int]$exp.letterboxDarkLum -and $rulesCfg.MinLetterboxTextRows -eq [int]$exp.minLetterboxTextRows -and [math]::Abs($rulesCfg.StationarityThreshold - [double]$exp.stationarityThreshold) -lt 0.001) 'SharedRules thresholds match parity_fixtures.json'
    foreach ($fnCase in $fixtures.hardsubFilenames) {
        $got = [QuarkBoxNative.HardsubDetector]::HasExplicitHardsubFilename($fnCase.name)
        Assert-True ($got -eq [bool]$fnCase.expected) "Hardsub filename fixture '$($fnCase.name)' -> $got"
    }
    foreach ($alCase in $fixtures.chineseAliases) {
        $got = [QuarkBoxNative.OnlineSubtitleService]::ExpandChineseAlias($alCase.input)
        Assert-True ($got.StartsWith($alCase.expectedPrefix)) "Chinese alias fixture '$($alCase.input)' -> '$got'"
    }

    # ==================== 2. UI External Player Button Parity ====================
    $winOverlay = Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot 'native\PlayerOverlayWindow.cs')
    $winDetail = Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot 'native\MainViews.cs')
    $andPlayer = Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt')
    $andDetail = Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\MediaDetailScreen.kt')
    Assert-True ($winOverlay -notmatch '外部播' -and $winDetail -match '外部播放器') 'Windows: 外部播 removed from player bar, preserved in detail view'
    Assert-True ($andPlayer -notmatch 'IconButton\(onClick = \{ openCurrentInExternalPlayer' -and $andDetail -match '外部播放器') 'Android: player bar button removed, detail entry preserved'

    # ==================== 3. LocalStreamProxy 1MB chunking, Seek, Hedging, 403 Refresh ====================
    $localUrl = $proxy.RegisterStream("$($mock.BaseUrl)/stream_ok", 'c=1', 'UA', 'https://pan.quark.cn/', '', $mock.StreamPayload.Length, 'mkv', $null)
    $sp = [System.Net.ServicePointManager]::FindServicePoint([Uri]"$($mock.BaseUrl)/stream_ok")
    Assert-True ($sp.ConnectionLimit -ge 32) "ServicePoint.ConnectionLimit boosted to $($sp.ConnectionLimit) >= 32"

    $wc = New-Object System.Net.WebClient
    $allDownloaded = $wc.DownloadData($localUrl)
    Assert-True ($allDownloaded.Length -eq $mock.StreamPayload.Length -and (Compare-BytesSlice $allDownloaded $mock.StreamPayload 0)) 'LocalStreamProxy full 4.5MB 1MB-chunked transfer matches byte-for-byte'

    # Range Seek preemption test (jump directly to offset 3.2 MB)
    $seekOff = 3400000
    $seekLen = 131072
    $reqSeek = [System.Net.HttpWebRequest]::Create($localUrl)
    $reqSeek.AddRange($seekOff, $seekOff + $seekLen - 1)
    $respSeek = $reqSeek.GetResponse()
    $msSeek = New-Object System.IO.MemoryStream
    $respSeek.GetResponseStream().CopyTo($msSeek)
    $respSeek.Close()
    $seekBytes = $msSeek.ToArray()
    Assert-True ($seekBytes.Length -eq $seekLen -and (Compare-BytesSlice $seekBytes $mock.StreamPayload $seekOff)) 'LocalStreamProxy Range seek to 3.2MB returns exact bytes'

    # Straggler Hedging test: chunk 1 (1MB..2MB) has first request stalled 3500ms; hedge fires at ~1750ms & completes fast
    $hedgeUrl = $proxy.RegisterStream("$($mock.BaseUrl)/stream_hedge", 'c=1', 'UA', 'https://pan.quark.cn/', '', $mock.StreamPayload.Length, 'mkv', $null)
    $swHedge = [System.Diagnostics.Stopwatch]::StartNew()
    $reqHedge = [System.Net.HttpWebRequest]::Create($hedgeUrl)
    $reqHedge.AddRange(1048576, 1500000)
    $respHedge = $reqHedge.GetResponse()
    $msHedge = New-Object System.IO.MemoryStream
    $respHedge.GetResponseStream().CopyTo($msHedge)
    $respHedge.Close()
    $swHedge.Stop()
    $hedgeBytes = $msHedge.ToArray()
    Assert-True ($hedgeBytes.Length -eq 451425 -and (Compare-BytesSlice $hedgeBytes $mock.StreamPayload 1048576) -and $swHedge.ElapsedMilliseconds -lt 2600) "LocalStreamProxy straggler hedging beat 3500ms stall in $($swHedge.ElapsedMilliseconds)ms"

    # Slow prefetch straggler promotion test: background prefetch starts stalled chunk 2 (2MB..3MB, 3500ms);
    # request >512KB at chunk 2 so it bypasses small-range fast path, promotes existing in-flight prefetch, & hedges in ~1550ms
    $prefUrl = $proxy.RegisterStream("$($mock.BaseUrl)/stream_prefetch_stall", 'c=1', 'UA', 'https://pan.quark.cn/', '', $mock.StreamPayload.Length, 'mkv', $null)
    $reqHead = [System.Net.HttpWebRequest]::Create($prefUrl)
    $reqHead.AddRange(0, 65535)
    $respHead = $reqHead.GetResponse(); $respHead.Close()
    Start-Sleep -Milliseconds 150
    $swPref = [System.Diagnostics.Stopwatch]::StartNew()
    $reqC2 = [System.Net.HttpWebRequest]::Create($prefUrl)
    $reqC2.AddRange(2097152, 2700000)
    $respC2 = $reqC2.GetResponse()
    $msC2 = New-Object System.IO.MemoryStream
    $respC2.GetResponseStream().CopyTo($msC2)
    $respC2.Close()
    $swPref.Stop()
    $c2Bytes = $msC2.ToArray()
    Assert-True ($c2Bytes.Length -eq 602849 -and (Compare-BytesSlice $c2Bytes $mock.StreamPayload 2097152) -and $swPref.ElapsedMilliseconds -ge 1200 -and $swPref.ElapsedMilliseconds -lt 2600) "LocalStreamProxy slow prefetch straggler promoted & hedged in $($swPref.ElapsedMilliseconds)ms"

    # 403 expired URL auto-renewal test
    $refreshCb = $mock.MakeRefreshCallback()
    $expUrl = $proxy.RegisterStream("$($mock.BaseUrl)/stream_expired", 'c=1', 'UA', 'https://pan.quark.cn/', '', $mock.StreamPayload.Length, 'mkv', $refreshCb)
    $wc2 = New-Object System.Net.WebClient
    $refreshedData = $wc2.DownloadData($expUrl)
    Assert-True ($mock.RefreshInvoked -and $refreshedData.Length -eq $mock.StreamPayload.Length -and (Compare-BytesSlice $refreshedData $mock.StreamPayload 0)) 'LocalStreamProxy auto-renewed expired 403 URL and delivered intact stream'

    # ==================== 4. Quark Cloud Auto-Sync (Mocked API) + Bugs #1/#2/#4/#5 ====================
    $storeA = New-IsoStore $dirA
    $storeA.Config.Cookies = '__puus=SECRET_QUARK_COOKIE_DO_NOT_LEAK;__pus=TOPSECRET'
    $storeA.Config.Cookies115 = 'UID=SECRET_115_UID;CID=999;SEID=SECRET_SEID'
    $storeA.Config.TmdbApiKey = 'SECRET_TMDB_API_KEY_XYZ'
    $sr = New-Object QuarkBoxNative.ScanRoot
    $sr.Provider = 'quark'; $sr.Fid = 'root_mv_1'; $sr.Name = '4K电影库'; $sr.Path = '/4K电影库'
    $storeA.Config.ScanRoots.Add($sr)

    $it1 = New-Object QuarkBoxNative.MediaItem
    $it1.Id = 'qk_sync_001'; $it1.Key = 'blade_runner_2049_2017'; $it1.Kind = 'movie'
    $it1.Title = '银翼杀手2049'; $it1.Year = 2017; $it1.ManualLocked = $true; $it1.UpdatedAt = 1700000050000
    $mf1 = New-Object QuarkBoxNative.MediaFile
    $mf1.Fid = 'fid_br2049'; $mf1.Name = 'Blade.Runner.2049.2160p.mkv'; $mf1.Size = 35000000000
    $it1.Files.Add($mf1)
    $storeA.Library.Add($it1)
    $storeA.SaveProgress('qk_sync_001', 'fid_br2049', 421.5, 9800.0)

    # Bug #5 test: extra callbackBodyType + leading slash in obj_key
    $mock.ReturnExtraCallbackField = $true
    $quarkA = New-Object QuarkBoxNative.QuarkClient($storeA)
    $quarkA.ApiBaseOverride = $mock.BaseUrl
    $pushed = [QuarkBoxNative.LibrarySyncService]::PushToQuarkCloudAsync($storeA, $quarkA, $false, $false, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    $firstRec = $mock.SyncFolderFiles[$mock.LatestSyncFid]
    $uploadedJson = ''
    [void]$mock.UploadedFiles.TryGetValue($firstRec.ObjKey, [ref]$uploadedJson)
    $cbDecoded = [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($mock.LastOssCallbackHeader))
    Assert-True ($pushed -and $uploadedJson.Contains('"schema":"quarkbox-sync-v1"')) 'PushToQuarkCloudAsync uploaded quarkbox-sync-v1 snapshot to mock Quark Drive'
    Assert-True ($cbDecoded.Contains('callbackBodyType') -and -not $cbDecoded.Contains('\/') -and $mock.LastAuthMeta.Contains('/mock-bucket/obj_sync_') -and -not $mock.LastAuthMeta.Contains('//obj_sync_')) 'OSS callback preserved all fields without \/ escape and normalized leading / in obj_key'
    Assert-True (-not $uploadedJson.Contains('SECRET_QUARK_COOKIE') -and -not $uploadedJson.Contains('SECRET_115_UID') -and -not $uploadedJson.Contains('SECRET_TMDB_API_KEY')) 'Uploaded cloud sync JSON contains ZERO cookies, tokens, or API keys'

    # Pull into clean Store B
    $storeB = New-IsoStore $dirB
    $storeB.Config.Cookies = '__puus=DEVICE_B_COOKIE'
    $quarkB = New-Object QuarkBoxNative.QuarkClient($storeB)
    $quarkB.ApiBaseOverride = $mock.BaseUrl
    $pullRes = [QuarkBoxNative.LibrarySyncService]::PullFromQuarkCloudAsync($storeB, $quarkB, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-True ($pullRes.Item1 -and $storeB.Library.Count -eq 1 -and $storeB.Library[0].Title -eq '银翼杀手2049') "PullFromQuarkCloudAsync merged library into Device B (count=$($storeB.Library.Count))"
    Assert-True ($storeB.Config.ScanRoots.Count -eq 1 -and $storeB.Progress.ContainsKey('qk_sync_001') -and [math]::Abs($storeB.Progress['qk_sync_001'].Files['fid_br2049'].Time - 421.5) -lt 0.1) 'PullFromQuarkCloudAsync merged scanRoots and watch progress into Device B'

    # Bug #1 & #2 & #5 null-callback test:
    # Separate Device C with only Movie C pushes WITHOUT pulling first -> must pull-merge Movie A + push BOTH,
    # must use unique timestamped filename (no '(1)' duplicate auto-rename), delete old fid, and handle null callback cleanly
    $mock.ReturnExtraCallbackField = $false
    $mock.ReturnNullCallback = $true
    $dirC = Join-Path $tmpRoot 'storeC'
    New-Item -ItemType Directory -Force -Path $dirC, (Join-Path $dirC 'covers'), (Join-Path $dirC 'subs') | Out-Null
    $storeC = New-IsoStore $dirC
    $storeC.Config.Cookies = '__puus=DEVICE_C_COOKIE'
    $itC = New-Object QuarkBoxNative.MediaItem
    $itC.Id = 'qk_sync_002'; $itC.Key = 'dune_part_two_2024'; $itC.Kind = 'movie'
    $itC.Title = '沙丘2'; $itC.Year = 2024; $itC.UpdatedAt = 1700000090000
    $storeC.Library.Add($itC)
    $quarkC = New-Object QuarkBoxNative.QuarkClient($storeC)
    $quarkC.ApiBaseOverride = $mock.BaseUrl
    Start-Sleep -Milliseconds 25
    $pushedC = [QuarkBoxNative.LibrarySyncService]::PushToQuarkCloudAsync($storeC, $quarkC, $false, $false, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    $secondRec = $mock.SyncFolderFiles[$mock.LatestSyncFid]
    $uploadedC = ''
    [void]$mock.UploadedFiles.TryGetValue($secondRec.ObjKey, [ref]$uploadedC)
    Assert-True ($pushedC -and -not $mock.SawOssCallbackHeader) 'OSS upload omits x-oss-callback header when callback is null'
    Assert-True ($secondRec.Name -match '^library_sync_v1_\d+\.json$' -and $mock.DeletedFids.Contains($firstRec.Fid) -and $mock.SyncFolderFiles.Count -eq 1) "Quark upload uses unique timestamped filename '$($secondRec.Name)' (no rename collision) & cleans old snapshot"
    Assert-True ($uploadedC.Contains('银翼杀手2049') -and $uploadedC.Contains('沙丘2')) 'PushToQuarkCloudAsync pull-merged remote Movie A before pushing Device C Movie B (zero overwrite)'

    # Bug #4 test: Importing progress into empty Windows AppStore persists historical timestamps intact
    $histJson = '{"schema":"quarkbox-sync-v1","scanRoots":[],"library":[],"progress":{"m_hist":{"lastFid":"f_hist","lastAt":1600000000000,"files":{"f_hist":{"time":123.0,"duration":5400.0,"at":1600000000000}}}}}'
    $dirHist = Join-Path $tmpRoot 'storeHist'
    New-Item -ItemType Directory -Force -Path $dirHist, (Join-Path $dirHist 'covers'), (Join-Path $dirHist 'subs') | Out-Null
    $storeHist = New-IsoStore $dirHist
    [void][QuarkBoxNative.LibrarySyncService]::ImportFromJson($storeHist, $histJson)
    $persistedProg = [System.IO.File]::ReadAllText((Join-Path $dirHist 'progress.json'), [System.Text.Encoding]::UTF8)
    Assert-True ($persistedProg.Contains('1600000000000') -and $storeHist.Progress['m_hist'].LastAt -eq 1600000000000) 'Windows ImportFromJson persists progress on empty library and preserves original LastAt timestamp'

    # Bidirectional conflict test: Device A updates unlocked item vs Device B manualLocked wins
    $itUnlocked = New-Object QuarkBoxNative.MediaItem
    $itUnlocked.Id = 'qk_sync_001'; $itUnlocked.Key = 'blade_runner_2049_2017'; $itUnlocked.Title = 'Old Auto Match'; $itUnlocked.ManualLocked = $false; $itUnlocked.UpdatedAt = 1999999999999
    $storeA3 = New-IsoStore (Join-Path $tmpRoot 'storeA3')
    $storeA3.Library.Add($itUnlocked)
    [void][QuarkBoxNative.LibrarySyncService]::ImportFromJson($storeA3, $uploadedJson)
    Assert-True ($storeA3.Library[0].ManualLocked -and $storeA3.Library[0].Title -eq '银翼杀手2049') 'Conflict resolution: ManualLocked entry wins over unlocked entry'

    # ==================== 5. LanSyncServer PIN Brute-Force Lockout ====================
    $lanSrv = New-Object QuarkBoxNative.LanSyncServer($storeA)
    $lanSrv.Start()
    $wrongUrl = "http://127.0.0.1:$($lanSrv.Port)/sync?pin=000000"
    $rightUrl = "http://127.0.0.1:$($lanSrv.Port)/sync?pin=$($lanSrv.Pin)"
    $got403Count = 0
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        try {
            $reqPin = [System.Net.HttpWebRequest]::Create($wrongUrl)
            $reqPin.Timeout = 3000
            [void]$reqPin.GetResponse()
        } catch [System.Net.WebException] {
            $httpResp = $_.Exception.Response -as [System.Net.HttpWebResponse]
            if ($httpResp -ne $null -and [int]$httpResp.StatusCode -eq 403) { $got403Count++ }
        }
    }
    $got429AfterLockout = $false
    try {
        $reqLocked = [System.Net.HttpWebRequest]::Create($rightUrl)
        $reqLocked.Timeout = 3000
        [void]$reqLocked.GetResponse()
    } catch [System.Net.WebException] {
        $httpResp = $_.Exception.Response -as [System.Net.HttpWebResponse]
        if ($httpResp -ne $null -and [int]$httpResp.StatusCode -eq 429) { $got429AfterLockout = $true }
    }
    Assert-True ($got403Count -eq 5 -and $got429AfterLockout) "LanSyncServer returned 5x HTTP 403 then locked out (HTTP 429 even on valid PIN)"
}
finally {
    if ($lanSrv -ne $null) { try { $lanSrv.Dispose() } catch { } }
    if ($mock -ne $null) { try { $mock.Dispose() } catch { } }
    Remove-Item -Recurse -Force $tmpRoot -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "SUMMARY: $passed passed, $failed failed"
if ($failed -gt 0) { exit 1 } else { exit 0 }
