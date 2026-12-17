package com.quarkbox.app.data

import org.json.JSONArray
import org.json.JSONObject

data class QuarkUser(
    val nickname: String = "夸克用户",
    val avatar: String = "",
    val mobile: String = "",
    val memberType: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("nickname", nickname)
        put("avatar", avatar)
        put("mobile", mobile)
        put("memberType", memberType)
    }

    companion object {
        fun fromJson(o: JSONObject?): QuarkUser? {
            if (o == null) return null
            return QuarkUser(
                nickname = o.optString("nickname", "夸克用户"),
                avatar = o.optString("avatar", ""),
                mobile = o.optString("mobile", ""),
                memberType = o.optString("memberType", "")
            )
        }
    }
}

data class QuarkMember(
    val memberType: String = "",
    val totalCapacity: Long = 0L,
    val useCapacity: Long = 0L
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("memberType", memberType)
        put("totalCapacity", totalCapacity)
        put("useCapacity", useCapacity)
    }

    companion object {
        fun fromJson(o: JSONObject?): QuarkMember? {
            if (o == null) return null
            return QuarkMember(
                memberType = o.optString("memberType", ""),
                totalCapacity = o.optLong("totalCapacity", 0L),
                useCapacity = o.optLong("useCapacity", 0L)
            )
        }
    }
}

data class ScanRoot(
    val fid: String = "0",
    val name: String = "全部文件",
    val path: String = "/",
    val provider: String = "quark" // "quark" | "115"
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("fid", fid)
        put("name", name)
        put("path", path)
        put("provider", provider)
    }

    companion object {
        fun fromJson(o: JSONObject): ScanRoot = ScanRoot(
            fid = o.optString("fid", "0"),
            name = o.optString("name", "全部文件"),
            path = o.optString("path", "/"),
            provider = o.optString("provider", "quark").ifBlank { "quark" }
        )
    }
}

data class AppConfig(
    val cookies: String = "",
    val user: QuarkUser? = null,
    val member: QuarkMember? = null,
    val cookies115: String = "",
    val user115: QuarkUser? = null,
    val member115: QuarkMember? = null,
    val cookiesBaidu: String = "",
    val userBaidu: QuarkUser? = null,
    val memberBaidu: QuarkMember? = null,
    val scanRoots: List<ScanRoot> = emptyList(),
    val autoMatch: Boolean = true,
    val smartIntentFilter: Boolean = true,
    val preferOriginalStream: Boolean = false,
    val lastScanAt: Long = 0L,
    val tmdbApiKey: String = "",
    val tmdbApiBase: String = "https://api.tmdb.org/3",
    val tmdbImageBase: String = "https://image.tmdb.org/t/p/w500",
    val preferTmdbScraper: Boolean = true,
    val autoCloudSync: Boolean = true,
    val lastCloudSyncAt: Long = 0L,
    val duplicatePlatformChoices: Map<String, String> = emptyMap(),
    val customFolders: List<CustomFolder> = emptyList(),
    val deletedCustomFolders: Map<String, Long> = emptyMap()
)

data class CustomFolder(
    val id: String,
    val name: String,
    val itemIds: List<String> = emptyList(),
    val createdAt: Long = 0L,
    val updatedAt: Long = 0L
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("id", id)
        put("name", name)
        put("itemIds", JSONArray().apply { itemIds.forEach { put(it) } })
        put("createdAt", createdAt)
        put("updatedAt", updatedAt)
    }

    companion object {
        fun fromJson(o: JSONObject): CustomFolder = CustomFolder(
            id = o.optString("id", ""),
            name = o.optString("name", ""),
            itemIds = o.optJSONArray("itemIds").toStringList(),
            createdAt = o.optLong("createdAt", 0L),
            updatedAt = o.optLong("updatedAt", 0L)
        )
    }
}

data class DuplicateProviderOption(
    val provider: String,
    val fileCount: Int,
    val bestResolution: String = "",
    val totalSize: Long = 0L,
    val sampleFileName: String = ""
)

