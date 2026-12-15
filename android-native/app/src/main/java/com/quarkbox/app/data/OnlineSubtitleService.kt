package com.quarkbox.app.data

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONObject
import java.io.File
import java.net.URLEncoder
import java.util.concurrent.TimeUnit
import kotlin.math.abs

data class OnlineSubtitleCandidate(
    val name: String,
    val url: String,
    val ext: String,
    val language: String,
    val source: String,
    val score: Int = 0,
    val simpleName: String = "",
    val durationSec: Double = 0.0,
    val apiScore: Int = 0
)

data class SubtitleTimelineReport(
    val cueCount: Int = 0,
    val firstCueSec: Double = 0.0,
    val lastCueSec: Double = 0.0,
    val isValid: Boolean = false,
    val probeTimesSec: List<Double> = emptyList()
)

object OnlineSubtitleService {
    private val http = OkHttpClient.Builder()
        .connectTimeout(7, TimeUnit.SECONDS)
        .readTimeout(10, TimeUnit.SECONDS)
        .followRedirects(true)
        .build()

    private val allowedExts = setOf("srt", "ass", "ssa", "vtt")
    private val seqTokenRe = Regex(
        """(?:^|[\s._\-:：\(（\[【])((?:19[6-9]\d|20[0-3]\d)|[2-9]|1\d|(?:II|III|IV|VI|VII|VIII|IX))\b""",
        RegexOption.IGNORE_CASE
    )
    private val explicitYearRe = Regex("""(?:^|[^0-9])(19[2-9]\d|20[0-3]\d)(?:$|[^0-9])""")
    private val releaseGroupRe = Regex("""-([A-Za-z0-9]{2,14})(?:\.[A-Za-z0-9]{2,4})?$""")
    private val knownGroups = setOf(
        "SPARKS", "FGT", "HDH", "WIKI", "CMCT", "FRDS", "CHD", "MTEAM", "NTB", "FLUX", "EVO", "RARBG", "YTS", "SWTYBLZ", "AMIABLE", "GECKOS", "HDBITS"
    )
    private val creditCueRe = Regex(
        """(字幕组|伪射手|仅供学习|禁止|严禁|翻译|校对|时间轴|ragbear|subhd|zimuku|shooter|www\.|\.com|\.cn|\.net)""",
        RegexOption.IGNORE_CASE
    )

    private fun fetchBytes(url: String, ua: String = "", referer: String = "", cookie: String = ""): ByteArray? = runCatching {
        val reqB = Request.Builder()
            .url(url)
            .header("User-Agent", ua.ifBlank { "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36" })
        if (referer.isNotBlank()) reqB.header("Referer", referer)
        if (cookie.isNotBlank()) reqB.header("Cookie", cookie)
        http.newCall(reqB.build()).execute().use { res ->
            if (!res.isSuccessful) return@use null
            res.body?.bytes()?.takeIf { it.isNotEmpty() }
        }
    }.getOrNull()

    fun expandChineseAlias(title: String): String {
        var s = title.trim()
        if (s.isEmpty()) return s
        for ((k, v) in SharedRules.current.chineseAliasMap) {
            if (k.isNotBlank() && v.isNotBlank()) {
                s = s.replace(Regex("""${Regex.escape(k)}(?=[0-9A-Za-z一二三四五六七八\s：:·]|$)"""), v)
            }
        }
        return s
    }

    fun cleanFilenameForSubQuery(fileName: String): String {
        val dot = fileName.lastIndexOf('.')
        var stem = if (dot > 0) fileName.substring(0, dot) else fileName
        stem = stem.replace(Regex("""「[^」]*」|『[^』]*』|\[[^\]]*(?:压制|字幕|音轨|修复|高码|版)[^\]]*\]|【[^】]*】"""), " ")
        stem = stem.replace(Regex("""[._]+"""), " ")
        stem = expandChineseAlias(stem)
        stem = stem.replace(Regex("""\s{2,}"""), " ").trim()
        if (stem.length > 60) {
            stem = stem.replace(
                Regex("""\b(?:x\.?26[45]|h\.?26[45]|hevc|avc|10bit|8bit|dts(?:-?hd)?|truehd|atmos|ddp[\d.]*|aac[\d.]*|flac|bluray|bdrip|remux|web-?dl|webrip)\b.*$""", RegexOption.IGNORE_CASE),
                ""
            ).trim()
        }
        return if (stem.length > 60) stem.substring(0, 60).trim() else stem
    }

