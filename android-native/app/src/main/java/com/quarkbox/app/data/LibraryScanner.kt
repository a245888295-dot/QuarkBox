package com.quarkbox.app.data

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.selects.onTimeout
import kotlinx.coroutines.selects.select
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import java.util.concurrent.atomic.AtomicBoolean

class LibraryScanner(
    private val store: AppStore,
    private val quark: QuarkClient,
    private val netdisk115: Netdisk115Client,
    private val metadata: MetadataService,
    private val baidu: BaiduClient? = null
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var scanJob: Job? = null
    private val runningGuard = AtomicBoolean(false)
    @Volatile private var scanToken = 0L
    @Volatile private var baselineIds: Set<String> = emptySet()

    private val _state = MutableStateFlow(ScanProgressState())
    val stateFlow: StateFlow<ScanProgressState> = _state.asStateFlow()

    private val _pendingDuplicateConflicts = MutableStateFlow<List<DuplicateConflict>>(emptyList())
    val pendingDuplicateConflicts: StateFlow<List<DuplicateConflict>> = _pendingDuplicateConflicts.asStateFlow()

    fun dismissDuplicateConflicts() {
        _pendingDuplicateConflicts.value = emptyList()
    }

    val isRunning: Boolean get() = _state.value.running

    fun cancel() {
        runningGuard.set(false)
        scanJob?.cancel()
    }

    private fun reconcileUserEdits(list: MutableList<MediaItem>) {
        val latest = store.library
        val latestById = latest.associateBy { it.id }
        // User-deleted IDs that existed when this scan started must stay deleted.
        val deleted = baselineIds.filter { it !in latestById }.toSet()
        if (deleted.isNotEmpty()) {
            list.removeAll { it.id in deleted }
        }
        // Merge user edits (manual locks / in-place edits) that landed while scanning.
        for (i in list.indices) {
            val cur = list[i]
            val fresh = latestById[cur.id] ?: continue
            if (fresh == cur) continue
            list[i] = if (fresh.manualLocked) {
                cur.copy(
                    title = fresh.title.ifBlank { cur.title },
                    kind = fresh.kind.ifBlank { cur.kind },
                    category = fresh.category.ifBlank { cur.category },
                    year = fresh.year ?: cur.year,
                    coverLocal = fresh.coverLocal,
                    coverRemote = fresh.coverRemote,
                    meta = fresh.meta,
                    manualLocked = true,
                    updatedAt = fresh.updatedAt
                )
            } else {
                cur.copy(
                    title = fresh.title.ifBlank { cur.title },
                    category = fresh.category.ifBlank { cur.category },
                    year = fresh.year ?: cur.year,
                    coverLocal = fresh.coverLocal.ifBlank { cur.coverLocal },
                    coverRemote = fresh.coverRemote.ifBlank { cur.coverRemote },
                    meta = fresh.meta ?: cur.meta,
                    updatedAt = fresh.updatedAt
                )
            }
        }
    }

    fun startAppendScan(extraRoots: List<ScanRoot>) {
        if (runningGuard.get() || extraRoots.isEmpty()) return
        val existingRoots = store.config.scanRoots
        val mergedRoots = ArrayList<ScanRoot>(existingRoots)
        val seenRoots = existingRoots.map { "${it.provider.ifBlank { "quark" }}:${it.fid}" }.toHashSet()
        for (r in extraRoots) {
            val rk = "${r.provider.ifBlank { "quark" }}:${r.fid}"
            if (seenRoots.add(rk)) mergedRoots.add(r)
        }
        store.updateConfig { it.copy(scanRoots = mergedRoots) }
        startScan(roots = extraRoots, appendToLibrary = true)
    }

    fun startScan(
        roots: List<ScanRoot>? = null,
        forceRevalidateMeta: Boolean = false,
        appendToLibrary: Boolean = false
    ) {
        if (!runningGuard.compareAndSet(false, true)) return
        val token = ++scanToken
        _pendingDuplicateConflicts.value = emptyList()
        val useRoots = when {
            !roots.isNullOrEmpty() -> roots
            store.config.scanRoots.isNotEmpty() -> store.config.scanRoots
            else -> buildList {
                val hasQuark = store.config.cookies.contains("__puus=") || store.config.cookies.contains("__pus=")
                if (hasQuark) add(ScanRoot("0", "夸克全部文件", "/", "quark"))
                if (netdisk115.hasAuth()) add(ScanRoot("0", "115 全部文件", "/", "115"))
                if (baidu?.hasAuth() == true) add(ScanRoot("0", "百度全部文件", "/", "baidu"))
                if (isEmpty()) add(ScanRoot("0", "全部文件", "/", "quark"))
            }
        }

        scanJob = scope.launch {
            metadata.clearSessionMemo()
            baselineIds = store.library.map { it.id }.toSet()
            _state.value = ScanProgressState(
                running = true,
                phase = "scanning",
                message = "正在连接云端网盘…"
            )
            try {
                val videos = ArrayList<QuarkFileEntry>()
                val subs = ArrayList<QuarkFileEntry>()
                val visited = HashSet<String>()

                for (root in useRoots) {
                    val prov = root.provider.ifBlank { "quark" }
                    val prefix = if (root.path == "/") "" else root.path.trimEnd('/')
                    walkDir(prov, root.fid, prefix, visited, videos, subs)
                }

                _state.value = _state.value.copy(
                    phase = "parsing",
                    message = "正在进行影视意图识别与智能归类…"
                )

                val rootName = if (useRoots.size == 1) useRoots.first().name else "多个目录"
                val grouping = MediaParser.groupMedia(
                    videos = videos,
                    subs = subs,
                    rootName = rootName,
                    smartIntentFilter = store.config.smartIntentFilter
                )
                val grouped = mergeDuplicateItemsByMetadata(grouping.items)
                val noiseCount = grouping.filteredNoiseCount

                // Self-healing metadata preservation:
                //  1. ManualLocked items are ALWAYS preserved unconditionally (matching by Key OR any shared File.Fid)
                //     so user's local title / manual match is NEVER overwritten on re-sync!
                //  2. Non-locked cached metadata is reused only if it passes strict lexical consistency check.
                val oldByKey = store.library.associateBy { it.key.lowercase() }
                val oldLockedByFid = HashMap<String, MediaItem>()
                for (old in store.library) {
                    if (old.manualLocked) {
                        for (f in old.files) {
                            if (f.fid.isNotBlank()) oldLockedByFid[f.fid] = old
                        }
                    }
                }
                val newlyMerged = grouped.map { item ->
                    val prevLocked = oldByKey[item.key.lowercase()]?.takeIf { it.manualLocked }
                        ?: item.files.firstNotNullOfOrNull { oldLockedByFid[it.fid] }
                    if (prevLocked != null) {
                        item.copy(
                            title = prevLocked.title.ifBlank { item.title },
                            kind = prevLocked.kind.ifBlank { item.kind },
                            category = prevLocked.category.ifBlank { item.category },
                            year = prevLocked.year ?: item.year,
                            coverLocal = prevLocked.coverLocal,
                            coverRemote = prevLocked.coverRemote,
                            meta = prevLocked.meta,
                            manualLocked = true
                        )
                    } else {
                        val prev = if (forceRevalidateMeta) null else oldByKey[item.key.lowercase()]
                        val prevMeta = prev?.meta
                        if (prev != null && prevMeta != null && metadata.isMetaConsistentWithLocal(item, prevMeta)) {
                            val distinctSeasons = item.files.mapNotNull { it.season }.distinct().size
                            val cleanMetaTitle = if (item.isTv && distinctSeasons >= 2) {
                                Regex("""[\s·:：\-]*(?:第\s*(?:\d{1,2}|[一二三四五六七八九十]+)\s*季|Season\s*\d{1,2})$""", RegexOption.IGNORE_CASE)
                                    .replace(prevMeta.title.trim(), "").ifBlank { prevMeta.title }
                            } else prevMeta.title
                            item.copy(
                                title = cleanMetaTitle.ifBlank { item.title },
                                category = prev.category.ifBlank { item.category },
                                year = prevMeta.year ?: item.year,
                                coverLocal = prev.coverLocal,
                                coverRemote = prev.coverRemote,
                                meta = prevMeta
                            )
                        } else item
                    }
                }

                val merged: MutableList<MediaItem> = if (appendToLibrary && store.library.isNotEmpty()) {
                    val newFidPairs = grouped.flatMap { it.files }
                        .filter { it.fid.isNotBlank() }
                        .map { providerKeyOf(it.provider) to it.fid }
                        .toHashSet()
                    val newKeys = newlyMerged.map { it.key.lowercase() }.toHashSet()
                    val keptExisting = store.library.mapNotNull { old ->
                        val touchedByKey = old.key.lowercase() in newKeys
                        val touchedByFile = old.files.any { it.fid.isNotBlank() && (providerKeyOf(it.provider) to it.fid) in newFidPairs }
                        if (!touchedByKey && !touchedByFile) {
                            old
                        } else {
                            // Drop ONLY the rescanned (provider, fid) files; preserve other cloud providers' files.
                            val remainingFiles = old.files.filterNot { f ->
                                f.fid.isNotBlank() && (providerKeyOf(f.provider) to f.fid) in newFidPairs
                            }
                            if (remainingFiles.isEmpty()) {
                                null
                            } else {
                                val remainingProviders = remainingFiles.map { providerKeyOf(it.provider) }.toSet()
                                val remainingSubs = old.subtitles.filter {
                                    it.provider.isBlank() || providerKeyOf(it.provider) in remainingProviders
                                }
                                old.copy(
                                    files = remainingFiles,
                                    subtitles = remainingSubs,
                                    defaultFid = remainingFiles.firstOrNull { it.fid == old.defaultFid }?.fid
                                        ?: remainingFiles.firstOrNull()?.fid.orEmpty(),
                                    defaultSubtitle = if (remainingSubs.none { it.fid == old.defaultSubtitle }) {
                                        remainingSubs.firstOrNull()?.fid.orEmpty()
                                    } else old.defaultSubtitle
                                )
                            }
                        }
                    }
                    mergeDuplicateItemsByMetadata(keptExisting + newlyMerged).toMutableList()
                } else {
                    newlyMerged.toMutableList()
                }

                val afterChoices = applyDuplicatePlatformChoices(merged.toList())
                merged.clear()
                merged.addAll(afterChoices)
                store.setLibrary(merged.toList())
                store.updateConfig { it.copy(lastScanAt = System.currentTimeMillis()) }

                _state.value = _state.value.copy(
                    itemsTotal = merged.size,
                    filteredNoiseCount = noiseCount
                )

                if (store.config.autoMatch) {
                    val indices = merged.indices.filter { idx ->
                        val it = merged[idx]
                        !it.manualLocked && (it.meta == null || !store.hasLocalCover(it))
                    }
                    if (indices.isNotEmpty()) {
                        _state.value = _state.value.copy(
                            phase = "metadata",
                            metadataTotal = indices.size,
                            metadataDone = 0
                        )
                        enrichUnmatched(merged, indices)
                    }
                }

                // Post-metadata smart deduplication: merge same movie/TV saved across messy duplicate folders!
                val deduped = mergeDuplicateItemsByMetadata(merged).toMutableList()
                reconcileUserEdits(deduped)
                val finalItems = applyDuplicatePlatformChoices(deduped.toList())
                store.setLibrary(finalItems)
                _pendingDuplicateConflicts.value = detectCrossCloudConflicts(finalItems)

                val summary = if (noiseCount > 0) {
                    "已智能归类 ${deduped.size} 部影视（自动过滤 $noiseCount 个花絮/非影视/碎片文件）"
                } else {
                    "已智能归类 ${deduped.size} 部影视作品"
                }

                if (token == scanToken) {
                    runningGuard.set(false)
                    _state.value = ScanProgressState(
                        running = false,
                        phase = "done",
                        itemsTotal = deduped.size,
                        filesFound = videos.size,
                        filteredNoiseCount = noiseCount,
                        message = summary
                    )
                }
            } catch (_: CancellationException) {
                if (token == scanToken) {
                    runningGuard.set(false)
                    _state.value = ScanProgressState(
                        running = false,
                        phase = "cancelled",
                        message = "已取消扫描"
                    )
                }
            } catch (e: Exception) {
                if (token == scanToken) {
                    runningGuard.set(false)
                    _state.value = ScanProgressState(
                        running = false,
                        phase = "error",
                        error = e.message ?: "未知错误",
                        message = "扫描失败：${e.message ?: "请检查网络或重新登录"}"
                    )
                }
            } finally {
                metadata.clearSessionMemo()
                if (token == scanToken) runningGuard.set(false)
            }
        }
    }

    /**
     * Post-metadata unification:
     *  1. Absorbs unmatched Quark-masked sibling seasons (e.g. `是II相` S1 1986 -> matched `是，首相` S2 1987).
     *  2. Merges items sharing the exact same Douban/Maoyan ID OR multi-season TV items sharing the exact same
     *     base series title across disjoint seasons (e.g. `是，首相 第一季` + `是，首相 第二季`), upgrading to
     *     the richer Douban metadata and deduplicating multi-edition episode copies.
     */
    private fun mergeDuplicateItemsByMetadata(items: List<MediaItem>): List<MediaItem> {
        if (items.size <= 1) return items

        // Pass 0: Title / RawTitle / AltTitle + compatible-year unification (merges Quark + 115 even pre-metadata!)
        val titleWork = items.toMutableList()
        val titleAbsorbed = HashSet<Int>()
        for (i in titleWork.indices) {
            if (i in titleAbsorbed) continue
            val keysA = extractComparableTitleKeys(titleWork[i]).toMutableSet()
            if (keysA.isEmpty()) continue
            for (j in (i + 1) until titleWork.size) {
                if (j in titleAbsorbed) continue
                val a = titleWork[i]
                val b = titleWork[j]
                if (a.kind != b.kind) continue
                if (a.meta != null && b.meta != null &&
                    a.meta.source == "douban" && b.meta.source == "douban" &&
                    a.meta.doubanId.isNotBlank() && b.meta.doubanId.isNotBlank() &&
                    !a.meta.doubanId.equals(b.meta.doubanId, ignoreCase = true) &&
                    a.year != null && b.year != null && kotlin.math.abs(a.year - b.year) >= 3
                ) continue
                if (!areYearsCompatibleForMerge(a, b)) continue
                val keysB = extractComparableTitleKeys(b)
                if (keysA.none { it in keysB }) continue
                titleWork[i] = mergeItems(a, b)
                keysA.addAll(keysB)
                titleAbsorbed.add(j)
            }
        }
        val working = titleWork.filterIndexed { idx, _ -> idx !in titleAbsorbed }.toMutableList()
        val absorbed = HashSet<Int>()

        // Pass 1: Sibling obfuscated mask unification (never absorb manually locked items)
        for (i in working.indices) {
            val unmatched = working[i]
            if (unmatched.meta != null || unmatched.manualLocked) continue
            val raw = unmatched.rawTitle.ifBlank { unmatched.title }
            for (j in working.indices) {
                if (i == j || j in absorbed) continue
                val target = working[j]
                val tMeta = target.meta ?: continue
                if (target.kind != unmatched.kind || tMeta.title.isBlank()) continue
                if (!metadata.matchesWildcardMask(raw, tMeta.title)) continue
                if (unmatched.year != null && target.year != null && kotlin.math.abs(unmatched.year - target.year) > 6) continue
                if (unmatched.isTv && hasSeasonOverlap(target, unmatched) && !hasDifferentCloudProvider(target, unmatched)) continue
                working[j] = mergeItems(target, unmatched)
                absorbed.add(i)
                break
            }
        }

        // Pass 2: Merge by DoubanId OR canonical Meta.Title/OriginalTitle across Douban/Maoyan & Quark/115
        val byMetaKey = LinkedHashMap<String, Int>()
        val byCanonTitle = LinkedHashMap<String, MutableList<Int>>()
        val out = ArrayList<MediaItem>()

        for (i in working.indices) {
            if (i in absorbed) continue
            val it = working[i]
            val mid = it.meta?.doubanId.orEmpty()
            val mk = if (mid.isNotBlank()) "${it.kind}:$mid" else ""
            if (mk.isNotBlank()) {
                val existingIdx = byMetaKey[mk]
                if (existingIdx != null) {
                    out[existingIdx] = mergeItems(out[existingIdx], it)
                    continue
                }
            }

            val canonKeys = extractCanonicalMetaKeys(it)
            var canonTargetIdx: Int? = null
            for (ck in canonKeys) {
                val bucket = byCanonTitle[ck] ?: continue
                for (candIdx in bucket) {
                    val cand = out[candIdx]
                    if (cand.kind != it.kind) continue
                    if (!areYearsCompatibleForMerge(cand, it)) continue
                    if (it.isTv && hasSeasonOverlap(cand, it) && !hasDifferentCloudProvider(cand, it)) {
                        val mtA = cand.meta?.title?.let { MediaParser.normalizeKey(metadata.stripSeasonSuffix(it)) }.orEmpty()
                        val mtB = it.meta?.title?.let { MediaParser.normalizeKey(metadata.stripSeasonSuffix(it)) }.orEmpty()
                        if (mtA.length < 2 || mtA != mtB) continue
                    }
                    canonTargetIdx = candIdx
                    break
                }
                if (canonTargetIdx != null) break
            }

            if (canonTargetIdx != null) {
                out[canonTargetIdx] = mergeItems(out[canonTargetIdx], it)
                if (mk.isNotBlank() && mk !in byMetaKey) byMetaKey[mk] = canonTargetIdx
                continue
            }

            val newIdx = out.size
            if (mk.isNotBlank()) byMetaKey[mk] = newIdx
            for (ck in canonKeys) {
                byCanonTitle.getOrPut(ck) { ArrayList() }.add(newIdx)
            }
            out.add(it)
        }
        return out
    }

    private fun areYearsCompatibleForMerge(a: MediaItem, b: MediaItem): Boolean {
        val ya = a.year ?: a.meta?.year
        val yb = b.year ?: b.meta?.year
        if (ya == null || yb == null) return true
        val maxDiff = if (a.isTv) 8 else 1
        return kotlin.math.abs(ya - yb) <= maxDiff
    }

    private fun hasDifferentCloudProvider(a: MediaItem, b: MediaItem): Boolean =
        (a.hasQuark && (b.has115 || b.hasBaidu)) ||
            (a.has115 && (b.hasQuark || b.hasBaidu)) ||
            (a.hasBaidu && (b.hasQuark || b.has115))

    /* ==================== Cross-Cloud Duplicate Detection ==================== */

    private fun providerKeyOf(raw: String): String {
        val t = raw.trim().lowercase()
        return if (t.isBlank()) "quark" else t
    }

    private fun episodeSlotKey(file: MediaFile): String =
        if (file.episode != null) "${file.season ?: 1}:${file.episode}"
        else "u:${file.season ?: 1}"

    /**
     * Movies: duplicate conflict whenever >= 2 providers carry the title.
     * TV: only when >= 2 providers AND at least one episode slot (season ?: 1, episode) — or
     * an unnumbered slot — actually overlaps across providers. Complementary episodes split
     * across clouds must NOT trigger a duplicate prompt.
     */
    private fun hasOverlappingCrossCloudDuplicate(item: MediaItem): Boolean {
        if (!item.hasMultipleProviders) return false
        val providers = LinkedHashSet<String>()
        if (item.hasQuark) providers.add("quark")
        if (item.has115) providers.add("115")
        if (item.hasBaidu) providers.add("baidu")
        if (providers.size < 2) return false
        if (!item.isTv) return true
        val slotOwners = HashMap<String, String>()
        for (f in item.files) {
            val prov = providerKeyOf(f.provider)
            val slot = episodeSlotKey(f)
            val prev = slotOwners[slot]
            if (prev != null && prev != prov) return true
            if (prev == null) slotOwners[slot] = prov
        }
        return false
    }

    fun detectCrossCloudConflicts(items: List<MediaItem>): List<DuplicateConflict> {
        val out = ArrayList<DuplicateConflict>()
        for (item in items) {
            if (!hasOverlappingCrossCloudDuplicate(item)) continue
            val providers = LinkedHashSet<String>()
            if (item.hasQuark) providers.add("quark")
            if (item.has115) providers.add("115")
            if (item.hasBaidu) providers.add("baidu")
            if (providers.size < 2) continue
            val options = providers.map { prov ->
                val pFiles = item.files.filter { fileMatchesProvider(it.provider, prov) }
                val bestRes = pFiles.maxByOrNull { resolutionRank(it.quality.resolution) }?.quality?.resolution.orEmpty()
                DuplicateProviderOption(
                    provider = prov,
                    fileCount = pFiles.size,
                    bestResolution = bestRes,
                    totalSize = pFiles.sumOf { it.size },
                    sampleFileName = pFiles.firstOrNull()?.name.orEmpty()
                )
            }
            val defaultProv = item.files.firstOrNull()?.provider?.ifBlank { "quark" }?.lowercase() ?: "quark"
            out.add(
                DuplicateConflict(
                    conflictKey = conflictKeyFor(item),
                    itemId = item.id,
                    title = item.title,
                    kind = item.kind,
                    year = item.year ?: item.meta?.year,
                    cover = item.coverLocal,
                    coverRemote = item.coverRemote,
                    defaultProvider = defaultProv,
                    options = options
                )
            )
        }
        return out
    }

    private fun conflictKeyFor(item: MediaItem): String =
        "conflict:" + AppStore.sha1Short(
            "${item.key.lowercase()}|${item.kind}|${item.year ?: item.meta?.year ?: 0}",
            16
        )

    private fun fileMatchesProvider(provider: String, target: String): Boolean = when (target) {
        "115" -> provider.equals("115", ignoreCase = true)
        "baidu" -> provider.equals("baidu", ignoreCase = true)
        "quark" -> provider.isBlank() || provider.equals("quark", ignoreCase = true)
        else -> true
    }

    private fun resolutionRank(res: String): Int = when (res.lowercase()) {
        "4k" -> 5
        "2k" -> 4
        "super" -> 3
        "high" -> 2
        "normal" -> 1
        "low" -> 0
        else -> 0
    }

    /**
     * Keeps the chosen provider's files; for TV items also keeps complementary episodes from
     * other providers, dropping only files whose episode slot already exists on the chosen cloud.
     */
    private fun filterFilesForChosenProvider(item: MediaItem, chosen: String): List<MediaFile> {
        val chosenFiles = item.files.filter { fileMatchesProvider(it.provider, chosen) }
        if (chosenFiles.isEmpty()) return item.files
        if (!item.isTv) return chosenFiles
        val chosenSlots = chosenFiles.map { episodeSlotKey(it) }.toHashSet()
        val kept = item.files.filter { f ->
            fileMatchesProvider(f.provider, chosen) || episodeSlotKey(f) !in chosenSlots
        }
        return kept.ifEmpty { chosenFiles }
    }

    private fun retargetItemFiles(item: MediaItem, newFiles: List<MediaFile>, chosen: String): MediaItem {
        val defaultFile = newFiles.firstOrNull { fileMatchesProvider(it.provider, chosen) }
            ?: newFiles.firstOrNull()
        val remainingProviders = newFiles.map { providerKeyOf(it.provider) }.toSet()
        val newSubs = item.subtitles.filter {
            it.provider.isBlank() || providerKeyOf(it.provider) in remainingProviders
        }
        val newDefaultSub = if (newSubs.none { it.fid == item.defaultSubtitle }) {
            newSubs.firstOrNull()?.fid.orEmpty()
        } else {
            item.defaultSubtitle
        }
        return item.copy(
            files = newFiles,
            subtitles = newSubs,
            defaultSubtitle = newDefaultSub,
            defaultFid = defaultFile?.fid ?: item.defaultFid,
            provider = defaultFile?.provider?.ifBlank { chosen } ?: chosen
        )
    }

    fun applyDuplicatePlatformChoices(items: List<MediaItem>): List<MediaItem> {
        val choices = store.config.duplicatePlatformChoices
        if (choices.isEmpty()) return items
        return items.mapNotNull { item ->
            if (!item.hasMultipleProviders) return@mapNotNull item
            val chosen = choices[conflictKeyFor(item)]?.trim()?.lowercase()
            if (chosen.isNullOrBlank() || chosen == "all") return@mapNotNull item
            val filteredFiles = filterFilesForChosenProvider(item, chosen)
            if (filteredFiles.isEmpty()) return@mapNotNull item
            retargetItemFiles(item, filteredFiles, chosen)
        }
    }

    fun resolveDuplicateConflicts(choices: Map<String, String>, remember: Boolean) {
        val cleaned = choices.mapValues { it.value.trim().lowercase() }
        if (remember) {
            store.updateDuplicatePlatformChoices(
                store.config.duplicatePlatformChoices + cleaned,
                persistMemory = true
            )
        }
        val current = store.library
        val filtered = current.mapNotNull { item ->
            val ck = conflictKeyFor(item)
            val chosen = cleaned[ck]?.ifBlank { null } ?: return@mapNotNull item
            if (chosen == "all") return@mapNotNull item
            val filteredFiles = filterFilesForChosenProvider(item, chosen)
            if (filteredFiles.isEmpty()) return@mapNotNull item
            retargetItemFiles(item, filteredFiles, chosen)
        }
        store.setLibrary(filtered)
        _pendingDuplicateConflicts.value = _pendingDuplicateConflicts.value.filterNot { it.conflictKey in cleaned.keys }
    }

    private fun extractComparableTitleKeys(item: MediaItem): Set<String> {
        val keys = HashSet<String>()
        fun add(raw: String?, minLen: Int) {
            if (raw.isNullOrBlank()) return
            val k = MediaParser.normalizeKey(metadata.stripSeasonSuffix(raw))
            if (k.length >= minLen) keys.add(k)
        }
        add(item.title, 2)
        add(item.rawTitle, 2)
        add(item.altTitle, 3)
        add(item.meta?.title, 2)
        add(item.meta?.originalTitle, 4)
        return keys
    }

    private fun extractCanonicalMetaKeys(item: MediaItem): List<String> {
        val keys = ArrayList<String>()
        val seen = HashSet<String>()
        fun add(raw: String?, minLen: Int) {
            if (raw.isNullOrBlank()) return
            val k = MediaParser.normalizeKey(metadata.stripSeasonSuffix(raw))
            if (k.length >= minLen) {
                val typed = "${item.kind}:$k"
                if (seen.add(typed)) keys.add(typed)
            }
        }
        add(item.meta?.title, 2)
        add(item.meta?.originalTitle, 4)
        add(item.title, 2)
        add(item.altTitle, 4)
        return keys
    }

    private fun hasSeasonOverlap(a: MediaItem, b: MediaItem): Boolean {
        val sa = a.files.mapNotNull { it.season }.toHashSet()
        return b.files.any { it.season != null && it.season in sa }
    }

    private fun mergeItems(target: MediaItem, src: MediaItem): MediaItem {
        val preferSrcMeta = !target.manualLocked && src.meta != null && (
            target.meta == null ||
                (src.meta.source == "douban" && target.meta.source != "douban") ||
                (src.meta.detailLoaded && !target.meta.detailLoaded)
            )
        val bestMeta = if (preferSrcMeta) src.meta else target.meta
        val bestCoverLocal = if (preferSrcMeta && src.coverLocal.isNotBlank()) src.coverLocal else target.coverLocal
        val bestCoverRemote = if (preferSrcMeta && src.coverRemote.isNotBlank()) src.coverRemote else target.coverRemote

        val combinedFiles = (target.files + src.files)
            .distinctBy { "${it.provider.ifBlank { "quark" }.lowercase()}:${it.fid}" }
            .let { list ->
                if (target.isTv) {
                    MediaParser.deduplicateTvEpisodes(list)
                        .sortedWith(
                            compareBy<MediaFile>({ it.season ?: 1 }, { it.episode ?: 0 }, { -MediaParser.scoreTvEditionFile(it) }, { it.name.lowercase() })
                        )
                } else {
                    list.sortedWith(compareByDescending<MediaFile> { MediaParser.scoreTvEditionFile(it) }.thenByDescending { it.size })
                }
            }
        val combinedSubs = (target.subtitles + src.subtitles)
            .distinctBy { "${it.provider.ifBlank { "quark" }.lowercase()}:${it.fid}" }
        val distinctSeasons = combinedFiles.mapNotNull { it.season }.distinct().size
        val mergedTitle = when {
            target.manualLocked -> target.title
            src.manualLocked && src.title.isNotBlank() -> src.title
            target.isTv && distinctSeasons >= 2 && bestMeta != null && bestMeta.title.isNotBlank() ->
                metadata.stripSeasonSuffix(bestMeta.title).ifBlank { target.title }
            preferSrcMeta && bestMeta != null && bestMeta.title.isNotBlank() -> bestMeta.title
            !MediaParser.hasCjk(target.title) && MediaParser.hasCjk(src.title) -> src.title
            else -> target.title
        }
        val mergedYear = if (target.isTv) {
            listOfNotNull(target.year, src.year).minOrNull() ?: target.year
        } else {
            bestMeta?.year ?: target.year ?: src.year
        }
        val bestFirst = combinedFiles.firstOrNull()
        return target.copy(
            title = mergedTitle,
            altTitle = target.altTitle.ifBlank { src.altTitle },
            year = mergedYear,
            provider = bestFirst?.provider?.ifBlank { target.provider } ?: target.provider,
            meta = bestMeta,
            coverLocal = bestCoverLocal,
            coverRemote = bestCoverRemote,
            files = combinedFiles,
            defaultFid = bestFirst?.fid ?: target.defaultFid,
            subtitles = combinedSubs,
            defaultSubtitle = combinedSubs.firstOrNull()?.fid ?: target.defaultSubtitle,
            manualLocked = target.manualLocked || src.manualLocked
        )
    }

    private data class PosterResult(val index: Int, val item: MediaItem, val matched: Boolean)

    @OptIn(ExperimentalCoroutinesApi::class)
    private suspend fun enrichUnmatched(merged: MutableList<MediaItem>, indices: List<Int>): Int {
        val useTmdb = store.config.preferTmdbScraper && store.config.tmdbApiKey.isNotBlank()
        val coverSlots = Semaphore(8)
        val searchSlots = if (useTmdb) Semaphore(8) else Semaphore(4)
        val (covers, searches) = indices.partition { metadata.canDownloadCoverOnly(merged[it]) }
        val results = Channel<PosterResult>(Channel.BUFFERED)
        var matched = 0
        var pending = 0
        var lastSave = System.nanoTime()

        fun flush() {
            store.setLibrary(merged.toList())
            pending = 0
            lastSave = System.nanoTime()
        }

        try {
            coroutineScope {
                fun submit(idx: Int, coverOnly: Boolean) {
                    val original = merged[idx]
                    val slots = if (coverOnly) coverSlots else searchSlots
                    launch {
                        slots.withPermit {
                            val meta = original.meta
                            val inconsistent = !coverOnly && meta != null && !metadata.isMetaConsistentWithLocal(original, meta)
                            val current = if (inconsistent) {
                                original.copy(title = original.rawTitle.ifBlank { original.title },
                                    meta = null, coverLocal = "", coverRemote = "")
                            } else original
                            val updated = try {
                                val primary = if (coverOnly) metadata.ensureCoverDownloaded(current)
                                else metadata.matchAndApply(current, fastBatchMode = true)
                                if (primary == null && coverOnly) metadata.matchAndApply(current, fastBatchMode = true)
                                else primary
                            } catch (e: CancellationException) {
                                throw e
                            } catch (_: Exception) {
                                null
                            }
                            val finalItem = when {
                                updated != null -> updated
                                inconsistent -> original
                                else -> current
                            }
                            results.send(PosterResult(idx, finalItem, updated != null))
                        }
                    }
                }
                covers.forEach { submit(it, true) }
                searches.forEach { submit(it, false) }

                // Only this consumer mutates the library, progress and save deadline.
                var done = 0
                while (done < indices.size) {
                    val remaining = 800L - (System.nanoTime() - lastSave) / 1_000_000L
                    val result = select<PosterResult?> {
                        results.onReceive { it }
                        if (pending > 0) onTimeout(remaining.coerceAtLeast(0L)) { null }
                    }
                    if (result == null) {
                        reconcileUserEdits(merged)
                    }
                    if (result == null) { flush() }
                    if (result == null) continue
                    merged[result.index] = result.item
                    if (result.matched) matched++
                    done++
                    pending++
                    _state.value = _state.value.copy(
                        message = "正在补全海报 ($done/${indices.size})：${result.item.title}",
                        metadataDone = done
                    )
                    if (done < indices.size && (pending >= 4 || System.nanoTime() - lastSave >= 800_000_000L)) {
                        reconcileUserEdits(merged)
                    }
                    if (done < indices.size && (pending >= 4 || System.nanoTime() - lastSave >= 800_000_000L)) {
                        flush()
                    }
                }
            }
        } catch (e: Throwable) {
            while (true) {
                val buffered = results.tryReceive().getOrNull() ?: break
                merged[buffered.index] = buffered.item
                if (buffered.matched) matched++
                pending++
            }
            if (pending > 0) {
                reconcileUserEdits(merged)
                flush()
            }
            throw e
        }
        // Both callers persist the final snapshot after deduplication.
        return matched
    }

    fun enrichMissingPosters() {
        if (!runningGuard.compareAndSet(false, true)) return
        val token = ++scanToken
        val currentList = store.library.toMutableList()
        val missingIndices = currentList.indices.filter { idx ->
            val it = currentList[idx]
            if (it.manualLocked) return@filter false
            val meta = it.meta
            meta == null || !metadata.isMetaConsistentWithLocal(it, meta) || !store.hasLocalCover(it)
        }
        if (missingIndices.isEmpty()) {
            runningGuard.set(false)
            _state.value = ScanProgressState(
                running = false,
                phase = "done",
                message = "全部影视海报已精准匹配"
            )
            return
        }

        scanJob = scope.launch {
            metadata.clearSessionMemo()
            baselineIds = store.library.map { it.id }.toSet()
            _state.value = ScanProgressState(
                running = true,
                phase = "metadata",
                metadataTotal = missingIndices.size,
                metadataDone = 0,
                message = "正在智能校验与补全海报…"
            )
            try {
                val matched = enrichUnmatched(currentList, missingIndices)
                val deduped = mergeDuplicateItemsByMetadata(currentList).toMutableList()
                reconcileUserEdits(deduped)
                val finalItems = applyDuplicatePlatformChoices(deduped.toList())
                store.setLibrary(finalItems)
                _pendingDuplicateConflicts.value = detectCrossCloudConflicts(finalItems)
                if (token == scanToken) {
                    runningGuard.set(false)
                    _state.value = ScanProgressState(
                        running = false,
                        phase = "done",
                        message = if (matched > 0) "已精准校验并补全 $matched 张高清海报" else "海报智能校验完成"
                    )
                }
            } catch (_: CancellationException) {
                if (token == scanToken) {
                    runningGuard.set(false)
                    _state.value = ScanProgressState(running = false, phase = "cancelled", message = "已停止匹配")
                }
            } catch (e: Exception) {
                if (token == scanToken) {
                    runningGuard.set(false)
                    _state.value = ScanProgressState(
                        running = false,
                        phase = "error",
                        error = e.message.orEmpty(),
                        message = "补全失败：${e.message}"
                    )
                }
            } finally {
                metadata.clearSessionMemo()
                if (token == scanToken) runningGuard.set(false)
            }
        }
    }

    private suspend fun walkDir(
        provider: String,
        fid: String,
        prefix: String,
        visited: MutableSet<String>,
        videos: MutableList<QuarkFileEntry>,
        subs: MutableList<QuarkFileEntry>
    ) {
        val vKey = "$provider:$fid"
        if (!visited.add(vKey)) return
        val entries = try {
            when {
                provider.equals("115", ignoreCase = true) -> netdisk115.listDir(fid)
                provider.equals("baidu", ignoreCase = true) -> {
                    val client = baidu ?: return
                    client.listDir(fid)
                }
                else -> quark.listDir(fid)
            }
        } catch (e: QuarkAuthException) {
            throw e
        } catch (e: Netdisk115AuthException) {
            throw e
        } catch (e: BaiduAuthException) {
            throw e
        } catch (_: Exception) {
            return
        }

        val provTag = when {
            provider.equals("115", ignoreCase = true) -> "[115] "
            provider.equals("baidu", ignoreCase = true) -> "[百度] "
            else -> ""
        }
        for (e in entries) {
            val fullPath = "$prefix/${e.name}"
            val withPath = e.copy(path = fullPath, provider = provider)
            when {
                e.isDir -> {
                    if (e.name.equals(QuarkClient.SYNC_FOLDER_NAME, ignoreCase = true)) continue
                    _state.value = _state.value.copy(message = "正在扫描${provTag}目录：${e.name}")
                    walkDir(provider, e.fid, fullPath, visited, videos, subs)
                }
                MediaParser.isVideoOrDisc(e.name) -> {
                    videos.add(withPath)
                    if (videos.size == 1 || videos.size % 5 == 0) {
                        _state.value = _state.value.copy(filesFound = videos.size)
                    }
                }
                MediaParser.isSubtitle(e.name) -> {
                    subs.add(withPath)
                }
            }
        }
    }
}
