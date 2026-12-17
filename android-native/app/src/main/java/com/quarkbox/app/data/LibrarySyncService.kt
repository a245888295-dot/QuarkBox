package com.quarkbox.app.data

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.net.URI
import java.net.URLEncoder
import java.util.concurrent.TimeUnit

data class SyncResultSummary(
    val mergedItems: Int,
    val mergedProgress: Int,
    val downloadedCovers: Int
)

/**
 * Cross-platform QuarkBox library sync engine (Windows <-> Android).
 * Schema: `quarkbox-sync-v1`. Strictly excludes all cookies, tokens, and API keys!
 */
object LibrarySyncService {
    const val SCHEMA_VERSION = "quarkbox-sync-v1"

    private val http: OkHttpClient = OkHttpClient.Builder()
        .connectTimeout(10, TimeUnit.SECONDS)
        .readTimeout(25, TimeUnit.SECONDS)
        .build()

    fun buildExportJson(store: AppStore): String {
        val cfg = store.config
        val rootsArr = JSONArray().apply {
            cfg.scanRoots.forEach { r ->
                put(JSONObject().apply {
                    put("provider", r.provider.ifBlank { "quark" })
                    put("fid", r.fid)
                    put("name", r.name)
                    put("path", r.path)
                })
            }
        }

        val itemsArr = JSONArray()
        for (it in store.library) {
            val coverFile = resolveRelativeCoverFile(it)
            val o = it.toJson()
            // Scrub absolute paths & include relative filename for LAN cover transfer
            o.remove("coverLocal")
            o.optJSONObject("meta")?.remove("coverLocal")
            if (coverFile.isNotBlank()) o.put("coverFile", coverFile)
            itemsArr.put(o)
        }

        val progObj = JSONObject()
        store.progressFlow.value.forEach { (k, wp) ->
            progObj.put(k, wp.toJson())
        }

        return JSONObject().apply {
            put("schema", SCHEMA_VERSION)
            put("exportedAt", System.currentTimeMillis())
            put("scanRoots", rootsArr)
            put("library", itemsArr)
            put("progress", progObj)
            put("customFolders", JSONArray().apply { cfg.customFolders.forEach { put(it.toJson()) } })
            put("duplicatePlatformChoices", JSONObject().apply {
                cfg.duplicatePlatformChoices.forEach { (k, v) -> put(k, v) }
            })
            put("deletedCustomFolders", JSONObject().apply {
                cfg.deletedCustomFolders.forEach { (k, v) -> put(k, v) }
            })
        }.toString(2)
    }

    private fun resolveRelativeCoverFile(item: MediaItem): String {
        val p = item.coverLocal.ifBlank { item.meta?.coverLocal.orEmpty() }
        if (p.isBlank()) return ""
        val f = File(p)
        return if (f.exists() && f.length() > 1500) f.name else ""
    }

    suspend fun syncFromLanUrl(urlInput: String, store: AppStore): SyncResultSummary = withContext(Dispatchers.IO) {
        val trimmed = urlInput.trim()
        require(trimmed.startsWith("http://", ignoreCase = true) || trimmed.startsWith("https://", ignoreCase = true)) {
            "请输入以 http:// 开头的局域网同步地址（由电脑端「局域网同步」生成）"
        }
        val uri = URI(trimmed)
        val host = uri.host ?: error("同步地址缺少主机 IP")
        val port = if (uri.port > 0) uri.port else 80
        val query = uri.rawQuery.orEmpty()
        val pin = query.split('&')
            .firstOrNull { it.startsWith("pin=", ignoreCase = true) }
            ?.substringAfter('=')
            .orEmpty()
        val baseUrl = "${uri.scheme}://$host:$port"

        val req = Request.Builder().url(trimmed).get().build()
        val bodyText = http.newCall(req).execute().use { res ->
            check(res.isSuccessful) { "同步失败（HTTP ${res.code}），请确认电脑端窗口未关闭且 PIN 码正确" }
            res.body?.string().orEmpty()
        }

        importSyncJson(
            store = store,
            jsonText = bodyText,
            coverFetcher = { coverFile ->
                fetchLanCover(baseUrl, pin, coverFile, store.coverDir)
            }
        )
    }

    private fun fetchLanCover(baseUrl: String, pin: String, fileName: String, coverDir: File): String {
        if (!Regex("""^[a-zA-Z0-9._-]{1,96}\.(?:jpg|jpeg|png|webp)$""", RegexOption.IGNORE_CASE).matches(fileName) ||
            fileName.contains("..")
        ) return ""
        val dest = File(coverDir, fileName)
        if (dest.exists() && dest.length() > 2000) return dest.absolutePath

        val url = "$baseUrl/cover/${URLEncoder.encode(fileName, "UTF-8")}?pin=${URLEncoder.encode(pin, "UTF-8")}"
        return runCatching {
            val req = Request.Builder().url(url).get().build()
            http.newCall(req).execute().use { res ->
                if (!res.isSuccessful) return@runCatching ""
                val bytes = res.body?.bytes() ?: return@runCatching ""
                if (bytes.size < 1500 || !MetadataService.isValidImageHeader(bytes)) return@runCatching ""
                coverDir.mkdirs()
                dest.writeBytes(bytes)
                dest.absolutePath
            }
        }.getOrDefault("")
    }