    private fun buildSearchQueries(item: MediaItem?, file: MediaFile?): List<String> {
        val queries = ArrayList<String>()
        val seen = HashSet<String>()
        fun add(q: String) {
            val t = expandChineseAlias(q).trim().replace(Regex("""\s{2,}"""), " ")
            if (t.length >= 2 && seen.add(t.lowercase())) queries.add(t)
        }

        val rawName = file?.name.orEmpty()
        val cleanFile = cleanFilenameForSubQuery(rawName)
        val isTv = item?.isTv == true
        val title = item?.title.orEmpty()
        val origTitle = item?.meta?.originalTitle.orEmpty()

        if (isTv && file?.episode != null) {
            val s = (file.season ?: 1).coerceAtLeast(1)
            val e = file.episode
            val epTag = " S${s.toString().padStart(2, '0')}E${e.toString().padStart(2, '0')}"
            if (cleanFile.isNotBlank() && Regex("""[Ss]\d{1,2}\s*[Ee]\d{1,4}""").containsMatchIn(cleanFile)) {
                add(cleanFile)
            }
            if (origTitle.isNotBlank()) add(origTitle + epTag)
            if (title.isNotBlank()) add(title + epTag)
            if (cleanFile.isNotBlank()) add(cleanFile)
        } else {
            if (cleanFile.isNotBlank()) add(cleanFile)
            if (origTitle.isNotBlank()) {
                val yr = item?.year
                if (yr != null && !origTitle.contains(yr.toString())) add("$origTitle $yr")
                add(origTitle)
            }
            if (title.isNotBlank()) {
                val yr = item?.year
                if (yr != null && title.length <= 12 && !title.contains(yr.toString())) add("$title $yr")
                add(title)
            }
        }
        return queries.take(4)
    }

    private fun extractCandSeasonEpisode(name: String): Pair<Int?, Int?>? {
        Regex("""[Ss](\d{1,2})\s*[Ee][Pp]?(\d{1,4})""").find(name)?.let {
            return it.groupValues[1].toIntOrNull() to it.groupValues[2].toIntOrNull()
        }
        Regex("""(?:^|[\s._\-\[\(【])[Ee][Pp]?0*(\d{1,3})(?:$|[\s._\-\]\)】\u4e00-\u9fa5])""").find(name)?.let {
            val ep = it.groupValues[1].toIntOrNull()
            val s = Regex("""(?:^|[\s._\-\[\(])[Ss]0?(\d{1,2})(?:$|[\s._\-\]\)])""").find(name)?.groupValues?.get(1)?.toIntOrNull()
            return s to ep
        }
        Regex("""第\s*0*(\d{1,4})\s*[集话話期]""").find(name)?.let {
            val ep = it.groupValues[1].toIntOrNull()
            val s = Regex("""第\s*0*(\d{1,2})\s*季""").find(name)?.groupValues?.get(1)?.toIntOrNull()
            return s to ep
        }
        return null
    }

    private fun normalizeSubExt(rawExt: String, name: String, url: String): String {
        val e1 = rawExt.trim().trimStart('.').lowercase()
        if (e1 in allowedExts) return e1
        val dotName = name.lastIndexOf('.')
        if (dotName >= 0) {
            val e2 = name.substring(dotName + 1).trim().lowercase()
            if (e2 in allowedExts) return e2
        }
        val cleanUrl = url.substringBefore('?')
        val dotUrl = cleanUrl.lastIndexOf('.')
        if (dotUrl >= 0) {
            val e3 = cleanUrl.substring(dotUrl + 1).trim().lowercase()
            if (e3 in allowedExts) return e3
        }
        return ""
    }

