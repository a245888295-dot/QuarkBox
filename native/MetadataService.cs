using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public class MetadataService
    {
        private readonly AppStore _store;
        private readonly HttpClient _http;
        private readonly DoubanLimiter _rexxar = new DoubanLimiter();
        private readonly DoubanLimiter _suggest = new DoubanLimiter();
        private readonly SemaphoreSlim _wmdbSlot = new SemaphoreSlim(1, 1);
        internal readonly object LibraryWriteLock = new object();
        private volatile ConcurrentDictionary<string, List<MetaSearchResult>> _sessionMemo;
        private readonly SemaphoreSlim[] _queryLocks = CreateLocks();
        private static readonly SemaphoreSlim[] CoverLocks = CreateLocks();

        private static SemaphoreSlim[] CreateLocks()
        {
            return Enumerable.Range(0, 256).Select(i => new SemaphoreSlim(1, 1)).ToArray();
        }

        private static SemaphoreSlim LockFor(SemaphoreSlim[] locks, string key)
        {
            return locks[StringComparer.OrdinalIgnoreCase.GetHashCode(key) & (locks.Length - 1)];
        }

        private static JavaScriptSerializer CreateJson()
        {
            return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        }

        private long _lastWmdbAt;

        private static readonly HashSet<string> LegitTrailingAcronyms = new HashSet<string>(StringComparer.Ordinal)
        {
            "FA", "TV", "HD", "4K", "2K", "3D", "SP", "OVA", "OAD", "OST", "EX", "DX", "GT", "GX", "II", "III", "IV", "VI", "AI", "VR", "AR", "VIP"
        };

        public MetadataService(AppStore store)
        {
            _store = store;
            ServicePointManager.DefaultConnectionLimit = Math.Max(64, ServicePointManager.DefaultConnectionLimit);
            var h = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            _http = new HttpClient(h) { Timeout = TimeSpan.FromSeconds(10) };
        }

        /* ==================== Obfuscated Wildcard Mask Engine ==================== */

        public static bool TryExtractMaskedCjk(string rawTitle, out string demaskedQuery, out Regex anchoredRegex, out int anchorCount)
        {
            demaskedQuery = "";
            anchoredRegex = null;
            anchorCount = 0;
            string s = StripSeasonSuffix(rawTitle ?? "").Trim();
            if (!MediaParser.HasCjk(s)) return false;

            // Detect uppercase anti-censorship mask letters mixed into CJK title (e.g. 是A首A, 是II相, 大BB朝1566, 奥G赛)
            var tokens = Regex.Matches(s, @"[\u4e00-\u9fa5\d]+|[A-Z]{1,3}");
            if (tokens.Count < 2) return false;

            var sbQuery = new StringBuilder();
            var sbRegex = new StringBuilder("^");
            int maskCount = 0;
            int cjkChars = 0;

            for (int i = 0; i < tokens.Count; i++)
            {
                string tok = tokens[i].Value;
                bool isUpperLetters = tok.All(delegate(char ch) { return ch >= 'A' && ch <= 'Z'; });
                bool isTrailing = (i == tokens.Count - 1);
                bool prevIsCjk = i > 0 && MediaParser.HasCjk(tokens[i - 1].Value);
                bool nextIsCjk = i + 1 < tokens.Count && MediaParser.HasCjk(tokens[i + 1].Value);

                if (isUpperLetters && (prevIsCjk || nextIsCjk) && !(isTrailing && LegitTrailingAcronyms.Contains(tok)))
                {
                    maskCount++;
                    int maxSpan = Math.Min(4, tok.Length + 2);
                    sbRegex.Append(".{0,").Append(maxSpan).Append("}");
                }
                else
                {
                    string normTok = MediaParser.NormalizeKey(tok);
                    sbQuery.Append(tok);
                    sbRegex.Append(Regex.Escape(normTok));
                    foreach (char ch in tok)
                    {
                        if (ch >= '\u4E00' && ch <= '\u9FFF') cjkChars++;
                    }
                    anchorCount += normTok.Length;
                }
            }

            if (maskCount == 0 || cjkChars < 2 || anchorCount < 2) return false;
            sbRegex.Append("$");
            demaskedQuery = sbQuery.ToString().Trim();
            anchoredRegex = new Regex(sbRegex.ToString(), RegexOptions.IgnoreCase);
            return demaskedQuery.Length >= 2;
        }

        public static bool MatchesWildcardMask(string maskedLocalTitle, string candTitle)
        {
            string dq;
            Regex re;
            int anchorCount;
            if (!TryExtractMaskedCjk(maskedLocalTitle, out dq, out re, out anchorCount)) return false;
            string normCand = MediaParser.NormalizeKey(StripSeasonSuffix(candTitle ?? ""));
            if (normCand.Length < anchorCount + 1) return false;
            return re.IsMatch(normCand);
        }

        public static string ExpandChineseAlias(string raw)
        {
            string t = raw ?? "";
            if (t.IndexOf("复联", StringComparison.Ordinal) >= 0)
                t = Regex.Replace(t, @"复联", "复仇者联盟");
            if (t.IndexOf("钢炼", StringComparison.Ordinal) >= 0)
                t = Regex.Replace(t, @"钢炼", "钢之炼金术师");
            if (t.IndexOf("权游", StringComparison.Ordinal) >= 0)
                t = Regex.Replace(t, @"权游", "权力的游戏");
            return t;
        }

        public static List<string> BuildQueryVariants(string rawTitle, string altTitle = "")
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add = delegate(string q)
            {
                string t = (q ?? "").Trim(' ', '-', '_', '.', ':', '：', '/', '|');
                t = Regex.Replace(t, @"\s{2,}", " ");
                if (t.Length >= 2 && seen.Add(t)) list.Add(t);
            };

            string baseQ = (rawTitle ?? "").Trim();
            string clean = Regex.Replace(baseQ, @"\[[^\]]*\]|【[^】]*】|「[^」]*」|『[^』]*』|\([^)]*\)|（[^）]*）", " ");
            clean = Regex.Replace(clean, @"(限定版|加长版|导演剪辑版|未删减版?|重映版|修复版|珍藏版|国英双语|国粤双语|中英双字|特效字幕)", " ", RegexOptions.IgnoreCase);
            clean = MediaParser.CollapseSpacedCjk(Regex.Replace(clean, @"\s{2,}", " ").Trim());

            // If masked CJK title (e.g. 是A首A -> 是首), search de-masked variant FIRST!
            string demasked;
            Regex maskRe;
            int ac;
            if (TryExtractMaskedCjk(clean, out demasked, out maskRe, out ac))
            {
                add(demasked);
            }

            string expanded = ExpandChineseAlias(clean);
            if (!string.Equals(expanded, clean, StringComparison.Ordinal))
                add(expanded);

            add(clean);

            Match cnMatch = Regex.Match(clean, @"^([\u4e00-\u9fa5][\u4e00-\u9fa5\d：:·\-\s]{1,32})\s+[A-Za-z]");
            if (cnMatch.Success) add(cnMatch.Groups[1].Value);

            int colonIdx = clean.IndexOfAny(new[] { ':', '：' });
            if (colonIdx > 1)
            {
                int expColonIdx = expanded.IndexOfAny(new[] { ':', '：' });
                if (expColonIdx > 1) add(expanded.Substring(0, expColonIdx));
                add(clean.Substring(0, colonIdx));
                add(expanded.Replace(":", " ").Replace("：", " "));
                add(clean.Replace(":", " ").Replace("：", " "));
            }

            if (!string.IsNullOrWhiteSpace(altTitle)) add(altTitle);

            Match enMatch = Regex.Match(clean, @"([A-Za-z][A-Za-z0-9\s:'\-]{3,})");
            if (enMatch.Success)
            {
                string en = enMatch.Groups[1].Value.Trim();
                add(en);
                // Franchise-prefix fallback for 3+ word English movie sequels (e.g. "Resident Evil Retribution" -> "Resident Evil")
                // so Maoyan's strict subtitle search still recalls the franchise; strict confidence gate still validates the full title!
                var enWords = Regex.Matches(en, @"[A-Za-z0-9]+");
                if (enWords.Count >= 3)
                {
                    string prefix2 = enWords[0].Value + " " + enWords[1].Value;
                    if (prefix2.Length >= 5) add(prefix2);
                }
            }

            add(baseQ);
            return list;
        }

        /// <summary>
        /// Searches Douban Rexxar + Maoyan + WMDB and fuses results, cross-enriching Douban
        /// search results with original English titles (`enm`) from Maoyan so pure English
        /// filenames like `Blade Runner` / `The Odyssey` verify cleanly against Douban's
        /// Chinese titles (`银翼杀手` / `奥德赛`).
        /// </summary>
        public static bool IsPlaceholderPosterUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string low = url.ToLowerInvariant();
            return low.Contains("movie_default") ||
                low.Contains("tv_default") ||
                low.Contains("default_large") ||
                low.Contains("default_medium") ||
                low.Contains("subject_default");
        }

        public static bool IsValidImageHeader(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 4) return false;
            if (bytes[0] == 0xFF && bytes[1] == 0xD8) return true; // JPEG
            if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return true; // PNG
            if (bytes.Length >= 12 &&
                bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
                return true; // WebP
            return false;
        }

        private static bool IsTmdbBearer(string key)
        {
            string t = (key ?? "").Trim();
            return t.Length > 48 || t.Contains(".");
        }

        private static string CleanTmdbBase(string apiBase)
        {
            string t = (apiBase ?? "").Trim().TrimEnd('/');
            return string.IsNullOrEmpty(t) ? "https://api.tmdb.org/3" : t;
        }

        private static string BuildTmdbImageUrl(string posterPath, string imageBase)
        {
            string p = (posterPath ?? "").Trim();
            if (string.IsNullOrEmpty(p)) return "";
            if (p.StartsWith("http://") || p.StartsWith("https://")) return p;
            string b = (imageBase ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(b)) b = "https://image.tmdb.org/t/p/w500";
            return p.StartsWith("/") ? (b + p) : (b + "/" + p);
        }

        public static HttpRequestMessage BuildTmdbRequest(string url, string apiKey)
        {
            string key = (apiKey ?? "").Trim();
            bool bearer = IsTmdbBearer(key);
            string sep = url.Contains("?") ? "&" : "?";
            string finalUrl = bearer ? url : (url + sep + "api_key=" + Uri.EscapeDataString(key));
            var req = new HttpRequestMessage(HttpMethod.Get, finalUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
            req.Headers.TryAddWithoutValidation("Accept", "application/json");
            if (bearer)
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            return req;
        }

        public async Task<Tuple<bool, string>> TestTmdbConnectionAsync(string apiKey, string apiBase, CancellationToken ct = default(CancellationToken))
        {
            string key = (apiKey ?? "").Trim();
            if (string.IsNullOrEmpty(key))
                return Tuple.Create(false, "请先填写 TMDB API Key 或 v4 Read Access Token");
            string b = CleanTmdbBase(apiBase);
            try
            {
                using (var req = BuildTmdbRequest(b + "/configuration", key))
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (res.IsSuccessStatusCode)
                        return Tuple.Create(true, "连接成功（TMDB CN 优化直连可用）");
                    if ((int)res.StatusCode == 401)
                        return Tuple.Create(false, "鉴权失败（401）：请检查 API Key / Token");
                    return Tuple.Create(false, "连接异常（HTTP " + (int)res.StatusCode + "）");
                }
            }
            catch (Exception ex)
            {
                return Tuple.Create(false, "网络不可达：" + ex.Message);
            }
        }

        private async Task<List<MetaSearchResult>> SearchTmdbAsync(string query, string apiKey, string apiBase, string imageBase, CancellationToken ct)
        {
            var list = new List<MetaSearchResult>();
            string b = CleanTmdbBase(apiBase);
            string url = b + "/search/multi?language=zh-CN&include_adult=false&query=" + Uri.EscapeDataString(query);
            using (var req = BuildTmdbRequest(url, apiKey))
            using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
            {
                if (!res.IsSuccessStatusCode) return list;
                string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                var root = CreateJson().Deserialize<Dictionary<string, object>>(txt);
                if (root == null) return list;
                foreach (var obj in JsonHelper.List(root, "results"))
                {
                    var it = obj as Dictionary<string, object>;
                    if (it == null) continue;
                    string mt = JsonHelper.Str(it, "media_type").ToLowerInvariant();
                    if (mt != "movie" && mt != "tv") continue;
                    bool isTv = mt == "tv";
                    long numId = JsonHelper.Long(it, "id");
                    if (numId <= 0) continue;
                    string title = JsonHelper.Str(it, isTv ? "name" : "title");
                    if (string.IsNullOrWhiteSpace(title))
                        title = JsonHelper.Str(it, isTv ? "title" : "name");
                    title = title.Trim();
                    if (string.IsNullOrEmpty(title)) continue;
                    string orig = JsonHelper.Str(it, isTv ? "original_name" : "original_title").Trim();
                    string dateStr = JsonHelper.Str(it, isTv ? "first_air_date" : "release_date");
                    int? year = null;
                    var ym = Regex.Match(dateStr, @"^(\d{4})");
                    if (ym.Success) { int yv; if (int.TryParse(ym.Groups[1].Value, out yv)) year = yv; }
                    string poster = BuildTmdbImageUrl(JsonHelper.Str(it, "poster_path"), imageBase);
                    double rating = Math.Round(JsonHelper.Double(it, "vote_average"), 1);
                    list.Add(new MetaSearchResult
                    {
                        Id = (isTv ? "tmdb-tv-" : "tmdb-movie-") + numId,
                        Title = title,
                        OriginalTitle = string.Equals(orig, title, StringComparison.OrdinalIgnoreCase) ? "" : orig,
                        Year = year,
                        Img = poster,
                        IsTv = isTv,
                        Rating = rating,
                        RatingCount = JsonHelper.Int(it, "vote_count"),
                        Intro = JsonHelper.Str(it, "overview").Trim(),
                        Source = "tmdb"
                    });
                }
            }
            return list;
        }

        private async Task EnrichTmdbDetailAsync(MetaSearchResult r, CancellationToken ct)
        {
            if (r == null || r.Source != "tmdb" || string.IsNullOrEmpty(r.Id)) return;
            string apiKey = (_store.Config.TmdbApiKey ?? "").Trim();
            if (string.IsNullOrEmpty(apiKey)) return;
            var m = Regex.Match(r.Id, @"^tmdb-(tv|movie)-(\d+)$");
            if (!m.Success) return;
            string endpoint = m.Groups[1].Value;
            string numId = m.Groups[2].Value;
            string b = CleanTmdbBase(_store.Config.TmdbApiBase);
            try
            {
                using (var req = BuildTmdbRequest(b + "/" + endpoint + "/" + numId + "?language=zh-CN&append_to_response=credits", apiKey))
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) return;
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var d = CreateJson().Deserialize<Dictionary<string, object>>(txt);
                    if (d == null) return;
                    ApplyTmdbDetailDict(r, d, _store.Config.TmdbImageBase);
                }
            }
            catch { }
        }

        public static void ApplyTmdbDetailDict(MetaSearchResult r, Dictionary<string, object> d, string imageBase)
        {
            if (r == null || d == null) return;
            var genres = new List<string>();
            foreach (var g in JsonHelper.List(d, "genres"))
            {
                var gd = g as Dictionary<string, object>;
                string n = gd != null ? JsonHelper.Str(gd, "name").Trim() : "";
                if (!string.IsNullOrEmpty(n)) genres.Add(n);
            }
            if (genres.Count > 0) r.Genres = genres;

            var countries = new List<string>();
            foreach (var c in JsonHelper.List(d, "production_countries"))
            {
                var cd = c as Dictionary<string, object>;
                string n = cd != null ? JsonHelper.Str(cd, "name").Trim() : "";
                if (!string.IsNullOrEmpty(n)) countries.Add(n);
            }
            if (countries.Count == 0) countries = JsonHelper.StrList(d, "origin_country");
            if (countries.Count > 0) r.Countries = countries;

            var credits = JsonHelper.Dict(d, "credits");
            var dirs = new List<string>();
            foreach (var cb in JsonHelper.List(d, "created_by"))
            {
                var cbd = cb as Dictionary<string, object>;
                string n = cbd != null ? JsonHelper.Str(cbd, "name").Trim() : "";
                if (!string.IsNullOrEmpty(n) && !dirs.Contains(n)) dirs.Add(n);
            }
            if (credits != null)
            {
                foreach (var cw in JsonHelper.List(credits, "crew"))
                {
                    var cwd = cw as Dictionary<string, object>;
                    if (cwd == null) continue;
                    if (string.Equals(JsonHelper.Str(cwd, "job"), "Director", StringComparison.OrdinalIgnoreCase))
                    {
                        string n = JsonHelper.Str(cwd, "name").Trim();
                        if (!string.IsNullOrEmpty(n) && !dirs.Contains(n)) dirs.Add(n);
                    }
                }
            }
            if (dirs.Count > 0) r.Directors = dirs.Take(5).ToList();

            if (credits != null)
            {
                var actors = new List<string>();
                foreach (var ac in JsonHelper.List(credits, "cast"))
                {
                    if (actors.Count >= 8) break;
                    var acd = ac as Dictionary<string, object>;
                    string n = acd != null ? JsonHelper.Str(acd, "name").Trim() : "";
                    if (!string.IsNullOrEmpty(n)) actors.Add(n);
                }
                if (actors.Count > 0) r.Actors = actors;
            }

            int rt = JsonHelper.Int(d, "runtime");
            if (rt > 0) r.Durations = new List<string> { rt + "分钟" };
            else
            {
                var ert = JsonHelper.List(d, "episode_run_time");
                if (ert.Count > 0)
                {
                    int epRt = 0;
                    int.TryParse(Convert.ToString(ert[0]), out epRt);
                    if (epRt > 0) r.Durations = new List<string> { epRt + "分钟" };
                }
            }

            int eps = JsonHelper.Int(d, "number_of_episodes");
            if (eps > 0) r.EpisodesCount = eps;
            string intro = JsonHelper.Str(d, "overview").Trim();
            if (!string.IsNullOrEmpty(intro)) r.Intro = intro;
            string orig = JsonHelper.Str(d, r.IsTv ? "original_name" : "original_title").Trim();
            if (!string.IsNullOrEmpty(orig) && !string.Equals(orig, r.Title, StringComparison.OrdinalIgnoreCase))
                r.OriginalTitle = orig;
            string poster = BuildTmdbImageUrl(JsonHelper.Str(d, "poster_path"), imageBase);
            if (!string.IsNullOrEmpty(poster)) r.Img = poster;
            var btc = JsonHelper.Dict(d, "belongs_to_collection");
            if (btc != null)
            {
                string cn = JsonHelper.Str(btc, "name").Trim();
                if (!string.IsNullOrEmpty(cn)) r.CollectionName = cn;
            }
        }

        public List<MetaSearchResult> ParseDoubanSuggestJson(string txt)
        {
            var list = new List<MetaSearchResult>();
            if (string.IsNullOrWhiteSpace(txt) || !txt.TrimStart().StartsWith("[")) return list;
            var arr = CreateJson().Deserialize<object[]>(txt);
            if (arr == null) return list;
            foreach (var o in arr)
            {
                var it = o as Dictionary<string, object>;
                if (it == null) continue;
                string tt = JsonHelper.Str(it, "type").ToLowerInvariant();
                if (tt != "movie" && tt != "tv") continue;
                string id = JsonHelper.Str(it, "id").Trim();
                string title = JsonHelper.Str(it, "title").Trim();
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) continue;
                string img = JsonHelper.Str(it, "img").Trim();
                if (IsPlaceholderPosterUrl(img)) img = "";
                int? year = null;
                int yv;
                if (int.TryParse(JsonHelper.Str(it, "year").Trim(), out yv)) year = yv;
                list.Add(new MetaSearchResult
                {
                    Id = id,
                    Title = title,
                    OriginalTitle = JsonHelper.Str(it, "sub_title").Trim(),
                    Year = year,
                    Img = img,
                    IsTv = tt == "tv",
                    Source = "douban"
                });
            }
            return list;
        }

        private async Task<List<MetaSearchResult>> SearchDoubanSuggestAsync(string query, CancellationToken ct)
        {
            if (!await _suggest.WaitDoubanSlotAsync(ct).ConfigureAwait(false)) return new List<MetaSearchResult>();
            string url = "https://movie.douban.com/j/subject_suggest?q=" + Uri.EscapeDataString(query);
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
                req.Headers.TryAddWithoutValidation("Referer", "https://movie.douban.com/");
                req.Headers.TryAddWithoutValidation("Accept", "application/json");
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    _suggest.Record(res);
                    if (!res.IsSuccessStatusCode) return new List<MetaSearchResult>();
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParseDoubanSuggestJson(txt);
                }
            }
        }

        public void ClearSessionMemo()
        {
            _sessionMemo = null;
        }

        internal void BeginSessionMemo()
        {
            ClearSessionMemo();
            _sessionMemo = new ConcurrentDictionary<string, List<MetaSearchResult>>(StringComparer.Ordinal);
        }

        // Scoring, cross-language fusion and detail lookups all mutate candidates.
        private static List<MetaSearchResult> CopyResults(List<MetaSearchResult> rows)
        {
            return rows.ConvertAll(r => new MetaSearchResult
            {
                Id = r.Id, Title = r.Title, OriginalTitle = r.OriginalTitle, Year = r.Year,
                Img = r.Img, IsTv = r.IsTv, Rating = r.Rating, RatingCount = r.RatingCount,
                EpisodesCount = r.EpisodesCount, Intro = r.Intro, Source = r.Source,
                CollectionName = r.CollectionName, Genres = new List<string>(r.Genres),
                Countries = new List<string>(r.Countries), Directors = new List<string>(r.Directors),
                Actors = new List<string>(r.Actors), Durations = new List<string>(r.Durations)
            });
        }

        private async Task<List<MetaSearchResult>> QueryAsync(string key,
            Func<Task<List<MetaSearchResult>>> fetch, CancellationToken ct)
        {
            var memo = _sessionMemo;
            var gate = memo == null ? null : LockFor(_queryLocks, key);
            if (gate != null) await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                List<MetaSearchResult> rows;
                if (memo != null && memo.TryGetValue(key, out rows)) return CopyResults(rows);
                rows = await fetch().ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (memo != null && rows.Count != 0)
                {
                    var snapshot = CopyResults(rows);
                    lock (memo)
                    {
                        if (memo.Count >= 512) memo.Clear();
                        memo[key] = snapshot;
                    }
                }
                return rows;
            }
            catch
            {
                ct.ThrowIfCancellationRequested();
                return new List<MetaSearchResult>();
            }
            finally { if (gate != null) gate.Release(); }
        }

        public async Task<List<MetaSearchResult>> SearchAsync(string query, CancellationToken ct = default(CancellationToken), string altTitle = "")
        {
            var cfg = _store.Config;
            string tmdbKey = (cfg.TmdbApiKey ?? "").Trim();
            bool useTmdb = cfg.PreferTmdbScraper && !string.IsNullOrEmpty(tmdbKey);
            var variants = BuildQueryVariants(query, altTitle);
            var collected = new List<MetaSearchResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<List<MetaSearchResult>> absorb = delegate(List<MetaSearchResult> items)
            {
                foreach (var r in items)
                {
                    string k = r.Source + ":" + r.Id + ":" + MediaParser.NormalizeKey(r.Title);
                    if (seen.Add(k)) collected.Add(r);
                }
            };

            foreach (var q in variants)
            {
                ct.ThrowIfCancellationRequested();
                bool needCrossLangEnrich = !MediaParser.HasCjk(q) || !string.IsNullOrWhiteSpace(altTitle);

                Func<bool> strongHit = () => collected.Any(r =>
                    TitleSimilarity(query, altTitle, r.Title, r.OriginalTitle) >= 0.78);
                if (useTmdb)
                {
                    string apiBase = cfg.TmdbApiBase, imageBase = cfg.TmdbImageBase;
                    string key = string.Join("\n", "tmdb", apiBase, imageBase, tmdbKey, q);
                    absorb(await QueryAsync(key, () => SearchTmdbAsync(q, tmdbKey, apiBase, imageBase, ct), ct).ConfigureAwait(false));
                    if (strongHit()) return collected;
                }

                // Start independent providers together, then apply the original gates in order.
                var rexxar = QueryAsync("rexxar:" + q, () => SearchDoubanAsync(q, ct), ct);
                Func<Task<List<MetaSearchResult>>> suggest = () =>
                    QueryAsync("suggest:" + q, () => SearchDoubanSuggestAsync(q, ct), ct);
                Func<Task<List<MetaSearchResult>>> maoyan = () =>
                    QueryAsync("maoyan:" + q, () => SearchMaoyanAsync(q, ct), ct);
                var batch = useTmdb ? null : await Task.WhenAll(rexxar, suggest(), maoyan()).ConfigureAwait(false);
                var douban = batch == null ? await rexxar.ConfigureAwait(false) : batch[0];
                absorb(douban);
                if (douban.Count == 0 || needCrossLangEnrich || !strongHit())
                    absorb(batch == null ? await suggest().ConfigureAwait(false) : batch[1]);
                if (douban.Count == 0 || needCrossLangEnrich || !strongHit())
                    absorb(batch == null ? await maoyan().ConfigureAwait(false) : batch[2]);

                CrossEnrichOriginalTitles(collected);

                if (strongHit()) return collected;

                // Tier 3: WMDB fallback only if earlier tiers produced no results for this query
                if (collected.Count == 0)
                {
                    absorb(await QueryAsync("wmdb:" + q, () => SearchWmdbAsync(q, ct), ct).ConfigureAwait(false));
                    CrossEnrichOriginalTitles(collected);
                }
            }
            return collected;
        }

        private static void CrossEnrichOriginalTitles(List<MetaSearchResult> list)
        {
            // Map (normTitle, year) and (normTitle) -> originalTitle from Maoyan/WMDB/Suggest
            var origByTitleYear = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var origByTitle = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in list)
            {
                if (string.IsNullOrWhiteSpace(r.OriginalTitle)) continue;
                string nt = MediaParser.NormalizeKey(StripSeasonSuffix(r.Title));
                if (nt.Length == 0) continue;
                if (r.Year.HasValue)
                {
                    string ty = nt + ":" + r.Year.Value;
                    if (!origByTitleYear.ContainsKey(ty)) origByTitleYear[ty] = r.OriginalTitle;
                }
                if (!origByTitle.ContainsKey(nt)) origByTitle[nt] = r.OriginalTitle;
            }

            foreach (var r in list)
            {
                if (!string.IsNullOrWhiteSpace(r.OriginalTitle)) continue;
                string nt = MediaParser.NormalizeKey(StripSeasonSuffix(r.Title));
                if (nt.Length == 0) continue;
                string found;
                if (r.Year.HasValue && origByTitleYear.TryGetValue(nt + ":" + r.Year.Value, out found))
                {
                    r.OriginalTitle = found;
                }
                else if (origByTitle.TryGetValue(nt, out found))
                {
                    r.OriginalTitle = found;
                }
            }
        }

        // Separate hosts: subject_suggest remains available during a Rexxar cooldown.
        private sealed class DoubanLimiter
        {
            private readonly SemaphoreSlim _slot = new SemaphoreSlim(1, 1);
            private readonly object _sync = new object();
            private long _lastDoubanAt;
            private long _doubanBlockedUntil;
            private int _interval = 360;

            public async Task<bool> WaitDoubanSlotAsync(CancellationToken ct)
            {
                await _slot.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        int delay;
                        lock (_sync)
                        {
                            long now = JsonHelper.NowMs();
                            if (now < _doubanBlockedUntil) return false;
                            long wait = _lastDoubanAt + _interval - now;
                            if (wait <= 0)
                            {
                                _lastDoubanAt = now;
                                return true;
                            }
                            delay = (int)Math.Min(wait, _interval);
                        }
                        await Task.Delay(delay, ct).ConfigureAwait(false);
                    }
                }
                finally { _slot.Release(); }
            }

            public void Record(HttpResponseMessage response, bool retry = false)
            {
                lock (_sync)
                {
                    long now = JsonHelper.NowMs();
                    int code = (int)response.StatusCode;
                    if (code == 403 || code == 429)
                    {
                        _interval = 950;
                        _doubanBlockedUntil = Math.Max(_doubanBlockedUntil, now + (retry ? 1600 : 20000));
                    }
                    else if (response.IsSuccessStatusCode && now >= _doubanBlockedUntil)
                        _interval = 360;
                }
            }
        }

        private static string UpgradeDoubanPosterUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            return Regex.Replace(url, @"/h/\d+/", "/h/800/");
        }

        private async Task<List<MetaSearchResult>> SearchDoubanAsync(string query, CancellationToken ct)
        {
            var outList = new List<MetaSearchResult>();
            string url = "https://m.douban.com/rexxar/api/v2/search?q=" + Uri.EscapeDataString(query) + "&count=12";

            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!await _rexxar.WaitDoubanSlotAsync(ct).ConfigureAwait(false)) return outList;
                using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
                    req.Headers.TryAddWithoutValidation("Referer", "https://m.douban.com/search/");
                    req.Headers.TryAddWithoutValidation("Accept", "application/json");
                    using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        _rexxar.Record(res, attempt == 0);
                        int code = (int)res.StatusCode;
                        if (code == 403 || code == 429)
                        {
                            if (attempt == 0)
                            {
                                await Task.Delay(1600, ct).ConfigureAwait(false);
                                continue;
                            }
                            return outList;
                        }
                        if (!res.IsSuccessStatusCode) return outList;

                        string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var json = CreateJson().DeserializeObject(txt) as Dictionary<string, object>;
                        var subj = JsonHelper.Dict(json, "subjects");
                        foreach (var o in JsonHelper.List(subj, "items"))
                        {
                            var it = o as Dictionary<string, object>;
                            if (it == null) continue;
                            string tt = JsonHelper.Str(it, "target_type");
                            if (tt != "movie" && tt != "tv") continue;
                            var target = JsonHelper.Dict(it, "target");
                            if (target == null) continue;
                            var rating = JsonHelper.Dict(target, "rating");
                            string rawCover = JsonHelper.Str(target, "cover_url");
                            var r = new MetaSearchResult
                            {
                                Id = JsonHelper.Str(target, "id"),
                                Title = JsonHelper.Str(target, "title"),
                                Year = JsonHelper.NullableInt(target, "year"),
                                Intro = JsonHelper.Str(target, "intro").Trim(),
                                Img = UpgradeDoubanPosterUrl(rawCover),
                                IsTv = tt == "tv",
                                Rating = JsonHelper.Double(rating, "value"),
                                RatingCount = JsonHelper.Int(rating, "count"),
                                EpisodesCount = JsonHelper.Int(target, "episodes_count"),
                                Source = "douban"
                            };
                            ParseCardSubtitle(JsonHelper.Str(target, "card_subtitle"), r);
                            outList.Add(r);
                        }
                        return outList;
                    }
                }
            }
            return outList;
        }

        private async Task<bool> EnrichDoubanDetailAsync(MetaSearchResult r, CancellationToken ct)
        {
            if (r == null || r.Source != "douban" || string.IsNullOrEmpty(r.Id)) return false;
            try
            {
                if (!await _rexxar.WaitDoubanSlotAsync(ct).ConfigureAwait(false)) return false;
                string endpoint = r.IsTv ? "tv" : "movie";
                string url = "https://m.douban.com/rexxar/api/v2/" + endpoint + "/" + Uri.EscapeDataString(r.Id);
                using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
                    req.Headers.TryAddWithoutValidation("Referer", "https://m.douban.com/movie/subject/" + r.Id + "/");
                    req.Headers.TryAddWithoutValidation("Accept", "application/json");
                    using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        _rexxar.Record(res);
                        if (!res.IsSuccessStatusCode) return false;
                        string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var d = CreateJson().DeserializeObject(txt) as Dictionary<string, object>;
                        if (d == null || d.Count == 0) return false;

                        string intro = JsonHelper.Str(d, "intro").Trim();
                        if (!string.IsNullOrEmpty(intro)) r.Intro = intro;

                        string orig = JsonHelper.Str(d, "original_title").Trim();
                        if (!string.IsNullOrEmpty(orig)) r.OriginalTitle = orig;

                        var pic = JsonHelper.Dict(d, "pic");
                        string largePic = JsonHelper.Str(pic, "large");
                        if (!string.IsNullOrEmpty(largePic)) r.Img = largePic;

                        var genres = JsonHelper.StrList(d, "genres");
                        if (genres.Count > 0) r.Genres = genres;
                        var countries = JsonHelper.StrList(d, "countries");
                        if (countries.Count > 0) r.Countries = countries;
                        var durs = JsonHelper.StrList(d, "durations");
                        if (durs.Count > 0) r.Durations = durs;

                        int eps = JsonHelper.Int(d, "episodes_count");
                        if (eps > 0) r.EpisodesCount = eps;

                        var dirs = ExtractDoubanPeople(JsonHelper.List(d, "directors"), 5);
                        if (dirs.Count > 0) r.Directors = dirs;
                        var acts = ExtractDoubanPeople(JsonHelper.List(d, "actors"), 12);
                        if (acts.Count > 0) r.Actors = acts;
                        return true;
                    }
                }
            }
            catch { ct.ThrowIfCancellationRequested(); return false; }
        }

        private static List<string> ExtractDoubanPeople(List<object> arr, int max)
        {
            var outList = new List<string>();
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string name = JsonHelper.Str(d, "name").Trim();
                if (name.Length > 0 && outList.Count < max) outList.Add(name);
            }
            return outList;
        }

        private async Task<List<MetaSearchResult>> SearchMaoyanAsync(string query, CancellationToken ct)
        {
            var outList = new List<MetaSearchResult>();
            string url = "https://m.maoyan.com/ajax/search?kw=" + Uri.EscapeDataString(query) + "&cityId=1&stype=-1";
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
                req.Headers.TryAddWithoutValidation("Referer", "https://m.maoyan.com/");
                req.Headers.TryAddWithoutValidation("Accept", "application/json");
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) return outList;
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var json = CreateJson().DeserializeObject(txt) as Dictionary<string, object>;
                    var movies = JsonHelper.Dict(json, "movies");
                    foreach (var o in JsonHelper.List(movies, "list"))
                    {
                        var m = o as Dictionary<string, object>;
                        if (m == null) continue;
                        string nm = JsonHelper.Str(m, "nm").Trim();
                        if (string.IsNullOrEmpty(nm)) continue;

                        string img = JsonHelper.Str(m, "img").Replace("/w.h/", "/464.644/");
                        int? yr = null;
                        string rt = JsonHelper.Str(m, "rt", JsonHelper.Str(m, "pubDesc"));
                        Match ym = Regex.Match(rt, @"(19|20)\d{2}");
                        if (ym.Success) yr = int.Parse(ym.Value);

                        int dur = JsonHelper.Int(m, "dur");
                        string pubDesc = JsonHelper.Str(m, "pubDesc");
                        bool isTv = pubDesc.Contains("开播") || JsonHelper.Int(m, "type") == 2 || Regex.IsMatch(nm, @"第[一二三四五六七八九十\d]+季");

                        var r = new MetaSearchResult
                        {
                            Id = "my_" + JsonHelper.Str(m, "id"),
                            Title = nm,
                            OriginalTitle = JsonHelper.Str(m, "enm"),
                            Year = yr,
                            Img = img,
                            IsTv = isTv,
                            Rating = JsonHelper.Double(m, "sc"),
                            Source = "maoyan"
                        };
                        if (dur > 0) r.Durations.Add(dur + "分钟");
                        foreach (var g in JsonHelper.Str(m, "cat").Split(new[] { ',', '，', '/' }, StringSplitOptions.RemoveEmptyEntries))
                            r.Genres.Add(g.Trim());
                        foreach (var c in JsonHelper.Str(m, "fra").Split(new[] { ',', '，', '/' }, StringSplitOptions.RemoveEmptyEntries))
                            r.Countries.Add(c.Trim());
                        foreach (var d in JsonHelper.Str(m, "dir").Split(new[] { ',', '，', '/' }, StringSplitOptions.RemoveEmptyEntries))
                            if (r.Directors.Count < 5) r.Directors.Add(d.Trim());
                        foreach (var a in JsonHelper.Str(m, "star").Split(new[] { ',', '，', '/' }, StringSplitOptions.RemoveEmptyEntries))
                            if (r.Actors.Count < 10) r.Actors.Add(a.Trim());
                        outList.Add(r);
                    }
                }
            }
            return outList;
        }

        private static void ParseCardSubtitle(string card, MetaSearchResult r)
        {
            if (string.IsNullOrWhiteSpace(card)) return;
            var parts = card.Split(new[] { " / " }, StringSplitOptions.None);
            if (parts.Length > 0)
                foreach (var x in parts[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) r.Countries.Add(x);
            if (parts.Length > 1)
                foreach (var x in parts[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) r.Genres.Add(x);
            if (parts.Length > 2)
                foreach (var x in parts[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) r.Directors.Add(x);
            if (parts.Length > 3)
                foreach (var x in parts[3].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) r.Actors.Add(x);
        }

        private async Task<List<MetaSearchResult>> SearchWmdbAsync(string query, CancellationToken ct)
        {
            await _wmdbSlot.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                long wait = _lastWmdbAt + 3500 - JsonHelper.NowMs();
                if (wait > 0) await Task.Delay((int)wait, ct).ConfigureAwait(false);
                _lastWmdbAt = JsonHelper.NowMs();
            }
            finally { _wmdbSlot.Release(); }

            var outList = new List<MetaSearchResult>();
            string url = "https://api.wmdb.tv/api/v1/movie/search?q=" + Uri.EscapeDataString(query) + "&limit=8";
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
                req.Headers.TryAddWithoutValidation("Referer", "https://wmdb.tv/");
                using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) return outList;
                    string txt = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    object parsed = CreateJson().DeserializeObject(txt);
                    var itemsArr = new List<object>();
                    if (parsed is object[]) itemsArr.AddRange((object[])parsed);
                    else if (parsed is Dictionary<string, object>)
                        itemsArr.AddRange(JsonHelper.List(parsed as Dictionary<string, object>, "data"));

                    foreach (var o in itemsArr)
                    {
                        var it = o as Dictionary<string, object>;
                        if (it == null) continue;
                        var dataList = JsonHelper.List(it, "data");
                        var data = dataList.Count > 0 ? dataList[0] as Dictionary<string, object> : null;
                        if (data == null) continue;

                        int? yr = null;
                        var ym = Regex.Match(JsonHelper.Str(it, "year"), @"(19|20)\d{2}");
                        if (ym.Success) yr = int.Parse(ym.Value);

                        int dur = JsonHelper.Int(it, "duration");
                        var r = new MetaSearchResult
                        {
                            Id = JsonHelper.Str(it, "doubanId", JsonHelper.Str(it, "imdbId")),
                            Title = JsonHelper.Str(data, "name", JsonHelper.Str(it, "originalName")),
                            OriginalTitle = JsonHelper.Str(it, "originalName"),
                            Year = yr,
                            Img = JsonHelper.Str(data, "poster"),
                            IsTv = JsonHelper.Str(it, "type") == "TVSeries",
                            Rating = JsonHelper.Double(it, "doubanRating"),
                            RatingCount = JsonHelper.Int(it, "doubanVotes"),
                            EpisodesCount = JsonHelper.Int(it, "episodes"),
                            Intro = JsonHelper.Str(data, "description").Trim(),
                            Source = "wmdb"
                        };
                        if (dur > 0) r.Durations.Add((int)Math.Round(dur / 60.0) + "分钟");
                        foreach (var g in JsonHelper.Str(data, "genre").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                            r.Genres.Add(g.Trim());
                        foreach (var c in JsonHelper.Str(data, "country").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                            r.Countries.Add(c.Trim());
                        foreach (var name in FlattenWmdbNames(JsonHelper.List(it, "director"))) r.Directors.Add(name);
                        foreach (var name in FlattenWmdbNames(JsonHelper.List(it, "actor"))) r.Actors.Add(name);
                        outList.Add(r);
                    }
                }
            }
            return outList;
        }

        private static List<string> FlattenWmdbNames(List<object> entries)
        {
            var r = new List<string>();
            foreach (var o in entries)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                foreach (var inner in JsonHelper.List(d, "data"))
                {
                    string name = JsonHelper.Str(inner as Dictionary<string, object>, "name");
                    if (name.Length > 0 && r.Count < 14) r.Add(name);
                }
            }
            return r;
        }

        public static double TitleSimilarity(string localTitle, string altTitle, string candTitle, string candOrig)
        {
            var localVars = new List<string>();
            string l1 = StripSeasonSuffix(localTitle);
            string l1Exp = ExpandChineseAlias(l1);
            string l2 = StripSeasonSuffix(altTitle);
            if (l1.Length > 0) localVars.Add(l1);
            if (l1Exp.Length > 0 && l1Exp != l1) localVars.Add(l1Exp);
            if (l2.Length > 0 && l2 != l1) localVars.Add(l2);

            var candVars = new List<string>();
            string c1 = StripSeasonSuffix(candTitle);
            string c2 = StripSeasonSuffix(candOrig);
            if (c1.Length > 0) candVars.Add(c1);
            if (c2.Length > 0 && c2 != c1) candVars.Add(c2);

            double best = 0;
            foreach (var a in localVars)
            {
                foreach (var b in candVars)
                {
                    double s = PairSimilarity(a, b);
                    if (s > best) best = s;
                }
            }
            return best;
        }

        private static double PairSimilarity(string aRaw, string bRaw)
        {
            string a = MediaParser.NormalizeKey(aRaw);
            string b = MediaParser.NormalizeKey(bRaw);
            if (a.Length == 0 || b.Length == 0) return 0;
            if (a == b) return 1.0;

            bool aShortAscii = a.Length <= 5 && a.All(delegate(char ch) { return (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'); });
            bool bShortAscii = b.Length <= 5 && b.All(delegate(char ch) { return (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'); });
            if ((aShortAscii && MediaParser.HasCjk(b)) || (bShortAscii && MediaParser.HasCjk(a)))
                return 0;

            if (a.Contains(b) || b.Contains(a))
            {
                double ratio = (double)Math.Min(a.Length, b.Length) / Math.Max(a.Length, b.Length);
                return 0.62 + 0.35 * ratio;
            }

            if (MediaParser.HasCjk(a) && MediaParser.HasCjk(b))
            {
                string sh = a.Length <= b.Length ? a : b;
                string lo = a.Length <= b.Length ? b : a;
                if (sh.Length >= 3 && IsSubsequence(sh, lo))
                {
                    double ratio = (double)sh.Length / lo.Length;
                    if (ratio >= 0.45) return 0.55 + 0.35 * ratio;
                }
                return DiceBigram(a, b);
            }

            var stop = new HashSet<string> { "the", "a", "an", "of", "in", "on", "to", "and", "or", "at", "for" };
            var wa = new HashSet<string>();
            foreach (Match m in Regex.Matches((aRaw ?? "").ToLowerInvariant(), @"[a-z0-9]+"))
                if (!stop.Contains(m.Value)) wa.Add(m.Value);
            var wb = new HashSet<string>();
            foreach (Match m in Regex.Matches((bRaw ?? "").ToLowerInvariant(), @"[a-z0-9]+"))
                if (!stop.Contains(m.Value)) wb.Add(m.Value);
            if (wa.Count == 0 || wb.Count == 0) return DiceBigram(a, b);

            int inter = 0;
            foreach (var w in wa) if (wb.Contains(w)) inter++;
            int union = wa.Count + wb.Count - inter;
            return union > 0 ? (double)inter / union : 0;
        }

        private static bool IsSubsequence(string sh, string lo)
        {
            int i = 0;
            for (int j = 0; j < lo.Length && i < sh.Length; j++)
                if (lo[j] == sh[i]) i++;
            return i == sh.Length;
        }

        private static double DiceBigram(string a, string b)
        {
            if (a.Length < 2 || b.Length < 2) return a == b ? 1.0 : 0.0;
            var map = new Dictionary<string, int>();
            for (int i = 0; i < a.Length - 1; i++)
            {
                string g = a.Substring(i, 2);
                int c;
                map.TryGetValue(g, out c);
                map[g] = c + 1;
            }
            int overlap = 0;
            for (int i = 0; i < b.Length - 1; i++)
            {
                string g = b.Substring(i, 2);
                int c;
                if (map.TryGetValue(g, out c) && c > 0)
                {
                    overlap++;
                    map[g] = c - 1;
                }
            }
            return (2.0 * overlap) / ((a.Length - 1) + (b.Length - 1));
        }

        public static string StripSeasonSuffix(string s)
        {
            return Regex.Replace((s ?? "").Trim(), @"[\s·:：\-]*(?:第\s*(?:\d{1,2}|[一二三四五六七八九十]+)\s*季|Season\s*\d{1,2}|S0?\d{1,2})$", "", RegexOptions.IgnoreCase).Trim();
        }

        public static bool IsMetaConsistentWithLocal(MediaItem item, MediaMeta meta)
        {
            if (item == null || meta == null) return false;
            string local = !string.IsNullOrWhiteSpace(item.RawTitle) ? item.RawTitle : item.Title;
            if (MediaParser.HasCjk(local) && !MediaParser.HasCjk(meta.Title))
            {
                double enSim = !string.IsNullOrEmpty(item.AltTitle) ? PairSimilarity(item.AltTitle, meta.Title) : 0;
                if (enSim < 0.80) return false;
            }

            double sim = TitleSimilarity(local, item.AltTitle, meta.Title, meta.OriginalTitle);
            if (sim < 0.42)
            {
                // Allow verified masked Quark titles (e.g. 是A首A / 是II相 -> 是，首相) when year aligns tightly
                bool maskOk = MatchesWildcardMask(local, meta.Title)
                    && item.Year.HasValue && meta.Year.HasValue
                    && Math.Abs(item.Year.Value - meta.Year.Value) <= 2;
                if (!maskOk) return false;
                sim = 0.84;
            }

            // Purge stale remake/adaptation mismatches (e.g. 钢之炼金术师 2003 wrongly holding 钢之炼金术师FA 2009!)
            if (item.Year.HasValue && meta.Year.HasValue && Math.Abs(item.Year.Value - meta.Year.Value) >= 5 && sim < 0.96)
                return false;
            return true;
        }

        private static double EffectiveSimilarity(MediaItem item, MetaSearchResult c, bool hasConsensus)
        {
            string local = !string.IsNullOrWhiteSpace(item.RawTitle) ? item.RawTitle : item.Title;
            double sim = TitleSimilarity(local, item.AltTitle, c.Title, c.OriginalTitle);

            // Anchored wildcard mask match for Quark obfuscated titles (e.g. 是A首A (1987) -> 是，首相 第二季 (1987))
            if (sim < 0.80 && MatchesWildcardMask(local, c.Title))
            {
                bool wantTv = item.Kind == "tv";
                if (c.IsTv == wantTv && item.Year.HasValue && c.Year.HasValue && Math.Abs(item.Year.Value - c.Year.Value) <= 1)
                {
                    sim = Math.Max(sim, 0.84);
                }
            }

            // Cross-engine homophone consensus (e.g. `澳德塞` 2026 where BOTH Douban & Maoyan agree on `奥德赛` 2026)
            if (sim < 0.72 && hasConsensus && MediaParser.HasCjk(local) && MediaParser.HasCjk(c.Title))
            {
                string na = MediaParser.NormalizeKey(local);
                string nb = MediaParser.NormalizeKey(StripSeasonSuffix(c.Title));
                bool wantTv = item.Kind == "tv";
                if (c.IsTv == wantTv && item.Year.HasValue && c.Year.HasValue && item.Year.Value == c.Year.Value &&
                    na.Length >= 2 && na.Length <= 8 && Math.Abs(na.Length - nb.Length) <= 1)
                {
                    sim = Math.Max(sim, 0.78);
                }
            }
            return sim;
        }

        private static int ScoreCandidate(MediaItem item, MetaSearchResult c, bool hasConsensus)
        {
            string local = !string.IsNullOrWhiteSpace(item.RawTitle) ? item.RawTitle : item.Title;
            if (MediaParser.HasCjk(local) && !MediaParser.HasCjk(c.Title))
            {
                double enSim = !string.IsNullOrEmpty(item.AltTitle) ? PairSimilarity(item.AltTitle, c.Title) : 0;
                if (enSim < 0.80) return -500;
            }
            double sim = EffectiveSimilarity(item, c, hasConsensus);
            if (sim < 0.35) return -500;

            int sc = (int)Math.Round(sim * 85.0);
            bool wantTv = item.Kind == "tv";
            sc += (c.IsTv == wantTv) ? 20 : -12;
            if (item.Year.HasValue && c.Year.HasValue)
            {
                int diff = Math.Abs(item.Year.Value - c.Year.Value);
                if (diff == 0) sc += 35;
                else if (diff == 1) sc += 18;
                else if (diff > 3) sc -= Math.Min(45, diff * 6);
            }
            if (!string.IsNullOrEmpty(c.Img) && !IsPlaceholderPosterUrl(c.Img)) sc += 6;
            if (c.Rating > 0) sc += 4;
            if (c.Source == "tmdb") sc += 10;
            else if (c.Source == "douban") sc += 8;
            return sc;
        }

        private static HashSet<string> FindCrossEngineConsensusKeys(List<MetaSearchResult> results)
        {
            var doubanKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var maoyanKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in results)
            {
                if (!r.Year.HasValue) continue;
                string k = MediaParser.NormalizeKey(StripSeasonSuffix(r.Title)) + ":" + r.Year.Value;
                if (r.Source == "douban") doubanKeys.Add(k);
                else if (r.Source == "maoyan") maoyanKeys.Add(k);
            }
            doubanKeys.IntersectWith(maoyanKeys);
            return doubanKeys;
        }

        public async Task<bool> MatchAndApplyAsync(MediaItem item, CancellationToken ct = default(CancellationToken), bool fastBatchMode = false)
        {
            ct.ThrowIfCancellationRequested();
            if (fastBatchMode && item.ManualLocked) return false;
            string queryTitle = !string.IsNullOrWhiteSpace(item.RawTitle) ? item.RawTitle : item.Title;
            var results = await SearchAsync(queryTitle, ct, item.AltTitle).ConfigureAwait(false);
            if (results.Count == 0 && !string.IsNullOrWhiteSpace(item.AltTitle))
                results = await SearchAsync(item.AltTitle, ct).ConfigureAwait(false);
            if (results.Count == 0) return false;

            var consensusKeys = FindCrossEngineConsensusKeys(results);

            MetaSearchResult best;
            int bestScore;
            double bestSim;
            PickBestCandidate(item, results, consensusKeys, out best, out bestScore, out bestSim);

            var verified = new HashSet<MetaSearchResult>();
            // Pre-score fallback: if Douban search omitted `original_title` and Maoyan didn't cover it,
            // inspect top 2 year-matching Douban candidates' detail to verify their real `original_title`!
            if ((best == null || bestScore < 58 || bestSim < 0.42) && (!MediaParser.HasCjk(queryTitle) || !string.IsNullOrWhiteSpace(item.AltTitle)))
            {
                var doubanToVerify = results
                    .Where(delegate(MetaSearchResult r) { return r.Source == "douban" && string.IsNullOrWhiteSpace(r.OriginalTitle); })
                    .OrderBy(delegate(MetaSearchResult r)
                    {
                        int yDiff = (item.Year.HasValue && r.Year.HasValue) ? Math.Abs(item.Year.Value - r.Year.Value) : 50;
                        int kindPen = (r.IsTv == (item.Kind == "tv")) ? 0 : 20;
                        return yDiff + kindPen;
                    })
                    .Take(2)
                    .ToList();

                foreach (var dc in doubanToVerify)
                {
                    if (await EnrichDoubanDetailAsync(dc, ct).ConfigureAwait(false)) verified.Add(dc);
                }
                if (doubanToVerify.Count > 0)
                {
                    PickBestCandidate(item, results, consensusKeys, out best, out bestScore, out bestSim);
                }
            }

            if (best == null || bestScore < 58 || bestSim < 0.42) return false;

            bool skipDetail = verified.Contains(best) || (fastBatchMode && HasCompleteDoubanCard(best));
            return await ApplyResultAsync(item, best, ct, best.Img, skipDetail, true, fastBatchMode).ConfigureAwait(false);
        }

        private static void PickBestCandidate(
            MediaItem item,
            List<MetaSearchResult> results,
            HashSet<string> consensusKeys,
            out MetaSearchResult best,
            out int bestScore,
            out double bestSim)
        {
            best = null;
            bestScore = int.MinValue;
            bestSim = 0;

            var doubanEarliest = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var maoyanLatest = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in results)
            {
                if (!r.Year.HasValue) continue;
                string k = MediaParser.NormalizeKey(StripSeasonSuffix(r.Title)) + "|" + r.IsTv;
                if (r.Source == "douban")
                {
                    int cur;
                    if (!doubanEarliest.TryGetValue(k, out cur) || r.Year.Value < cur)
                        doubanEarliest[k] = r.Year.Value;
                }
                else if (r.Source == "maoyan")
                {
                    int cur;
                    if (!maoyanLatest.TryGetValue(k, out cur) || r.Year.Value > cur)
                        maoyanLatest[k] = r.Year.Value;
                }
            }

            foreach (var c in results)
            {
                string ck = c.Year.HasValue ? (MediaParser.NormalizeKey(StripSeasonSuffix(c.Title)) + ":" + c.Year.Value) : "";
                bool hasConsensus = ck.Length > 0 && consensusKeys.Contains(ck);
                int sc = ScoreCandidate(item, c, hasConsensus);
                if (!item.Year.HasValue && c.Year.HasValue && sc > -100)
                {
                    string mk = MediaParser.NormalizeKey(StripSeasonSuffix(c.Title)) + "|" + c.IsTv;
                    int dMin, mMax;
                    if (c.Source == "douban" && maoyanLatest.TryGetValue(mk, out mMax) && mMax > c.Year.Value)
                        sc += 25;
                    else if (c.Source == "maoyan" && doubanEarliest.TryGetValue(mk, out dMin) && dMin < c.Year.Value)
                        sc -= 25;
                }
                if (sc > bestScore)
                {
                    bestScore = sc;
                    best = c;
                    bestSim = EffectiveSimilarity(item, c, hasConsensus);
                }
            }
        }

        private static bool HasCompleteDoubanCard(MetaSearchResult r)
        {
            return r.Source == "douban" && !string.IsNullOrWhiteSpace(r.Id) &&
                !string.IsNullOrWhiteSpace(r.Title) && r.Year.HasValue &&
                !string.IsNullOrWhiteSpace(r.Intro) && r.Genres.Count > 0 && r.Countries.Count > 0 &&
                r.Directors.Count > 0 && r.Actors.Count > 0 && (!r.IsTv || r.EpisodesCount > 0) &&
                IsRemotePoster(r.Img) && Regex.IsMatch(r.Img, @"/(h/([89]\d{2}|\d{4,})|large|l_ratio|raw|original)/", RegexOptions.IgnoreCase);
        }

        public Task ApplySearchResultAsync(MediaItem item, MetaSearchResult r, CancellationToken ct = default(CancellationToken), string fallbackImg = "")
        {
            return ApplyResultAsync(item, r, ct, fallbackImg, false, false, false);
        }

        private async Task<bool> ApplyResultAsync(MediaItem item, MetaSearchResult r, CancellationToken ct,
            string fallbackImg, bool skipDetail, bool automatic, bool fastBatchMode)
        {
            string localCover = "";
            if (r.Source == "tmdb" && (automatic || r.Actors.Count == 0 || string.IsNullOrEmpty(r.Intro) || string.IsNullOrEmpty(r.CollectionName)))
            {
                string initial = r.Img;
                var detail = EnrichTmdbDetailAsync(r, ct);
                var cover = DownloadCoverCoreAsync(r.Id, initial, ct, detail, r);
                await Task.WhenAll(detail, cover).ConfigureAwait(false);
                localCover = await cover.ConfigureAwait(false);
            }
            else if (r.Source == "douban" && !skipDetail && (automatic || string.IsNullOrEmpty(r.Intro)))
            {
                bool loaded = await EnrichDoubanDetailAsync(r, ct).ConfigureAwait(false);
                if (automatic && !loaded && string.IsNullOrEmpty(r.Intro))
                    await EnrichDoubanDetailAsync(r, ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();

            string primaryImg = IsPlaceholderPosterUrl(r.Img) ? "" : (r.Img ?? "");
            string cleanFallback = IsPlaceholderPosterUrl(fallbackImg) ? "" : (fallbackImg ?? "");

            if (string.IsNullOrEmpty(localCover) && !string.IsNullOrEmpty(primaryImg))
                localCover = await DownloadCoverAsync(r.Id, primaryImg, ct).ConfigureAwait(false);
            if (string.IsNullOrEmpty(localCover) && !string.IsNullOrEmpty(cleanFallback) && cleanFallback != primaryImg)
                localCover = await DownloadCoverAsync(r.Id, cleanFallback, ct).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();
            lock (LibraryWriteLock)
            {
                if (fastBatchMode && item.ManualLocked) return false;
                ApplyMetadata(item, r, primaryImg, cleanFallback, localCover);
                return true;
            }
        }

        private static void ApplyMetadata(MediaItem item, MetaSearchResult r, string primaryImg, string cleanFallback, string localCover)
        {
            item.Meta = new MediaMeta
            {
                DoubanId = r.Id,
                IsTv = r.IsTv,
                Title = r.Title,
                OriginalTitle = r.OriginalTitle,
                Year = r.Year ?? item.Year,
                Rating = r.Rating,
                RatingCount = r.RatingCount,
                Genres = new List<string>(r.Genres),
                Countries = new List<string>(r.Countries),
                Intro = r.Intro,
                CoverUrl = primaryImg,
                Cover = string.IsNullOrEmpty(localCover) ? "" : ("/covers/" + Path.GetFileName(localCover)),
                CoverRemote = primaryImg,
                Directors = new List<string>(r.Directors),
                Actors = new List<string>(r.Actors),
                Durations = new List<string>(r.Durations),
                EpisodesCount = r.EpisodesCount,
                DetailLoaded = !string.IsNullOrEmpty(r.Intro) || r.Actors.Count > 0,
                Source = r.Source,
                CollectionName = r.CollectionName ?? ""
            };

            var seasons = new HashSet<int>();
            foreach (var f in item.Files) if (f.Season.HasValue) seasons.Add(f.Season.Value);
            string displayTitle = (item.Kind == "tv" && seasons.Count >= 2)
                ? StripSeasonSuffix(r.Title)
                : r.Title;
            if (!string.IsNullOrWhiteSpace(displayTitle)) item.Title = displayTitle;
            else if (!string.IsNullOrEmpty(r.Title)) item.Title = r.Title;

            if (r.Year.HasValue) item.Year = r.Year;
            if (!string.IsNullOrEmpty(localCover)) item.Cover = "/covers/" + Path.GetFileName(localCover);
            if (!string.IsNullOrEmpty(primaryImg)) item.CoverRemote = primaryImg;
            else if (!string.IsNullOrEmpty(cleanFallback)) item.CoverRemote = cleanFallback;
            else if (IsPlaceholderPosterUrl(item.CoverRemote)) item.CoverRemote = "";
            item.UpdatedAt = JsonHelper.NowMs();
        }

        private static bool IsRemotePoster(string url)
        {
            Uri uri;
            return !IsPlaceholderPosterUrl(url) && Uri.TryCreate(url, UriKind.Absolute, out uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
        }

        internal static string RemotePoster(MediaItem item)
        {
            if (item == null || item.Meta == null) return "";
            if (IsRemotePoster(item.CoverRemote)) return item.CoverRemote;
            if (IsRemotePoster(item.Meta.CoverRemote)) return item.Meta.CoverRemote;
            return IsRemotePoster(item.Meta.CoverUrl) ? item.Meta.CoverUrl : "";
        }

        public async Task<bool> EnsureCoverDownloadedAsync(MediaItem item, CancellationToken ct = default(CancellationToken))
        {
            ct.ThrowIfCancellationRequested();
            string remote = RemotePoster(item);
            if (remote.Length == 0 || item.ManualLocked || !IsMetaConsistentWithLocal(item, item.Meta)) return false;
            var meta = item.Meta;
            string id = string.IsNullOrEmpty(meta.DoubanId) ? item.Id : meta.DoubanId;
            string path = _store.ResolveCoverLocalPath(item);
            if (HasValidCover(path)) return true;
            path = await DownloadCoverAsync(id, remote, ct).ConfigureAwait(false);
            if (string.IsNullOrEmpty(path)) return false;
            ct.ThrowIfCancellationRequested();
            lock (LibraryWriteLock)
            {
                if (item.ManualLocked || item.Meta != meta || RemotePoster(item) != remote) return false;
                item.Cover = meta.Cover = "/covers/" + Path.GetFileName(path);
                item.CoverRemote = meta.CoverRemote = remote;
                item.UpdatedAt = JsonHelper.NowMs();
            }
            return true;
        }

        private static bool HasValidCover(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                byte[] head = new byte[12];
                using (var fs = File.OpenRead(path))
                    return fs.Length >= 1500 && fs.Read(head, 0, head.Length) == head.Length && IsValidImageHeader(head);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public Task<string> DownloadCoverAsync(string id, string url, CancellationToken ct = default(CancellationToken))
        {
            return DownloadCoverCoreAsync(id, url, ct, null, null);
        }

        private async Task<string> DownloadCoverCoreAsync(string id, string url, CancellationToken ct,
            Task detail, MetaSearchResult candidate)
        {
            if (!IsRemotePoster(url)) return "";
            string key = string.IsNullOrEmpty(id) ? "" : Regex.Replace(id, @"[^a-zA-Z0-9_-]", "");
            if (key.Length == 0) key = AppStore.Sha1Short(url, 16);
            string dest = Path.Combine(_store.CoverDir, key + ".jpg");
            var gate = LockFor(CoverLocks, dest);
            await gate.WaitAsync(ct).ConfigureAwait(false);
            string temp = null;
            try
            {
                if (HasValidCover(dest)) return dest;
                byte[] bytes = await FetchCoverAsync(url, ct).ConfigureAwait(false);
                if (detail != null)
                {
                    // Do not publish the search thumbnail under the final ID before detail resolves.
                    await detail.ConfigureAwait(false);
                    if (candidate.Img != url && IsRemotePoster(candidate.Img))
                        bytes = await FetchCoverAsync(candidate.Img, ct).ConfigureAwait(false) ?? bytes;
                }
                if (bytes == null) return "";
                ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(_store.CoverDir);
                temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temp, bytes);
                ct.ThrowIfCancellationRequested();
                bool placed = false;
                for (int attempt = 0; attempt < 4 && !placed; attempt++)
                {
                    try
                    {
                        if (File.Exists(dest)) File.Replace(temp, dest, null);
                        else File.Move(temp, dest);
                        placed = true;
                    }
                    catch (IOException)
                    {
                        if (attempt == 3)
                        {
                            try { File.Copy(temp, dest, true); placed = true; } catch { }
                        }
                        else
                        {
                            try { System.Threading.Thread.Sleep(30 * (attempt + 1)); } catch { }
                        }
                    }
                }
                if (!placed) return HasValidCover(dest) ? dest : "";
                temp = null;
                return dest;
            }
            catch
            {
                ct.ThrowIfCancellationRequested();
                return HasValidCover(dest) ? dest : "";
            }
            finally
            {
                if (temp != null) { try { File.Delete(temp); } catch { } }
                gate.Release();
            }
        }

        private async Task<byte[]> FetchCoverAsync(string url, CancellationToken ct)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", QuarkClient.WEB_UA);
                    if (url.Contains("douban")) req.Headers.TryAddWithoutValidation("Referer", "https://movie.douban.com/");
                    else if (url.Contains("pipi.cn") || url.Contains("meituan")) req.Headers.TryAddWithoutValidation("Referer", "https://m.maoyan.com/");
                    using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        if (!res.IsSuccessStatusCode) return null;
                        byte[] bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        return bytes.Length >= 1500 && IsValidImageHeader(bytes) ? bytes : null;
                    }
                }
            }
            catch
            {
                ct.ThrowIfCancellationRequested();
                return null;
            }
        }
    }
}
