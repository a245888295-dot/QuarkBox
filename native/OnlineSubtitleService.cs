using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public class OnlineSubtitleCandidate
    {
        public string Name = "";
        public string SimpleName = "";
        public string Url = "";
        public string Ext = "srt";
        public string Language = "";
        public string Source = "";
        public double DurationSec;
        public int ApiScore;
        public int Score;
    }

    public class SubtitleTimelineReport
    {
        public int CueCount;
        public double FirstCueSec;
        public double LastCueSec;
        public bool IsValid;
        public List<double> ProbeTimesSec = new List<double>();
    }

    public static class OnlineSubtitleService
    {
        private static readonly HttpClient _directHttp = CreateClient(false);
        private static readonly HttpClient _proxyHttp = CreateClient(true);
        private static readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        private static readonly HashSet<string> AllowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "srt", "ass", "ssa", "vtt"
        };

        private static readonly Regex SeqTokenRe = new Regex(
            @"(?:^|[\s._\-:：\(（\[【])((?:19[6-9]\d|20[0-3]\d)|[2-9]|1\d|(?:II|III|IV|VI|VII|VIII|IX))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ExplicitYearRe = new Regex(
            @"(?:^|[^0-9])(19[2-9]\d|20[0-3]\d)(?:$|[^0-9])",
            RegexOptions.Compiled);

        private static readonly Regex ReleaseGroupRe = new Regex(
            @"-([A-Za-z0-9]{2,14})(?:\.[A-Za-z0-9]{2,4})?$",
            RegexOptions.Compiled);

        private static readonly string[] KnownGroups = new[]
        {
            "SPARKS", "FGT", "HDH", "WIKI", "CMCT", "FRDS", "CHD", "MTEAM", "NTB", "FLUX", "EVO", "RARBG", "YTS", "SWTYBLZ", "AMIABLE", "GECKOS", "HDBITS"
        };

        private static readonly Regex CreditCueRe = new Regex(
            @"(字幕组|伪射手|仅供学习|禁止|严禁|翻译|校对|时间轴|ragbear|subhd|zimuku|shooter|www\.|\.com|\.cn|\.net)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static HttpClient CreateClient(bool useProxy)
        {
            var h = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
                AllowAutoRedirect = true,
                UseProxy = useProxy
            };
            return new HttpClient(h) { Timeout = TimeSpan.FromSeconds(10) };
        }

        private static async Task<byte[]> FetchBytesWithFallbackAsync(
            string url,
            string userAgent,
            string referer,
            string cookie,
            int timeoutMs,
            CancellationToken ct)
        {
            HttpClient[] clients = new[] { _directHttp, _proxyHttp };
            for (int i = 0; i < clients.Length; i++)
            {
                try
                {
                    using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cts.CancelAfter(timeoutMs);
                        using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                        {
                            req.Headers.TryAddWithoutValidation("User-Agent", string.IsNullOrEmpty(userAgent) ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36" : userAgent);
                            if (!string.IsNullOrEmpty(referer)) req.Headers.TryAddWithoutValidation("Referer", referer);
                            if (!string.IsNullOrEmpty(cookie)) req.Headers.TryAddWithoutValidation("Cookie", cookie);
                            using (var res = await clients[i].SendAsync(req, cts.Token).ConfigureAwait(false))
                            {
                                if (!res.IsSuccessStatusCode) continue;
                                byte[] bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                                if (bytes != null && bytes.Length > 0) return bytes;
                            }
                        }
                    }
                }
                catch
                {
                    if (ct.IsCancellationRequested) break;
                }
            }
            return null;
        }

        public static string ExpandChineseAlias(string title)
        {
            string s = (title ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return s;
            foreach (var kv in SharedRules.Current.ChineseAliasMap)
            {
                if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                {
                    s = Regex.Replace(s, Regex.Escape(kv.Key) + @"(?=[0-9A-Za-z一二三四五六七八\s：:·]|$)", kv.Value);
                }
            }
            return s;
        }

        public static string CleanFilenameForSubQuery(string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName ?? "") ?? "";
            stem = Regex.Replace(stem, @"「[^」]*」|『[^』]*』|\[[^\]]*(?:压制|字幕|音轨|修复|高码|版)[^\]]*\]|【[^】]*】", " ");
            stem = Regex.Replace(stem, @"[._]+", " ");
            stem = ExpandChineseAlias(stem);
            stem = Regex.Replace(stem, @"\s{2,}", " ").Trim();
            if (stem.Length > 60)
            {
                stem = Regex.Replace(stem, @"\b(?:x\.?26[45]|h\.?26[45]|hevc|avc|10bit|8bit|dts(?:-?hd)?|truehd|atmos|ddp[\d.]*|aac[\d.]*|flac|bluray|bdrip|remux|web-?dl|webrip)\b.*$", "", RegexOptions.IgnoreCase).Trim();
            }
            if (stem.Length > 60) stem = stem.Substring(0, 60).Trim();
            return stem;
        }

        private static List<string> BuildSearchQueries(MediaItem item, MediaFile file)
        {
            var queries = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add = delegate(string q)
            {
                string t = Regex.Replace(ExpandChineseAlias(q ?? "").Trim(), @"\s{2,}", " ");
                if (t.Length >= 2 && seen.Add(t)) queries.Add(t);
            };

            string rawName = file != null ? (file.Name ?? "") : "";
            string cleanFile = CleanFilenameForSubQuery(rawName);
            bool isTv = item != null && item.Kind == "tv";
            string title = item != null ? (item.DisplayTitle ?? item.Title ?? "") : "";
            string origTitle = (item != null && item.Meta != null) ? (item.Meta.OriginalTitle ?? "") : "";

            if (isTv && file != null && file.Episode.HasValue)
            {
                int s = (file.Season.HasValue && file.Season.Value > 0) ? file.Season.Value : 1;
                int e = file.Episode.Value;
                string epTag = " S" + s.ToString("D2") + "E" + e.ToString("D2");
                if (!string.IsNullOrEmpty(cleanFile) && Regex.IsMatch(cleanFile, @"[Ss]\d{1,2}\s*[Ee]\d{1,4}"))
                    add(cleanFile);
                if (!string.IsNullOrEmpty(origTitle))
                    add(origTitle + epTag);
                if (!string.IsNullOrEmpty(title))
                    add(title + epTag);
                if (!string.IsNullOrEmpty(cleanFile))
                    add(cleanFile);
            }
            else
            {
                if (!string.IsNullOrEmpty(cleanFile)) add(cleanFile);
                if (!string.IsNullOrEmpty(origTitle))
                {
                    if (item != null && item.Year.HasValue && !origTitle.Contains(item.Year.Value.ToString()))
                        add(origTitle + " " + item.Year.Value);
                    add(origTitle);
                }
                if (!string.IsNullOrEmpty(title))
                {
                    if (item != null && item.Year.HasValue && title.Length <= 12 && !title.Contains(item.Year.Value.ToString()))
                        add(title + " " + item.Year.Value);
                    add(title);
                }
            }

            if (queries.Count > 4) queries.RemoveRange(4, queries.Count - 4);
            return queries;
        }

        private static bool ExtractCandSeasonEpisode(string name, out int? season, out int? episode)
        {
            season = null;
            episode = null;
            string s = name ?? "";
            Match m = Regex.Match(s, @"[Ss](\d{1,2})\s*[Ee][Pp]?(\d{1,4})");
            if (m.Success)
            {
                season = int.Parse(m.Groups[1].Value);
                episode = int.Parse(m.Groups[2].Value);
                return true;
            }
            m = Regex.Match(s, @"(?:^|[\s._\-\[\(【])[Ee][Pp]?0*(\d{1,3})(?:$|[\s._\-\]\)】\u4e00-\u9fa5])");
            if (m.Success)
            {
                episode = int.Parse(m.Groups[1].Value);
                Match sm = Regex.Match(s, @"(?:^|[\s._\-\[\(])[Ss]0?(\d{1,2})(?:$|[\s._\-\]\)])");
                if (sm.Success) season = int.Parse(sm.Groups[1].Value);
                return true;
            }
            m = Regex.Match(s, @"第\s*0*(\d{1,4})\s*[集话話期]");
            if (m.Success)
            {
                episode = int.Parse(m.Groups[1].Value);
                Match sm = Regex.Match(s, @"第\s*0*(\d{1,2})\s*季");
                if (sm.Success) season = int.Parse(sm.Groups[1].Value);
                return true;
            }
            return false;
        }

        private static string NormalizeSubExt(string rawExt, string name, string url)
        {
            string ext = (rawExt ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (AllowedExts.Contains(ext)) return ext;
            string fromName = Path.GetExtension(name ?? "").TrimStart('.').ToLowerInvariant();
            if (AllowedExts.Contains(fromName)) return fromName;
            if (!string.IsNullOrEmpty(url))
            {
                int q = url.IndexOf('?');
                string pathPart = q >= 0 ? url.Substring(0, q) : url;
                string fromUrl = Path.GetExtension(pathPart).TrimStart('.').ToLowerInvariant();
                if (AllowedExts.Contains(fromUrl)) return fromUrl;
            }
            return "";
        }

        private static HashSet<string> ExtractMovieSequelTokens(MediaItem item, MediaFile file)
        {
            var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string combined = (item != null ? (ExpandChineseAlias(item.DisplayTitle) + " " + ExpandChineseAlias(item.Title) + " ") : "")
                + (item != null && item.Meta != null ? (item.Meta.OriginalTitle + " ") : "")
                + ExpandChineseAlias(file != null ? file.Name : "");
            foreach (Match m in SeqTokenRe.Matches(combined))
            {
                string t = m.Groups[1].Value.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                if (t == "264" || t == "265" || t == "10" || t == "5" || t == "7" || (t == "4" && Regex.IsMatch(combined, @"\b4K\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(combined, @"(?:复联|复仇者联盟|第?\s*4\s*部|\s4(?:\s|$|：|:))")))
                    continue;
                if (Regex.IsMatch(t, @"^(19[6-9]\d|20[0-3]\d)$"))
                {
                    string disp = item != null ? (item.DisplayTitle + " " + (item.Meta != null ? item.Meta.OriginalTitle : "")) : "";
                    if (disp.Contains(t)) tokens.Add(t);
                }
                else
                {
                    tokens.Add(t);
                }
            }
            if (item != null && item.Year.HasValue)
            {
                string yr = item.Year.Value.ToString();
                if ((item.DisplayTitle ?? "").Contains(yr)) tokens.Add(yr);
            }
            return tokens;
        }

        private static List<string> ExtractTitleMatchTokens(MediaItem item, MediaFile file)
        {
            var tokens = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string combined = (item != null ? (ExpandChineseAlias(item.DisplayTitle) + " " + ExpandChineseAlias(item.Title) + " " + item.AltTitle + " ") : "")
                + (item != null && item.Meta != null ? (item.Meta.OriginalTitle + " ") : "")
                + CleanFilenameForSubQuery(file != null ? file.Name : "");
            foreach (Match m in Regex.Matches(combined.ToLowerInvariant(), @"[\u4e00-\u9fa5]{2,}|[a-z0-9]{3,}"))
            {
                string tok = m.Value;
                if (tok == "1080p" || tok == "2160p" || tok == "720p" || tok == "x265" || tok == "x264" || tok == "h264" || tok == "h265" || tok == "web" || tok == "bluray") continue;
                if (seen.Add(tok)) tokens.Add(tok);
            }
            return tokens;
        }

        private static List<int> ExtractExplicitYears(string text, string titleSkipText)
        {
            var years = new List<int>();
            foreach (Match m in ExplicitYearRe.Matches(text ?? ""))
            {
                int yr;
                if (!int.TryParse(m.Groups[1].Value, out yr)) continue;
                if (!string.IsNullOrEmpty(titleSkipText) && titleSkipText.Contains(yr.ToString())) continue;
                if (!years.Contains(yr)) years.Add(yr);
            }
            return years;
        }

        private static List<string> ExtractMoviePartTokens(MediaItem item)
        {
            var list = new List<string>();
            if (item == null) return list;
            string disp = ExpandChineseAlias(item.DisplayTitle ?? item.Title ?? "");
            Match pm = Regex.Match(disp, @"(?:[：:]|\b(?:新剧场版|剧场版|完结篇|特别篇|终章)\b\s*|\s{1,})(.{2,})$");
            if (!pm.Success) return list;
            string part = pm.Groups[1].Value.Trim();
            foreach (Match m in Regex.Matches(part, @"[\u4e00-\u9fa5]{2,}|[A-Za-z0-9]{4,}"))
            {
                string v = m.Value.ToLowerInvariant();
                if (v == "完结篇" || v == "剧场版" || v == "新剧场版" || v == "特别篇") continue;
                if (!list.Contains(v)) list.Add(v);
            }
            return list;
        }

        private static string DetectCutTag(string s)
        {
            string lo = (s ?? "").ToLowerInvariant();
            if (Regex.IsMatch(lo, @"(director'?s[\s._\-]*cut|directors[\s._\-]*cut|导演剪辑|导剪)")) return "directors";
            if (Regex.IsMatch(lo, @"(\bextended\b|加长版)")) return "extended";
            if (Regex.IsMatch(lo, @"(\bunrated\b|未分级)")) return "unrated";
            if (Regex.IsMatch(lo, @"\bimax\b")) return "imax";
            if (Regex.IsMatch(lo, @"(final[\s._\-]*cut|终极剪辑)")) return "finalcut";
            return "";
        }

        private static string DetectReleaseSource(string s)
        {
            string lo = (s ?? "").ToLowerInvariant();
            if (Regex.IsMatch(lo, @"(bluray|blu-ray|bdrip|remux|\bbd\b)")) return "bluray";
            if (Regex.IsMatch(lo, @"(web-?dl|webrip|\bweb\b)")) return "web";
            if (Regex.IsMatch(lo, @"\bhdtv\b")) return "hdtv";
            return "";
        }

        private static string DetectReleaseGroup(string s)
        {
            string up = (s ?? "").ToUpperInvariant();
            for (int i = 0; i < KnownGroups.Length; i++)
            {
                if (Regex.IsMatch(up, @"(?:^|[^A-Z0-9])" + KnownGroups[i] + @"(?:$|[^A-Z0-9])"))
                    return KnownGroups[i];
            }
            Match m = ReleaseGroupRe.Match(s ?? "");
            if (m.Success)
            {
                string g = m.Groups[1].Value.ToUpperInvariant();
                if (g != "SRT" && g != "ASS" && g != "SSA" && g != "VTT" && g != "CHS" && g != "CHT" && g != "ENG" && g != "CHN" && g != "SC" && g != "TC")
                    return g;
            }
            return "";
        }

        public static int ScoreCandidate(OnlineSubtitleCandidate c, MediaItem item, MediaFile file, double videoDurationSec = 0)
        {
            if (c == null || string.IsNullOrEmpty(c.Url) || !AllowedExts.Contains(c.Ext ?? "")) return -5000;
            int score = 0;
            string name = c.Name ?? "";
            string combinedCand = name + " " + (c.SimpleName ?? "");
            string lowName = combinedCand.ToLowerInvariant();
            string lang = (c.Language ?? "").ToLowerInvariant();
            bool isTv = item != null && item.Kind == "tv";

            if (c.Source == "115云字幕") score += 400;

            var rules = SharedRules.Current;
            // 1. Runtime filter against actual video duration
            if (videoDurationSec > 180.0 && c.DurationSec > 30.0)
            {
                if (c.DurationSec > videoDurationSec + rules.MaxRuntimeOverSec || c.DurationSec < videoDurationSec * rules.MinRuntimeRatio)
                    return -2000;
            }

            if (isTv && file != null && file.Episode.HasValue)
            {
                int targetEp = file.Episode.Value;
                int targetSeason = (file.Season.HasValue && file.Season.Value > 0) ? file.Season.Value : 1;
                int? candSeason, candEp;
                if (ExtractCandSeasonEpisode(name, out candSeason, out candEp))
                {
                    if (candEp.HasValue && candEp.Value != targetEp)
                        return -2000;
                    if (candSeason.HasValue && candSeason.Value != targetSeason)
                        return -2000;
                    if (candSeason.HasValue && candSeason.Value == targetSeason && candEp.HasValue && candEp.Value == targetEp)
                        score += 600;
                    else if (candEp.HasValue && candEp.Value == targetEp)
                        score += targetSeason == 1 ? 380 : 280;
                }
                else
                {
                    score -= 220;
                }
            }
            else
            {
                // 2. Strict Movie Year filter
                if (item != null && item.Year.HasValue)
                {
                    string titleWords = (item.DisplayTitle ?? "") + " " + ((item.Meta != null) ? (item.Meta.OriginalTitle ?? "") : "");
                    var candYears = ExtractExplicitYears(combinedCand, titleWords);
                    if (candYears.Count > 0)
                    {
                        bool exactYr = candYears.Contains(item.Year.Value);
                        bool closeYr = false;
                        for (int yi = 0; yi < candYears.Count; yi++)
                        {
                            if (Math.Abs(candYears[yi] - item.Year.Value) <= 1) closeYr = true;
                        }
                        if (!exactYr && !closeYr) return -2000;
                        if (exactYr) score += SharedRules.Current.ExactYearBonus;
                    }
                }

                // 3. Franchise / Sequel / Part-name guard
                string orig = (item != null && item.Meta != null) ? (item.Meta.OriginalTitle ?? "") : "";
                var seqTokens = ExtractMovieSequelTokens(item, file);
                if (seqTokens.Count > 0)
                {
                    bool matchedSeq = false;
                    foreach (var st in seqTokens)
                    {
                        if (Regex.IsMatch(combinedCand, @"(?:^|[^0-9A-Za-z])" + Regex.Escape(st) + @"(?:$|[^0-9A-Za-z])", RegexOptions.IgnoreCase))
                        {
                            matchedSeq = true;
                            break;
                        }
                    }
                    bool hasOrigKeyword = false;
                    if (!string.IsNullOrEmpty(orig))
                    {
                        foreach (Match wm in Regex.Matches(orig.ToLowerInvariant(), @"[a-z]{5,}"))
                        {
                            if (lowName.Contains(wm.Value) && wm.Value != "blade" && wm.Value != "runner" && wm.Value != "avengers" && wm.Value != "resident" && wm.Value != "fullmetal" && wm.Value != "alchemist")
                            {
                                hasOrigKeyword = true;
                                break;
                            }
                        }
                    }
                    if (matchedSeq) score += 320;
                    else if (hasOrigKeyword) score += 160;
                    else score -= 550;
                }

                var partTokens = ExtractMoviePartTokens(item);
                if (partTokens.Count > 0 && c.Source != "115云字幕")
                {
                    bool matchedPart = false;
                    for (int pi = 0; pi < partTokens.Count; pi++)
                    {
                        if (lowName.Contains(partTokens[pi])) { matchedPart = true; break; }
                    }
                    bool matchedOrigWord = false;
                    if (!string.IsNullOrEmpty(orig))
                    {
                        foreach (Match wm in Regex.Matches(orig.ToLowerInvariant(), @"[a-z]{5,}"))
                        {
                            if (lowName.Contains(wm.Value) && wm.Value != "blade" && wm.Value != "runner" && wm.Value != "avengers" && wm.Value != "resident" && wm.Value != "fullmetal" && wm.Value != "alchemist")
                            {
                                matchedOrigWord = true;
                                break;
                            }
                        }
                    }
                    bool matchedItemYear = item != null && item.Year.HasValue && combinedCand.Contains(item.Year.Value.ToString());
                    if (!matchedPart && !matchedOrigWord && !matchedItemYear)
                        return -2000;
                    if (matchedPart || matchedOrigWord) score += 140;
                }
            }

            // 4. Cut Edition & Release Source & Group sync matching
            string fileRaw = (file != null ? (file.Name ?? "") : "") + " " + (item != null ? (item.DisplayTitle ?? "") : "");
            string fileCut = DetectCutTag(fileRaw);
            string candCut = DetectCutTag(combinedCand);
            if (!string.IsNullOrEmpty(fileCut))
            {
                if (candCut == fileCut) score += 200;
                else if (!string.IsNullOrEmpty(candCut)) score -= 350;
            }
            else if (!string.IsNullOrEmpty(candCut))
            {
                score -= 250;
            }

            if (Regex.IsMatch(lowName, @"(\bcam\b|\bhdcam\b|\bts\b|\bhdts\b|\btc\b|\bhdtc\b|[\s._\-\[]hc[\s._\-\]]|\bhdrip\b|\bdvdscr\b|\bscr\b|枪版|抢先|韩版|试看)"))
                score -= 450;

            string fileSrc = DetectReleaseSource(fileRaw);
            string candSrc = DetectReleaseSource(combinedCand);
            if (!string.IsNullOrEmpty(fileSrc))
            {
                if (candSrc == fileSrc) score += 160;
                else if (!string.IsNullOrEmpty(candSrc)) score -= 60;
            }
            else if (candSrc == "bluray" || candSrc == "web")
            {
                score += 90;
            }

            string fileGrp = DetectReleaseGroup(file != null ? (file.Name ?? "") : "");
            string candGrp = DetectReleaseGroup(name);
            if (!string.IsNullOrEmpty(fileGrp) && !string.IsNullOrEmpty(candGrp) && string.Equals(fileGrp, candGrp, StringComparison.OrdinalIgnoreCase))
                score += 240;

            // 5. Title token overlap
            var matchTokens = ExtractTitleMatchTokens(item, file);
            int tokenHits = 0;
            foreach (var tok in matchTokens)
            {
                if (lowName.Contains(tok)) tokenHits++;
            }
            score += Math.Min(200, tokenHits * 45);
            if (matchTokens.Count > 0 && tokenHits == 0 && c.Source != "115云字幕")
                score -= 260;

            // 6. Language priority
            string langText = lang + " " + lowName;
            bool hasCjkLang = Regex.IsMatch(langText, @"(双语|中英|简英|繁英|chs.?eng|chs&eng|简|繁|中|zh|chi|chs|cht|sc|tc)");
            bool isBilingual = Regex.IsMatch(langText, @"(双语|中英|简英|繁英|chs.?eng|chs&eng)");
            bool isSimp = Regex.IsMatch(langText, @"(简体|简中|chs|\bsc\b)");
            bool isTrad = Regex.IsMatch(langText, @"(繁体|繁中|cht|\btc\b)");
            bool isEng = Regex.IsMatch(langText, @"(\beng\b|english|英文)");

            if (isBilingual) score += 240;
            else if (isSimp) score += 200;
            else if (Regex.IsMatch(langText, @"(中文|中字|zh|chi)")) score += 180;
            else if (isTrad) score += 140;
            else if (isEng && !hasCjkLang) score += 30;
            else if (!hasCjkLang) score -= 40;

            // 7. Format & Thunder quality score bonus
            if (string.Equals(c.Ext, "ass", StringComparison.OrdinalIgnoreCase) || string.Equals(c.Ext, "ssa", StringComparison.OrdinalIgnoreCase))
                score += 20;
            else if (string.Equals(c.Ext, "srt", StringComparison.OrdinalIgnoreCase))
                score += 15;

            if (c.ApiScore > 0)
                score += Math.Min(100, c.ApiScore);

            return score;
        }

        private static void ApplyDurationConsensusClustering(List<OnlineSubtitleCandidate> candidates)
        {
            var withDur = new List<OnlineSubtitleCandidate>();
            foreach (var c in candidates)
            {
                if (c.DurationSec > 30.0) withDur.Add(c);
            }
            if (withDur.Count < 2) return;

            var rules = SharedRules.Current;
            double bestMedian = 0;
            int bestCount = 0;
            for (int i = 0; i < withDur.Count; i++)
            {
                double center = withDur[i].DurationSec;
                int cnt = 0;
                double sum = 0;
                for (int j = 0; j < withDur.Count; j++)
                {
                    if (Math.Abs(withDur[j].DurationSec - center) <= rules.ClusterTightSec)
                    {
                        cnt++;
                        sum += withDur[j].DurationSec;
                    }
                }
                if (cnt > bestCount)
                {
                    bestCount = cnt;
                    bestMedian = cnt > 0 ? (sum / cnt) : center;
                }
            }

            if (bestCount < 2) return;
            foreach (var c in withDur)
            {
                double diff = Math.Abs(c.DurationSec - bestMedian);
                if (diff <= rules.ClusterTightSec) c.Score += rules.ClusterTightBonus;
                else if (diff <= rules.ClusterWideSec) c.Score += rules.ClusterWideBonus;
                else if (bestCount >= 3 && diff > rules.OutlierSec) c.Score -= rules.OutlierPenalty;
            }
        }

        public static async Task<List<OnlineSubtitleCandidate>> SearchAsync(
            MediaItem item,
            MediaFile file,
            Netdisk115Client net115 = null,
            CancellationToken ct = default(CancellationToken),
            double videoDurationSec = 0)
        {
            var rawList = new List<OnlineSubtitleCandidate>();

            // 1. 115 Cloud Smart Subtitles (authenticated) — strictly 115 only; baidu/quark never route here
            string provCode = file != null ? (file.Provider ?? "quark") : "quark";
            bool is115Cloud = string.Equals(provCode, "115", StringComparison.OrdinalIgnoreCase);
            bool isBaiduCloud = string.Equals(provCode, "baidu", StringComparison.OrdinalIgnoreCase);
            if (is115Cloud && !isBaiduCloud && net115 != null && net115.HasCookie())
            {
                try
                {
                    string u115 = "https://webapi.115.com/movies/subtitle?pickcode=" + Uri.EscapeDataString(file.Fid);
                    byte[] bytes = await FetchBytesWithFallbackAsync(u115, Netdisk115Client.UA_115_BROWSER, Netdisk115Client.REFERER_115, net115.Cookie, 7000, ct).ConfigureAwait(false);
                    if (bytes != null)
                    {
                        string txt = Encoding.UTF8.GetString(bytes);
                        var dict = _json.DeserializeObject(txt) as Dictionary<string, object>;
                        var dataList = JsonHelper.List(dict, "data");
                        foreach (var obj in dataList)
                        {
                            var d = obj as Dictionary<string, object>;
                            if (d == null) continue;
                            string url = JsonHelper.Str(d, "url");
                            string name = JsonHelper.Str(d, "name", JsonHelper.Str(d, "file_name", JsonHelper.Str(d, "title")));
                            string ext = NormalizeSubExt(JsonHelper.Str(d, "ext"), name, url);
                            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(ext)) continue;
                            string lang = JsonHelper.Str(d, "lang_desc", JsonHelper.Str(d, "language", "115云字幕"));
                            rawList.Add(new OnlineSubtitleCandidate
                            {
                                Name = string.IsNullOrEmpty(name) ? ("115字幕." + ext) : name,
                                SimpleName = "",
                                Url = url,
                                Ext = ext,
                                Language = lang,
                                Source = "115云字幕"
                            });
                        }
                    }
                }
                catch { }
            }

            // 2. Thunder / Xunlei free public subtitle index
            var queries = BuildSearchQueries(item, file);
            for (int qi = 0; qi < queries.Count; qi++)
            {
                if (ct.IsCancellationRequested) break;
                string q = queries[qi];
                string apiUrl = "https://api-shoulei-ssl.xunlei.com/oracle/subtitle?name=" + Uri.EscapeDataString(q);
                try
                {
                    byte[] bytes = await FetchBytesWithFallbackAsync(apiUrl, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36", "", "", 7000, ct).ConfigureAwait(false);
                    if (bytes == null) continue;
                    string txt = Encoding.UTF8.GetString(bytes);
                    var dict = _json.DeserializeObject(txt) as Dictionary<string, object>;
                    var dataList = JsonHelper.List(dict, "data");
                    foreach (var obj in dataList)
                    {
                        var d = obj as Dictionary<string, object>;
                        if (d == null) continue;
                        string url = JsonHelper.Str(d, "url");
                        string name = JsonHelper.Str(d, "name");
                        string simpleName = JsonHelper.Str(d, "simple_name");
                        string ext = NormalizeSubExt(JsonHelper.Str(d, "ext"), name, url);
                        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(ext)) continue;

                        long durMs = JsonHelper.Long(d, "duration", 0);
                        int apiSc = JsonHelper.Int(d, "score", 0) + JsonHelper.Int(d, "fingerprintf_score", 0);
                        var langs = new List<string>();
                        var langObjs = JsonHelper.List(d, "languages");
                        foreach (var lo in langObjs)
                        {
                            string ls = Convert.ToString(lo ?? "").Trim();
                            if (!string.IsNullOrEmpty(ls)) langs.Add(ls);
                        }
                        string langStr = langs.Count > 0 ? string.Join("/", langs.ToArray()) : "";
                        rawList.Add(new OnlineSubtitleCandidate
                        {
                            Name = string.IsNullOrEmpty(name) ? ("在线字幕." + ext) : name,
                            SimpleName = simpleName,
                            Url = url,
                            Ext = ext,
                            Language = string.IsNullOrEmpty(langStr) ? "在线" : langStr,
                            Source = "迅雷字幕",
                            DurationSec = durMs > 0 ? (durMs / 1000.0) : 0.0,
                            ApiScore = apiSc
                        });
                    }
                }
                catch { }
            }

            // 3. Deduplicate, score, cluster by runtime consensus, filter & take top 15
            var byUrl = new Dictionary<string, OnlineSubtitleCandidate>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in rawList)
            {
                c.Score = ScoreCandidate(c, item, file, videoDurationSec);
                if (c.Score < -100) continue;
                OnlineSubtitleCandidate existing;
                if (!byUrl.TryGetValue(c.Url, out existing) || c.Score > existing.Score)
                {
                    byUrl[c.Url] = c;
                }
            }

            var result = new List<OnlineSubtitleCandidate>(byUrl.Values);
            ApplyDurationConsensusClustering(result);
            result.Sort(delegate(OnlineSubtitleCandidate a, OnlineSubtitleCandidate b)
            {
                return b.Score.CompareTo(a.Score);
            });
            if (result.Count > 15) result.RemoveRange(15, result.Count - 15);
            return result;
        }

        private static bool LooksLikeValidSubtitleText(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length < 16) return false;
            string head = text.Length > 2048 ? text.Substring(0, 2048) : text;
            string low = head.TrimStart().ToLowerInvariant();
            if (low.StartsWith("<html") || low.StartsWith("<!doctype") || low.StartsWith("{")) return false;
            if (text.Contains("-->") || text.Contains("Dialogue:") || text.Contains("[Script Info]")) return true;
            return Regex.IsMatch(head, @"\d{1,2}:\d{2}:\d{2}[,.]\d{2,3}");
        }

        private static double ParseTimeSec(string hStr, string mStr, string sStr, string msStr, bool isAssCentisec)
        {
            int h, m, s, frac;
            if (!int.TryParse(hStr, out h)) return 0;
            if (!int.TryParse(mStr, out m)) return 0;
            if (!int.TryParse(sStr, out s)) return 0;
            int.TryParse(msStr, out frac);
            double f = isAssCentisec ? (frac / 100.0) : (msStr.Length == 2 ? frac / 100.0 : frac / 1000.0);
            return h * 3600.0 + m * 60.0 + s + f;
        }

        public static SubtitleTimelineReport InspectSubtitleTimeline(string text, double videoDurationSec = 0)
        {
            var report = new SubtitleTimelineReport();
            if (string.IsNullOrWhiteSpace(text)) return report;

            string[] lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            bool hasArrow = text.Contains("-->");
            double minCue = double.MaxValue;
            double maxCue = 0.0;
            var candidateProbes = new List<double>();

            if (hasArrow)
            {
                Regex srtRe = new Regex(@"(\d{1,2}):(\d{2}):(\d{2})[,.](\d{2,3})\s*-->\s*(\d{1,2}):(\d{2}):(\d{2})[,.](\d{2,3})");
                for (int i = 0; i < lines.Length; i++)
                {
                    Match m = srtRe.Match(lines[i]);
                    if (!m.Success) continue;
                    double st = ParseTimeSec(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, false);
                    double ed = ParseTimeSec(m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value, false);
                    if (ed <= st) continue;
                    report.CueCount++;
                    if (st < minCue) minCue = st;
                    if (ed > maxCue) maxCue = ed;

                    var body = new StringBuilder();
                    for (int j = i + 1; j < lines.Length && !string.IsNullOrWhiteSpace(lines[j]); j++)
                        body.Append(lines[j]).Append(' ');
                    string bTxt = Regex.Replace(body.ToString(), @"<[^>]+>|\{[^}]+\}", "").Trim();
                    if (bTxt.Length >= 2 && !CreditCueRe.IsMatch(bTxt) && st >= 10.0)
                    {
                        double mid = (st + Math.Min(ed, st + 6.0)) * 0.5;
                        candidateProbes.Add(mid);
                    }
                }
            }
            else
            {
                Regex assRe = new Regex(@"^Dialogue:\s*\d+,(\d+):(\d{2}):(\d{2})\.(\d{2}),(\d+):(\d{2}):(\d{2})\.(\d{2}),[^,]*,[^,]*,\d+,\d+,\d+,[^,]*,(.*)$");
                for (int i = 0; i < lines.Length; i++)
                {
                    Match m = assRe.Match(lines[i]);
                    if (!m.Success) continue;
                    double st = ParseTimeSec(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, true);
                    double ed = ParseTimeSec(m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value, true);
                    if (ed <= st) continue;
                    report.CueCount++;
                    if (st < minCue) minCue = st;
                    if (ed > maxCue) maxCue = ed;

                    string bTxt = Regex.Replace(m.Groups[9].Value, @"\{[^}]+\}|\\[Nn]", " ").Trim();
                    if (bTxt.Length >= 2 && !CreditCueRe.IsMatch(bTxt) && st >= 10.0)
                    {
                        double mid = (st + Math.Min(ed, st + 6.0)) * 0.5;
                        candidateProbes.Add(mid);
                    }
                }
            }

            report.FirstCueSec = report.CueCount > 0 ? minCue : 0.0;
            report.LastCueSec = report.CueCount > 0 ? maxCue : 0.0;
            bool durOk = true;
            if (videoDurationSec > 180.0)
            {
                if (report.LastCueSec > videoDurationSec + 90.0 || report.LastCueSec < videoDurationSec * 0.50)
                    durOk = false;
            }
            report.IsValid = report.CueCount >= 10 && durOk;

            // Pick up to 6 spread dialogue probe timestamps >= 3s apart
            double lastPicked = -999.0;
            for (int i = 0; i < candidateProbes.Count && report.ProbeTimesSec.Count < 6; i++)
            {
                double t = candidateProbes[i];
                if (t - lastPicked >= 4.0)
                {
                    report.ProbeTimesSec.Add(t);
                    lastPicked = t;
                }
            }
            return report;
        }

        public static List<double> ExtractDialogueProbeTimes(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return new List<double>();
            try
            {
                string text = File.ReadAllText(filePath, Encoding.UTF8);
                return InspectSubtitleTimeline(text, 0).ProbeTimesSec;
            }
            catch
            {
                return new List<double>();
            }
        }

        public static Task<string> DownloadToLocalAsync(
            AppStore store,
            OnlineSubtitleCandidate sub,
            CancellationToken ct)
        {
            return DownloadToLocalAsync(store, sub, 0.0, ct);
        }

        public static async Task<string> DownloadToLocalAsync(
            AppStore store,
            OnlineSubtitleCandidate sub,
            double videoDurationSec = 0.0,
            CancellationToken ct = default(CancellationToken))
        {
            if (store == null || sub == null || string.IsNullOrEmpty(sub.Url)) return "";
            string cacheKey = "online_" + AppStore.Sha1Short(sub.Url, 16);
            string fileName = string.IsNullOrEmpty(sub.Name) ? ("online." + sub.Ext) : sub.Name;
            if (string.IsNullOrEmpty(Path.GetExtension(fileName))) fileName += "." + (string.IsNullOrEmpty(sub.Ext) ? "srt" : sub.Ext);

            string cached = store.GetCachedSubtitlePath(cacheKey, fileName);
            if (!string.IsNullOrEmpty(cached))
            {
                try
                {
                    string cachedTxt = File.ReadAllText(cached, Encoding.UTF8);
                    if (InspectSubtitleTimeline(cachedTxt, videoDurationSec).IsValid)
                        return cached;
                    return "";
                }
                catch { return cached; }
            }

            byte[] bytes = await FetchBytesWithFallbackAsync(sub.Url, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36", "", "", 12000, ct).ConfigureAwait(false);
            if (bytes == null || bytes.Length < 16) return "";

            string decoded = AppStore.DecodeSubtitleBytes(bytes);
            if (!LooksLikeValidSubtitleText(decoded)) return "";
            if (!InspectSubtitleTimeline(decoded, videoDurationSec).IsValid) return "";

            return store.SaveSubtitleUtf8(cacheKey, fileName, bytes);
        }
    }
}
