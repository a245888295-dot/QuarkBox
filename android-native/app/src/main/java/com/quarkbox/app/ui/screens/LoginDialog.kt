package com.quarkbox.app.ui.screens

import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.graphics.BitmapFactory
import android.net.Uri
import android.view.View
import android.view.inputmethod.InputMethodManager
import android.webkit.CookieManager
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.ContentPaste
import androidx.compose.material.icons.rounded.Key
import androidx.compose.material.icons.rounded.Language
import androidx.compose.material.icons.rounded.QrCode2
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Tab
import androidx.compose.material3.TabRow
import androidx.compose.material3.TabRowDefaults
import androidx.compose.material3.TabRowDefaults.tabIndicatorOffset
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.quarkbox.app.QuarkBoxApp
import com.quarkbox.app.data.BaiduClient
import com.quarkbox.app.data.Netdisk115Client
import com.quarkbox.app.data.QrBaiduSessionInfo
import com.quarkbox.app.data.Qr115SessionInfo
import com.quarkbox.app.data.QrSessionInfo
import com.quarkbox.app.data.QuarkClient
import com.quarkbox.app.ui.components.QrCodeImage
import com.quarkbox.app.ui.components.tvFieldKeyNav
import com.quarkbox.app.ui.components.tvFocusHighlight
import com.quarkbox.app.ui.theme.AdaptiveLayout
import com.quarkbox.app.ui.theme.ObsidianColors
import com.quarkbox.app.ui.theme.ScreenSizeClass
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

internal fun hideSoftKeyboard(view: View?, clearViewFocus: Boolean = false) {
    if (view == null) return
    if (clearViewFocus) {
        runCatching { view.clearFocus() }
    }
    val imm = view.context.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
    imm?.hideSoftInputFromWindow(view.windowToken, 0)
}

/**
 * Dual-Cloud Android Login Dialog (Quark Cloud Drive + 115 Cloud Drive):
 *  - Supports WebView Login, QR Code Login, and Cookie Paste for both clouds.
 */
