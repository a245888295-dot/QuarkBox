package com.quarkbox.app.data

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.content.FileProvider
import com.quarkbox.app.BuildConfig
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.isActive
import kotlinx.coroutines.withContext
import okhttp3.CacheControl
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.net.URLDecoder
import java.security.MessageDigest
import java.util.concurrent.TimeUnit
import kotlin.coroutines.coroutineContext

data class AppUpdateInfo(
    val currentVersion: String,
    val latestVersion: String,
    val tagName: String,
    val releaseName: String,
    val releaseNotes: String,
    val htmlUrl: String,
    val assetName: String,
    val assetUrl: String,
    val assetSize: Long,
    val sha256Url: String,
    val hasUpdate: Boolean,
    val source: String = ""
)

data class UpdateDownloadProgress(
    val stage: String,
    val bytesReceived: Long = 0L,
    val totalBytes: Long = 0L,
    val percent: Float = 0f
)

object UpdateService {
    private const val REPO_URL = "https://github.com/hongyanmo/QuarkBox"
    private const val LATEST_API_URL = "https://api.github.com/repos/hongyanmo/QuarkBox/releases/latest"
    private const val LIST_API_URL = "https://api.github.com/repos/hongyanmo/QuarkBox/releases?per_page=10"
    private const val WEB_LATEST_URL = "https://github.com/hongyanmo/QuarkBox/releases/latest"
    private const val CDN_PRIMARY_URL = "https://cdn.jsdelivr.net/gh/hongyanmo/QuarkBox@main/release-manifest.json"
    private const val CDN_MIRROR_URL = "https://fastly.jsdelivr.net/gh/hongyanmo/QuarkBox@main/release-manifest.json"
    private val SEMVER_REGEX = Regex("""(?:^|[^a-zA-Z0-9])v?(\d+\.\d+(?:\.\d+)?)""", RegexOption.IGNORE_CASE)
    private val HTML_ASSET_REGEX = Regex("""href="(/hongyanmo/QuarkBox/releases/download/[^"]+)"""", RegexOption.IGNORE_CASE)
    private val SHA_LINE_REGEX = Regex("""^([0-9a-fA-F]{64})\s+\*?(.+)$""")

    private val httpClient: OkHttpClient by lazy {
        OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(60, TimeUnit.SECONDS)
            .writeTimeout(30, TimeUnit.SECONDS)
            .followRedirects(true)
            .followSslRedirects(true)
            .build()
    }

    private fun newRequest(url: String, githubApi: Boolean = false): Request {
        val b = Request.Builder()
            .url(url)
            .cacheControl(CacheControl.FORCE_NETWORK)
            .header("User-Agent", "QuarkBox-Android/${BuildConfig.VERSION_NAME}")
            .header("Cache-Control", "no-cache, no-store")
            .header("Pragma", "no-cache")
        if (githubApi) {
            b.header("Accept", "application/vnd.github+json")
            b.header("X-GitHub-Api-Version", "2022-11-28")
        }
        return b.build()
    }

    suspend fun checkForUpdate(currentVersion: String = BuildConfig.VERSION_NAME): AppUpdateInfo =
        withContext(Dispatchers.IO) {
            val errors = ArrayList<String>()

            // Stage 1 (Primary): GitHub Web redirect + expanded_assets HTML (zero REST API rate limit)
            runCatching { fetchViaGitHubWeb(currentVersion) }
                .onSuccess { return@withContext it }
                .onFailure { errors.add("web:${it.message}") }

            // Stage 2: Mainland-friendly CDN manifest fallback
            runCatching { fetchViaCdnManifest(currentVersion) }
                .onSuccess { return@withContext it }
                .onFailure { errors.add("cdn:${it.message}") }

            // Stage 3 (Last resort): GitHub Releases List/Latest API
            runCatching { fetchViaGitHubApi(currentVersion) }
                .onSuccess { return@withContext it }
                .onFailure { errors.add("api:${it.message}") }

            val rateLimited = errors.any { it.contains("403") }
            if (rateLimited) {
                error("暂时无法连接更新服务器（网络受限或 GitHub 接口限流），请稍后重试或前往发布页手动检查")
            }
            error("暂时无法连接更新服务器，请检查网络或代理后重试")
        }

    private fun fetchViaGitHubApi(currentVersion: String): AppUpdateInfo {
        httpClient.newCall(newRequest(LIST_API_URL, githubApi = true)).execute().use { resp ->
            if (resp.isSuccessful) {
                val body = resp.body?.string().orEmpty()
                val arr = JSONArray(body)
                val picked = pickLatestRelease(arr, currentVersion)
                if (picked != null) return picked.copy(source = "github-api")
            } else if (resp.code != 404) {
                error("GitHub 接口返回 HTTP ${resp.code}")
            }
        }

        httpClient.newCall(newRequest(LATEST_API_URL, githubApi = true)).execute().use { resp ->
            if (!resp.isSuccessful) error("GitHub 接口返回 HTTP ${resp.code}")
            val body = resp.body?.string().orEmpty()
            if (body.isBlank()) error("GitHub 返回了空响应")
            return parseRelease(JSONObject(body), currentVersion).copy(source = "github-api-latest")
        }
    }

    private fun fetchViaGitHubWeb(currentVersion: String): AppUpdateInfo {
        val tag: String
        val req = newRequest(WEB_LATEST_URL, githubApi = false)
            .newBuilder()
            .header("Accept", "text/html,application/xhtml+xml")
            .build()
        httpClient.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) error("GitHub Web 返回 HTTP ${resp.code}")
            val seg = resp.request.url.pathSegments.lastOrNull { it.isNotBlank() }.orEmpty()
            tag = runCatching { URLDecoder.decode(seg, "UTF-8") }.getOrDefault(seg)
        }
        if (tag.isBlank() || tag.equals("latest", ignoreCase = true) || tag.equals("releases", ignoreCase = true)) {
            error("未从 GitHub 页面解析到最新标签")
        }

