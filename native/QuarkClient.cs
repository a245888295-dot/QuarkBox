using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public class QuarkAuthException : Exception
    {
        public QuarkAuthException(string message) : base(message) { }
    }

    public class QrSessionInfo
    {
        public string Token = "";
        public string QrUrl = "";
        public long ExpiresAt;
    }

    public class QrPollResult
    {
        public string Status = "waiting"; // waiting | success | expired | failed
        public string Message = "";
    }

    public class QuarkClient
    {
        public const string WEB_UA =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        public const string PC_CLIENT_UA =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) quark-cloud-drive/3.12.1 Chrome/112.0.5615.165 Electron/24.1.3.8 Safari/537.36 Channel/pckk_other_ch";
        private const string PC_API = "https://drive-pc.quark.cn/1/clouddrive";
        private const string PAN_API = "https://pan.quark.cn";
        public const string SYNC_FOLDER_NAME = "QuarkBox同步";
        public const string SYNC_FILE_NAME = "library_sync_v1.json";

        public string ApiBaseOverride = "";
        private string EffectivePcApi()
        {
            return !string.IsNullOrEmpty(ApiBaseOverride) ? ApiBaseOverride.TrimEnd('/') : PC_API;
        }

        private readonly AppStore _store;
        private readonly HttpClient _http;
        private readonly HttpClient _noRedirectHttp;
        private readonly JavaScriptSerializer _json;
        private readonly Dictionary<string, PlayStreamInfo> _streamCache = new Dictionary<string, PlayStreamInfo>();
        private readonly Dictionary<string, Tuple<string, long>> _dlCache = new Dictionary<string, Tuple<string, long>>();
        private readonly object _cacheLock = new object();

        public string Cookie { get; private set; }

        public QuarkClient(AppStore store)
        {
            _store = store;
            _json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
                AllowAutoRedirect = true
            };
            _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };

            var noRedir = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
                AllowAutoRedirect = false
            };
            _noRedirectHttp = new HttpClient(noRedir) { Timeout = TimeSpan.FromSeconds(20) };

            Cookie = _store.Config.Cookies ?? "";
        }

        public bool HasCookie()
        {
            return !string.IsNullOrEmpty(Cookie) && (Cookie.Contains("__puus=") || Cookie.Contains("__pus="));
        }

        public void SetCookie(string cookie, bool persist = true)
        {
            Cookie = (cookie ?? "").Trim();
            lock (_cacheLock)
            {
                _streamCache.Clear();
                _dlCache.Clear();
            }
            if (persist)
            {
                _store.Config.Cookies = Cookie;
                _store.SaveConfig();
            }
        }

        public void ClearAuth()
        {
            SetCookie("", true);
            _store.Config.User = null;
            _store.Config.Member = null;
            _store.SaveConfig();
        }

        private static string UnescapeHtml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
                 .Replace("&quot;", "\"").Replace("&#39;", "'");
            return Regex.Replace(s, @"&#(\d+);", delegate(Match m)
            {
                int cp;
                if (int.TryParse(m.Groups[1].Value, out cp))
                {
                    try { return char.ConvertFromUtf32(cp); } catch { }
                }
                return m.Value;
            });
        }

        private static Dictionary<string, string> ParseCookieMap(string cookie)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(cookie)) return map;
            foreach (var part in cookie.Split(';'))
            {
                int idx = part.IndexOf('=');
                if (idx <= 0) continue;
                string k = part.Substring(0, idx).Trim();
                string v = part.Substring(idx + 1).Trim();
                if (k.Length > 0) map[k] = v;
            }
            return map;
        }

        private static string StringifyCookieMap(Dictionary<string, string> map)
        {
            var parts = new List<string>();
            foreach (var kv in map) parts.Add(kv.Key + "=" + kv.Value);
            return string.Join("; ", parts.ToArray());
        }

        private void CaptureSetCookies(HttpResponseMessage res)
        {
            IEnumerable<string> vals;
            if (!res.Headers.TryGetValues("Set-Cookie", out vals)) return;
            var map = ParseCookieMap(Cookie);
            bool changed = false;
            foreach (var raw in vals)
            {
                string first = raw.Split(';')[0];
                int idx = first.IndexOf('=');
                if (idx <= 0) continue;
                string k = first.Substring(0, idx).Trim();
                string v = first.Substring(idx + 1).Trim();
                if (k.Length == 0 || v.Length == 0 || v == "deleted") continue;
                string old;
                if (!map.TryGetValue(k, out old) || old != v)
                {
                    map[k] = v;
                    changed = true;
                }
            }
            if (changed)
            {
                Cookie = StringifyCookieMap(map);
                _store.Config.Cookies = Cookie;
                try { _store.SaveConfig(); } catch { }
            }
        }

        private async Task<Dictionary<string, object>> RequestJsonAsync(
            string url,
            HttpMethod method,
            Dictionary<string, string> query = null,
            object bodyObj = null,
            CancellationToken ct = default(CancellationToken),
            string userAgentOverride = null)
        {
            var q = new Dictionary<string, string>
            {
                { "pr", "ucpro" },
                { "fr", "pc" },
                { "uc_param_str", "" }
            };
            if (query != null)
            {
                foreach (var kv in query) q[kv.Key] = kv.Value;
            }
            var qs = new List<string>();
            foreach (var kv in q) qs.Add(Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value ?? ""));
            string fullUrl = url + (url.Contains("?") ? "&" : "?") + string.Join("&", qs.ToArray());

            using (var req = new HttpRequestMessage(method, fullUrl))
            {
                req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                req.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                req.Headers.TryAddWithoutValidation("Origin", "https://pan.quark.cn");
                req.Headers.TryAddWithoutValidation("User-Agent", string.IsNullOrEmpty(userAgentOverride) ? WEB_UA : userAgentOverride);
                if (!string.IsNullOrEmpty(Cookie))
                    req.Headers.TryAddWithoutValidation("Cookie", Cookie);

                if (bodyObj != null)
                {
                    string jsonBody = _json.Serialize(bodyObj);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                }

                HttpResponseMessage res;
                try
                {
                    res = await _http.SendAsync(req, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new Exception("网络请求失败：" + ex.Message, ex);
                }

                using (res)
                {
                    CaptureSetCookies(res);
                    string text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    Dictionary<string, object> json = null;
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(text))
                            json = _json.DeserializeObject(text) as Dictionary<string, object>;
                    }
                    catch
                    {
                        throw new Exception("夸克接口返回异常（HTTP " + (int)res.StatusCode + "）");
                    }
                    if (json == null) json = new Dictionary<string, object>();

                    int code = JsonHelper.Int(json, "code", 0);
                    if ((int)res.StatusCode == 401 || code == 31001 || code == 20002 || code == 31023)
                    {
                        throw new QuarkAuthException(UnescapeHtml(JsonHelper.Str(json, "message", JsonHelper.Str(json, "msg", "登录已失效，请重新扫码登录"))));
                    }

                    bool hasCode = json.ContainsKey("code") && json["code"] != null && json["code"].ToString() != "";
                    bool successFalse = json.ContainsKey("success") && json["success"] is bool && !(bool)json["success"];
                    if ((int)res.StatusCode >= 400 || successFalse || (hasCode && code != 0))
                    {
                        string msg = UnescapeHtml(JsonHelper.Str(json, "message", JsonHelper.Str(json, "msg", "接口错误 " + code)));
                        throw new Exception(msg);
                    }
                    return json;
                }
            }
        }

        public async Task<QuarkUser> GetAccountInfoAsync(CancellationToken ct = default(CancellationToken))
        {
            var json = await RequestJsonAsync(PAN_API + "/account/info", HttpMethod.Get,
                new Dictionary<string, string> { { "fr", "pc" }, { "platform", "pc" } }, null, ct).ConfigureAwait(false);
            var data = JsonHelper.Dict(json, "data");
            if (data == null || data.Count == 0)
                throw new QuarkAuthException("登录状态无效，请重新扫码登录");

            string avatar = JsonHelper.Str(data, "avatar",
                JsonHelper.Str(data, "avatar_url",
                JsonHelper.Str(data, "avatarUri",
                JsonHelper.Str(data, "head_image"))));
            return new QuarkUser
            {
                Nickname = JsonHelper.Str(data, "nickname", JsonHelper.Str(data, "nick_name", "夸克用户")),
                Avatar = avatar,
                Mobile = JsonHelper.Str(data, "mobile", JsonHelper.Str(data, "phone")),
                MemberType = JsonHelper.Str(data, "member_type")
            };
        }

        public async Task<QuarkMember> GetMemberInfoAsync(CancellationToken ct = default(CancellationToken))
        {
            try
            {
                var json = await RequestJsonAsync(PAN_API + "/1/clouddrive/member", HttpMethod.Get, null, null, ct).ConfigureAwait(false);
                var data = JsonHelper.Dict(json, "data");
                if (data == null) return null;
                return new QuarkMember
                {
                    MemberType = JsonHelper.Str(data, "member_type"),
                    TotalCapacity = JsonHelper.Long(data, "total_capacity"),
                    UseCapacity = JsonHelper.Long(data, "use_capacity")
                };
            }
            catch
            {
                return null;
            }
        }

        public async Task<Tuple<QuarkUser, QuarkMember>> ValidateAndSaveAsync(CancellationToken ct = default(CancellationToken))
        {
            var user = await GetAccountInfoAsync(ct).ConfigureAwait(false);
            var member = await GetMemberInfoAsync(ct).ConfigureAwait(false);
            _store.Config.User = user;
            _store.Config.Member = member;
            _store.Config.Cookies = Cookie;
            _store.SaveConfig();
            return Tuple.Create(user, member);
        }

        public async Task<List<QuarkFileEntry>> ListDirAsync(string fid, CancellationToken ct = default(CancellationToken))
        {
            var outList = new List<QuarkFileEntry>();
            int page = 1;
            const int size = 100;
            while (page <= 200)
            {
                ct.ThrowIfCancellationRequested();
                var q = new Dictionary<string, string>
                {
                    { "pdir_fid", string.IsNullOrEmpty(fid) ? "0" : fid },
                    { "_page", page.ToString() },
                    { "_size", size.ToString() },
                    { "_fetch_total", "1" },
                    { "_fetch_sub_dirs", "0" },
                    { "_sort", "file_type:asc,file_name:asc" },
                    { "fetch_all_file", "1" },
                    { "fetch_risk_file_name", "1" }
                };
                var json = await RequestJsonAsync(EffectivePcApi() + "/file/sort", HttpMethod.Get, q, null, ct).ConfigureAwait(false);
                var data = JsonHelper.Dict(json, "data");
                var meta = JsonHelper.Dict(json, "metadata");
                var list = JsonHelper.List(data, "list");
                int total = JsonHelper.Int(meta, "_total", list.Count);

                foreach (var obj in list)
                {
                    var f = obj as Dictionary<string, object>;
                    if (f == null) continue;
                    bool isFile = JsonHelper.Bool(f, "file", false);
                    outList.Add(new QuarkFileEntry
                    {
                        Fid = JsonHelper.Str(f, "fid"),
                        Name = UnescapeHtml(JsonHelper.Str(f, "file_name")),
                        Size = JsonHelper.Long(f, "size"),
                        IsDir = !isFile,
                        Category = JsonHelper.Int(f, "category"),
                        UpdatedAt = JsonHelper.Long(f, "updated_at", JsonHelper.Long(f, "l_updated_at"))
                    });
                }
                if (outList.Count >= total || list.Count == 0) break;
                page++;
            }
            return outList;
        }

        public async Task<PlayStreamInfo> GetTranscodeStreamAsync(
            string fid,
            string prefer = "auto",
            bool forceRefresh = false,
            CancellationToken ct = default(CancellationToken))
        {
            string key = fid + ":" + (prefer ?? "auto") + ":" + (_store.Config.PreferOriginalStream ? "raw" : "hls");
            lock (_cacheLock)
            {
                PlayStreamInfo cached;
                if (!forceRefresh && _streamCache.TryGetValue(key, out cached) && cached.ExpiresAt > JsonHelper.NowMs())
                    return cached;
            }

            var body = new Dictionary<string, object>
            {
                { "fid", fid },
                { "resolutions", "low,normal,high,super,2k,4k" },
                { "supports", "fmp4,m3u8" }
            };
            var json = await RequestJsonAsync(PC_API + "/file/v2/play", HttpMethod.Post, null, body, ct).ConfigureAwait(false);
            var data = JsonHelper.Dict(json, "data");
            var vlist = JsonHelper.List(data, "video_list");
            var videos = new List<VideoVariant>();

            foreach (var obj in vlist)
            {
                var v = obj as Dictionary<string, object>;
                if (v == null) continue;
                var vi = JsonHelper.Dict(v, "video_info");
                if (vi == null) continue;
                string u = JsonHelper.Str(vi, "url");
                if (string.IsNullOrEmpty(u)) continue;
                var audio = JsonHelper.Dict(vi, "audio");
                videos.Add(new VideoVariant
                {
                    Resolution = JsonHelper.Str(v, "resolution", JsonHelper.Str(vi, "resolution")),
                    Url = u,
                    Width = JsonHelper.Int(vi, "width"),
                    Height = JsonHelper.Int(vi, "height"),
                    Duration = JsonHelper.Double(vi, "duration"),
                    Size = JsonHelper.Long(vi, "size"),
                    Format = JsonHelper.Str(vi, "format"),
                    Codec = JsonHelper.Str(vi, "codec"),
                    AudioCodec = JsonHelper.Str(audio, "codec"),
                    Bitrate = JsonHelper.Long(vi, "bitrate")
                });
            }

            // Also fetch original direct link ("原画直链") using Quark PC Client UA (required for large video files > web size limit)
            try
            {
                string rawUrl = await GetDownloadUrlAsync(fid, forceRefresh, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(rawUrl))
                {
                    videos.Add(new VideoVariant
                    {
                        Resolution = "raw",
                        Url = rawUrl,
                        Format = "direct",
                        UserAgent = PC_CLIENT_UA,
                        Referer = "https://pan.quark.cn/"
                    });
                }
            }
            catch (Exception ex)
            {
                _store.Log("Quark raw direct URL unavailable: " + ex.Message);
            }

            if (videos.Count == 0) return null;

            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "raw", 7 }, { "4k", 6 }, { "2k", 5 }, { "super", 4 }, { "high", 3 }, { "normal", 2 }, { "low", 1 }
            };
            videos.Sort(delegate(VideoVariant a, VideoVariant b)
            {
                int ra, rb;
                rank.TryGetValue(a.Resolution ?? "", out ra);
                rank.TryGetValue(b.Resolution ?? "", out rb);
                return rb.CompareTo(ra);
            });

            VideoVariant picked = null;
            if (string.IsNullOrEmpty(prefer) || prefer == "auto")
            {
                if (_store.Config.PreferOriginalStream)
                {
                    picked = videos.Find(delegate(VideoVariant x) { return x.Resolution == "raw"; });
                }
                if (picked == null)
                {
                    picked = videos.Find(delegate(VideoVariant x) { return x.Resolution == "4k"; })
                          ?? videos.Find(delegate(VideoVariant x) { return x.Resolution == "2k"; })
                          ?? videos.Find(delegate(VideoVariant x) { return x.Resolution == "super"; })
                          ?? videos.Find(delegate(VideoVariant x) { return x.Resolution != "raw"; })
                          ?? videos[0];
                }
            }
            else
            {
                picked = videos.Find(delegate(VideoVariant x) { return string.Equals(x.Resolution, prefer, StringComparison.OrdinalIgnoreCase); })
                      ?? videos[0];
            }

            var result = new PlayStreamInfo
            {
                Fid = fid,
                Selected = picked,
                All = videos,
                DefaultResolution = JsonHelper.Str(data, "default_resolution"),
                ExpiresAt = JsonHelper.NowMs() + 7 * 60 * 1000
            };

            lock (_cacheLock)
            {
                _streamCache[key] = result;
            }
            return result;
        }

        public async Task<string> GetDownloadUrlAsync(string fid, bool force = false, CancellationToken ct = default(CancellationToken))
        {
            lock (_cacheLock)
            {
                Tuple<string, long> cached;
                if (!force && _dlCache.TryGetValue(fid, out cached) && cached.Item2 > JsonHelper.NowMs())
                    return cached.Item1;
            }
            var body = new Dictionary<string, object> { { "fids", new[] { fid } } };
            // Quark rejects /file/download for large movies with code 23018 ("download file size limit") unless PC Client UA is used!
            var json = await RequestJsonAsync(EffectivePcApi() + "/file/download", HttpMethod.Post, null, body, ct, PC_CLIENT_UA).ConfigureAwait(false);
            var list = JsonHelper.List(json, "data");
            string url = list.Count > 0 ? JsonHelper.Str(list[0] as Dictionary<string, object>, "download_url") : "";
            if (string.IsNullOrEmpty(url)) throw new Exception("无法获取文件下载地址");
            lock (_cacheLock)
            {
                _dlCache[fid] = Tuple.Create(url, JsonHelper.NowMs() + 10 * 60 * 1000);
            }
            return url;
        }

        public async Task<string> DownloadSubtitleToLocalAsync(SubtitleTrack sub, CancellationToken ct = default(CancellationToken))
        {
            if (sub == null || string.IsNullOrEmpty(sub.Fid)) return null;
            string cached = _store.GetCachedSubtitlePath(sub.Fid, sub.Name);
            if (!string.IsNullOrEmpty(cached))
            {
                sub.LocalPath = cached;
                return cached;
            }
            string url = await GetDownloadUrlAsync(sub.Fid, false, ct).ConfigureAwait(false);
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", PC_CLIENT_UA);
                req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                req.Headers.TryAddWithoutValidation("Cookie", Cookie);
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode)
                        throw new Exception("字幕下载失败（HTTP " + (int)res.StatusCode + "）");
                    byte[] bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string saved = _store.SaveSubtitleUtf8(sub.Fid, sub.Name, bytes);
                    sub.LocalPath = saved;
                    return saved;
                }
            }
        }

        /* ==================== Cloud Sync Folder & File Transfer ==================== */

        private static string ComputeHexMd5(byte[] data)
        {
            using (var md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static string ComputeHexSha1(byte[] data)
        {
            using (var sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static string ComputeBase64Md5(byte[] data)
        {
            using (var md5 = MD5.Create())
            {
                return Convert.ToBase64String(md5.ComputeHash(data));
            }
        }

        private static string BuildOssTargetUrl(string uploadUrl, string bucket, string objKey)
        {
            string u = (uploadUrl ?? "").Trim().TrimEnd('/');
            string key = (objKey ?? "").TrimStart('/');
            if (u.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                u.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
            {
                return u + "/" + key;
            }
            string host = u;
            if (host.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) host = host.Substring(8);
            else if (host.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) host = host.Substring(7);
            host = host.TrimStart('/');
            return "https://" + bucket + "." + host + "/" + key;
        }

        public async Task<string> EnsureSyncFolderAsync(CancellationToken ct = default(CancellationToken))
        {
            var rootEntries = await ListDirAsync("0", ct).ConfigureAwait(false);
            foreach (var e in rootEntries)
            {
                if (e.IsDir && string.Equals(e.Name, SYNC_FOLDER_NAME, StringComparison.OrdinalIgnoreCase))
                    return e.Fid;
            }

            var body = new Dictionary<string, object>
            {
                { "pdir_fid", "0" },
                { "file_name", SYNC_FOLDER_NAME },
                { "dir_path", "" },
                { "dir_init_lock", false }
            };
            var mkJson = await RequestJsonAsync(EffectivePcApi() + "/file", HttpMethod.Post, null, body, ct).ConfigureAwait(false);
            var mkData = JsonHelper.Dict(mkJson, "data");
            string createdFid = JsonHelper.Str(mkData, "fid");
            if (!string.IsNullOrEmpty(createdFid)) return createdFid;

            await Task.Delay(600, ct).ConfigureAwait(false);
            rootEntries = await ListDirAsync("0", ct).ConfigureAwait(false);
            foreach (var e in rootEntries)
            {
                if (e.IsDir && string.Equals(e.Name, SYNC_FOLDER_NAME, StringComparison.OrdinalIgnoreCase))
                    return e.Fid;
            }
            throw new Exception("无法创建夸克云端同步目录");
        }

        public async Task<string> UploadSmallFileAsync(
            string pdirFid,
            string fileName,
            byte[] data,
            string contentType = "application/json",
            CancellationToken ct = default(CancellationToken))
        {
            byte[] payload = data ?? new byte[0];
            string mime = string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType;
            string md5Hex = ComputeHexMd5(payload);
            string sha1Hex = ComputeHexSha1(payload);
            long nowMs = JsonHelper.NowMs();

            var preBody = new Dictionary<string, object>
            {
                { "ccp_hash_update", true },
                { "dir_name", "" },
                { "file_name", fileName },
                { "format_type", mime },
                { "l_created_at", nowMs },
                { "l_updated_at", nowMs },
                { "pdir_fid", string.IsNullOrEmpty(pdirFid) ? "0" : pdirFid },
                { "size", payload.Length }
            };
            var preJson = await RequestJsonAsync(EffectivePcApi() + "/file/upload/pre", HttpMethod.Post, null, preBody, ct).ConfigureAwait(false);
            var preData = JsonHelper.Dict(preJson, "data");
            if (preData == null) throw new Exception("预上传响应为空");

            string taskId = JsonHelper.Str(preData, "task_id");
            string fid = JsonHelper.Str(preData, "fid");
            if (JsonHelper.Bool(preData, "finish", false)) return fid;

            var hashBody = new Dictionary<string, object>
            {
                { "md5", md5Hex },
                { "sha1", sha1Hex },
                { "task_id", taskId }
            };
            var hashJson = await RequestJsonAsync(EffectivePcApi() + "/file/update/hash", HttpMethod.Post, null, hashBody, ct).ConfigureAwait(false);
            var hashData = JsonHelper.Dict(hashJson, "data");
            if (JsonHelper.Bool(hashData, "finish", false))
            {
                string hf = JsonHelper.Str(hashData, "fid");
                return string.IsNullOrEmpty(hf) ? fid : hf;
            }

            string uploadId = JsonHelper.Str(preData, "upload_id");
            string objKey = JsonHelper.Str(preData, "obj_key");
            string cleanObjKey = (objKey ?? "").TrimStart('/');
            string uploadUrl = JsonHelper.Str(preData, "upload_url");
            string bucket = JsonHelper.Str(preData, "bucket");
            string authInfo = JsonHelper.Str(preData, "auth_info");
            var cbDict = JsonHelper.Dict(preData, "callback");
            string ossUrl = BuildOssTargetUrl(uploadUrl, bucket, cleanObjKey);
            const string ossUa = "aliyun-sdk-js/6.6.1 Chrome 98.0.4758.80 on Windows 10 64-bit";

            string putTime = DateTime.UtcNow.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture);
            string putMeta = "PUT\n\n" + mime + "\n" + putTime + "\nx-oss-date:" + putTime +
                "\nx-oss-user-agent:" + ossUa + "\n/" + bucket + "/" + cleanObjKey + "?partNumber=1&uploadId=" + uploadId;
            var putAuthJson = await RequestJsonAsync(EffectivePcApi() + "/file/upload/auth", HttpMethod.Post, null,
                new Dictionary<string, object> { { "auth_info", authInfo }, { "auth_meta", putMeta }, { "task_id", taskId } }, ct).ConfigureAwait(false);
            string putAuthKey = JsonHelper.Str(JsonHelper.Dict(putAuthJson, "data"), "auth_key");

            string etag = "";
            using (var putReq = new HttpRequestMessage(HttpMethod.Put, ossUrl + "?partNumber=1&uploadId=" + Uri.EscapeDataString(uploadId)))
            {
                putReq.Headers.TryAddWithoutValidation("Authorization", putAuthKey);
                putReq.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                putReq.Headers.TryAddWithoutValidation("x-oss-date", putTime);
                putReq.Headers.TryAddWithoutValidation("x-oss-user-agent", ossUa);
                putReq.Content = new ByteArrayContent(payload);
                putReq.Content.Headers.TryAddWithoutValidation("Content-Type", mime);
                using (var putRes = await _http.SendAsync(putReq, ct).ConfigureAwait(false))
                {
                    if (!putRes.IsSuccessStatusCode)
                        throw new Exception("云端分片上传失败（HTTP " + (int)putRes.StatusCode + "）");
                    if (putRes.Headers.ETag != null && !string.IsNullOrEmpty(putRes.Headers.ETag.Tag))
                        etag = putRes.Headers.ETag.Tag;
                    else
                    {
                        IEnumerable<string> vals;
                        if (putRes.Headers.TryGetValues("ETag", out vals))
                        {
                            foreach (var v in vals) { etag = v; break; }
                        }
                    }
                }
            }

            string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CompleteMultipartUpload>\n<Part>\n<PartNumber>1</PartNumber>\n<ETag>" +
                etag + "</ETag>\n</Part>\n</CompleteMultipartUpload>";
            byte[] xmlBytes = Encoding.UTF8.GetBytes(xml);
            string contentMd5 = ComputeBase64Md5(xmlBytes);
            string cbB64 = "";
            if (cbDict != null && !string.IsNullOrEmpty(JsonHelper.Str(cbDict, "callbackUrl")))
            {
                string cbJson = _json.Serialize(cbDict).Replace("\\/", "/");
                cbB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(cbJson));
            }

            string postTime = DateTime.UtcNow.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture);
            var metaSb = new StringBuilder();
            metaSb.Append("POST\n").Append(contentMd5).Append("\napplication/xml\n").Append(postTime).Append('\n');
            if (!string.IsNullOrEmpty(cbB64))
                metaSb.Append("x-oss-callback:").Append(cbB64).Append('\n');
            metaSb.Append("x-oss-date:").Append(postTime)
                .Append("\nx-oss-user-agent:").Append(ossUa)
                .Append("\n/").Append(bucket).Append('/').Append(cleanObjKey).Append("?uploadId=").Append(uploadId);
            string postMeta = metaSb.ToString();
            var postAuthJson = await RequestJsonAsync(EffectivePcApi() + "/file/upload/auth", HttpMethod.Post, null,
                new Dictionary<string, object> { { "auth_info", authInfo }, { "auth_meta", postMeta }, { "task_id", taskId } }, ct).ConfigureAwait(false);
            string postAuthKey = JsonHelper.Str(JsonHelper.Dict(postAuthJson, "data"), "auth_key");

            using (var postReq = new HttpRequestMessage(HttpMethod.Post, ossUrl + "?uploadId=" + Uri.EscapeDataString(uploadId)))
            {
                postReq.Headers.TryAddWithoutValidation("Authorization", postAuthKey);
                postReq.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                if (!string.IsNullOrEmpty(cbB64))
                    postReq.Headers.TryAddWithoutValidation("x-oss-callback", cbB64);
                postReq.Headers.TryAddWithoutValidation("x-oss-date", postTime);
                postReq.Headers.TryAddWithoutValidation("x-oss-user-agent", ossUa);
                postReq.Content = new ByteArrayContent(xmlBytes);
                postReq.Content.Headers.TryAddWithoutValidation("Content-Type", "application/xml");
                postReq.Content.Headers.TryAddWithoutValidation("Content-MD5", contentMd5);
                using (var postRes = await _http.SendAsync(postReq, ct).ConfigureAwait(false))
                {
                    if (!postRes.IsSuccessStatusCode)
                        throw new Exception("云端合并分片失败（HTTP " + (int)postRes.StatusCode + "）");
                }
            }

            await RequestJsonAsync(EffectivePcApi() + "/file/upload/finish", HttpMethod.Post, null,
                new Dictionary<string, object> { { "obj_key", objKey }, { "task_id", taskId } }, ct).ConfigureAwait(false);
            return fid;
        }

        public async Task DeleteFilesAsync(List<string> fids, CancellationToken ct = default(CancellationToken))
        {
            if (fids == null || fids.Count == 0) return;
            var body = new Dictionary<string, object>
            {
                { "action_type", 1 },
                { "exclude_fids", new string[0] },
                { "filelist", fids.ToArray() }
            };
            await RequestJsonAsync(EffectivePcApi() + "/file/delete", HttpMethod.Post, null, body, ct).ConfigureAwait(false);
        }

        private static bool IsSyncSnapshotFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith("library_sync_v1", StringComparison.OrdinalIgnoreCase) &&
                   name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<string> UploadSyncSnapshotAsync(string jsonText, CancellationToken ct = default(CancellationToken))
        {
            string folderFid = await EnsureSyncFolderAsync(ct).ConfigureAwait(false);
            var existing = await ListDirAsync(folderFid, ct).ConfigureAwait(false);
            var oldFids = new List<string>();
            foreach (var e in existing)
            {
                if (!e.IsDir && IsSyncSnapshotFileName(e.Name) && !string.IsNullOrEmpty(e.Fid))
                    oldFids.Add(e.Fid);
            }

            byte[] data = Encoding.UTF8.GetBytes(jsonText ?? "{}");
            string fileName = "library_sync_v1_" + JsonHelper.NowMs() + ".json";
            string newFid = await UploadSmallFileAsync(folderFid, fileName, data, "application/json", ct).ConfigureAwait(false);

            var toDelete = new List<string>();
            foreach (var of in oldFids)
            {
                if (!string.Equals(of, newFid, StringComparison.Ordinal))
                    toDelete.Add(of);
            }
            if (toDelete.Count > 0)
            {
                try { await DeleteFilesAsync(toDelete, ct).ConfigureAwait(false); } catch { }
            }
            return newFid;
        }

        public async Task<string> DownloadSyncSnapshotAsync(CancellationToken ct = default(CancellationToken))
        {
            var rootEntries = await ListDirAsync("0", ct).ConfigureAwait(false);
            string folderFid = "";
            foreach (var e in rootEntries)
            {
                if (e.IsDir && string.Equals(e.Name, SYNC_FOLDER_NAME, StringComparison.OrdinalIgnoreCase))
                {
                    folderFid = e.Fid;
                    break;
                }
            }
            if (string.IsNullOrEmpty(folderFid)) return null;

            var files = await ListDirAsync(folderFid, ct).ConfigureAwait(false);
            QuarkFileEntry newest = null;
            foreach (var f in files)
            {
                if (!f.IsDir && IsSyncSnapshotFileName(f.Name) && !string.IsNullOrEmpty(f.Fid))
                {
                    if (newest == null || f.UpdatedAt > newest.UpdatedAt ||
                        (f.UpdatedAt == newest.UpdatedAt && string.Compare(f.Name, newest.Name, StringComparison.OrdinalIgnoreCase) > 0))
                    {
                        newest = f;
                    }
                }
            }
            if (newest == null || string.IsNullOrEmpty(newest.Fid)) return null;

            string dlUrl = await GetDownloadUrlAsync(newest.Fid, true, ct).ConfigureAwait(false);
            using (var req = new HttpRequestMessage(HttpMethod.Get, dlUrl))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", PC_CLIENT_UA);
                req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                if (!string.IsNullOrEmpty(Cookie)) req.Headers.TryAddWithoutValidation("Cookie", Cookie);
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode)
                        throw new Exception("下载云端同步文件失败（HTTP " + (int)res.StatusCode + "）");
                    byte[] bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    return Encoding.UTF8.GetString(bytes);
                }
            }
        }

        /* ==================== QR Code Login ==================== */

        public async Task<QrSessionInfo> StartQrLoginAsync(CancellationToken ct = default(CancellationToken))
        {
            string reqId = Guid.NewGuid().ToString();
            string url = "https://uop.quark.cn/cas/ajax/getTokenForQrcodeLogin?client_id=532&v=1.2&request_id=" + Uri.EscapeDataString(reqId);
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", WEB_UA);
                req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                req.Headers.TryAddWithoutValidation("Origin", "https://pan.quark.cn");
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var json = _json.DeserializeObject(txt) as Dictionary<string, object>;
                    int status = JsonHelper.Int(json, "status");
                    if (status != 2000000)
                        throw new Exception(JsonHelper.Str(json, "message", "获取二维码失败"));
                    var data = JsonHelper.Dict(json, "data");
                    var members = JsonHelper.Dict(data, "members");
                    string token = JsonHelper.Str(members, "token");
                    if (string.IsNullOrEmpty(token)) throw new Exception("响应中缺少二维码 token");
                    string qrUrl = "https://su.quark.cn/4_eMHBJ?token=" + Uri.EscapeDataString(token) +
                        "&client_id=532&ssb=weblogin&uc_param_str=&uc_biz_str=" +
                        Uri.EscapeDataString("S:custom|OPT:SAREA@0|OPT:IMMERSIVE@1|OPT:BACK_BTN_STYLE@0");
                    return new QrSessionInfo
                    {
                        Token = token,
                        QrUrl = qrUrl,
                        ExpiresAt = JsonHelper.NowMs() + 5 * 60 * 1000
                    };
                }
            }
        }

        public async Task<QrPollResult> PollQrLoginAsync(string token, CancellationToken ct = default(CancellationToken))
        {
            string reqId = Guid.NewGuid().ToString();
            string url = "https://uop.quark.cn/cas/ajax/getServiceTicketByQrcodeToken?client_id=532&v=1.2&token=" +
                Uri.EscapeDataString(token) + "&request_id=" + Uri.EscapeDataString(reqId);
            Dictionary<string, object> json;
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", WEB_UA);
                    req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                    using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        json = _json.DeserializeObject(txt) as Dictionary<string, object>;
                    }
                }
            }
            catch
            {
                return new QrPollResult { Status = "waiting", Message = "等待扫码…" };
            }

            int status = JsonHelper.Int(json, "status");
            var members = JsonHelper.Dict(JsonHelper.Dict(json, "data"), "members");
            string ticket = JsonHelper.Str(members, "service_ticket");

            if (status == 2000000 && !string.IsNullOrEmpty(ticket))
            {
                string cookie = await ExchangeTicketAsync(ticket, ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(cookie) || (!cookie.Contains("__puus=") && !cookie.Contains("__pus=")))
                {
                    return new QrPollResult { Status = "failed", Message = "获取登录凭据失败，请重试或使用 Cookie 登录" };
                }
                SetCookie(cookie, true);
                try
                {
                    await ValidateAndSaveAsync(ct).ConfigureAwait(false);
                    return new QrPollResult { Status = "success", Message = "登录成功" };
                }
                catch (Exception ex)
                {
                    return new QrPollResult { Status = "failed", Message = "校验失败：" + ex.Message };
                }
            }

            if (status == 50004001)
                return new QrPollResult { Status = "waiting", Message = "等待扫码确认…" };
            if (status == 50004002 || status == 50004003 || status == 50004004)
                return new QrPollResult { Status = "expired", Message = "二维码已失效，请刷新" };

            return new QrPollResult { Status = "waiting", Message = JsonHelper.Str(json, "message", "等待扫码…") };
        }

        private async Task<string> ExchangeTicketAsync(string ticket, CancellationToken ct)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            string url = "https://pan.quark.cn/account/info?st=" + Uri.EscapeDataString(ticket) + "&lw=scan";

            for (int i = 0; i < 6; i++)
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", WEB_UA);
                    req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
                    string c = StringifyCookieMap(map);
                    if (c.Length > 0) req.Headers.TryAddWithoutValidation("Cookie", c);

                    using (var res = await _noRedirectHttp.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        IEnumerable<string> sc;
                        if (res.Headers.TryGetValues("Set-Cookie", out sc))
                        {
                            foreach (var raw in sc)
                            {
                                string first = raw.Split(';')[0];
                                int idx = first.IndexOf('=');
                                if (idx <= 0) continue;
                                string k = first.Substring(0, idx).Trim();
                                string v = first.Substring(idx + 1).Trim();
                                if (k.Length > 0 && v.Length > 0 && v != "deleted") map[k] = v;
                            }
                        }
                        int code = (int)res.StatusCode;
                        if (code >= 300 && code < 400 && res.Headers.Location != null)
                        {
                            url = new Uri(new Uri(url), res.Headers.Location).ToString();
                            continue;
                        }
                        break;
                    }
                }
            }

            string result = StringifyCookieMap(map);
            if (!result.Contains("__puus=") && !result.Contains("__pus="))
            {
                try
                {
                    using (var req = new HttpRequestMessage(HttpMethod.Get, "https://pan.quark.cn/"))
                    {
                        req.Headers.TryAddWithoutValidation("User-Agent", WEB_UA);
                        if (result.Length > 0) req.Headers.TryAddWithoutValidation("Cookie", result);
                        using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            IEnumerable<string> sc;
                            if (res.Headers.TryGetValues("Set-Cookie", out sc))
                            {
                                foreach (var raw in sc)
                                {
                                    string first = raw.Split(';')[0];
                                    int idx = first.IndexOf('=');
                                    if (idx <= 0) continue;
                                    string k = first.Substring(0, idx).Trim();
                                    string v = first.Substring(idx + 1).Trim();
                                    if (k.Length > 0 && v.Length > 0 && v != "deleted") map[k] = v;
                                }
                            }
                        }
                    }
                    result = StringifyCookieMap(map);
                }
                catch { }
            }
            return result;
        }
    }
}