    private fun extractMovieSequelTokens(item: MediaItem?, file: MediaFile?): Set<String> {
        val tokens = HashSet<String>()
        val combined = listOf(
            expandChineseAlias(item?.title.orEmpty()),
            item?.meta?.originalTitle.orEmpty(),
            expandChineseAlias(file?.name.orEmpty())
        ).joinToString(" ")
        for (m in seqTokenRe.findAll(combined)) {
            val t = m.groupValues[1].trim()
            if (t.isBlank()) continue
            if (t == "264" || t == "265" || t == "10" || t == "5" || t == "7" ||
                (t == "4" && Regex("""\b4K\b""", RegexOption.IGNORE_CASE).containsMatchIn(combined) &&
                    !Regex("""(?:复联|复仇者联盟|第?\s*4\s*部|\s4(?:\s|$|：|:))""").containsMatchIn(combined))
            ) continue
            if (Regex("""^(19[6-9]\d|20[0-3]\d)$""").matches(t)) {
                val disp = "${item?.title.orEmpty()} ${item?.meta?.originalTitle.orEmpty()}"
                if (disp.contains(t)) tokens.add(t.lowercase())
            } else {
                tokens.add(t.lowercase())
            }
        }
        item?.year?.let { yr ->
            if (item.title.contains(yr.toString())) tokens.add(yr.toString())
        }
        return tokens
    }

    private fun extractTitleMatchTokens(item: MediaItem?, file: MediaFile?): List<String> {
        val combined = listOf(
            expandChineseAlias(item?.title.orEmpty()),
            item?.altTitle.orEmpty(),
            item?.meta?.originalTitle.orEmpty(),
            cleanFilenameForSubQuery(file?.name.orEmpty())
        ).joinToString(" ").lowercase()
        val skip = setOf("1080p", "2160p", "720p", "x265", "x264", "h264", "h265", "web", "bluray")
        return Regex("""[\u4e00-\u9fa5]{2,}|[a-z0-9]{3,}""")
            .findAll(combined)
            .map { it.value }
            .filter { it !in skip }
            .distinct()
            .toList()
    }

    private fun extractExplicitYears(text: String, titleSkipText: String): List<Int> {
        val out = ArrayList<Int>()
        for (m in explicitYearRe.findAll(text)) {
            val yr = m.groupValues[1].toIntOrNull() ?: continue
            if (titleSkipText.contains(yr.toString())) continue
            if (yr !in out) out.add(yr)
        }
        return out
    }

    private fun extractMoviePartTokens(item: MediaItem?): List<String> {
        val disp = expandChineseAlias(item?.title.orEmpty())
        val pm = Regex("""(?:[：:]|\b(?:新剧场版|剧场版|完结篇|特别篇|终章)\b\s*|\s{1,})(.{2,})$""").find(disp) ?: return emptyList()
        val part = pm.groupValues[1].trim()
        val skip = setOf("完结篇", "剧场版", "新剧场版", "特别篇")
        return Regex("""[\u4e00-\u9fa5]{2,}|[A-Za-z0-9]{4,}""")
            .findAll(part)
            .map { it.value.lowercase() }
            .filter { it !in skip }
            .distinct()
            .toList()
    }

    private fun detectCutTag(s: String): String {
        val lo = s.lowercase()
        if (Regex("""(director'?s[\s._\-]*cut|directors[\s._\-]*cut|导演剪辑|导剪)""").containsMatchIn(lo)) return "directors"
        if (Regex("""(\bextended\b|加长版)""").containsMatchIn(lo)) return "extended"
        if (Regex("""(\bunrated\b|未分级)""").containsMatchIn(lo)) return "unrated"
        if (Regex("""\bimax\b""").containsMatchIn(lo)) return "imax"
        if (Regex("""(final[\s._\-]*cut|终极剪辑)""").containsMatchIn(lo)) return "finalcut"
        return ""
    }

