package com.quarkbox.app.data

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.Cookie
import okhttp3.CookieJar
import okhttp3.FormBody
import okhttp3.HttpUrl
import okhttp3.HttpUrl.Companion.toHttpUrl
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.concurrent.TimeUnit

class BaiduAuthException(message: String) : Exception(message)

/**
 * Native Baidu Netdisk (百度网盘) client:
 *  - QR login (Baidu App scan) + manual Cookie login (BDUSS / STOKEN)
 *  - Directory listing via /api/list
 *  - Original direct streaming (/api/filemetas + 302 redirect probe) + cloud HLS (/api/streaming)
 *  - Cloud subtitle downloading
 */
class BaiduClient(private val store: AppStore) {

    companion object {
        const val UA_WEB =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36"
        const val UA_BAIDU_DOWNLOAD = "netdisk;P2SP;3.0.0.8"
        const val REFERER_BAIDU = "https://pan.baidu.com/disk/home"
        const val ORIGIN_BAIDU = "https://pan.baidu.com"
        private const val APP_ID = "250528"
        private const val WEB_BASE = "https://pan.baidu.com"
        private const val PASSPORT_BASE = "https://passport.baidu.com"
    }

    /** Simple in-memory cookie jar used during QR login handshake to capture BDUSS & STOKEN. */
    private class MemoryCookieJar : CookieJar {
        private val jar = LinkedHashMap<String, String>()

        override fun saveFromResponse(url: HttpUrl, cookies: List<Cookie>) {
            for (c in cookies) {
                if (c.name.isNotBlank() && c.value.isNotBlank()) jar[c.name] = c.value
            }
        }

        override fun loadForRequest(url: HttpUrl): List<Cookie> =
            jar.entries.mapNotNull { (name, value) ->
                runCatching {
                    Cookie.Builder()
                        .name(name)
                        .value(value)
                        .hostOnlyDomain(url.host)
                        .path("/")
                        .build()
                }.getOrNull()
            }

        fun asHeader(): String = jar.entries.joinToString("; ") { "${it.key}=${it.value}" }

        fun clear() = jar.clear()
    }

    val httpClient: OkHttpClient = OkHttpClient.Builder()
        .connectTimeout(15, TimeUnit.SECONDS)
        .readTimeout(35, TimeUnit.SECONDS)
        .writeTimeout(20, TimeUnit.SECONDS)
        .followRedirects(true)
        .followSslRedirects(true)
        .build()

    @Volatile
    var cookie: String = normalizeCookie(store.config.cookiesBaidu)
        private set

    private val cacheLock = Any()
    private val streamCache = HashMap<String, PlayStreamInfo>()
    private val dlinkCache = HashMap<String, Pair<String, Long>>()

    fun hasAuth(): Boolean = hasEssentialBaiduCookies(cookie)

    fun setCookie(raw: String, persist: Boolean = true) {
        cookie = normalizeCookie(raw)
        synchronized(cacheLock) {
            streamCache.clear()
            dlinkCache.clear()
        }
        if (persist) {
            store.updateConfig { it.copy(cookiesBaidu = cookie) }
        }
    }

    fun clearAuth() {
        cookie = ""
        synchronized(cacheLock) {
            streamCache.clear()
            dlinkCache.clear()
        }
        store.updateConfig {
            it.copy(
                cookiesBaidu = "",
                userBaidu = null,
                memberBaidu = null,
                scanRoots = it.scanRoots.filter { r -> !r.provider.equals("baidu", ignoreCase = true) }
            )
        }
    }

    fun playerHeaders(variant: VideoVariant? = null): Map<String, String> = mapOf(
        "User-Agent" to (variant?.userAgent?.takeIf { it.isNotBlank() } ?: UA_BAIDU_DOWNLOAD),
        "Referer" to (variant?.referer?.takeIf { it.isNotBlank() } ?: REFERER_BAIDU),
        "Origin" to ORIGIN_BAIDU,
        "Cookie" to (variant?.cookie?.takeIf { it.isNotBlank() } ?: cookie)
    )

    /* ==================== QR Code Login (Baidu App) ==================== */

