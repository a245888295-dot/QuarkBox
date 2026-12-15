package com.quarkbox.app.data

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import okhttp3.ConnectionPool
import okhttp3.Dispatcher
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.net.URLEncoder
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit
import kotlin.math.abs
import kotlin.math.roundToInt

/**
 * 3-tier HD Poster & Metadata Engine v3 with Cross-Engine Original-Title Fusion,
 * Wildcard Anti-Censorship Mask Matching & Strict Confidence Guard.
 */
class MetadataService(private val store: AppStore) {

    private val http: OkHttpClient = OkHttpClient.Builder()
        .dispatcher(Dispatcher().apply {
            maxRequests = 48
            maxRequestsPerHost = 12
        })
        .connectionPool(ConnectionPool(16, 60, TimeUnit.SECONDS))
        .connectTimeout(8, TimeUnit.SECONDS)
        .readTimeout(12, TimeUnit.SECONDS)
        .followRedirects(true)
        .build()

    private val doubanMutex = Mutex()
    private var doubanInterval = 360L
    @Volatile private var doubanBlockedUntil = 0L
    private var lastDoubanAt = 0L
    private val wmdbMutex = Mutex()
    private var lastWmdbAt = 0L

    private val searchMemo = ConcurrentHashMap<String, List<MetaSearchResult>>()
    private val searchLocks = Array(256) { Mutex() }
    @Volatile private var memoGeneration = 0L

    fun clearSessionMemo() {
        synchronized(searchMemo) {
            memoGeneration++
            searchMemo.clear()
        }
    }

    private val legitTrailingAcronyms = setOf(
        "FA", "TV", "HD", "4K", "2K", "3D", "SP", "OVA", "OAD", "OST", "EX", "DX", "GT", "GX", "II", "III", "IV", "VI", "AI", "VR", "AR", "VIP"
    )

    data class MaskedCjkInfo(
        val demaskedQuery: String,
        val anchoredRegex: Regex,
        val anchorCount: Int
    )

    fun extractMaskedCjk(rawTitle: String): MaskedCjkInfo? {
        val s = stripSeasonSuffix(rawTitle).trim()
        if (!MediaParser.hasCjk(s)) return null
        val tokens = Regex("""[\u4e00-\u9fa5\d]+|[A-Z]{1,3}""").findAll(s).map { it.value }.toList()
        if (tokens.size < 2) return null

        val sbQuery = StringBuilder()
        val sbRegex = StringBuilder("^")
        var maskCount = 0
        var cjkChars = 0
        var anchorCount = 0

        for (i in tokens.indices) {
            val tok = tokens[i]
            val isUpperLetters = tok.all { it in 'A'..'Z' }
            val isTrailing = i == tokens.lastIndex
            val prevIsCjk = i > 0 && MediaParser.hasCjk(tokens[i - 1])
            val nextIsCjk = i + 1 < tokens.size && MediaParser.hasCjk(tokens[i + 1])

            if (isUpperLetters && (prevIsCjk || nextIsCjk) && !(isTrailing && tok in legitTrailingAcronyms)) {
                maskCount++
                val maxSpan = minOf(4, tok.length + 2)
                sbRegex.append(".{0,$maxSpan}")
            } else {
                val normTok = MediaParser.normalizeKey(tok)
                sbQuery.append(tok)
                sbRegex.append(Regex.escape(normTok))
                cjkChars += tok.count { it in '\u4E00'..'\u9FFF' }
                anchorCount += normTok.length
            }
        }
        if (maskCount == 0 || cjkChars < 2 || anchorCount < 2) return null
        sbRegex.append("$")
        val dq = sbQuery.toString().trim()
        if (dq.length < 2) return null
        return MaskedCjkInfo(dq, Regex(sbRegex.toString(), RegexOption.IGNORE_CASE), anchorCount)
    }

    fun matchesWildcardMask(maskedLocalTitle: String, candTitle: String): Boolean {
        val info = extractMaskedCjk(maskedLocalTitle) ?: return false
        val normCand = MediaParser.normalizeKey(stripSeasonSuffix(candTitle))
        if (normCand.length < info.anchorCount + 1) return false
        return info.anchoredRegex.matches(normCand)
    }

    fun expandChineseAlias(raw: String): String {
        var t = raw
        if (t.contains("复联")) t = t.replace("复联", "复仇者联盟")
        if (t.contains("钢炼")) t = t.replace("钢炼", "钢之炼金术师")
        if (t.contains("权游")) t = t.replace("权游", "权力的游戏")
        return t
    }

    fun buildQueryVariants(rawTitle: String, altTitle: String = ""): List<String> {
        val list = ArrayList<String>()
        val seen = HashSet<String>()
        fun add(q: String) {
            val t = Regex("""\s{2,}""").replace(q.trim(' ', '-', '_', '.', ':', '：', '/', '|'), " ")
            if (t.length >= 2 && seen.add(t.lowercase())) list.add(t)
        }

        val baseQ = rawTitle.trim()
        var clean = Regex("""\[[^\]]*]|【[^】]*】|「[^」]*」|『[^』]*』|\([^)]*\)|（[^）]*）""").replace(baseQ, " ")
        clean = Regex(
            """(限定版|加长版|导演剪辑版|未删减版?|重映版|修复版|珍藏版|国英双语|国粤双语|中英双字|特效字幕)""",
            RegexOption.IGNORE_CASE
        ).replace(clean, " ")
        clean = MediaParser.collapseSpacedCjk(Regex("""\s{2,}""").replace(clean, " ").trim())

        extractMaskedCjk(clean)?.let { add(it.demaskedQuery) }
        val expanded = expandChineseAlias(clean)
        if (expanded != clean) add(expanded)
        add(clean)

        Regex("""^([\u4e00-\u9fa5][\u4e00-\u9fa5\d：:·\-\s]{1,32})\s+[A-Za-z]""").find(clean)?.let {
            add(it.groupValues[1])
        }
        val colonIdx = clean.indexOfAny(charArrayOf(':', '：'))
        if (colonIdx > 1) {
            val expColon = expanded.indexOfAny(charArrayOf(':', '：'))
            if (expColon > 1) add(expanded.substring(0, expColon))
            add(clean.substring(0, colonIdx))
            add(expanded.replace(':', ' ').replace('：', ' '))
            add(clean.replace(':', ' ').replace('：', ' '))
        }
        if (altTitle.isNotBlank()) add(altTitle)
        Regex("""([A-Za-z][A-Za-z0-9\s:'\-]{3,})""").find(clean)?.let { m ->
            val en = m.groupValues[1].trim()
            add(en)
            val words = Regex("""[A-Za-z0-9]+""").findAll(en).map { it.value }.toList()
            if (words.size >= 3) {
                val prefix2 = "${words[0]} ${words[1]}"
                if (prefix2.length >= 5) add(prefix2)
            }
        }
        add(baseQ)
        return list
    }