data class DuplicateConflict(
    val conflictKey: String,
    val itemId: String,
    val title: String,
    val kind: String = "movie",
    val year: Int? = null,
    val cover: String = "",
    val coverRemote: String = "",
    val defaultProvider: String = "",
    val options: List<DuplicateProviderOption> = emptyList()
)

data class QrBaiduSessionInfo(
    val sign: String,
    val gid: String,
    val qrImageUrl: String,
    val qrUrl: String,
    val expiresAt: Long
)

data class MediaQuality(
    val resolution: String = "",
    val source: String = "",
    val hdr: Boolean = false,
    val codec: String = "",
    val label: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("resolution", resolution)
        put("source", source)
        put("hdr", hdr)
        put("codec", codec)
        put("label", label)
    }

    companion object {
        fun fromJson(o: JSONObject?): MediaQuality {
            if (o == null) return MediaQuality()
            return MediaQuality(
                resolution = o.optString("resolution", ""),
                source = o.optString("source", ""),
                hdr = o.optBoolean("hdr", false),
                codec = o.optString("codec", ""),
                label = o.optString("label", "")
            )
        }
    }
}

data class MediaFile(
    val fid: String,
    val name: String,
    val path: String = "",
    val size: Long = 0L,
    val season: Int? = null,
    val episode: Int? = null,
    val quality: MediaQuality = MediaQuality(),
    val ext: String = "",
    val updatedAt: Long = 0L,
    val provider: String = "quark",
    val pickCode: String = ""
) {
    fun displayEpisodeLabel(index: Int): String {
        return when {
            season != null && episode != null -> "S${season.toString().padStart(2, '0')}E${episode.toString().padStart(2, '0')}"
            episode != null -> "第 $episode 集"
            else -> "第 ${index + 1} 集"
        }
    }

    fun toJson(): JSONObject = JSONObject().apply {
        put("fid", fid)
        put("name", name)
        put("path", path)
        put("size", size)
        if (season != null) put("season", season)
        if (episode != null) put("episode", episode)
        put("quality", quality.toJson())
        put("ext", ext)
        put("updatedAt", updatedAt)
        put("provider", provider)
        if (pickCode.isNotBlank()) put("pickCode", pickCode)
    }

    companion object {
        fun fromJson(o: JSONObject): MediaFile = MediaFile(
            fid = o.optString("fid", ""),
            name = o.optString("name", ""),
            path = o.optString("path", ""),
            size = o.optLong("size", 0L),
            season = if (o.has("season") && !o.isNull("season")) o.optInt("season") else null,
            episode = if (o.has("episode") && !o.isNull("episode")) o.optInt("episode") else null,
            quality = MediaQuality.fromJson(o.optJSONObject("quality")),
            ext = o.optString("ext", ""),
            updatedAt = o.optLong("updatedAt", 0L),
            provider = o.optString("provider", "quark").ifBlank { "quark" },
            pickCode = o.optString("pickCode", "")
        )
    }
}

data class SubtitleTrack(
    val fid: String = "",
    val name: String = "",
    val path: String = "",
    val ext: String = "srt",
    val isDefault: Boolean = false,
    val localPath: String = "",
    val provider: String = "quark",
    val pickCode: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("fid", fid)
        put("name", name)
        if (path.isNotBlank()) put("path", path)
        put("ext", ext)
        put("isDefault", isDefault)
        put("localPath", localPath)
        put("provider", provider)
        if (pickCode.isNotBlank()) put("pickCode", pickCode)
    }

    companion object {
        fun fromJson(o: JSONObject): SubtitleTrack = SubtitleTrack(
            fid = o.optString("fid", ""),
            name = o.optString("name", ""),
            path = o.optString("path", ""),
            ext = o.optString("ext", "srt"),
            isDefault = o.optBoolean("isDefault", false),
            localPath = o.optString("localPath", ""),
            provider = o.optString("provider", "quark").ifBlank { "quark" },
            pickCode = o.optString("pickCode", "")
        )
    }
}

