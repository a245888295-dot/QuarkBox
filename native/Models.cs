using System;
using System.Collections.Generic;

namespace QuarkBoxNative
{
    public class AppConfig
    {
        public string Cookies = "";
        public QuarkUser User;
        public QuarkMember Member;
        public string Cookies115 = "";
        public QuarkUser User115;
        public QuarkMember Member115;
        public string CookiesBaidu = "";
        public QuarkUser UserBaidu;
        public QuarkMember MemberBaidu;
        public Dictionary<string, string> DuplicatePlatformChoices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<CustomFolder> CustomFolders = new List<CustomFolder>();
        public Dictionary<string, long> DeletedCustomFolders = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public List<ScanRoot> ScanRoots = new List<ScanRoot>();
        public bool AutoMatch = true;
        public bool PreferOriginalStream = false;
        public long LastScanAt;
        public string TmdbApiKey = "";
        public string TmdbApiBase = "https://api.tmdb.org/3";
        public string TmdbImageBase = "https://image.tmdb.org/t/p/w500";
        public bool PreferTmdbScraper = true;
        public string ExternalPlayerPath = "";
        public bool AutoCloudSync = true;
        public long LastCloudSyncAt;
    }

    public class QuarkUser
    {
        public string Nickname = "";
        public string Avatar = "";
        public string Mobile = "";
        public string MemberType = "";
    }

    public class QuarkMember
    {
        public string MemberType = "";
        public long TotalCapacity;
        public long UseCapacity;
    }

    public class CustomFolder
    {
        public string Id = "";
        public string Name = "";
        public List<string> ItemIds = new List<string>();
        public long CreatedAt;
        public long UpdatedAt;
    }

    public class DuplicateProviderOption
    {
        public string Provider = "";
        public int FileCount;
        public string BestResolution = "";
        public long TotalSize;
        public string SampleFileName = "";
    }

    public class DuplicateConflict
    {
        public string ConflictKey = "";
        public string ItemId = "";
        public string Title = "";
        public string Kind = "movie";
        public int? Year;
        public string Cover = "";
        public string CoverRemote = "";
        public string DefaultProvider = "";
        public List<DuplicateProviderOption> Options = new List<DuplicateProviderOption>();
    }

    public class ScanRoot
    {
        public string Provider = "quark"; // "quark" | "115"
        public string Fid = "0";
        public string Name = "全部文件";
        public string Path = "/";
    }

    public class QuarkFileEntry
    {
        public string Provider = "quark"; // "quark" | "115"
        public string Fid = "";
        public string PickCode = "";
        public string Name = "";
        public long Size;
        public bool IsDir;
        public int Category;
        public long UpdatedAt;
        public string Path = "";
    }

    public class MediaQuality
    {
        public string Resolution = "";
        public string Source = "";
        public bool Hdr;
        public string Codec = "";
        public string Label = "";
    }

    public class MediaFile
    {
        public string Provider = "quark"; // "quark" | "115"
        public string Fid = "";
        public string PickCode = "";
        public string Name = "";
        public string Path = "";
        public long Size;
        public int? Season;
        public int? Episode;
        public MediaQuality Quality = new MediaQuality();
        public string Ext = "";
        public long UpdatedAt;
    }

    public class SubtitleTrack
    {
        public string Provider = "quark"; // "quark" | "115"
        public string Fid = "";
        public string PickCode = "";
        public string Name = "";
        public string Path = "";
        public string Ext = "";
        public bool IsDefault;
        public string LocalPath = ""; // populated when downloaded or local file
    }

    public class MediaMeta
    {
        public string DoubanId = "";
        public bool IsTv;
        public string Title = "";
        public string OriginalTitle = "";
        public int? Year;
        public double Rating;
        public int RatingCount;
        public List<string> Genres = new List<string>();
        public List<string> Countries = new List<string>();
        public string Intro = "";
        public string CoverUrl = "";
        public string Cover = "";
        public string CoverRemote = "";
        public List<string> Directors = new List<string>();
        public List<string> Actors = new List<string>();
        public List<string> Durations = new List<string>();
        public int EpisodesCount;
        public bool DetailLoaded;
        public string Source = "";
        public string CollectionName = "";
    }