    suspend fun search(query: String, altTitle: String = ""): List<MetaSearchResult> = withContext(Dispatchers.IO) {
        val cfg = store.config
        val tmdbKey = cfg.tmdbApiKey.trim()
        val useTmdb = cfg.preferTmdbScraper && tmdbKey.isNotBlank()
        fun normalized(s: String) = s.trim().lowercase().replace(Regex("""\s+"""), " ")
        val key = listOf(useTmdb, normalized(query), normalized(altTitle),
            if (useTmdb) cfg.tmdbApiBase else "", if (useTmdb) cfg.tmdbImageBase else ""
        ).joinToString("\u0000")
        val generation = memoGeneration
        searchLocks[key.hashCode() and 255].withLock {
            searchMemo[key]?.let { return@withLock it }
            val results = searchVariants(query, altTitle, if (useTmdb) tmdbKey else "", cfg.tmdbApiBase, cfg.tmdbImageBase)
            synchronized(searchMemo) {
                if (generation == memoGeneration && results.isNotEmpty() && System.currentTimeMillis() > doubanBlockedUntil) {
                    if (searchMemo.size >= 500) searchMemo.clear()
                    searchMemo[key] = results
                }
            }
            results
        }
    }

    private suspend fun searchVariants(
        query: String, altTitle: String, tmdbKey: String, apiBase: String, imageBase: String
    ): List<MetaSearchResult> {
        val useTmdb = tmdbKey.isNotEmpty()
        val variants = buildQueryVariants(query, altTitle)
        val collected = ArrayList<MetaSearchResult>()
        val seen = HashSet<String>()

        fun absorb(items: List<MetaSearchResult>) {
            for (r in items) {
                val k = "${r.source}:${r.id}:${MediaParser.normalizeKey(r.title)}"
                if (seen.add(k)) collected.add(r)
            }
        }

        fun hasStrongMatch() = collected.any { titleSimilarity(query, altTitle, it.title, it.originalTitle) >= 0.78 }

        for (q in variants) {
            val needCrossLangEnrich = !MediaParser.hasCjk(q) || altTitle.isNotBlank()

            // Tier 0: TMDB CN Optimizer (v3 API Key / v4 Bearer JWT, zh-CN)
            if (useTmdb) {
                val tmdb = runCatching { searchTmdb(q, tmdbKey, apiBase, imageBase) }.getOrDefault(emptyList())
                absorb(tmdb)
                if (hasStrongMatch()) return collected
            }

            // Start independent requests together, but preserve the original source order
            // and admission rules, including ties between same-title candidates.
            coroutineScope {
                val rexxar = async { searchSource { searchDouban(q) } }
                val suggest = async { searchSource { searchDoubanSuggest(q) } }
                val maoyan = if (needCrossLangEnrich || !hasStrongMatch()) {
                    async { searchSource { searchMaoyan(q) } }
                } else null
                val douban = rexxar.await()
                absorb(douban)
                if (douban.isEmpty() || needCrossLangEnrich || !hasStrongMatch()) {
                    absorb(suggest.await())
                }
                if (douban.isEmpty() || needCrossLangEnrich || !hasStrongMatch()) {
                    absorb(maoyan?.await() ?: searchSource { searchMaoyan(q) })
                }
            }

            crossEnrichOriginalTitles(collected)

            if (hasStrongMatch()) return collected

            // Tier 3: WMDB fallback when earlier tiers returned nothing
            if (collected.isEmpty()) {
                val wmdb = searchSource { searchWmdb(q) }
                absorb(wmdb)
                crossEnrichOriginalTitles(collected)
            }
        }
        return collected
    }

    private suspend inline fun searchSource(block: () -> List<MetaSearchResult>): List<MetaSearchResult> =
        try {
            block()
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            emptyList()
        }

    private fun crossEnrichOriginalTitles(list: MutableList<MetaSearchResult>) {
        val origByTitleYear = HashMap<String, String>()
        val origByTitle = HashMap<String, String>()
        for (r in list) {
            if (r.originalTitle.isBlank()) continue
            val nt = MediaParser.normalizeKey(stripSeasonSuffix(r.title))
            if (nt.isEmpty()) continue
            if (r.year != null) origByTitleYear.putIfAbsent("$nt:${r.year}", r.originalTitle)
            origByTitle.putIfAbsent(nt, r.originalTitle)
        }
        for (i in list.indices) {
            val r = list[i]
            if (r.originalTitle.isNotBlank()) continue
            val nt = MediaParser.normalizeKey(stripSeasonSuffix(r.title))
            if (nt.isEmpty()) continue
            val found = (if (r.year != null) origByTitleYear["$nt:${r.year}"] else null) ?: origByTitle[nt]
            if (!found.isNullOrBlank()) {
                list[i] = r.copy(originalTitle = found)
            }
        }
    }

    private suspend fun waitDoubanSlot(): Boolean {
        while (true) {
            val wait = doubanMutex.withLock {
                val now = System.currentTimeMillis()
                if (doubanBlockedUntil > now) return false
                val remaining = lastDoubanAt + doubanInterval - now
                if (remaining <= 0L) {
                    lastDoubanAt = now
                    return true
                }
                remaining
            }
            // Let in-flight responses change the cooldown while other callers wait.
            delay(wait)
        }
    }

    private suspend fun recordDoubanResponse(res: Response, retry: Boolean = false) = doubanMutex.withLock {
        val now = System.currentTimeMillis()
        if (res.code == 403 || res.code == 429) {
            doubanInterval = 950L
            doubanBlockedUntil = maxOf(doubanBlockedUntil, now + if (retry) 1500L else 20_000L)
        } else if (res.isSuccessful && now >= doubanBlockedUntil) {
            doubanInterval = 360L
            doubanBlockedUntil = 0L
        }
    }

    private fun upgradeDoubanPosterUrl(url: String): String {
        if (url.isBlank()) return ""
        return Regex("""/h/\d+/""").replace(url, "/h/800/")
    }

    /* ==================== TMDB CN Optimizer (Direct Connection) ==================== */

    private fun isTmdbBearer(key: String): Boolean {
        val t = key.trim()
        return t.length > 48 || t.contains('.')
    }

    private fun cleanTmdbBase(base: String): String {
        val t = base.trim().trimEnd('/')
        return t.ifBlank { "https://api.tmdb.org/3" }
    }

