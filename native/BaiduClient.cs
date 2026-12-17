using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public class BaiduAuthException : Exception
    {
        public BaiduAuthException(string message) : base(message) { }
    }

    public class QrBaiduSessionInfo
    {
        public string Sign = "";
        public string Gid = "";
        public string QrImageUrl = "";
        public string QrUrl = "";
        public long ExpiresAt;
    }

    /// <summary>
    /// Native Baidu Netdisk (pan.baidu.com) client: QR login, Cookie auth, directory scan,
    /// original direct link (302 resolve) + cloud M3U8 multi-resolution streaming.
    /// </summary>
    public class BaiduClient
    {
        public const string UA_WEB =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        public const string UA_BAIDU_DOWNLOAD = "netdisk;P2SP;3.0.0.8";
        public const string REFERER_BAIDU = "https://pan.baidu.com/disk/home";
        public const string ORIGIN_BAIDU = "https://pan.baidu.com";

        private const string PAN_API = "https://pan.baidu.com";
        private const string PASSPORT = "https://passport.baidu.com";

        private readonly AppStore _store;
        private readonly HttpClient _http;
        private readonly HttpClient _noRedirectHttp;
        private readonly JavaScriptSerializer _json;
        private readonly object _cacheLock = new object();
        private readonly Dictionary<string, PlayStreamInfo> _streamCache = new Dictionary<string, PlayStreamInfo>();
        private readonly Dictionary<string, Tuple<string, long>> _dlCache = new Dictionary<string, Tuple<string, long>>();

        public string Cookie { get; private set; }

        public BaiduClient(AppStore store)
        {
            _store = store;
            _json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
            Cookie = NormalizeCookie(store != null && store.Config != null ? store.Config.CookiesBaidu : "");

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
        }

        private static string NormalizeCookie(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string c = raw.Replace("\r", "").Replace("\n", "").Trim();
            if (c.IndexOf('=') < 0) c = "BDUSS=" + c;
            return c;
        }

        private static Dictionary<string, string> ParseCookieMap(string raw)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(raw)) return map;
            foreach (var part in raw.Split(';'))
            {
                string p = part.Trim();
                int idx = p.IndexOf('=');
                if (idx <= 0) continue;
                string k = p.Substring(0, idx).Trim();
                string v = p.Substring(idx + 1).Trim();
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

        public bool HasAuth()
        {
            if (string.IsNullOrWhiteSpace(Cookie)) return false;
            var map = ParseCookieMap(Cookie);
            string bduss;
            return map.TryGetValue("BDUSS", out bduss) && !string.IsNullOrEmpty(bduss);
        }

        public void SetCookie(string raw, bool persist = true)
        {
            Cookie = NormalizeCookie(raw);
            lock (_cacheLock)
            {
                _streamCache.Clear();
                _dlCache.Clear();
            }
            if (persist && _store != null && _store.Config != null)
            {
                _store.Config.CookiesBaidu = Cookie;
                _store.SaveConfig();
            }
        }

        public void ClearAuth()
        {
            Cookie = "";
            lock (_cacheLock)
            {
                _streamCache.Clear();
                _dlCache.Clear();
            }
            if (_store != null && _store.Config != null)
            {
                _store.Config.CookiesBaidu = "";
                _store.Config.UserBaidu = null;
                _store.Config.MemberBaidu = null;
                _store.SaveConfig();
            }
        }

        public Dictionary<string, string> PlayerHeaders(VideoVariant v = null)
        {
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string ua = (v != null && !string.IsNullOrEmpty(v.UserAgent)) ? v.UserAgent : UA_BAIDU_DOWNLOAD;
            string rf = (v != null && !string.IsNullOrEmpty(v.Referer)) ? v.Referer : REFERER_BAIDU;
            string ck = (v != null && !string.IsNullOrEmpty(v.Cookie)) ? v.Cookie : Cookie;
            h["User-Agent"] = ua;
            h["Referer"] = rf;
            h["Origin"] = ORIGIN_BAIDU;
            h["Cookie"] = ck ?? "";
            return h;
        }

        private void MergeSetCookies(HttpResponseMessage res)
        {
            IEnumerable<string> headers;
            if (!res.Headers.TryGetValues("Set-Cookie", out headers)) return;
            var map = ParseCookieMap(Cookie);
            bool changed = false;
            foreach (var raw in headers)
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
                if (_store != null && _store.Config != null)
                {
                    _store.Config.CookiesBaidu = Cookie;
                    try { _store.SaveConfig(); } catch { }
                }
            }
        }

        private async Task<Dictionary<string, object>> GetJsonAsync(string url, bool needAuth = true, CancellationToken ct = default(CancellationToken))
        {
            if (needAuth && !HasAuth())
                throw new BaiduAuthException("请先登录百度网盘账号");
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", UA_WEB);
                req.Headers.TryAddWithoutValidation("Referer", REFERER_BAIDU);
                req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                if (!string.IsNullOrEmpty(Cookie))
                    req.Headers.TryAddWithoutValidation("Cookie", Cookie);
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (needAuth) MergeSetCookies(res);
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(txt))
                        throw new Exception("百度网盘接口返回空响应（HTTP " + (int)res.StatusCode + "）");
                    Dictionary<string, object> dict = null;
                    try { dict = _json.DeserializeObject(txt) as Dictionary<string, object>; } catch { }
                    if (dict == null) throw new Exception("百度网盘接口返回异常格式");
                    return dict;
                }
            }
        }

        /* ==================== QR Code Login ==================== */

        public async Task<QrBaiduSessionInfo> StartQrLoginAsync(CancellationToken ct = default(CancellationToken))
        {
            string gid = Guid.NewGuid().ToString();
            long tt = JsonHelper.NowMs();
            string url = PASSPORT + "/v2/api/getqrcode?lp=pc&qrloginfrom=pc&gid=" + Uri.EscapeDataString(gid) +
                "&apiver=v3&tt=" + tt;
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", UA_WEB);
                req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
                req.Headers.TryAddWithoutValidation("Origin", "https://pan.baidu.com");
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var json = _json.DeserializeObject(txt) as Dictionary<string, object>;
                    string imgurl = JsonHelper.Str(json, "imgurl");
                    string sign = JsonHelper.Str(json, "sign");
                    if (string.IsNullOrEmpty(imgurl) || string.IsNullOrEmpty(sign))
                        throw new Exception("获取百度网盘二维码失败");
                    if (!imgurl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !imgurl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        imgurl = "https://" + imgurl.TrimStart('/');
                    return new QrBaiduSessionInfo
                    {
                        Sign = sign,
                        Gid = gid,
                        QrImageUrl = imgurl,
                        QrUrl = PASSPORT + "/v2/api/qrcode?sign=" + Uri.EscapeDataString(sign) + "&lp=pc",
                        ExpiresAt = JsonHelper.NowMs() + 4 * 60 * 1000
                    };
                }
            }
        }

        public async Task<byte[]> FetchQrImageBytesAsync(string imgUrl)
        {
            if (string.IsNullOrEmpty(imgUrl)) return null;
            using (var req = new HttpRequestMessage(HttpMethod.Get, imgUrl))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", UA_WEB);
                req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
                using (var res = await _http.SendAsync(req).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) return null;
                    return await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }
            }
        }

        public async Task<string> PollQrLoginAsync(QrBaiduSessionInfo session, CancellationToken ct = default(CancellationToken))
        {
            if (session == null || string.IsNullOrEmpty(session.Sign))
                return "waiting";

            string url = PASSPORT + "/channel/unicast?channel_id=" + Uri.EscapeDataString(session.Sign) +
                "&tpl=netdisk&gid=" + Uri.EscapeDataString(session.Gid ?? "") +
                "&apiver=v3&tt=" + JsonHelper.NowMs() + "&callback=";

            Dictionary<string, object> json = null;
            using (var timeoutCts = new CancellationTokenSource(12000))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token))
            {
                try
                {
                    using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        req.Headers.TryAddWithoutValidation("User-Agent", UA_WEB);
                        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
                        using (var res = await _http.SendAsync(req, linked.Token).ConfigureAwait(false))
                        {
                            string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                            string clean = (txt ?? "").Trim();
                            int lp = clean.IndexOf('(');
                            int rp = clean.LastIndexOf(')');
                            if (lp >= 0 && rp > lp) clean = clean.Substring(lp + 1, rp - lp - 1);
                            try { json = _json.DeserializeObject(clean) as Dictionary<string, object>; } catch { }
                        }
                    }
                }
                catch
                {
                    return "waiting";
                }
            }
            if (json == null) return "waiting";

            object cvObj;
            if (!json.TryGetValue("channel_v", out cvObj) || cvObj == null) return "waiting";
            Dictionary<string, object> cv = cvObj as Dictionary<string, object>;
            if (cv == null)
            {
                string cvText = Convert.ToString(cvObj);
                try { cv = _json.DeserializeObject(Uri.UnescapeDataString(cvText)) as Dictionary<string, object>; } catch { }
                if (cv == null)
                {
                    try { cv = _json.DeserializeObject(cvText) as Dictionary<string, object>; } catch { }
                }
            }
            if (cv == null) return "waiting";

            int status = JsonHelper.Int(cv, "status", 0);
            if (status == 1) return "scanned";
            if (status == 2) return "canceled";
            string v = JsonHelper.Str(cv, "v");
            int pollErrno = JsonHelper.Int(json, "errno", 0);
            if (status == 0 && !string.IsNullOrEmpty(v))
            {
                bool exchanged = false;
                try
                {
                    await ExchangeQrTokenAsync(v, ct).ConfigureAwait(false);
                    exchanged = true;
                    await ValidateAndSaveAsync(ct).ConfigureAwait(false);
                    return "confirmed";
                }
                catch (BaiduAuthException ex)
                {
                    if (_store != null) _store.Log("Baidu QR auth failed: " + ex.Message);
                    if (pollErrno != 0 || !HasAuth()) return "failed";
                    return "waiting";
                }
                catch (Exception ex)
                {
                    if (_store != null) _store.Log("Baidu QR exchange failed: " + ex.Message);
                    if (HasAuth()) return "confirmed";
                    if (exchanged) return "failed";
                    return "waiting";
                }
            }
            return "waiting";
        }

        private async Task ExchangeQrTokenAsync(string v, CancellationToken ct)
        {
            var cc = new CookieContainer();
            var handler = new CookieHandlerHolder(cc);
            using (var http = new HttpClient(handler.Handler) { Timeout = TimeSpan.FromSeconds(25) })
            {
                string url = PASSPORT + "/v2/identity/auth/api/qrbdusslogin?v=" + Uri.EscapeDataString(v) +
                    "&time=" + JsonHelper.NowMs();
                try
                {
                    using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        req.Headers.TryAddWithoutValidation("User-Agent", UA_WEB);
                        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
                        using (var res = await http.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                            string bdussFromBody = ExtractCookieFromBody(body, "BDUSS");
                            if (!string.IsNullOrEmpty(bdussFromBody))
                            {
                                try
                                {
                                    cc.Add(new Uri("https://pan.baidu.com"), new Cookie("BDUSS", bdussFromBody, "/", ".baidu.com"));
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (_store != null) _store.Log("Baidu qrbdusslogin warn: " + ex.Message);
                }

                // Hit pan home to collect STOKEN and remaining pan cookies
                try
                {
                    using (var req = new HttpRequestMessage(HttpMethod.Get, PAN_API + "/disk/home"))
                    {
                        req.Headers.TryAddWithoutValidation("User-Agent", UA_WEB);
                        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
                        using (var res = await http.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (_store != null) _store.Log("Baidu pan home cookie warn: " + ex.Message);
                }

                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                CollectCookies(cc, new Uri("https://passport.baidu.com/"), map);
                CollectCookies(cc, new Uri("https://pan.baidu.com/"), map);
                CollectCookies(cc, new Uri("https://baidu.com/"), map);
                string cookieStr = StringifyCookieMap(map);
                if (cookieStr.IndexOf("BDUSS=", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new BaiduAuthException("未获取到百度网盘登录凭据 (BDUSS)");
                SetCookie(cookieStr, true);
            }
        }

        private static void CollectCookies(CookieContainer cc, Uri uri, Dictionary<string, string> map)
        {
            try
            {
                var cookies = cc.GetCookies(uri);
                if (cookies == null) return;
                foreach (Cookie c in cookies)
                {
                    if (c == null || string.IsNullOrEmpty(c.Name)) continue;
                    if (!string.IsNullOrEmpty(c.Value)) map[c.Name] = c.Value;
                }
            }
            catch { }
        }

        private static string ExtractCookieFromBody(string body, string name)
        {
            if (string.IsNullOrEmpty(body)) return "";
            int idx = body.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            string rest = body.Substring(idx + name.Length + 1);
            int end = rest.IndexOfAny(new[] { ';', '&', '"', '\'', '\\', ' ', '\r', '\n' });
            if (end >= 0) rest = rest.Substring(0, end);
            return rest.Trim();
        }

        private sealed class CookieHandlerHolder
        {
            public readonly HttpClientHandler Handler;
            public CookieHandlerHolder(CookieContainer cc)
            {
                Handler = new HttpClientHandler
                {
                    CookieContainer = cc,
                    UseCookies = true,
                    AllowAutoRedirect = true,
                    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
                };
            }
        }

        /* ==================== Account & Quota ==================== */

        public async Task<Tuple<QuarkUser, QuarkMember>> ValidateAndSaveAsync(CancellationToken ct = default(CancellationToken))
        {
            if (!HasAuth()) throw new BaiduAuthException("请先登录百度网盘账号");
            string nick = "";
            string avatar = "";
            int vipType = 0;
            bool ok = false;

            try
            {
                var json = await GetJsonAsync(PAN_API + "/api/loginStatus?clienttype=0&app_id=250528&web=1", true, ct).ConfigureAwait(false);
                int errno = JsonHelper.Int(json, "errno", 0);
                var info = JsonHelper.Dict(json, "loginInfo");
                if (info != null && (errno == 0 || errno == -1))
                {
                    nick = JsonHelper.Str(info, "uname", JsonHelper.Str(info, "username"));
                    avatar = JsonHelper.Str(info, "avatarUrl", JsonHelper.Str(info, "avatar_url"));
                    vipType = JsonHelper.Int(info, "is_vip", 0);
                    if (JsonHelper.Bool(info, "is_svip", false)) vipType = 2;
                    else if (JsonHelper.Bool(info, "is_vip", false)) vipType = 1;
                    ok = !string.IsNullOrEmpty(nick) || json.ContainsKey("loginInfo");
                }
                if (errno == 2 || errno == -6 || errno == 400002)
                    throw new BaiduAuthException("百度网盘登录态已失效，请重新扫码或更新 Cookie");
            }
            catch (BaiduAuthException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (_store != null) _store.Log("Baidu loginStatus warn: " + ex.Message);
            }

            if (!ok)
            {
                try
                {
                    var nas = await GetJsonAsync(PAN_API + "/rest/2.0/xpan/nas?method=uinfo", true, ct).ConfigureAwait(false);
                    int errno = JsonHelper.Int(nas, "errno", 0);
                    if (errno != 0) throw new BaiduAuthException("百度网盘登录态已失效，请重新扫码或更新 Cookie");
                    nick = JsonHelper.Str(nas, "netdisk_name", JsonHelper.Str(nas, "baidu_name"));
                    avatar = JsonHelper.Str(nas, "avatar_url", JsonHelper.Str(nas, "avatar"));
                    vipType = JsonHelper.Int(nas, "vip_type", 0);
                    ok = true;
                }
                catch (BaiduAuthException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new BaiduAuthException("百度网盘登录校验失败：" + ex.Message);
                }
            }

            if (!ok) throw new BaiduAuthException("百度网盘登录态无效，请重新登录");

            string memType = vipType == 2 ? "百度 SVIP" : (vipType == 1 ? "百度 VIP" : "百度普通用户");
            var user = new QuarkUser
            {
                Nickname = string.IsNullOrEmpty(nick) ? "百度用户" : nick,
                Avatar = avatar,
                MemberType = memType
            };
            var member = new QuarkMember { MemberType = memType };
            try
            {
                var q = await GetJsonAsync(PAN_API + "/api/quota?checkfree=1&checkexpire=1", true, ct).ConfigureAwait(false);
                member.TotalCapacity = JsonHelper.Long(q, "total", 0);
                member.UseCapacity = JsonHelper.Long(q, "used", JsonHelper.Long(q, "use", 0));
            }
            catch { }

            if (_store != null && _store.Config != null)
            {
                _store.Config.UserBaidu = user;
                _store.Config.MemberBaidu = member;
                _store.Config.CookiesBaidu = Cookie;
                _store.SaveConfig();
            }
            return Tuple.Create(user, member);
        }

        /* ==================== Directory Listing ==================== */

        public async Task<List<QuarkFileEntry>> ListDirAsync(string dirPath = "/", CancellationToken ct = default(CancellationToken))
        {
            var outList = new List<QuarkFileEntry>();
            string dir = dirPath ?? "/";
            if (dir == "0" || dir.Trim().Length == 0) dir = "/";
            if (!dir.StartsWith("/", StringComparison.Ordinal)) dir = "/" + dir;
            if (dir.Length > 1 && dir.EndsWith("/", StringComparison.Ordinal)) dir = dir.TrimEnd('/');
            if (dir.Length == 0) dir = "/";

            int start = 0;
            const int limit = 1000;
            for (int page = 0; page < 50; page++)
            {
                ct.ThrowIfCancellationRequested();
                string url = PAN_API + "/api/list?dir=" + Uri.EscapeDataString(dir) +
                    "&order=name&desc=0&start=" + start + "&limit=" + limit +
                    "&web=1&folder=0&showempty=1";
                var dict = await GetJsonAsync(url, true, ct).ConfigureAwait(false);
                int errno = JsonHelper.Int(dict, "errno", 0);
                if (errno == 2 || errno == -6 || errno == 400002)
                    throw new BaiduAuthException("百度网盘登录状态已失效，请重新登录");
                if (errno != 0)
                    throw new Exception("读取百度网盘目录失败 (errno=" + errno + ")");

                var list = JsonHelper.List(dict, "list");
                foreach (var obj in list)
                {
                    var f = obj as Dictionary<string, object>;
                    if (f == null) continue;
                    string path = JsonHelper.Str(f, "path");
                    string name = JsonHelper.Str(f, "server_filename", JsonHelper.Str(f, "filename"));
                    if (string.IsNullOrEmpty(name)) continue;
                    bool isDir = JsonHelper.Int(f, "isdir", 0) != 0;
                    long fsId = JsonHelper.Long(f, "fs_id", 0);
                    outList.Add(new QuarkFileEntry
                    {
                        Provider = "baidu",
                        Fid = isDir ? path : fsId.ToString(),
                        PickCode = path,
                        Name = name,
                        Size = JsonHelper.Long(f, "size", 0),
                        IsDir = isDir,
                        Category = JsonHelper.Int(f, "category", 0),
                        UpdatedAt = JsonHelper.Long(f, "server_mtime", 0) * 1000,
                        Path = path
                    });
                }
                start += list.Count;
                if (list.Count == 0 || list.Count < limit) break;
            }
            return outList;
        }

        /* ==================== Direct Link + Multi-Res Stream ==================== */

        private async Task<string> GetDlinkAsync(string fid, bool force = false, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrEmpty(fid)) throw new Exception("缺少百度网盘文件标识 (fs_id)");
            lock (_cacheLock)
            {
                Tuple<string, long> cached;
                if (!force && _dlCache.TryGetValue(fid, out cached) && cached.Item2 > JsonHelper.NowMs())
                    return cached.Item1;
            }
            if (!HasAuth()) throw new BaiduAuthException("请先登录百度网盘账号");

            string dlink = "";
            try
            {
                string url = PAN_API + "/api/filemetas?dlink=1&fsids=[" + Uri.EscapeDataString(fid) + "]";
                var dict = await GetJsonAsync(url, true, ct).ConfigureAwait(false);
                dlink = ExtractDlink(dict);
            }
            catch (BaiduAuthException) { throw; }
            catch (Exception ex)
            {
                if (_store != null) _store.Log("Baidu filemetas warn: " + ex.Message);
            }

            if (string.IsNullOrEmpty(dlink))
            {
                string url2 = PAN_API + "/rest/2.0/xpan/multimedia?method=filemetas&dlink=1&fsids=[" + Uri.EscapeDataString(fid) + "]";
                var dict2 = await GetJsonAsync(url2, true, ct).ConfigureAwait(false);
                dlink = ExtractDlink(dict2);
            }
            if (string.IsNullOrEmpty(dlink)) throw new Exception("无法获取百度网盘文件下载地址");
            lock (_cacheLock)
            {
                _dlCache[fid] = Tuple.Create(dlink, JsonHelper.NowMs() + 5 * 60 * 1000);
            }
            return dlink;
        }

        private static string ExtractDlink(Dictionary<string, object> dict)
        {
            if (dict == null) return "";
            int errno = JsonHelper.Int(dict, "errno", 0);
            if (errno == 2 || errno == -6 || errno == 400002)
                throw new BaiduAuthException("百度网盘登录状态已失效，请重新登录");
            string direct = JsonHelper.Str(dict, "dlink");
            if (!string.IsNullOrEmpty(direct)) return direct;
            var info = JsonHelper.List(dict, "info");
            foreach (var o in info)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string u = JsonHelper.Str(d, "dlink");
                if (!string.IsNullOrEmpty(u)) return u;
            }
            var list = JsonHelper.List(dict, "list");
            foreach (var o in list)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string u = JsonHelper.Str(d, "dlink");
                if (!string.IsNullOrEmpty(u)) return u;
            }
            return "";
        }

        private async Task<string> ResolveDirectUrlAsync(string dlink, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(dlink)) return "";
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, dlink))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", UA_BAIDU_DOWNLOAD);
                    req.Headers.TryAddWithoutValidation("Referer", REFERER_BAIDU);
                    if (!string.IsNullOrEmpty(Cookie))
                        req.Headers.TryAddWithoutValidation("Cookie", Cookie);
                    req.Headers.TryAddWithoutValidation("Range", "bytes=0-0");
                    using (var res = await _noRedirectHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        int code = (int)res.StatusCode;
                        if (code < 200 || code >= 400) return "";
                        if (code >= 300 && code < 400 && res.Headers.Location != null)
                        {
                            Uri loc = res.Headers.Location;
                            string abs = loc.IsAbsoluteUri ? loc.ToString() : new Uri(new Uri(dlink), loc).ToString();
                            return abs;
                        }
                        return dlink;
                    }
                }
            }
            catch (Exception ex)
            {
                if (_store != null) _store.Log("Baidu dlink resolve warn: " + ex.Message);
                return dlink;
            }
        }

        public async Task<PlayStreamInfo> GetPlayStreamAsync(
            string fid,
            string filePath,
            string prefer = "auto",
            bool forceRefresh = false,
            CancellationToken ct = default(CancellationToken))
        {
            string key = "baidu:" + fid + ":" + (prefer ?? "auto");
            lock (_cacheLock)
            {
                PlayStreamInfo cached;
                if (!forceRefresh && _streamCache.TryGetValue(key, out cached) && cached.ExpiresAt > JsonHelper.NowMs())
                    return cached;
            }

            var variants = new List<VideoVariant>();

            // 1. Original direct link ("原画")
            try
            {
                string dlink = await GetDlinkAsync(fid, forceRefresh, ct).ConfigureAwait(false);
                string direct = await ResolveDirectUrlAsync(dlink, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(direct))
                {
                    variants.Add(new VideoVariant
                    {
                        Resolution = "original",
                        Url = direct,
                        IsOriginal = true,
                        Format = "direct",
                        UserAgent = UA_BAIDU_DOWNLOAD,
                        Cookie = Cookie,
                        Referer = REFERER_BAIDU
                    });
                }
            }
            catch (BaiduAuthException) { throw; }
            catch (Exception ex)
            {
                if (_store != null) _store.Log("Baidu original link warn: " + ex.Message);
            }

            // 2. Cloud M3U8 transcode variants via /api/streaming
            string path = filePath ?? "";
            if (!string.IsNullOrEmpty(path))
            {
                string[][] types = new string[][]
                {
                    new[] { "M3U8_AUTO_1080", "super" },
                    new[] { "M3U8_AUTO_720", "high" },
                    new[] { "M3U8_AUTO_480", "normal" }
                };
                foreach (var pair in types)
                {
                    try
                    {
                        string sUrl = PAN_API + "/api/streaming?path=" + Uri.EscapeDataString(path) +
                            "&type=" + pair[0] + "&vip=1&v=1";
                        var sdict = await GetJsonAsync(sUrl, true, ct).ConfigureAwait(false);
                        int errno = JsonHelper.Int(sdict, "errno", 0);
                        if (errno == -6 || errno == 6 || errno == 400002)
                            throw new BaiduAuthException("百度网盘登录态已失效，请重新扫码或更新 Cookie");
                        if (errno != 0)
                        {
                            string sUrl2 = PAN_API + "/rest/2.0/xpan/file?method=streaming&path=" + Uri.EscapeDataString(path) +
                                "&type=" + pair[0] + "&vip=1";
                            sdict = await GetJsonAsync(sUrl2, true, ct).ConfigureAwait(false);
                        }
                        string m3u8 = JsonHelper.Str(sdict, "m3u8_url");
                        if (string.IsNullOrEmpty(m3u8))
                        {
                            var data = JsonHelper.Dict(sdict, "data");
                            m3u8 = JsonHelper.Str(data, "m3u8_url");
                        }
                        if (string.IsNullOrEmpty(m3u8)) continue;
                        variants.Add(new VideoVariant
                        {
                            Resolution = pair[1],
                            Url = m3u8,
                            Format = "m3u8",
                            UserAgent = UA_WEB,
                            Cookie = Cookie,
                            Referer = REFERER_BAIDU
                        });
                    }
                    catch (BaiduAuthException) { throw; }
                    catch { }
                }
            }

            if (variants.Count == 0)
                throw new Exception("无法获取百度网盘视频播放地址，请检查账号登录状态");

            VideoVariant picked = null;
            if (string.IsNullOrEmpty(prefer) || prefer == "auto")
            {
                if (_store == null || _store.Config == null || _store.Config.PreferOriginalStream)
                    picked = variants.Find(delegate(VideoVariant x) { return x.Resolution == "original"; });
                if (picked == null)
                    picked = variants.Find(delegate(VideoVariant x) { return x.Resolution == "super"; })
                          ?? variants.Find(delegate(VideoVariant x) { return x.Resolution == "high"; })
                          ?? variants.Find(delegate(VideoVariant x) { return x.Resolution == "original"; })
                          ?? variants[0];
            }
            else
            {
                bool wantOriginal = string.Equals(prefer, "raw", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(prefer, "original", StringComparison.OrdinalIgnoreCase);
                picked = variants.Find(delegate(VideoVariant x)
                {
                    if (wantOriginal)
                        return x.IsOriginal
                            || string.Equals(x.Resolution, "original", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(x.Resolution, "raw", StringComparison.OrdinalIgnoreCase);
                    return string.Equals(x.Resolution, prefer, StringComparison.OrdinalIgnoreCase);
                }) ?? variants[0];
            }

            var result = new PlayStreamInfo
            {
                Fid = fid,
                Selected = picked,
                All = variants,
                DefaultResolution = picked.Resolution,
                ExpiresAt = JsonHelper.NowMs() + 5 * 60 * 1000
            };
            lock (_cacheLock) { _streamCache[key] = result; }
            return result;
        }

        public async Task<string> DownloadSubtitleToLocalAsync(SubtitleTrack track, CancellationToken ct = default(CancellationToken))
        {
            if (track == null || string.IsNullOrEmpty(track.Fid)) return null;
            string cacheKey = "baidu_" + track.Fid;
            string cached = _store.GetCachedSubtitlePath(cacheKey, track.Name);
            if (!string.IsNullOrEmpty(cached))
            {
                track.LocalPath = cached;
                return cached;
            }
            string dlink = await GetDlinkAsync(track.Fid, false, ct).ConfigureAwait(false);
            string curUrl = dlink;
            for (int hop = 0; hop <= 5; hop++)
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, curUrl))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", UA_BAIDU_DOWNLOAD);
                    req.Headers.TryAddWithoutValidation("Referer", REFERER_BAIDU);
                    Uri curUri;
                    if (!string.IsNullOrEmpty(Cookie) &&
                        Uri.TryCreate(curUrl, UriKind.Absolute, out curUri) &&
                        IsBaiduHost(curUri))
                    {
                        req.Headers.TryAddWithoutValidation("Cookie", Cookie);
                    }
                    using (var res = await _noRedirectHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        int code = (int)res.StatusCode;
                        if (code >= 300 && code < 400 && res.Headers.Location != null && hop < 5)
                        {
                            Uri loc = res.Headers.Location;
                            curUrl = loc.IsAbsoluteUri ? loc.ToString() : new Uri(new Uri(curUrl), loc).ToString();
                            continue;
                        }
                        if (code < 200 || code >= 300)
                        {
                            if (_store != null) _store.Log("Baidu subtitle download failed: HTTP " + code + " for " + track.Name);
                            throw new Exception("百度网盘字幕下载失败（HTTP " + code + "）");
                        }
                        byte[] bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        string saved = _store.SaveSubtitleUtf8(cacheKey, track.Name, bytes);
                        track.LocalPath = saved;
                        return saved;
                    }
                }
            }
            throw new Exception("百度网盘字幕下载失败（重定向次数过多）");
        }

        private static bool IsBaiduHost(Uri uri)
        {
            if (uri == null) return false;
            string host = (uri.Host ?? "").ToLowerInvariant();
            return host == "baidu.com" || host.EndsWith(".baidu.com", StringComparison.OrdinalIgnoreCase) ||
                host == "baidupcs.com" || host.EndsWith(".baidupcs.com", StringComparison.OrdinalIgnoreCase);
        }
    }
}
