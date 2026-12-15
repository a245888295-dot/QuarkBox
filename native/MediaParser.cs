using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace QuarkBoxNative
{
    public class GroupingResult
    {
        public List<MediaItem> Items = new List<MediaItem>();
        public int FilteredNoiseCount;
    }

    public static class MediaParser
    {
        private static readonly HashSet<string> VideoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".ts", ".m2ts", ".rmvb", ".mpg", ".mpeg", ".vob"
        };

        private static readonly HashSet<string> SubExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".ass", ".ssa", ".srt", ".vtt", ".sup", ".idx", ".sub", ".smi", ".ttml"
        };

        private static readonly Regex ExtraNoiseRe = new Regex(
            @"(\b(sample|trailer|teaser|featurette|behind[._\-\s]*the[._\-\s]*scenes?|deleted[._\-\s]*scenes?|making[._\-\s]*of|bonus|extras?|promo|interview|ncop|nced|creditless)\b|预告片?|先导片?|花絮|彩蛋|幕后|制作特辑|访谈|宣传片|片花|试看|样片|菜单|片头|片尾|广告|防走失|加群|公众号|关注|扫码|免责声明)",
            RegexOptions.IgnoreCase);
        private static readonly Regex ShortOpEdRe = new Regex(
            @"(^|[\s._\-\[\(])(pv|cm|sp|op|ed)\d{0,2}($|[\s._\-\]\)])",
            RegexOptions.IgnoreCase);
        private static readonly Regex PersonalFileRe = new Regex(
            @"^(VID|IMG|MOV|PXL|DCIM|WX|MMexport|wx_camera|ScreenRecord|Screenshot|RPReplay|Record|Camera|douyin|kuaishou|bili|lv_0)[_\-\s]?\d+",
            RegexOptions.IgnoreCase);
        private static readonly Regex PersonalPathRe = new Regex(
            @"(微信视频|手机备份|相册备份|相机胶卷|录屏|屏幕录制|行车记录|监控录像|直播回放|抖音|快手|小红书|教程|网课|培训|讲座|公开课|考研|考公|真题|课件|作业|会议录像|演示视频|素材库|剪辑素材|模板|短视频)",
            RegexOptions.IgnoreCase);
        private static readonly Regex CourseEpRe = new Regex(@"第\s*\d{1,3}\s*[讲节课章]");
        private static readonly Regex GenericDirRe = new Regex(
            @"^(来自[：:]分享|我的网盘|全部文件|夸克全部文件|115\s*全部文件|115\s*根目录|夸克根目录|网盘根目录|我的资源|影视库|影视资源|电影合集|剧集合集|电视剧合集|动漫合集|综艺合集|纪录片合集|电影|电视剧|剧集|连续剧|美剧|韩剧|日剧|英剧|国剧|国产剧|港剧|台剧|动漫|动画|番剧|国漫|日漫|纪录片|记录片|综艺|合集|全集|系列|全系列|正片|视频|影视|资源|收藏|下载|未分类|新建文件夹|高分电影|蓝光|原盘|国语|粤语|英语|双语|中字|外挂字幕|内嵌字幕|内封字幕|字幕|未删减|修复版|高码率|剧场版|真人版|cctv(?:\s*-?\s*\d{1,2}|纪录|记录)?|央视(?:纪录|一套|九套)?|中央电视台|bbc(?:\s*earth)?|nhk|discovery|natgeo|国家地理|探索频道|hbo|netflix|quarkbox|media|movies?|tv\s*shows?|series|anime|videos?|downloads?|bdmv|stream|video_ts|extras?|bonus|specials?|sp|4k|2k|1080p|1020p|720p|hdr|sdr|uhd)$",
            RegexOptions.IgnoreCase);
        private static readonly Regex GenericFileStemRe = new Regex(
            @"^(movie|video|film|main|feature|clip|media|play|stream|full|hd|uhd|bd|raw|cctv(?:-?\d{1,2})?|bbc|nhk|hbo|netflix|discovery|natgeo|央视|中央电视台|国家地理|探索频道|正片|全集|主视频|视频|电影|完整版|未删减|高码率|蓝光|原盘|国语|粤语|英语|双语|中字)$",
            RegexOptions.IgnoreCase);
        private static readonly Regex OsIsoBlacklistRe = new Regex(
            @"(?<![a-z])(?:windows|win\s*(?:7|8|1[01])|ubuntu|debian|centos|fedora|archlinux|kali|manjaro|macos|office|winpe|wepe|firpe|msdn|ghost|vmware|esxi|proxmox|driver|setup|install|boot|recovery)(?![a-z])",
            RegexOptions.IgnoreCase);
        private static readonly Regex DiscPathHintRe = new Regex(
            @"(movie|film|bluray|blu-ray|bdmv|remux|4k|2160p|1080p|uhd|hdr|dovi|电影|原盘|蓝光|影视)",
            RegexOptions.IgnoreCase);
        private static readonly Regex ChannelPrefixRe = new Regex(
            @"^(?:CCTV(?:[-\s]?\d{1,2}|纪录|记录)?|央视(?:纪录|一套|九套)?|中央电视台|BBC(?:\s*Earth)?|NHK|Discovery|National\s*Geographic|NatGeo|国家地理|探索频道|HBO|Netflix|Apple\s*TV\+?|B站|哔哩哔哩|腾讯视频|爱奇艺|优酷|芒果TV|纪录片|记录片)[\s._\-:：·]+",
            RegexOptions.IgnoreCase);
        private static readonly Regex MovieCollectionDirRe = new Regex(
            @"(电影|影史|豆瓣|top\s*\d+|排行榜|佳片|经典|片单|合集|全系列|系列|导演作品)",
            RegexOptions.IgnoreCase);
        private static readonly Regex SeasonDirRe = new Regex(
            @"^(?:[Ss](?:eason)?\s*0?(\d{1,2})|第\s*(\d{1,2}|[一二三四五六七八九十]+)\s*季)$",
            RegexOptions.IgnoreCase);
        private static readonly Regex SequelPartRe = new Regex(@"第\s*(\d{1,2}|[一二三四五六七八九十]+)\s*部");
        private static readonly Regex CollectionBundleRe = new Regex(
            @"(全系列|合集|全\d+-\d+部|全\d+部|\+[^+]+\+)",
            RegexOptions.IgnoreCase);

        // Quark anti-censorship obfuscation detectors:
        // 1. Uppercase mask sandwiched between CJK chars (大BB朝1566, 奥G赛, 是II相, 是A首A, 银BB手2049, 钢JJ金术师FA, 生GG机)
        // 2. Leading letter + CJK + trailing mask letter (I 行F)
        // 3. Repeated hyphen/dash obfuscation (S 升-华-危机--爆-发-叶)
        // 4. Single-char CJK spaced obfuscation (澳 德 塞)
        private static readonly Regex SandwichedMaskRe = new Regex(
            @"[\u4e00-\u9fa5](?!(?:AI|VR|AR|DNA|UFO|NBA|BBC|NHK|HBO|VIP|CEO|APP|CPU|GPU|USB|KTV|ATM|SOS|DIY|PK)(?:$|[^\u4e00-\u9fa5A-Z]))[A-Z]{1,3}[\u4e00-\u9fa5]");
        private static readonly Regex LeadingIndexMaskRe = new Regex(
            @"^[A-Za-z]\s+[\u4e00-\u9fa5]{1,8}[A-Z](?:$|[\s(（])");
        private static readonly Regex HyphenObfuscatedRe = new Regex(
            @"[\u4e00-\u9fa5]-[\u4e00-\u9fa5]-[\u4e00-\u9fa5]|--");
        private static readonly Regex SpacedCjkRe = new Regex(
            @"(?:^|[\s/])[\u4e00-\u9fa5](?:\s+[\u4e00-\u9fa5]){2,}(?:$|[\s/])");
        private static readonly Regex TwoCharSpacedCjkRe = new Regex(
            @"^[\u4e00-\u9fa5]\s+[\u4e00-\u9fa5]$");
        // CJK single-stroke radicals (丨 U+4E28, 丶 U+4E36, 丿 U+4E3F, 亅 U+4E85...) & vertical bars/symbols
        // inserted between CJK characters to bypass cloud-drive keyword filters (e.g. 黑丨镜, 权|力|的|游|戏)
        private static readonly Regex CjkAntiCensorSepRe = new Regex(
            @"(?<=[\u4e00-\u9fa5])\s*[丨丶丿乀乁乚乛亅\|｜¦‖╱╲★☆※➕✚✖✕]\s*(?=[\u4e00-\u9fa5])");

        // Composite technical/edition/subtitle/danmaku token stripper (for detecting edition-only folders & cleaning titles)
        private static readonly Regex EditionTokenRe = new Regex(
            @"((?:全|无)?弹幕版?|(?:内嵌|内封|外挂|软|硬|特效|人工|官方|原版|双语|简英|繁英|中英|中日|简中|繁中|简体|繁体|多国|纯英|国英|国粤|国语|粤语|英语|中文){1,5}(?:字幕|中字|双字|音轨|配音|简中|繁中)?|(?:4K|2K|AI|深度|高清)?修复版?|(?:蓝光|原盘|高清|纯净|无水印|限定|加长|未删减|重制|重映|珍藏|收藏|导演剪辑|真人)版?|字幕不遮挡原视频|高码率|已更新|全\d+-\d+部(?:合集)?|全\d+集|共\d+集|\d+-\d+季|\d+\s*部|合集|全系列|剧场版|\d+(?:\.\d+)?\s*(?:GB|MB|G)\b|\b(?:3840x2160|1920x1080|1280x720|2160p|1440p|1080[pi]|1020p|720p|480p|4k|2k|uhd|hdr10?\+?|sdr|dovi|dv|blu-?ray|bdrip|bdremux|web-?dl|webrip|remux|extended|directors?\.?cut|uncut|unrated|x\.?265|x\.?264|h\.?265|h\.?264|hevc|avc|10bit|8bit|atmos|truehd|flac|aac\d*(?:\.\d+)?|dts(?:-?hd)?|ddp\d*(?:\.\d+)?|ac3|2audio|v\d+(?:\.\d+)?)\b)",
            RegexOptions.IgnoreCase);

        private static readonly Regex TvPathHintRe = new Regex(
            @"(电视剧|剧集|美剧|韩剧|日剧|英剧|国剧|国产剧|港剧|台剧|全\s*\d+\s*集|共\s*\d+\s*集|\d+-\d+季)",
            RegexOptions.IgnoreCase);
        private static readonly Regex DocPathHintRe = new Regex(
            @"(纪录片|记录片|documentary|bbc|国家地理|探索频道|discovery|nhk)",
            RegexOptions.IgnoreCase);
        private static readonly Regex VarietyPathHintRe = new Regex(
            @"(综艺|真人秀|脱口秀|晚会|演唱会|concert|variety)",
            RegexOptions.IgnoreCase);
        private static readonly HashSet<int> ResolutionNums = new HashSet<int> { 480, 720, 1020, 1080, 2160 };

        public static bool IsVideo(string name)
        {
            return VideoExts.Contains(Path.GetExtension(name ?? ""));
        }

        public static bool IsPlayableDisc(string name)
        {
            return string.Equals(Path.GetExtension(name ?? ""), ".iso", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsVideoOrDisc(string name)
        {
            return IsVideo(name) || IsBlurayIso(name);
        }

        public static bool IsBlurayIso(string name, long size = 0, string path = "")
        {
            if (!IsPlayableDisc(name)) return false;
            string target = string.IsNullOrEmpty(path) ? (name ?? "") : path;
            if (OsIsoBlacklistRe.IsMatch(target)) return false;
            return size == 0 || size >= 1500000000L || DiscPathHintRe.IsMatch(target);
        }

        public static bool IsSubtitle(string name)
        {
            return SubExts.Contains(Path.GetExtension(name ?? ""));
        }

        public static bool HasCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
            {
                if (c >= '\u4E00' && c <= '\u9FFF') return true;
            }
            return false;
        }

        public static bool IsObfuscatedText(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return false;
            return SandwichedMaskRe.IsMatch(s)
                || LeadingIndexMaskRe.IsMatch(s)
                || HyphenObfuscatedRe.IsMatch(s)
                || SpacedCjkRe.IsMatch(s)
                || CjkAntiCensorSepRe.IsMatch(s);
        }

        public static string StripCjkAntiCensorSeparators(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string cur = s;
            for (int i = 0; i < 6; i++)
            {
                string next = CjkAntiCensorSepRe.Replace(cur, "");
                if (next == cur) break;
                cur = next;
            }
            return cur;
        }

        public static string CollapseSpacedCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = StripCjkAntiCensorSeparators(s);
            if (SpacedCjkRe.IsMatch(t) || TwoCharSpacedCjkRe.IsMatch(t.Trim()))
            {
                return Regex.Replace(t, @"(?<=[\u4e00-\u9fa5])\s+(?=[\u4e00-\u9fa5])", "");
            }
            return t;
        }

        private static string ExtractTitleFromBrackets(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var ms = Regex.Matches(raw, @"[\[【「『《]([^\]】」』》]+)[\]】」』》]");
            string fallbackEn = "";
            foreach (Match m in ms)
            {
                string v = m.Groups[1].Value.Trim();
                if (v.Length < 2) continue;
                if (Regex.IsMatch(v, @"^\d+$")) continue;
                if (SeasonDirRe.IsMatch(v) || GenericDirRe.IsMatch(v)) continue;
                string stripped = EditionTokenRe.Replace(v, " ");
                stripped = Regex.Replace(stripped, @"[\s\p{P}\p{S}\d]+", "");
                if (stripped.Length < 2 || GenericDirRe.IsMatch(stripped)) continue;
                if (Regex.IsMatch(v, @"^(?:压制|字幕组|官译|国英|国粤|中英|双语|简英|繁英|内嵌|内封|外挂|特效|弹幕|高码|修复|未删减|蓝光|原盘|杜比|无水印|限定|粉丝|自制|特供)", RegexOptions.IgnoreCase))
                    continue;
                if (HasCjk(v)) return v;
                if (string.IsNullOrEmpty(fallbackEn)) fallbackEn = v;
            }
            return fallbackEn;
        }

        public static bool IsTechnicalOrEditionOnly(string folderName)
        {
            string s = (folderName ?? "").Trim();
            if (s.Length == 0) return true;
            if (GenericDirRe.IsMatch(s) || SeasonDirRe.IsMatch(s)) return true;
            if (Regex.IsMatch(s, @"^(?:[Ee][Pp]?0*\d{1,4}|[Ss]0*\d{1,2}[Ee][Pp]?0*\d{1,4}|0*\d{1,3}\s*[集话話])$")) return true;

            string stripped = Regex.Replace(s, @"\[[^\]]*\]|【[^】]*】|「[^」]*」|『[^』]*』|\([^)]*\)|（[^）]*）", " ");
            stripped = EditionTokenRe.Replace(stripped, " ");
            string keepDigits = Regex.Replace(stripped, @"[\s\p{P}\p{S}]+", "");
            if (Regex.IsMatch(keepDigits, @"^(?:19|20)\d{2}$") &&
                (Regex.IsMatch(s, @"[\(（]\s*(?:19|20)\d{2}\s*[\)）]") || Regex.Matches(s, @"(?<!\d)(?:19|20)\d{2}(?!\d)").Count >= 2))
                return false;
            stripped = Regex.Replace(stripped, @"[\s\p{P}\p{S}\d]+", "");
            if (stripped.Length >= 2 && !GenericDirRe.IsMatch(stripped)) return false;

            // Check if a bracket like `【庆余年】4K高码率` or `[漫长的季节] HDR` carries the actual title!
            string bracketTitle = ExtractTitleFromBrackets(s);
            if (bracketTitle.Length >= 2) return false;

            return true;
        }

        public static MediaQuality ParseQuality(string name, string parentFolder = "")
        {
            var q = ParseQualitySingle(name ?? "");
            // Fall back to immediate parent folder if filename (e.g. `01.mp4`) carries no resolution tag,
            // while avoiding multi-resolution bundle folders like `1080P+4K`.
            if (string.IsNullOrEmpty(q.Resolution) && !string.IsNullOrEmpty(parentFolder) && !parentFolder.Contains("+"))
            {
                var pq = ParseQualitySingle(parentFolder);
                if (!string.IsNullOrEmpty(pq.Resolution)) q.Resolution = pq.Resolution;
                if (string.IsNullOrEmpty(q.Source) && !string.IsNullOrEmpty(pq.Source)) q.Source = pq.Source;
                if (!q.Hdr && pq.Hdr) q.Hdr = true;
                RebuildQualityLabel(q);
            }
            return q;
        }

        private static MediaQuality ParseQualitySingle(string s)
        {
            var q = new MediaQuality();
            if (Regex.IsMatch(s, @"(3840x2160|2160p|4k|uhd)", RegexOptions.IgnoreCase)) q.Resolution = "4K";
            else if (Regex.IsMatch(s, @"(2560x1440|1440p|2k)", RegexOptions.IgnoreCase)) q.Resolution = "2K";
            else if (Regex.IsMatch(s, @"(1920x1080|1080[pi])", RegexOptions.IgnoreCase)) q.Resolution = "1080P";
            else if (Regex.IsMatch(s, @"(1280x720|720p)", RegexOptions.IgnoreCase)) q.Resolution = "720P";

            if (IsPlayableDisc(s) || Regex.IsMatch(s, @"\bbd-?iso\b", RegexOptions.IgnoreCase)) q.Source = "BD-ISO";
            else if (Regex.IsMatch(s, @"(remux)", RegexOptions.IgnoreCase)) q.Source = "REMUX";
            else if (Regex.IsMatch(s, @"(blu-?ray|bdrip|bdremux|\bbd\b)", RegexOptions.IgnoreCase)) q.Source = "BluRay";
            else if (Regex.IsMatch(s, @"(web-?dl|webrip)", RegexOptions.IgnoreCase)) q.Source = "WEB-DL";

            q.Hdr = Regex.IsMatch(s, @"(hdr|dovi|dolby\.?vision|\bdv\b)", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(s, @"(hevc|x\.?265|h\.?265)", RegexOptions.IgnoreCase)) q.Codec = "H.265";
            else if (Regex.IsMatch(s, @"(avc|x\.?264|h\.?264)", RegexOptions.IgnoreCase)) q.Codec = "H.264";

            RebuildQualityLabel(q);
            return q;
        }

        private static void RebuildQualityLabel(MediaQuality q)
        {
            var parts = new List<string>();
            if (q.Resolution.Length > 0) parts.Add(q.Resolution);
            if (q.Source.Length > 0) parts.Add(q.Source);
            if (q.Hdr) parts.Add("HDR");
            q.Label = string.Join(" ", parts.ToArray());
        }

        public static List<MediaItem> GroupMedia(List<QuarkFileEntry> videos, List<QuarkFileEntry> subs, string rootName)
        {
            return GroupMediaWithIntent(videos, subs, rootName, true).Items;
        }

        public static GroupingResult GroupMediaWithIntent(
            List<QuarkFileEntry> videos,
            List<QuarkFileEntry> subs,
            string rootName,
            bool smartIntentFilter = true)
        {
            int filteredNoise = 0;

            // Step 1: Collapse Blu-ray BDMV / DVD VIDEO_TS fragments -> keep ONLY main feature stream per disc
            var discCollapsed = new List<QuarkFileEntry>();
            var discBuckets = new Dictionary<string, List<QuarkFileEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var vf in videos)
            {
                string lp = (vf.Path ?? "").ToLowerInvariant();
                int bi = lp.IndexOf("/bdmv/", StringComparison.Ordinal);
                int vi = lp.IndexOf("/video_ts/", StringComparison.Ordinal);
                if (bi >= 0 || vi >= 0)
                {
                    string discRoot = bi >= 0 ? lp.Substring(0, bi) : lp.Substring(0, vi);
                    List<QuarkFileEntry> b;
                    if (!discBuckets.TryGetValue(discRoot, out b))
                    {
                        b = new List<QuarkFileEntry>();
                        discBuckets[discRoot] = b;
                    }
                    b.Add(vf);
                }
                else
                {
                    discCollapsed.Add(vf);
                }
            }
            foreach (var kv in discBuckets)
            {
                QuarkFileEntry main = null;
                foreach (var f in kv.Value)
                {
                    if (main == null || f.Size > main.Size) main = f;
                }
                if (main != null && (main.Size == 0 || main.Size >= 150L * 1024 * 1024))
                {
                    discCollapsed.Add(main);
                    filteredNoise += kv.Value.Count - 1;
                }
                else
                {
                    filteredNoise += kv.Value.Count;
                }
            }

            // Step 2: Filter non-cinema noise (extras, trailers, samples, personal/course clips, OS ISOs)
            var cleanVideos = new List<QuarkFileEntry>();
            foreach (var vf in discCollapsed)
            {
                if (IsPlayableDisc(vf.Name) && !IsBlurayIso(vf.Name, vf.Size, vf.Path))
                {
                    filteredNoise++;
                    continue;
                }
                if (vf.Size > 0 && vf.Size < 5L * 1024 * 1024)
                {
                    filteredNoise++;
                    continue;
                }
                if (smartIntentFilter && IsNonCinemaNoise(vf))
                {
                    filteredNoise++;
                    continue;
                }
                cleanVideos.Add(vf);
            }

            // Step 3: Sibling directory cluster intent analysis (messy `01.mp4..46.mp4` TV folders!)
            var byDir = new Dictionary<string, List<QuarkFileEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var vf in cleanVideos)
            {
                string d = GetParentDir(vf.Path);
                List<QuarkFileEntry> list;
                if (!byDir.TryGetValue(d, out list))
                {
                    list = new List<QuarkFileEntry>();
                    byDir[d] = list;
                }
                list.Add(vf);
            }
            var tvClusterDirs = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in byDir)
            {
                if (kv.Value.Count < 2) continue;
                var inferred = InferDirectoryEpisodeCluster(kv.Value, kv.Key);
                if (inferred != null)
                {
                    tvClusterDirs[kv.Key] = inferred;
                }
                else if (DocPathHintRe.IsMatch(kv.Key) &&
                    !kv.Value.Any(delegate(QuarkFileEntry x) { return IsPlayableDisc(x.Name); }) &&
                    !CollectionBundleRe.IsMatch(GetLeafName(kv.Key)))
                {
                    var docYears = new HashSet<int>();
                    foreach (var f in kv.Value)
                    {
                        int? dy = ParseYearFromSingle(Path.GetFileNameWithoutExtension(f.Name ?? ""));
                        if (dy.HasValue) docYears.Add(dy.Value);
                    }
                    var sortedDoc = new List<QuarkFileEntry>(kv.Value);
                    sortedDoc.Sort(delegate(QuarkFileEntry a, QuarkFileEntry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                    var cleanStems = new List<string>();
                    foreach (var f in sortedDoc)
                    {
                        string st = NormalizeKey(CleanTitleCandidate(Path.GetFileNameWithoutExtension(f.Name ?? "")));
                        if (st.Length >= 2) cleanStems.Add(st);
                    }
                    string docParent = GetLeafName(kv.Key);
                    bool hasSpecificParent = !string.IsNullOrEmpty(docParent) && !IsTechnicalOrEditionOnly(docParent);
                    bool sharePrefix = false;
                    if (cleanStems.Count >= 2)
                    {
                        string first = cleanStems[0];
                        string p = first.Substring(0, Math.Min(3, first.Length));
                        int hits = 0;
                        foreach (var st in cleanStems) if (st.StartsWith(p, StringComparison.OrdinalIgnoreCase)) hits++;
                        sharePrefix = hits >= cleanStems.Count * 0.7;
                    }
                    if (docYears.Count <= 1 && (hasSpecificParent || sharePrefix))
                    {
                        var docMap = new Dictionary<string, int>();
                        for (int idx = 0; idx < sortedDoc.Count; idx++) docMap[sortedDoc[idx].Fid] = idx + 1;
                        tvClusterDirs[kv.Key] = docMap;
                    }
                }
            }

            // Step 4: Drop standalone tiny clips (<25MB) not in a TV cluster
            var eligible = new List<QuarkFileEntry>();
            foreach (var vf in cleanVideos)
            {
                string dir = GetParentDir(vf.Path);
                int? sTmp, eTmp;
                bool hasExplicit = TryParseExplicitSeasonEpisode(Path.GetFileNameWithoutExtension(vf.Name ?? ""), vf.Path, out sTmp, out eTmp);
                if (smartIntentFilter && !tvClusterDirs.ContainsKey(dir) && !hasExplicit && vf.Size > 0 && vf.Size < 25L * 1024 * 1024)
                {
                    filteredNoise++;
                    continue;
                }
                eligible.Add(vf);
            }

            // Step 5: Smart multi-signal title extraction + grouping
            var groups = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
            long now = JsonHelper.NowMs();

            foreach (var vf in eligible)
            {
                string baseName = Path.GetFileNameWithoutExtension(vf.Name ?? "");
                string ext = Path.GetExtension(vf.Name ?? "").TrimStart('.').ToLowerInvariant();
                string dir = GetParentDir(vf.Path);
                string parentFolderName = GetLeafName(dir);

                int? season = null;
                int? episode = null;
                bool isTv = TryParseExplicitSeasonEpisode(baseName, vf.Path, out season, out episode);
                Dictionary<string, int> cluster;
                if (!isTv && tvClusterDirs.TryGetValue(dir, out cluster))
                {
                    int epVal;
                    if (cluster.TryGetValue(vf.Fid, out epVal))
                    {
                        isTv = true;
                        episode = epVal;
                        season = ExtractSeasonFromPath(vf.Path) ?? 1;
                    }
                }
                // Single-episode folder fallback (e.g. `/黑镜/Season 1/01.mkv` or `/剧集/庆余年/01.mkv` with only 1 episode saved)
                if (!isTv)
                {
                    int singleEp;
                    string singlePre;
                    if (TryParseLooseEpisodeNumber(baseName, out singleEp, out singlePre) && string.IsNullOrEmpty(singlePre))
                    {
                        int? pathSeason = ExtractSeasonFromPath(vf.Path);
                        if (pathSeason.HasValue || TvPathHintRe.IsMatch(vf.Path ?? ""))
                        {
                            isTv = true;
                            episode = singleEp;
                            season = pathSeason ?? 1;
                        }
                    }
                }

                int? year = ParseBestYear(baseName, vf.Path);
                string primaryTitle, enAlias;
                ExtractBestTitleAndAlias(baseName, vf.Path, isTv, rootName, out primaryTitle, out enAlias);
                if (string.IsNullOrWhiteSpace(primaryTitle)) primaryTitle = baseName;

                string kind = isTv ? "tv" : "movie";
                string category = InferCategory(vf.Path, isTv);
                string normTitle = NormalizeKey(primaryTitle);
                string key = kind + ":" + normTitle + ":" + (isTv ? "" : (year.HasValue ? year.Value.ToString() : ""));

                MediaItem item;
                if (!groups.TryGetValue(key, out item))
                {
                    item = new MediaItem
                    {
                        Id = (isTv ? "t_" : "m_") + AppStore.Sha1Short(key, 14),
                        Key = key,
                        Provider = string.IsNullOrEmpty(vf.Provider) ? "quark" : vf.Provider,
                        Kind = kind,
                        Category = category,
                        Title = primaryTitle,
                        RawTitle = primaryTitle,
                        AltTitle = enAlias ?? "",
                        Year = year,
                        Season = season,
                        AddedAt = vf.UpdatedAt > 0 ? vf.UpdatedAt : now,
                        UpdatedAt = now,
                        SourceRootName = rootName ?? "",
                        SourcePath = vf.Path ?? ""
                    };
                    groups[key] = item;
                }
                if (string.IsNullOrEmpty(item.AltTitle) && !string.IsNullOrEmpty(enAlias)) item.AltTitle = enAlias;
                if (year.HasValue && (!item.Year.HasValue || (isTv && year.Value < item.Year.Value))) item.Year = year;

                item.Files.Add(new MediaFile
                {
                    Provider = string.IsNullOrEmpty(vf.Provider) ? "quark" : vf.Provider,
                    Fid = vf.Fid,
                    PickCode = vf.PickCode ?? "",
                    Name = vf.Name,
                    Path = vf.Path,
                    Size = vf.Size,
                    Season = season,
                    Episode = episode,
                    Quality = ParseQuality(vf.Name, parentFolderName),
                    Ext = ext,
                    UpdatedAt = vf.UpdatedAt
                });
            }

            var result = new List<MediaItem>(groups.Values);
            foreach (var it in result)
            {
                if (it.Kind == "tv")
                {
                    it.Files = DeduplicateTvEpisodes(it.Files);
                    it.Files.Sort(delegate(MediaFile a, MediaFile b)
                    {
                        int sa = a.Season ?? 1, sb = b.Season ?? 1;
                        if (sa != sb) return sa.CompareTo(sb);
                        int ea = a.Episode ?? 0, eb = b.Episode ?? 0;
                        if (ea != eb) return ea.CompareTo(eb);
                        return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    });
                }
                else
                {
                    it.Files.Sort(delegate(MediaFile a, MediaFile b) { return b.Size.CompareTo(a.Size); });
                }
                if (it.Files.Count > 0) it.DefaultFid = it.Files[0].Fid;
            }

            AttachSubtitlesByPath(result, subs);
            return new GroupingResult { Items = result, FilteredNoiseCount = filteredNoise };
        }

        /// <summary>
        /// When a TV season folder contains multiple editions of the exact same (Season, Episode)
        /// (e.g. `内嵌简英双语字幕 4K修复`, `全弹幕版 1080P`, `外挂简英双语字幕 1020P`),
        /// pick the single best clean edition per (Season, Episode) so episode buttons aren't
        /// tripled and auto-next doesn't replay the same episode 3 times.
        /// </summary>
        public static List<MediaFile> DeduplicateTvEpisodes(List<MediaFile> files)
        {
            if (files == null || files.Count <= 1) return files ?? new List<MediaFile>();
            var bestByKey = new Dictionary<string, MediaFile>(StringComparer.OrdinalIgnoreCase);
            var noSe = new List<MediaFile>();

            foreach (var f in files)
            {
                if (!f.Episode.HasValue)
                {
                    noSe.Add(f);
                    continue;
                }
                string prov = string.IsNullOrEmpty(f.Provider) ? "quark" : f.Provider.ToLowerInvariant();
                string k = prov + ":" + (f.Season ?? 1) + ":" + f.Episode.Value;
                MediaFile cur;
                if (!bestByKey.TryGetValue(k, out cur) || ScoreTvEditionFile(f) > ScoreTvEditionFile(cur))
                {
                    bestByKey[k] = f;
                }
            }
            var outList = new List<MediaFile>(bestByKey.Values);
            outList.AddRange(noSe);
            return outList;
        }

        public static List<MediaFile> CollapseBestEpisodeAcrossProviders(List<MediaFile> files)
        {
            if (files == null || files.Count <= 1) return files ?? new List<MediaFile>();
            var bestBySe = new Dictionary<string, MediaFile>();
            var noSe = new List<MediaFile>();
            foreach (var f in files)
            {
                if (!f.Episode.HasValue)
                {
                    noSe.Add(f);
                    continue;
                }
                string k = (f.Season ?? 1) + ":" + f.Episode.Value;
                MediaFile cur;
                if (!bestBySe.TryGetValue(k, out cur) || ScoreTvEditionFile(f) > ScoreTvEditionFile(cur))
                    bestBySe[k] = f;
            }
            var outList = new List<MediaFile>(bestBySe.Values);
            outList.AddRange(noSe);
            outList.Sort(delegate(MediaFile a, MediaFile b)
            {
                int sa = a.Season ?? 1, sb = b.Season ?? 1;
                if (sa != sb) return sa.CompareTo(sb);
                int ea = a.Episode ?? 0, eb = b.Episode ?? 0;
                if (ea != eb) return ea.CompareTo(eb);
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return outList;
        }

        public static int ScoreTvEditionFile(MediaFile f)
        {
            int sc = 0;
            string res = f.Quality != null ? (f.Quality.Resolution ?? "") : "";
            if (res == "4K") sc += 45;
            else if (res == "2K") sc += 32;
            else if (res == "1080P") sc += 22;
            else if (res == "720P") sc += 10;

            string src = f.Quality != null ? (f.Quality.Source ?? "") : "";
            if (src == "REMUX") sc += 12;
            else if (src == "BluRay") sc += 8;
            else if (src == "WEB-DL") sc += 5;

            string path = f.Path ?? "";
            if (!path.Contains("弹幕")) sc += 18;
            if (f.Quality != null && f.Quality.Hdr) sc += 4;
            sc += (int)Math.Min(12, f.Size / (250L * 1024 * 1024));
            return sc;
        }

        private static bool IsNonCinemaNoise(QuarkFileEntry vf)
        {
            string baseName = Path.GetFileNameWithoutExtension(vf.Name ?? "");
            string fullPath = vf.Path ?? "";
            string parentName = GetLeafName(GetParentDir(fullPath));

            if (PersonalFileRe.IsMatch(baseName)) return true;
            if (PersonalPathRe.IsMatch(fullPath)) return true;
            if (CourseEpRe.IsMatch(baseName) && !TvPathHintRe.IsMatch(fullPath)) return true;
            if (ExtraNoiseRe.IsMatch(baseName) || ExtraNoiseRe.IsMatch(parentName))
            {
                if (vf.Size == 0 || vf.Size < 900L * 1024 * 1024) return true;
            }
            if (ShortOpEdRe.IsMatch(baseName) && (vf.Size == 0 || vf.Size < 450L * 1024 * 1024)) return true;
            return false;
        }

        private static Dictionary<string, int> InferDirectoryEpisodeCluster(List<QuarkFileEntry> dirFiles, string dirPath)
        {
            if (dirFiles.Any(delegate(QuarkFileEntry f) { return SequelPartRe.IsMatch(f.Name ?? ""); })) return null;
            var distinctYears = new HashSet<int>();
            foreach (var f in dirFiles)
            {
                int? y = ParseYearFromSingle(Path.GetFileNameWithoutExtension(f.Name ?? ""));
                if (y.HasValue) distinctYears.Add(y.Value);
            }
            if (distinctYears.Count >= 2) return null;

            var extracted = new Dictionary<string, int>();
            var prefixes = new List<string>();
            int explicitCount = 0;

            foreach (var vf in dirFiles)
            {
                string baseName = Path.GetFileNameWithoutExtension(vf.Name ?? "");
                int? s, e;
                if (TryParseExplicitSeasonEpisode(baseName, vf.Path, out s, out e) && e.HasValue)
                {
                    explicitCount++;
                    extracted[vf.Fid] = e.Value;
                    continue;
                }
                int epNum;
                string prefix;
                if (TryParseLooseEpisodeNumber(baseName, out epNum, out prefix))
                {
                    extracted[vf.Fid] = epNum;
                    prefixes.Add(NormalizeKey(prefix));
                }
            }

            if (explicitCount >= 2 && extracted.Count >= dirFiles.Count * 0.6) return extracted;
            if (extracted.Count >= 2 && extracted.Count >= dirFiles.Count * 0.7)
            {
                var uniq = new HashSet<int>(extracted.Values);
                if (uniq.Count < 2) return null;
                int minEp = uniq.Min(), maxEp = uniq.Max();
                if (minEp < 0 || minEp > 500 || maxEp > 1500) return null;

                var nonEmpty = prefixes.Where(delegate(string p) { return p.Length > 0; }).ToList();
                if (nonEmpty.Count == 0) return extracted;
                int dominant = nonEmpty.GroupBy(delegate(string p) { return p; }).Max(delegate(IGrouping<string, string> g) { return g.Count(); });
                if (dominant >= nonEmpty.Count * 0.65) return extracted;

                // Support per-episode subtitle filenames (`01 漫长的秋天.mkv`, `02 响亮的名字.mkv`, ...) inside a specific show/season folder!
                string parentLeaf = GetLeafName(dirPath);
                bool hasSeasonOrTvHint = ExtractSeasonFromPath(dirPath) != null || TvPathHintRe.IsMatch(dirPath ?? "") || DocPathHintRe.IsMatch(dirPath ?? "") || VarietyPathHintRe.IsMatch(dirPath ?? "");
                bool isSpecificShowDir = !string.IsNullOrEmpty(parentLeaf)
                    && !IsTechnicalOrEditionOnly(parentLeaf)
                    && !CollectionBundleRe.IsMatch(parentLeaf)
                    && !MovieCollectionDirRe.IsMatch(parentLeaf);
                bool isContiguousSeq = uniq.Count >= 3 && minEp <= 2 && maxEp <= uniq.Count + 4;
                if ((hasSeasonOrTvHint && minEp <= 5) || (isSpecificShowDir && isContiguousSeq))
                    return extracted;
            }
            return null;
        }

        private static bool TryParseLooseEpisodeNumber(string baseName, out int epNum, out string prefix)
        {
            epNum = 0;
            prefix = "";
            string s = Regex.Replace(baseName ?? "", @"[\[【\(（][^\]】\)）]*(?:4k|2k|1080[pi]|720p|hdr|sdr|hevc|x265|x264|中字|双语|国语|粤语|字幕|修复|未删减|高码|蓝光|原盘|WEB)[^\]】\)）]*[\]】\)）]", " ", RegexOptions.IgnoreCase);
            string stripped = StripTechnicalTags(s).Trim(' ', '-', '_', '.', '·');
            if (stripped.Length == 0) return false;

            Match m = Regex.Match(stripped, @"^0*(\d{1,3})$");
            if (m.Success)
            {
                int n = int.Parse(m.Groups[1].Value);
                if (n >= 1 && n <= 999 && !ResolutionNums.Contains(n)) { epNum = n; return true; }
            }
            m = Regex.Match(stripped, @"^(.*?)[\s._\-\(\[【（]+0*(\d{1,3})[\)\]】）]?$");
            if (m.Success)
            {
                string pre = m.Groups[1].Value.Trim();
                int n = int.Parse(m.Groups[2].Value);
                if (n >= 1 && n <= 999 && !ResolutionNums.Contains(n) && !pre.EndsWith("第"))
                {
                    epNum = n;
                    prefix = pre;
                    return true;
                }
            }
            m = Regex.Match(stripped, @"^0*(\d{1,3})[\s._\-]+(.+)$");
            if (m.Success)
            {
                int n = int.Parse(m.Groups[1].Value);
                if (n >= 1 && n <= 999 && !ResolutionNums.Contains(n))
                {
                    epNum = n;
                    prefix = m.Groups[2].Value.Trim();
                    return true;
                }
            }
            return false;
        }

        private static void ExtractBestTitleAndAlias(string baseName, string fullPath, bool isTv, string rootName, out string primary, out string enAlias)
        {
            string fileCand = CleanTitleCandidate(baseName);
            var segs = (fullPath ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            string normRoot = NormalizeKey(rootName ?? "");

            string folderCand = "";
            string folderRaw = "";
            int folderScore = -999;
            string rootFallbackCand = "";
            string rootFallbackRaw = "";
            int lastDir = segs.Length - 2;
            for (int i = lastDir; i >= Math.Max(0, lastDir - 4); i--)
            {
                string seg = segs[i].Trim();
                if (IsTechnicalOrEditionOnly(seg)) continue;

                string cleaned = CleanFolderCandidate(seg, isTv);
                bool cleanedIsYearTitle = cleaned.Length == 4 && cleaned.All(char.IsDigit) && (cleaned.StartsWith("19") || cleaned.StartsWith("20"));
                if (cleaned.Length < 2 || (!cleanedIsYearTitle && IsTechnicalOrEditionOnly(cleaned))) continue;

                // Prefer inner show/movie folder over user's scan root folder,
                // BUT remember scan root as fallback when all inner dirs were Season/4K/edition folders!
                if (i == 0 && segs.Length >= 3 && !string.IsNullOrEmpty(normRoot) && NormalizeKey(seg) == normRoot)
                {
                    rootFallbackCand = cleaned;
                    rootFallbackRaw = seg;
                    continue;
                }

                int depthFromFile = lastDir - i;
                int sc = ScoreTitleCandidate(cleaned, seg) - depthFromFile * 4;
                if (sc > folderScore)
                {
                    folderScore = sc;
                    folderCand = cleaned;
                    folderRaw = seg;
                }
            }
            if (string.IsNullOrEmpty(folderCand) && !string.IsNullOrEmpty(rootFallbackCand))
            {
                folderCand = rootFallbackCand;
                folderRaw = rootFallbackRaw;
                folderScore = ScoreTitleCandidate(folderCand, folderRaw);
            }

            int fileScore = ScoreTitleCandidate(fileCand, baseName ?? "");
            bool allDigits = fileCand.Length > 0 && fileCand.All(char.IsDigit);
            bool isYearTitle = allDigits && fileCand.Length == 4 && (fileCand.StartsWith("19") || fileCand.StartsWith("20"));
            bool isGenericOrEmptyFile = fileCand.Length < 2
                || (allDigits && !isYearTitle)
                || GenericFileStemRe.IsMatch(fileCand)
                || IsTechnicalOrEditionOnly(fileCand);
            // In TV folders, filenames starting with a bare episode index (`01 副标题.mkv`, `01.EpisodeName.mkv`) carry an episode subtitle rather than the series name.
            bool isBareEpPrefixedTvFile = isTv && Regex.IsMatch((baseName ?? "").Trim(), @"^0*\d{1,3}(?:[\s._\-]+|$)");

            string chosenRaw;
            if (isGenericOrEmptyFile || (isBareEpPrefixedTvFile && !string.IsNullOrEmpty(folderCand)))
                chosenRaw = !string.IsNullOrEmpty(folderCand) ? folderCand : fileCand;
            else if (isTv && !string.IsNullOrEmpty(folderCand) && folderScore >= fileScore + 15) chosenRaw = folderCand;
            else if (!string.IsNullOrEmpty(folderCand) && fileScore < 10 && folderScore > fileScore) chosenRaw = folderCand;
            else chosenRaw = fileCand;

            SplitBilingualTitle(chosenRaw, out primary, out enAlias);

            // Only adopt Chinese folder title over an English filename when the folder is CLEAN (not obfuscated / not a collection bundle)
            if (!HasCjk(primary) && HasCjk(folderCand) && !IsObfuscatedText(folderRaw) && !CollectionBundleRe.IsMatch(folderRaw))
            {
                string fPrim, fEn;
                SplitBilingualTitle(folderCand, out fPrim, out fEn);
                if (fPrim.Length >= 2)
                {
                    if (string.IsNullOrEmpty(enAlias) && !GenericFileStemRe.IsMatch(primary)) enAlias = primary;
                    if ((!isTv && !SequelPartRe.IsMatch(fPrim)) || isTv) primary = fPrim;
                }
            }
            if (string.IsNullOrWhiteSpace(primary)) primary = chosenRaw;
        }

        private static int ScoreTitleCandidate(string cleaned, string raw)
        {
            if (string.IsNullOrEmpty(cleaned) || cleaned.Length < 2) return -100;
            bool allDigits = cleaned.All(char.IsDigit);
            bool isYearTitle = allDigits && cleaned.Length == 4 && (cleaned.StartsWith("19") || cleaned.StartsWith("20"));
            if (allDigits && !isYearTitle) return -90;
            if (!isYearTitle && (GenericFileStemRe.IsMatch(cleaned) || IsTechnicalOrEditionOnly(cleaned))) return -85;
            int sc = 20;
            if (IsObfuscatedText(raw ?? "")) sc -= 60;
            if (CollectionBundleRe.IsMatch(raw ?? "")) sc -= 55;
            if (HasCjk(cleaned)) sc += 25;
            if (cleaned.Length >= 2 && cleaned.Length <= 28) sc += 10;
            if (cleaned.Length > 40) sc -= 15;
            return sc;
        }

        private static void SplitBilingualTitle(string title, out string primary, out string enAlias)
        {
            string t = (title ?? "").Trim();
            Match m = Regex.Match(t, @"^([\u4e00-\u9fa5][\u4e00-\u9fa5\d：:·\-\s]{0,30})\s+([A-Za-z][A-Za-z0-9\s:'\-]{2,})$");
            if (m.Success && m.Groups[1].Value.Trim().Length >= 2)
            {
                primary = m.Groups[1].Value.Trim();
                enAlias = m.Groups[2].Value.Trim();
                return;
            }
            m = Regex.Match(t, @"^([A-Za-z][A-Za-z0-9\s:'\-]{2,})\s+([\u4e00-\u9fa5][\u4e00-\u9fa5\d：:·\-\s]{1,30})$");
            if (m.Success && m.Groups[2].Value.Trim().Length >= 2)
            {
                primary = m.Groups[2].Value.Trim();
                enAlias = m.Groups[1].Value.Trim();
                return;
            }
            primary = t;
            enAlias = HasCjk(t) ? "" : t;
        }

        private static string InferCategory(string fullPath, bool isTv)
        {
            string p = fullPath ?? "";
            if (Regex.IsMatch(p, @"(纪录片|记录片|documentary|bbc|国家地理|探索频道|discovery|nhk)", RegexOptions.IgnoreCase)) return "documentary";
            if (Regex.IsMatch(p, @"(综艺|真人秀|脱口秀|晚会|演唱会|concert|variety)", RegexOptions.IgnoreCase)) return "variety";
            if (Regex.IsMatch(p, @"(动漫|动画|番剧|国漫|日漫|anime|ova|oad)", RegexOptions.IgnoreCase)) return "anime";
            return isTv ? "tv" : "movie";
        }

        private static int? ParseChineseEpisodeNum(string raw)
        {
            string t = (raw ?? "").Trim();
            if (t.Length == 0) return null;
            int val;
            if (int.TryParse(t, out val)) return (val >= 1 && val <= 999) ? (int?)val : null;
            if (t == "十") return 10;
            if (t == "百") return 100;
            int total = 0, cur = 0;
            bool saw = false;
            foreach (char ch in t)
            {
                int d = -1;
                switch (ch)
                {
                    case '零': d = 0; break; case '一': d = 1; break; case '二': case '两': d = 2; break;
                    case '三': d = 3; break; case '四': d = 4; break; case '五': d = 5; break;
                    case '六': d = 6; break; case '七': d = 7; break; case '八': d = 8; break; case '九': d = 9; break;
                }
                if (d >= 0) { cur = d; saw = true; }
                else if (ch == '十') { total += ((cur == 0 && !saw) ? 1 : cur) * 10; cur = 0; saw = true; }
                else if (ch == '百') { total += ((cur == 0 && !saw) ? 1 : cur) * 100; cur = 0; saw = true; }
                else return null;
            }
            int res = total + cur;
            return (res >= 1 && res <= 999) ? (int?)res : null;
        }

        private static bool TryParseExplicitSeasonEpisode(string name, string fullPath, out int? season, out int? episode)
        {
            season = null;
            episode = null;

            Match m = Regex.Match(name ?? "", @"[Ss](\d{1,2})\s*[Ee][Pp]?(\d{1,4})");
            if (m.Success)
            {
                season = int.Parse(m.Groups[1].Value);
                episode = int.Parse(m.Groups[2].Value);
                return true;
            }
            m = Regex.Match(name ?? "", @"第\s*([一二三四五六七八九十百\d]{1,4})\s*[集话話期回篇]");
            if (m.Success)
            {
                int? epNum = ParseChineseEpisodeNum(m.Groups[1].Value);
                if (epNum.HasValue)
                {
                    episode = epNum.Value;
                    season = ExtractSeasonFromPath(fullPath ?? name) ?? 1;
                    return true;
                }
            }
            m = Regex.Match(name ?? "", @"(?:^|[\s._\-\[\(【（])0*(\d{1,3})\s*[集话話期](?:$|[\s._\-\]\)】）])");
            if (m.Success)
            {
                episode = int.Parse(m.Groups[1].Value);
                season = ExtractSeasonFromPath(fullPath ?? name) ?? 1;
                return true;
            }
            m = Regex.Match(name ?? "", @"(?:^|[\s._\-\[\(【（])[Ee][Pp]?0*(\d{1,3})(?:$|[\s._\-\]\)】）\u4e00-\u9fa5])");
            if (m.Success)
            {
                season = ExtractSeasonFromPath(fullPath ?? name) ?? 1;
                episode = int.Parse(m.Groups[1].Value);
                return true;
            }
            if (DocPathHintRe.IsMatch(fullPath ?? "") || DocPathHintRe.IsMatch(name ?? "") || VarietyPathHintRe.IsMatch(fullPath ?? ""))
            {
                m = Regex.Match(name ?? "", @"(?:\b(?:Part|Pt)\.?\s*0*(\d{1,2})\b|(?:^|[\s._\-\[\(【（])[Pp]0*(\d{1,2})(?:$|[\s._\-\]\)】）\u4e00-\u9fa5]))", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string rawEp = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                    episode = int.Parse(rawEp);
                    season = ExtractSeasonFromPath(fullPath ?? name) ?? 1;
                    return true;
                }
            }
            return false;
        }

        private static int? ExtractSeasonFromPath(string path)
        {
            var segs = (path ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = segs.Length - 1; i >= 0; i--)
            {
                Match m = Regex.Match(segs[i], @"第\s*(\d{1,2}|[一二三四五六七八九十]+)\s*季|[Ss]eason\s*0?(\d{1,2})|(?:^|[\s._\-\[])[Ss]0?(\d{1,2})(?:$|[\s._\-\]])");
                if (!m.Success) continue;
                string raw = m.Groups[1].Success ? m.Groups[1].Value : (m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
                int val;
                if (int.TryParse(raw, out val)) return val;
                switch (raw)
                {
                    case "一": return 1; case "二": return 2; case "三": return 3; case "四": return 4; case "五": return 5;
                    case "六": return 6; case "七": return 7; case "八": return 8; case "九": return 9; case "十": return 10;
                }
            }
            return null;
        }

        /// <summary>
        /// Walks from filename -> closest parent -> outer ancestor so a specific movie/show year
        /// like `钢之炼金术师（2003）` or `香巴拉的征服者（2005）` is NEVER shadowed by an outer
        /// collection wrapper like `D 钢JJ金术师FA (2009)`.
        /// </summary>
        private static int? ParseBestYear(string baseName, string fullPath)
        {
            int? y = ParseYearFromSegment(baseName);
            if (y.HasValue) return y;

            var segs = (fullPath ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            bool sawSpecificChild = false;
            for (int i = segs.Length - 2; i >= 0; i--)
            {
                string seg = segs[i].Trim();
                // Stop climbing once we hit a multi-work collection folder if we already passed a specific child folder
                if (sawSpecificChild && CollectionBundleRe.IsMatch(seg)) break;

                int? sy = ParseYearFromSegment(seg);
                if (sy.HasValue) return sy;

                if (!IsTechnicalOrEditionOnly(seg)) sawSpecificChild = true;
            }
            return null;
        }

        private static int? ParseYearFromSegment(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            Match m = Regex.Match(s, @"[\(（]\s*(19[4-9]\d|20[0-3]\d)(?:-\d{1,2})?\s*[\)）]");
            if (m.Success) return int.Parse(m.Groups[1].Value);
            return ParseYearFromSingle(s);
        }

        private static int? ParseYearFromSingle(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string cleaned = Regex.Replace(s, @"(19|20)\d{2}年(?:重新|修复|重制|重映|4k)", "", RegexOptions.IgnoreCase);
            MatchCollection ms = Regex.Matches(cleaned, @"(?<!\d)(19[4-9]\d|20[0-3]\d)(?!\d)");
            if (ms.Count > 0)
            {
                int y;
                if (int.TryParse(ms[ms.Count - 1].Groups[1].Value, out y)) return y;
            }
            return null;
        }

        private static string StripTechnicalTags(string raw)
        {
            string s = raw ?? "";
            s = Regex.Replace(s, @"\b(3840x2160|1920x1080|1280x720|2160p|1440p|1080[pi]|1020p|720p|480p|4k|2k|uhd|hdr10?\+?|sdr|dovi|dv|blu-?ray|bdrip|bdremux|web-?dl|webrip|remux|extended|directors?\.?cut|uncut|unrated|x\.?265|x\.?264|h\.?265|h\.?264|hevc|avc|10bit|8bit|atmos|truehd|flac|aac\d*(?:\.\d+)?|dts(?:-?hd)?|ddp\d*(?:\.\d+)?|ac3|2audio|v\d+(?:\.\d+)?)\b.*$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"((?:全|无)?弹幕版?|(?:内嵌|内封|外挂|软|硬|特效|人工|官方|原版)(?:双语|简英|繁英|中英|中日|简中|繁中|简体|繁体|多国|纯英|国英|国粤)?(?:字幕|中字|双字|简中|繁中)?|限定版|加长版|导演剪辑版|未删减版?|蓝光原盘|修复版|深度修复|4K修复|珍藏版|收藏版|高码率|国英双语|国粤双语|国英多音轨|中英双字|简英双语字幕|英语中字|已更新|全\d+集|共\d+集|全\d+季|共\d+季|全?\d+-\d+季|\d+(?:\.\d+)?G).*$", "", RegexOptions.IgnoreCase);
            return s;
        }

        private static string CleanTitleCandidate(string baseName)
        {
            string s = baseName ?? "";
            var brackets = Regex.Matches(s, @"\[([^\]]+)\]");
            if (brackets.Count > 0 && s.StartsWith("["))
            {
                foreach (Match bm in brackets)
                {
                    string v = bm.Groups[1].Value.Trim();
                    if (HasCjk(v) && !Regex.IsMatch(v, @"(合集|全系列|字幕|音轨|蓝光|原盘|杜比|压制|国英|中字|4K|HDR|修复|高码率)", RegexOptions.IgnoreCase))
                    {
                        string after = s.Substring(bm.Index + bm.Length);
                        after = Regex.Replace(after, @"\[[^\]]*\]|【[^】]*】", " ");
                        after = Regex.Replace(after, @"[Ss]\d{1,2}\s*[Ee][Pp]?\d{1,4}.*$", "");
                        after = Regex.Replace(after, @"(?<!\d)(19[4-9]\d|20[0-3]\d)(?!\d).*$", "");
                        after = StripTechnicalTags(Regex.Replace(after, @"[._]+", " ")).Trim(' ', '-', '_', '.', '：', ':');
                        return (after.Length >= 4 && !HasCjk(after)) ? (v + " " + after) : v;
                    }
                }
            }

            s = Regex.Replace(s, @"《([^》]+)》", "$1 ");
            s = Regex.Replace(s, @"\[[^\]]*\]|【[^】]*】|「[^」]*」|『[^』]*』", " ");
            s = Regex.Replace(s, @"[\(（][^\)）]*(3840|1920|2160|1080|1020|720|4k|hdr|sdr|bluray|bdrip|\bbd\b|web|x\.?265|x\.?264|hevc|flac|aac|atmos|truehd|国语|中字|字幕|限定|加长|未删减|已更新|修复|弹幕)[^\)）]*[\)）]", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"[\(（]\s*(19[4-9]\d|20[0-3]\d)(?:-\d{1,2})?\s*[\)）].*$", "");
            s = Regex.Replace(s, @"[Ss]\d{1,2}\s*[Ee][Pp]?\d{1,4}.*$", "");
            s = Regex.Replace(s, @"第\s*[一二三四五六七八九十百\d]{1,4}\s*[集话話期回篇].*$", "");
            s = Regex.Replace(s, @"(?:^|[\s._\-])0*\d{1,3}\s*[集话話期](?:$|[\s._\-].*$)", "");
            s = Regex.Replace(s, @"(?:^|[\s._\-])[Ee][Pp]?0*\d{1,4}(?:$|[\s._\-\u4e00-\u9fa5].*$)", "");
            s = Regex.Replace(s, @"(?<=\S)\s*(?<!\d)(19[4-9]\d|20[0-3]\d)(?!\d).*$", "");
            s = StripTechnicalTags(s);
            s = Regex.Replace(s, @"[._]+", " ");
            s = CollapseSpacedCjk(s);
            string resTitle = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '_', '.', '：', ':', '(', '（');
            string withoutCh = ChannelPrefixRe.Replace(resTitle, "").Trim(' ', '-', '_', '.', '：', ':', '(', '（');
            return withoutCh.Length >= 2 ? withoutCh : resTitle;
        }

        private static string CleanFolderCandidate(string folderName, bool isTv)
        {
            string rawTrim = (folderName ?? "").Trim();
            string s = rawTrim;
            // Strip Quark single-letter sorting index prefix (e.g. "E 是II相", "B 奥G赛", "A 大BB朝1566")
            s = Regex.Replace(s, @"^[A-Za-z]\s+(?=[\u4e00-\u9fa5《\[【])", "");
            s = Regex.Replace(s, @"《([^》]+)》", "$1 ");
            s = Regex.Replace(s, @"\[[^\]]*\]|【[^】]*】|「[^」]*」|『[^』]*』", " ");
            s = Regex.Replace(s, @"[\(（]\s*(19[4-9]\d|20[0-3]\d)(?:-\d{1,2})?\s*[\)）].*$", "");
            s = Regex.Replace(s, @"[\(（][^\)）]*(已更新|全\d+集|共\d+集|全\d+季|共\d+季|全?\d+-\d+季|4k|1080|1020|hdr|未删减|修复|字幕|弹幕)[^\)）]*[\)）]", " ", RegexOptions.IgnoreCase);
            s = StripTechnicalTags(s);
            s = Regex.Replace(s, @"(?<=\S)\s*(?<!\d)(19[4-9]\d|20[0-3]\d)(?!\d).*$", "").Trim();
            if (isTv)
            {
                s = Regex.Replace(s, @"[\s·:：\-]*(?:第\s*(?:\d{1,2}|[一二三四五六七八九十]+)\s*季|Season\s*\d{1,2}|S0?\d{1,2})\s*$", "", RegexOptions.IgnoreCase);
            }
            s = Regex.Replace(s, @"[._]+", " ");
            s = CollapseSpacedCjk(s);
            string cleaned = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '_', '.', '：', ':', '(', '（');
            string withoutCh = ChannelPrefixRe.Replace(cleaned, "").Trim(' ', '-', '_', '.', '：', ':', '(', '（');
            if (withoutCh.Length >= 2) cleaned = withoutCh;

            // If title was inside `【片名】4K` / `[片名] HDR` brackets, recover it instead of dropping the folder!
            if (cleaned.Length < 2 || IsTechnicalOrEditionOnly(cleaned))
            {
                string fromBracket = ExtractTitleFromBrackets(rawTrim);
                if (fromBracket.Length >= 2)
                {
                    string b = StripTechnicalTags(fromBracket);
                    b = Regex.Replace(b, @"(?<=\S)\s*(?<!\d)(19[4-9]\d|20[0-3]\d)(?!\d).*$", "").Trim();
                    if (isTv)
                        b = Regex.Replace(b, @"[\s·:：\-]*(?:第\s*(?:\d{1,2}|[一二三四五六七八九十]+)\s*季|Season\s*\d{1,2}|S0?\d{1,2})\s*$", "", RegexOptions.IgnoreCase);
                    b = CollapseSpacedCjk(Regex.Replace(b, @"[._]+", " "));
                    b = Regex.Replace(b, @"\s{2,}", " ").Trim(' ', '-', '_', '.', '：', ':', '(', '（');
                    if (b.Length >= 2) return b;
                }
            }
            return cleaned;
        }

        public static string NormalizeKey(string title)
        {
            string s = StripCjkAntiCensorSeparators(title ?? "");
            return Regex.Replace(s.ToLowerInvariant(), @"[\s\p{P}\p{S}丨丶丿乀乁乚乛亅]+", "");
        }

        private static string GetParentDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return "/";
            int idx = path.LastIndexOf('/');
            return idx > 0 ? path.Substring(0, idx) : "/";
        }

        private static string GetLeafName(string dirPath)
        {
            if (string.IsNullOrEmpty(dirPath) || dirPath == "/") return "";
            int idx = dirPath.LastIndexOf('/');
            return idx >= 0 ? dirPath.Substring(idx + 1) : dirPath;
        }

        private static List<string> Tokens(string name)
        {
            string clean = Path.GetFileNameWithoutExtension(name ?? "").ToLowerInvariant();
            var list = new List<string>();
            foreach (var part in Regex.Split(clean, @"[^a-z0-9\u4e00-\u9fa5]+"))
            {
                if (part.Length >= 2) list.Add(part);
            }
            return list;
        }

        private static int MatchScore(string videoName, string subName)
        {
            var a = Tokens(videoName);
            var b = new HashSet<string>(Tokens(subName));
            if (a.Count == 0 || b.Count == 0) return 0;
            int hit = 0;
            foreach (var t in a) if (b.Contains(t)) hit++;
            int score = (int)Math.Round(100.0 * hit / a.Count);
            if (Regex.IsMatch(subName ?? "", @"(chs|chi|zh|双语|简中|中文|字幕)", RegexOptions.IgnoreCase)) score += 15;
            return score;
        }

        public static void AttachSubtitlesByPath(List<MediaItem> items, List<QuarkFileEntry> subs)
        {
            if (subs == null || subs.Count == 0) return;
            var byDir = new Dictionary<string, List<QuarkFileEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in subs)
            {
                string dir = GetParentDir(s.Path);
                List<QuarkFileEntry> list;
                if (!byDir.TryGetValue(dir, out list))
                {
                    list = new List<QuarkFileEntry>();
                    byDir[dir] = list;
                }
                list.Add(s);
            }

            foreach (var item in items)
            {
                var videoDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var parentDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in item.Files)
                {
                    string d = GetParentDir(f.Path);
                    videoDirs.Add(d);
                    dirs.Add(d);
                    string prefix = d == "/" ? "" : d;
                    dirs.Add(prefix + "/sub");
                    dirs.Add(prefix + "/subs");
                    dirs.Add(prefix + "/subtitles");
                    dirs.Add(prefix + "/subtitle");
                    dirs.Add(prefix + "/字幕");
                    if (d != "/")
                    {
                        string parent = GetParentDir(d);
                        dirs.Add(parent);
                        if (parent != "/") parentDirs.Add(parent);
                        string pPrefix = parent == "/" ? "" : parent;
                        dirs.Add(pPrefix + "/sub");
                        dirs.Add(pPrefix + "/subs");
                        dirs.Add(pPrefix + "/subtitles");
                        dirs.Add(pPrefix + "/subtitle");
                        dirs.Add(pPrefix + "/字幕");
                    }
                }
                // Include ALL recursive subtitle folders under any episode/video folder, plus any nested
                // tree under a show-root subtitle folder (e.g. "Subs/Show.S01E01.1080p/", "Subs/Season 1/简体/", "外挂/双语/")
                var extraSubDirs = new List<string>();
                foreach (var kv in byDir)
                {
                    if (dirs.Contains(kv.Key)) continue;
                    bool matchedDir = false;
                    foreach (var vd in videoDirs)
                    {
                        if (vd != "/" && kv.Key.StartsWith(vd.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
                        {
                            matchedDir = true;
                            break;
                        }
                    }
                    if (!matchedDir)
                    {
                        foreach (var pd in parentDirs)
                        {
                            string pBase = pd.TrimEnd('/') + "/";
                            if (kv.Key.StartsWith(pBase, StringComparison.OrdinalIgnoreCase))
                            {
                                string rel = kv.Key.Substring(pBase.Length);
                                int slash = rel.IndexOf('/');
                                string firstSeg = slash >= 0 ? rel.Substring(0, slash) : rel;
                                if (Regex.IsMatch(firstSeg, @"(sub|字幕|外挂|特效|简繁|双语|srt|ass|sup|idx|vtt)", RegexOptions.IgnoreCase))
                                {
                                    matchedDir = true;
                                    break;
                                }
                            }
                        }
                    }
                    if (!matchedDir)
                    {
                        string pDir = GetParentDir(kv.Key);
                        string leaf = kv.Key.Substring(kv.Key.LastIndexOf('/') + 1);
                        if (dirs.Contains(pDir) && Regex.IsMatch(leaf, @"(sub|字幕|外挂|特效|简繁|双语|srt|ass)", RegexOptions.IgnoreCase))
                            matchedDir = true;
                    }
                    if (matchedDir) extraSubDirs.Add(kv.Key);
                }
                foreach (var ed in extraSubDirs) dirs.Add(ed);

                var cands = new List<Tuple<QuarkFileEntry, int>>();
                var seenFids = new HashSet<string>();
                foreach (var d in dirs)
                {
                    List<QuarkFileEntry> list;
                    if (!byDir.TryGetValue(d, out list)) continue;
                    foreach (var s in list)
                    {
                        if (!seenFids.Add(s.Fid)) continue;
                        int best = 0;
                        foreach (var f in item.Files)
                        {
                            int sc = MatchScore(f.Name, s.Name);
                            if (sc > best) best = sc;
                        }
                        cands.Add(Tuple.Create(s, best));
                    }
                }
                if (cands.Count == 0) continue;
                cands.Sort(delegate(Tuple<QuarkFileEntry, int> x, Tuple<QuarkFileEntry, int> y)
                {
                    int cmp = y.Item2.CompareTo(x.Item2);
                    return cmp != 0 ? cmp : string.Compare(x.Item1.Name, y.Item1.Name, StringComparison.OrdinalIgnoreCase);
                });

                item.Subtitles.Clear();
                int take = Math.Min(Math.Max(2000, item.Files.Count * 16), cands.Count);
                for (int i = 0; i < take; i++)
                {
                    var s = cands[i].Item1;
                    item.Subtitles.Add(new SubtitleTrack
                    {
                        Provider = string.IsNullOrEmpty(s.Provider) ? "quark" : s.Provider,
                        Fid = s.Fid,
                        PickCode = s.PickCode ?? "",
                        Name = s.Name,
                        Path = s.Path ?? "",
                        Ext = Path.GetExtension(s.Name ?? "").TrimStart('.').ToLowerInvariant(),
                        IsDefault = i == 0
                    });
                }
                item.DefaultSubtitle = item.Subtitles[0].Fid;
            }
        }

        private static readonly Regex SubLangSuffixRe = new Regex(
            @"(?:[.\-_ ](?:zh(?:-cn|-tw|-hans|-hant)?|chs|cht|sc|tc|cn|gb|big5|chi|zho|cmn|en|eng|jp|jpn|kor|bilingual|dual|default|forced|sdh|简体|繁体|简中|繁中|双语|中英|简英|繁英|中文|特效))+$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubSeasonEpRe = new Regex(
            @"(?:^|[^a-zA-Z0-9])S0?(\d{1,2})[\s._\-x]*E[Pp]?0?(\d{1,3})(?!\d)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubNxNRe = new Regex(
            @"(?:^|[^a-zA-Z0-9])(\d{1,2})[xX]0?(\d{1,3})(?!\d)",
            RegexOptions.Compiled);

        private static readonly Regex SubSeasonOnlyRe = new Regex(
            @"(?:(?:^|[^a-zA-Z0-9])(?:S|Season[\s._\-]*)0?(\d{1,2})(?=$|[^a-zA-Z0-9])|第\s*([一二三四五六七八九十\d]{1,2})\s*季)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubEpOnlyRe = new Regex(
            @"(?:(?:^|[^a-zA-Z0-9])E[Pp]?0?(\d{1,3})(?!\d)|第\s*([零〇一二三四五六七八九十百\d]{1,4})\s*[集话話期回])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubBracketEpRe = new Regex(
            @"[\[\(【]\s*0?(\d{1,3})(?:v\d)?\s*[\]\)】]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SubTrailingEpRe = new Regex(
            @"(?:^|[\s._\-])0?(\d{1,3})(?:v\d)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static int? ParseCnOrNumInt(string raw, int maxVal)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            raw = raw.Trim();
            int n;
            if (int.TryParse(raw, out n)) return n > 0 && n <= maxVal ? (int?)n : null;
            var digits = new Dictionary<char, int>
            {
                {'零',0},{'〇',0},{'一',1},{'二',2},{'两',2},{'三',3},{'四',4},
                {'五',5},{'六',6},{'七',7},{'八',8},{'九',9}
            };
            int total = 0;
            int cur = 0;
            foreach (char ch in raw)
            {
                if (ch == '十')
                {
                    total += (cur > 0 ? cur : 1) * 10;
                    cur = 0;
                }
                else if (ch == '百')
                {
                    total += (cur > 0 ? cur : 1) * 100;
                    cur = 0;
                }
                else if (digits.ContainsKey(ch))
                {
                    cur = digits[ch];
                }
                else
                {
                    return null;
                }
            }
            total += cur;
            return total > 0 && total <= maxVal ? (int?)total : null;
        }

        private static void ExtractSubSeasonEpisode(SubtitleTrack sub, out int? season, out int? episode)
        {
            season = null;
            episode = null;
            string name = sub != null ? (sub.Name ?? "") : "";
            string stem = Path.GetFileNameWithoutExtension(name);
            string path = sub != null ? (sub.Path ?? "") : "";
            string cleanStem = SubLangSuffixRe.Replace(stem, "").Trim();

            var m = SubSeasonEpRe.Match(stem);
            if (!m.Success) m = SubNxNRe.Match(stem);
            if (m.Success)
            {
                int s, e;
                if (int.TryParse(m.Groups[1].Value, out s)) season = s;
                if (int.TryParse(m.Groups[2].Value, out e)) episode = e;
            }
            else
            {
                var ms = SubSeasonOnlyRe.Match(stem);
                if (ms.Success)
                {
                    string v = ms.Groups[1].Success ? ms.Groups[1].Value : ms.Groups[2].Value;
                    season = ParseCnOrNumInt(v, 40);
                }
                var me = SubEpOnlyRe.Match(stem);
                if (me.Success)
                {
                    string v = me.Groups[1].Success ? me.Groups[1].Value : me.Groups[2].Value;
                    episode = ParseCnOrNumInt(v, 1999);
                }
            }

            // Parent folder fallback (e.g. Subs/Show.S01E03.1080p/2_Chinese.srt or /Season 3/subs/04.chs.ass)
            if (!string.IsNullOrEmpty(path))
            {
                string dir = GetParentDir(path);
                if (!season.HasValue)
                {
                    var msPath = SubSeasonOnlyRe.Match(dir);
                    if (msPath.Success)
                    {
                        string v = msPath.Groups[1].Success ? msPath.Groups[1].Value : msPath.Groups[2].Value;
                        season = ParseCnOrNumInt(v, 40);
                    }
                }
                if (!episode.HasValue)
                {
                    string leafDir = dir.Substring(dir.LastIndexOf('/') + 1);
                    var md = SubSeasonEpRe.Match(leafDir);
                    if (!md.Success) md = SubNxNRe.Match(leafDir);
                    if (md.Success)
                    {
                        int s, e;
                        if (!season.HasValue && int.TryParse(md.Groups[1].Value, out s)) season = s;
                        if (int.TryParse(md.Groups[2].Value, out e)) episode = e;
                    }
                    else
                    {
                        var med = SubEpOnlyRe.Match(leafDir);
                        if (med.Success)
                        {
                            string v = med.Groups[1].Success ? med.Groups[1].Value : med.Groups[2].Value;
                            episode = ParseCnOrNumInt(v, 1999);
                        }
                    }
                }
            }

            // Bracketed [01] / 【02】 or trailing/bare episode ("04.chs", "Show - 03.chs") after explicit path check
            if (!episode.HasValue)
            {
                var bmMatches = SubBracketEpRe.Matches(cleanStem);
                for (int i = bmMatches.Count - 1; i >= 0; i--)
                {
                    int n;
                    if (int.TryParse(bmMatches[i].Groups[1].Value, out n) && n > 0 && n <= 999
                        && n != 264 && n != 265 && n != 480 && n != 576 && n != 720)
                    {
                        episode = n;
                        break;
                    }
                }
            }
            if (!episode.HasValue)
            {
                var tm = SubTrailingEpRe.Match(cleanStem);
                if (tm.Success)
                {
                    int n;
                    if (int.TryParse(tm.Groups[1].Value, out n) && n > 0 && n <= 999
                        && n != 264 && n != 265 && n != 480 && n != 576 && n != 720)
                    {
                        episode = n;
                    }
                }
            }
        }

        public static int ScoreSubtitleForFile(SubtitleTrack sub, MediaFile file, bool isTv)
        {
            if (sub == null) return -99999;
            string sName = sub.Name ?? "";
            string sStem = Path.GetFileNameWithoutExtension(sName).ToLowerInvariant();
            string sCleanStem = SubLangSuffixRe.Replace(sStem, "").Trim();
            string sLow = sName.ToLowerInvariant();

            int langBonus = 0;
            if (sLow.Contains("双语") || sLow.Contains("中英") || sLow.Contains("简英") || sLow.Contains("chs&eng") || sLow.Contains("chs.eng")) langBonus += 40;
            else if (sLow.Contains("简体") || sLow.Contains("chs") || sLow.Contains(".sc.") || sLow.Contains("中文") || sLow.Contains("zh")) langBonus += 25;
            if (sLow.EndsWith(".ass") || sLow.EndsWith(".ssa")) langBonus += 10;
            else if (sLow.EndsWith(".srt") || sLow.EndsWith(".vtt")) langBonus += 5;

            if (file == null) return langBonus;

            int score = langBonus;
            string vStem = Path.GetFileNameWithoutExtension(file.Name ?? "").ToLowerInvariant();

            // 1. Exact video filename stem match (highest confidence!)
            bool exactStemMatch = false;
            if (vStem.Length >= 4 && (sCleanStem == vStem || sStem == vStem || sStem.StartsWith(vStem + ".") || sStem.StartsWith(vStem + "_") || sStem.StartsWith(vStem + "-")))
            {
                score += 1200;
                exactStemMatch = true;
            }
            else if (vStem.Length >= 10 && sCleanStem.Length >= 10 && (sCleanStem.StartsWith(vStem) || vStem.StartsWith(sCleanStem)))
            {
                score += 850;
                exactStemMatch = true;
            }

            // 2. Same parent folder boost
            if (!string.IsNullOrEmpty(sub.Path) && !string.IsNullOrEmpty(file.Path))
            {
                string vDir = GetParentDir(file.Path);
                string sDir = GetParentDir(sub.Path);
                if (string.Equals(vDir, sDir, StringComparison.OrdinalIgnoreCase))
                    score += 140;
                else if (sDir.StartsWith(vDir.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
                    score += 110;
            }

            // 3. Strict multi-season & episode alignment for TV series
            if (isTv && file.Episode.HasValue)
            {
                int? subSeason;
                int? subEp;
                ExtractSubSeasonEpisode(sub, out subSeason, out subEp);

                int targetSeason = file.Season ?? 1;
                int targetEp = file.Episode.Value;

                if (subSeason.HasValue && subSeason.Value != targetSeason)
                    score -= 10000;
                else if (subSeason.HasValue && subSeason.Value == targetSeason)
                    score += 320;

                if (subEp.HasValue)
                {
                    if (subEp.Value == targetEp) score += 520;
                    else score -= 10000;
                }
                else if (!exactStemMatch)
                {
                    // Never let an unparsed-episode subtitle inside Season N/ reach the 450 auto-attach threshold
                    score -= 400;
                }
            }

            return score;
        }

        public static SubtitleTrack PickBestSubtitleForFile(List<SubtitleTrack> subs, MediaFile file, bool isTv)
        {
            if (subs == null || subs.Count == 0) return null;
            SubtitleTrack best = null;
            int bestScore = int.MinValue;
            foreach (var s in subs)
            {
                int sc = ScoreSubtitleForFile(s, file, isTv);
                if (sc > bestScore)
                {
                    bestScore = sc;
                    best = s;
                }
            }
            if (isTv && file != null && file.Episode.HasValue)
            {
                // For TV episodes, NEVER auto-attach a mismatched season/episode subtitle
                return bestScore >= 450 ? best : null;
            }
            if (best != null && bestScore > 0) return best;
            return subs.Find(delegate(SubtitleTrack s) { return s.IsDefault; }) ?? subs[0];
        }

        public static List<SubtitleTrack> SortSubtitlesForFile(List<SubtitleTrack> subs, MediaFile file, bool isTv)
        {
            var copy = subs != null ? new List<SubtitleTrack>(subs) : new List<SubtitleTrack>();
            copy.Sort(delegate(SubtitleTrack a, SubtitleTrack b)
            {
                int sa = ScoreSubtitleForFile(a, file, isTv);
                int sb = ScoreSubtitleForFile(b, file, isTv);
                int cmp = sb.CompareTo(sa);
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return copy;
        }

        /* =====================================================================
           Movie Series / Franchise Collection Grouping (Zero False Positives)
           ===================================================================== */

        private static readonly HashSet<string> GenericCollectionStopStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "我的", "我们", "一个", "世界", "中国", "大话", "最后的", "关于", "爱在", "重返", "再见", "你好", "寻找", "逃离", "走进", "回到",
            "超越", "少年", "爱情", "死亡", "生命", "时间", "人间", "秘密", "黑色", "白色", "红色", "蓝色", "金色", "暗黑", "电影", "合集",
            "系列", "全集", "精选", "经典", "高分", "奥斯卡", "豆瓣", "欧美", "华语", "日韩", "科幻", "动作", "喜剧", "恐怖", "悬疑", "动画",
            "the", "movie", "movies", "film", "films", "collection", "series", "trilogy", "saga", "boxset"
        };

        private static readonly Regex FolderSeriesHintRe = new Regex(
            @"(系列|合集|全集|三部曲|四部曲|五部曲|六部曲|七部曲|八部曲|宇宙|Collection|Trilogy|Saga|Series|Franchise|Anthology|Boxset)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex GenericCategoryFolderRe = new Regex(
            @"^(?:电影|影片|剧集|电视剧|动漫|动画|动画电影|科幻|科幻电影|动作|动作电影|喜剧|恐怖|悬疑|纪录片|华语|华语电影|欧美|欧美电影|日韩|日韩电影|高分|高分电影|经典|经典电影|奥斯卡|豆瓣.*|top\s*\d+|4k.*|1080p.*|蓝光.*|原盘.*|remux.*|电影合集|电影系列|影视|影视库|影视合集|资源|收藏|精选|未分类|夸克全部文件|115\s*全部文件|全部文件|我的网盘|来自[:：].*|movies?|films?|videos?|downloads?|share|collections?|series)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TrailingBracketNoteRe = new Regex(
            @"\s*(?:\([^)]*\)|（[^）]*）|\[[^\]]*\]|【[^】]*】)\s*$",
            RegexOptions.Compiled);

        private static readonly Regex SequelSuffixRe = new Regex(
            @"(?:\s*(?:第[一二三四五六七八九十\d]{1,2}[部集章回]|Part\s*(?:\d{1,2}|[IVX]{1,4})|Chapter\s*(?:\d{1,2}|[IVX]{1,4})|Episode\s*(?:\d{1,2}|[IVX]{1,4})|Vol\.?\s*\d{1,2}|前篇|后篇|中篇|终章|最终章|终结篇|上集|下集|上部|下部|外传|前传|续集|番外篇?)|\s+[IVX]{1,4}|\s+(?:19|20)\d{2}|(?<=[\u4e00-\u9fa5])(?:19|20)\d{2}|\s*\d{1,2})\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ChapterArcSuffixRe = new Regex(
            @"(?:\s*(?:新剧场版|剧场版|电影版|完结篇|特别篇|番外篇|外传|前篇|后篇|上篇|下篇|终章|最终章|重制版|重启版|前传|OVA|SP))+$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SpaceSubtitleChapterStartRe = new Regex(
            @"^(?:新剧场版|剧场版|电影版|完结篇|特别篇|番外篇|外传|前篇|后篇|上篇|下篇|终章|最终章|重制版|重启版|前传|特别行动|圣诞特别篇|第[一二三四五六七八九十\d]+[部季章回篇]|\d+(?:\b|[^年])|[IVX]+\b|Part\b|Vol\b|Chapter\b|OVA\b|SP\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MoviePartSplitRe = new Regex(@"[:：]", RegexOptions.Compiled);
        private static readonly Regex CjkFranchiseJoinRe = new Regex(@"^([\u4e00-\u9fa5·]{2,14})[与之]", RegexOptions.Compiled);

        private static string StripSequelAndChapter(string s)
        {
            string cur = (s ?? "").Trim();
            for (int i = 0; i < 3; i++)
            {
                string next = SequelSuffixRe.Replace(cur, "").Trim();
                next = ChapterArcSuffixRe.Replace(next, "").Trim();
                if (next == cur || !IsValidSeriesStem(next)) break;
                cur = next;
            }
            return cur;
        }

        private static int CountCjkChars(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int n = 0;
            foreach (char c in s) if (c >= 0x4E00 && c <= 0x9FFF) n++;
            return n;
        }

        private static string CleanSeriesFolderName(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return "";
            string s = folder.Trim();
            s = Regex.Replace(s, @"\[[^\]]*\]|【[^】]*】|\([^)]*\)|（[^）]*）", " ");
            s = Regex.Replace(s, @"(?:4K|2160P|1080P|720P|HDR\d*|DV|杜比视界|蓝光|原盘|Remux|高码率|国英双语|国粤双语|中英双字|特效字幕|未删减版?|收藏版|全\d+部|\d{4}\s*[-–~至]\s*\d{4})", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"[\s._\-]+", " ").Trim();
            return s;
        }

        private static bool IsValidSeriesStem(string stem)
        {
            if (string.IsNullOrWhiteSpace(stem)) return false;
            string norm = NormalizeKey(stem);
            if (string.IsNullOrEmpty(norm)) return false;
            if (GenericCollectionStopStems.Contains(stem.Trim()) || GenericCollectionStopStems.Contains(norm)) return false;
            if (HasCjk(stem))
            {
                int cjkCount = 0;
                foreach (char c in stem) if (c >= 0x4E00 && c <= 0x9FFF) cjkCount++;
                return cjkCount >= 2;
            }
            return norm.Length >= 4 && !Regex.IsMatch(norm, @"^\d+$");
        }

        private static string ExtractExplicitFolderSeriesName(MediaItem movie)
        {
            string rawPath = !string.IsNullOrEmpty(movie.SourcePath) ? movie.SourcePath : (movie.Files.Count > 0 ? movie.Files[0].Path : "");
            if (string.IsNullOrWhiteSpace(rawPath)) return "";
            string[] segs = rawPath.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            // Skip last segment if it's a video filename
            int end = segs.Length;
            if (end > 0 && IsVideoOrDisc(segs[end - 1])) end--;
            // Inspect parent folders from innermost outward (up to 3 levels)
            for (int i = end - 1; i >= Math.Max(0, end - 3); i--)
            {
                string seg = segs[i].Trim();
                if (string.IsNullOrEmpty(seg) || GenericCategoryFolderRe.IsMatch(seg) || IsTechnicalOrEditionOnly(seg)) continue;
                if (FolderSeriesHintRe.IsMatch(seg))
                {
                    string cleaned = CleanSeriesFolderName(seg);
                    string baseCheck = FolderSeriesHintRe.Replace(cleaned, "").Trim();
                    if (IsValidSeriesStem(baseCheck)) return cleaned;
                }
            }
            return "";
        }

        private static string ExtractTitleSeriesStem(MediaItem movie)
        {
            string raw = (movie.DisplayTitle ?? movie.Title ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return "";

            string cur = raw;
            // Strip trailing notes like （上） / (Part 1)
            for (int k = 0; k < 2; k++)
            {
                string stripped = TrailingBracketNoteRe.Replace(cur, "").Trim();
                if (stripped.Length >= 2) cur = stripped;
            }

            // 1. Split at colon (e.g. "生化危机2：启示录" -> "生化危机", "钢之炼金术师：香巴拉的征服者" -> "钢之炼金术师")
            var colonMatch = MoviePartSplitRe.Match(cur);
            if (colonMatch.Success && colonMatch.Index >= 2)
            {
                string beforeColon = cur.Substring(0, colonMatch.Index).Trim();
                string afterStrip = StripSequelAndChapter(beforeColon);
                if (IsValidSeriesStem(afterStrip)) return afterStrip;
                if (IsValidSeriesStem(beforeColon)) return beforeColon;
            }

            // 2. Strip trailing sequel / chapter marker
            string noSeq = StripSequelAndChapter(cur);
            if (noSeq != cur && IsValidSeriesStem(noSeq))
                return noSeq;

            // 3. Space-separated CJK franchise split (e.g. "钢之炼金术师 完结篇 复仇者斯卡" -> "钢之炼金术师")
            if (HasCjk(cur))
            {
                Match ws = Regex.Match(cur, @"\s+");
                if (ws.Success && ws.Index >= 2)
                {
                    string head = StripSequelAndChapter(cur.Substring(0, ws.Index).Trim());
                    string rest = cur.Substring(ws.Index + ws.Length).Trim();
                    int cjkCount = CountCjkChars(head);
                    if (IsValidSeriesStem(head) && (cjkCount >= 3 || (cjkCount >= 2 && SpaceSubtitleChapterStartRe.IsMatch(rest))))
                        return head;
                }
            }

            // 4. CJK franchise joiner ("哈利·波特与魔法石" -> "哈利·波特", "加勒比海盗之..." -> "加勒比海盗")
            var jm = CjkFranchiseJoinRe.Match(cur);
            if (jm.Success)
            {
                string prefix = jm.Groups[1].Value.Trim();
                if (IsValidSeriesStem(prefix)) return prefix;
            }

            return IsValidSeriesStem(cur) ? cur : "";
        }

        public static List<LibraryDisplayEntry> BuildLibraryDisplayEntries(List<MediaItem> filtered, bool groupMovieCollections, string sortBy)
        {
            var entries = new List<LibraryDisplayEntry>();
            if (filtered == null || filtered.Count == 0) return entries;

            if (!groupMovieCollections)
            {
                foreach (var it in filtered)
                    entries.Add(new LibraryDisplayEntry { Item = it });
                return entries;
            }

            // Collect candidate movies & compute TMDB collection, explicit folder series, and title series stem
            var metaColGroups = new Dictionary<string, List<MediaItem>>(StringComparer.OrdinalIgnoreCase);
            var metaColLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var folderGroups = new Dictionary<string, List<MediaItem>>(StringComparer.OrdinalIgnoreCase);
            var folderLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var stemGroups = new Dictionary<string, List<MediaItem>>(StringComparer.OrdinalIgnoreCase);
            var stemLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var itemMetaColKey = new Dictionary<string, string>();
            var itemFolderKey = new Dictionary<string, string>();
            var itemStemKey = new Dictionary<string, string>();

            foreach (var it in filtered)
            {
                if (it.Kind != "movie") continue;

                string rawMetaCol = it.Meta != null ? (it.Meta.CollectionName ?? "").Trim() : "";
                if (!string.IsNullOrEmpty(rawMetaCol))
                {
                    string cleanedCol = CleanSeriesFolderName(rawMetaCol);
                    string baseCol = FolderSeriesHintRe.Replace(cleanedCol, "").Trim();
                    if (string.IsNullOrEmpty(baseCol)) baseCol = cleanedCol;
                    string mk = NormalizeKey(baseCol);
                    if (!string.IsNullOrEmpty(mk))
                    {
                        itemMetaColKey[it.Id] = mk;
                        List<MediaItem> lst;
                        if (!metaColGroups.TryGetValue(mk, out lst)) { lst = new List<MediaItem>(); metaColGroups[mk] = lst; }
                        lst.Add(it);
                        if (!metaColLabels.ContainsKey(mk))
                            metaColLabels[mk] = FolderSeriesHintRe.IsMatch(cleanedCol) ? cleanedCol : (baseCol + " 系列");
                    }
                }

                string fName = ExtractExplicitFolderSeriesName(it);
                if (!string.IsNullOrEmpty(fName))
                {
                    string fBase = FolderSeriesHintRe.Replace(fName, "").Trim();
                    string fk = NormalizeKey(!string.IsNullOrEmpty(fBase) ? fBase : fName);
                    if (!string.IsNullOrEmpty(fk))
                    {
                        itemFolderKey[it.Id] = fk;
                        List<MediaItem> lst;
                        if (!folderGroups.TryGetValue(fk, out lst)) { lst = new List<MediaItem>(); folderGroups[fk] = lst; }
                        lst.Add(it);
                        if (!folderLabels.ContainsKey(fk)) folderLabels[fk] = fName;
                    }
                }

                string stem = ExtractTitleSeriesStem(it);
                if (!string.IsNullOrEmpty(stem))
                {
                    string sk = NormalizeKey(stem);
                    if (!string.IsNullOrEmpty(sk))
                    {
                        itemStemKey[it.Id] = sk;
                        List<MediaItem> lst;
                        if (!stemGroups.TryGetValue(sk, out lst)) { lst = new List<MediaItem>(); stemGroups[sk] = lst; }
                        lst.Add(it);
                        if (!stemLabels.ContainsKey(sk) || stem.Length < stemLabels[sk].Length) stemLabels[sk] = stem;
                    }
                }
            }

            // Assign movies into final collections (require >= 2 distinct movies!)
            var collectionsByKey = new Dictionary<string, MovieCollection>(StringComparer.OrdinalIgnoreCase);
            var assignedToCollection = new Dictionary<string, MovieCollection>();

            foreach (var it in filtered)
            {
                if (it.Kind != "movie") continue;
                string chosenKey = null;
                string chosenLabel = null;

                string mk;
                string fk;
                string sk;
                if (itemMetaColKey.TryGetValue(it.Id, out mk) && metaColGroups[mk].Count >= 2)
                {
                    chosenKey = "col:" + mk;
                    chosenLabel = metaColLabels[mk];
                }
                else if (itemFolderKey.TryGetValue(it.Id, out fk) && folderGroups[fk].Count >= 2)
                {
                    chosenKey = "col:" + fk;
                    chosenLabel = folderLabels[fk];
                }
                else if (itemStemKey.TryGetValue(it.Id, out sk) && metaColGroups.ContainsKey(sk) && metaColGroups[sk].Count >= 2)
                {
                    chosenKey = "col:" + sk;
                    chosenLabel = metaColLabels[sk];
                }
                else if (itemStemKey.TryGetValue(it.Id, out sk) && stemGroups[sk].Count >= 2)
                {
                    // If a folder collection already exists with the exact same normalized stem, merge into it!
                    if (folderGroups.ContainsKey(sk) && folderGroups[sk].Count >= 2)
                    {
                        chosenKey = "col:" + sk;
                        chosenLabel = folderLabels[sk];
                    }
                    else
                    {
                        chosenKey = "col:" + sk;
                        string lbl = stemLabels[sk];
                        chosenLabel = FolderSeriesHintRe.IsMatch(lbl) ? lbl : (lbl + " 系列");
                    }
                }

                if (chosenKey != null)
                {
                    MovieCollection col;
                    if (!collectionsByKey.TryGetValue(chosenKey, out col))
                    {
                        col = new MovieCollection { Id = chosenKey, Title = chosenLabel };
                        collectionsByKey[chosenKey] = col;
                    }
                    col.Items.Add(it);
                    assignedToCollection[it.Id] = col;
                }
            }

            // Prefix Absorption Pass: merge any remaining ungrouped movies matching an existing 2+ movie collection stem
            var activeCols = new List<Tuple<string, MovieCollection>>();
            foreach (var col in collectionsByKey.Values)
            {
                if (col.Items.Count < 2) continue;
                string baseStem = FolderSeriesHintRe.Replace(col.Title ?? "", "").Trim();
                if (!IsValidSeriesStem(baseStem)) continue;
                activeCols.Add(Tuple.Create(baseStem, col));
            }
            activeCols.Sort(delegate(Tuple<string, MovieCollection> a, Tuple<string, MovieCollection> b)
            {
                return b.Item1.Length.CompareTo(a.Item1.Length);
            });
            if (activeCols.Count > 0)
            {
                foreach (var it in filtered)
                {
                    if (it.Kind != "movie" || assignedToCollection.ContainsKey(it.Id)) continue;
                    string title = (it.DisplayTitle ?? it.Title ?? "").Trim();
                    foreach (var pair in activeCols)
                    {
                        string stem = pair.Item1;
                        if (title.Length <= stem.Length) continue;
                        if (!title.StartsWith(stem, StringComparison.OrdinalIgnoreCase)) continue;
                        string rem = title.Substring(stem.Length);
                        char c0 = rem[0];
                        bool boundaryOk = char.IsWhiteSpace(c0) || c0 == ':' || c0 == '：' || c0 == '·' || c0 == '-' || c0 == '_'
                            || char.IsDigit(c0) || c0 == '之' || c0 == '与'
                            || Regex.IsMatch(rem, @"^(?:新?剧场版|电影版|完结篇|特别篇|番外篇|外传|前篇|后篇|上篇|下篇|终章|最终章|前传)");
                        if (boundaryOk)
                        {
                            pair.Item2.Items.Add(it);
                            assignedToCollection[it.Id] = pair.Item2;
                            break;
                        }
                    }
                }
            }

            // Sort movies inside each collection chronologically (year ascending, then title)
            foreach (var col in collectionsByKey.Values)
            {
                col.Items.Sort(delegate(MediaItem a, MediaItem b)
                {
                    int ya = a.Year ?? (a.Meta != null && a.Meta.Year.HasValue ? a.Meta.Year.Value : 9999);
                    int yb = b.Year ?? (b.Meta != null && b.Meta.Year.HasValue ? b.Meta.Year.Value : 9999);
                    if (ya != yb) return ya.CompareTo(yb);
                    return string.Compare(a.DisplayTitle, b.DisplayTitle, StringComparison.CurrentCultureIgnoreCase);
                });
            }

            // Emit unified display list preserving original sort order
            var emittedCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in filtered)
            {
                MovieCollection col;
                if (assignedToCollection.TryGetValue(it.Id, out col))
                {
                    if (col.Items.Count >= 2)
                    {
                        if (emittedCols.Add(col.Id))
                            entries.Add(new LibraryDisplayEntry { Collection = col });
                    }
                    else
                    {
                        entries.Add(new LibraryDisplayEntry { Item = it });
                    }
                }
                else
                {
                    entries.Add(new LibraryDisplayEntry { Item = it });
                }
            }

            return entries;
        }
    }
}