    private fun buildTmdbImageUrl(posterPath: String, imageBase: String): String {
        val p = posterPath.trim()
        if (p.isEmpty()) return ""
        if (p.startsWith("http://") || p.startsWith("https://")) return p
        val cleanBase = imageBase.trim().trimEnd('/').ifBlank { "https://image.tmdb.org/t/p/w500" }
        return if (p.startsWith("/")) "$cleanBase$p" else "$cleanBase/$p"
    }

    private fun buildTmdbRequest(url: String, apiKey: String): Request {
        val sep = if (url.contains('?')) '&' else '?'
        val finalUrl = if (!isTmdbBearer(apiKey)) "$url${sep}api_key=${enc(apiKey.trim())}" else url
        val b = Request.Builder()
            .url(finalUrl)
            .header("User-Agent", QuarkClient.WEB_UA)
            .header("Accept", "application/json")
            .get()
        if (isTmdbBearer(apiKey)) {
            b.header("Authorization", "Bearer ${apiKey.trim()}")
        }
        return b.build()
    }

    suspend fun testTmdbConnection(apiKey: String, apiBase: String): Pair<Boolean, String> = withContext(Dispatchers.IO) {
        val key = apiKey.trim()
        if (key.isEmpty()) return@withContext false to "请先填写 TMDB API Key 或 v4 Read Access Token"
        val base = cleanTmdbBase(apiBase)
        runCatching {
            val req = buildTmdbRequest("$base/configuration", key)
            http.newCall(req).execute().use { res ->
                when {
                    res.isSuccessful -> true to "连接成功（TMDB CN 优化直连可用）"
                    res.code == 401 -> false to "鉴权失败（401）：请检查 API Key / Token 是否正确"
                    else -> false to "连接异常（HTTP ${res.code}）"
                }
            }
        }.getOrElse { e ->
            false to "网络不可达：${e.message ?: "请检查网络或 API 反代地址"}"
        }
    }

    private fun searchTmdb(query: String, apiKey: String, apiBase: String, imageBase: String): List<MetaSearchResult> {
        val base = cleanTmdbBase(apiBase)
        val url = "$base/search/multi?language=zh-CN&include_adult=false&query=${enc(query)}"
        val req = buildTmdbRequest(url, apiKey)
        http.newCall(req).execute().use { res ->
            if (!res.isSuccessful) return emptyList()
            val json = JSONObject(res.body?.string().orEmpty())
            val results = json.optJSONArray("results") ?: return emptyList()
            val out = ArrayList<MetaSearchResult>()
            for (i in 0 until results.length()) {
                val it = results.optJSONObject(i) ?: continue
                val mt = it.optString("media_type").lowercase()
                if (mt != "movie" && mt != "tv") continue
                val isTv = mt == "tv"
                val numId = it.optLong("id", 0L)
                if (numId <= 0L) continue
                val title = (if (isTv) it.optString("name") else it.optString("title"))
                    .ifBlank { it.optString("title").ifBlank { it.optString("name") } }.trim()
                if (title.isEmpty()) continue
                val orig = (if (isTv) it.optString("original_name") else it.optString("original_title")).trim()
                val dateStr = if (isTv) it.optString("first_air_date") else it.optString("release_date")
                val year = Regex("""^(\d{4})""").find(dateStr)?.groupValues?.get(1)?.toIntOrNull()
                val img = buildTmdbImageUrl(it.optString("poster_path"), imageBase)
                val rating = (it.optDouble("vote_average", 0.0) * 10.0).roundToInt() / 10.0
                out.add(
                    MetaSearchResult(
                        id = if (isTv) "tmdb-tv-$numId" else "tmdb-movie-$numId",
                        title = title,
                        originalTitle = if (orig.equals(title, ignoreCase = true)) "" else orig,
                        year = year,
                        img = img,
                        isTv = isTv,
                        rating = rating,
                        ratingCount = it.optInt("vote_count", 0),
                        intro = it.optString("overview").trim(),
                        source = "tmdb"
                    )
                )
            }
            return out
        }
    }

    private suspend fun enrichTmdbDetail(r: MetaSearchResult): MetaSearchResult {
        val cfg = store.config
        val apiKey = cfg.tmdbApiKey.trim()
        if (r.source != "tmdb" || apiKey.isEmpty()) return r
        val m = Regex("""^tmdb-(tv|movie)-(\d+)$""").find(r.id) ?: return r
        val endpoint = m.groupValues[1]
        val numId = m.groupValues[2]
        val base = cleanTmdbBase(cfg.tmdbApiBase)
        return runCatching {
            val req = buildTmdbRequest("$base/$endpoint/$numId?language=zh-CN&append_to_response=credits", apiKey)
            http.newCall(req).execute().use { res ->
                if (!res.isSuccessful) return@runCatching r
                val d = JSONObject(res.body?.string().orEmpty())
                val genres = buildList {
                    val arr = d.optJSONArray("genres")
                    if (arr != null) for (i in 0 until arr.length()) {
                        val n = arr.optJSONObject(i)?.optString("name")?.trim().orEmpty()
                        if (n.isNotEmpty()) add(n)
                    }
                }.ifEmpty { r.genres }

                val countries = buildList {
                    val arr = d.optJSONArray("production_countries")
                    if (arr != null) for (i in 0 until arr.length()) {
                        val n = arr.optJSONObject(i)?.optString("name")?.trim().orEmpty()
                        if (n.isNotEmpty()) add(n)
                    }
                    if (isEmpty()) {
                        val oc = d.optJSONArray("origin_country")
                        if (oc != null) for (i in 0 until oc.length()) {
                            val n = oc.optString(i).trim()
                            if (n.isNotEmpty()) add(n)
                        }
                    }
                }.ifEmpty { r.countries }

                val credits = d.optJSONObject("credits")
                val directors = buildList {
                    val created = d.optJSONArray("created_by")
                    if (created != null) for (i in 0 until created.length()) {
                        val n = created.optJSONObject(i)?.optString("name")?.trim().orEmpty()
                        if (n.isNotEmpty() && !contains(n)) add(n)
                    }
                    val crew = credits?.optJSONArray("crew")
                    if (crew != null) for (i in 0 until crew.length()) {
                        val c = crew.optJSONObject(i) ?: continue
                        if (c.optString("job").equals("Director", ignoreCase = true)) {
                            val n = c.optString("name").trim()
                            if (n.isNotEmpty() && !contains(n)) add(n)
                        }
                    }
                }.take(5).ifEmpty { r.directors }

                val actors = buildList {
                    val cast = credits?.optJSONArray("cast")
                    if (cast != null) for (i in 0 until minOf(cast.length(), 8)) {
                        val n = cast.optJSONObject(i)?.optString("name")?.trim().orEmpty()
                        if (n.isNotEmpty()) add(n)
                    }
                }.ifEmpty { r.actors }

                val durations = buildList {
                    val rt = d.optInt("runtime", 0)
                    if (rt > 0) add("${rt}分钟")
                    else {
                        val ert = d.optJSONArray("episode_run_time")
                        val v = if (ert != null && ert.length() > 0) ert.optInt(0, 0) else 0
                        if (v > 0) add("${v}分钟")
                    }
                }.ifEmpty { r.durations }

                val colName = d.optJSONObject("belongs_to_collection")?.optString("name")?.trim().orEmpty()
                val poster = buildTmdbImageUrl(d.optString("poster_path"), cfg.tmdbImageBase).ifBlank { r.img }
                val eps = d.optInt("number_of_episodes", 0).let { if (it > 0) it else r.episodesCount }
                val intro = d.optString("overview").trim().ifBlank { r.intro }
                val orig = (if (r.isTv) d.optString("original_name") else d.optString("original_title")).trim().ifBlank { r.originalTitle }
                r.copy(
                    intro = intro,
                    originalTitle = if (orig.equals(r.title, ignoreCase = true)) "" else orig,
                    img = poster,
                    genres = genres,
                    countries = countries,
                    directors = directors,
                    actors = actors,
                    durations = durations,
                    episodesCount = eps,
                    collectionName = colName.ifBlank { r.collectionName }
                )
            }
        }.getOrDefault(r)
    }