data class MediaMeta(
    val doubanId: String = "",
    val isTv: Boolean = false,
    val title: String = "",
    val originalTitle: String = "",
    val year: Int? = null,
    val rating: Double = 0.0,
    val ratingCount: Int = 0,
    val genres: List<String> = emptyList(),
    val countries: List<String> = emptyList(),
    val intro: String = "",
    val coverUrl: String = "",
    val coverLocal: String = "",
    val directors: List<String> = emptyList(),
    val actors: List<String> = emptyList(),
    val durations: List<String> = emptyList(),
    val episodesCount: Int = 0,
    val detailLoaded: Boolean = false,
    val source: String = "",
    val collectionName: String = ""
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("doubanId", doubanId)
        put("isTv", isTv)
        put("title", title)
        put("originalTitle", originalTitle)
        if (year != null) put("year", year)
        put("rating", rating)
        put("ratingCount", ratingCount)
        put("genres", JSONArray(genres))
        put("countries", JSONArray(countries))
        put("intro", intro)
        put("coverUrl", coverUrl)
        put("coverLocal", coverLocal)
        put("directors", JSONArray(directors))
        put("actors", JSONArray(actors))
        put("durations", JSONArray(durations))
        put("episodesCount", episodesCount)
        put("detailLoaded", detailLoaded)
        put("source", source)
        if (collectionName.isNotBlank()) put("collectionName", collectionName)
    }

    companion object {
        fun fromJson(o: JSONObject?): MediaMeta? {
            if (o == null) return null
            return MediaMeta(
                doubanId = o.optString("doubanId", ""),
                isTv = o.optBoolean("isTv", false),
                title = o.optString("title", ""),
                originalTitle = o.optString("originalTitle", ""),
                year = if (o.has("year") && !o.isNull("year")) o.optInt("year") else null,
                rating = o.optDouble("rating", 0.0),
                ratingCount = o.optInt("ratingCount", 0),
                genres = o.optJSONArray("genres").toStringList(),
                countries = o.optJSONArray("countries").toStringList(),
                intro = o.optString("intro", ""),
                coverUrl = o.optString("coverUrl", ""),
                coverLocal = o.optString("coverLocal", ""),
                directors = o.optJSONArray("directors").toStringList(),
                actors = o.optJSONArray("actors").toStringList(),
                durations = o.optJSONArray("durations").toStringList(),
                episodesCount = o.optInt("episodesCount", 0),
                detailLoaded = o.optBoolean("detailLoaded", false),
                source = o.optString("source", ""),
                collectionName = o.optString("collectionName", "")
            )
        }
    }
}

