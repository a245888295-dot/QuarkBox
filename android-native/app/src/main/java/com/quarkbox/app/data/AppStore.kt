package com.quarkbox.app.data

import android.content.Context
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.security.MessageDigest

class AppStore(context: Context) {

    private val lock = Any()
    val dataDir: File = File(context.filesDir, "quarkbox").apply { mkdirs() }
    val coverDir: File = File(dataDir, "covers").apply { mkdirs() }
    val subDir: File = File(dataDir, "subs").apply { mkdirs() }

    private val configFile = File(dataDir, "config.json")
    private val libraryFile = File(dataDir, "library.json")
    private val progressFile = File(dataDir, "progress.json")
    private val prefsFile = File(dataDir, "prefs.json")

    private val _config = MutableStateFlow(AppConfig())
    val configFlow: StateFlow<AppConfig> = _config.asStateFlow()
    var config: AppConfig
        get() = _config.value
        set(value) {
            synchronized(lock) {
                _config.value = value
                saveConfig(value)
            }
        }

    private val _library = MutableStateFlow<List<MediaItem>>(emptyList())
    val libraryFlow: StateFlow<List<MediaItem>> = _library.asStateFlow()
    val library: List<MediaItem> get() = _library.value

    private val _progress = MutableStateFlow<Map<String, WatchProgress>>(emptyMap())
    val progressFlow: StateFlow<Map<String, WatchProgress>> = _progress.asStateFlow()

    private val _prefs = MutableStateFlow(PlayerPrefs())
    val prefsFlow: StateFlow<PlayerPrefs> = _prefs.asStateFlow()
    var prefs: PlayerPrefs
        get() = _prefs.value
        set(value) {
            _prefs.value = value
            savePrefs(value)
        }

    init {
        loadAll()
    }

    private fun loadAll() {
        synchronized(lock) {
            _config.value = readConfig()
            _library.value = readLibrary()
            _progress.value = readProgress()
            _prefs.value = readPrefs()
        }
    }

    fun updateConfig(transform: (AppConfig) -> AppConfig) {
        synchronized(lock) {
            val next = transform(_config.value)
            _config.value = next
            saveConfig(next)
        }
    }

    fun updatePrefs(transform: (PlayerPrefs) -> PlayerPrefs) {
        synchronized(lock) {
            val next = transform(_prefs.value)
            _prefs.value = next
            savePrefs(next)
        }
    }

    fun setLibrary(items: List<MediaItem>) {
        synchronized(lock) {
            _library.value = items
            saveLibrary(items)
        }
    }

    fun updateMediaItem(updated: MediaItem) {
        synchronized(lock) {
            val next = _library.value.map { if (it.id == updated.id) updated else it }
            _library.value = next
            saveLibrary(next)
        }
    }

    fun removeMediaItem(itemId: String) {
        if (itemId.isBlank()) return
        synchronized(lock) {
            val next = _library.value.filterNot { it.id == itemId }
            _library.value = next
            saveLibrary(next)
            if (_progress.value.containsKey(itemId)) {
                val pNext = _progress.value.toMutableMap()
                pNext.remove(itemId)
                _progress.value = pNext
                writeProgress(pNext)
            }
            // Prune customFolders inside the SAME lock to eliminate TOCTOU with concurrent updates.
            val now = System.currentTimeMillis()
            val cfg = _config.value
            if (cfg.customFolders.any { it.itemIds.contains(itemId) }) {
                val nextCfg = cfg.copy(customFolders = cfg.customFolders.map { folder ->
                    if (!folder.itemIds.contains(itemId)) folder
                    else folder.copy(itemIds = folder.itemIds.filterNot { it == itemId }, updatedAt = now)
                })
                _config.value = nextCfg
                writeConfigUnlocked(nextCfg)
            }
        }
    }

    /** Must be called while holding [lock]. */
    private fun writeConfigUnlocked(cfg: AppConfig) {
        saveConfig(cfg)
    }

    fun findMediaItem(itemId: String): MediaItem? = _library.value.firstOrNull { it.id == itemId }

