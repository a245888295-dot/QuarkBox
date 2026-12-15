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
            _config.value = value
            saveConfig(value)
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
        }
    }

    fun findMediaItem(itemId: String): MediaItem? = _library.value.firstOrNull { it.id == itemId }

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
            lastCloudSyncAt = o.optLong("lastCloudSyncAt", 0L)
        )
    }

    private fun saveConfig(cfg: AppConfig) {
        val o = JSONObject().apply {
            put("cookies", cfg.cookies)
            if (cfg.user != null) put("user", cfg.user.toJson())
            if (cfg.member != null) put("member", cfg.member.toJson())
            put("cookies115", cfg.cookies115)
            if (cfg.user115 != null) put("user115", cfg.user115.toJson())
            if (cfg.member115 != null) put("member115", cfg.member115.toJson())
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
        runCatching {
            file.parentFile?.mkdirs()
            val tmp = File(file.parentFile, "${file.name}.tmp")
            tmp.writeText(content, Charsets.UTF_8)
            if (file.exists()) file.delete()
            tmp.renameTo(file)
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