    private suspend fun searchDoubanSuggest(query: String): List<MetaSearchResult> {
        if (!waitDoubanSlot()) return emptyList()
        val url = "https://movie.douban.com/j/subject_suggest?q=${enc(query)}"
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", QuarkClient.WEB_UA)
            .header("Referer", "https://movie.douban.com/")
            .header("Accept", "application/json")
            .get()
            .build()
        http.newCall(req).execute().use { res ->
            recordDoubanResponse(res)
            if (!res.isSuccessful) return emptyList()
            val body = res.body?.string().orEmpty().trim()
            if (!body.startsWith("[")) return emptyList()
            val arr = JSONArray(body)
            val out = ArrayList<MetaSearchResult>()
            for (i in 0 until arr.length()) {
                val it = arr.optJSONObject(i) ?: continue
                val type = it.optString("type").lowercase()
                if (type != "movie" && type != "tv") continue
                val id = it.optString("id").trim()
                val title = it.optString("title").trim()
                if (id.isEmpty() || title.isEmpty()) continue
                val img = it.optString("img").trim().let { u -> if (isPlaceholderPosterUrl(u)) "" else u }
                out.add(
                    MetaSearchResult(
                        id = id,
                        title = title,
                        originalTitle = it.optString("sub_title").trim(),
                        year = it.optString("year").trim().toIntOrNull(),
                        img = img,
                        isTv = type == "tv",
                        source = "douban"
                    )
                )
            }
            return out
        }
    }

    private suspend fun searchDouban(query: String): List<MetaSearchResult> {
        val url = "https://m.douban.com/rexxar/api/v2/search?q=${enc(query)}&count=12"
        for (attempt in 0..1) {
            if (attempt > 0) delay(1500L)
            if (!waitDoubanSlot()) return emptyList()
            val req = Request.Builder()
                .url(url)
                .header("User-Agent", QuarkClient.WEB_UA)
                .header("Referer", "https://m.douban.com/search/")
                .header("Accept", "application/json")
                .get()
                .build()
            http.newCall(req).execute().use { res ->
                recordDoubanResponse(res, retry = attempt == 0)
                if (res.code == 403 || res.code == 429) return@use
                if (!res.isSuccessful) return emptyList()
                val json = JSONObject(res.body?.string().orEmpty())
                val items = json.optJSONObject("subjects")?.optJSONArray("items") ?: JSONArray()
                val out = ArrayList<MetaSearchResult>()
                for (i in 0 until items.length()) {
                    val it = items.optJSONObject(i) ?: continue
                    val tt = it.optString("target_type")
                    if (tt != "movie" && tt != "tv") continue
                    val target = it.optJSONObject("target") ?: continue
                    val rating = target.optJSONObject("rating")
                    val parsedSub = parseCardSubtitle(target.optString("card_subtitle"))
                    out.add(
                        MetaSearchResult(
                            id = target.optString("id"),
                            title = target.optString("title"),
                            year = target.optString("year").toIntOrNull(),
                            img = upgradeDoubanPosterUrl(target.optString("cover_url")),
                            isTv = tt == "tv",
                            rating = rating?.optDouble("value", 0.0) ?: 0.0,
                            ratingCount = rating?.optInt("count", 0) ?: 0,
                            countries = parsedSub.countries,
                            genres = parsedSub.genres,
                            directors = parsedSub.directors,
                            actors = parsedSub.actors,
                            episodesCount = target.optInt("episodes_count", 0),
                            source = "douban"
                        )
                    )
                }
                return out
            }
        }
        return emptyList()
    }

    private suspend fun enrichDoubanDetail(r: MetaSearchResult): MetaSearchResult {
        if (r.source != "douban" || r.id.isBlank()) return r
        if (!waitDoubanSlot()) return r
        return runCatching {
            val endpoint = if (r.isTv) "tv" else "movie"
            val url = "https://m.douban.com/rexxar/api/v2/$endpoint/${enc(r.id)}"
            val req = Request.Builder()
                .url(url)
                .header("User-Agent", QuarkClient.WEB_UA)
                .header("Referer", "https://m.douban.com/movie/subject/${r.id}/")
                .header("Accept", "application/json")
                .get()
                .build()
            http.newCall(req).execute().use { res ->
                recordDoubanResponse(res)
                if (!res.isSuccessful) return@runCatching r
                val d = JSONObject(res.body?.string().orEmpty())
                val intro = d.optString("intro").trim().ifBlank { r.intro }
                val orig = d.optString("original_title").trim().ifBlank { r.originalTitle }
                val largePic = d.optJSONObject("pic")?.optString("large").orEmpty().ifBlank { r.img }
                val genres = d.optJSONArray("genres").toStringList().ifEmpty { r.genres }
                val countries = d.optJSONArray("countries").toStringList().ifEmpty { r.countries }
                val durations = d.optJSONArray("durations").toStringList().ifEmpty { r.durations }
                val eps = d.optInt("episodes_count", 0).let { if (it > 0) it else r.episodesCount }
                val dirs = extractDoubanPeople(d.optJSONArray("directors"), 5).ifEmpty { r.directors }
                val acts = extractDoubanPeople(d.optJSONArray("actors"), 12).ifEmpty { r.actors }
                r.copy(
                    intro = intro,
                    originalTitle = orig,
                    img = largePic,
                    genres = genres,
                    countries = countries,
                    durations = durations,
                    episodesCount = eps,
                    directors = dirs,
                    actors = acts
                )
            }
        }.getOrDefault(r)
    }