    private fun detectReleaseSource(s: String): String {
        val lo = s.lowercase()
        if (Regex("""(bluray|blu-ray|bdrip|remux|\bbd\b)""").containsMatchIn(lo)) return "bluray"
        if (Regex("""(web-?dl|webrip|\bweb\b)""").containsMatchIn(lo)) return "web"
        if (Regex("""\bhdtv\b""").containsMatchIn(lo)) return "hdtv"
        return ""
    }

    private fun detectReleaseGroup(s: String): String {
        val up = s.uppercase()
        for (g in knownGroups) {
            if (Regex("""(?:^|[^A-Z0-9])$g(?:$|[^A-Z0-9])""").containsMatchIn(up)) return g
        }
        val m = releaseGroupRe.find(s)
        if (m != null) {
            val g = m.groupValues[1].uppercase()
            if (g !in setOf("SRT", "ASS", "SSA", "VTT", "CHS", "CHT", "ENG", "CHN", "SC", "TC")) return g
        }
        return ""
    }

    fun scoreCandidate(
        c: OnlineSubtitleCandidate,
        item: MediaItem?,
        file: MediaFile?,
        videoDurationSec: Double = 0.0
    ): Int {
        if (c.url.isBlank() || c.ext.lowercase() !in allowedExts) return -5000
        var score = 0
        val name = c.name
        val combinedCand = "$name ${c.simpleName}"
        val lowName = combinedCand.lowercase()
        val lang = c.language.lowercase()
        val isTv = item?.isTv == true

        if (c.source == "115云字幕") score += 400

        val rules = SharedRules.current
        if (videoDurationSec > 180.0 && c.durationSec > 30.0) {
            if (c.durationSec > videoDurationSec + rules.maxRuntimeOverSec || c.durationSec < videoDurationSec * rules.minRuntimeRatio) {
                return -2000
            }
        }

        if (isTv && file?.episode != null) {
            val targetEp = file.episode
            val targetSeason = (file.season ?: 1).coerceAtLeast(1)
            val se = extractCandSeasonEpisode(name)
            if (se != null) {
                val candSeason = se.first
                val candEp = se.second
                if (candEp != null && candEp != targetEp) return -2000
                if (candSeason != null && candSeason != targetSeason) return -2000
                score += if (candSeason == targetSeason && candEp == targetEp) 600
                else if (candEp == targetEp) if (targetSeason == 1) 380 else 280
                else 0
            } else {
                score -= 220
            }
        } else {
            val itemYear = item?.year
            if (itemYear != null) {
                val titleWords = "${item.title} ${item.meta?.originalTitle.orEmpty()}"
                val candYears = extractExplicitYears(combinedCand, titleWords)
                if (candYears.isNotEmpty()) {
                    val exactYr = itemYear in candYears
                    val closeYr = candYears.any { abs(it - itemYear) <= 1 }
                    if (!exactYr && !closeYr) return -2000
                    if (exactYr) score += SharedRules.current.exactYearBonus
                }
            }

            val orig = item?.meta?.originalTitle.orEmpty()
            val genericOrigWords = setOf("blade", "runner", "avengers", "resident", "fullmetal", "alchemist")
            val seqTokens = extractMovieSequelTokens(item, file)
            if (seqTokens.isNotEmpty()) {
                val matchedSeq = seqTokens.any { st ->
                    Regex("""(?:^|[^0-9A-Za-z])${Regex.escape(st)}(?:$|[^0-9A-Za-z])""", RegexOption.IGNORE_CASE).containsMatchIn(combinedCand)
                }
                val hasOrigKeyword = if (orig.isNotBlank()) {
                    Regex("""[a-z]{5,}""").findAll(orig.lowercase())
                        .map { it.value }
                        .filter { it !in genericOrigWords }
                        .any { lowName.contains(it) }
                } else false
                score += when {
                    matchedSeq -> 320
                    hasOrigKeyword -> 160
                    else -> -550
                }
            }

            val partTokens = extractMoviePartTokens(item)
            if (partTokens.isNotEmpty() && c.source != "115云字幕") {
                val matchedPart = partTokens.any { lowName.contains(it) }
                val matchedOrigWord = if (orig.isNotBlank()) {
                    Regex("""[a-z]{5,}""").findAll(orig.lowercase())
                        .map { it.value }
                        .filter { it !in genericOrigWords }
                        .any { lowName.contains(it) }
                } else false
                val matchedItemYear = itemYear != null && combinedCand.contains(itemYear.toString())
                if (!matchedPart && !matchedOrigWord && !matchedItemYear) return -2000
                if (matchedPart || matchedOrigWord) score += 140
            }
        }

        val fileRaw = "${file?.name.orEmpty()} ${item?.title.orEmpty()}"
        val fileCut = detectCutTag(fileRaw)
        val candCut = detectCutTag(combinedCand)
        if (fileCut.isNotEmpty()) {
            if (candCut == fileCut) score += 200
            else if (candCut.isNotEmpty()) score -= 350
        } else if (candCut.isNotEmpty()) {
            score -= 250
        }

        if (Regex("""(\bcam\b|\bhdcam\b|\bts\b|\bhdts\b|\btc\b|\bhdtc\b|[\s._\-\[]hc[\s._\-\]]|\bhdrip\b|\bdvdscr\b|\bscr\b|枪版|抢先|韩版|试看)""").containsMatchIn(lowName)) {
            score -= 450
        }

        val fileSrc = detectReleaseSource(fileRaw)
        val candSrc = detectReleaseSource(combinedCand)
        if (fileSrc.isNotEmpty()) {
            if (candSrc == fileSrc) score += 160
            else if (candSrc.isNotEmpty()) score -= 60
        } else if (candSrc == "bluray" || candSrc == "web") {
            score += 90
        }

        val fileGrp = detectReleaseGroup(file?.name.orEmpty())
        val candGrp = detectReleaseGroup(name)
        if (fileGrp.isNotEmpty() && candGrp.equals(fileGrp, ignoreCase = true)) {
            score += 240
        }

        val matchTokens = extractTitleMatchTokens(item, file)
        val tokenHits = matchTokens.count { lowName.contains(it) }
        score += minOf(200, tokenHits * 45)
        if (matchTokens.isNotEmpty() && tokenHits == 0 && c.source != "115云字幕") {
            score -= 260
        }

        val langText = "$lang $lowName"
        val hasCjkLang = Regex("""(双语|中英|简英|繁英|chs.?eng|chs&eng|简|繁|中|zh|chi|chs|cht|sc|tc)""").containsMatchIn(langText)
        val isBilingual = Regex("""(双语|中英|简英|繁英|chs.?eng|chs&eng)""").containsMatchIn(langText)
        val isSimp = Regex("""(简体|简中|chs|\bsc\b)""").containsMatchIn(langText)
        val isTrad = Regex("""(繁体|繁中|cht|\btc\b)""").containsMatchIn(langText)
        val isEng = Regex("""(\beng\b|english|英文)""").containsMatchIn(langText)

        score += when {
            isBilingual -> 240
            isSimp -> 200
            Regex("""(中文|中字|zh|chi)""").containsMatchIn(langText) -> 180
            isTrad -> 140
            isEng && !hasCjkLang -> 30
            !hasCjkLang -> -40
            else -> 0
        }

        score += when (c.ext.lowercase()) {
            "ass", "ssa" -> 20
            "srt" -> 15
            else -> 0
        }
        if (c.apiScore > 0) score += minOf(100, c.apiScore)
        return score
    }