    public class MediaItem
    {
        public string Id = "";
        public string Key = "";
        public string Provider = "quark"; // "quark" | "115"
        public bool ManualLocked = false; // prevents auto-scan from overwriting user's local title/match
        public string Kind = "movie"; // "movie" | "tv"
        public string Category = "";  // "movie" | "tv" | "anime" | "documentary" | "variety"
        public string Title = "";
        public string RawTitle = "";
        public string AltTitle = "";
        public int? Year;
        public int? Season;
        public List<MediaFile> Files = new List<MediaFile>();
        public string DefaultFid = "";
        public string Cover = "";
        public string CoverRemote = "";
        public MediaMeta Meta;
        public long AddedAt;
        public long UpdatedAt;
        public string SourceRootName = "";
        public string SourcePath = "";
        public List<SubtitleTrack> Subtitles = new List<SubtitleTrack>();
        public string DefaultSubtitle = "";

        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Title)) return Title;
                if (Meta != null && !string.IsNullOrWhiteSpace(Meta.Title)) return Meta.Title;
                return Title;
            }
        }

        public double RatingValue
        {
            get { return Meta != null ? Meta.Rating : 0; }
        }

        public string ResolutionBadge
        {
            get
            {
                if (Files != null && Files.Count > 0 && Files[0].Quality != null)
                {
                    if (!string.IsNullOrEmpty(Files[0].Quality.Resolution))
                        return Files[0].Quality.Resolution;
                }
                return "";
            }
        }

        public bool HasQuark
        {
            get
            {
                if (Files != null && Files.Count > 0)
                    return Files.Exists(delegate(MediaFile f)
                    {
                        return string.IsNullOrEmpty(f.Provider) || string.Equals(f.Provider, "quark", StringComparison.OrdinalIgnoreCase);
                    });
                return string.IsNullOrEmpty(Provider) || string.Equals(Provider, "quark", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool Has115
        {
            get
            {
                if (Files != null && Files.Count > 0)
                    return Files.Exists(delegate(MediaFile f) { return string.Equals(f.Provider, "115", StringComparison.OrdinalIgnoreCase); });
                return string.Equals(Provider, "115", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool HasBaidu
        {
            get
            {
                if (Files != null && Files.Count > 0)
                    return Files.Exists(delegate(MediaFile f) { return string.Equals(f.Provider, "baidu", StringComparison.OrdinalIgnoreCase); });
                return string.Equals(Provider, "baidu", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool HasMultipleProviders
        {
            get
            {
                int n = 0;
                if (HasQuark) n++;
                if (Has115) n++;
                if (HasBaidu) n++;
                return n >= 2;
            }
        }

        public string ProviderBadgeLabel
        {
            get
            {
                var labels = new List<string>();
                if (HasQuark) labels.Add("夸克");
                if (Has115) labels.Add("115");
                if (HasBaidu) labels.Add("百度");
                if (labels.Count >= 2) return string.Join(" · ", labels.ToArray());
                if (Has115) return "115";
                if (HasBaidu) return "百度";
                return "";
            }
        }

        public int EpisodeTotal
        {
            get
            {
                if (Kind == "tv" && Files != null && Files.Count > 0)
                {
                    var distinct = new HashSet<string>();
                    int unnumbered = 0;
                    foreach (var f in Files)
                    {
                        if (f.Episode.HasValue) distinct.Add((f.Season ?? 1) + ":" + f.Episode.Value);
                        else unnumbered++;
                    }
                    return distinct.Count + unnumbered;
                }
                if (Meta != null && Meta.EpisodesCount > 0) return Meta.EpisodesCount;
                return 0;
            }
        }

        public List<MediaFile> GetDisplayFiles(string providerFilter = "all")
        {
            if (Files == null || Files.Count == 0) return new List<MediaFile>();
            string pf = string.IsNullOrEmpty(providerFilter) ? "quark" : providerFilter.ToLowerInvariant();
            List<MediaFile> pool;
            if (pf == "115")
                pool = Files.FindAll(delegate(MediaFile f) { return string.Equals(f.Provider, "115", StringComparison.OrdinalIgnoreCase); });
            else if (pf == "baidu")
                pool = Files.FindAll(delegate(MediaFile f) { return string.Equals(f.Provider, "baidu", StringComparison.OrdinalIgnoreCase); });
            else if (pf == "quark")
                pool = Files.FindAll(delegate(MediaFile f)
                {
                    return string.IsNullOrEmpty(f.Provider) || string.Equals(f.Provider, "quark", StringComparison.OrdinalIgnoreCase);
                });
            else
                pool = new List<MediaFile>(Files);

            if (Kind != "tv") return pool;
            if (pf != "all") return pool;
            return MediaParser.CollapseBestEpisodeAcrossProviders(pool);
        }
    }

    public static class CustomFolderHelper
    {
        public static MediaItem GetCoverItem(CustomFolder folder, List<MediaItem> library)
        {
            if (folder == null || library == null || folder.ItemIds == null) return null;
            foreach (var id in folder.ItemIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                foreach (var it in library)
                {
                    if (it != null && string.Equals(it.Id, id, StringComparison.OrdinalIgnoreCase)) return it;
                }
            }
            return null;
        }

        public static void MoveItemToFolder(AppStore store, string itemId, string targetFolderId)
        {
            if (store == null || store.Config == null || string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(targetFolderId)) return;
            lock (store.ConfigLock)
            {
            var folders = store.Config.CustomFolders;
            if (folders == null) return;
            CustomFolder target = null;
            foreach (var f in folders)
            {
                if (f == null) continue;
                if (string.Equals(f.Id, targetFolderId, StringComparison.OrdinalIgnoreCase)) target = f;
            }
            if (target == null) return;
            if (target.ItemIds == null) target.ItemIds = new List<string>();

            long now = JsonHelper.NowMs();
            foreach (var f in folders)
            {
                if (f == null || f == target) continue;
                if (f.ItemIds == null) continue;
                if (f.ItemIds.RemoveAll(delegate(string x) { return string.Equals(x, itemId, StringComparison.OrdinalIgnoreCase); }) > 0)
                    f.UpdatedAt = now;
            }
            bool exists = target.ItemIds.Exists(delegate(string x) { return string.Equals(x, itemId, StringComparison.OrdinalIgnoreCase); });
            if (!exists) target.ItemIds.Add(itemId);
            target.UpdatedAt = now;
            store.SaveConfig();
            }
        }

        public static void RemoveItemFromFolder(AppStore store, string itemId, string folderId)
        {
            if (store == null || store.Config == null || string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(folderId)) return;
            lock (store.ConfigLock)
            {
            var folders = store.Config.CustomFolders;
            if (folders == null) return;
            bool changed = false;
            foreach (var f in folders)
            {
                if (f == null || f.ItemIds == null) continue;
                if (!string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase)) continue;
                int removed = f.ItemIds.RemoveAll(delegate(string x) { return string.Equals(x, itemId, StringComparison.OrdinalIgnoreCase); });
                if (removed > 0)
                {
                    f.UpdatedAt = JsonHelper.NowMs();
                    changed = true;
                }
            }
            if (changed) store.SaveConfig();
            }
        }

        public static void DeleteFolder(AppStore store, string folderId)
        {
            if (store == null || store.Config == null || string.IsNullOrEmpty(folderId)) return;
            lock (store.ConfigLock)
            {
            var folders = store.Config.CustomFolders;
            if (folders == null) return;
            int removed = folders.RemoveAll(delegate(CustomFolder f)
            {
                return f == null || string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase);
            });
            if (removed > 0)
            {
                if (store.Config.DeletedCustomFolders == null)
                    store.Config.DeletedCustomFolders = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                store.Config.DeletedCustomFolders[folderId] = JsonHelper.NowMs();
                store.SaveConfig();
            }
            }
        }

        public static void CreateCustomFolder(AppStore store, CustomFolder folder)
        {
            if (store == null || store.Config == null || folder == null || string.IsNullOrEmpty(folder.Id)) return;
            lock (store.ConfigLock)
            {
            if (store.Config.CustomFolders == null) store.Config.CustomFolders = new List<CustomFolder>();
            store.Config.CustomFolders.RemoveAll(delegate(CustomFolder f)
            {
                return f == null || string.Equals(f.Id, folder.Id, StringComparison.OrdinalIgnoreCase);
            });
            store.Config.CustomFolders.Add(folder);
            if (store.Config.DeletedCustomFolders != null)
                store.Config.DeletedCustomFolders.Remove(folder.Id);
            store.SaveConfig();
            }
        }

        public static CustomFolder AdoptCollectionAsFolder(AppStore store, string name, List<string> itemIds)
        {
            if (store == null || store.Config == null) return null;
            string cleanName = string.IsNullOrWhiteSpace(name) ? "新建文件夹" : name.Trim();
            var dedup = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (itemIds != null)
            {
                foreach (var id in itemIds)
                {
                    if (!string.IsNullOrEmpty(id) && seen.Add(id)) dedup.Add(id);
                }
            }
            long now = JsonHelper.NowMs();
            var created = new CustomFolder
            {
                Id = "cf_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                Name = cleanName,
                ItemIds = dedup,
                CreatedAt = now,
                UpdatedAt = now
            };
            lock (store.ConfigLock)
            {
                if (store.Config.CustomFolders == null) store.Config.CustomFolders = new List<CustomFolder>();
                foreach (var f in store.Config.CustomFolders)
                {
                    if (f == null || f.ItemIds == null) continue;
                    if (f.ItemIds.RemoveAll(delegate(string x) { return seen.Contains(x); }) > 0)
                        f.UpdatedAt = now;
                }
                store.Config.CustomFolders.Add(created);
                if (store.Config.DeletedCustomFolders != null)
                    store.Config.DeletedCustomFolders.Remove(created.Id);
                store.SaveConfig();
            }
            return created;
        }
    }

    public class MovieCollection
    {
        public string Id = "";
        public string Title = "";
        public List<MediaItem> Items = new List<MediaItem>();

        public MediaItem CoverItem
        {
            get
            {
                if (Items == null || Items.Count == 0) return null;
                var withCover = Items.Find(delegate(MediaItem x) { return !string.IsNullOrEmpty(x.Cover) || !string.IsNullOrEmpty(x.CoverRemote); });
                return withCover ?? Items[0];
            }
        }

        public double BestRating
        {
            get
            {
                double best = 0;
                foreach (var it in Items) if (it.RatingValue > best) best = it.RatingValue;
                return best;
            }
        }

        public string YearSpan
        {
            get
            {
                int minY = int.MaxValue, maxY = 0;
                foreach (var it in Items)
                {
                    int y = it.Year ?? (it.Meta != null && it.Meta.Year.HasValue ? it.Meta.Year.Value : 0);
                    if (y > 1800)
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
                if (maxY == 0) return Items.Count + " 部影片";
                return minY == maxY ? (minY + " · " + Items.Count + " 部") : (minY + "–" + maxY + " · " + Items.Count + " 部");
            }
        }
    }

    public class LibraryDisplayEntry
    {
        public MediaItem Item;
        public MovieCollection Collection;
        public bool IsCollection { get { return Collection != null; } }
    }

    public class FileProgress
    {
        public double Time;
        public double Duration;
        public long At;
    }

    public class ItemProgress
    {
        public string LastFid = "";
        public long LastAt;
        public Dictionary<string, FileProgress> Files = new Dictionary<string, FileProgress>();
    }

    public class VideoVariant
    {
        public string Resolution = ""; // raw, 4k, 2k, super, high, normal, low
        public string Url = "";
        public bool IsOriginal;
        public int Width;
        public int Height;
        public double Duration;
        public long Size;
        public string Format = "";
        public string Codec = "";
        public string AudioCodec = "";
        public long Bitrate;
        public string UserAgent = "";
        public string Cookie = "";
        public string Referer = "";

        public string DisplayLabel
        {
            get
            {
                switch ((Resolution ?? "").ToLowerInvariant())
                {
                    case "raw":
                    case "original": return "原画直链";
                    case "4k": return "4K 超高清";
                    case "2k": return "2K 臻彩";
                    case "super": return "超清";
                    case "high": return "高清";
                    case "normal": return "标清";
                    case "low": return "流畅";
                    default: return string.IsNullOrEmpty(Resolution) ? "默认" : Resolution.ToUpperInvariant();
                }
            }
        }

        public string ShortLabel
        {
            get
            {
                switch ((Resolution ?? "").ToLowerInvariant())
                {
                    case "raw":
                    case "original": return "原画";
                    case "4k": return "4K";
                    case "2k": return "2K";
                    case "super": return "超清";
                    case "high": return "高清";
                    case "normal": return "标清";
                    case "low": return "流畅";
                    default: return Resolution ?? "";
                }
            }
        }
    }

    public class ManualEditResult
    {
        public string Action = ""; // "save_title" | "apply_meta" | "unlock"
        public string Title = "";
        public int? Year;
        public string Kind = "movie";
        public string Category = "";
        public string Intro = "";
        public string CustomCoverPath = "";
        public MetaSearchResult PickedMeta;
    }

    public class PlayStreamInfo
    {
        public string Fid = "";
        public VideoVariant Selected;
        public List<VideoVariant> All = new List<VideoVariant>();
        public string DefaultResolution = "";
        public long ExpiresAt;
    }

    public class MetaSearchResult
    {
        public string Id = "";
        public string Title = "";
        public string OriginalTitle = "";
        public int? Year;
        public string Img = "";
        public bool IsTv;
        public double Rating;
        public int RatingCount;
        public int EpisodesCount;
        public List<string> Genres = new List<string>();
        public List<string> Countries = new List<string>();
        public List<string> Directors = new List<string>();
        public List<string> Actors = new List<string>();
        public List<string> Durations = new List<string>();
        public string Intro = "";
        public string Source = "";
        public string CollectionName = "";
    }

    public class ScanProgressState
    {
        public bool Running;
        public string Phase = "idle"; // scanning | parsing | metadata | done | error | cancelled
        public string Message = "";
        public int FilesFound;
        public int ItemsTotal;
        public int MetadataDone;
        public int MetadataTotal;
        public string Error = "";
    }

    public class MpvTrackInfo
    {
        public int Id;
        public string Type = ""; // sub | audio | video
        public string Title = "";
        public string Lang = "";
        public string Codec = "";
        public bool Selected;
        public bool External;
        public string ExternalFilename = "";

        public string DisplayName
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(Title)) parts.Add(Title.Trim());
                else if (External && !string.IsNullOrEmpty(ExternalFilename))
                    parts.Add(System.IO.Path.GetFileNameWithoutExtension(ExternalFilename));
                if (!string.IsNullOrWhiteSpace(Lang)) parts.Add(Lang.ToUpperInvariant());
                if (parts.Count == 0) parts.Add((Type == "audio" ? "音轨 " : "字幕轨 ") + Id);
                return string.Join(" · ", parts.ToArray());
            }
        }
    }

    public static class JsonHelper
    {
        public static string Str(Dictionary<string, object> d, string key, string fallback = "")
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            return Convert.ToString(d[key]);
        }

        public static int Int(Dictionary<string, object> d, string key, int fallback = 0)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            int v;
            if (int.TryParse(Convert.ToString(d[key]), out v)) return v;
            double dv;
            if (double.TryParse(Convert.ToString(d[key]), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out dv)) return (int)dv;
            return fallback;
        }

        public static int? NullableInt(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            int v;
            if (int.TryParse(Convert.ToString(d[key]), out v) && v > 0) return v;
            return null;
        }

        public static long Long(Dictionary<string, object> d, string key, long fallback = 0)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            long v;
            if (long.TryParse(Convert.ToString(d[key]), out v)) return v;
            double dv;
            if (double.TryParse(Convert.ToString(d[key]), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out dv)) return (long)dv;
            return fallback;
        }

        public static double Double(Dictionary<string, object> d, string key, double fallback = 0)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            double v;
            if (double.TryParse(Convert.ToString(d[key]), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }

        public static bool Bool(Dictionary<string, object> d, string key, bool fallback = false)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            bool b;
            if (bool.TryParse(Convert.ToString(d[key]), out b)) return b;
            return Int(d, key, fallback ? 1 : 0) != 0;
        }

        public static Dictionary<string, object> Dict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        public static List<object> List(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return new List<object>();
            var arr = d[key] as object[];
            if (arr != null) return new List<object>(arr);
            var list = d[key] as System.Collections.ArrayList;
            if (list != null)
            {
                var r = new List<object>();
                foreach (var x in list) r.Add(x);
                return r;
            }
            var gen = d[key] as List<object>;
            if (gen != null) return gen;
            return new List<object>();
        }

        public static List<string> StrList(Dictionary<string, object> d, string key)
        {
            var r = new List<string>();
            foreach (var o in List(d, key))
            {
                var s = o == null ? "" : Convert.ToString(o).Trim();
                if (s.Length > 0) r.Add(s);
            }
            return r;
        }

        public static long NowMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "";
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double v = bytes;
            int i = 0;
            while (v >= 1024 && i < units.Length - 1)
            {
                v /= 1024.0;
                i++;
            }
            return (v >= 10 || i == 0 ? Math.Round(v).ToString("0") : v.ToString("0.0")) + " " + units[i];
        }
    }
}