@Composable
fun QuarkLoginDialog(
    quarkClient: QuarkClient,
    netdisk115Client: Netdisk115Client,
    baidu: BaiduClient = QuarkBoxApp.instance.baiduClient,
    initialProvider: String = "quark",
    adaptive: AdaptiveLayout,
    onDismiss: () -> Unit,
    onLoginSuccess: (String) -> Unit
) {
    var provider by remember(initialProvider) {
        mutableStateOf(
            when {
                initialProvider.equals("115", true) -> "115"
                initialProvider.equals("baidu", true) -> "baidu"
                else -> "quark"
            }
        )
    }
    // On TV / Projector / Tablet default straight to QR Scan login so no TV remote typing is needed!
    val defaultTab = if (adaptive.isTv || adaptive.sizeClass != ScreenSizeClass.COMPACT) 1 else 0
    var selectedTab by remember { mutableIntStateOf(if (initialProvider.equals("baidu", true)) 0 else defaultTab) }
    val tabCount = if (provider == "baidu") 2 else 3
    val safeSelectedTab = selectedTab.coerceIn(0, tabCount - 1)
    LaunchedEffect(provider) {
        val maxIdx = if (provider == "baidu") 1 else 2
        if (selectedTab > maxIdx) selectedTab = 0
    }
    val dialogView = LocalView.current
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current

    fun closeWithImeHide() {
        if (!adaptive.isTv) focusManager.clearFocus()
        keyboardController?.hide()
        hideSoftKeyboard(dialogView, clearViewFocus = false)
        onDismiss()
    }

    Dialog(
        onDismissRequest = { closeWithImeHide() },
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Surface(
            shape = RoundedCornerShape(20.dp),
            color = ObsidianColors.Surface,
            border = BorderStroke(1.dp, ObsidianColors.Border),
            modifier = Modifier
                .padding(horizontal = if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 12.dp else 32.dp, vertical = 20.dp)
                .widthIn(max = 580.dp)
                .fillMaxWidth()
                .heightIn(max = 700.dp)
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                // Header
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(start = 20.dp, end = 12.dp, top = 14.dp, bottom = 6.dp)
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = when (provider) {
                                "115" -> "连接 115 网盘"
                                "baidu" -> "连接百度网盘"
                                else -> "连接夸克网盘"
                            },
                            color = ObsidianColors.TextPrimary,
                            style = MaterialTheme.typography.titleLarge
                        )
                        Text(
                            text = if (adaptive.isTv) "遥控器切换「夸克 / 115 / 百度」，直接用手机扫码即可一键登录大屏"
                            else "仅用于读取个人网盘影视目录与播放流，凭据仅存于本机",
                            color = if (adaptive.isTv) ObsidianColors.AmberBright.copy(alpha = 0.85f) else ObsidianColors.TextMuted,
                            style = MaterialTheme.typography.labelMedium
                        )
                    }
                    IconButton(
                        onClick = { closeWithImeHide() },
                        modifier = Modifier.tvFocusHighlight(CircleShape)
                    ) {
                        Icon(Icons.Rounded.Close, contentDescription = "关闭", tint = ObsidianColors.TextSecondary)
                    }
                }

                // Multi-Cloud Provider Switcher (LazyRow prevents clipping on 360dp narrow phones)
                LazyRow(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 20.dp, vertical = 4.dp)
                ) {
                    item {
                        FilterChip(
                            selected = provider == "quark",
                            onClick = {
                                if (!adaptive.isTv) focusManager.clearFocus()
                                keyboardController?.hide()
                                hideSoftKeyboard(dialogView, clearViewFocus = false)
                                if (provider != "quark") {
                                    provider = "quark"
                                    selectedTab = defaultTab
                                }
                            },
                            label = { Text("夸克网盘", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false) },
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = ObsidianColors.AmberDim,
                                selectedLabelColor = ObsidianColors.AmberBright,
                                containerColor = ObsidianColors.Card,
                                labelColor = ObsidianColors.TextSecondary
                            )
                        )
                    }
                    item {
                        FilterChip(
                            selected = provider == "115",
                            onClick = {
                                if (!adaptive.isTv) focusManager.clearFocus()
                                keyboardController?.hide()
                                hideSoftKeyboard(dialogView, clearViewFocus = false)
                                if (provider != "115") {
                                    provider = "115"
                                    selectedTab = defaultTab
                                }
                            },
                            label = { Text("115 网盘", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false) },
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = ObsidianColors.AmberDim,
                                selectedLabelColor = ObsidianColors.AmberBright,
                                containerColor = ObsidianColors.Card,
                                labelColor = ObsidianColors.TextSecondary
                            )
                        )
                    }
                    item {
                        FilterChip(
                            selected = provider == "baidu",
                            onClick = {
                                if (!adaptive.isTv) focusManager.clearFocus()
                                keyboardController?.hide()
                                hideSoftKeyboard(dialogView, clearViewFocus = false)
                                if (provider != "baidu") {
                                    provider = "baidu"
                                    selectedTab = 0
                                }
                            },
                            label = { Text("百度网盘", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false) },
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = ObsidianColors.AmberDim,
                                selectedLabelColor = ObsidianColors.AmberBright,
                                containerColor = ObsidianColors.Card,
                                labelColor = ObsidianColors.TextSecondary
                            )
                        )
                    }
                }

                TabRow(
                    selectedTabIndex = safeSelectedTab,
                    containerColor = ObsidianColors.Surface,
                    contentColor = ObsidianColors.Amber,
                    indicator = { tabPositions ->
                        tabPositions.getOrNull(safeSelectedTab)?.let { pos ->
                            TabRowDefaults.SecondaryIndicator(
                                modifier = Modifier.tabIndicatorOffset(pos),
                                color = ObsidianColors.Amber
                            )
                        }
                    }
                ) {
                    if (provider != "baidu") {
                        Tab(
                            selected = safeSelectedTab == 0,
                            onClick = {
                                if (!adaptive.isTv) focusManager.clearFocus()
                                keyboardController?.hide()
                                hideSoftKeyboard(dialogView, clearViewFocus = false)
                                selectedTab = 0
                            },
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(6.dp)),
                            text = { Text("网页登录", fontWeight = FontWeight.Medium) },
                            icon = { Icon(Icons.Rounded.Language, null, modifier = Modifier.size(18.dp)) }
                        )
                    }
                    Tab(
                        selected = safeSelectedTab == if (provider == "baidu") 0 else 1,
                        onClick = {
                            if (!adaptive.isTv) focusManager.clearFocus()
                            keyboardController?.hide()
                            hideSoftKeyboard(dialogView, clearViewFocus = false)
                            selectedTab = if (provider == "baidu") 0 else 1
                        },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(6.dp)),
                        text = { Text("扫码登录", fontWeight = FontWeight.Medium) },
                        icon = { Icon(Icons.Rounded.QrCode2, null, modifier = Modifier.size(18.dp)) }
                    )
                    Tab(
                        selected = safeSelectedTab == if (provider == "baidu") 1 else 2,
                        onClick = {
                            if (!adaptive.isTv) focusManager.clearFocus()
                            keyboardController?.hide()
                            hideSoftKeyboard(dialogView, clearViewFocus = false)
                            selectedTab = if (provider == "baidu") 1 else 2
                        },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(6.dp)),
                        text = { Text("Cookie", fontWeight = FontWeight.Medium) },
                        icon = { Icon(Icons.Rounded.Key, null, modifier = Modifier.size(18.dp)) }
                    )
                }

                Box(modifier = Modifier.weight(1f, fill = false).fillMaxWidth()) {
                    if (provider == "115") {
                        when (safeSelectedTab) {
                            0 -> Web115LoginTab(netdisk115Client = netdisk115Client, onLoginSuccess = { onLoginSuccess("115") })
                            1 -> Qr115LoginTab(netdisk115Client = netdisk115Client, onLoginSuccess = { onLoginSuccess("115") })
                            else -> Cookie115LoginTab(netdisk115Client = netdisk115Client, onLoginSuccess = { onLoginSuccess("115") })
                        }
                    } else if (provider == "baidu") {
                        when (safeSelectedTab) {
                            0 -> QrBaiduLoginTab(baidu = baidu, onLoginSuccess = { onLoginSuccess("baidu") })
                            else -> CookieBaiduLoginTab(baidu = baidu, onLoginSuccess = { onLoginSuccess("baidu") })
                        }
                    } else {
                        when (safeSelectedTab) {
                            0 -> WebLoginTab(quarkClient = quarkClient, onLoginSuccess = { onLoginSuccess("quark") })
                            1 -> QrLoginTab(quarkClient = quarkClient, onLoginSuccess = { onLoginSuccess("quark") })
                            else -> CookieLoginTab(quarkClient = quarkClient, onLoginSuccess = { onLoginSuccess("quark") })
                        }
                    }
                }
            }
        }
    }
}