    /* ==================== Custom Folders ==================== */

    fun createCustomFolder(name: String): CustomFolder {
        val cleanName = name.trim().ifBlank { "新建文件夹" }
        val now = System.currentTimeMillis()
        val id = "folder_${now}_${sha1Short("$cleanName:$now:${System.nanoTime()}", 8)}"
        val folder = CustomFolder(id = id, name = cleanName, itemIds = emptyList(), createdAt = now, updatedAt = now)
        updateConfig { it.copy(customFolders = it.customFolders + folder) }
        return folder
    }

    fun renameCustomFolder(folderId: String, newName: String) {
        val cleanName = newName.trim()
        if (folderId.isBlank() || cleanName.isBlank()) return
        val now = System.currentTimeMillis()
        updateConfig { cfg ->
            cfg.copy(customFolders = cfg.customFolders.map {
                if (it.id == folderId) it.copy(name = cleanName, updatedAt = now) else it
            })
        }
    }

    fun deleteCustomFolder(folderId: String) {
        if (folderId.isBlank()) return
        val now = System.currentTimeMillis()
        updateConfig { cfg ->
            cfg.copy(
                customFolders = cfg.customFolders.filterNot { it.id == folderId },
                deletedCustomFolders = cfg.deletedCustomFolders + (folderId to now)
            )
        }
    }

    fun moveItemToCustomFolder(itemId: String, folderId: String) {
        if (itemId.isBlank() || folderId.isBlank()) return
        val now = System.currentTimeMillis()
        updateConfig { cfg ->
            if (cfg.customFolders.none { it.id == folderId }) return@updateConfig cfg
            cfg.copy(customFolders = cfg.customFolders.map { folder ->
                val alreadyInTarget = folder.id == folderId && folder.itemIds.contains(itemId)
                if (alreadyInTarget) {
                    folder
                } else {
                    val without = folder.itemIds.filterNot { it == itemId }
                    when {
                        folder.id == folderId -> folder.copy(itemIds = without + itemId, updatedAt = now)
                        without.size != folder.itemIds.size -> folder.copy(itemIds = without, updatedAt = now)
                        else -> folder
                    }
                }
            })
        }
    }

    /**
     * Converts a read-only TMDB MovieCollection + optional newly dropped item into a persisted CustomFolder,
     * preserving existing order (so the collection's first movie becomes the folder cover) and moving those
     * items out of any other custom folders to maintain exclusivity.
     */
    fun adoptCollectionAsCustomFolder(name: String, itemIds: List<String>): CustomFolder {
        val cleanName = name.trim().ifBlank { "新建文件夹" }
        val distinctIds = itemIds.filter { it.isNotBlank() }.distinct()
        val moveSet = distinctIds.toSet()
        val now = System.currentTimeMillis()
        val id = "folder_${now}_${sha1Short("$cleanName:$now:${System.nanoTime()}", 8)}"
        val created = CustomFolder(id = id, name = cleanName, itemIds = distinctIds, createdAt = now, updatedAt = now)
        updateConfig { cfg ->
            val cleaned = cfg.customFolders.map { folder ->
                val remaining = folder.itemIds.filterNot { it in moveSet }
                if (remaining.size == folder.itemIds.size) folder
                else folder.copy(itemIds = remaining, updatedAt = now)
            }
            cfg.copy(customFolders = cleaned + created)
        }
        return created
    }

    fun removeItemFromCustomFolder(itemId: String, folderId: String) {
        if (itemId.isBlank() || folderId.isBlank()) return
        val now = System.currentTimeMillis()
        updateConfig { cfg ->
            cfg.copy(customFolders = cfg.customFolders.map { folder ->
                if (folder.id != folderId) folder
                else {
                    val without = folder.itemIds.filterNot { it == itemId }
                    if (without.size == folder.itemIds.size) folder
                    else folder.copy(itemIds = without, updatedAt = now)
                }
            })
        }
    }