    private fun extractDoubanPeople(arr: JSONArray?, max: Int): List<String> {
        if (arr == null) return emptyList()
        return buildList {
            for (i in 0 until arr.length()) {
                val name = arr.optJSONObject(i)?.optString("name")?.trim().orEmpty()
                if (name.isNotEmpty() && size < max) add(name)
            }
        }
    }

    private data class CardSubtitleParts(
        val countries: List<String>,
        val genres: List<String>,
        val directors: List<String>,
        val actors: List<String>
    )

    private fun parseCardSubtitle(card: String): CardSubtitleParts {
        if (card.isBlank()) return CardSubtitleParts(emptyList(), emptyList(), emptyList(), emptyList())
        val parts = card.split(" / ")
        fun splitWords(i: Int) = parts.getOrNull(i)?.split(' ')?.filter { it.isNotBlank() }.orEmpty()
        return CardSubtitleParts(
            countries = splitWords(0),
            genres = splitWords(1),
            directors = splitWords(2),
            actors = splitWords(3)
        )
    }

    private fun searchMaoyan(query: String): List<MetaSearchResult> {
        val url = "https://m.maoyan.com/ajax/search?kw=${enc(query)}&cityId=1&stype=-1"
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", QuarkClient.WEB_UA)
            .header("Referer", "https://m.maoyan.com/")
            .header("Accept", "application/json")
            .get()
            .build()
        http.newCall(req).execute().use { res ->
            if (!res.isSuccessful) return emptyList()
            val json = JSONObject(res.body?.string().orEmpty())
            val list = json.optJSONObject("movies")?.optJSONArray("list") ?: JSONArray()
            val out = ArrayList<MetaSearchResult>()
            for (i in 0 until list.length()) {
                val m = list.optJSONObject(i) ?: continue
                val nm = m.optString("nm").trim()
                if (nm.isEmpty()) continue
                val img = m.optString("img").replace("/w.h/", "/464.644/")
                val rt = m.optString("rt").ifBlank { m.optString("pubDesc") }
                val yr = Regex("""(19|20)\d{2}""").find(rt)?.value?.toIntOrNull()
                val dur = m.optInt("dur", 0)
                val pubDesc = m.optString("pubDesc")
                val isTv = pubDesc.contains("开播") || m.optInt("type", 0) == 2 || Regex("""第[一二三四五六七八九十\d]+季""").containsMatchIn(nm)
                fun splitMeta(s: String, limit: Int = 10) =
                    s.split(',', '，', '/').map { it.trim() }.filter { it.isNotEmpty() }.take(limit)

                out.add(
                    MetaSearchResult(
                        id = "my_${m.optString("id")}",
                        title = nm,
                        originalTitle = m.optString("enm"),
                        year = yr,
                        img = img,
                        isTv = isTv,
                        rating = m.optDouble("sc", 0.0),
                        genres = splitMeta(m.optString("cat")),
                        countries = splitMeta(m.optString("fra")),
                        directors = splitMeta(m.optString("dir"), 5),
                        actors = splitMeta(m.optString("star"), 10),
                        durations = if (dur > 0) listOf("${dur}分钟") else emptyList(),
                        source = "maoyan"
                    )
                )
            }
            return out
        }
    }

    private suspend fun searchWmdb(query: String): List<MetaSearchResult> {
        wmdbMutex.withLock {
            val wait = lastWmdbAt + 3500L - System.currentTimeMillis()
            if (wait > 0L) delay(wait)
            lastWmdbAt = System.currentTimeMillis()
        }

        val url = "https://api.wmdb.tv/api/v1/movie/search?q=${enc(query)}&limit=8"
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", QuarkClient.WEB_UA)
            .header("Referer", "https://wmdb.tv/")
            .get()
            .build()
        http.newCall(req).execute().use { res ->
            if (!res.isSuccessful) return emptyList()
            val txt = res.body?.string().orEmpty().trim()
            val arr = when {
                txt.startsWith("[") -> JSONArray(txt)
                txt.startsWith("{") -> JSONObject(txt).optJSONArray("data") ?: JSONArray()
                else -> JSONArray()
            }
            val out = ArrayList<MetaSearchResult>()
            for (i in 0 until arr.length()) {
                val it = arr.optJSONObject(i) ?: continue
                val data = it.optJSONArray("data")?.optJSONObject(0) ?: continue
                val yr = Regex("""(19|20)\d{2}""").find(it.optString("year"))?.value?.toIntOrNull()
                val dur = it.optInt("duration", 0)
                out.add(
                    MetaSearchResult(
                        id = it.optString("doubanId").ifBlank { it.optString("imdbId") },
                        title = data.optString("name").ifBlank { it.optString("originalName") },
                        originalTitle = it.optString("originalName"),
                        year = yr,
                        img = data.optString("poster"),
                        isTv = it.optString("type") == "TVSeries",
                        rating = it.optDouble("doubanRating", 0.0),
                        ratingCount = it.optInt("doubanVotes", 0),
                        genres = data.optString("genre").split('/').map { s -> s.trim() }.filter { s -> s.isNotEmpty() },
                        countries = data.optString("country").split('/').map { s -> s.trim() }.filter { s -> s.isNotEmpty() },
                        intro = data.optString("description").trim(),
                        directors = flattenWmdbNames(it.optJSONArray("director")),
                        actors = flattenWmdbNames(it.optJSONArray("actor")),
                        durations = if (dur > 0) listOf("${(dur / 60.0).roundToInt()}分钟") else emptyList(),
                        episodesCount = it.optInt("episodes", 0),
                        source = "wmdb"
                    )
                )
            }
            return out
        }
    }

    private fun flattenWmdbNames(arr: JSONArray?): List<String> {
        if (arr == null) return emptyList()
        return buildList {
            for (i in 0 until arr.length()) {
                val inner = arr.optJSONObject(i)?.optJSONArray("data") ?: continue
                for (j in 0 until inner.length()) {
                    val name = inner.optJSONObject(j)?.optString("name")?.trim().orEmpty()
                    if (name.isNotEmpty() && size < 14) add(name)
                }
            }
        }
    }

    /* ==================== Strict Confidence Verification ==================== */