@SuppressLint("SetJavaScriptEnabled")
@Composable
private fun WebLoginTab(
    quarkClient: QuarkClient,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var statusText by remember { mutableStateOf("在下方登录夸克账号后将自动获取凭据") }
    var validating by remember { mutableStateOf(false) }
    var errorMsg by remember { mutableStateOf("") }
    var webViewRef by remember { mutableStateOf<WebView?>(null) }

    fun collectQuarkCookies(): String {
        val cm = CookieManager.getInstance()
        val urls = listOf("https://pan.quark.cn/", "https://drive-pc.quark.cn/", "https://quark.cn/")
        val merged = LinkedHashMap<String, String>()
        for (u in urls) {
            val raw = cm.getCookie(u).orEmpty()
            for (part in raw.split(';')) {
                val idx = part.indexOf('=')
                if (idx <= 0) continue
                val k = part.substring(0, idx).trim()
                val v = part.substring(idx + 1).trim()
                if (k.isNotEmpty() && v.isNotEmpty()) merged[k] = v
            }
        }
        return merged.entries.joinToString("; ") { "${it.key}=${it.value}" }
    }

    fun tryCaptureAndValidate(manual: Boolean = false) {
        if (validating) return
        val c = collectQuarkCookies()
        if (!c.contains("__puus=") && !c.contains("__pus=")) {
            if (manual) errorMsg = "尚未检测到登录状态，请先完成夸克网页登录"
            return
        }
        validating = true
        errorMsg = ""
        statusText = "检测到登录凭据，正在校验账号…"
        scope.launch {
            val prevCookie = quarkClient.cookie
            try {
                quarkClient.setCookie(c, persist = false)
                quarkClient.validateAndSave()
                onLoginSuccess()
            } catch (e: Exception) {
                quarkClient.setCookie(prevCookie, persist = true)
                validating = false
                errorMsg = e.message ?: "校验失败，请重试"
                statusText = "在下方登录夸克账号后将自动获取凭据"
            }
        }
    }

    // Periodically check WebView cookies after login redirects
    LaunchedEffect(Unit) {
        while (true) {
            delay(1500L)
            if (!validating) {
                tryCaptureAndValidate(manual = false)
            }
        }
    }

    DisposableEffect(Unit) {
        onDispose {
            hideSoftKeyboard(webViewRef, clearViewFocus = true)
            webViewRef?.destroy()
        }
    }

    Column(modifier = Modifier.fillMaxWidth()) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .background(ObsidianColors.SurfaceElevated)
                .padding(horizontal = 16.dp, vertical = 10.dp)
        ) {
            if (validating) {
                CircularProgressIndicator(
                    color = ObsidianColors.Amber,
                    strokeWidth = 2.dp,
                    modifier = Modifier.size(16.dp)
                )
                Spacer(Modifier.width(8.dp))
            }
            Text(
                text = errorMsg.ifBlank { statusText },
                color = if (errorMsg.isNotBlank()) ObsidianColors.Error else ObsidianColors.TextSecondary,
                style = MaterialTheme.typography.labelMedium,
                modifier = Modifier.weight(1f)
            )
            Spacer(Modifier.width(10.dp))
            OutlinedButton(
                onClick = { tryCaptureAndValidate(manual = true) },
                enabled = !validating,
                shape = RoundedCornerShape(8.dp),
                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
            ) {
                Text("同步凭据", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelMedium, maxLines = 1, softWrap = false)
            }
        }

        AndroidView(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(min = 240.dp, max = 450.dp)
                .weight(1f, fill = false),
            factory = { ctx ->
                CookieManager.getInstance().setAcceptCookie(true)
                WebView(ctx).apply {
                    CookieManager.getInstance().setAcceptThirdPartyCookies(this, true)
                    settings.javaScriptEnabled = true
                    settings.domStorageEnabled = true
                    // Use Desktop Chrome UA so pan.quark.cn opens the real SMS/password web login
                    // instead of redirecting to the mobile "Download Quark App" landing page!
                    settings.userAgentString = QuarkClient.WEB_UA
                    settings.useWideViewPort = true
                    settings.loadWithOverviewMode = true
                    settings.setSupportZoom(true)
                    settings.builtInZoomControls = true
                    settings.displayZoomControls = false
                    settings.mixedContentMode = WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE
                    webChromeClient = WebChromeClient()
                    webViewClient = object : WebViewClient() {
                        override fun shouldOverrideUrlLoading(view: WebView?, request: WebResourceRequest?): Boolean {
                            val u = request?.url?.toString().orEmpty()
                            return !(u.startsWith("http://") || u.startsWith("https://"))
                        }

                        override fun onPageFinished(view: WebView?, url: String?) {
                            super.onPageFinished(view, url)
                            tryCaptureAndValidate(manual = false)
                        }
                    }
                    loadUrl("https://pan.quark.cn/")
                    webViewRef = this
                }
            }
        )
    }
}