data class MediaItem(
    val id: String,
    val key: String,
    val kind: String, // "movie" | "tv"
    val category: String = "", // "movie" | "tv" | "anime" | "documentary" | "variety"
    val title: String,
    val rawTitle: String = "", // Clean local title before metadata override (plus optional English alias)
    val altTitle: String = "", // Extracted English / secondary title alias for smarter matching
    val year: Int? = null,
    val season: Int? = null,
    val addedAt: Long = 0L,
    val updatedAt: Long = 0L,
    val sourceRootName: String = "",
    val sourcePath: String = "",
    val defaultFid: String = "",
    val files: List<MediaFile> = emptyList(),
    val subtitles: List<SubtitleTrack> = emptyList(),
    val defaultSubtitle: String = "",
    val coverLocal: String = "",
    val coverRemote: String = "",
    val meta: MediaMeta? = null,
    val provider: String = "quark",
    val manualLocked: Boolean = false
) {
    val isTv: Boolean get() = kind == "tv"
    val effectiveCategory: String
        get() = when {
            category.isNotBlank() -> category
            meta?.genres?.any { it.contains("动画") || it.contains("动漫") } == true -> "anime"
            meta?.genres?.any { it.contains("纪录") } == true -> "documentary"
            meta?.genres?.any { it.contains("真人秀") || it.contains("脱口秀") || it.contains("综艺") } == true -> "variety"
            isTv -> "tv"
            else -> "movie"
        }
    val rating: Double get() = meta?.rating ?: 0.0
    val bestQuality: MediaQuality get() = files.firstOrNull()?.quality ?: MediaQuality()
    val has4K: Boolean get() = files.any { it.quality.resolution == "4K" }
    val hasHdr: Boolean get() = files.any { it.quality.hdr }
    val hasQuark: Boolean
        get() = if (files.isNotEmpty()) files.any { it.provider.isBlank() || it.provider.equals("quark", ignoreCase = true) }
        else provider.isBlank() || provider.equals("quark", ignoreCase = true)
    val has115: Boolean
        get() = if (files.isNotEmpty()) files.any { it.provider.equals("115", ignoreCase = true) }
        else provider.equals("115", ignoreCase = true)
    val hasBaidu: Boolean
        get() = if (files.isNotEmpty()) files.any { it.provider.equals("baidu", ignoreCase = true) }
        else provider.equals("baidu", ignoreCase = true)
    private val activeProviderCount: Int
        get() = listOf(hasQuark, has115, hasBaidu).count { it }
    val hasMultipleProviders: Boolean get() = activeProviderCount >= 2
    val providerBadgeLabel: String
        get() = when {
            activeProviderCount >= 2 -> buildList {
                if (hasQuark) add("夸克")
                if (has115) add("115")
                if (hasBaidu) add("百度")
            }.joinToString(" · ")
            has115 -> "115"
            hasBaidu -> "百度"
            else -> ""
        }
    val distinctEpisodeCount: Int
        get() {
            if (!isTv || files.isEmpty()) return files.size
            val distinct = HashSet<String>()
            var unnumbered = 0
            for (f in files) {
                if (f.episode != null) distinct.add("${f.season ?: 1}:${f.episode}")
                else unnumbered++
            }
            return distinct.size + unnumbered
        }

    fun displayFiles(providerFilter: String = "all"): List<MediaFile> {
        val filter = providerFilter.trim().lowercase()
        val pool = when (filter) {
            "115" -> files.filter { it.provider.equals("115", ignoreCase = true) }
            "baidu" -> files.filter { it.provider.equals("baidu", ignoreCase = true) }
            "quark" -> files.filter { it.provider.isBlank() || it.provider.equals("quark", ignoreCase = true) }
            else -> files
        }
        if (!isTv || !filter.equals("all", ignoreCase = true)) return pool
        return MediaParser.collapseBestEpisodeAcrossProviders(pool)
    }

    fun toJson(): JSONObject = JSONObject().apply {
        put("id", id)
        put("key", key)
        put("kind", kind)
        put("category", category)
        put("title", title)
        put("rawTitle", rawTitle)
        put("altTitle", altTitle)
        if (year != null) put("year", year)
        if (season != null) put("season", season)
        put("addedAt", addedAt)
        put("updatedAt", updatedAt)
        put("sourceRootName", sourceRootName)
        put("sourcePath", sourcePath)
        put("defaultFid", defaultFid)
        put("files", JSONArray().apply { files.forEach { put(it.toJson()) } })
        put("subtitles", JSONArray().apply { subtitles.forEach { put(it.toJson()) } })
        put("defaultSubtitle", defaultSubtitle)
        put("coverLocal", coverLocal)
        put("coverRemote", coverRemote)
        put("provider", provider)
        put("manualLocked", manualLocked)
        if (meta != null) put("meta", meta.toJson())
    }

    companion object {
        fun fromJson(o: JSONObject): MediaItem {
            val filesArr = o.optJSONArray("files")
            val files = buildList {
                if (filesArr != null) {
                    for (i in 0 until filesArr.length()) {
                        filesArr.optJSONObject(i)?.let { add(MediaFile.fromJson(it)) }
                    }
                }
            }
            val subsArr = o.optJSONArray("subtitles")
            val subs = buildList {
                if (subsArr != null) {
                    for (i in 0 until subsArr.length()) {
                        subsArr.optJSONObject(i)?.let { add(SubtitleTrack.fromJson(it)) }
                    }
                }
            }
            return MediaItem(
                id = o.optString("id", ""),
                key = o.optString("key", ""),
                kind = o.optString("kind", "movie"),
                category = o.optString("category", ""),
                title = o.optString("title", ""),
                rawTitle = o.optString("rawTitle", ""),
                altTitle = o.optString("altTitle", ""),
                year = if (o.has("year") && !o.isNull("year")) o.optInt("year") else null,
                season = if (o.has("season") && !o.isNull("season")) o.optInt("season") else null,
                addedAt = o.optLong("addedAt", 0L),
                updatedAt = o.optLong("updatedAt", 0L),
                sourceRootName = o.optString("sourceRootName", ""),
                sourcePath = o.optString("sourcePath", ""),
                defaultFid = o.optString("defaultFid", files.firstOrNull()?.fid ?: ""),
                files = files,
                subtitles = subs,
                defaultSubtitle = o.optString("defaultSubtitle", ""),
                coverLocal = o.optString("coverLocal", ""),
                coverRemote = o.optString("coverRemote", ""),
                meta = MediaMeta.fromJson(o.optJSONObject("meta")),
                provider = o.optString("provider", "quark").ifBlank { "quark" },
                manualLocked = o.optBoolean("manualLocked", false)
            )
        }
    }
}