        val expandedUrl = "$REPO_URL/releases/expanded_assets/${Uri.encode(tag)}"
        val expReq = newRequest(expandedUrl, githubApi = false)
            .newBuilder()
            .header("Accept", "text/html")
            .build()
        val html = httpClient.newCall(expReq).execute().use { resp ->
            if (resp.isSuccessful) resp.body?.string().orEmpty() else ""
        }
        return parseExpandedAssetsHtml(tag, html, currentVersion)
    }

    private fun fetchViaCdnManifest(currentVersion: String): AppUpdateInfo {
        var lastEx: Throwable? = null
        for (url in listOf(CDN_PRIMARY_URL, CDN_MIRROR_URL)) {
            val res = runCatching {
                httpClient.newCall(newRequest(url, githubApi = false)).execute().use { resp ->
                    if (!resp.isSuccessful) error("CDN manifest HTTP ${resp.code}")
                    val body = resp.body?.string().orEmpty()
                    if (body.isBlank()) error("CDN manifest 为空")
                    val info = parseRelease(JSONObject(body), currentVersion)
                    if (info.latestVersion.isBlank()) error("CDN manifest 缺少版本号")
                    info.copy(source = "cdn-mirror")
                }
            }
            if (res.isSuccess) return res.getOrThrow()
            lastEx = res.exceptionOrNull()
        }
        throw (lastEx ?: IllegalStateException("CDN 更新源不可用"))
    }

    fun pickLatestRelease(arr: JSONArray, currentVersion: String = BuildConfig.VERSION_NAME): AppUpdateInfo? {
        var best: AppUpdateInfo? = null
        var bestPublished = ""
        for (i in 0 until arr.length()) {
            val obj = arr.optJSONObject(i) ?: continue
            if (obj.optBoolean("draft", false) || obj.optBoolean("prerelease", false)) continue
            val cand = parseRelease(obj, currentVersion)
            if (cand.latestVersion.isBlank()) continue
            val pub = obj.optString("published_at", "")
            val curBest = best
            if (curBest == null) {
                best = cand
                bestPublished = pub
                continue
            }
            val cmp = compareVersions(cand.latestVersion, curBest.latestVersion)
            if (cmp > 0 || (cmp == 0 && pub > bestPublished)) {
                best = cand
                bestPublished = pub
            }
        }
        return best
    }

    fun parseExpandedAssetsHtml(tag: String, html: String, currentVersion: String = BuildConfig.VERSION_NAME): AppUpdateInfo {
        val assetsArr = JSONArray()
        val seen = HashSet<String>(StringComparerHolder.emptySet)
        if (html.isNotBlank()) {
            for (m in HTML_ASSET_REGEX.findAll(html)) {
                val relPath = m.groupValues[1]
                val key = relPath.lowercase()
                if (!seen.add(key)) continue
                val rawName = relPath.substringAfterLast('/')
                val name = runCatching { URLDecoder.decode(rawName, "UTF-8") }.getOrDefault(rawName)
                assetsArr.put(JSONObject().apply {
                    put("name", name)
                    put("browser_download_url", "https://github.com$relPath")
                    put("size", 0L)
                })
            }
        }
        val root = JSONObject().apply {
            put("tag_name", tag)
            put("name", "QuarkBox $tag")
            put("body", "")
            put("html_url", "$REPO_URL/releases/tag/${Uri.encode(tag)}")
            put("assets", assetsArr)
        }
        return parseRelease(root, currentVersion).copy(source = "github-web")
    }

    private object StringComparerHolder {
        val emptySet = emptyList<String>()
    }

    fun parseRelease(obj: JSONObject, currentVersion: String = BuildConfig.VERSION_NAME): AppUpdateInfo {
        val tagName = obj.optString("tag_name", "")
        val releaseName = obj.optString("name", "").ifBlank { tagName }
        val releaseNotes = obj.optString("body", "")
        val htmlUrl = obj.optString("html_url", "").ifBlank { "$REPO_URL/releases" }

        var apkAsset: JSONObject? = null
        var sha256Url = ""

        val assets = obj.optJSONArray("assets")
        if (assets != null) {
            for (i in 0 until assets.length()) {
                val a = assets.optJSONObject(i) ?: continue
                val name = a.optString("name", "")
                val lower = name.lowercase()
                val url = a.optString("browser_download_url", "")
                if (url.isBlank()) continue
                if (lower == "sha256sums.txt" || lower.contains("sha256")) {
                    sha256Url = url
                } else if (lower.endsWith(".apk")) {
                    if (apkAsset == null || lower.contains("android") || lower.contains("native")) {
                        apkAsset = a
                    }
                }
            }
        }

        val assetName = apkAsset?.optString("name", "").orEmpty()
        val assetUrl = apkAsset?.optString("browser_download_url", "").orEmpty()
        val assetSize = apkAsset?.optLong("size", 0L) ?: 0L

        // Prefer release tag semver first, fallback to Android APK asset filename semver
        val latestVersion = extractVersion(tagName)
            .ifBlank { extractVersion(assetName) }
            .ifBlank { tagName.trimStart('v', 'V', ' ') }

        val hasUpdate = latestVersion.isNotBlank() && compareVersions(latestVersion, currentVersion) > 0

        return AppUpdateInfo(
            currentVersion = currentVersion,
            latestVersion = latestVersion,
            tagName = tagName,
            releaseName = releaseName,
            releaseNotes = releaseNotes,
            htmlUrl = htmlUrl,
            assetName = assetName,
            assetUrl = assetUrl,
            assetSize = assetSize,
            sha256Url = sha256Url,
            hasUpdate = hasUpdate
        )
    }

    fun extractVersion(text: String): String {
        if (text.isBlank()) return ""
        val matches = SEMVER_REGEX.findAll(text).toList()
        return matches.lastOrNull()?.groupValues?.getOrNull(1).orEmpty()
    }

    fun compareVersions(a: String, b: String): Int {
        val pa = parseParts(a)
        val pb = parseParts(b)
        val len = maxOf(pa.size, pb.size)
        for (i in 0 until len) {
            val va = pa.getOrElse(i) { 0 }
            val vb = pb.getOrElse(i) { 0 }
            if (va != vb) return va.compareTo(vb)
        }
        return 0
    }

    private fun parseParts(v: String): List<Int> {
        val clean = v.trim().trimStart('v', 'V').substringBefore('-')
        if (clean.isBlank()) return listOf(0)
        return clean.split('.').map { it.toIntOrNull() ?: 0 }
    }

    suspend fun downloadAndVerifyApk(
        context: Context,
        info: AppUpdateInfo,
        onProgress: (UpdateDownloadProgress) -> Unit
    ): File = withContext(Dispatchers.IO) {
        if (info.assetUrl.isBlank()) {
            error("当前 Release 未附带 Android (.apk) 安装包，请前往发布页手动下载。")
        }

        val updatesDir = File(context.cacheDir, "updates").apply { mkdirs() }
        val tempFile = File(updatesDir, "QuarkBox-update.apk.part")
        val targetFile = File(updatesDir, "QuarkBox-update.apk")
        if (tempFile.exists()) tempFile.delete()

        onProgress(UpdateDownloadProgress("正在连接 GitHub 下载安装包…", 0L, info.assetSize, 0f))

        val req = Request.Builder()
            .url(info.assetUrl)
            .header("User-Agent", "QuarkBox-Android/${BuildConfig.VERSION_NAME}")
            .build()

        httpClient.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) error("下载安装包失败（HTTP ${resp.code}）")
            val body = resp.body ?: error("安装包响应体为空")
            val total = body.contentLength().takeIf { it > 0L } ?: info.assetSize
            var received = 0L
            var lastEmit = 0L
            val buf = ByteArray(32 * 1024)

            body.byteStream().use { input ->
                FileOutputStream(tempFile).use { output ->
                    while (true) {
                        if (!coroutineContext.isActive) {
                            tempFile.delete()
                            error("已取消下载")
                        }
                        val n = input.read(buf)
                        if (n <= 0) break
                        output.write(buf, 0, n)
                        received += n
                        val now = System.currentTimeMillis()
                        if (now - lastEmit > 120L || (total > 0L && received >= total)) {
                            lastEmit = now
                            val pct = if (total > 0L) (received.toFloat() / total.toFloat()).coerceIn(0f, 1f) else 0f
                            onProgress(UpdateDownloadProgress("正在下载 ${info.assetName}", received, total, pct))
                        }
                    }
                }
            }
        }

        // Optional SHA-256 verification
        if (info.sha256Url.isNotBlank()) {
            onProgress(UpdateDownloadProgress("正在校验 SHA-256 完整性…", tempFile.length(), tempFile.length(), 1f))
            val expectedHash = runCatching {
                httpClient.newCall(newRequest(info.sha256Url)).execute().use { resp ->
                    if (!resp.isSuccessful) "" else findExpectedSha256(resp.body?.string().orEmpty(), info.assetName)
                }
            }.getOrDefault("")

            if (expectedHash.isNotBlank()) {
                val actualHash = computeSha256(tempFile)
                if (!actualHash.equals(expectedHash, ignoreCase = true)) {
                    tempFile.delete()
                    error("SHA-256 校验失败，安装包可能下载不完整，请重试。")
                }
            }
        }

        if (targetFile.exists()) targetFile.delete()
        if (!tempFile.renameTo(targetFile)) {
            tempFile.copyTo(targetFile, overwrite = true)
            tempFile.delete()
        }

        onProgress(UpdateDownloadProgress("下载完成，正在调起系统安装器…", targetFile.length(), targetFile.length(), 1f))
        targetFile
    }

    private fun findExpectedSha256(sumsText: String, assetName: String): String {
        if (sumsText.isBlank() || assetName.isBlank()) return ""
        for (raw in sumsText.lineSequence()) {
            val m = SHA_LINE_REGEX.matchEntire(raw.trim()) ?: continue
            val fname = m.groupValues[2].trim().substringAfterLast('/').substringAfterLast('\\')
            if (fname.equals(assetName, ignoreCase = true)) {
                return m.groupValues[1].lowercase()
            }
        }
        return ""
    }

    private fun computeSha256(file: File): String {
        val md = MessageDigest.getInstance("SHA-256")
        val buf = ByteArray(32 * 1024)
        FileInputStream(file).use { fis ->
            while (true) {
                val n = fis.read(buf)
                if (n <= 0) break
                md.update(buf, 0, n)
            }
        }
        return md.digest().joinToString("") { "%02x".format(it) }
    }

    fun canInstallPackages(context: Context): Boolean {
        return Build.VERSION.SDK_INT < Build.VERSION_CODES.O || context.packageManager.canRequestPackageInstalls()
    }

    fun openInstallPermissionSettings(context: Context) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val intent = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES).apply {
                data = Uri.parse("package:${context.packageName}")
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(intent)
        }
    }

    fun launchApkInstaller(context: Context, apkFile: File) {
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", apkFile)
        val intent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(intent)
    }

    fun openReleasePage(context: Context, url: String) {
        runCatching {
            val intent = Intent(Intent.ACTION_VIEW, Uri.parse(url)).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(intent)
        }
    }
}