    fun importSyncJson(
        store: AppStore,
        jsonText: String,
        coverFetcher: ((String) -> String)? = null
    ): SyncResultSummary {
        val root = JSONObject(jsonText)

        // 1. Merge ScanRoots
        val rootsArr = root.optJSONArray("scanRoots")
        if (rootsArr != null) {
            val mergedRoots = ArrayList(store.config.scanRoots)
            val seen = mergedRoots.map { "${it.provider.ifBlank { "quark" }}:${it.fid}" }.toHashSet()
            for (i in 0 until rootsArr.length()) {
                val ro = rootsArr.optJSONObject(i) ?: continue
                val sr = ScanRoot.fromJson(ro)
                val key = "${sr.provider.ifBlank { "quark" }}:${sr.fid}"
                if (sr.fid.isNotBlank() && seen.add(key)) mergedRoots.add(sr)
            }
            store.updateConfig { it.copy(scanRoots = mergedRoots) }
        }

        // 1b. Merge CustomFolders (by id, keep newer updatedAt) & DuplicatePlatformChoices
        val foldersArr = root.optJSONArray("customFolders")
        val choicesObj = root.optJSONObject("duplicatePlatformChoices")
        val tombstonesObj = root.optJSONObject("deletedCustomFolders")
        if (foldersArr != null || choicesObj != null || tombstonesObj != null) {
            store.updateConfig { cfg ->
                // Guard against far-future clock skew from remote devices (> now + 10 min).
                val maxAllowedTs = System.currentTimeMillis() + 10 * 60 * 1000L
                val tombstones = LinkedHashMap<String, Long>()
                cfg.deletedCustomFolders.forEach { (k, v) ->
                    if (k.isNotBlank() && v > 0L) tombstones[k] = minOf(v, maxAllowedTs)
                }
                if (tombstonesObj != null) {
                    val keys = tombstonesObj.keys()
                    while (keys.hasNext()) {
                        val k = keys.next()
                        val ts = tombstonesObj.optLong(k, 0L)
                        if (k.isNotBlank() && ts > 0L) {
                            tombstones[k] = maxOf(tombstones[k] ?: 0L, minOf(ts, maxAllowedTs))
                        }
                    }
                }
                val folders = if (foldersArr != null) {
                    val byId = LinkedHashMap<String, CustomFolder>()
                    cfg.customFolders.forEach { f ->
                        if (f.id.isNotBlank()) {
                            byId[f.id] = if (f.updatedAt > maxAllowedTs) f.copy(updatedAt = maxAllowedTs) else f
                        }
                    }
                    for (i in 0 until foldersArr.length()) {
                        val fo = foldersArr.optJSONObject(i) ?: continue
                        val rawIncoming = CustomFolder.fromJson(fo)
                        val incoming = if (rawIncoming.updatedAt > maxAllowedTs) {
                            rawIncoming.copy(updatedAt = maxAllowedTs)
                        } else rawIncoming
                        if (incoming.id.isBlank()) continue
                        val cur = byId[incoming.id]
                        if (cur == null || incoming.updatedAt > cur.updatedAt) {
                            byId[incoming.id] = incoming
                        } else if (incoming.updatedAt == cur.updatedAt) {
                            // Same timestamp: union itemIds cleanly instead of dropping either side's items.
                            val unionIds = LinkedHashSet(cur.itemIds)
                            unionIds.addAll(incoming.itemIds)
                            byId[incoming.id] = cur.copy(
                                name = cur.name.ifBlank { incoming.name },
                                itemIds = unionIds.toList(),
                                updatedAt = cur.updatedAt
                            )
                        }
                    }
                    byId.values.filter { f ->
                        val deletedAt = tombstones[f.id]
                        deletedAt == null || deletedAt < f.updatedAt
                    }
                } else cfg.customFolders
                val choices = if (choicesObj != null) {
                    val merged = LinkedHashMap(cfg.duplicatePlatformChoices)
                    val keys = choicesObj.keys()
                    while (keys.hasNext()) {
                        val k = keys.next()
                        val v = choicesObj.optString(k, "").trim()
                        if (k.isNotBlank() && v.isNotBlank()) merged[k] = v
                    }
                    merged
                } else cfg.duplicatePlatformChoices
                cfg.copy(
                    customFolders = folders,
                    duplicatePlatformChoices = choices,
                    deletedCustomFolders = tombstones
                )
            }
        }

        // 2. Smart merge library
        val libArr = root.optJSONArray("library") ?: JSONArray()
        val current = store.library.toMutableList()
        val byId = HashMap<String, Int>()
        val byKey = HashMap<String, Int>()
        current.forEachIndexed { idx, it ->
            if (it.id.isNotBlank()) byId[it.id] = idx
            if (it.key.isNotBlank()) byKey[it.key.lowercase()] = idx
        }

        var mergedItems = 0
        var downloadedCovers = 0

        for (i in 0 until libArr.length()) {
            val io = libArr.optJSONObject(i) ?: continue
            var parsed = MediaItem.fromJson(io)
            if (parsed.id.isBlank()) continue

            val coverFile = io.optString("coverFile", "").trim()
            if (coverFile.isNotBlank()) {
                val existingLocal = File(store.coverDir, File(coverFile).name)
                val resolvedPath = when {
                    existingLocal.exists() && existingLocal.length() > 1500 -> existingLocal.absolutePath
                    coverFetcher != null -> {
                        val fetched = coverFetcher(coverFile)
                        if (fetched.isNotBlank()) downloadedCovers++
                        fetched
                    }
                    else -> ""
                }
                if (resolvedPath.isNotBlank()) {
                    parsed = parsed.copy(
                        coverLocal = resolvedPath,
                        meta = parsed.meta?.copy(coverLocal = resolvedPath)
                    )
                }
            }

            val existingIdx = byId[parsed.id] ?: byKey[parsed.key.lowercase()]
            if (existingIdx != null) {
                val cur = current[existingIdx]
                val preferIncoming = (parsed.manualLocked && !cur.manualLocked) ||
                    (parsed.updatedAt > cur.updatedAt) ||
                    (cur.meta == null && parsed.meta != null)
                if (preferIncoming) {
                    current[existingIdx] = parsed
                    mergedItems++
                }
            } else {
                byId[parsed.id] = current.size
                if (parsed.key.isNotBlank()) byKey[parsed.key.lowercase()] = current.size
                current.add(parsed)
                mergedItems++
            }
        }
        store.setLibrary(current)

        // 3. Merge progress (supports both Android WatchProgress & Windows {lastFid, lastAt, files})
        var mergedProg = 0
        val progObj = root.optJSONObject("progress")
        if (progObj != null) {
            val keys = progObj.keys()
            while (keys.hasNext()) {
                val itemId = keys.next()
                val po = progObj.optJSONObject(itemId) ?: continue
                val existing = store.getProgress(itemId)
                if (po.has("files")) {
                    val lastFid = po.optString("lastFid", "")
                    val lastAt = po.optLong("lastAt", 0L)
                    val fo = po.optJSONObject("files")?.optJSONObject(lastFid)
                    val posMs = ((fo?.optDouble("time", 0.0) ?: 0.0) * 1000.0).toLong()
                    val durMs = ((fo?.optDouble("duration", 0.0) ?: 0.0) * 1000.0).toLong()
                    if (lastFid.isNotBlank() && (existing == null || lastAt > existing.updatedAt)) {
                        store.saveProgress(
                            WatchProgress(
                                itemId = itemId,
                                fid = lastFid,
                                positionMs = posMs,
                                durationMs = durMs,
                                updatedAt = lastAt
                            )
                        )
                        mergedProg++
                    }
                } else {
                    val wp = WatchProgress.fromJson(po).copy(itemId = itemId)
                    if (wp.fid.isNotBlank() && (existing == null || wp.updatedAt > existing.updatedAt)) {
                        store.saveProgress(wp)
                        mergedProg++
                    }
                }
            }
        }

        return SyncResultSummary(mergedItems, mergedProg, downloadedCovers)
    }