    fun getFolderCoverItem(folder: CustomFolder): MediaItem? {
        if (folder.itemIds.isEmpty()) return null
        val byId = _library.value.associateBy { it.id }
        return folder.itemIds.firstNotNullOfOrNull { byId[it] }
    }

    /* ==================== Duplicate Platform Choices ==================== */

    fun updateDuplicatePlatformChoices(choices: Map<String, String>, persistMemory: Boolean) {
        updateConfig { cfg ->
            cfg.copy(duplicatePlatformChoices = if (persistMemory) choices.toMap() else cfg.duplicatePlatformChoices)
        }
    }

    fun clearDuplicatePlatformChoices() {
        updateConfig { it.copy(duplicatePlatformChoices = emptyMap()) }
    }

    fun saveProgress(entry: WatchProgress) {
        synchronized(lock) {
            val next = _progress.value.toMutableMap()
            next[entry.itemId] = entry
            _progress.value = next
            writeProgress(next)
        }
    }

    fun removeProgress(itemId: String) {
        synchronized(lock) {
            val next = _progress.value.toMutableMap()
            next.remove(itemId)
            _progress.value = next
            writeProgress(next)
        }
    }

    fun getProgress(itemId: String): WatchProgress? = _progress.value[itemId]

    fun clearLibrary() {
        synchronized(lock) {
            _library.value = emptyList()
            saveLibrary(emptyList())
        }
    }

    fun clearCoverCache(): Int {
        var count = 0
        coverDir.listFiles()?.forEach { f ->
            if (f.delete()) count++
        }
        return count
    }

    fun resolveCoverModel(item: MediaItem): Any? {
        if (item.coverLocal.isNotBlank()) {
            val f = File(item.coverLocal)
            if (f.exists() && f.length() > 1500) return f
        }
        val metaLocal = item.meta?.coverLocal.orEmpty()
        if (metaLocal.isNotBlank()) {
            val f = File(metaLocal)
            if (f.exists() && f.length() > 1500) return f
        }
        if (item.coverRemote.isNotBlank()) return item.coverRemote
        val metaUrl = item.meta?.coverUrl.orEmpty()
        if (metaUrl.isNotBlank()) return metaUrl
        return null
    }

    fun hasLocalCover(item: MediaItem): Boolean {
        val p = item.coverLocal.ifBlank { item.meta?.coverLocal.orEmpty() }
        if (p.isBlank()) return false
        val f = File(p)
        return f.exists() && f.length() > 1500
    }

    fun getCachedSubtitleFile(fid: String, fileName: String): File? {
        val ext = fileName.substringAfterLast('.', "srt").lowercase().ifBlank { "srt" }
        val file = File(subDir, "${sha1Short(fid, 16)}.$ext")
        if (!file.exists() || file.length() == 0L) return null
        return file
    }

    fun saveSubtitleUtf8(fid: String, fileName: String, rawBytes: ByteArray): File {
        val ext = fileName.substringAfterLast('.', "srt").lowercase().ifBlank { "srt" }
        val dest = File(subDir, "${sha1Short(fid, 16)}.$ext")
        val decoded = SubtitleDecoder.decodeBytes(rawBytes)
        subDir.mkdirs()
        dest.writeText(decoded, Charsets.UTF_8)
        return dest
    }

    /* ==================== JSON Persistence ==================== */