data class MovieCollection(
    val id: String,
    val title: String,
    val items: List<MediaItem>
) {
    val coverItem: MediaItem?
        get() = items.firstOrNull { it.coverLocal.isNotBlank() || it.coverRemote.isNotBlank() } ?: items.firstOrNull()

    val bestRating: Double
        get() = items.maxOfOrNull { it.rating } ?: 0.0

    val yearSpan: String
        get() {
            val years = items.mapNotNull { it.year ?: it.meta?.year }.filter { it > 1800 }
            if (years.isEmpty()) return "${items.size} 部影片"
            val minY = years.min()
            val maxY = years.max()
            return if (minY == maxY) "$minY · ${items.size} 部" else "$minY–$maxY · ${items.size} 部"
        }
}

data class LibraryDisplayEntry(
    val item: MediaItem? = null,
    val collection: MovieCollection? = null
) {
    val isCollection: Boolean get() = collection != null
    val key: String get() = collection?.id ?: ("item:${item?.id.orEmpty()}")
}

data class WatchProgress(
    val itemId: String,
    val fid: String,
    val positionMs: Long = 0L,
    val durationMs: Long = 0L,
    val updatedAt: Long = System.currentTimeMillis(),
    val episodeLabel: String = ""
) {
    val fraction: Float
        get() = if (durationMs > 0L) (positionMs.toFloat() / durationMs.toFloat()).coerceIn(0f, 1f) else 0f

    val isCompleted: Boolean
        get() = durationMs > 60_000L && fraction > 0.94f

    fun toJson(): JSONObject = JSONObject().apply {
        put("itemId", itemId)
        put("fid", fid)
        put("positionMs", positionMs)
        put("durationMs", durationMs)
        put("updatedAt", updatedAt)
        put("episodeLabel", episodeLabel)
    }

    companion object {
        fun fromJson(o: JSONObject): WatchProgress = WatchProgress(
            itemId = o.optString("itemId", ""),
            fid = o.optString("fid", ""),
            positionMs = o.optLong("positionMs", 0L),
            durationMs = o.optLong("durationMs", 0L),
            updatedAt = o.optLong("updatedAt", 0L),
            episodeLabel = o.optString("episodeLabel", "")
        )
    }
}