    suspend fun startQrLogin(): QrBaiduSessionInfo = withContext(Dispatchers.IO) {
        val gid = "BAIDU_QR_" + System.currentTimeMillis().toString()
        val tt = (System.currentTimeMillis() / 1000L).toString()
        val url = "$PASSPORT_BASE/v2/api/getqrcode".toHttpUrl().newBuilder()
            .addQueryParameter("lp", "pc")
            .addQueryParameter("qrloginfrom", "pc")
            .addQueryParameter("gid", gid)
            .addQueryParameter("apiver", "v3")
            .addQueryParameter("tt", tt)
            .build()
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", UA_WEB)
            .header("Referer", "$PASSPORT_BASE/")
            .get()
            .build()
        httpClient.newCall(req).execute().use { resp ->
            val body = resp.body?.string().orEmpty()
            val root = runCatching { JSONObject(body) }.getOrNull()
                ?: throw Exception("百度二维码获取失败")
            val errno = root.optInt("errno", 0)
            if (errno != 0) {
                throw Exception(root.optString("errmsg").ifBlank { "百度二维码获取失败 ($errno)" })
            }
            val sign = root.optString("sign")
            val imgUrl = root.optString("imgurl")
            if (sign.isBlank()) throw Exception("百度二维码数据不完整")
            val qrImageUrl = if (imgUrl.startsWith("http")) imgUrl
            else "$PASSPORT_BASE/v2/api/qrcode?sign=${java.net.URLEncoder.encode(sign, "UTF-8")}&lp=pc&qrloginfrom=pc"
            QrBaiduSessionInfo(
                sign = sign,
                gid = gid,
                qrImageUrl = qrImageUrl,
                qrUrl = "$PASSPORT_BASE/v2/api/qrcode?sign=$sign",
                expiresAt = System.currentTimeMillis() + 5 * 60 * 1000L
            )
        }
    }