@Composable
private fun QrLoginTab(
    quarkClient: QuarkClient,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    var session by remember { mutableStateOf<QrSessionInfo?>(null) }
    var status by remember { mutableStateOf("正在生成登录二维码…") }
    var isExpired by remember { mutableStateOf(false) }
    var loading by remember { mutableStateOf(true) }
    var refreshKey by remember { mutableIntStateOf(0) }

    LaunchedEffect(refreshKey) {
        loading = true
        isExpired = false
        status = "正在生成登录二维码…"
        session = null
        try {
            val info = quarkClient.startQrLogin()
            session = info
            loading = false
            status = "请使用手机「夸克 App」扫描二维码登录"
            while (true) {
                delay(2000L)
                val poll = quarkClient.pollQrLogin(info.token)
                status = poll.message
                when (poll.status) {
                    "success" -> {
                        onLoginSuccess()
                        return@LaunchedEffect
                    }
                    "expired", "failed" -> {
                        isExpired = true
                        return@LaunchedEffect
                    }
                }
            }
        } catch (e: Exception) {
            loading = false
            isExpired = true
            status = "二维码加载失败：${e.message}"
        }
    }

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .padding(24.dp)
    ) {
        if (loading) {
            Box(
                modifier = Modifier
                    .size(210.dp)
                    .clip(RoundedCornerShape(16.dp))
                    .background(ObsidianColors.Card),
                contentAlignment = Alignment.Center
            ) {
                CircularProgressIndicator(color = ObsidianColors.Amber)
            }
        } else if (session != null && !isExpired) {
            QrCodeImage(content = session!!.qrUrl, sizeDp = 220.dp)
        }

        Spacer(Modifier.height(16.dp))
        Text(
            text = status,
            color = if (isExpired) ObsidianColors.Error else ObsidianColors.TextPrimary,
            style = MaterialTheme.typography.bodyMedium
        )
        Spacer(Modifier.height(8.dp))
        Text(
            text = "适合平板端或用另一台手机扫码，免输密码一步授权",
            color = ObsidianColors.TextMuted,
            style = MaterialTheme.typography.labelMedium
        )
        Spacer(Modifier.height(18.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            if (session != null && !isExpired) {
                Button(
                    onClick = {
                        runCatching {
                            val intent = Intent(Intent.ACTION_VIEW, Uri.parse(session!!.qrUrl))
                            context.startActivity(intent)
                        }
                    },
                    colors = ButtonDefaults.buttonColors(
                        containerColor = ObsidianColors.Amber,
                        contentColor = ObsidianColors.OnAmber
                    ),
                    shape = RoundedCornerShape(10.dp),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text("跳转夸克授权", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                }
            }
            OutlinedButton(
                enabled = !loading,
                onClick = { if (!loading) scope.launch { refreshKey++ } },
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 10.dp),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                Icon(Icons.Rounded.Refresh, contentDescription = null, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text("刷新二维码", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false)
            }
        }
    }
}

@Composable
private fun CookieLoginTab(
    quarkClient: QuarkClient,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    val clipboard = LocalClipboardManager.current
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current
    var cookieText by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf("") }

    DisposableEffect(Unit) {
        onDispose {
            focusManager.clearFocus()
            keyboardController?.hide()
            hideSoftKeyboard(view)
        }
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .padding(20.dp)
    ) {
        Text(
            text = "粘贴夸克网页版 Cookie（需包含 __puus 或 __pus 字段）",
            color = ObsidianColors.TextSecondary,
            style = MaterialTheme.typography.bodyMedium
        )
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(
            value = cookieText,
            onValueChange = { cookieText = it; error = "" },
            placeholder = { Text("例如：__pus=...; __puus=...", color = ObsidianColors.TextMuted) },
            minLines = 4,
            maxLines = 6,
            colors = OutlinedTextFieldDefaults.colors(
                focusedBorderColor = ObsidianColors.Amber,
                unfocusedBorderColor = ObsidianColors.Border,
                focusedTextColor = ObsidianColors.TextPrimary,
                unfocusedTextColor = ObsidianColors.TextPrimary
            ),
            modifier = Modifier.fillMaxWidth().tvFieldKeyNav(focusManager)
        )
        if (error.isNotBlank()) {
            Spacer(Modifier.height(8.dp))
            Text(error, color = ObsidianColors.Error, style = MaterialTheme.typography.labelMedium)
        }
        Spacer(Modifier.height(16.dp))
        Row(
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.fillMaxWidth()
        ) {
            OutlinedButton(
                onClick = {
                    val clip = clipboard.getText()?.text.orEmpty().trim()
                    if (clip.isNotBlank()) {
                        cookieText = clip
                        error = ""
                    } else {
                        error = "剪贴板为空，请先复制 Cookie"
                    }
                },
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                Icon(Icons.Rounded.ContentPaste, null, modifier = Modifier.size(17.dp))
                Spacer(Modifier.width(4.dp))
                Text("粘贴剪贴板", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
            }
            Button(
                enabled = !busy && cookieText.isNotBlank(),
                onClick = {
                    focusManager.clearFocus()
                    keyboardController?.hide()
                    hideSoftKeyboard(view)
                    busy = true
                    error = ""
                    scope.launch {
                        val prevCookie = quarkClient.cookie
                        try {
                            quarkClient.setCookie(cookieText.trim(), persist = false)
                            quarkClient.validateAndSave()
                            onLoginSuccess()
                        } catch (e: Exception) {
                            quarkClient.setCookie(prevCookie, persist = true)
                            error = e.message ?: "Cookie 无效或已过期"
                        } finally {
                            busy = false
                        }
                    }
                },
                colors = ButtonDefaults.buttonColors(
                    containerColor = ObsidianColors.Amber,
                    contentColor = ObsidianColors.OnAmber
                ),
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                if (busy) {
                    CircularProgressIndicator(
                        color = ObsidianColors.OnAmber,
                        strokeWidth = 2.dp,
                        modifier = Modifier.size(18.dp)
                    )
                } else {
                    Text("验证并登录", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                }
            }
        }
    }
}

/* ==================== 115 Cloud Drive Login Tabs ==================== */

@SuppressLint("SetJavaScriptEnabled")
@Composable
private fun Web115LoginTab(
    netdisk115Client: Netdisk115Client,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var statusText by remember { mutableStateOf("在下方登录 115 账号后将自动获取凭据") }
    var validating by remember { mutableStateOf(false) }
    var errorMsg by remember { mutableStateOf("") }
    var webViewRef by remember { mutableStateOf<WebView?>(null) }

    fun collect115Cookies(): String {
        val cm = CookieManager.getInstance()
        val urls = listOf("https://115.com/", "https://webapi.115.com/", "https://my.115.com/")
        val merged = LinkedHashMap<String, String>()
        for (u in urls) {
            val raw = cm.getCookie(u).orEmpty()
            for (part in raw.split(';')) {
                val idx = part.indexOf('=')
                if (idx <= 0) continue
                val k = part.substring(0, idx).trim()
                val v = part.substring(idx + 1).trim()
                if (k.isNotEmpty() && v.isNotEmpty()) merged[k] = v
            }
        }
        return merged.entries.joinToString("; ") { "${it.key}=${it.value}" }
    }

    fun tryCaptureAndValidate(manual: Boolean = false) {
        if (validating) return
        val c = collect115Cookies()
        if (!c.contains("UID=") || (!c.contains("CID=") && !c.contains("SEID="))) {
            if (manual) errorMsg = "尚未检测到 115 登录凭据（UID/CID/SEID），请先完成登录"
            return
        }
        validating = true
        errorMsg = ""
        statusText = "检测到 115 凭据，正在校验账号…"
        scope.launch {
            val prevCookie = netdisk115Client.cookie
            try {
                netdisk115Client.setCookie(c, persist = false)
                netdisk115Client.validateAndSave()
                onLoginSuccess()
            } catch (e: Exception) {
                netdisk115Client.setCookie(prevCookie, persist = false)
                validating = false
                errorMsg = e.message ?: "115 校验失败，请重试"
                statusText = "在下方登录 115 账号后将自动获取凭据"
            }
        }
    }

    LaunchedEffect(Unit) {
        while (true) {
            delay(1500L)
            if (!validating) tryCaptureAndValidate(manual = false)
        }
    }

    DisposableEffect(Unit) {
        onDispose {
            hideSoftKeyboard(webViewRef, clearViewFocus = true)
            webViewRef?.destroy()
        }
    }

    Column(modifier = Modifier.fillMaxWidth()) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .background(ObsidianColors.SurfaceElevated)
                .padding(horizontal = 16.dp, vertical = 10.dp)
        ) {
            if (validating) {
                CircularProgressIndicator(color = ObsidianColors.Amber, strokeWidth = 2.dp, modifier = Modifier.size(16.dp))
                Spacer(Modifier.width(8.dp))
            }
            Text(
                text = errorMsg.ifBlank { statusText },
                color = if (errorMsg.isNotBlank()) ObsidianColors.Error else ObsidianColors.TextSecondary,
                style = MaterialTheme.typography.labelMedium,
                modifier = Modifier.weight(1f)
            )
            Spacer(Modifier.width(10.dp))
            OutlinedButton(
                onClick = { tryCaptureAndValidate(manual = true) },
                enabled = !validating,
                shape = RoundedCornerShape(8.dp),
                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
            ) {
                Text("同步凭据", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelMedium, maxLines = 1, softWrap = false)
            }
        }

        AndroidView(
            modifier = Modifier.fillMaxWidth().heightIn(min = 240.dp, max = 430.dp).weight(1f, fill = false),
            factory = { ctx ->
                CookieManager.getInstance().setAcceptCookie(true)
                WebView(ctx).apply {
                    CookieManager.getInstance().setAcceptThirdPartyCookies(this, true)
                    settings.javaScriptEnabled = true
                    settings.domStorageEnabled = true
                    settings.userAgentString = Netdisk115Client.UA_115_BROWSER
                    settings.useWideViewPort = true
                    settings.loadWithOverviewMode = true
                    settings.setSupportZoom(true)
                    settings.builtInZoomControls = true
                    settings.displayZoomControls = false
                    settings.mixedContentMode = WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE
                    webChromeClient = WebChromeClient()
                    webViewClient = object : WebViewClient() {
                        override fun shouldOverrideUrlLoading(view: WebView?, request: WebResourceRequest?): Boolean {
                            val u = request?.url?.toString().orEmpty()
                            return !(u.startsWith("http://") || u.startsWith("https://"))
                        }

                        override fun onPageFinished(view: WebView?, url: String?) {
                            super.onPageFinished(view, url)
                            tryCaptureAndValidate(manual = false)
                        }
                    }
                    loadUrl("https://115.com/")
                    webViewRef = this
                }
            }
        )
    }
}

