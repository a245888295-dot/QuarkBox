using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuarkBoxNative
{
    public static class LibrarySyncService
    {
        public const string SchemaVersion = "quarkbox-sync-v1";

        public static Dictionary<string, object> BuildExportDict(AppStore store)
        {
            if (store == null) return new Dictionary<string, object>();
            lock (store.LibraryLock)
            {
                return BuildExportDictCore(store);
            }
        }

        private static Dictionary<string, object> BuildExportDictCore(AppStore store)
        {
            var roots = new List<Dictionary<string, object>>();
            if (store.Config != null && store.Config.ScanRoots != null)
            {
                foreach (var r in store.Config.ScanRoots)
                {
                    roots.Add(new Dictionary<string, object>
                    {
                        { "provider", string.IsNullOrEmpty(r.Provider) ? "quark" : r.Provider },
                        { "fid", r.Fid ?? "" },
                        { "name", r.Name ?? "" },
                        { "path", r.Path ?? "/" }
                    });
                }
            }

            var libList = new List<Dictionary<string, object>>();
            if (store.Library != null)
            {
                foreach (var it in store.Library)
                {
                    var files = new List<Dictionary<string, object>>();
                    if (it.Files != null)
                    {
                        foreach (var f in it.Files)
                        {
                            files.Add(new Dictionary<string, object>
                            {
                                { "provider", string.IsNullOrEmpty(f.Provider) ? it.Provider : f.Provider },
                                { "fid", f.Fid ?? "" },
                                { "pickCode", f.PickCode ?? "" },
                                { "name", f.Name ?? "" },
                                { "path", f.Path ?? "" },
                                { "size", f.Size },
                                { "season", f.Season },
                                { "episode", f.Episode },
                                { "ext", f.Ext ?? "" },
                                { "updatedAt", f.UpdatedAt },
                                { "quality", new Dictionary<string, object>
                                    {
                                        { "resolution", f.Quality != null ? (f.Quality.Resolution ?? "") : "" },
                                        { "source", f.Quality != null ? (f.Quality.Source ?? "") : "" },
                                        { "hdr", f.Quality != null && f.Quality.Hdr },
                                        { "codec", f.Quality != null ? (f.Quality.Codec ?? "") : "" },
                                        { "label", f.Quality != null ? (f.Quality.Label ?? "") : "" }
                                    }
                                }
                            });
                        }
                    }

                    var subs = new List<Dictionary<string, object>>();
                    if (it.Subtitles != null)
                    {
                        foreach (var s in it.Subtitles)
                        {
                            subs.Add(new Dictionary<string, object>
                            {
                                { "provider", string.IsNullOrEmpty(s.Provider) ? it.Provider : s.Provider },
                                { "fid", s.Fid ?? "" },
                                { "pickCode", s.PickCode ?? "" },
                                { "name", s.Name ?? "" },
                                { "path", s.Path ?? "" },
                                { "ext", s.Ext ?? "" },
                                { "default", s.IsDefault }
                            });
                        }
                    }

                    // Expose ONLY safe relative cover filename (never personal disk paths!)
                    string coverFile = "";
                    string localCover = store.ResolveCoverLocalPath(it);
                    if (!string.IsNullOrEmpty(localCover) && File.Exists(localCover))
                        coverFile = Path.GetFileName(localCover);

                    Dictionary<string, object> metaObj = null;
                    if (it.Meta != null)
                    {
                        metaObj = new Dictionary<string, object>
                        {
                            { "doubanId", it.Meta.DoubanId ?? "" },
                            { "isTv", it.Meta.IsTv },
                            { "title", it.Meta.Title ?? "" },
                            { "originalTitle", it.Meta.OriginalTitle ?? "" },
                            { "year", it.Meta.Year },
                            { "rating", it.Meta.Rating },
                            { "ratingCount", it.Meta.RatingCount },
                            { "genres", it.Meta.Genres ?? new List<string>() },
                            { "countries", it.Meta.Countries ?? new List<string>() },
                            { "intro", it.Meta.Intro ?? "" },
                            { "coverUrl", it.Meta.CoverUrl ?? "" },
                            { "coverRemote", it.Meta.CoverRemote ?? "" },
                            { "directors", it.Meta.Directors ?? new List<string>() },
                            { "actors", it.Meta.Actors ?? new List<string>() },
                            { "durations", it.Meta.Durations ?? new List<string>() },
                            { "episodesCount", it.Meta.EpisodesCount },
                            { "detailLoaded", it.Meta.DetailLoaded },
                            { "source", it.Meta.Source ?? "" },
                            { "collectionName", it.Meta.CollectionName ?? "" }
                        };
                    }

                    libList.Add(new Dictionary<string, object>
                    {
                        { "id", it.Id ?? "" },
                        { "key", it.Key ?? "" },
                        { "provider", string.IsNullOrEmpty(it.Provider) ? "quark" : it.Provider },
                        { "manualLocked", it.ManualLocked },
                        { "kind", it.Kind ?? "movie" },
                        { "category", it.Category ?? "" },
                        { "title", it.Title ?? "" },
                        { "rawTitle", it.RawTitle ?? "" },
                        { "altTitle", it.AltTitle ?? "" },
                        { "year", it.Year },
                        { "season", it.Season },
                        { "files", files },
                        { "defaultFid", it.DefaultFid ?? "" },
                        { "coverFile", coverFile },
                        { "coverRemote", it.CoverRemote ?? "" },
                        { "meta", metaObj },
                        { "addedAt", it.AddedAt },
                        { "updatedAt", it.UpdatedAt },
                        { "source", new Dictionary<string, object> { { "rootName", it.SourceRootName ?? "" }, { "path", it.SourcePath ?? "" } } },
                        { "subtitles", subs },
                        { "defaultSubtitle", it.DefaultSubtitle ?? "" }
                    });
                }
            }

            var progObj = new Dictionary<string, object>();
            if (store.Progress != null)
            {
                foreach (var kv in store.Progress)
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
                    progObj[kv.Key] = new Dictionary<string, object>
                    {
                        { "lastFid", kv.Value.LastFid ?? "" },
                        { "lastAt", kv.Value.LastAt },
                        { "files", filesObj }
                    };
                }
            }

            // Custom folders (user-curated collections) — never includes any credentials
            var foldersOut = new List<Dictionary<string, object>>();
            if (store.Config != null && store.Config.CustomFolders != null)
            {
                foreach (var f in store.Config.CustomFolders)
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

            // Cross-cloud duplicate provider choices (conflictKey -> provider)
            var dupChoicesOut = new Dictionary<string, object>();
            if (store.Config != null && store.Config.DuplicatePlatformChoices != null)
            {
                foreach (var kv in store.Config.DuplicatePlatformChoices)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) dupChoicesOut[kv.Key] = kv.Value ?? "";
                }
            }

            // Tombstones for deleted custom folders (folderId -> deletedAt ms)
            var deletedFoldersOut = new Dictionary<string, object>();
            if (store.Config != null && store.Config.DeletedCustomFolders != null)
            {
                foreach (var kv in store.Config.DeletedCustomFolders)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) deletedFoldersOut[kv.Key] = kv.Value;
                }
            }

            return new Dictionary<string, object>
            {
                { "schema", SchemaVersion },
                { "exportedAt", JsonHelper.NowMs() },
                { "scanRoots", roots },
                { "library", libList },
                { "progress", progObj },
                { "customFolders", foldersOut },
                { "deletedCustomFolders", deletedFoldersOut },
                { "duplicatePlatformChoices", dupChoicesOut }
            };
        }

        public static string BuildExportJson(AppStore store)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            return js.Serialize(BuildExportDict(store));
        }

        private static readonly SemaphoreSlim _cloudSyncSem = new SemaphoreSlim(1, 1);
        private static readonly object _debounceLock = new object();
        private static CancellationTokenSource _debounceCts;

        public static async Task<Tuple<bool, int, int>> PullFromQuarkCloudAsync(
            AppStore store, QuarkClient quark, CancellationToken ct = default(CancellationToken))
        {
            if (store == null || quark == null || !quark.HasCookie())
                return Tuple.Create(false, 0, 0);

            bool acquired = false;
            try
            {
                await _cloudSyncSem.WaitAsync(ct).ConfigureAwait(false);
                acquired = true;
                string json = await quark.DownloadSyncSnapshotAsync(ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json))
                    return Tuple.Create(false, 0, 0);

                var res = ImportFromJson(store, json);
                store.Config.LastCloudSyncAt = JsonHelper.NowMs();
                store.SaveConfig();
                return Tuple.Create(res.Item1 > 0 || res.Item2 > 0, res.Item1, res.Item2);
            }
            catch (Exception ex)
            {
                if (store != null) store.Log("PullFromQuarkCloud failed: " + ex.Message);
                return Tuple.Create(false, 0, 0);
            }
            finally
            {
                if (acquired) { try { _cloudSyncSem.Release(); } catch { } }
            }
        }

        public static async Task<bool> PushToQuarkCloudAsync(
            AppStore store, QuarkClient quark, bool debounced = false, bool forceIfEmpty = false, CancellationToken ct = default(CancellationToken))
        {
            if (store == null || store.Config == null || quark == null || !quark.HasCookie())
                return false;
            if (!debounced && !store.Config.AutoCloudSync && !forceIfEmpty)
                return false;
            if (debounced && !store.Config.AutoCloudSync)
                return false;
            if (!forceIfEmpty && (store.Library == null || store.Library.Count == 0) &&
                (store.Progress == null || store.Progress.Count == 0) &&
                (store.Config.ScanRoots == null || store.Config.ScanRoots.Count == 0))
                return false;

            if (debounced)
            {
                CancellationToken debToken;
                lock (_debounceLock)
                {
                    if (_debounceCts != null) { try { _debounceCts.Cancel(); } catch { } }
                    _debounceCts = new CancellationTokenSource();
                    debToken = _debounceCts.Token;
                }
                bool cancelled = false;
                try { await Task.Delay(30000, debToken).ConfigureAwait(false); } catch { cancelled = true; }
                if (cancelled || ct.IsCancellationRequested) return false;
            }

            bool acquired = false;
            try
            {
                await _cloudSyncSem.WaitAsync(ct).ConfigureAwait(false);
                acquired = true;
                try
                {
                    string remoteJson = await quark.DownloadSyncSnapshotAsync(ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(remoteJson))
                        ImportFromJson(store, remoteJson);
                }
                catch { }
                string json = BuildExportJson(store);
                await quark.UploadSyncSnapshotAsync(json, ct).ConfigureAwait(false);
                store.Config.LastCloudSyncAt = JsonHelper.NowMs();
                store.SaveConfig();
                return true;
            }
            catch (Exception ex)
            {
                if (store != null) store.Log("PushToQuarkCloud failed: " + ex.Message);
                return false;
            }
            finally
            {
                if (acquired) { try { _cloudSyncSem.Release(); } catch { } }
            }
        }

        public static void ExportToFile(AppStore store, string destPath)
        {
            string json = BuildExportJson(store);
            File.WriteAllText(destPath, json, new UTF8Encoding(false));
        }

        public static Tuple<int, int> ImportFromJson(AppStore store, string jsonText)
        {
            if (string.IsNullOrWhiteSpace(jsonText))
                throw new InvalidOperationException("同步文件内容为空");

            var js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            var root = js.Deserialize<Dictionary<string, object>>(jsonText);
            if (root == null)
                throw new InvalidOperationException("同步 JSON 格式无效");
            long nowMs = JsonHelper.NowMs();
            long maxValid = nowMs + 10L * 60L * 1000L;

            // 1. Merge ScanRoots
            var incomingRoots = new List<ScanRoot>();
            foreach (var rObj in JsonHelper.List(root, "scanRoots"))
            {
                var rd = rObj as Dictionary<string, object>;
                if (rd == null) continue;
                string fid = JsonHelper.Str(rd, "fid");
                if (string.IsNullOrEmpty(fid)) continue;
                incomingRoots.Add(new ScanRoot
                {
                    Provider = JsonHelper.Str(rd, "provider", "quark"),
                    Fid = fid,
                    Name = JsonHelper.Str(rd, "name", fid),
                    Path = JsonHelper.Str(rd, "path", "/")
                });
            }
            LibraryScanner.MergeScanRootsIntoConfig(store, incomingRoots);

            // 2. Smart merge library
            int mergedCount = 0;
            int progCount = 0;
            lock (store.LibraryLock)
            {
            var existingById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var existingByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < store.Library.Count; i++)
            {
                var cur = store.Library[i];
                if (!string.IsNullOrEmpty(cur.Id)) existingById[cur.Id] = i;
                if (!string.IsNullOrEmpty(cur.Key)) existingByKey[cur.Key] = i;
            }

            foreach (var obj in JsonHelper.List(root, "library"))
            {
                var d = obj as Dictionary<string, object>;
                if (d == null) continue;
                var inc = ParseSyncMediaItem(d, store);
                if (inc == null || string.IsNullOrEmpty(inc.Id)) continue;

                int idx;
                if (existingById.TryGetValue(inc.Id, out idx) || existingByKey.TryGetValue(inc.Key, out idx))
                {
                    var cur = store.Library[idx];
                    bool preferIncoming = (inc.ManualLocked && !cur.ManualLocked)
                        || (inc.UpdatedAt > cur.UpdatedAt)
                        || (cur.Meta == null && inc.Meta != null);
                    if (preferIncoming)
                    {
                        store.Library[idx] = inc;
                        mergedCount++;
                    }
                }
                else
                {
                    existingById[inc.Id] = store.Library.Count;
                    if (!string.IsNullOrEmpty(inc.Key)) existingByKey[inc.Key] = store.Library.Count;
                    store.Library.Add(inc);
                    mergedCount++;
                }
            }

            // 3. Merge progress (supports both Windows nested {lastFid, lastAt, files} and Android {fid, positionMs, durationMs, updatedAt})
            var pDict = JsonHelper.Dict(root, "progress");
            if (pDict != null)
            {
                foreach (var kv in pDict)
                {
                    var pd = kv.Value as Dictionary<string, object>;
                    if (pd == null) continue;
                    string itemId = kv.Key;
                    if (pd.ContainsKey("files"))
                    {
                        long incAt = JsonHelper.Long(pd, "lastAt");
                        string incLastFid = JsonHelper.Str(pd, "lastFid");
                        ItemProgress curIp;
                        bool created = false;
                        if (!store.Progress.TryGetValue(itemId, out curIp))
                        {
                            curIp = new ItemProgress { LastFid = incLastFid, LastAt = incAt };
                            store.Progress[itemId] = curIp;
                            created = true;
                        }
                        bool itemChanged = created;
                        if (incAt > curIp.LastAt)
                        {
                            curIp.LastAt = incAt;
                            if (!string.IsNullOrEmpty(incLastFid)) curIp.LastFid = incLastFid;
                            itemChanged = true;
                        }
                        var files = JsonHelper.Dict(pd, "files");
                        if (files != null)
                        {
                            foreach (var fkv in files)
                            {
                                var fd = fkv.Value as Dictionary<string, object>;
                                if (fd == null) continue;
                                var incFp = new FileProgress
                                {
                                    Time = JsonHelper.Double(fd, "time"),
                                    Duration = JsonHelper.Double(fd, "duration"),
                                    At = JsonHelper.Long(fd, "at")
                                };
                                FileProgress curFp;
                                if (!curIp.Files.TryGetValue(fkv.Key, out curFp) || incFp.At > curFp.At)
                                {
                                    curIp.Files[fkv.Key] = incFp;
                                    itemChanged = true;
                                }
                            }
                        }
                        if (itemChanged) progCount++;
                    }
                    else
                    {
                        string fid = JsonHelper.Str(pd, "fid");
                        long posMs = JsonHelper.Long(pd, "positionMs");
                        long durMs = JsonHelper.Long(pd, "durationMs");
                        long upAt = JsonHelper.Long(pd, "updatedAt");
                        if (!string.IsNullOrEmpty(fid))
                        {
                            ItemProgress curIp;
                            if (!store.Progress.TryGetValue(itemId, out curIp) || upAt > curIp.LastAt)
                            {
                                var ip = curIp ?? new ItemProgress();
                                ip.LastFid = fid;
                                ip.LastAt = upAt;
                                ip.Files[fid] = new FileProgress
                                {
                                    Time = posMs / 1000.0,
                                    Duration = durMs / 1000.0,
                                    At = upAt
                                };
                                store.Progress[itemId] = ip;
                                progCount++;
                            }
                        }
                    }
                }
            }
            }

            // 4 & 5. Merge custom folders and duplicate platform choices under ConfigLock
            lock (store.ConfigLock)
            {
                if (store.Config.CustomFolders == null)
                    store.Config.CustomFolders = new List<CustomFolder>();
                if (store.Config.DeletedCustomFolders == null)
                    store.Config.DeletedCustomFolders = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

                // 4a. Merge incoming tombstones keeping max timestamp per folder id
                var incDeleted = JsonHelper.Dict(root, "deletedCustomFolders");
                if (incDeleted != null)
                {
                    foreach (var kv in incDeleted)
                    {
                        if (string.IsNullOrEmpty(kv.Key)) continue;
                        long ts = 0;
                        if (kv.Value != null) long.TryParse(Convert.ToString(kv.Value), out ts);
                        if (ts > maxValid) ts = maxValid;
                        long curTs;
                        if (!store.Config.DeletedCustomFolders.TryGetValue(kv.Key, out curTs) || ts > curTs)
                            store.Config.DeletedCustomFolders[kv.Key] = ts;
                    }
                }

                // 4b. Remove local folders whose tombstone deletedAt >= folder.UpdatedAt
                var tombMap = store.Config.DeletedCustomFolders;
                store.Config.CustomFolders.RemoveAll(delegate(CustomFolder f)
                {
                    if (f == null || string.IsNullOrEmpty(f.Id)) return false;
                    if (f.UpdatedAt > maxValid) f.UpdatedAt = maxValid;
                    long delAt;
                    if (!tombMap.TryGetValue(f.Id, out delAt)) return false;
                    if (delAt > maxValid) delAt = maxValid;
                    return delAt > 0 && delAt >= f.UpdatedAt;
                });

                foreach (var fObj in JsonHelper.List(root, "customFolders"))
                {
                    var fd = fObj as Dictionary<string, object>;
                    if (fd == null) continue;
                    string fid = JsonHelper.Str(fd, "id");
                    if (string.IsNullOrEmpty(fid)) continue;
                    var inc = new CustomFolder
                    {
                        Id = fid,
                        Name = JsonHelper.Str(fd, "name"),
                        ItemIds = JsonHelper.StrList(fd, "itemIds"),
                        CreatedAt = JsonHelper.Long(fd, "createdAt"),
                        UpdatedAt = JsonHelper.Long(fd, "updatedAt")
                    };
                    if (inc.UpdatedAt > maxValid) inc.UpdatedAt = maxValid;
                    if (inc.CreatedAt > maxValid) inc.CreatedAt = maxValid;
                    long tomb;
                    if (tombMap.TryGetValue(inc.Id, out tomb) && tomb > 0 && tomb >= inc.UpdatedAt) continue;
                    CustomFolder cur = null;
                    foreach (var ef in store.Config.CustomFolders)
                    {
                        if (ef != null && string.Equals(ef.Id, inc.Id, StringComparison.OrdinalIgnoreCase)) { cur = ef; break; }
                    }
                    if (cur == null) store.Config.CustomFolders.Add(inc);
                    else if (inc.UpdatedAt > cur.UpdatedAt) store.Config.CustomFolders[store.Config.CustomFolders.IndexOf(cur)] = inc;
                }

                // 5. Merge duplicate platform choices (incoming overrides existing for shared keys)
                var dupDict = JsonHelper.Dict(root, "duplicatePlatformChoices");
                if (dupDict != null)
                {
                    if (store.Config.DuplicatePlatformChoices == null)
                        store.Config.DuplicatePlatformChoices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in dupDict)
                    {
                        if (string.IsNullOrEmpty(kv.Key)) continue;
                        string val = kv.Value == null ? "" : Convert.ToString(kv.Value);
                        if (!string.IsNullOrEmpty(val)) store.Config.DuplicatePlatformChoices[kv.Key] = val;
                    }
                }
            }

            store.SaveConfig();
            store.SaveLibrary();
            if (progCount > 0)
            {
                store.SaveProgressSnapshot();
            }
            return Tuple.Create(mergedCount, progCount);
        }

        public static Tuple<int, int> ImportFromFile(AppStore store, string filePath)
        {
            string txt = File.ReadAllText(filePath, Encoding.UTF8);
            return ImportFromJson(store, txt);
        }

        private static MediaItem ParseSyncMediaItem(Dictionary<string, object> d, AppStore store)
        {
            var item = new MediaItem
            {
                Id = JsonHelper.Str(d, "id"),
                Key = JsonHelper.Str(d, "key"),
                Provider = JsonHelper.Str(d, "provider", "quark"),
                ManualLocked = JsonHelper.Bool(d, "manualLocked"),
                Kind = JsonHelper.Str(d, "kind", "movie"),
                Category = JsonHelper.Str(d, "category"),
                Title = JsonHelper.Str(d, "title"),
                RawTitle = JsonHelper.Str(d, "rawTitle"),
                AltTitle = JsonHelper.Str(d, "altTitle"),
                Year = JsonHelper.NullableInt(d, "year"),
                Season = JsonHelper.NullableInt(d, "season"),
                DefaultFid = JsonHelper.Str(d, "defaultFid"),
                CoverRemote = JsonHelper.Str(d, "coverRemote"),
                AddedAt = JsonHelper.Long(d, "addedAt"),
                UpdatedAt = JsonHelper.Long(d, "updatedAt"),
                DefaultSubtitle = JsonHelper.Str(d, "defaultSubtitle")
            };

            string coverFile = JsonHelper.Str(d, "coverFile");
            if (!string.IsNullOrEmpty(coverFile))
                item.Cover = "/covers/" + Path.GetFileName(coverFile);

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
                    Cover = !string.IsNullOrEmpty(coverFile) ? ("/covers/" + Path.GetFileName(coverFile)) : "",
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

        public static string GetPreferredLanIp()
        {
            string fallback = "127.0.0.1";
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("192.168.") || ip.StartsWith("10.")) return ip;
                        if (ip.StartsWith("172.")) fallback = ip;
                    }
                }
            }
            catch { }
            return fallback;
        }
    }

    public class LanSyncServer : IDisposable
    {
        private readonly AppStore _store;
        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private readonly string _pin;
        private int _failedPinAttempts;
        private long _lockoutUntilMs;
        private long _lastActivityMs;
        public int Port { get; private set; }
        public string SyncUrl { get; private set; }
        public string Pin { get { return _pin; } }

        public LanSyncServer(AppStore store)
        {
            _store = store;
            byte[] rng = new byte[4];
            using (var csp = RandomNumberGenerator.Create()) { csp.GetBytes(rng); }
            uint val = BitConverter.ToUInt32(rng, 0) % 900000 + 100000;
            _pin = val.ToString();
            _lastActivityMs = JsonHelper.NowMs();
        }

        public void Start()
        {
            if (_listener != null) return;
            _cts = new CancellationTokenSource();
            _lastActivityMs = JsonHelper.NowMs();
            _listener = new TcpListener(IPAddress.Any, 0);
            _listener.Start(16);
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            string ip = LibrarySyncService.GetPreferredLanIp();
            SyncUrl = "http://" + ip + ":" + Port + "/sync?pin=" + _pin;
            Task.Run(delegate { AcceptLoopAsync(_cts.Token); });
            Task.Run(async delegate
            {
                while (_cts != null && !_cts.IsCancellationRequested)
                {
                    try { await Task.Delay(30000, _cts.Token).ConfigureAwait(false); } catch { break; }
                    if (JsonHelper.NowMs() - Interlocked.Read(ref _lastActivityMs) >= 600000)
                    {
                        Dispose();
                        break;
                    }
                }
            });
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    var unused = Task.Run(delegate { HandleClientAsync(client); });
                }
                catch { break; }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 6000;
                    client.SendTimeout = 15000;
                    var ns = client.GetStream();
                    byte[] buf = new byte[4096];
                    int n = await ns.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false);
                    if (n <= 0) return;
                    string req = Encoding.ASCII.GetString(buf, 0, n);
                    int lineEnd = req.IndexOf("\r\n", StringComparison.Ordinal);
                    string firstLine = lineEnd > 0 ? req.Substring(0, lineEnd) : req;
                    string[] parts = firstLine.Split(' ');
                    if (parts.Length < 2) { await SendErrorAsync(ns, 400, "Bad Request").ConfigureAwait(false); return; }

                    string rawTarget = parts[1];
                    string pathPart = rawTarget;
                    string queryPart = "";
                    int qIdx = rawTarget.IndexOf('?');
                    if (qIdx >= 0)
                    {
                        pathPart = rawTarget.Substring(0, qIdx);
                        queryPart = rawTarget.Substring(qIdx + 1);
                    }

                    Interlocked.Exchange(ref _lastActivityMs, JsonHelper.NowMs());
                    if (JsonHelper.NowMs() < Interlocked.Read(ref _lockoutUntilMs))
                    {
                        await SendErrorAsync(ns, 429, "Too Many Attempts").ConfigureAwait(false);
                        return;
                    }

                    string reqPin = ExtractQueryParam(queryPart, "pin");
                    if (!string.Equals(reqPin, _pin, StringComparison.Ordinal))
                    {
                        int fails = Interlocked.Increment(ref _failedPinAttempts);
                        if (fails >= 5)
                        {
                            Interlocked.Exchange(ref _lockoutUntilMs, JsonHelper.NowMs() + 60000);
                            Interlocked.Exchange(ref _failedPinAttempts, 0);
                        }
                        await SendErrorAsync(ns, 403, "Forbidden").ConfigureAwait(false);
                        return;
                    }
                    Interlocked.Exchange(ref _failedPinAttempts, 0);

                    if (string.Equals(pathPart, "/sync", StringComparison.Ordinal))
                    {
                        byte[] body = Encoding.UTF8.GetBytes(LibrarySyncService.BuildExportJson(_store));
                        await SendBytesAsync(ns, 200, "application/json; charset=utf-8", body).ConfigureAwait(false);
                        return;
                    }

                    if (pathPart.StartsWith("/cover/", StringComparison.Ordinal))
                    {
                        string fileName = Uri.UnescapeDataString(pathPart.Substring("/cover/".Length));
                        if (!Regex.IsMatch(fileName, @"^[a-zA-Z0-9._-]{1,96}\.(?:jpg|jpeg|png|webp)$", RegexOptions.IgnoreCase)
                            || fileName.Contains(".."))
                        {
                            await SendErrorAsync(ns, 400, "Invalid cover filename").ConfigureAwait(false);
                            return;
                        }
                        string fullPath = Path.Combine(_store.CoverDir, fileName);
                        if (!File.Exists(fullPath))
                        {
                            await SendErrorAsync(ns, 404, "Not Found").ConfigureAwait(false);
                            return;
                        }
                        byte[] img = File.ReadAllBytes(fullPath);
                        string ct = fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png"
                            : (fileName.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ? "image/webp" : "image/jpeg");
                        await SendBytesAsync(ns, 200, ct, img).ConfigureAwait(false);
                        return;
                    }

                    await SendErrorAsync(ns, 404, "Not Found").ConfigureAwait(false);
                }
                catch { }
            }
        }

        private static string ExtractQueryParam(string query, string key)
        {
            if (string.IsNullOrEmpty(query)) return "";
            foreach (var pair in query.Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0 && string.Equals(pair.Substring(0, eq), key, StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(pair.Substring(eq + 1));
            }
            return "";
        }

        private static async Task SendBytesAsync(NetworkStream ns, int code, string contentType, byte[] body)
        {
            string hdr = "HTTP/1.1 " + code + " OK\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hBytes = Encoding.ASCII.GetBytes(hdr);
            await ns.WriteAsync(hBytes, 0, hBytes.Length).ConfigureAwait(false);
            if (body.Length > 0) await ns.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
        }

        private static async Task SendErrorAsync(NetworkStream ns, int code, string msg)
        {
            byte[] body = Encoding.UTF8.GetBytes(msg ?? "Error");
            string hdr = "HTTP/1.1 " + code + " " + (msg ?? "Error") + "\r\n" +
                "Content-Type: text/plain; charset=utf-8\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hBytes = Encoding.ASCII.GetBytes(hdr);
            await ns.WriteAsync(hBytes, 0, hBytes.Length).ConfigureAwait(false);
            await ns.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
        }

        public void Dispose()
        {
            try { if (_cts != null) _cts.Cancel(); } catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            _listener = null;
        }
    }
}