    private fun applyDurationConsensusClustering(candidates: MutableList<OnlineSubtitleCandidate>) {
        val withDur = candidates.filter { it.durationSec > 30.0 }
        if (withDur.size < 2) return
        val rules = SharedRules.current
        var bestMedian = 0.0
        var bestCount = 0
        for (c in withDur) {
            val matches = withDur.filter { abs(it.durationSec - c.durationSec) <= rules.clusterTightSec }
            if (matches.size > bestCount) {
                bestCount = matches.size
                bestMedian = matches.sumOf { it.durationSec } / matches.size
            }
        }
        if (bestCount < 2) return
        for (i in candidates.indices) {
            val c = candidates[i]
            if (c.durationSec <= 30.0) continue
            val diff = abs(c.durationSec - bestMedian)
            val delta = when {
                diff <= rules.clusterTightSec -> rules.clusterTightBonus
                diff <= rules.clusterWideSec -> rules.clusterWideBonus
                bestCount >= 3 && diff > rules.outlierSec -> -rules.outlierPenalty
                else -> 0
            }
            if (delta != 0) candidates[i] = c.copy(score = c.score + delta)
        }
    }

    suspend fun search(
        item: MediaItem?,
        file: MediaFile?,
        net115: Netdisk115Client? = null,
        videoDurationSec: Double = 0.0
    ): List<OnlineSubtitleCandidate> = withContext(Dispatchers.IO) {
        val raw = ArrayList<OnlineSubtitleCandidate>()

        // 1. 115 authenticated movie/episode smart subtitles
        if (file?.provider.equals("115", ignoreCase = true) && net115 != null && net115.hasAuth()) {
            val fid = file?.pickCode?.ifBlank { file.fid } ?: file?.fid.orEmpty()
            if (fid.isNotBlank()) {
                val u115 = "https://webapi.115.com/movies/subtitle?pickcode=${URLEncoder.encode(fid, "UTF-8")}"
                fetchBytes(u115, Netdisk115Client.UA_115_BROWSER, Netdisk115Client.REFERER_115, net115.cookie)?.let { bytes ->
                    runCatching {
                        val json = JSONObject(String(bytes, Charsets.UTF_8))
                        val arr = json.optJSONArray("data")
                        if (arr != null) {
                            for (i in 0 until arr.length()) {
                                val o = arr.optJSONObject(i) ?: continue
                                val url = o.optString("url")
                                val name = o.optString("name").ifBlank { o.optString("file_name").ifBlank { o.optString("title") } }
                                val ext = normalizeSubExt(o.optString("ext"), name, url)
                                if (url.isBlank() || ext.isBlank()) continue
                                val lang = o.optString("lang_desc").ifBlank { o.optString("language").ifBlank { "115云字幕" } }
                                raw.add(OnlineSubtitleCandidate(name.ifBlank { "115字幕.$ext" }, url, ext, lang, "115云字幕"))
                            }
                        }
                    }
                }
            }
        }

        // 2. Thunder public subtitle index
        val queries = buildSearchQueries(item, file)
        for (q in queries) {
            val apiUrl = "https://api-shoulei-ssl.xunlei.com/oracle/subtitle?name=${URLEncoder.encode(q, "UTF-8")}"
            fetchBytes(apiUrl)?.let { bytes ->
                runCatching {
                    val json = JSONObject(String(bytes, Charsets.UTF_8))
                    val arr = json.optJSONArray("data")
                    if (arr != null) {
                        for (i in 0 until arr.length()) {
                            val o = arr.optJSONObject(i) ?: continue
                            val url = o.optString("url")
                            val name = o.optString("name")
                            val simpleName = o.optString("simple_name")
                            val ext = normalizeSubExt(o.optString("ext"), name, url)
                            if (url.isBlank() || ext.isBlank()) continue
                            val durMs = o.optLong("duration", 0L)
                            val apiSc = o.optInt("score", 0) + o.optInt("fingerprintf_score", 0)
                            val langArr = o.optJSONArray("languages")
                            val langs = ArrayList<String>()
                            if (langArr != null) {
                                for (li in 0 until langArr.length()) {
                                    val ls = langArr.optString(li).trim()
                                    if (ls.isNotBlank()) langs.add(ls)
                                }
                            }
                            raw.add(
                                OnlineSubtitleCandidate(
                                    name = name.ifBlank { "在线字幕.$ext" },
                                    url = url,
                                    ext = ext,
                                    language = langs.joinToString("/").ifBlank { "在线" },
                                    source = "迅雷字幕",
                                    simpleName = simpleName,
                                    durationSec = if (durMs > 0L) durMs / 1000.0 else 0.0,
                                    apiScore = apiSc
                                )
                            )
                        }
                    }
                }
            }
        }

        val byUrl = LinkedHashMap<String, OnlineSubtitleCandidate>()
        for (c in raw) {
            val sc = scoreCandidate(c, item, file, videoDurationSec)
            if (sc < -100) continue
            val key = c.url.lowercase()
            val prev = byUrl[key]
            if (prev == null || sc > prev.score) {
                byUrl[key] = c.copy(score = sc)
            }
        }
        val list = byUrl.values.toMutableList()
        applyDurationConsensusClustering(list)
        list.sortedByDescending { it.score }.take(15)
    }