@Composable
private fun Qr115LoginTab(
    netdisk115Client: Netdisk115Client,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var session by remember { mutableStateOf<Qr115SessionInfo?>(null) }
    var status by remember { mutableStateOf("正在生成 115 登录二维码…") }
    var isExpired by remember { mutableStateOf(false) }
    var loading by remember { mutableStateOf(true) }
    var refreshKey by remember { mutableIntStateOf(0) }

    LaunchedEffect(refreshKey) {
        loading = true
        isExpired = false
        status = "正在生成 115 登录二维码…"
        session = null
        try {
            val info = netdisk115Client.startQrLogin()
            session = info
            loading = false
            status = "请使用手机「115 App」扫一扫登录"
            while (true) {
                delay(2000L)
                val poll = netdisk115Client.pollQrLogin(info)
                status = poll.message
                when (poll.status) {
                    "success" -> {
                        onLoginSuccess()
                        return@LaunchedEffect
                    }
                    "expired", "failed" -> {
                        isExpired = true
                        return@LaunchedEffect
                    }
                }
            }
        } catch (e: Exception) {
            loading = false
            isExpired = true
            status = "115 二维码加载失败：${e.message}"
        }
    }

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .padding(24.dp)
    ) {
        if (loading) {
            Box(
                modifier = Modifier.size(210.dp).clip(RoundedCornerShape(16.dp)).background(ObsidianColors.Card),
                contentAlignment = Alignment.Center
            ) {
                CircularProgressIndicator(color = ObsidianColors.Amber)
            }
        } else if (session != null && !isExpired) {
            QrCodeImage(content = session!!.qrUrl, sizeDp = 220.dp)
        }

        Spacer(Modifier.height(16.dp))
        Text(
            text = status,
            color = if (isExpired) ObsidianColors.Error else ObsidianColors.TextPrimary,
            style = MaterialTheme.typography.bodyMedium
        )
        Spacer(Modifier.height(8.dp))
        Text(
            text = "打开手机 115 App 右上角扫一扫，支持与夸克网盘同时共存",
            color = ObsidianColors.TextMuted,
            style = MaterialTheme.typography.labelMedium
        )
        Spacer(Modifier.height(18.dp))
        OutlinedButton(
            enabled = !loading,
            onClick = { if (!loading) scope.launch { refreshKey++ } },
            shape = RoundedCornerShape(10.dp),
            contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp),
            border = BorderStroke(1.dp, ObsidianColors.Border),
            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
        ) {
            Icon(Icons.Rounded.Refresh, contentDescription = null, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(6.dp))
            Text("刷新二维码", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false)
        }
    }
}

