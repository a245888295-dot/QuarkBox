using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace QuarkBoxNative
{
    public class LibraryScanner
    {
        private readonly AppStore _store;
        private readonly QuarkClient _quark;
        private readonly Netdisk115Client _net115;
        private readonly BaiduClient _baidu;
        private readonly MetadataService _meta;
        private CancellationTokenSource _cts;

        public ScanProgressState State { get; private set; }
        public event Action<ScanProgressState> ProgressChanged;
        public event Action LibraryUpdated;
        public event Action<List<DuplicateConflict>> DuplicateConflictsDetected;

        public LibraryScanner(AppStore store, QuarkClient quark, MetadataService meta, Netdisk115Client net115 = null, BaiduClient baidu = null)
        {
            _store = store;
            _quark = quark;
            _net115 = net115;
            _baidu = baidu;
            _meta = meta;
            State = new ScanProgressState();
        }

        public bool IsRunning { get { return State.Running; } }

        public void Cancel()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
            }
        }

        private void Emit()
        {
            var h = ProgressChanged;
            if (h != null) h(State);
        }

        public static void MergeScanRootsIntoConfig(AppStore store, List<ScanRoot> extraRoots)
        {
            if (store == null || extraRoots == null || extraRoots.Count == 0) return;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in store.Config.ScanRoots)
            {
                string prov = string.IsNullOrEmpty(r.Provider) ? "quark" : r.Provider;
                seen.Add(prov + ":" + r.Fid);
            }
            foreach (var r in extraRoots)
            {
                if (r == null || string.IsNullOrEmpty(r.Fid)) continue;
                string prov = string.IsNullOrEmpty(r.Provider) ? "quark" : r.Provider;
                if (seen.Add(prov + ":" + r.Fid))
                    store.Config.ScanRoots.Add(r);
            }
        }

        public async Task StartAppendScanAsync(List<ScanRoot> extraRoots)
        {
            if (State.Running || extraRoots == null || extraRoots.Count == 0) return;
            MergeScanRootsIntoConfig(_store, extraRoots);
            _store.SaveConfig();
            await StartScanAsync(extraRoots, true).ConfigureAwait(false);
        }

        public async Task StartScanAsync(List<ScanRoot> roots = null, bool appendToLibrary = false)
        {
            if (State.Running) return;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;

            List<ScanRoot> useRoots;
            if (roots != null && roots.Count > 0)
                useRoots = roots;
            else if (_store.Config.ScanRoots.Count > 0)
                useRoots = _store.Config.ScanRoots;
            else
            {
                useRoots = new List<ScanRoot>();
                if (_quark != null && _quark.HasCookie())
                    useRoots.Add(new ScanRoot { Provider = "quark", Fid = "0", Name = "夸克全部文件", Path = "/" });
                if (_net115 != null && _net115.HasCookie())
                    useRoots.Add(new ScanRoot { Provider = "115", Fid = "0", Name = "115 全部文件", Path = "/" });
                if (_baidu != null && _baidu.HasAuth())
                    useRoots.Add(new ScanRoot { Provider = "baidu", Fid = "/", Name = "百度全部文件", Path = "/" });
                if (useRoots.Count == 0)
                    useRoots.Add(new ScanRoot { Provider = "quark", Fid = "0", Name = "全部文件", Path = "/" });
            }

            State = new ScanProgressState { Running = true, Phase = "scanning", Message = "正在连接网盘…" };
            Emit();

            try
            {
                var videos = new List<QuarkFileEntry>();
                var subs = new List<QuarkFileEntry>();
                var visited = new HashSet<string>();

                foreach (var root in useRoots)
                {
                    ct.ThrowIfCancellationRequested();
                    string prov = string.IsNullOrEmpty(root.Provider) ? "quark" : root.Provider;
                    if (prov == "115")
                    {
                        if (_net115 == null || !_net115.HasCookie()) continue;
                    }
                    else if (prov == "baidu")
                    {
                        if (_baidu == null || !_baidu.HasAuth()) continue;
                    }
                    else
                    {
                        if (_quark == null || !_quark.HasCookie()) continue;
                    }
                    await WalkDirAsync(prov, root.Fid, root.Path == "/" ? "" : root.Path.TrimEnd('/'), visited, videos, subs, ct).ConfigureAwait(false);
                }

                State.Phase = "parsing";
                State.Message = "正在进行影视意图识别与智能归类…";
                Emit();

                string rootName = useRoots.Count == 1 ? useRoots[0].Name : "多个目录";
                var grpRes = MediaParser.GroupMediaWithIntent(videos, subs, rootName, true);
                var grouped = MergeDuplicateItemsByMeta(grpRes.Items);
                ApplyDuplicatePlatformChoices(grouped, _store.Config.DuplicatePlatformChoices);
                int noiseCount = grpRes.FilteredNoiseCount;

                // Self-healing metadata preservation + 100% permanent protection for ManualLocked items!
                var oldByKey = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
                var oldLockedByFid = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
                lock (_store.LibraryLock)
                {
                foreach (var old in _store.Library)
                {
                    if (!string.IsNullOrEmpty(old.Key)) oldByKey[old.Key] = old;
                    if (old.ManualLocked && old.Files != null)
                    {
                        foreach (var of in old.Files)
                            if (!string.IsNullOrEmpty(of.Fid)) oldLockedByFid[of.Fid] = old;
                    }
                }
                }
                foreach (var item in grouped)
                {
                    MediaItem prev = null;
                    if (item.Files != null)
                    {
                        foreach (var nf in item.Files)
                        {
                            if (!string.IsNullOrEmpty(nf.Fid) && oldLockedByFid.TryGetValue(nf.Fid, out prev))
                                break;
                        }
                    }
                    if (prev == null) oldByKey.TryGetValue(item.Key, out prev);

                    if (prev != null && prev.ManualLocked)
                    {
                        item.ManualLocked = true;
                        if (!string.IsNullOrWhiteSpace(prev.Title)) item.Title = prev.Title;
                        if (prev.Year.HasValue) item.Year = prev.Year;
                        if (!string.IsNullOrWhiteSpace(prev.Kind)) item.Kind = prev.Kind;
                        if (!string.IsNullOrWhiteSpace(prev.Category)) item.Category = prev.Category;
                        item.Meta = prev.Meta;
                        item.Cover = prev.Cover;
                        item.CoverRemote = prev.CoverRemote;
                    }
                    else if (prev != null && prev.Meta != null &&
                        MetadataService.IsMetaConsistentWithLocal(item, prev.Meta))
                    {
                        item.Meta = prev.Meta;
                        if (!string.IsNullOrWhiteSpace(prev.Category)) item.Category = prev.Category;
                        item.Cover = prev.Cover;
                        item.CoverRemote = prev.CoverRemote;
                        var seasons = new HashSet<int>();
                        foreach (var f in item.Files) if (f.Season.HasValue) seasons.Add(f.Season.Value);
                        string dispTitle = (item.Kind == "tv" && seasons.Count >= 2)
                            ? MetadataService.StripSeasonSuffix(prev.Meta.Title)
                            : prev.Meta.Title;
                        if (!string.IsNullOrWhiteSpace(dispTitle)) item.Title = dispTitle;
                        if (prev.Meta.Year.HasValue) item.Year = prev.Meta.Year;
                    }
                }

                lock (_store.LibraryLock)
                {
                if (appendToLibrary && _store.Library.Count > 0)
                {
                    grouped = MergeAppendScanResults(_store.Library, grouped);
                    ApplyDuplicatePlatformChoices(grouped, _store.Config.DuplicatePlatformChoices);
                }

                _store.Library.Clear();
                _store.Library.AddRange(grouped);
                }
                _store.Config.LastScanAt = JsonHelper.NowMs();
                _store.SaveLibrary();
                _store.SaveConfig();

                State.ItemsTotal = grouped.Count;
                var lu = LibraryUpdated;
                if (lu != null) lu();

                var missing = _store.Config.AutoMatch ? FindMissing(grouped) : new List<MediaItem>();
                if (missing.Count > 0)
                    await ProcessMetadataAsync(missing, ct).ConfigureAwait(false);
                else if (DeduplicateLibrary())
                    SaveAndNotify();
                int finalCount;
                lock (_store.LibraryLock) { finalCount = _store.Library.Count; }

                List<MediaItem> conflictSource;
                lock (_store.LibraryLock) { conflictSource = new List<MediaItem>(_store.Library); }
                var conflicts = DetectCrossCloudConflicts(conflictSource, _store.Config.DuplicatePlatformChoices);
                if (conflicts.Count > 0)
                {
                    var h = DuplicateConflictsDetected;
                    if (h != null) { try { h(conflicts); } catch { } }
                }

                State.Running = false;
                State.Phase = "done";
                State.Message = noiseCount > 0
                    ? ("已智能归类 " + finalCount + " 部影视（自动过滤 " + noiseCount + " 个花絮/非影视/碎片）")
                    : ("已智能归类 " + finalCount + " 部影视作品");
                Emit();
            }
            catch (OperationCanceledException)
            {
                State.Running = false;
                State.Phase = "cancelled";
                State.Message = "已取消扫描";
                Emit();
            }
            catch (Exception ex)
            {
                _store.Log("Scan error: " + ex);
                State.Running = false;
                State.Phase = "error";
                State.Error = ex.Message;
                State.Message = "扫描失败：" + ex.Message;
                Emit();
            }
        }

        private static List<MediaItem> MergeAppendScanResults(List<MediaItem> existingLibrary, List<MediaItem> newScanned)
        {
            if (newScanned == null) newScanned = new List<MediaItem>();
            var newPairSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in newScanned)
            {
                if (g == null || g.Files == null) continue;
                foreach (var gf in g.Files)
                {
                    if (gf == null || string.IsNullOrEmpty(gf.Fid)) continue;
                    newPairSet.Add(NormalizeProvider(gf.Provider) + ":" + gf.Fid);
                }
            }
            var combined = new List<MediaItem>();
            if (existingLibrary != null)
            {
                foreach (var old in existingLibrary)
                {
                    if (old == null) continue;
                    if (old.Files == null || old.Files.Count == 0)
                    {
                        combined.Add(old);
                        continue;
                    }
                    var keptFiles = new List<MediaFile>();
                    foreach (var of in old.Files)
                    {
                        if (of == null) continue;
                        bool covered = !string.IsNullOrEmpty(of.Fid) &&
                            newPairSet.Contains(NormalizeProvider(of.Provider) + ":" + of.Fid);
                        if (!covered) keptFiles.Add(of);
                    }
                    if (keptFiles.Count == 0) continue;
                    if (keptFiles.Count != old.Files.Count)
                    {
                        old.Files = keptFiles;
                        bool hasDefault = false;
                        foreach (var kf in keptFiles)
                        {
                            if (kf != null && kf.Fid == old.DefaultFid) { hasDefault = true; break; }
                        }
                        if (!hasDefault)
                        {
                            old.DefaultFid = keptFiles[0].Fid;
                            old.Provider = NormalizeProvider(keptFiles[0].Provider);
                        }
                    }
                    combined.Add(old);
                }
            }
            combined.AddRange(newScanned);
            return MergeDuplicateItemsByMeta(combined);
        }

        public static List<MediaItem> MergeDuplicateItemsByMeta(List<MediaItem> items)
        {
            if (items == null || items.Count <= 1) return items ?? new List<MediaItem>();

            // Pass 0: Title / RawTitle / AltTitle + compatible-year unification
            // Merges identical movies/shows across Quark + 115 even before metadata scraping,
            // or when one cloud copy carries a release year (`盗梦空间 (2010)`) and the other omits it (`盗梦空间`),
            // or when one uses English (`Inception`) and the other is bilingual (`盗梦空间 Inception`).
            var absorbed = new HashSet<MediaItem>();
            var titleWork = new List<MediaItem>(items);
            for (int i = 0; i < titleWork.Count; i++)
            {
                var a = titleWork[i];
                if (absorbed.Contains(a)) continue;
                var keysA = ExtractComparableTitleKeys(a);
                if (keysA.Count == 0) continue;

                for (int j = i + 1; j < titleWork.Count; j++)
                {
                    var b = titleWork[j];
                    if (absorbed.Contains(b) || a.Kind != b.Kind) continue;
                    // Never force-merge two items with distinct verified Douban IDs and distant years (remakes)
                    if (a.Meta != null && b.Meta != null &&
                        a.Meta.Source == "douban" && b.Meta.Source == "douban" &&
                        !string.IsNullOrEmpty(a.Meta.DoubanId) && !string.IsNullOrEmpty(b.Meta.DoubanId) &&
                        !string.Equals(a.Meta.DoubanId, b.Meta.DoubanId, StringComparison.OrdinalIgnoreCase) &&
                        a.Year.HasValue && b.Year.HasValue && Math.Abs(a.Year.Value - b.Year.Value) >= 3)
                        continue;

                    if (!AreYearsCompatibleForMerge(a, b)) continue;
                    var keysB = ExtractComparableTitleKeys(b);
                    bool titleMatch = false;
                    foreach (var ka in keysA)
                    {
                        if (keysB.Contains(ka)) { titleMatch = true; break; }
                    }
                    if (!titleMatch) continue;

                    MergeIntoTarget(a, b);
                    foreach (var kb in keysB) keysA.Add(kb);
                    absorbed.Add(b);
                }
            }

            var afterTitle = titleWork.FindAll(delegate(MediaItem x) { return !absorbed.Contains(x); });
            absorbed.Clear();

            // Pass 1: Sibling obfuscated mask unification (e.g. unmatched `是II相` S1 1986 merges into matched `是，首相` S2 1987!)
            var matchedItems = afterTitle.FindAll(delegate(MediaItem x) { return x.Meta != null && !string.IsNullOrEmpty(x.Meta.Title); });
            foreach (var unmatched in afterTitle)
            {
                if (unmatched.Meta != null) continue;
                string raw = !string.IsNullOrWhiteSpace(unmatched.RawTitle) ? unmatched.RawTitle : unmatched.Title;
                foreach (var target in matchedItems)
                {
                    if (target.Kind != unmatched.Kind) continue;
                    if (!MetadataService.MatchesWildcardMask(raw, target.Meta.Title)) continue;
                    if (unmatched.Year.HasValue && target.Year.HasValue && Math.Abs(unmatched.Year.Value - target.Year.Value) > 6) continue;
                    if (unmatched.Kind == "tv" && HasSeasonOverlap(target, unmatched) && !HasDifferentCloudProvider(target, unmatched)) continue;

                    MergeIntoTarget(target, unmatched);
                    absorbed.Add(unmatched);
                    break;
                }
            }

            // Pass 2: Merge matched items sharing the exact same DoubanId, OR same normalized Meta.Title / Meta.OriginalTitle
            // across different metadata engines (Douban vs Maoyan) or across different clouds (Quark + 115)!
            var byMetaId = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
            var byCanonicalTitle = new Dictionary<string, List<MediaItem>>(StringComparer.OrdinalIgnoreCase);
            var outList = new List<MediaItem>();

            foreach (var it in afterTitle)
            {
                if (absorbed.Contains(it)) continue;
                string mid = it.Meta != null ? (it.Meta.DoubanId ?? "") : "";
                string mk = !string.IsNullOrEmpty(mid) ? (it.Kind + ":" + mid) : "";

                if (!string.IsNullOrEmpty(mk))
                {
                    MediaItem existing;
                    if (byMetaId.TryGetValue(mk, out existing))
                    {
                        MergeIntoTarget(existing, it);
                        continue;
                    }
                }

                // Cross-source / Cross-cloud canonical title match (handles Douban vs Maoyan ID mismatch & Quark+115 overlap!)
                var canonKeys = ExtractCanonicalMetaKeys(it);
                MediaItem canonTarget = null;
                foreach (var ck in canonKeys)
                {
                    List<MediaItem> bucket;
                    if (!byCanonicalTitle.TryGetValue(ck, out bucket)) continue;
                    foreach (var cand in bucket)
                    {
                        if (cand.Kind != it.Kind) continue;
                        if (!AreYearsCompatibleForMerge(cand, it)) continue;
                        if (it.Kind == "tv" && HasSeasonOverlap(cand, it) && !HasDifferentCloudProvider(cand, it))
                        {
                            // Same cloud & overlapping seasons: still merge if exact same meta title (e.g. duplicate copies across folders)
                            string mtA = cand.Meta != null ? MediaParser.NormalizeKey(MetadataService.StripSeasonSuffix(cand.Meta.Title)) : "";
                            string mtB = it.Meta != null ? MediaParser.NormalizeKey(MetadataService.StripSeasonSuffix(it.Meta.Title)) : "";
                            if (mtA.Length < 2 || mtA != mtB) continue;
                        }
                        canonTarget = cand;
                        break;
                    }
                    if (canonTarget != null) break;
                }

                if (canonTarget != null)
                {
                    MergeIntoTarget(canonTarget, it);
                    if (!string.IsNullOrEmpty(mk) && !byMetaId.ContainsKey(mk)) byMetaId[mk] = canonTarget;
                    continue;
                }

                if (!string.IsNullOrEmpty(mk)) byMetaId[mk] = it;
                foreach (var ck in canonKeys)
                {
                    List<MediaItem> bucket;
                    if (!byCanonicalTitle.TryGetValue(ck, out bucket))
                    {
                        bucket = new List<MediaItem>();
                        byCanonicalTitle[ck] = bucket;
                    }
                    bucket.Add(it);
                }
                outList.Add(it);
            }
            return outList;
        }

        private static bool AreYearsCompatibleForMerge(MediaItem a, MediaItem b)
        {
            int? ya = a.Year ?? (a.Meta != null ? a.Meta.Year : null);
            int? yb = b.Year ?? (b.Meta != null ? b.Meta.Year : null);
            if (!ya.HasValue || !yb.HasValue) return true;
            int maxDiff = a.Kind == "tv" ? 8 : 1;
            return Math.Abs(ya.Value - yb.Value) <= maxDiff;
        }

        private static bool HasDifferentCloudProvider(MediaItem a, MediaItem b)
        {
            var provs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectProviders(a, provs);
            CollectProviders(b, provs);
            return provs.Count >= 2;
        }

        private static string NormalizeProvider(string p)
        {
            if (string.IsNullOrEmpty(p)) return "quark";
            return p.Trim().ToLowerInvariant();
        }

        private static void CollectProviders(MediaItem item, HashSet<string> set)
        {
            if (item == null) return;
            bool any = false;
            if (item.Files != null)
            {
                foreach (var f in item.Files)
                {
                    if (f == null) continue;
                    any = true;
                    set.Add(NormalizeProvider(f.Provider));
                }
            }
            if (!any) set.Add(NormalizeProvider(item.Provider));
        }

        public static string BuildDuplicateConflictKey(MediaItem item)
        {
            if (item == null) return "";
            string kind = string.Equals(item.Kind, "tv", StringComparison.OrdinalIgnoreCase) ? "tv" : "movie";
            string rawTitle = item.Title;
            if (string.IsNullOrWhiteSpace(rawTitle) && item.Meta != null) rawTitle = item.Meta.Title;
            if (string.IsNullOrWhiteSpace(rawTitle)) rawTitle = item.RawTitle;
            string norm = MediaParser.NormalizeKey(MetadataService.StripSeasonSuffix(rawTitle ?? ""));
            int? year = item.Year;
            if (!year.HasValue && item.Meta != null) year = item.Meta.Year;
            return kind + "|" + norm + "|" + (year.HasValue ? year.Value.ToString() : "");
        }

        public static bool HasOverlappingCrossCloudDuplicate(MediaItem item)
        {
            if (item == null) return false;
            var provs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectProviders(item, provs);
            if (provs.Count < 2) return false;
            if (!string.Equals(item.Kind, "tv", StringComparison.OrdinalIgnoreCase)) return true;
            if (item.Files == null || item.Files.Count == 0) return false;

            var slotProviders = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in item.Files)
            {
                if (f == null) continue;
                string prov = NormalizeProvider(f.Provider);
                string slot;
                if (f.Episode.HasValue) slot = "e:" + (f.Season ?? 1) + ":" + f.Episode.Value;
                else slot = "s:" + (f.Season ?? 1) + ":*";
                HashSet<string> bucket;
                if (!slotProviders.TryGetValue(slot, out bucket))
                {
                    bucket = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    slotProviders[slot] = bucket;
                }
                bucket.Add(prov);
            }
            foreach (var kv in slotProviders)
            {
                if (kv.Value.Count >= 2) return true;
            }
            return false;
        }

        private static int ResolutionRank(string res)
        {
            switch ((res ?? "").ToLowerInvariant())
            {
                case "raw":
                case "original":
                case "4k": return 5;
                case "2k": return 4;
                case "super": return 3;
                case "high": return 2;
                case "normal": return 1;
                case "low": return 0;
                default: return 0;
            }
        }

        public static List<DuplicateConflict> DetectCrossCloudConflicts(List<MediaItem> items, Dictionary<string, string> savedChoices)
        {
            var conflicts = new List<DuplicateConflict>();
            if (items == null) return conflicts;
            foreach (var item in items)
            {
                if (item == null) continue;
                if (!HasOverlappingCrossCloudDuplicate(item)) continue;

                var options = new Dictionary<string, DuplicateProviderOption>(StringComparer.OrdinalIgnoreCase);
                if (item.Files != null)
                {
                    foreach (var f in item.Files)
                    {
                        if (f == null) continue;
                        string prov = NormalizeProvider(f.Provider);
                        DuplicateProviderOption opt;
                        if (!options.TryGetValue(prov, out opt))
                        {
                            opt = new DuplicateProviderOption { Provider = prov };
                            options[prov] = opt;
                        }
                        opt.FileCount++;
                        opt.TotalSize += f.Size;
                        string res = f.Quality != null ? (f.Quality.Resolution ?? "") : "";
                        if (ResolutionRank(res) > ResolutionRank(opt.BestResolution)) opt.BestResolution = res;
                        if (string.IsNullOrEmpty(opt.SampleFileName)) opt.SampleFileName = f.Name ?? "";
                    }
                }
                if (options.Count < 2) continue;

                string key = BuildDuplicateConflictKey(item);
                var conflict = new DuplicateConflict
                {
                    ConflictKey = key,
                    ItemId = item.Id ?? "",
                    Title = item.DisplayTitle ?? "",
                    Kind = string.Equals(item.Kind, "tv", StringComparison.OrdinalIgnoreCase) ? "tv" : "movie",
                    Year = item.Year ?? (item.Meta != null ? item.Meta.Year : null),
                    Cover = item.Cover ?? "",
                    CoverRemote = item.CoverRemote ?? "",
                    Options = new List<DuplicateProviderOption>(options.Values)
                };

                DuplicateProviderOption best = null;
                foreach (var opt in conflict.Options)
                {
                    if (best == null) { best = opt; continue; }
                    int ra = ResolutionRank(opt.BestResolution), rb = ResolutionRank(best.BestResolution);
                    if (ra > rb || (ra == rb && opt.TotalSize > best.TotalSize)) best = opt;
                }
                conflict.DefaultProvider = best != null ? best.Provider : "";

                string saved = "";
                if (savedChoices != null && !string.IsNullOrEmpty(key))
                {
                    if (!savedChoices.TryGetValue(key, out saved))
                    {
                        foreach (var kv in savedChoices)
                        {
                            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { saved = kv.Value; break; }
                        }
                    }
                }
                if (!string.IsNullOrEmpty(saved))
                {
                    string s = NormalizeProvider(saved);
                    if (options.ContainsKey(s)) conflict.DefaultProvider = s;
                }
                conflicts.Add(conflict);
            }
            return conflicts;
        }

        public static int ApplyDuplicatePlatformChoices(List<MediaItem> items, Dictionary<string, string> choices)
        {
            if (items == null || choices == null || choices.Count == 0) return 0;
            int changed = 0;
            foreach (var item in items)
            {
                if (item == null || item.Files == null || item.Files.Count == 0) continue;
                string key = BuildDuplicateConflictKey(item);
                string chosen = "";
                if (!string.IsNullOrEmpty(key))
                {
                    if (!choices.TryGetValue(key, out chosen))
                    {
                        foreach (var kv in choices)
                        {
                            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { chosen = kv.Value; break; }
                        }
                    }
                }
                if (string.IsNullOrEmpty(chosen)) continue;
                string prov = NormalizeProvider(chosen);
                if (prov != "quark" && prov != "115" && prov != "baidu") continue;

                bool hasChosen = false;
                foreach (var f in item.Files)
                {
                    if (f != null && NormalizeProvider(f.Provider) == prov) { hasChosen = true; break; }
                }
                if (!hasChosen) continue;

                bool isTv = string.Equals(item.Kind, "tv", StringComparison.OrdinalIgnoreCase);
                HashSet<string> provSlots = null;
                bool provHasUnnumbered = false;
                if (isTv)
                {
                    provSlots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var pf in item.Files)
                    {
                        if (pf == null) continue;
                        if (NormalizeProvider(pf.Provider) != prov) continue;
                        if (pf.Episode.HasValue) provSlots.Add((pf.Season ?? 1) + ":" + pf.Episode.Value);
                        else provHasUnnumbered = true;
                    }
                }
                int removedFiles = item.Files.RemoveAll(delegate(MediaFile f)
                {
                    if (f == null) return false;
                    if (NormalizeProvider(f.Provider) == prov) return false;
                    if (!isTv) return true;
                    if (f.Episode.HasValue) return provSlots.Contains((f.Season ?? 1) + ":" + f.Episode.Value);
                    return provHasUnnumbered;
                });
                bool subsChanged = false;
                if (item.Subtitles != null && item.Subtitles.Count > 0)
                {
                    var liveProvs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var lf in item.Files) if (lf != null) liveProvs.Add(NormalizeProvider(lf.Provider));
                    int removedSubs = item.Subtitles.RemoveAll(delegate(SubtitleTrack s)
                    {
                        return s == null || !liveProvs.Contains(NormalizeProvider(s.Provider));
                    });
                    subsChanged = removedSubs > 0;
                }
                if (removedFiles > 0 || subsChanged)
                {
                    if (item.Files.Count > 0)
                    {
                        MediaFile chosenFile = item.Files.Find(delegate(MediaFile f)
                        {
                            return f != null && NormalizeProvider(f.Provider) == prov;
                        });
                        if (chosenFile == null) chosenFile = item.Files[0];
                        item.DefaultFid = chosenFile.Fid;
                        item.Provider = NormalizeProvider(chosenFile.Provider);
                    }
                    if (item.Subtitles != null && item.Subtitles.Count == 0)
                    {
                        item.DefaultSubtitle = "";
                    }
                    else if (item.Subtitles != null && item.Subtitles.Count > 0 &&
                        !string.IsNullOrEmpty(item.DefaultSubtitle) &&
                        !item.Subtitles.Exists(delegate(SubtitleTrack s) { return s != null && s.Fid == item.DefaultSubtitle; }))
                    {
                        item.DefaultSubtitle = item.Subtitles[0].Fid;
                    }
                    changed++;
                }
            }
            return changed;
        }

        private static HashSet<string> ExtractComparableTitleKeys(MediaItem item)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, int> add = delegate(string raw, int minLen)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                string k = MediaParser.NormalizeKey(MetadataService.StripSeasonSuffix(raw));
                if (k.Length >= minLen) keys.Add(k);
            };
            add(item.Title, 2);
            add(item.RawTitle, 2);
            add(item.AltTitle, 3);
            if (item.Meta != null)
            {
                add(item.Meta.Title, 2);
                add(item.Meta.OriginalTitle, 4);
            }
            return keys;
        }

        private static List<string> ExtractCanonicalMetaKeys(MediaItem item)
        {
            var keys = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, int> add = delegate(string raw, int minLen)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                string k = MediaParser.NormalizeKey(MetadataService.StripSeasonSuffix(raw));
                if (k.Length >= minLen)
                {
                    string typed = item.Kind + ":" + k;
                    if (seen.Add(typed)) keys.Add(typed);
                }
            };
            if (item.Meta != null)
            {
                add(item.Meta.Title, 2);
                add(item.Meta.OriginalTitle, 4);
            }
            add(item.Title, 2);
            add(item.AltTitle, 4);
            return keys;
        }

        private static bool HasSeasonOverlap(MediaItem a, MediaItem b)
        {
            var sa = new HashSet<int>();
            foreach (var f in a.Files) if (f.Season.HasValue) sa.Add(f.Season.Value);
            foreach (var f in b.Files) if (f.Season.HasValue && sa.Contains(f.Season.Value)) return true;
            return false;
        }

        private static void MergeIntoTarget(MediaItem target, MediaItem src)
        {
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in target.Files)
                seenFiles.Add((string.IsNullOrEmpty(f.Provider) ? "quark" : f.Provider) + ":" + f.Fid);
            foreach (var f in src.Files)
            {
                string fk = (string.IsNullOrEmpty(f.Provider) ? "quark" : f.Provider) + ":" + f.Fid;
                if (seenFiles.Add(fk)) target.Files.Add(f);
            }

            if (src.Meta != null && (target.Meta == null ||
                (src.Meta.Source == "douban" && target.Meta.Source != "douban") ||
                (src.Meta.DetailLoaded && !target.Meta.DetailLoaded)))
            {
                target.Meta = src.Meta;
                if (!string.IsNullOrEmpty(src.Cover)) target.Cover = src.Cover;
                if (!string.IsNullOrEmpty(src.CoverRemote)) target.CoverRemote = src.CoverRemote;
            }
            if (string.IsNullOrEmpty(target.AltTitle) && !string.IsNullOrEmpty(src.AltTitle))
                target.AltTitle = src.AltTitle;

            if (target.Kind == "tv")
            {
                target.Files = MediaParser.DeduplicateTvEpisodes(target.Files);
                target.Files.Sort(delegate(MediaFile a, MediaFile b)
                {
                    int sa = a.Season ?? 1, sb = b.Season ?? 1;
                    if (sa != sb) return sa.CompareTo(sb);
                    int ea = a.Episode ?? 0, eb = b.Episode ?? 0;
                    if (ea != eb) return ea.CompareTo(eb);
                    int sc = MediaParser.ScoreTvEditionFile(b).CompareTo(MediaParser.ScoreTvEditionFile(a));
                    if (sc != 0) return sc;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });

                var seasons = new HashSet<int>();
                foreach (var f in target.Files) if (f.Season.HasValue) seasons.Add(f.Season.Value);
                if (!target.ManualLocked && seasons.Count >= 2 && target.Meta != null && !string.IsNullOrWhiteSpace(target.Meta.Title))
                {
                    string stripped = MetadataService.StripSeasonSuffix(target.Meta.Title);
                    if (!string.IsNullOrWhiteSpace(stripped)) target.Title = stripped;
                }
                else if (!target.ManualLocked && !MediaParser.HasCjk(target.Title) && MediaParser.HasCjk(src.Title))
                {
                    target.Title = src.Title;
                }
                if (src.Year.HasValue && (!target.Year.HasValue || src.Year.Value < target.Year.Value))
                    target.Year = src.Year;
            }
            else
            {
                target.Files.Sort(delegate(MediaFile a, MediaFile b)
                {
                    int sc = MediaParser.ScoreTvEditionFile(b).CompareTo(MediaParser.ScoreTvEditionFile(a));
                    if (sc != 0) return sc;
                    return b.Size.CompareTo(a.Size);
                });
                if (!target.ManualLocked && !MediaParser.HasCjk(target.Title) && MediaParser.HasCjk(src.Title))
                    target.Title = src.Title;
                if (!target.Year.HasValue && src.Year.HasValue)
                    target.Year = src.Year;
            }

            if (src.ManualLocked)
            {
                target.ManualLocked = true;
                if (!string.IsNullOrWhiteSpace(src.Title)) target.Title = src.Title;
            }

            if (target.Files.Count > 0)
            {
                target.DefaultFid = target.Files[0].Fid;
                target.Provider = string.IsNullOrEmpty(target.Files[0].Provider) ? "quark" : target.Files[0].Provider;
            }

            var seenSubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var liveProvs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (target.Files != null && target.Files.Count > 0)
            {
                foreach (var tf in target.Files) if (tf != null) liveProvs.Add(NormalizeProvider(tf.Provider));
            }
            if (target.Subtitles != null && liveProvs.Count > 0)
            {
                target.Subtitles.RemoveAll(delegate(SubtitleTrack s)
                {
                    return s == null || !liveProvs.Contains(NormalizeProvider(s.Provider));
                });
            }
            foreach (var s in target.Subtitles)
                seenSubs.Add(NormalizeProvider(s.Provider) + ":" + s.Fid);
            foreach (var s in src.Subtitles)
            {
                if (s == null) continue;
                if (liveProvs.Count > 0 && !liveProvs.Contains(NormalizeProvider(s.Provider))) continue;
                string sk = NormalizeProvider(s.Provider) + ":" + s.Fid;
                if (seenSubs.Add(sk)) target.Subtitles.Add(s);
            }
            if (target.Subtitles.Count > 0 &&
                (string.IsNullOrEmpty(target.DefaultSubtitle) ||
                 !target.Subtitles.Exists(delegate(SubtitleTrack s) { return s != null && s.Fid == target.DefaultSubtitle; })))
                target.DefaultSubtitle = target.Subtitles[0].Fid;
        }

        private async Task WalkDirAsync(
            string provider,
            string fid,
            string prefix,
            HashSet<string> visited,
            List<QuarkFileEntry> videos,
            List<QuarkFileEntry> subs,
            CancellationToken ct)
        {
            if (!visited.Add(provider + ":" + fid)) return;
            ct.ThrowIfCancellationRequested();

            List<QuarkFileEntry> entries;
            try
            {
                if (provider == "115")
                    entries = await _net115.ListDirAsync(fid, ct).ConfigureAwait(false);
                else if (provider == "baidu")
                    entries = await _baidu.ListDirAsync(fid, ct).ConfigureAwait(false);
                else
                    entries = await _quark.ListDirAsync(fid, ct).ConfigureAwait(false);
            }
            catch (QuarkAuthException)
            {
                throw;
            }
            catch (Netdisk115AuthException)
            {
                throw;
            }
            catch (BaiduAuthException)
            {
                throw;
            }
            catch
            {
                return;
            }

            foreach (var e in entries)
            {
                ct.ThrowIfCancellationRequested();
                e.Provider = provider;
                e.Path = prefix + "/" + e.Name;
                if (e.IsDir)
                {
                    if (string.Equals(e.Name, QuarkClient.SYNC_FOLDER_NAME, StringComparison.OrdinalIgnoreCase))
                        continue;
                    string provLabel = provider == "115" ? "115" : (provider == "baidu" ? "百度" : "夸克");
                    State.Message = "正在扫描 (" + provLabel + ")：" + e.Name;
                    Emit();
                    await WalkDirAsync(provider, e.Fid, e.Path, visited, videos, subs, ct).ConfigureAwait(false);
                }
                else if (MediaParser.IsVideoOrDisc(e.Name))
                {
                    videos.Add(e);
                    State.FilesFound = videos.Count;
                    if (videos.Count % 5 == 0) Emit();
                }
                else if (MediaParser.IsSubtitle(e.Name))
                {
                    subs.Add(e);
                }
            }
        }

        private List<MediaItem> FindMissing(List<MediaItem> items)
        {
            return items.FindAll(x => !x.ManualLocked &&
                (x.Meta == null || !MetadataService.IsMetaConsistentWithLocal(x, x.Meta) ||
                 string.IsNullOrEmpty(_store.ResolveCoverLocalPath(x))));
        }

        private bool DeduplicateLibrary()
        {
            lock (_store.LibraryLock)
            {
                var deduped = MergeDuplicateItemsByMeta(_store.Library);
                if (deduped.Count == _store.Library.Count) return false;
                _store.Library.Clear();
                _store.Library.AddRange(deduped);
                return true;
            }
        }

        private void SaveAndNotify()
        {
            _store.SaveLibrary();
            var updated = LibraryUpdated;
            if (updated != null) updated();
        }

        private async Task RunPhaseAsync(List<MediaItem> items, int concurrency, bool coverOnly,
            Action<MediaItem, bool> completed, CancellationToken ct)
        {
            using (var slots = new SemaphoreSlim(concurrency))
            {
                Func<MediaItem, Task> process = async item =>
                {
                    await slots.WaitAsync(ct).ConfigureAwait(false);
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        bool ok = false;
                        try
                        {
                            if (!item.ManualLocked)
                            {
                                if (coverOnly)
                                    ok = await _meta.EnsureCoverDownloadedAsync(item, ct).ConfigureAwait(false);
                                else
                                {
                                    // Leave queued entries intact if the scan is cancelled.
                                    if (item.Meta != null && !MetadataService.IsMetaConsistentWithLocal(item, item.Meta))
                                    {
                                        lock (_meta.LibraryWriteLock)
                                        {
                                            if (!item.ManualLocked)
                                            {
                                                if (!string.IsNullOrWhiteSpace(item.RawTitle)) item.Title = item.RawTitle;
                                                item.Meta = null;
                                                item.Cover = "";
                                                item.CoverRemote = "";
                                            }
                                        }
                                    }
                                    ok = await _meta.MatchAndApplyAsync(item, ct, fastBatchMode: true).ConfigureAwait(false);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            ct.ThrowIfCancellationRequested();
                            _store.Log("Metadata error: " + ex.Message);
                        }
                        completed(item, ok);
                    }
                    finally { slots.Release(); }
                };
                await Task.WhenAll(items.ConvertAll(item => process(item))).ConfigureAwait(false);
            }
        }

        private async Task<int> ProcessMetadataAsync(List<MediaItem> missing, CancellationToken ct)
        {
            State.Phase = "metadata";
            State.MetadataTotal = missing.Count;
            State.MetadataDone = 0;
            State.Message = "正在智能校验与补全海报…";
            Emit();

            int matched = 0, pending = 0;
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            bool finished = false;
            var sync = _meta.LibraryWriteLock;
            Action flush = delegate
            {
                SaveAndNotify();
                pending = 0;
                elapsed.Restart();
            };
            _meta.BeginSessionMemo();
            Timer timer = null;
            timer = new Timer(delegate
            {
                lock (sync)
                {
                    if (finished || pending == 0) return;
                    long remaining = 800 - elapsed.ElapsedMilliseconds;
                    if (remaining > 0)
                    {
                        timer.Change((int)remaining, Timeout.Infinite);
                        return;
                    }
                    try { flush(); }
                    catch (Exception ex) { _store.Log("Metadata save error: " + ex.Message); }
                }
            }, null, Timeout.Infinite, Timeout.Infinite);
            using (timer)
            {
                try
                {
                    var covers = new List<MediaItem>();
                    var searches = new List<MediaItem>();
                    foreach (var item in missing)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (MetadataService.RemotePoster(item).Length > 0 &&
                            MetadataService.IsMetaConsistentWithLocal(item, item.Meta)) covers.Add(item);
                        else searches.Add(item);
                    }

                    bool tmdb = _store.Config.PreferTmdbScraper && !string.IsNullOrWhiteSpace(_store.Config.TmdbApiKey);
                    string phase = "正在补全本地海报";
                    Action<MediaItem, bool> completed = delegate(MediaItem item, bool ok)
                    {
                        lock (sync)
                        {
                            if (ok) matched++;
                            int done = ++State.MetadataDone;
                            State.Message = phase + " (" + done + "/" + missing.Count + ")：" + item.Title;
                            pending++;
                            try
                            {
                                long remaining = 800 - elapsed.ElapsedMilliseconds;
                                if (pending >= 4 || remaining <= 0) flush();
                                else if (pending == 1) timer.Change((int)remaining, Timeout.Infinite);
                            }
                            catch (Exception ex)
                            {
                                _store.Log("Metadata flush error: " + ex.Message);
                            }
                            Emit();
                        }
                    };

                    await RunPhaseAsync(covers, 8, true, completed, ct).ConfigureAwait(false);
                    phase = tmdb ? "TMDB 并发刮削" : "正在精准匹配海报";
                    await RunPhaseAsync(searches, tmdb ? 8 : 4, false, completed, ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    lock (sync) DeduplicateLibrary();
                    return matched;
                }
                finally
                {
                    lock (sync)
                    {
                        finished = true;
                        _meta.ClearSessionMemo();
                        try { SaveAndNotify(); }
                        catch (Exception ex) { _store.Log("Metadata final save error: " + ex.Message); }
                    }
                }
            }
        }

        public Task<Tuple<int, int>> EnrichMissingAsync(CancellationToken ct = default(CancellationToken))
        {
            return EnrichUnmatchedAsync(ct);
        }

        public async Task<Tuple<int, int>> EnrichUnmatchedAsync(CancellationToken ct = default(CancellationToken))
        {
            if (State.Running) return Tuple.Create(0, 0);
            List<MediaItem> missing;
            lock (_store.LibraryLock) { missing = FindMissing(_store.Library); }
            if (missing.Count == 0) return Tuple.Create(0, 0);

            State = new ScanProgressState { Running = true };
            int matched = 0;
            using (var source = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                _cts = source;
                try
                {
                    matched = await ProcessMetadataAsync(missing, source.Token).ConfigureAwait(false);
                    return Tuple.Create(matched, missing.Count);
                }
                finally
                {
                    _cts = null;
                    var sync = _meta.LibraryWriteLock;
                    lock (sync)
                    {
                        State.Running = false;
                        State.Phase = source.IsCancellationRequested ? "cancelled" : "done";
                        State.Message = source.IsCancellationRequested ? "已取消补全" :
                            matched > 0 ? ("已匹配 " + matched + " 张影视海报") : "海报检查完成";
                    }
                    Emit();
                }
            }
        }
    }
}