    fun titleSimilarity(localTitle: String, altTitle: String, candTitle: String, candOrig: String): Double {
        val s1 = stripSeasonSuffix(localTitle)
        val localVars = listOf(s1, expandChineseAlias(s1), stripSeasonSuffix(altTitle))
            .filter { it.isNotBlank() }
            .distinct()
        val candVars = listOf(candTitle, candOrig)
            .map { stripSeasonSuffix(it) }
            .filter { it.isNotBlank() }

        var best = 0.0
        for (aRaw in localVars) {
            for (bRaw in candVars) {
                val s = pairSimilarity(aRaw, bRaw)
                if (s > best) best = s
            }
        }
        return best
    }

    private fun pairSimilarity(aRaw: String, bRaw: String): Double {
        val a = MediaParser.normalizeKey(aRaw)
        val b = MediaParser.normalizeKey(bRaw)
        if (a.isEmpty() || b.isEmpty()) return 0.0
        if (a == b) return 1.0

        val aShortAscii = a.length <= 5 && a.all { it in 'a'..'z' || it in '0'..'9' }
        val bShortAscii = b.length <= 5 && b.all { it in 'a'..'z' || it in '0'..'9' }
        if ((aShortAscii && MediaParser.hasCjk(b)) || (bShortAscii && MediaParser.hasCjk(a))) {
            return 0.0
        }

        if (a.contains(b) || b.contains(a)) {
            val ratio = minOf(a.length, b.length).toDouble() / maxOf(a.length, b.length).toDouble()
            return 0.62 + 0.35 * ratio
        }

        if (MediaParser.hasCjk(a) && MediaParser.hasCjk(b)) {
            val short = if (a.length <= b.length) a else b
            val long = if (a.length <= b.length) b else a
            if (short.length >= 3 && isSubsequence(short, long)) {
                val ratio = short.length.toDouble() / long.length.toDouble()
                if (ratio >= 0.45) return 0.55 + 0.35 * ratio
            }
            return diceBigram(a, b)
        }

        val stopWords = setOf("the", "a", "an", "of", "in", "on", "to", "and", "or", "at", "for")
        val wa = Regex("""[a-z0-9]+""").findAll(aRaw.lowercase()).map { it.value }.filter { it !in stopWords }.toSet()
        val wb = Regex("""[a-z0-9]+""").findAll(bRaw.lowercase()).map { it.value }.filter { it !in stopWords }.toSet()
        if (wa.isEmpty() || wb.isEmpty()) return diceBigram(a, b)
        val inter = wa.intersect(wb).size.toDouble()
        val union = wa.union(wb).size.toDouble()
        return if (union > 0.0) inter / union else 0.0
    }

    private fun isSubsequence(short: String, long: String): Boolean {
        var i = 0
        for (c in long) {
            if (i < short.length && c == short[i]) i++
        }
        return i == short.length
    }

    private fun diceBigram(a: String, b: String): Double {
        if (a.length < 2 || b.length < 2) return if (a == b) 1.0 else 0.0
        val bgA = HashMap<String, Int>()
        for (i in 0 until a.length - 1) {
            val g = a.substring(i, i + 2)
            bgA[g] = (bgA[g] ?: 0) + 1
        }
        var overlap = 0
        for (i in 0 until b.length - 1) {
            val g = b.substring(i, i + 2)
            val cnt = bgA[g] ?: 0
            if (cnt > 0) {
                overlap++
                bgA[g] = cnt - 1
            }
        }
        return (2.0 * overlap) / ((a.length - 1) + (b.length - 1))
    }

    fun stripSeasonSuffix(s: String): String =
        Regex("""[\s·:：\-]*(?:第\s*(?:\d{1,2}|[一二三四五六七八九十]+)\s*季|Season\s*\d{1,2}|S0?\d{1,2})$""", RegexOption.IGNORE_CASE)
            .replace(s.trim(), "")
            .trim()

    fun isMetaConsistentWithLocal(item: MediaItem, meta: MediaMeta): Boolean {
        val local = item.rawTitle.ifBlank { item.title }
        if (MediaParser.hasCjk(local) && !MediaParser.hasCjk(meta.title)) {
            val enSim = if (item.altTitle.isNotBlank()) pairSimilarity(item.altTitle, meta.title) else 0.0
            if (enSim < 0.80) return false
        }
        var sim = titleSimilarity(local, item.altTitle, meta.title, meta.originalTitle)
        if (sim < 0.42) {
            val maskOk = matchesWildcardMask(local, meta.title) &&
                item.year != null && meta.year != null && abs(item.year - meta.year) <= 2
            if (!maskOk) return false
            sim = 0.84
        }
        if (item.year != null && meta.year != null && abs(item.year - meta.year) >= 5 && sim < 0.96) {
            return false
        }
        return true
    }

    private fun effectiveSimilarity(item: MediaItem, c: MetaSearchResult, hasConsensus: Boolean): Double {
        val local = item.rawTitle.ifBlank { item.title }
        var sim = titleSimilarity(local, item.altTitle, c.title, c.originalTitle)

        if (sim < 0.80 && matchesWildcardMask(local, c.title)) {
            if (c.isTv == item.isTv && item.year != null && c.year != null && abs(item.year - c.year) <= 1) {
                sim = maxOf(sim, 0.84)
            }
        }

        if (sim < 0.72 && hasConsensus && MediaParser.hasCjk(local) && MediaParser.hasCjk(c.title)) {
            val na = MediaParser.normalizeKey(local)
            val nb = MediaParser.normalizeKey(stripSeasonSuffix(c.title))
            if (c.isTv == item.isTv && item.year != null && c.year != null && item.year == c.year &&
                na.length in 2..8 && abs(na.length - nb.length) <= 1
            ) {
                sim = maxOf(sim, 0.78)
            }
        }
        return sim
    }

    private fun scoreCandidate(item: MediaItem, c: MetaSearchResult, hasConsensus: Boolean): Int {
        val local = item.rawTitle.ifBlank { item.title }
        if (MediaParser.hasCjk(local) && !MediaParser.hasCjk(c.title)) {
            val enSim = if (item.altTitle.isNotBlank()) pairSimilarity(item.altTitle, c.title) else 0.0
            if (enSim < 0.80) return -500
        }

        val sim = effectiveSimilarity(item, c, hasConsensus)
        if (sim < 0.35) return -500

        var sc = (sim * 85.0).roundToInt()
        if (c.isTv == item.isTv) sc += 20 else sc -= 12

        if (item.year != null && c.year != null) {
            val diff = abs(item.year - c.year)
            sc += when {
                diff == 0 -> 35
                diff == 1 -> 18
                diff <= 3 -> 0
                else -> -minOf(45, diff * 6)
            }
        }
        if (c.img.isNotBlank() && !isPlaceholderPosterUrl(c.img)) sc += 6
        if (c.rating > 0) sc += 4
        if (c.source == "tmdb") sc += if (store.config.preferTmdbScraper && store.config.tmdbApiKey.isNotBlank()) 10 else 6
        else if (c.source == "douban") sc += 8
        return sc
    }