    private fun looksLikeValidSubtitleText(text: String): Boolean {
        if (text.isBlank() || text.length < 16) return false
        val head = if (text.length > 2048) text.substring(0, 2048) else text
        val low = head.trimStart().lowercase()
        if (low.startsWith("<html") || low.startsWith("<!doctype") || low.startsWith("{")) return false
        if (text.contains("-->") || text.contains("Dialogue:") || text.contains("[Script Info]")) return true
        return Regex("""\d{1,2}:\d{2}:\d{2}[,.]\d{2,3}""").containsMatchIn(head)
    }

    fun inspectSubtitleTimeline(cues: List<SubtitleCue>, videoDurationSec: Double = 0.0): SubtitleTimelineReport {
        if (cues.isEmpty()) return SubtitleTimelineReport()
        val minSec = cues.minOf { it.startMs } / 1000.0
        val maxSec = cues.maxOf { it.endMs } / 1000.0
        var durOk = true
        if (videoDurationSec > 180.0) {
            if (maxSec > videoDurationSec + 90.0 || maxSec < videoDurationSec * 0.50) durOk = false
        }
        val probes = ArrayList<Double>()
        var lastPicked = -999.0
        for (c in cues) {
            val st = c.startMs / 1000.0
            if (st < 10.0) continue
            if (creditCueRe.containsMatchIn(c.text)) continue
            val mid = (st + minOf(c.endMs / 1000.0, st + 6.0)) * 0.5
            if (mid - lastPicked >= 4.0) {
                probes.add(mid)
                lastPicked = mid
                if (probes.size >= 6) break
            }
        }
        return SubtitleTimelineReport(
            cueCount = cues.size,
            firstCueSec = minSec,
            lastCueSec = maxSec,
            isValid = cues.size >= 10 && durOk,
            probeTimesSec = probes
        )
    }