@Composable
private fun Cookie115LoginTab(
    netdisk115Client: Netdisk115Client,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    val clipboard = LocalClipboardManager.current
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current
    var cookieText by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf("") }

    DisposableEffect(Unit) {
        onDispose {
            focusManager.clearFocus()
            keyboardController?.hide()
            hideSoftKeyboard(view)
        }
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .padding(20.dp)
    ) {
        Text(
            text = "粘贴 115 网页版 Cookie（需包含 UID、CID、SEID 字段）",
            color = ObsidianColors.TextSecondary,
            style = MaterialTheme.typography.bodyMedium
        )
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(
            value = cookieText,
            onValueChange = { cookieText = it; error = "" },
            placeholder = { Text("例如：UID=...; CID=...; SEID=...; KID=...", color = ObsidianColors.TextMuted) },
            minLines = 4,
            maxLines = 6,
            colors = OutlinedTextFieldDefaults.colors(
                focusedBorderColor = ObsidianColors.Amber,
                unfocusedBorderColor = ObsidianColors.Border,
                focusedTextColor = ObsidianColors.TextPrimary,
                unfocusedTextColor = ObsidianColors.TextPrimary
            ),
            modifier = Modifier.fillMaxWidth().tvFieldKeyNav(focusManager)
        )
        if (error.isNotBlank()) {
            Spacer(Modifier.height(8.dp))
            Text(error, color = ObsidianColors.Error, style = MaterialTheme.typography.labelMedium)
        }
        Spacer(Modifier.height(16.dp))
        Row(
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.fillMaxWidth()
        ) {
            OutlinedButton(
                onClick = {
                    val clip = clipboard.getText()?.text.orEmpty().trim()
                    if (clip.isNotBlank()) {
                        cookieText = clip
                        error = ""
                    } else {
                        error = "剪贴板为空，请先复制 Cookie"
                    }
                },
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                Icon(Icons.Rounded.ContentPaste, null, modifier = Modifier.size(17.dp))
                Spacer(Modifier.width(4.dp))
                Text("粘贴剪贴板", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
            }
            Button(
                enabled = !busy && cookieText.isNotBlank(),
                onClick = {
                    focusManager.clearFocus()
                    keyboardController?.hide()
                    hideSoftKeyboard(view)
                    busy = true
                    error = ""
                    scope.launch {
                        val prevCookie = netdisk115Client.cookie
                        try {
                            netdisk115Client.setCookie(cookieText.trim(), persist = false)
                            netdisk115Client.validateAndSave()
                            onLoginSuccess()
                        } catch (e: Exception) {
                            netdisk115Client.setCookie(prevCookie, persist = false)
                            error = e.message ?: "115 Cookie 无效或已过期"
                        } finally {
                            busy = false
                        }
                    }
                },
                colors = ButtonDefaults.buttonColors(
                    containerColor = ObsidianColors.Amber,
                    contentColor = ObsidianColors.OnAmber
                ),
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                if (busy) {
                    CircularProgressIndicator(
                        color = ObsidianColors.OnAmber,
                        strokeWidth = 2.dp,
                        modifier = Modifier.size(18.dp)
                    )
                } else {
                    Text("验证并登录", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                }
            }
        }
    }
}

/* ==================== Baidu Netdisk Login Tabs ==================== */

@Composable
private fun QrBaiduLoginTab(
    baidu: BaiduClient,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var session by remember { mutableStateOf<QrBaiduSessionInfo?>(null) }
    var qrBytes by remember { mutableStateOf<ByteArray?>(null) }
    var status by remember { mutableStateOf("正在生成百度登录二维码…") }
    var isExpired by remember { mutableStateOf(false) }
    var loading by remember { mutableStateOf(true) }
    var refreshKey by remember { mutableIntStateOf(0) }

    LaunchedEffect(refreshKey) {
        loading = true
        isExpired = false
        status = "正在生成百度登录二维码…"
        session = null
        qrBytes = null
        try {
            val info = baidu.startQrLogin()
            session = info
            qrBytes = runCatching { baidu.fetchQrImageBytes(info.qrImageUrl) }.getOrNull()
            loading = false
            status = "请使用百度 App / 百度网盘 App 扫码"
            while (true) {
                delay(2000L)
                val poll = baidu.pollQrLogin(info)
                status = if (poll.status == "waiting" && poll.message.contains("已扫码")) {
                    "已扫码，请在手机确认"
                } else {
                    poll.message.ifBlank { "请使用百度 App / 百度网盘 App 扫码" }
                }
                when (poll.status) {
                    "success" -> {
                        onLoginSuccess()
                        return@LaunchedEffect
                    }
                    "expired", "failed" -> {
                        isExpired = true
                        return@LaunchedEffect
                    }
                }
            }
        } catch (e: Exception) {
            loading = false
            isExpired = true
            status = "百度二维码加载失败：${e.message}"
        }
    }

    val decodedBitmap = remember(qrBytes) {
        qrBytes?.let { bytes ->
            runCatching { BitmapFactory.decodeByteArray(bytes, 0, bytes.size) }.getOrNull()
        }
    }

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .padding(24.dp)
    ) {
        if (loading) {
            Box(
                modifier = Modifier.size(210.dp).clip(RoundedCornerShape(16.dp)).background(ObsidianColors.Card),
                contentAlignment = Alignment.Center
            ) {
                CircularProgressIndicator(color = ObsidianColors.Amber)
            }
        } else if (session != null) {
            if (decodedBitmap != null) {
                Box(
                    modifier = Modifier
                        .size(220.dp)
                        .clip(RoundedCornerShape(16.dp))
                        .background(Color.White)
                        .padding(12.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Image(
                        bitmap = decodedBitmap.asImageBitmap(),
                        contentDescription = "百度扫码登录二维码",
                        alpha = if (isExpired) 0.15f else 1f,
                        modifier = Modifier.fillMaxSize()
                    )
                    if (isExpired) {
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .clip(RoundedCornerShape(12.dp))
                                .background(Color(0xCC08090C)),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(
                                text = "二维码已失效",
                                color = ObsidianColors.Error,
                                style = MaterialTheme.typography.titleSmall,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    }
                }
            } else if (!isExpired) {
                QrCodeImage(content = session!!.qrUrl, sizeDp = 220.dp)
            }
        }

        Spacer(Modifier.height(16.dp))
        Text(
            text = status,
            color = if (isExpired) ObsidianColors.Error else ObsidianColors.TextPrimary,
            style = MaterialTheme.typography.bodyMedium
        )
        Spacer(Modifier.height(8.dp))
        Text(
            text = "请使用百度 App / 百度网盘 App 扫码，已扫码后在手机端点击确认即可登录大屏",
            color = ObsidianColors.TextMuted,
            style = MaterialTheme.typography.labelMedium
        )
        Spacer(Modifier.height(18.dp))
        OutlinedButton(
            enabled = !loading,
            onClick = { if (!loading) scope.launch { refreshKey++ } },
            shape = RoundedCornerShape(10.dp),
            contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp),
            border = BorderStroke(1.dp, ObsidianColors.Border),
            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
        ) {
            Icon(Icons.Rounded.Refresh, contentDescription = null, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(6.dp))
            Text("刷新二维码", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false)
        }
    }
}

@Composable
private fun CookieBaiduLoginTab(
    baidu: BaiduClient,
    onLoginSuccess: () -> Unit
) {
    val scope = rememberCoroutineScope()
    val clipboard = LocalClipboardManager.current
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current
    var cookieText by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf("") }

    DisposableEffect(Unit) {
        onDispose {
            focusManager.clearFocus()
            keyboardController?.hide()
            hideSoftKeyboard(view)
        }
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .verticalScroll(rememberScrollState())
            .padding(20.dp)
    ) {
        Text(
            text = "粘贴百度网盘网页版 Cookie（需包含 BDUSS 与 STOKEN 字段）",
            color = ObsidianColors.TextSecondary,
            style = MaterialTheme.typography.bodyMedium
        )
        Spacer(Modifier.height(6.dp))
        Text(
            text = "获取方式：电脑浏览器登录 pan.baidu.com → F12 开发者工具 → Network 任意请求的 Cookie 中复制 BDUSS 与 STOKEN",
            color = ObsidianColors.TextMuted,
            style = MaterialTheme.typography.labelSmall
        )
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(
            value = cookieText,
            onValueChange = { cookieText = it; error = "" },
            placeholder = { Text("例如：BDUSS=...; STOKEN=...", color = ObsidianColors.TextMuted) },
            minLines = 4,
            maxLines = 6,
            colors = OutlinedTextFieldDefaults.colors(
                focusedBorderColor = ObsidianColors.Amber,
                unfocusedBorderColor = ObsidianColors.Border,
                focusedTextColor = ObsidianColors.TextPrimary,
                unfocusedTextColor = ObsidianColors.TextPrimary
            ),
            modifier = Modifier.fillMaxWidth().tvFieldKeyNav(focusManager)
        )
        if (error.isNotBlank()) {
            Spacer(Modifier.height(8.dp))
            Text(error, color = ObsidianColors.Error, style = MaterialTheme.typography.labelMedium)
        }
        Spacer(Modifier.height(16.dp))
        Row(
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.fillMaxWidth()
        ) {
            OutlinedButton(
                onClick = {
                    val clip = clipboard.getText()?.text.orEmpty().trim()
                    if (clip.isNotBlank()) {
                        cookieText = clip
                        error = ""
                    } else {
                        error = "剪贴板为空，请先复制 Cookie"
                    }
                },
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                Icon(Icons.Rounded.ContentPaste, null, modifier = Modifier.size(17.dp))
                Spacer(Modifier.width(4.dp))
                Text("粘贴剪贴板", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
            }
            Button(
                enabled = !busy && cookieText.isNotBlank(),
                onClick = {
                    focusManager.clearFocus()
                    keyboardController?.hide()
                    hideSoftKeyboard(view)
                    busy = true
                    error = ""
                    scope.launch {
                        val prevCookie = baidu.cookie
                        try {
                            baidu.setCookie(cookieText.trim(), persist = false)
                            baidu.validateAndSave()
                            onLoginSuccess()
                        } catch (e: Exception) {
                            baidu.setCookie(prevCookie, persist = false)
                            error = e.message ?: "百度 Cookie 无效或已过期"
                        } finally {
                            busy = false
                        }
                    }
                },
                colors = ButtonDefaults.buttonColors(
                    containerColor = ObsidianColors.Amber,
                    contentColor = ObsidianColors.OnAmber
                ),
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                if (busy) {
                    CircularProgressIndicator(
                        color = ObsidianColors.OnAmber,
                        strokeWidth = 2.dp,
                        modifier = Modifier.size(18.dp)
                    )
                } else {
                    Text("验证并登录", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                }
            }
        }
    }
}