    private fun readConfig(): AppConfig {
        val o = readJsonObject(configFile) ?: return AppConfig()
        val rootsArr = o.optJSONArray("scanRoots")
        val roots = buildList {
            if (rootsArr != null) {
                for (i in 0 until rootsArr.length()) {
                    rootsArr.optJSONObject(i)?.let { add(ScanRoot.fromJson(it)) }
                }
            }
        }
        return AppConfig(
            cookies = o.optString("cookies", ""),
            user = QuarkUser.fromJson(o.optJSONObject("user")),
            member = QuarkMember.fromJson(o.optJSONObject("member")),
            cookies115 = o.optString("cookies115", ""),
            user115 = QuarkUser.fromJson(o.optJSONObject("user115")),
            member115 = QuarkMember.fromJson(o.optJSONObject("member115")),
            cookiesBaidu = o.optString("cookiesBaidu", ""),
            userBaidu = QuarkUser.fromJson(o.optJSONObject("userBaidu")),
            memberBaidu = QuarkMember.fromJson(o.optJSONObject("memberBaidu")),
            scanRoots = roots,
            autoMatch = o.optBoolean("autoMatch", true),
            smartIntentFilter = o.optBoolean("smartIntentFilter", true),
            preferOriginalStream = o.optBoolean("preferOriginalStream", false),
            lastScanAt = o.optLong("lastScanAt", 0L),
            tmdbApiKey = o.optString("tmdbApiKey", ""),
            tmdbApiBase = o.optString("tmdbApiBase", "https://api.tmdb.org/3").ifBlank { "https://api.tmdb.org/3" },
            tmdbImageBase = o.optString("tmdbImageBase", "https://image.tmdb.org/t/p/w500").ifBlank { "https://image.tmdb.org/t/p/w500" },
            preferTmdbScraper = o.optBoolean("preferTmdbScraper", true),
            autoCloudSync = o.optBoolean("autoCloudSync", true),
            lastCloudSyncAt = o.optLong("lastCloudSyncAt", 0L),
            duplicatePlatformChoices = readStringMap(o.optJSONObject("duplicatePlatformChoices")),
            customFolders = readCustomFolders(o.optJSONArray("customFolders")),
            deletedCustomFolders = readLongMap(o.optJSONObject("deletedCustomFolders"))
        )
    }

    private fun readLongMap(o: JSONObject?): Map<String, Long> {
        if (o == null) return emptyMap()
        val out = LinkedHashMap<String, Long>()
        val keys = o.keys()
        while (keys.hasNext()) {
            val k = keys.next()
            val v = o.optLong(k, 0L)
            if (k.isNotBlank() && v > 0L) out[k] = v
        }
        return out
    }

    private fun readStringMap(o: JSONObject?): Map<String, String> {
        if (o == null) return emptyMap()
        val out = LinkedHashMap<String, String>()
        val keys = o.keys()
        while (keys.hasNext()) {
            val k = keys.next()
            val v = o.optString(k, "")
            if (k.isNotBlank() && v.isNotBlank()) out[k] = v
        }
        return out
    }

    private fun readCustomFolders(arr: JSONArray?): List<CustomFolder> {
        if (arr == null) return emptyList()
        return buildList {
            for (i in 0 until arr.length()) {
                arr.optJSONObject(i)?.let { add(CustomFolder.fromJson(it)) }
            }
        }
    }

    private fun saveConfig(cfg: AppConfig) {
        val o = JSONObject().apply {
            put("cookies", cfg.cookies)
            if (cfg.user != null) put("user", cfg.user.toJson())
            if (cfg.member != null) put("member", cfg.member.toJson())
            put("cookies115", cfg.cookies115)
            if (cfg.user115 != null) put("user115", cfg.user115.toJson())
            if (cfg.member115 != null) put("member115", cfg.member115.toJson())
            put("cookiesBaidu", cfg.cookiesBaidu)
            if (cfg.userBaidu != null) put("userBaidu", cfg.userBaidu.toJson())
            if (cfg.memberBaidu != null) put("memberBaidu", cfg.memberBaidu.toJson())
            put("scanRoots", JSONArray().apply { cfg.scanRoots.forEach { put(it.toJson()) } })
            put("autoMatch", cfg.autoMatch)
            put("smartIntentFilter", cfg.smartIntentFilter)
            put("preferOriginalStream", cfg.preferOriginalStream)
            put("lastScanAt", cfg.lastScanAt)
            put("tmdbApiKey", cfg.tmdbApiKey)
            put("tmdbApiBase", cfg.tmdbApiBase.ifBlank { "https://api.tmdb.org/3" })
            put("tmdbImageBase", cfg.tmdbImageBase.ifBlank { "https://image.tmdb.org/t/p/w500" })
            put("preferTmdbScraper", cfg.preferTmdbScraper)
            put("autoCloudSync", cfg.autoCloudSync)
            put("lastCloudSyncAt", cfg.lastCloudSyncAt)
            put("duplicatePlatformChoices", JSONObject().apply {
                cfg.duplicatePlatformChoices.forEach { (k, v) -> put(k, v) }
            })
            put("customFolders", JSONArray().apply { cfg.customFolders.forEach { put(it.toJson()) } })
            put("deletedCustomFolders", JSONObject().apply {
                cfg.deletedCustomFolders.forEach { (k, v) -> put(k, v) }
            })
        }
        writeAtomic(configFile, o.toString())
    }