    suspend fun downloadToLocal(
        store: AppStore,
        sub: OnlineSubtitleCandidate,
        videoDurationSec: Double = 0.0
    ): File? = withContext(Dispatchers.IO) {
        if (sub.url.isBlank()) return@withContext null
        val cacheKey = "online_${AppStore.sha1Short(sub.url, 16)}"
        val ext = sub.ext.ifBlank { "srt" }
        val fileName = if (sub.name.contains('.')) sub.name else "${sub.name}.$ext"
        store.getCachedSubtitleFile(cacheKey, fileName)?.let { cached ->
            val parsed = runCatching { SubtitleDecoder.parseCues(cached.readText(Charsets.UTF_8), ext) }.getOrNull().orEmpty()
            if (inspectSubtitleTimeline(parsed, videoDurationSec).isValid) return@withContext cached
            return@withContext null
        }

        val bytes = fetchBytes(sub.url) ?: return@withContext null
        if (bytes.size < 16) return@withContext null
        val decoded = SubtitleDecoder.decodeBytes(bytes)
        if (!looksLikeValidSubtitleText(decoded)) return@withContext null
        val parsed = SubtitleDecoder.parseCues(decoded, ext)
        if (!inspectSubtitleTimeline(parsed, videoDurationSec).isValid) return@withContext null
        store.saveSubtitleUtf8(cacheKey, fileName, bytes)
    }
}