    suspend fun fetchQrImageBytes(imgUrl: String): ByteArray? = withContext(Dispatchers.IO) {
        if (imgUrl.isBlank()) return@withContext null
        runCatching {
            val req = Request.Builder()
                .url(imgUrl)
                .header("User-Agent", UA_WEB)
                .header("Referer", "$PASSPORT_BASE/")
                .get()
                .build()
            httpClient.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) null else resp.body?.bytes()
            }
        }.getOrNull()
    }

    suspend fun pollQrLogin(session: QrBaiduSessionInfo): QrPollResult = withContext(Dispatchers.IO) {
        val url = "$PASSPORT_BASE/channel/unicast".toHttpUrl().newBuilder()
            .addQueryParameter("channel_id", session.sign)
            .addQueryParameter("gid", session.gid)
            .addQueryParameter("_", System.currentTimeMillis().toString())
            .build()
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", UA_WEB)
            .header("Referer", "$PASSPORT_BASE/")
            .get()
            .build()
        httpClient.newCall(req).execute().use { resp ->
            val text = resp.body?.string().orEmpty()
            val root = runCatching { JSONObject(text) }.getOrNull()
                ?: return@withContext QrPollResult("waiting", "等待手机百度 App 扫码…")
            val errno = root.optInt("errno", 0)
            if (errno != 0) {
                return@withContext QrPollResult("expired", root.optString("errmsg").ifBlank { "二维码已过期，请点击刷新" })
            }
            val channelV = root.optString("channel_v", "")
            val vObj = runCatching { JSONObject(channelV) }.getOrNull()
            val status = vObj?.optInt("status", 0) ?: 0
            when (status) {
                0 -> QrPollResult("waiting", "请打开手机「百度网盘 App」扫一扫")
                1 -> {
                    val bduss = vObj?.optString("v", "").orEmpty().ifBlank { vObj?.optString("bduss", "").orEmpty() }
                    if (bduss.isBlank()) QrPollResult("waiting", "已扫码，请在百度 App 中点击「确认登录」")
                    else {
                        val ok = completeQrLogin(bduss)
                        if (!ok) return@withContext QrPollResult("failed", "百度登录凭据交换失败，请重试")
                        runCatching { validateAndSave() }
                        QrPollResult("success", "百度网盘登录成功！")
                    }
                }
                2 -> {
                    val bduss = vObj?.optString("v", "").orEmpty().ifBlank { vObj?.optString("bduss", "").orEmpty() }
                    if (bduss.isBlank()) return@withContext QrPollResult("waiting", "已确认，正在同步登录状态…")
                    val ok = completeQrLogin(bduss)
                    if (!ok) return@withContext QrPollResult("failed", "百度登录凭据交换失败，请重试")
                    runCatching { validateAndSave() }
                    QrPollResult("success", "百度网盘登录成功！")
                }
                else -> QrPollResult("waiting", "等待扫码确认…")
            }
        }
    }

    /**
     * Exchanges the QR `bduss` via /v2/api/qrbdusslogin, then visits pan.baidu.com/disk/home with a shared
     * cookie jar to collect BDUSS & STOKEN before validating and persisting.
     */
    private suspend fun completeQrLogin(bduss: String): Boolean {
        val jar = MemoryCookieJar()
        val setCookies = ArrayList<String>()
        val jarClient = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(25, TimeUnit.SECONDS)
            .followRedirects(true)
            .followSslRedirects(true)
            .cookieJar(jar)
            .build()

        val v = (System.currentTimeMillis() / 1000L).toString()
        val loginUrl = "$PASSPORT_BASE/v2/api/qrbdusslogin".toHttpUrl().newBuilder()
            .addQueryParameter("bduss", bduss)
            .addQueryParameter("v", v)
            .addQueryParameter("apiver", "v3")
            .addQueryParameter("tpl", "netdisk")
            .addQueryParameter("appname", "netdisk")
            .addQueryParameter("longterm", "0")
            .build()
        val loginReq = Request.Builder()
            .url(loginUrl)
            .header("User-Agent", UA_WEB)
            .header("Referer", "$PASSPORT_BASE/")
            .get()
            .build()
        runCatching {
            jarClient.newCall(loginReq).execute().use { resp ->
                setCookies.addAll(resp.headers("Set-Cookie"))
                if (!resp.isSuccessful) {
                    throw BaiduAuthException("百度扫码登录失败 (${resp.code})")
                }
                val body = resp.body?.string().orEmpty()
                val root = runCatching { JSONObject(body) }.getOrNull()
                    ?: throw BaiduAuthException("百度扫码登录返回异常")
                val code = root.optInt("code", 0)
                if (code != 0) {
                    val msg = root.optString("msg", "").orEmpty()
                    throw BaiduAuthException(msg.ifBlank { "百度扫码登录失败 ($code)" })
                }
            }
        }.onFailure { return false }

        // Visit pan home to obtain STOKEN (and refresh BDUSS) through the shared cookie jar.
        runCatching {
            val homeReq = Request.Builder()
                .url("$WEB_BASE/disk/home")
                .header("User-Agent", UA_WEB)
                .header("Referer", "$WEB_BASE/")
                .get()
                .build()
            jarClient.newCall(homeReq).execute().use { resp ->
                setCookies.addAll(resp.headers("Set-Cookie"))
                // Drain body so redirects + Set-Cookie headers are fully captured by the jar.
                resp.body?.bytes()
            }
        }

        val merged = mergeCookies(jar.asHeader(), setCookies)
        if (!hasEssentialBaiduCookies(merged)) return false
        setCookie(merged, persist = true)
        return true
    }

    /* ==================== Auth Validation & Space Info ==================== */

    suspend fun validateAndSave(): Pair<QuarkUser, QuarkMember> = withContext(Dispatchers.IO) {
        if (!hasAuth()) throw BaiduAuthException("请先登录百度网盘账号（Cookie 需包含 BDUSS）")

        var nickname = "百度用户"
        var avatar = ""
        var memberType = ""
        var totalCap = 0L
        var usedCap = 0L

        // 1. Login status
        val loginUrl = "$WEB_BASE/api/loginStatus".toHttpUrl().newBuilder()
            .addQueryParameter("clienttype", "0")
            .addQueryParameter("app_id", APP_ID)
            .addQueryParameter("web", "1")
            .build()
        val loginReq = Request.Builder()
            .url(loginUrl)
            .header("User-Agent", UA_WEB)
            .header("Referer", REFERER_BAIDU)
            .header("Cookie", cookie)
            .get()
            .build()
        httpClient.newCall(loginReq).execute().use { resp ->
            val root = runCatching { JSONObject(resp.body?.string().orEmpty()) }.getOrNull()
            val errno = root?.optInt("errno", 0) ?: 0
            val loginInfo = root?.optJSONObject("login_info")
            val isLogin = root?.optBoolean("is_login", false) ?: false
            if (errno != 0 || (!isLogin && loginInfo == null)) {
                throw BaiduAuthException("百度登录已失效或 Cookie 无效，请重新登录")
            }
        }

        // 2. User info via xpan nas uinfo
        runCatching {
            val uinfoUrl = "$WEB_BASE/rest/2.0/xpan/nas".toHttpUrl().newBuilder()
                .addQueryParameter("method", "uinfo")
                .addQueryParameter("clienttype", "0")
                .addQueryParameter("app_id", APP_ID)
                .addQueryParameter("web", "1")
                .build()
            val req = Request.Builder()
                .url(uinfoUrl)
                .header("User-Agent", UA_WEB)
                .header("Referer", REFERER_BAIDU)
                .header("Cookie", cookie)
                .get()
                .build()
            httpClient.newCall(req).execute().use { resp ->
                val root = runCatching { JSONObject(resp.body?.string().orEmpty()) }.getOrNull() ?: return@use
                if (root.optInt("errno", 0) == 0) {
                    nickname = root.optString("baidu_name").ifBlank {
                        root.optString("netdisk_name").ifBlank { root.optString("uk", nickname) }
                    }
                    avatar = root.optString("avatar_url")
                    if (root.optInt("vip_type", 0) > 0 || root.optInt("is_vip", 0) > 0) {
                        memberType = "百度网盘 VIP"
                    }
                }
            }
        }

        // 3. Quota info
        runCatching {
            val quotaUrl = "$WEB_BASE/api/quota".toHttpUrl().newBuilder()
                .addQueryParameter("clienttype", "0")
                .addQueryParameter("app_id", APP_ID)
                .addQueryParameter("web", "1")
                .build()
            val req = Request.Builder()
                .url(quotaUrl)
                .header("User-Agent", UA_WEB)
                .header("Referer", REFERER_BAIDU)
                .header("Cookie", cookie)
                .get()
                .build()
            httpClient.newCall(req).execute().use { resp ->
                val root = runCatching { JSONObject(resp.body?.string().orEmpty()) }.getOrNull() ?: return@use
                if (root.optInt("errno", 0) == 0) {
                    totalCap = root.optLong("total", 0L)
                    usedCap = root.optLong("used", 0L)
                }
            }
        }

        val user = QuarkUser(nickname = nickname, avatar = avatar, memberType = memberType)
        val member = QuarkMember(memberType = memberType, totalCapacity = totalCap, useCapacity = usedCap)
        store.updateConfig { it.copy(cookiesBaidu = cookie, userBaidu = user, memberBaidu = member) }
        user to member
    }

    /* ==================== Directory Listing ==================== */

    suspend fun listDir(dirPath: String = "/"): List<QuarkFileEntry> = withContext(Dispatchers.IO) {
        if (!hasAuth()) throw BaiduAuthException("请先登录百度网盘")
        val normalized = dirPath.trim().let { p ->
            when {
                p.isBlank() || p == "0" -> "/"
                !p.startsWith("/") -> "/$p"
                else -> p
            }
        }
        val out = ArrayList<QuarkFileEntry>()
        var page = 1
        val pageSize = 1000
        while (true) {
            val url = "$WEB_BASE/api/list".toHttpUrl().newBuilder()
                .addQueryParameter("clienttype", "0")
                .addQueryParameter("app_id", APP_ID)
                .addQueryParameter("web", "1")
                .addQueryParameter("channel", "chunlei")
                .addQueryParameter("dir", normalized)
                .addQueryParameter("order", "time")
                .addQueryParameter("desc", "1")
                .addQueryParameter("showempty", "0")
                .addQueryParameter("page", page.toString())
                .addQueryParameter("num", pageSize.toString())
                .build()
            val req = Request.Builder()
                .url(url)
                .header("User-Agent", UA_WEB)
                .header("Referer", REFERER_BAIDU)
                .header("Cookie", cookie)
                .get()
                .build()
            val root = httpClient.newCall(req).execute().use { resp ->
                JSONObject(resp.body?.string().orEmpty())
            }
            val errno = root.optInt("errno", 0)
            if (errno == -6 || errno == 6) {
                throw BaiduAuthException("百度登录已过期，请重新扫码或更新 Cookie")
            }
            if (errno != 0) {
                throw Exception(root.optString("errmsg").ifBlank { "百度目录读取失败 ($errno)" })
            }
            val arr = root.optJSONArray("list") ?: JSONArray()
            for (i in 0 until arr.length()) {
                val item = arr.optJSONObject(i) ?: continue
                val name = item.optString("server_filename")
                if (name.isBlank()) continue
                val isDir = item.optInt("isdir", 0) == 1
                val path = item.optString("path").ifBlank {
                    val base = if (normalized == "/") "" else normalized.trimEnd('/')
                    "$base/$name"
                }
                val id = if (isDir) path else item.optLong("fs_id", 0L).let { if (it > 0L) it.toString() else path }
                if (id.isBlank()) continue
                out.add(
                    QuarkFileEntry(
                        fid = id,
                        name = name,
                        size = item.optLong("size", 0L),
                        isDir = isDir,
                        category = item.optInt("category", 0),
                        updatedAt = item.optLong("server_mtime", item.optLong("local_mtime", 0L)) * 1000L,
                        path = path,
                        provider = "baidu",
                        pickCode = path
                    )
                )
            }
            if (arr.length() < pageSize) break
            page++
            if (page > 50) break
        }
        out
    }

    /* ==================== Original Direct Link + Cloud HLS Playback ==================== */

    private suspend fun fetchDlink(fid: String, force: Boolean = false): String {
        val key = fid
        synchronized(cacheLock) {
            val cached = dlinkCache[key]
            if (!force && cached != null && cached.second > System.currentTimeMillis()) return cached.first
        }
        val url = "$WEB_BASE/api/filemetas".toHttpUrl().newBuilder()
            .addQueryParameter("dlink", "1")
            .addQueryParameter("fsids", "[$fid]")
            .addQueryParameter("clienttype", "0")
            .addQueryParameter("app_id", APP_ID)
            .addQueryParameter("web", "1")
            .build()
        val req = Request.Builder()
            .url(url)
            .header("User-Agent", UA_WEB)
            .header("Referer", REFERER_BAIDU)
            .header("Cookie", cookie)
            .get()
            .build()
        val dlink = httpClient.newCall(req).execute().use { resp ->
            val root = JSONObject(resp.body?.string().orEmpty())
            val errno = root.optInt("errno", 0)
            if (errno == -6 || errno == 6) throw BaiduAuthException("百度登录已过期，请重新登录")
            if (errno != 0) throw Exception(root.optString("errmsg").ifBlank { "百度获取文件信息失败 ($errno)" })
            root.optJSONArray("list")?.optJSONObject(0)?.optString("dlink").orEmpty()
        }
        if (dlink.isBlank()) throw Exception("百度原画直链为空")
        synchronized(cacheLock) {
            dlinkCache[key] = dlink to (System.currentTimeMillis() + 5 * 60 * 1000L)
        }
        return dlink
    }

    /** Follows the 302 redirect chain (with the download UA + Cookie) to resolve the final playable URL. */
    private suspend fun probeFinalRedirect(
        dlink: String,
        mergedCookie: String,
        rangeHeader: String? = "bytes=0-0"
    ): Pair<String, String> {
        val probeClient = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(25, TimeUnit.SECONDS)
            .followRedirects(false)
            .followSslRedirects(false)
            .build()
        var current = dlink
        var cookieForChain = mergedCookie
        var hops = 0
        while (hops < 6) {
            val builder = Request.Builder()
                .url(current)
                .header("User-Agent", UA_BAIDU_DOWNLOAD)
                .header("Referer", REFERER_BAIDU)
                .get()
            // Range probe prevents multi-GB direct video files from streaming the whole body.
            if (rangeHeader != null) builder.header("Range", rangeHeader)
            // Never leak Baidu cookies to third-party CDN hosts.
            if (isBaiduHost(current)) builder.header("Cookie", cookieForChain)
            val resp = probeClient.newCall(builder.build()).execute()
            try {
                cookieForChain = mergeCookies(cookieForChain, resp.headers("Set-Cookie"))
                val location = resp.header("Location")
                if (resp.isRedirect && !location.isNullOrBlank()) {
                    current = if (location.startsWith("http")) location else current.toHttpUrl().resolve(location)?.toString() ?: current
                    hops++
                    continue
                }
                if (resp.code !in 200..399) {
                    throw Exception("百度原画直链探测失败 (${resp.code})")
                }
                return current to cookieForChain
            } finally {
                resp.close()
            }
        }
        throw Exception("百度原画直链重定向过多")
    }

    suspend fun getPlayStream(
        fid: String,
        filePath: String,
        prefer: String = "auto",
        forceRefresh: Boolean = false
    ): PlayStreamInfo = withContext(Dispatchers.IO) {
        if (!hasAuth()) throw BaiduAuthException("请先登录百度网盘")
        val effectivePrefer = if (prefer.isBlank() || prefer.equals("auto", ignoreCase = true)) {
            if (store.config.preferOriginalStream) "original" else "auto"
        } else prefer

        val cacheKey = "$fid:$filePath:$effectivePrefer"
        synchronized(cacheLock) {
            val cached = streamCache[cacheKey]
            if (!forceRefresh && cached != null && cached.expiresAt > System.currentTimeMillis()) {
                return@withContext cached
            }
        }

        val variants = ArrayList<VideoVariant>()

        // 1. Original direct stream via filemetas dlink + 302 redirect probe
        runCatching {
            val dlink = fetchDlink(fid, forceRefresh)
            val (finalUrl, finalCookie) = probeFinalRedirect(dlink, cookie)
            if (finalUrl.isNotBlank()) {
                variants.add(
                    VideoVariant(
                        resolution = "original",
                        url = finalUrl,
                        format = "direct",
                        userAgent = UA_BAIDU_DOWNLOAD,
                        cookie = finalCookie,
                        referer = REFERER_BAIDU
                    )
                )
            }
        }

        // 2. Cloud HLS M3U8 transcode variants
        runCatching {
            val targetPath = filePath.ifBlank { fid }
            val types = listOf(
                "M3U8_AUTO_1080" to "super",
                "M3U8_AUTO_720" to "high",
                "M3U8_AUTO_480" to "normal"
            )
            for ((type, res) in types) {
                val url = "$WEB_BASE/api/streaming".toHttpUrl().newBuilder()
                    .addQueryParameter("path", targetPath)
                    .addQueryParameter("type", type)
                    .addQueryParameter("clienttype", "0")
                    .addQueryParameter("app_id", APP_ID)
                    .addQueryParameter("web", "1")
                    .build()
                val req = Request.Builder()
                    .url(url)
                    .header("User-Agent", UA_WEB)
                    .header("Referer", REFERER_BAIDU)
                    .header("Cookie", cookie)
                    .get()
                    .build()
                httpClient.newCall(req).execute().use { resp ->
                    val root = runCatching { JSONObject(resp.body?.string().orEmpty()) }.getOrNull() ?: return@use
                    val m3u8 = root.optString("m3u8_link").ifBlank {
                        root.optString("url").ifBlank { root.optJSONObject("data")?.optString("m3u8_link").orEmpty() }
                    }
                    if (m3u8.startsWith("http") && variants.none { it.resolution == res }) {
                        variants.add(
                            VideoVariant(
                                resolution = res,
                                url = m3u8,
                                format = "m3u8",
                                userAgent = UA_WEB,
                                cookie = cookie,
                                referer = REFERER_BAIDU
                            )
                        )
                    }
                }
            }
        }

        if (variants.isEmpty()) {
            throw Exception("无法获取百度网盘视频播放地址，请确认已登录且具备播放权限")
        }

        val rank = mapOf(
            "original" to 8, "raw" to 8, "4k" to 7, "2k" to 6, "super" to 5, "high" to 4, "normal" to 3, "low" to 2
        )
        variants.sortByDescending { rank[it.resolution.lowercase()] ?: 0 }

        val picked = when {
            effectivePrefer.equals("original", true) || effectivePrefer.equals("raw", true) ->
                variants.firstOrNull { it.resolution == "original" } ?: variants.first()
            effectivePrefer.equals("auto", true) ->
                variants.firstOrNull { it.resolution == "original" }
                    ?: variants.firstOrNull { it.resolution == "super" }
                    ?: variants.firstOrNull { it.resolution == "high" }
                    ?: variants.first()
            else ->
                variants.firstOrNull { it.resolution.equals(effectivePrefer, ignoreCase = true) } ?: variants.first()
        }

        val info = PlayStreamInfo(
            fid = fid,
            selected = picked,
            all = variants,
            defaultResolution = picked.resolution,
            expiresAt = System.currentTimeMillis() + 5 * 60 * 1000L
        )
        synchronized(cacheLock) { streamCache[cacheKey] = info }
        info
    }

    suspend fun downloadSubtitleToLocal(track: SubtitleTrack): File = withContext(Dispatchers.IO) {
        val cacheKey = "baidu_${track.fid}"
        store.getCachedSubtitleFile(cacheKey, track.name)?.let { return@withContext it }
        if (!hasAuth()) throw BaiduAuthException("请先登录百度网盘")
        var lastCode = 0
        for (attempt in 0..1) {
            val dlink = fetchDlink(track.fid, force = attempt > 0)
            val (finalUrl, finalCookie) = probeFinalRedirect(dlink, cookie, rangeHeader = null)
            val builder = Request.Builder()
                .url(finalUrl)
                .header("User-Agent", UA_BAIDU_DOWNLOAD)
                .header("Referer", REFERER_BAIDU)
                .get()
            // Only attach Baidu cookies on Baidu-owned hosts (avoid leaking off-domain).
            if (isBaiduHost(finalUrl)) builder.header("Cookie", finalCookie)
            val result = runCatching {
                httpClient.newCall(builder.build()).execute().use { resp ->
                    if (!resp.isSuccessful) {
                        lastCode = resp.code
                        throw Exception("百度字幕下载失败 (${resp.code})")
                    }
                    val bytes = resp.body?.bytes() ?: throw Exception("百度字幕内容为空")
                    store.saveSubtitleUtf8(cacheKey, track.name, bytes)
                }
            }
            result.getOrNull()?.let { return@withContext it }
            if (attempt == 0 && lastCode == 403) continue
            throw result.exceptionOrNull() ?: Exception("百度字幕下载失败 ($lastCode)")
        }
        throw Exception("百度字幕下载失败 ($lastCode)")
    }

    private fun isBaiduHost(url: String): Boolean {
        val host = runCatching { url.toHttpUrl().host.lowercase() }.getOrNull() ?: return false
        return host == "baidu.com" || host.endsWith(".baidu.com") ||
            host == "baidupcs.com" || host.endsWith(".baidupcs.com")
    }

    private fun normalizeCookie(raw: String?): String {
        if (raw.isNullOrBlank()) return ""
        return raw.replace('\r', ' ').replace('\n', ' ').trim().removePrefix("Cookie:").removePrefix("cookie:").trim()
    }

    private fun hasEssentialBaiduCookies(c: String): Boolean =
        c.contains("BDUSS=") && c.contains("STOKEN=")

    private fun mergeCookies(base: String, setCookies: List<String>): String {
        val map = LinkedHashMap<String, String>()
        for (part in base.split(';')) {
            val idx = part.indexOf('=')
            if (idx > 0) {
                val k = part.substring(0, idx).trim()
                val v = part.substring(idx + 1).trim()
                if (k.isNotEmpty() && v.isNotEmpty()) map[k] = v
            }
        }
        for (sc in setCookies) {
            val first = sc.substringBefore(';').trim()
            val idx = first.indexOf('=')
            if (idx > 0) {
                val k = first.substring(0, idx).trim()
                val v = first.substring(idx + 1).trim()
                if (k.isNotEmpty() && v.isNotEmpty()) map[k] = v
            }
        }
        return map.entries.joinToString("; ") { "${it.key}=${it.value}" }
    }
}