    private fun readLibrary(): List<MediaItem> {
        val o = readJsonObject(libraryFile) ?: return emptyList()
        val arr = o.optJSONArray("items") ?: return emptyList()
        return buildList {
            for (i in 0 until arr.length()) {
                arr.optJSONObject(i)?.let { add(MediaItem.fromJson(it)) }
            }
        }
    }

    private fun saveLibrary(items: List<MediaItem>) {
        val o = JSONObject().apply {
            put("items", JSONArray().apply { items.forEach { put(it.toJson()) } })
        }
        writeAtomic(libraryFile, o.toString())
    }

    private fun readProgress(): Map<String, WatchProgress> {
        val o = readJsonObject(progressFile) ?: return emptyMap()
        val out = LinkedHashMap<String, WatchProgress>()
        val keys = o.keys()
        while (keys.hasNext()) {
            val k = keys.next()
            o.optJSONObject(k)?.let { out[k] = WatchProgress.fromJson(it) }
        }
        return out
    }

    private fun writeProgress(map: Map<String, WatchProgress>) {
        val o = JSONObject()
        map.forEach { (k, v) -> o.put(k, v.toJson()) }
        writeAtomic(progressFile, o.toString())
    }

    private fun readPrefs(): PlayerPrefs = PlayerPrefs.fromJson(readJsonObject(prefsFile))

    private fun savePrefs(p: PlayerPrefs) = writeAtomic(prefsFile, p.toJson().toString())

    private fun readJsonObject(file: File): JSONObject? = runCatching {
        if (!file.exists()) return null
        val txt = file.readText(Charsets.UTF_8).trimStart('\uFEFF')
        if (txt.isBlank()) null else JSONObject(txt)
    }.getOrNull()

    private fun writeAtomic(file: File, content: String) {
        val tmp = File(file.parentFile, "${file.name}.tmp")
        val bak = File(file.parentFile, "${file.name}.bak")
        try {
            file.parentFile?.mkdirs()
            tmp.writeText(content, Charsets.UTF_8)
            if (content.isNotEmpty() && tmp.length() <= 0L) {
                throw IllegalStateException("临时文件写入为空: ${tmp.name}")
            }
            if (file.exists()) {
                if (bak.exists()) bak.delete()
                if (!file.renameTo(bak)) {
                    // Fallback: copy existing file to backup before replacing.
                    bak.writeBytes(file.readBytes())
                }
            }
            if (!tmp.renameTo(file)) {
                // Rename failed (e.g. cross-device/locked): fall back to direct write, then clean tmp.
                file.writeText(content, Charsets.UTF_8)
                tmp.delete()
            }
            if (bak.exists()) bak.delete()
        } catch (e: Exception) {
            android.util.Log.w("AppStore", "writeAtomic failed for ${file.name}: ${e.message}")
            runCatching {
                if (!file.exists() && bak.exists()) {
                    if (!bak.renameTo(file)) file.writeBytes(bak.readBytes())
                }
                tmp.delete()
            }
        }
    }

    companion object {
        fun sha1Short(input: String, length: Int = 14): String {
            val md = MessageDigest.getInstance("SHA-1")
            val digest = md.digest(input.toByteArray(Charsets.UTF_8))
            val hex = buildString(digest.size * 2) {
                for (b in digest) {
                    append(String.format("%02x", b))
                }
            }
            return hex.take(length)
        }
    }
}