data class PlayerPrefs(
    val preferredResolution: String = "auto", // auto | 4k | 2k | super | high | normal | low | original
    val subtitleSizeSp: Float = 18f,          // 14, 18, 22, 26
    val subtitleBgOpacity: Float = 0f,
    val autoPlayNext: Boolean = true,
    val defaultSpeed: Float = 1.0f,
    val autoLandscapeOnPhone: Boolean = true,
    val tvModeOverride: Boolean = false,
    val externalPlayerPackage: String = "",
    val preferSoftwareAudio: Boolean = true,
    val audioPassthrough: Boolean = false,
    val stereoDownmix: Boolean = false,
    val subtitleOffsetXFrac: Float = 0f,
    val subtitleOffsetYFrac: Float = 0f
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("preferredResolution", preferredResolution)
        put("subtitleSizeSp", subtitleSizeSp.toDouble())
        put("subtitleBgOpacity", subtitleBgOpacity.toDouble())
        put("subtitleOffsetXFrac", clampOffsetX(subtitleOffsetXFrac).toDouble())
        put("subtitleOffsetYFrac", clampOffsetY(subtitleOffsetYFrac).toDouble())
        put("autoPlayNext", autoPlayNext)
        put("defaultSpeed", defaultSpeed.toDouble())
        put("autoLandscapeOnPhone", autoLandscapeOnPhone)
        put("tvModeOverride", tvModeOverride)
        put("preferSoftwareAudio", preferSoftwareAudio)
        put("audioPassthrough", audioPassthrough)
        put("stereoDownmix", stereoDownmix)
        if (externalPlayerPackage.isNotBlank()) put("externalPlayerPackage", externalPlayerPackage)
    }

    companion object {
        private fun clampOffsetX(value: Float) = if (value.isNaN()) 0f else value.coerceIn(-0.40f, 0.40f)
        private fun clampOffsetY(value: Float) = if (value.isNaN()) 0f else value.coerceIn(-0.72f, 0.15f)

        fun fromJson(o: JSONObject?): PlayerPrefs {
            if (o == null) return PlayerPrefs()
            return PlayerPrefs(
                preferredResolution = o.optString("preferredResolution", "auto"),
                subtitleSizeSp = o.optDouble("subtitleSizeSp", 18.0).toFloat(),
                subtitleBgOpacity = o.optDouble("subtitleBgOpacity", 0.0).toFloat(),
                subtitleOffsetXFrac = clampOffsetX(o.optDouble("subtitleOffsetXFrac", 0.0).toFloat()),
                subtitleOffsetYFrac = clampOffsetY(o.optDouble("subtitleOffsetYFrac", 0.0).toFloat()),
                autoPlayNext = o.optBoolean("autoPlayNext", true),
                defaultSpeed = o.optDouble("defaultSpeed", 1.0).toFloat(),
                autoLandscapeOnPhone = o.optBoolean("autoLandscapeOnPhone", true),
                tvModeOverride = o.optBoolean("tvModeOverride", false),
                externalPlayerPackage = o.optString("externalPlayerPackage", ""),
                preferSoftwareAudio = o.optBoolean("preferSoftwareAudio", true),
                audioPassthrough = o.optBoolean("audioPassthrough", false),
                stereoDownmix = o.optBoolean("stereoDownmix", false)
            )
        }
    }
}

data class QuarkFileEntry(
    val fid: String,
    val name: String,
    val size: Long = 0L,
    val isDir: Boolean = false,
    val category: Int = 0,
    val updatedAt: Long = 0L,
    val path: String = "",
    val provider: String = "quark",
    val pickCode: String = ""
)

