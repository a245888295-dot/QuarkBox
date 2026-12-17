using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public class AppStore
    {
        private readonly object _lock = new object();
        public readonly object LibraryLock = new object();
        public object ConfigLock { get { return _lock; } }
        private readonly JavaScriptSerializer _json;

        public string BaseDir { get; private set; }
        public string DataDir { get; private set; }
        public string CoverDir { get; private set; }
        public string SubDir { get; private set; }
        public string LogDir { get; private set; }

        public AppConfig Config { get; private set; }
        public List<MediaItem> Library { get; private set; }
        public Dictionary<string, ItemProgress> Progress { get; private set; }
        public Dictionary<string, object> PlayerPrefs { get; private set; }

        public AppStore()
        {
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = 64 * 1024 * 1024;
            BaseDir = AppDomain.CurrentDomain.BaseDirectory;
            DataDir = ResolveWritableDir("data");
            CoverDir = Path.Combine(DataDir, "covers");
            SubDir = Path.Combine(DataDir, "subs");
            LogDir = ResolveWritableDir("logs");

            TryMkdir(CoverDir);
            TryMkdir(SubDir);
            TryMkdir(LogDir);

            Config = new AppConfig();
            Library = new List<MediaItem>();
            Progress = new Dictionary<string, ItemProgress>();
            PlayerPrefs = new Dictionary<string, object>();

            LoadAll();
        }

        private string ResolveWritableDir(string sub)
        {
            string local = Path.Combine(BaseDir, "userdata", sub);
            if (CanWrite(local)) return local;
            string lad = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath();
            string fallback = Path.Combine(lad, "QuarkBox", sub);
            TryMkdir(fallback);
            return fallback;
        }

        private static bool CanWrite(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".qb_probe");
                File.WriteAllText(probe, "1");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void TryMkdir(string dir)
        {
            try { Directory.CreateDirectory(dir); } catch { }
        }

        public void Log(string msg)
        {
            try
            {
                string path = Path.Combine(LogDir, "native.log");
                lock (_lock)
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > 3 * 1024 * 1024) File.WriteAllText(path, "");
                    File.AppendAllText(path, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static string Sha1Short(string input, int len = 16)
        {
            using (var sha1 = SHA1.Create())
            {
                byte[] bytes = sha1.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                var sb = new StringBuilder(bytes.Length * 2);
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                string hex = sb.ToString();
                return hex.Length > len ? hex.Substring(0, len) : hex;
            }
        }

        public string ResolveCoverLocalPath(MediaItem item)
        {
            if (item == null) return null;
            string c = item.Cover;
            if (!string.IsNullOrEmpty(c))
            {
                if (File.Exists(c)) return c;
                if (c.StartsWith("/covers/", StringComparison.OrdinalIgnoreCase))
                {
                    string f = Path.Combine(CoverDir, c.Substring("/covers/".Length));
                    if (File.Exists(f)) return f;
                }
                string f2 = Path.Combine(CoverDir, Path.GetFileName(c));
                if (File.Exists(f2)) return f2;
            }
            if (item.Meta != null && !string.IsNullOrEmpty(item.Meta.DoubanId))
            {
                string byId = Path.Combine(CoverDir, item.Meta.DoubanId + ".jpg");
                if (File.Exists(byId)) return byId;
            }
            return null;
        }

        public string SaveSubtitleUtf8(string fid, string fileName, byte[] rawBytes)
        {
            TryMkdir(SubDir);
            string ext = Path.GetExtension(fileName ?? "");
            if (string.IsNullOrEmpty(ext)) ext = ".srt";
            ext = ext.ToLowerInvariant();
            string dest = Path.Combine(SubDir, Sha1Short(fid, 16) + ext);
            string text = DecodeSubtitleBytes(rawBytes);
            File.WriteAllText(dest, text, new UTF8Encoding(true));
            return dest;
        }

        public string GetCachedSubtitlePath(string fid, string fileName)
        {
            string ext = Path.GetExtension(fileName ?? "");
            if (string.IsNullOrEmpty(ext)) ext = ".srt";
            string dest = Path.Combine(SubDir, Sha1Short(fid, 16) + ext.ToLowerInvariant());
            if (!File.Exists(dest)) return null;
            try
            {
                // Auto-upgrade legacy cached non-UTF8 (e.g. GBK/GB18030) or double-encoded subtitles in-place
                byte[] raw = File.ReadAllBytes(dest);
                bool hasUtf8Bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
                string decoded = DecodeSubtitleBytes(raw);
                bool needsRewrite = !hasUtf8Bom;
                if (!needsRewrite)
                {
                    string existing = Encoding.UTF8.GetString(raw, 3, raw.Length - 3);
                    if (existing != decoded) needsRewrite = true;
                }
                if (needsRewrite)
                {
                    File.WriteAllText(dest, decoded, new UTF8Encoding(true));
                }
            }
            catch { }
            return dest;
        }

        public static string DecodeSubtitleBytes(byte[] buf)
        {
            if (buf == null || buf.Length == 0) return "";
            if (buf.Length >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF)
            {
                return RepairLatin1Mojibake(Encoding.UTF8.GetString(buf, 3, buf.Length - 3));
            }
            if (buf.Length >= 2 && buf[0] == 0xFF && buf[1] == 0xFE)
                return Encoding.Unicode.GetString(buf, 2, buf.Length - 2);
            if (buf.Length >= 2 && buf[0] == 0xFE && buf[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(buf, 2, buf.Length - 2);

            // Detect BOM-less UTF-16 LE / BE (many NUL bytes in even or odd positions)
            int checkLen = Math.Min(buf.Length, 4096);
            int nulEven = 0, nulOdd = 0;
            for (int i = 0; i < checkLen; i++)
            {
                if (buf[i] == 0)
                {
                    if ((i & 1) == 0) nulEven++;
                    else nulOdd++;
                }
            }
            if (nulOdd > checkLen / 8 && nulEven < nulOdd / 4)
                return Encoding.Unicode.GetString(buf);
            if (nulEven > checkLen / 8 && nulOdd < nulEven / 4)
                return Encoding.BigEndianUnicode.GetString(buf);

            try
            {
                var strictUtf8 = new UTF8Encoding(false, true);
                string s = strictUtf8.GetString(buf);
                return RepairLatin1Mojibake(s);
            }
            catch
            {
                try { return Encoding.GetEncoding(54936).GetString(buf); }
                catch
                {
                    try { return Encoding.GetEncoding(936).GetString(buf); }
                    catch { return Encoding.UTF8.GetString(buf); }
                }
            }
        }

        private static string RepairLatin1Mojibake(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            int cjk = 0, latinExt = 0;
            int limit = Math.Min(text.Length, 16000);
            for (int i = 0; i < limit; i++)
            {
                char c = text[i];
                if (c >= 0x4E00 && c <= 0x9FFF) cjk++;
                else if (c >= 0x00A1 && c <= 0x00FF) latinExt++;
            }
            // If there is virtually no CJK but heavy Latin-1 supplement runs (e.g. "¿ìµã»ï¼Æ"),
            // the file was GBK bytes erroneously decoded as ISO-8859-1 and re-saved as UTF-8.
            if (cjk < 5 && latinExt >= 24)
            {
                try
                {
                    byte[] latinBytes = Encoding.GetEncoding(28591).GetBytes(text);
                    string candidate = Encoding.GetEncoding(54936).GetString(latinBytes);
                    int candCjk = 0, candRep = 0;
                    int cLim = Math.Min(candidate.Length, 16000);
                    for (int i = 0; i < cLim; i++)
                    {
                        char c = candidate[i];
                        if (c >= 0x4E00 && c <= 0x9FFF) candCjk++;
                        else if (c == '\uFFFD') candRep++;
                    }
                    if (candCjk > latinExt / 4 && candRep < candCjk / 5)
                        return candidate;
                }
                catch { }
            }
            return text;
        }

        private void LoadAll()
        {
            LoadConfig();
            LoadLibrary();
            LoadProgress();
            LoadPrefs();
        }

        private Dictionary<string, object> ReadJsonDict(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                string txt = File.ReadAllText(file, Encoding.UTF8).TrimStart('\uFEFF');
                if (string.IsNullOrWhiteSpace(txt)) return null;
                return _json.DeserializeObject(txt) as Dictionary<string, object>;
            }
            catch (Exception ex)
            {
                Log("ReadJsonDict failed " + file + ": " + ex.Message);
                return null;
            }
        }

        private void WriteJsonAtomic(string file, object obj)
        {
            lock (_lock)
            {
                TryMkdir(Path.GetDirectoryName(file));
                string txt = _json.Serialize(obj);
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, txt, new UTF8Encoding(false));
                bool replaced = false;
                for (int attempt = 0; attempt < 4 && !replaced; attempt++)
                {
                    try
                    {
                        if (File.Exists(file)) File.Replace(tmp, file, null);
                        else File.Move(tmp, file);
                        replaced = true;
                    }
                    catch (IOException)
                    {
                        if (attempt == 3) break;
                        try { System.Threading.Thread.Sleep(30 * (attempt + 1)); } catch { }
                    }
                    catch (UnauthorizedAccessException)
                    {
                        if (attempt == 3) break;
                        try { System.Threading.Thread.Sleep(30 * (attempt + 1)); } catch { }
                    }
                }
                if (!replaced)
                {
                    try { File.Copy(tmp, file, true); } catch { }
                    try { File.Delete(tmp); } catch { }
                }
            }
        }

        private void LoadConfig()
        {
            lock (_lock)
            {
                LoadConfigCore();
            }
        }

        private void LoadConfigCore()
        {
            var d = ReadJsonDict(Path.Combine(DataDir, "config.json"));
            if (d == null) return;

            var cfg = new AppConfig();
            cfg.Cookies = JsonHelper.Str(d, "cookies");
            cfg.Cookies115 = JsonHelper.Str(d, "cookies115");
            cfg.CookiesBaidu = JsonHelper.Str(d, "cookiesBaidu");
            cfg.LastScanAt = JsonHelper.Long(d, "lastScanAt");
            cfg.PreferOriginalStream = JsonHelper.Bool(d, "preferOriginalStream", false);
            cfg.TmdbApiKey = JsonHelper.Str(d, "tmdbApiKey");
            string tApi = JsonHelper.Str(d, "tmdbApiBase");
            if (!string.IsNullOrEmpty(tApi)) cfg.TmdbApiBase = tApi;
            string tImg = JsonHelper.Str(d, "tmdbImageBase");
            if (!string.IsNullOrEmpty(tImg)) cfg.TmdbImageBase = tImg;
            cfg.PreferTmdbScraper = JsonHelper.Bool(d, "preferTmdbScraper", true);
            cfg.ExternalPlayerPath = JsonHelper.Str(d, "externalPlayerPath");
            cfg.AutoCloudSync = JsonHelper.Bool(d, "autoCloudSync", true);
            cfg.LastCloudSyncAt = JsonHelper.Long(d, "lastCloudSyncAt");

            var delFolders = JsonHelper.Dict(d, "deletedCustomFolders");
            if (delFolders != null)
            {
                foreach (var kv in delFolders)
                {
                    if (!string.IsNullOrEmpty(kv.Key))
                        cfg.DeletedCustomFolders[kv.Key] = kv.Value == null ? 0 : JsonHelper.Long(delFolders, kv.Key);
                }
            }

            var settingsDict = JsonHelper.Dict(d, "settings");
            if (settingsDict != null && settingsDict.ContainsKey("autoMatch"))
                cfg.AutoMatch = JsonHelper.Bool(settingsDict, "autoMatch", true);
            else if (d.ContainsKey("autoMatch"))
                cfg.AutoMatch = JsonHelper.Bool(d, "autoMatch", true);
            if (settingsDict != null && settingsDict.ContainsKey("preferOriginalStream"))
                cfg.PreferOriginalStream = JsonHelper.Bool(settingsDict, "preferOriginalStream", cfg.PreferOriginalStream);
            if (settingsDict != null && string.IsNullOrEmpty(cfg.TmdbApiKey))
                cfg.TmdbApiKey = JsonHelper.Str(settingsDict, "tmdbApiKey");
            if (settingsDict != null && settingsDict.ContainsKey("preferTmdbScraper"))
                cfg.PreferTmdbScraper = JsonHelper.Bool(settingsDict, "preferTmdbScraper", cfg.PreferTmdbScraper);
            if (settingsDict != null && string.IsNullOrEmpty(cfg.ExternalPlayerPath))
                cfg.ExternalPlayerPath = JsonHelper.Str(settingsDict, "externalPlayerPath");

            var u = JsonHelper.Dict(d, "user");
            if (u != null)
            {
                var raw = JsonHelper.Dict(u, "raw");
                string av = JsonHelper.Str(u, "avatar");
                if (string.IsNullOrEmpty(av) && raw != null) av = JsonHelper.Str(raw, "avatarUri");
                cfg.User = new QuarkUser
                {
                    Nickname = JsonHelper.Str(u, "nickname", "夸克用户"),
                    Avatar = av,
                    Mobile = JsonHelper.Str(u, "mobile"),
                    MemberType = JsonHelper.Str(u, "memberType")
                };
            }

            var m = JsonHelper.Dict(d, "member");
            if (m != null)
            {
                cfg.Member = new QuarkMember
                {
                    MemberType = JsonHelper.Str(m, "memberType"),
                    TotalCapacity = JsonHelper.Long(m, "totalCapacity"),
                    UseCapacity = JsonHelper.Long(m, "useCapacity")
                };
            }

            var u115 = JsonHelper.Dict(d, "user115");
            if (u115 != null)
            {
                cfg.User115 = new QuarkUser
                {
                    Nickname = JsonHelper.Str(u115, "nickname", "115 用户"),
                    Avatar = JsonHelper.Str(u115, "avatar"),
                    MemberType = JsonHelper.Str(u115, "memberType")
                };
            }

            var m115 = JsonHelper.Dict(d, "member115");
            if (m115 != null)
            {
                cfg.Member115 = new QuarkMember
                {
                    MemberType = JsonHelper.Str(m115, "memberType"),
                    TotalCapacity = JsonHelper.Long(m115, "totalCapacity"),
                    UseCapacity = JsonHelper.Long(m115, "useCapacity")
                };
            }

            var uBd = JsonHelper.Dict(d, "userBaidu");
            if (uBd != null)
            {
                cfg.UserBaidu = new QuarkUser
                {
                    Nickname = JsonHelper.Str(uBd, "nickname", "百度用户"),
                    Avatar = JsonHelper.Str(uBd, "avatar"),
                    Mobile = JsonHelper.Str(uBd, "mobile"),
                    MemberType = JsonHelper.Str(uBd, "memberType")
                };
            }

            var mBd = JsonHelper.Dict(d, "memberBaidu");
            if (mBd != null)
            {
                cfg.MemberBaidu = new QuarkMember
                {
                    MemberType = JsonHelper.Str(mBd, "memberType"),
                    TotalCapacity = JsonHelper.Long(mBd, "totalCapacity"),
                    UseCapacity = JsonHelper.Long(mBd, "useCapacity")
                };
            }

            var dupChoices = JsonHelper.Dict(d, "duplicatePlatformChoices");
            if (dupChoices != null)
            {
                foreach (var kv in dupChoices)
                {
                    string val = kv.Value == null ? "" : Convert.ToString(kv.Value);
                    if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(val))
                        cfg.DuplicatePlatformChoices[kv.Key] = val;
                }
            }

            foreach (var o in JsonHelper.List(d, "customFolders"))
            {
                var fd = o as Dictionary<string, object>;
                if (fd == null) continue;
                var folder = new CustomFolder
                {
                    Id = JsonHelper.Str(fd, "id"),
                    Name = JsonHelper.Str(fd, "name"),
                    ItemIds = JsonHelper.StrList(fd, "itemIds"),
                    CreatedAt = JsonHelper.Long(fd, "createdAt"),
                    UpdatedAt = JsonHelper.Long(fd, "updatedAt")
                };
                if (!string.IsNullOrEmpty(folder.Id)) cfg.CustomFolders.Add(folder);
            }

            foreach (var o in JsonHelper.List(d, "scanRoots"))
            {
                var rd = o as Dictionary<string, object>;
                if (rd == null) continue;
                cfg.ScanRoots.Add(new ScanRoot
                {
                    Provider = JsonHelper.Str(rd, "provider", "quark"),
                    Fid = JsonHelper.Str(rd, "fid", "0"),
                    Name = JsonHelper.Str(rd, "name", "全部文件"),
                    Path = JsonHelper.Str(rd, "path", "/")
                });
            }

            Config = cfg;
        }

        public void SaveConfig()
        {
            lock (_lock)
            {
                SaveConfigCore();
            }
        }

        private void SaveConfigCore()
        {
            var roots = new List<Dictionary<string, object>>();
            foreach (var r in Config.ScanRoots)
            {
                roots.Add(new Dictionary<string, object>
                {
                    { "provider", string.IsNullOrEmpty(r.Provider) ? "quark" : r.Provider },
                    { "fid", r.Fid },
                    { "name", r.Name },
                    { "path", r.Path }
                });
            }

            var payload = new Dictionary<string, object>
            {
                { "cookies", Config.Cookies ?? "" },
                { "cookies115", Config.Cookies115 ?? "" },
                { "cookiesBaidu", Config.CookiesBaidu ?? "" },
                { "scanRoots", roots },
                { "autoMatch", Config.AutoMatch },
                { "preferOriginalStream", Config.PreferOriginalStream },
                { "lastScanAt", Config.LastScanAt },
                { "tmdbApiKey", Config.TmdbApiKey ?? "" },
                { "tmdbApiBase", string.IsNullOrEmpty(Config.TmdbApiBase) ? "https://api.tmdb.org/3" : Config.TmdbApiBase },
                { "tmdbImageBase", string.IsNullOrEmpty(Config.TmdbImageBase) ? "https://image.tmdb.org/t/p/w500" : Config.TmdbImageBase },
                { "preferTmdbScraper", Config.PreferTmdbScraper },
                { "externalPlayerPath", Config.ExternalPlayerPath ?? "" },
                { "autoCloudSync", Config.AutoCloudSync },
                { "lastCloudSyncAt", Config.LastCloudSyncAt },
                { "settings", new Dictionary<string, object> { { "autoMatch", Config.AutoMatch }, { "preferOriginalStream", Config.PreferOriginalStream }, { "preferTmdbScraper", Config.PreferTmdbScraper } } }
            };

            if (Config.User != null)
            {
                payload["user"] = new Dictionary<string, object>
                {
                    { "nickname", Config.User.Nickname ?? "" },
                    { "avatar", Config.User.Avatar ?? "" },
                    { "mobile", Config.User.Mobile ?? "" },
                    { "memberType", Config.User.MemberType ?? "" }
                };
            }
            if (Config.Member != null)
            {
                payload["member"] = new Dictionary<string, object>
                {
                    { "memberType", Config.Member.MemberType ?? "" },
                    { "totalCapacity", Config.Member.TotalCapacity },
                    { "useCapacity", Config.Member.UseCapacity }
                };
            }
            if (Config.User115 != null)
            {
                payload["user115"] = new Dictionary<string, object>
                {
                    { "nickname", Config.User115.Nickname ?? "" },
                    { "avatar", Config.User115.Avatar ?? "" },
                    { "memberType", Config.User115.MemberType ?? "" }
                };
            }
            if (Config.Member115 != null)
            {
                payload["member115"] = new Dictionary<string, object>
                {
                    { "memberType", Config.Member115.MemberType ?? "" },
                    { "totalCapacity", Config.Member115.TotalCapacity },
                    { "useCapacity", Config.Member115.UseCapacity }
                };
            }
            if (Config.UserBaidu != null)
            {
                payload["userBaidu"] = new Dictionary<string, object>
                {
                    { "nickname", Config.UserBaidu.Nickname ?? "" },
                    { "avatar", Config.UserBaidu.Avatar ?? "" },
                    { "mobile", Config.UserBaidu.Mobile ?? "" },
                    { "memberType", Config.UserBaidu.MemberType ?? "" }
                };
            }
            if (Config.MemberBaidu != null)
            {
                payload["memberBaidu"] = new Dictionary<string, object>
                {
                    { "memberType", Config.MemberBaidu.MemberType ?? "" },
                    { "totalCapacity", Config.MemberBaidu.TotalCapacity },
                    { "useCapacity", Config.MemberBaidu.UseCapacity }
                };
            }

            var dupOut = new Dictionary<string, object>();
            if (Config.DuplicatePlatformChoices != null)
            {
                foreach (var kv in Config.DuplicatePlatformChoices)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) dupOut[kv.Key] = kv.Value ?? "";
                }
            }
            payload["duplicatePlatformChoices"] = dupOut;

            var foldersOut = new List<Dictionary<string, object>>();
            if (Config.CustomFolders != null)
            {
                foreach (var f in Config.CustomFolders)
                {
                    if (f == null) continue;
                    foldersOut.Add(new Dictionary<string, object>
                    {
                        { "id", f.Id ?? "" },
                        { "name", f.Name ?? "" },
                        { "itemIds", f.ItemIds ?? new List<string>() },
                        { "createdAt", f.CreatedAt },
                        { "updatedAt", f.UpdatedAt }
                    });
                }
            }
            payload["customFolders"] = foldersOut;

            var deletedOut = new Dictionary<string, object>();
            if (Config.DeletedCustomFolders != null)
            {
                foreach (var kv in Config.DeletedCustomFolders)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) deletedOut[kv.Key] = kv.Value;
                }
            }
            payload["deletedCustomFolders"] = deletedOut;

            WriteJsonAtomic(Path.Combine(DataDir, "config.json"), payload);
        }

        private void LoadLibrary()
        {
            var d = ReadJsonDict(Path.Combine(DataDir, "library.json"));
            if (d == null) return;
            var list = new List<MediaItem>();
            foreach (var o in JsonHelper.List(d, "items"))
            {
                var idict = o as Dictionary<string, object>;
                if (idict == null) continue;
                var item = ParseMediaItem(idict);
                if (item != null && !string.IsNullOrEmpty(item.Id)) list.Add(item);
            }
            Library = list;
        }

        private static MediaItem ParseMediaItem(Dictionary<string, object> d)
        {
            var item = new MediaItem
            {
                Id = JsonHelper.Str(d, "id"),
                Key = JsonHelper.Str(d, "key"),
                Provider = JsonHelper.Str(d, "provider", "quark"),
                ManualLocked = JsonHelper.Bool(d, "manualLocked", false),
                Kind = JsonHelper.Str(d, "kind", "movie"),
                Category = JsonHelper.Str(d, "category"),
                Title = JsonHelper.Str(d, "title"),
                RawTitle = JsonHelper.Str(d, "rawTitle"),
                AltTitle = JsonHelper.Str(d, "altTitle"),
                Year = JsonHelper.NullableInt(d, "year"),
                Season = JsonHelper.NullableInt(d, "season"),
                DefaultFid = JsonHelper.Str(d, "defaultFid"),
                Cover = JsonHelper.Str(d, "cover"),
                CoverRemote = JsonHelper.Str(d, "coverRemote"),
                AddedAt = JsonHelper.Long(d, "addedAt"),
                UpdatedAt = JsonHelper.Long(d, "updatedAt"),
                DefaultSubtitle = JsonHelper.Str(d, "defaultSubtitle")
            };

            var src = JsonHelper.Dict(d, "source");
            if (src != null)
            {
                item.SourceRootName = JsonHelper.Str(src, "rootName");
                item.SourcePath = JsonHelper.Str(src, "path");
            }

            foreach (var fo in JsonHelper.List(d, "files"))
            {
                var fd = fo as Dictionary<string, object>;
                if (fd == null) continue;
                var qd = JsonHelper.Dict(fd, "quality");
                item.Files.Add(new MediaFile
                {
                    Provider = JsonHelper.Str(fd, "provider", item.Provider),
                    Fid = JsonHelper.Str(fd, "fid"),
                    PickCode = JsonHelper.Str(fd, "pickCode"),
                    Name = JsonHelper.Str(fd, "name"),
                    Path = JsonHelper.Str(fd, "path"),
                    Size = JsonHelper.Long(fd, "size"),
                    Season = JsonHelper.NullableInt(fd, "season"),
                    Episode = JsonHelper.NullableInt(fd, "episode"),
                    Ext = JsonHelper.Str(fd, "ext"),
                    UpdatedAt = JsonHelper.Long(fd, "updatedAt"),
                    Quality = qd == null ? new MediaQuality() : new MediaQuality
                    {
                        Resolution = JsonHelper.Str(qd, "resolution"),
                        Source = JsonHelper.Str(qd, "source"),
                        Hdr = JsonHelper.Bool(qd, "hdr"),
                        Codec = JsonHelper.Str(qd, "codec"),
                        Label = JsonHelper.Str(qd, "label")
                    }
                });
            }

            foreach (var so in JsonHelper.List(d, "subtitles"))
            {
                var sd = so as Dictionary<string, object>;
                if (sd == null) continue;
                item.Subtitles.Add(new SubtitleTrack
                {
                    Provider = JsonHelper.Str(sd, "provider", item.Provider),
                    Fid = JsonHelper.Str(sd, "fid"),
                    PickCode = JsonHelper.Str(sd, "pickCode"),
                    Name = JsonHelper.Str(sd, "name"),
                    Path = JsonHelper.Str(sd, "path"),
                    Ext = JsonHelper.Str(sd, "ext"),
                    IsDefault = JsonHelper.Bool(sd, "default")
                });
            }

            var md = JsonHelper.Dict(d, "meta");
            if (md != null)
            {
                item.Meta = new MediaMeta
                {
                    DoubanId = JsonHelper.Str(md, "doubanId"),
                    IsTv = JsonHelper.Bool(md, "isTv"),
                    Title = JsonHelper.Str(md, "title"),
                    OriginalTitle = JsonHelper.Str(md, "originalTitle"),
                    Year = JsonHelper.NullableInt(md, "year"),
                    Rating = JsonHelper.Double(md, "rating"),
                    RatingCount = JsonHelper.Int(md, "ratingCount"),
                    Genres = JsonHelper.StrList(md, "genres"),
                    Countries = JsonHelper.StrList(md, "countries"),
                    Intro = JsonHelper.Str(md, "intro"),
                    CoverUrl = JsonHelper.Str(md, "coverUrl"),
                    Cover = JsonHelper.Str(md, "cover"),
                    CoverRemote = JsonHelper.Str(md, "coverRemote"),
                    Directors = JsonHelper.StrList(md, "directors"),
                    Actors = JsonHelper.StrList(md, "actors"),
                    Durations = JsonHelper.StrList(md, "durations"),
                    EpisodesCount = JsonHelper.Int(md, "episodesCount"),
                    DetailLoaded = JsonHelper.Bool(md, "detailLoaded"),
                    Source = JsonHelper.Str(md, "source"),
                    CollectionName = JsonHelper.Str(md, "collectionName")
                };
            }
            return item;
        }

        public void SaveLibrary()
        {
            var items = new List<Dictionary<string, object>>();
            lock (LibraryLock)
            {
            foreach (var it in Library)
            {
                var files = new List<Dictionary<string, object>>();
                foreach (var f in it.Files)
                {
                    files.Add(new Dictionary<string, object>
                    {
                        { "provider", string.IsNullOrEmpty(f.Provider) ? it.Provider : f.Provider },
                        { "fid", f.Fid },
                        { "pickCode", f.PickCode ?? "" },
                        { "name", f.Name },
                        { "path", f.Path },
                        { "size", f.Size },
                        { "season", f.Season },
                        { "episode", f.Episode },
                        { "ext", f.Ext },
                        { "updatedAt", f.UpdatedAt },
                        { "quality", new Dictionary<string, object>
                            {
                                { "resolution", f.Quality != null ? f.Quality.Resolution : "" },
                                { "source", f.Quality != null ? f.Quality.Source : "" },
                                { "hdr", f.Quality != null && f.Quality.Hdr },
                                { "codec", f.Quality != null ? f.Quality.Codec : "" },
                                { "label", f.Quality != null ? f.Quality.Label : "" }
                            }
                        }
                    });
                }

                var subs = new List<Dictionary<string, object>>();
                foreach (var s in it.Subtitles)
                {
                    subs.Add(new Dictionary<string, object>
                    {
                        { "provider", string.IsNullOrEmpty(s.Provider) ? it.Provider : s.Provider },
                        { "fid", s.Fid },
                        { "pickCode", s.PickCode ?? "" },
                        { "name", s.Name },
                        { "path", s.Path ?? "" },
                        { "ext", s.Ext },
                        { "default", s.IsDefault }
                    });
                }

                Dictionary<string, object> metaObj = null;
                if (it.Meta != null)
                {
                    metaObj = new Dictionary<string, object>
                    {
                        { "doubanId", it.Meta.DoubanId },
                        { "isTv", it.Meta.IsTv },
                        { "title", it.Meta.Title },
                        { "originalTitle", it.Meta.OriginalTitle },
                        { "year", it.Meta.Year },
                        { "rating", it.Meta.Rating },
                        { "ratingCount", it.Meta.RatingCount },
                        { "genres", it.Meta.Genres },
                        { "countries", it.Meta.Countries },
                        { "intro", it.Meta.Intro },
                        { "coverUrl", it.Meta.CoverUrl },
                        { "cover", it.Meta.Cover },
                        { "coverRemote", it.Meta.CoverRemote },
                        { "directors", it.Meta.Directors },
                        { "actors", it.Meta.Actors },
                        { "durations", it.Meta.Durations },
                        { "episodesCount", it.Meta.EpisodesCount },
                        { "detailLoaded", it.Meta.DetailLoaded },
                        { "source", it.Meta.Source },
                        { "collectionName", it.Meta.CollectionName ?? "" }
                    };
                }

                items.Add(new Dictionary<string, object>
                {
                    { "id", it.Id },
                    { "key", it.Key },
                    { "provider", string.IsNullOrEmpty(it.Provider) ? "quark" : it.Provider },
                    { "manualLocked", it.ManualLocked },
                    { "kind", it.Kind },
                    { "category", it.Category ?? "" },
                    { "title", it.Title },
                    { "rawTitle", it.RawTitle ?? "" },
                    { "altTitle", it.AltTitle ?? "" },
                    { "year", it.Year },
                    { "season", it.Season },
                    { "files", files },
                    { "defaultFid", it.DefaultFid },
                    { "cover", it.Cover },
                    { "coverRemote", it.CoverRemote },
                    { "meta", metaObj },
                    { "addedAt", it.AddedAt },
                    { "updatedAt", it.UpdatedAt },
                    { "source", new Dictionary<string, object> { { "rootName", it.SourceRootName }, { "path", it.SourcePath } } },
                    { "subtitles", subs },
                    { "defaultSubtitle", it.DefaultSubtitle }
                });
            }
            }

            var payload = new Dictionary<string, object>
            {
                { "version", 2 },
                { "updatedAt", JsonHelper.NowMs() },
                { "items", items }
            };
            WriteJsonAtomic(Path.Combine(DataDir, "library.json"), payload);
        }

        public bool RemoveMediaItem(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;
            int removed = 0;
            bool foldersChanged = false;
            lock (LibraryLock)
            {
                for (int i = Library.Count - 1; i >= 0; i--)
                {
                    if (Library[i].Id == itemId)
                    {
                        Library.RemoveAt(i);
                        removed++;
                    }
                }
                if (removed > 0)
                {
                    Progress.Remove(itemId);
                    if (Config != null && Config.CustomFolders != null)
                    {
                        long now = JsonHelper.NowMs();
                        foreach (var f in Config.CustomFolders)
                        {
                            if (f == null || f.ItemIds == null) continue;
                            int pruned = f.ItemIds.RemoveAll(delegate(string x)
                            {
                                return string.Equals(x, itemId, StringComparison.OrdinalIgnoreCase);
                            });
                            if (pruned > 0)
                            {
                                f.UpdatedAt = now;
                                foldersChanged = true;
                            }
                        }
                    }
                }
            }
            if (removed > 0)
            {
                SaveLibrary();
                SaveProgressSnapshot();
                if (foldersChanged) SaveConfig();
            }
            return removed > 0;
        }

        public void SaveProgressSnapshot()
        {
            var ser = new Dictionary<string, object>();
            foreach (var kv in Progress)
            {
                var filesObj = new Dictionary<string, object>();
                foreach (var fkv in kv.Value.Files)
                {
                    filesObj[fkv.Key] = new Dictionary<string, object>
                    {
                        { "time", fkv.Value.Time },
                        { "duration", fkv.Value.Duration },
                        { "at", fkv.Value.At }
                    };
                }
                ser[kv.Key] = new Dictionary<string, object>
                {
                    { "lastFid", kv.Value.LastFid },
                    { "lastAt", kv.Value.LastAt },
                    { "files", filesObj }
                };
            }
            WriteJsonAtomic(Path.Combine(DataDir, "progress.json"),
                new Dictionary<string, object> { { "version", 2 }, { "items", ser } });
        }

        private void LoadProgress()
        {
            var d = ReadJsonDict(Path.Combine(DataDir, "progress.json"));
            if (d == null) return;
            var map = new Dictionary<string, ItemProgress>();
            var items = JsonHelper.Dict(d, "items") ?? d;
            foreach (var kv in items)
            {
                var entry = kv.Value as Dictionary<string, object>;
                if (entry == null) continue;
                var ip = new ItemProgress
                {
                    LastFid = JsonHelper.Str(entry, "lastFid"),
                    LastAt = JsonHelper.Long(entry, "lastAt")
                };
                var files = JsonHelper.Dict(entry, "files");
                if (files != null)
                {
                    foreach (var fkv in files)
                    {
                        var fd = fkv.Value as Dictionary<string, object>;
                        if (fd == null) continue;
                        ip.Files[fkv.Key] = new FileProgress
                        {
                            Time = JsonHelper.Double(fd, "time"),
                            Duration = JsonHelper.Double(fd, "duration"),
                            At = JsonHelper.Long(fd, "at")
                        };
                    }
                }
                map[kv.Key] = ip;
            }
            Progress = map;
        }

        public void SaveProgress(string itemId, string fid, double time, double duration)
        {
            if (string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(fid)) return;
            long now = JsonHelper.NowMs();
            var ser = new Dictionary<string, object>();
            lock (LibraryLock)
            {
            ItemProgress ip;
            if (!Progress.TryGetValue(itemId, out ip))
            {
                ip = new ItemProgress();
                Progress[itemId] = ip;
            }
            ip.LastFid = fid;
            ip.LastAt = now;
            ip.Files[fid] = new FileProgress { Time = time, Duration = duration, At = now };

            foreach (var kv in Progress)
            {
                var filesObj = new Dictionary<string, object>();
                foreach (var fkv in kv.Value.Files)
                {
                    filesObj[fkv.Key] = new Dictionary<string, object>
                    {
                        { "time", fkv.Value.Time },
                        { "duration", fkv.Value.Duration },
                        { "at", fkv.Value.At }
                    };
                }
                ser[kv.Key] = new Dictionary<string, object>
                {
                    { "lastFid", kv.Value.LastFid },
                    { "lastAt", kv.Value.LastAt },
                    { "files", filesObj }
                };
            }
            }
            WriteJsonAtomic(Path.Combine(DataDir, "progress.json"),
                new Dictionary<string, object> { { "version", 2 }, { "items", ser } });
        }

        public FileProgress GetFileProgress(string itemId, string fid)
        {
            ItemProgress ip;
            if (!Progress.TryGetValue(itemId ?? "", out ip)) return null;
            FileProgress fp;
            if (!ip.Files.TryGetValue(fid ?? "", out fp)) return null;
            return fp;
        }

        private void LoadPrefs()
        {
            var d = ReadJsonDict(Path.Combine(DataDir, "prefs.json"));
            if (d != null) PlayerPrefs = d;
        }

        public void SavePref(string key, object value)
        {
            PlayerPrefs[key] = value;
            WriteJsonAtomic(Path.Combine(DataDir, "prefs.json"), PlayerPrefs);
        }

        public double GetPrefDouble(string key, double fallback)
        {
            return JsonHelper.Double(PlayerPrefs, key, fallback);
        }

        public string GetPrefStr(string key, string fallback)
        {
            return JsonHelper.Str(PlayerPrefs, key, fallback);
        }
    }
}