    private fun findCrossEngineConsensusKeys(results: List<MetaSearchResult>): Set<String> {
        val doubanKeys = HashSet<String>()
        val maoyanKeys = HashSet<String>()
        for (r in results) {
            val yr = r.year ?: continue
            val k = "${MediaParser.normalizeKey(stripSeasonSuffix(r.title))}:$yr"
            when (r.source) {
                "douban" -> doubanKeys.add(k)
                "maoyan" -> maoyanKeys.add(k)
            }
        }
        return doubanKeys.intersect(maoyanKeys)
    }

    private data class CandidatePick(val candidate: MetaSearchResult?, val score: Int, val sim: Double)

    private fun pickBestCandidate(
        item: MediaItem,
        results: List<MetaSearchResult>,
        consensusKeys: Set<String>
    ): CandidatePick {
        var best: MetaSearchResult? = null
        var bestScore = Int.MIN_VALUE
        var bestSim = 0.0

        val doubanEarliest = HashMap<String, Int>()
        val maoyanLatest = HashMap<String, Int>()
        for (r in results) {
            val yr = r.year ?: continue
            val k = "${MediaParser.normalizeKey(stripSeasonSuffix(r.title))}|${r.isTv}"
            if (r.source == "douban") {
                val prev = doubanEarliest[k]
                if (prev == null || yr < prev) doubanEarliest[k] = yr
            } else if (r.source == "maoyan") {
                val prev = maoyanLatest[k]
                if (prev == null || yr > prev) maoyanLatest[k] = yr
            }
        }

        for (c in results) {
            val ck = if (c.year != null) "${MediaParser.normalizeKey(stripSeasonSuffix(c.title))}:${c.year}" else ""
            val hasConsensus = ck.isNotEmpty() && ck in consensusKeys
            var sc = scoreCandidate(item, c, hasConsensus)
            if (item.year == null && c.year != null && sc > -100) {
                val mk = "${MediaParser.normalizeKey(stripSeasonSuffix(c.title))}|${c.isTv}"
                if (c.source == "douban") {
                    val mMax = maoyanLatest[mk]
                    if (mMax != null && mMax > c.year) sc += 25
                } else if (c.source == "maoyan") {
                    val dMin = doubanEarliest[mk]
                    if (dMin != null && dMin < c.year) sc -= 25
                }
            }
            if (sc > bestScore) {
                bestScore = sc
                best = c
                bestSim = effectiveSimilarity(item, c, hasConsensus)
            }
        }
        return CandidatePick(best, bestScore, bestSim)
    }

    suspend fun matchAndApply(item: MediaItem, fastBatchMode: Boolean = false): MediaItem? {
        val queryTitle = item.rawTitle.ifBlank { item.title }
        val results = search(queryTitle, item.altTitle).toMutableList()
        if (results.isEmpty() && item.altTitle.isNotBlank()) {
            results.addAll(search(item.altTitle))
        }
        if (results.isEmpty()) return null

        val consensusKeys = findCrossEngineConsensusKeys(results)
        var pick = pickBestCandidate(item, results, consensusKeys)

        if ((pick.candidate == null || pick.score < 58 || pick.sim < 0.42) &&
            (!MediaParser.hasCjk(queryTitle) || item.altTitle.isNotBlank())
        ) {
            val toVerify = results.indices
                .filter { results[it].source == "douban" && results[it].originalTitle.isBlank() }
                .sortedBy { idx ->
                    val r = results[idx]
                    val yDiff = if (item.year != null && r.year != null) abs(item.year - r.year) else 50
                    val kindPen = if (r.isTv == item.isTv) 0 else 20
                    yDiff + kindPen
                }
                .take(2)
            for (idx in toVerify) {
                results[idx] = enrichDoubanDetail(results[idx])
            }
            if (toVerify.isNotEmpty()) {
                pick = pickBestCandidate(item, results, consensusKeys)
            }
        }

        val chosen = pick.candidate ?: return null
        if (pick.score < 58 || pick.sim < 0.42) return null

        if (chosen.source == "tmdb") return withContext(Dispatchers.IO) {
            coroutineScope {
                val detail = async { enrichTmdbDetail(chosen) }
                val cover = async { downloadCover(chosen.id, chosen.img) }
                buildMatchedItem(item, detail.await(), chosen.img, cover.await())
            }
        }
        val skipDetail = fastBatchMode && chosen.source == "douban" &&
            chosen.title.isNotBlank() && (chosen.year != null || chosen.rating > 0.0) &&
            chosen.img.isNotBlank() && !isPlaceholderPosterUrl(chosen.img) &&
            (chosen.img.contains("/h/800/") || chosen.img.contains("/l/public/") ||
                chosen.img.contains("/large/") || chosen.img.contains("/raw/"))
        if (skipDetail) return buildMatchedItem(item, chosen, chosen.img)
        return applySearchResult(item, chosen, chosen.img)
    }

    suspend fun applySearchResult(
        item: MediaItem,
        result: MetaSearchResult,
        fallbackImg: String = ""
    ): MediaItem {
        val enriched = when {
            result.source == "tmdb" && (result.actors.isEmpty() || result.intro.isBlank() || result.collectionName.isBlank()) -> enrichTmdbDetail(result)
            result.source == "douban" && result.intro.isBlank() -> enrichDoubanDetail(result)
            else -> result
        }
        return buildMatchedItem(item, enriched, fallbackImg)
    }