data class VideoVariant(
    val resolution: String, // original | 4k | 2k | super | high | normal | low
    val url: String,
    val width: Int = 0,
    val height: Int = 0,
    val durationSec: Double = 0.0,
    val size: Long = 0L,
    val format: String = "",
    val codec: String = "",
    val audioCodec: String = "",
    val bitrate: Long = 0L,
    val userAgent: String = "",
    val cookie: String = "",
    val referer: String = ""
) {
    val label: String
        get() = when (resolution.lowercase()) {
            "4k" -> "4K 超高清"
            "2k" -> "2K 蓝光"
            "super" -> "1080P 超清"
            "high" -> "720P 高清"
            "normal" -> "标清"
            "low" -> "流畅"
            "original", "raw" -> "原画直链"
            else -> resolution.uppercase()
        }

    val shortBadge: String
        get() = when (resolution.lowercase()) {
            "4k" -> "4K"
            "2k" -> "2K"
            "super" -> "超清"
            "high" -> "高清"
            "normal" -> "标清"
            "low" -> "流畅"
            "original", "raw" -> "原画"
            else -> resolution.uppercase()
        }

    val techSpec: String
        get() {
            if (resolution.equals("original", true) || resolution.equals("raw", true)) {
                return "含内嵌字幕 · 多音轨 · 杜比视界"
            }
            return buildList {
                if (width > 0 && height > 0) add("${width}×${height}")
                if (codec.isNotBlank()) add(codec.uppercase())
                if (format.isNotBlank()) add(format.uppercase())
            }.joinToString(" · ")
        }
}

data class PlayStreamInfo(
    val fid: String,
    val selected: VideoVariant,
    val all: List<VideoVariant>,
    val defaultResolution: String = "",
    val expiresAt: Long = 0L
)

data class MetaSearchResult(
    val id: String,
    val title: String,
    val originalTitle: String = "",
    val year: Int? = null,
    val img: String = "",
    val isTv: Boolean = false,
    val rating: Double = 0.0,
    val ratingCount: Int = 0,
    val genres: List<String> = emptyList(),
    val countries: List<String> = emptyList(),
    val intro: String = "",
    val directors: List<String> = emptyList(),
    val actors: List<String> = emptyList(),
    val durations: List<String> = emptyList(),
    val episodesCount: Int = 0,
    val source: String = "",
    val collectionName: String = ""
)

data class ScanProgressState(
    val running: Boolean = false,
    val phase: String = "idle", // idle | scanning | parsing | metadata | done | cancelled | error
    val message: String = "",
    val filesFound: Int = 0,
    val filteredNoiseCount: Int = 0,
    val itemsTotal: Int = 0,
    val metadataDone: Int = 0,
    val metadataTotal: Int = 0,
    val error: String = ""
) {
    val progressFraction: Float?
        get() = when {
            phase == "metadata" && metadataTotal > 0 -> (metadataDone.toFloat() / metadataTotal.toFloat()).coerceIn(0f, 1f)
            else -> null
        }
}

data class QrSessionInfo(
    val token: String,
    val qrUrl: String,
    val expiresAt: Long
)

data class QrPollResult(
    val status: String, // waiting | success | expired | failed
    val message: String
)

fun JSONArray?.toStringList(): List<String> {
    if (this == null) return emptyList()
    return buildList {
        for (i in 0 until length()) {
            val s = optString(i, "").trim()
            if (s.isNotEmpty()) add(s)
        }
    }
}

fun formatFileSize(bytes: Long): String {
    if (bytes <= 0L) return ""
    val kb = bytes / 1024.0
    val mb = kb / 1024.0
    val gb = mb / 1024.0
    val tb = gb / 1024.0
    return when {
        tb >= 1.0 -> String.format("%.2f TB", tb)
        gb >= 1.0 -> String.format("%.2f GB", gb)
        mb >= 1.0 -> String.format("%.1f MB", mb)
        else -> String.format("%.0f KB", kb)
    }
}

fun formatDurationMs(ms: Long): String {
    val totalSec = (ms / 1000L).coerceAtLeast(0L)
    val h = totalSec / 3600L
    val m = (totalSec % 3600L) / 60L
    val s = totalSec % 60L
    return if (h > 0) {
        String.format("%d:%02d:%02d", h, m, s)
    } else {
        String.format("%02d:%02d", m, s)
    }
}