    private val cloudScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val cloudMutex = Mutex()
    private var debounceJob: Job? = null

    suspend fun pullFromQuarkCloud(store: AppStore, quark: QuarkClient): SyncResultSummary? {
        if (!quark.hasCookie()) return null
        return cloudMutex.withLock {
            runCatching {
                val json = quark.downloadSyncSnapshot() ?: return@runCatching null
                val res = importSyncJson(store, json)
                store.updateConfig { it.copy(lastCloudSyncAt = System.currentTimeMillis()) }
                res
            }.getOrNull()
        }
    }

    suspend fun pushToQuarkCloud(store: AppStore, quark: QuarkClient, forceIfEmpty: Boolean = false): Boolean {
        if (!quark.hasCookie()) return false
        if (!forceIfEmpty && !store.config.autoCloudSync) return false
        if (!forceIfEmpty && store.library.isEmpty() && store.progressFlow.value.isEmpty() && store.config.scanRoots.isEmpty()) {
            return false
        }
        return cloudMutex.withLock {
            runCatching {
                val remoteJson = runCatching { quark.downloadSyncSnapshot() }.getOrNull()
                if (!remoteJson.isNullOrBlank()) {
                    runCatching { importSyncJson(store, remoteJson) }
                }
                val json = buildExportJson(store)
                quark.uploadSyncSnapshot(json)
                store.updateConfig { it.copy(lastCloudSyncAt = System.currentTimeMillis()) }
                true
            }.getOrDefault(false)
        }
    }

    fun scheduleCloudPush(store: AppStore, quark: QuarkClient) {
        if (!quark.hasCookie() || !store.config.autoCloudSync) return
        debounceJob?.cancel()
        debounceJob = cloudScope.launch {
            delay(30_000L)
            pushToQuarkCloud(store, quark, forceIfEmpty = false)
        }
    }
}