    private suspend fun buildMatchedItem(
        item: MediaItem,
        enriched: MetaSearchResult,
        fallbackImg: String,
        prefetchedCover: String = ""
    ): MediaItem {
        val primaryImg = enriched.img.takeUnless { isPlaceholderPosterUrl(it) }.orEmpty()
        val cleanFallback = fallbackImg.takeUnless { isPlaceholderPosterUrl(it) }.orEmpty()
        val localCover = when {
            primaryImg.isBlank() || primaryImg == cleanFallback -> prefetchedCover
            else -> downloadCover(enriched.id, primaryImg).ifBlank { prefetchedCover }
        }.ifBlank {
            downloadCover(enriched.id, cleanFallback)
        }

        val meta = MediaMeta(
            doubanId = enriched.id,
            isTv = enriched.isTv,
            title = enriched.title,
            originalTitle = enriched.originalTitle,
            year = enriched.year ?: item.year,
            rating = enriched.rating,
            ratingCount = enriched.ratingCount,
            genres = enriched.genres,
            countries = enriched.countries,
            intro = enriched.intro,
            coverUrl = primaryImg,
            coverLocal = localCover,
            directors = enriched.directors,
            actors = enriched.actors,
            durations = enriched.durations,
            episodesCount = enriched.episodesCount,
            detailLoaded = enriched.intro.isNotBlank(),
            source = enriched.source,
            collectionName = enriched.collectionName
        )

        val distinctSeasons = item.files.mapNotNull { it.season }.distinct().size
        val displayTitle = if (item.isTv && distinctSeasons >= 2) {
            stripSeasonSuffix(enriched.title).ifBlank { enriched.title }
        } else {
            enriched.title.ifBlank { item.title }
        }

        val refinedCat = when {
            meta.genres.any { it.contains("动画") || it.contains("动漫") } -> "anime"
            meta.genres.any { it.contains("纪录") } -> "documentary"
            meta.genres.any { it.contains("真人秀") || it.contains("脱口秀") || it.contains("综艺") } -> "variety"
            item.category.isNotBlank() -> item.category
            item.isTv -> "tv"
            else -> "movie"
        }

        val prevRemote = item.coverRemote.takeUnless { isPlaceholderPosterUrl(it) }.orEmpty()
        return item.copy(
            title = displayTitle,
            category = refinedCat,
            year = enriched.year ?: item.year,
            coverLocal = localCover.ifBlank { item.coverLocal },
            coverRemote = primaryImg.ifBlank { cleanFallback.ifBlank { prevRemote } },
            meta = meta,
            updatedAt = System.currentTimeMillis()
        )
    }

    internal fun canDownloadCoverOnly(item: MediaItem): Boolean {
        val meta = item.meta ?: return false
        val url = item.coverRemote
        return !item.manualLocked && meta.title.isNotBlank() &&
            (url.startsWith("https://", true) || url.startsWith("http://", true)) &&
            !isPlaceholderPosterUrl(url) && !store.hasLocalCover(item) && isMetaConsistentWithLocal(item, meta)
    }

    suspend fun ensureCoverDownloaded(item: MediaItem): MediaItem? = withContext(Dispatchers.IO) {
        val meta = item.meta ?: return@withContext null
        if (!canDownloadCoverOnly(item)) return@withContext null
        val local = downloadCover(meta.doubanId, item.coverRemote)
        if (local.isBlank()) return@withContext null
        item.copy(coverLocal = local, meta = meta.copy(coverLocal = local), updatedAt = System.currentTimeMillis())
    }

    suspend fun downloadCover(id: String, url: String): String = withContext(Dispatchers.IO) {
        if (url.isBlank() || isPlaceholderPosterUrl(url)) return@withContext ""
        val safeId = Regex("""[^a-zA-Z0-9_-]""").replace(id, "")
        // TMDB detail can supply a different poster after the search image was cached.
        val key = when {
            safeId.isBlank() -> AppStore.sha1Short(url, 16)
            safeId.startsWith("tmdb-") || safeId.startsWith("custom_") -> "${safeId}_${AppStore.sha1Short(url, 16)}"
            else -> safeId
        }
        coverLocks[key.hashCode() and 255].withLock {
            downloadCoverLocked(File(store.coverDir, "$key.jpg"), url)
        }
    }

    private fun downloadCoverLocked(dest: File, url: String): String {
        if (dest.exists()) {
            if (dest.length() > 1500L) {
                val head = runCatching {
                    dest.inputStream().use { inp ->
                        val buf = ByteArray(12)
                        val n = inp.read(buf)
                        if (n >= 4) buf.copyOf(n) else ByteArray(0)
                    }
                }.getOrNull()
                if (head != null && isValidImageHeader(head)) return dest.absolutePath
            }
        }

        return runCatching {
            val reqBuilder = Request.Builder()
                .url(url)
                .header("User-Agent", QuarkClient.WEB_UA)
                .get()
            when {
                url.contains("douban") -> reqBuilder.header("Referer", "https://movie.douban.com/")
                url.contains("pipi.cn") || url.contains("meituan") -> reqBuilder.header("Referer", "https://m.maoyan.com/")
            }
            http.newCall(reqBuilder.build()).execute().use { res ->
                if (!res.isSuccessful) return@runCatching ""
                val bytes = res.body?.bytes() ?: return@runCatching ""
                if (bytes.size <= 1500 || !isValidImageHeader(bytes)) return@runCatching ""
                store.coverDir.mkdirs()
                val tmp = File.createTempFile("poster-", ".tmp", store.coverDir)
                try {
                    tmp.writeBytes(bytes)
                    var ok = tmp.renameTo(dest)
                    if (!ok && dest.exists()) {
                        dest.delete()
                        ok = tmp.renameTo(dest)
                    }
                    if (ok) dest.absolutePath else ""
                } finally {
                    tmp.delete()
                }
            }
        }.getOrDefault("")
    }

    companion object {
        private val coverLocks = Array(256) { Mutex() }

        fun isPlaceholderPosterUrl(url: String): Boolean {
            if (url.isBlank()) return false
            val low = url.lowercase()
            return low.contains("movie_default") ||
                low.contains("tv_default") ||
                low.contains("default_large") ||
                low.contains("default_medium") ||
                low.contains("subject_default")
        }

        fun isValidImageHeader(bytes: ByteArray): Boolean {
            if (bytes.size < 4) return false
            val b0 = bytes[0].toInt() and 0xFF
            val b1 = bytes[1].toInt() and 0xFF
            val b2 = bytes[2].toInt() and 0xFF
            val b3 = bytes[3].toInt() and 0xFF
            if (b0 == 0xFF && b1 == 0xD8) return true // JPEG
            if (b0 == 0x89 && b1 == 0x50 && b2 == 0x4E && b3 == 0x47) return true // PNG
            if (bytes.size >= 12 &&
                b0 == 0x52 && b1 == 0x49 && b2 == 0x46 && b3 == 0x46 &&
                (bytes[8].toInt() and 0xFF) == 0x57 &&
                (bytes[9].toInt() and 0xFF) == 0x45 &&
                (bytes[10].toInt() and 0xFF) == 0x42 &&
                (bytes[11].toInt() and 0xFF) == 0x50
            ) return true // WebP
            return false
        }
    }

    private fun enc(v: String): String = URLEncoder.encode(v, "UTF-8")
}
