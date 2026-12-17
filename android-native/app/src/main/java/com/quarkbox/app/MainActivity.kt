package com.quarkbox.app

import android.os.Bundle
import android.view.InputDevice
import android.view.KeyEvent
import android.view.MotionEvent
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.focusGroup
import androidx.compose.foundation.gestures.LocalBringIntoViewSpec
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.interaction.collectIsHoveredAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Cloud
import androidx.compose.material.icons.rounded.History
import androidx.compose.material.icons.rounded.Movie
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Theaters
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.NavigationRail
import androidx.compose.material3.NavigationRailItem
import androidx.compose.material3.NavigationRailItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.VerticalDivider
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.ExperimentalComposeUiApi
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusDirection
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusProperties
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.invisibleToUser
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.quarkbox.app.data.AppUpdateInfo
import com.quarkbox.app.data.BaiduClient
import com.quarkbox.app.data.CustomFolder
import com.quarkbox.app.data.DuplicateConflict
import com.quarkbox.app.data.ExternalPlayerLauncher
import com.quarkbox.app.data.ExternalPlayerOption
import com.quarkbox.app.data.LibrarySyncService
import com.quarkbox.app.data.MediaFile
import com.quarkbox.app.data.MediaItem
import com.quarkbox.app.data.MediaParser
import com.quarkbox.app.data.Netdisk115Client
import com.quarkbox.app.data.QuarkClient
import com.quarkbox.app.data.UpdateDownloadProgress
import com.quarkbox.app.data.UpdateService
import com.quarkbox.app.player.PlayerActivity
import com.quarkbox.app.ui.components.TvSafeMarginBringIntoViewSpec
import com.quarkbox.app.ui.components.tvFocusHighlight
import com.quarkbox.app.ui.screens.AppUpdateDialog
import com.quarkbox.app.ui.screens.CloudBrowserScreen
import com.quarkbox.app.ui.screens.ContinueWatchingScreen
import com.quarkbox.app.ui.screens.CustomFolderDetailScreen
import com.quarkbox.app.ui.screens.DuplicateConflictDialog
import com.quarkbox.app.ui.screens.HomeLibraryScreen
import com.quarkbox.app.ui.screens.MediaDetailScreen
import com.quarkbox.app.ui.screens.QuarkLoginDialog
import com.quarkbox.app.ui.screens.SettingsScreen
import com.quarkbox.app.ui.screens.hideSoftKeyboard
import com.quarkbox.app.ui.theme.AdaptiveLayout
import com.quarkbox.app.ui.theme.ObsidianColors
import com.quarkbox.app.ui.theme.QuarkBoxTheme
import com.quarkbox.app.ui.theme.computeAdaptiveLayout
import com.quarkbox.app.ui.theme.isTelevisionDevice
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import java.io.File

private enum class AppTab(val label: String, val icon: ImageVector) {
    LIBRARY("片库", Icons.Rounded.Movie),
    HISTORY("续播", Icons.Rounded.History),
    CLOUD("网盘", Icons.Rounded.Cloud),
    SETTINGS("设置", Icons.Rounded.Settings)
}

class MainActivity : ComponentActivity() {
    private val remoteDetectedState = mutableStateOf(false)

    override fun dispatchTouchEvent(event: MotionEvent): Boolean {
        if (remoteDetectedState.value && event.actionMasked == MotionEvent.ACTION_DOWN &&
            event.isFromSource(InputDevice.SOURCE_TOUCHSCREEN) &&
            !isTelevisionDevice(this) && !QuarkBoxApp.instance.store.prefsFlow.value.tvModeOverride
        ) {
            remoteDetectedState.value = false
        }
        return super.dispatchTouchEvent(event)
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (event.action == KeyEvent.ACTION_DOWN &&
            event.device?.keyboardType != InputDevice.KEYBOARD_TYPE_ALPHABETIC
        ) {
            when (event.keyCode) {
                KeyEvent.KEYCODE_DPAD_UP,
                KeyEvent.KEYCODE_DPAD_DOWN,
                KeyEvent.KEYCODE_DPAD_LEFT,
                KeyEvent.KEYCODE_DPAD_RIGHT,
                KeyEvent.KEYCODE_DPAD_CENTER,
                KeyEvent.KEYCODE_MENU -> remoteDetectedState.value = true
            }
        }
        return super.dispatchKeyEvent(event)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge(
            statusBarStyle = SystemBarStyle.dark(android.graphics.Color.TRANSPARENT),
            navigationBarStyle = SystemBarStyle.dark(android.graphics.Color.TRANSPARENT)
        )
        setContent {
            QuarkBoxTheme {
                QuarkBoxRootApp(remoteDetected = remoteDetectedState.value)
            }
        }
    }
}

@OptIn(ExperimentalComposeUiApi::class, ExperimentalFoundationApi::class)
@Composable
private fun QuarkBoxRootApp(remoteDetected: Boolean = false) {
    val app = QuarkBoxApp.instance
    val store = app.store
    val quark = app.quarkClient
    val net115 = app.netdisk115Client
    val baidu = app.baiduClient
    val metadata = app.metadataService
    val scanner = app.scanner
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val snackbarHostState = remember { SnackbarHostState() }

    val config by store.configFlow.collectAsState()
    val library by store.libraryFlow.collectAsState()
    val progressMap by store.progressFlow.collectAsState()
    val prefs by store.prefsFlow.collectAsState()
    val scanState by scanner.stateFlow.collectAsState()
    val pendingDuplicateConflicts by scanner.pendingDuplicateConflicts.collectAsState()

    val quarkLoggedIn = config.cookies.contains("__puus=") || config.cookies.contains("__pus=")
    val net115LoggedIn = config.cookies115.contains("UID=") &&
        (config.cookies115.contains("CID=") || config.cookies115.contains("SEID=") || config.cookies115.contains("KID="))
    val baiduLoggedIn = config.cookiesBaidu.contains("BDUSS=")
    val loggedIn = quarkLoggedIn || net115LoggedIn || baiduLoggedIn

    var currentTab by rememberSaveable { mutableStateOf(AppTab.LIBRARY) }
    var selectedDetailId by rememberSaveable { mutableStateOf<String?>(null) }
    var cinemaDesignMode by rememberSaveable { mutableStateOf(false) }
    var selectedCustomFolderId by rememberSaveable { mutableStateOf<String?>(null) }
    var openRematchOnDetail by remember { mutableStateOf(false) }
    var showLoginDialog by remember { mutableStateOf(false) }
    var loginInitialProvider by remember { mutableStateOf("quark") }
    var cloudRequestedProvider by remember { mutableStateOf<String?>(null) }
    var cloudRequestedProviderToken by remember { mutableIntStateOf(0) }
    val detectedExternalPlayers = remember(context) { ExternalPlayerLauncher.detectInstalledPlayers(context) }
    var pendingExternalPick by remember { mutableStateOf<Pair<MediaItem, MediaFile>?>(null) }

    val exportSyncLauncher = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        runCatching {
            val json = LibrarySyncService.buildExportJson(store)
            context.contentResolver.openOutputStream(uri)?.use { it.write(json.toByteArray(Charsets.UTF_8)) }
        }.onSuccess {
            scope.launch { snackbarHostState.showSnackbar("已导出跨端片库 JSON（不含任何 Cookie）") }
        }.onFailure { err ->
            scope.launch { snackbarHostState.showSnackbar("导出失败：${err.message}") }
        }
    }

    val importSyncLauncher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        runCatching {
            val txt = context.contentResolver.openInputStream(uri)?.bufferedReader(Charsets.UTF_8)?.use { it.readText() }
                ?: error("读取文件失败")
            LibrarySyncService.importSyncJson(store, txt)
        }.onSuccess { res ->
            scope.launch { snackbarHostState.showSnackbar("导入完成：合并 ${res.mergedItems} 部影视，${res.mergedProgress} 条进度") }
        }.onFailure { err ->
            scope.launch { snackbarHostState.showSnackbar("导入失败：${err.message}") }
        }
    }

    // GitHub Release Auto-Update state
    var checkingUpdate by remember { mutableStateOf(false) }
    var availableUpdate by remember { mutableStateOf<AppUpdateInfo?>(null) }
    var lastAutoCheckMs by remember { mutableLongStateOf(0L) }
    var autoPromptedVersion by remember { mutableStateOf("") }
    var updateInfo by remember { mutableStateOf<AppUpdateInfo?>(null) }
    var updateDownloading by remember { mutableStateOf(false) }
    var updateProgress by remember { mutableStateOf<UpdateDownloadProgress?>(null) }
    var updateError by remember { mutableStateOf("") }
    var updateNeedPerm by remember { mutableStateOf(false) }
    var downloadedApk by remember { mutableStateOf<File?>(null) }
    var downloadJob by remember { mutableStateOf<Job?>(null) }

    fun triggerCheckUpdate(silent: Boolean = false) {
        if (checkingUpdate) return
        checkingUpdate = true
        scope.launch {
            try {
                val info = UpdateService.checkForUpdate()
                lastAutoCheckMs = System.currentTimeMillis()
                if (info.hasUpdate) {
                    availableUpdate = info
                    if (!silent || autoPromptedVersion != info.latestVersion) {
                        autoPromptedVersion = info.latestVersion
                        updateError = ""
                        updateProgress = null
                        updateNeedPerm = false
                        downloadedApk = null
                        updateInfo = info
                    }
                } else {
                    availableUpdate = null
                    if (!silent) {
                        snackbarHostState.showSnackbar("当前已是最新版本 (v${BuildConfig.VERSION_NAME})")
                    }
                }
            } catch (e: Exception) {
                if (!silent) {
                    snackbarHostState.showSnackbar("检查更新失败：${e.message ?: "请检查网络或代理"}")
                }
            } finally {
                checkingUpdate = false
            }
        }
    }

    LaunchedEffect(Unit) {
        kotlinx.coroutines.delay(2500L)
        triggerCheckUpdate(silent = true)
    }

    val lifecycleOwner = LocalLifecycleOwner.current
    DisposableEffect(lifecycleOwner) {
        val observer = LifecycleEventObserver { _, event ->
            if (event == Lifecycle.Event.ON_RESUME) {
                val now = System.currentTimeMillis()
                if (lastAutoCheckMs > 0L && now - lastAutoCheckMs >= 6L * 3600L * 1000L) {
                    triggerCheckUpdate(silent = true)
                }
            }
        }
        lifecycleOwner.lifecycle.addObserver(observer)
        onDispose { lifecycleOwner.lifecycle.removeObserver(observer) }
    }

    fun installApkIfPermitted(apk: File) {
        if (!UpdateService.canInstallPackages(context)) {
            updateNeedPerm = true
            UpdateService.openInstallPermissionSettings(context)
        } else {
            updateNeedPerm = false
            runCatching { UpdateService.launchApkInstaller(context, apk) }
                .onFailure { updateError = "无法调起系统安装器：${it.message}" }
        }
    }

    // Silently refresh account info & pull Quark cloud sync snapshot on launch / Quark login
    LaunchedEffect(quarkLoggedIn, net115LoggedIn, baiduLoggedIn) {
        if (quarkLoggedIn && config.user == null) {
            runCatching { quark.validateAndSave() }
        }
        if (net115LoggedIn && config.user115 == null) {
            runCatching { net115.validateAndSave() }
        }
        if (baiduLoggedIn && config.userBaidu == null) {
            runCatching { baidu.validateAndSave() }
        }
        if (quarkLoggedIn && store.config.autoCloudSync) {
            val res = LibrarySyncService.pullFromQuarkCloud(store, quark)
            if (res != null && (res.mergedItems > 0 || res.mergedProgress > 0)) {
                snackbarHostState.showSnackbar("已自动同步夸克云端片库（${res.mergedItems} 部影视 / ${res.mergedProgress} 条进度）")
            }
        }
    }

    // Show concise toast & auto-push cloud sync when scan finishes
    LaunchedEffect(scanState.phase, scanState.message) {
        if (scanState.phase == "done") {
            if (quarkLoggedIn && store.config.autoCloudSync) {
                scope.launch { LibrarySyncService.pushToQuarkCloud(store, quark) }
            }
            val message = scanState.message
            if (message.isNotBlank()) {
                scope.launch { snackbarHostState.showSnackbar(message) }
            }
        }
    }

    // BackHandler moved inside BoxWithConstraints where adaptive.useNavigationRail is computed

    fun launchExternalWithPackage(item: MediaItem, file: MediaFile, packageName: String) {
        scope.launch { snackbarHostState.showSnackbar("正在解析原画直链并调起外部播放器…") }
        scope.launch {
            try {
                val prov = file.provider.trim().lowercase()
                val is115 = prov == "115"
                val isBaidu = prov == "baidu"
                val info = when {
                    is115 -> {
                        val pc = file.pickCode.ifBlank { file.fid }
                        net115.getPlayStream(pc, prefer = "original")
                    }
                    isBaidu -> baidu.getPlayStream(
                        file.fid,
                        file.pickCode.ifBlank { file.path },
                        prefer = "original"
                    )
                    else -> quark.getPlayStream(file.fid, prefer = "original")
                }
                val target = info.all.firstOrNull {
                    it.resolution.equals("original", true) || it.resolution.equals("raw", true) || it.format.equals("direct", true)
                } ?: info.selected
                val isDirect = target.resolution.equals("original", true) || target.resolution.equals("raw", true) || target.format.equals("direct", true)
                val ck = when {
                    is115 -> target.cookie.ifBlank { net115.cookie }
                    isBaidu -> target.cookie.ifBlank { baidu.cookie }
                    else -> target.cookie.ifBlank { quark.cookie }
                }
                val ua = when {
                    is115 -> target.userAgent.ifBlank { Netdisk115Client.UA_115_BROWSER }
                    isBaidu -> target.userAgent.ifBlank { BaiduClient.UA_BAIDU_DOWNLOAD }
                    else -> target.userAgent.ifBlank { QuarkClient.PC_CLIENT_UA }
                }
                val ref = when {
                    is115 -> target.referer.ifBlank { Netdisk115Client.REFERER_115 }
                    isBaidu -> target.referer.ifBlank { BaiduClient.REFERER_BAIDU }
                    else -> target.referer.ifBlank { "https://pan.quark.cn/" }
                }
                val orig = when {
                    is115 -> Netdisk115Client.ORIGIN_115
                    isBaidu -> BaiduClient.ORIGIN_BAIDU
                    else -> "https://pan.quark.cn"
                }
                val title = if (item.isTv && file.episode != null) "${item.title} · 第${file.episode}集" else item.title
                ExternalPlayerLauncher.launch(
                    context = context,
                    title = title,
                    remoteUrl = target.url,
                    cookie = ck,
                    userAgent = ua,
                    referer = ref,
                    origin = orig,
                    knownSize = if (target.size > 0L) target.size else file.size,
                    ext = file.ext.ifBlank { "mkv" },
                    isDirectRaw = isDirect,
                    preferredPackage = packageName
                ).onFailure { err ->
                    snackbarHostState.showSnackbar("调起外部播放器失败：${err.message ?: "请先安装芝杜 / Kodi / Nova / MX / VLC"}")
                }
            } catch (e: Exception) {
                snackbarHostState.showSnackbar("获取片源失败：${e.message ?: "请稍后重试"}")
            }
        }
    }

    fun launchExternalPlayback(item: MediaItem, file: MediaFile) {
        val savedPkg = prefs.externalPlayerPackage
        if (savedPkg.isNotBlank()) {
            launchExternalWithPackage(item, file, savedPkg)
        } else if (detectedExternalPlayers.size >= 2) {
            pendingExternalPick = item to file
        } else {
            launchExternalWithPackage(item, file, detectedExternalPlayers.firstOrNull()?.packageName.orEmpty())
        }
    }

    fun launchPlayback(itemId: String, fid: String) {
        val item = store.findMediaItem(itemId)
        val file = item?.files?.firstOrNull { it.fid == fid } ?: item?.files?.firstOrNull()
        if (item != null && file != null && MediaParser.isBlurayIso(file.name)) {
            scope.launch { snackbarHostState.showSnackbar("蓝光 ISO 原盘已自动交由外部播放器播放（推荐芝杜 / Kodi）") }
            launchExternalPlayback(item, file)
            return
        }
        context.startActivity(PlayerActivity.createIntent(context, itemId, fid))
    }

    fun launchDirectPlayback(fid: String, title: String, provider: String = "quark", pickCode: String = "") {
        context.startActivity(PlayerActivity.createDirectIntent(context, fid, title, provider, pickCode))
    }

    val isTvMode = remember(prefs.tvModeOverride, remoteDetected) {
        isTelevisionDevice(context) || prefs.tvModeOverride || remoteDetected
    }
    val rootFocusManager = LocalFocusManager.current
    val rootKeyboardController = LocalSoftwareKeyboardController.current
    val rootView = LocalView.current
    val sidebarFocusRequesters = remember { AppTab.entries.associateWith { FocusRequester() } }
    val contentFocusRequester = remember { FocusRequester() }
    val detailFocusRequester = remember { FocusRequester() }
    val folderDetailFocusRequester = remember { FocusRequester() }
    val rightPaneFocusRequester = remember { FocusRequester() }
    var sidebarHasFocus by remember { mutableStateOf(false) }
    var detailHasFocus by remember { mutableStateOf(false) }
    var folderDetailHasFocus by remember { mutableStateOf(false) }
    var anyAppFocus by remember { mutableStateOf(false) }
    var pendingFocusRightToken by remember { mutableIntStateOf(0) }
    var homeFocusRestoreToken by remember { mutableIntStateOf(0) }

    fun focusRightContentNow(): Boolean {
        if (runCatching { contentFocusRequester.requestFocus() }.isSuccess) return true
        if (runCatching { rightPaneFocusRequester.requestFocus() }.isSuccess) return true
        return rootFocusManager.moveFocus(FocusDirection.Right)
    }

    fun moveFocusToRightForTab(tab: AppTab): Boolean {
        rootKeyboardController?.hide()
        hideSoftKeyboard(rootView, clearViewFocus = false)
        if (selectedDetailId != null || currentTab != tab) {
            openRematchOnDetail = false
            selectedDetailId = null
            currentTab = tab
            pendingFocusRightToken++
            return true
        }
        if (focusRightContentNow()) return true
        pendingFocusRightToken++
        return true
    }

    LaunchedEffect(pendingFocusRightToken) {
        if (pendingFocusRightToken <= 0) return@LaunchedEffect
        for (waitMs in longArrayOf(40L, 70L, 100L, 140L)) {
            kotlinx.coroutines.delay(waitMs)
            if (!sidebarHasFocus && anyAppFocus) break
            if (runCatching { contentFocusRequester.requestFocus() }.isSuccess) break
            if (runCatching { rightPaneFocusRequester.requestFocus() }.isSuccess) break
        }
    }

    LaunchedEffect(isTvMode) {
        if (isTvMode) {
            kotlinx.coroutines.delay(180L)
            if (selectedDetailId == null && !anyAppFocus && !sidebarHasFocus) {
                runCatching { sidebarFocusRequesters[currentTab]?.requestFocus() }
            }
        }
    }

    LaunchedEffect(selectedDetailId, isTvMode) {
        if (selectedDetailId == null) {
            detailHasFocus = false
        }
        if (!isTvMode) return@LaunchedEffect
        if (selectedDetailId != null) {
            for (waitMs in longArrayOf(60L, 120L, 200L)) {
                kotlinx.coroutines.delay(waitMs)
                if (detailHasFocus) break
                runCatching { detailFocusRequester.requestFocus() }
            }
        } else {
            kotlinx.coroutines.delay(340L)
            if (!anyAppFocus) {
                if (runCatching { contentFocusRequester.requestFocus() }.isFailure) {
                    runCatching { sidebarFocusRequesters[currentTab]?.requestFocus() }
                }
            }
        }
    }

    LaunchedEffect(selectedCustomFolderId, isTvMode) {
        if (selectedCustomFolderId == null) {
            folderDetailHasFocus = false
            return@LaunchedEffect
        }
        if (!isTvMode) return@LaunchedEffect
        for (waitMs in longArrayOf(60L, 120L, 200L)) {
            kotlinx.coroutines.delay(waitMs)
            if (folderDetailHasFocus) break
            runCatching { folderDetailFocusRequester.requestFocus() }
        }
    }

    QuarkBoxTheme(isTv = isTvMode) {
    val bringIntoViewSpec = if (isTvMode) TvSafeMarginBringIntoViewSpec else LocalBringIntoViewSpec.current
    CompositionLocalProvider(LocalBringIntoViewSpec provides bringIntoViewSpec) {
    BoxWithConstraints(
        modifier = Modifier
            .fillMaxSize()
            .background(ObsidianColors.Bg)
            .onFocusChanged { anyAppFocus = it.hasFocus }
    ) {
        val adaptive = computeAdaptiveLayout(maxWidth, maxHeight, isTv = isTvMode)
        val detailItem = remember(selectedDetailId, library) {
            selectedDetailId?.let { id -> library.firstOrNull { it.id == id } }
        }
        LaunchedEffect(selectedDetailId, detailItem == null) {
            if (selectedDetailId != null && detailItem == null) {
                openRematchOnDetail = false
                selectedDetailId = null
                homeFocusRestoreToken++
                if (isTvMode) pendingFocusRightToken++
            }
        }

        BackHandler(
            enabled = detailItem == null && (
                (isTvMode && adaptive.useNavigationRail && !sidebarHasFocus) ||
                    currentTab != AppTab.LIBRARY
                )
        ) {
            when {
                isTvMode && adaptive.useNavigationRail && !sidebarHasFocus -> {
                    runCatching { sidebarFocusRequesters[currentTab]?.requestFocus() }
                }
                currentTab != AppTab.LIBRARY -> {
                    currentTab = AppTab.LIBRARY
                    if (isTvMode && adaptive.useNavigationRail) {
                        runCatching { sidebarFocusRequesters[AppTab.LIBRARY]?.requestFocus() }
                    }
                }
            }
        }

        Scaffold(
            containerColor = ObsidianColors.Bg,
            snackbarHost = { SnackbarHost(snackbarHostState) },
            bottomBar = {
                // Phone Compact mode -> sleek bottom NavigationBar (hidden on Detail page)
                if (!adaptive.useNavigationRail && detailItem == null) {
                    Column {
                        HorizontalDivider(color = ObsidianColors.BorderSubtle)
                        NavigationBar(
                            containerColor = ObsidianColors.Surface,
                            tonalElevation = 0.dp
                        ) {
                            AppTab.entries.forEach { tab ->
                                val selected = currentTab == tab
                                val showUpdDot = tab == AppTab.SETTINGS && availableUpdate != null
                                NavigationBarItem(
                                    selected = selected,
                                    onClick = {
                                        rootFocusManager.clearFocus()
                                        rootKeyboardController?.hide()
                                        currentTab = tab
                                    },
                                    icon = {
                                        Box {
                                            Icon(tab.icon, contentDescription = tab.label)
                                            if (showUpdDot) {
                                                Box(
                                                    modifier = Modifier
                                                        .size(8.dp)
                                                        .align(Alignment.TopEnd)
                                                        .clip(CircleShape)
                                                        .background(ObsidianColors.AmberBright)
                                                )
                                            }
                                        }
                                    },
                                    label = { Text(tab.label, fontWeight = if (selected) FontWeight.Bold else FontWeight.Normal) },
                                    colors = NavigationBarItemDefaults.colors(
                                        selectedIconColor = ObsidianColors.OnAmber,
                                        selectedTextColor = ObsidianColors.AmberBright,
                                        indicatorColor = ObsidianColors.Amber,
                                        unselectedIconColor = ObsidianColors.TextSecondary,
                                        unselectedTextColor = ObsidianColors.TextMuted
                                    )
                                )
                            }
                        }
                    }
                }
            }
        ) { innerPadding ->
            Row(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(bottom = innerPadding.calculateBottomPadding())
                    .statusBarsPadding()
            ) {
                // Tablet / Foldable / Landscape -> persistent Obsidian NavigationRail or Cinema Sidebar
                if (adaptive.useNavigationRail) {
                    TabletNavigationChrome(
                        adaptive = adaptive,
                        currentTab = currentTab,
                        hasUpdateBadge = availableUpdate != null,
                        tabFocusRequesters = sidebarFocusRequesters,
                        onSidebarFocusChanged = { sidebarHasFocus = it },
                        onMoveFocusRight = { tab -> moveFocusToRightForTab(tab) },
                        cinemaDesignMode = cinemaDesignMode,
                        onToggleCinemaDesignMode = {
                            cinemaDesignMode = !cinemaDesignMode
                            if (!cinemaDesignMode && selectedCustomFolderId == null) {
                                homeFocusRestoreToken++
                            }
                            if (currentTab != AppTab.LIBRARY) currentTab = AppTab.LIBRARY
                            if (isTvMode) pendingFocusRightToken++
                        },
                        onSelectTab = { tab ->
                            rootKeyboardController?.hide()
                            hideSoftKeyboard(rootView, clearViewFocus = false)
                            if (selectedDetailId != null) {
                                openRematchOnDetail = false
                                selectedDetailId = null
                            }
                            if (currentTab == tab && adaptive.isTv && selectedDetailId == null) {
                                moveFocusToRightForTab(tab)
                            } else {
                                currentTab = tab
                            }
                        }
                    )
                    VerticalDivider(color = ObsidianColors.BorderSubtle)
                }

                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxHeight()
                        .focusRequester(rightPaneFocusRequester)
                        .focusGroup()
                ) {
                    // Layer 1: Preserved Tab Content (stays mounted behind Detail so scroll/collection/folder state never resets)
                    val isDetailOpen = detailItem != null
                    val selectedCustomFolder = selectedCustomFolderId?.let { fid ->
                        config.customFolders.firstOrNull { it.id == fid }
                    }
                    LaunchedEffect(selectedCustomFolderId, selectedCustomFolder == null) {
                        if (selectedCustomFolderId != null && selectedCustomFolder == null) {
                            selectedCustomFolderId = null
                        }
                    }
                    val isFolderOpen = selectedCustomFolder != null
                    Box(
                        modifier = Modifier
                            .fillMaxSize()
                            .focusProperties {
                                if (isDetailOpen || isFolderOpen) {
                                    enter = { FocusRequester.Cancel }
                                }
                            }
                            .focusGroup()
                            .then(
                                if (isDetailOpen || isFolderOpen) {
                                    Modifier.clearAndSetSemantics { invisibleToUser() }
                                } else {
                                    Modifier
                                }
                            )
                    ) {
                        AnimatedContent(
                            targetState = currentTab,
                            transitionSpec = {
                                val dir = if (targetState.ordinal >= initialState.ordinal) 1 else -1
                                (fadeIn(tween(230, easing = FastOutSlowInEasing)) +
                                    slideInHorizontally(tween(250, easing = FastOutSlowInEasing)) { dir * it / 18 }) togetherWith
                                    (fadeOut(tween(150)) +
                                        slideOutHorizontally(tween(180)) { -dir * it / 24 })
                            },
                            label = "tabNav"
                        ) { tab ->
                            val isCurrentTarget = tab == currentTab
                            Box(
                                modifier = Modifier
                                    .fillMaxSize()
                                    .focusProperties {
                                        if (!isCurrentTarget) {
                                            enter = { FocusRequester.Cancel }
                                        }
                                    }
                                    .focusGroup()
                            ) {
                                when (tab) {
                                    AppTab.LIBRARY -> HomeLibraryScreen(
                                        library = library,
                                        progressMap = progressMap,
                                        config = config,
                                        scanState = scanState,
                                        store = store,
                                        adaptive = adaptive,
                                        loggedIn = loggedIn,
                                        contentFocusRequester = contentFocusRequester,
                                        isVisible = (detailItem == null && selectedCustomFolder == null && isCurrentTarget),
                                        restoreFocusToken = homeFocusRestoreToken,
                                        cinemaDesignMode = cinemaDesignMode,
                                        onToggleCinemaDesignMode = {
                                            cinemaDesignMode = !cinemaDesignMode
                                            if (isTvMode) homeFocusRestoreToken++
                                        },
                                        onOpenCustomFolder = { folder -> selectedCustomFolderId = folder.id },
                                        onStatusMessage = { msg ->
                                            scope.launch { snackbarHostState.showSnackbar(msg) }
                                        },
                                        onLoginClick = { showLoginDialog = true },
                                        onChooseFolders = {
                                            currentTab = AppTab.CLOUD
                                            if (isTvMode) pendingFocusRightToken++
                                        },
                                        onSyncNow = { scanner.startScan() },
                                        onCancelScan = { scanner.cancel() },
                                        onOpenDetail = {
                                            openRematchOnDetail = false
                                            selectedDetailId = it.id
                                        },
                                        onPlayItem = { it, fid ->
                                            launchPlayback(it.id, fid ?: it.defaultFid)
                                        },
                                        onEditItem = {
                                            openRematchOnDetail = true
                                            selectedDetailId = it.id
                                        },
                                        onDeleteItem = { id ->
                                            store.removeMediaItem(id)
                                            scope.launch { snackbarHostState.showSnackbar("已从本地片库移除") }
                                        }
                                    )

                                    AppTab.HISTORY -> ContinueWatchingScreen(
                                        library = library,
                                        progressMap = progressMap,
                                        store = store,
                                        adaptive = adaptive,
                                        contentFocusRequester = contentFocusRequester,
                                        onPlayItem = { it, fid -> launchPlayback(it.id, fid) },
                                        onOpenDetail = { selectedDetailId = it.id },
                                        onRemoveProgress = { store.removeProgress(it) },
                                        onBrowseLibrary = {
                                            currentTab = AppTab.LIBRARY
                                            if (isTvMode) pendingFocusRightToken++
                                        }
                                    )

                                    AppTab.CLOUD -> CloudBrowserScreen(
                                        quarkClient = quark,
                                        netdisk115Client = net115,
                                        baiduClient = baidu,
                                        config = config,
                                        quarkLoggedIn = quarkLoggedIn,
                                        net115LoggedIn = net115LoggedIn,
                                        adaptive = adaptive,
                                        contentFocusRequester = contentFocusRequester,
                                        isVisible = (detailItem == null && isCurrentTarget),
                                        sidebarFocusRequester = if (adaptive.useNavigationRail) sidebarFocusRequesters[AppTab.CLOUD] else null,
                                        requestedProvider = cloudRequestedProvider,
                                        requestedProviderToken = cloudRequestedProviderToken,
                                        onLoginClick = { prov ->
                                            loginInitialProvider = prov
                                            showLoginDialog = true
                                        },
                                        onSaveRootsAndScan = { roots ->
                                            store.updateConfig { it.copy(scanRoots = roots) }
                                            currentTab = AppTab.LIBRARY
                                            if (isTvMode) pendingFocusRightToken++
                                            scanner.startScan(roots)
                                        },
                                        onAppendRootAndScan = { extra ->
                                            currentTab = AppTab.LIBRARY
                                            if (isTvMode) pendingFocusRightToken++
                                            scanner.startAppendScan(listOf(extra))
                                        },
                                        onRemoveSavedRoot = { rm ->
                                            val nextRoots = config.scanRoots.filterNot {
                                                (it.provider.ifBlank { "quark" }) == (rm.provider.ifBlank { "quark" }) && it.fid == rm.fid
                                            }
                                            store.updateConfig { it.copy(scanRoots = nextRoots) }
                                            scope.launch { snackbarHostState.showSnackbar("已移除目录：${rm.name}") }
                                        },
                                        onDirectPlayFile = { entry ->
                                            launchDirectPlayback(entry.fid, entry.name, entry.provider, entry.pickCode)
                                        }
                                    )

                                    AppTab.SETTINGS -> SettingsScreen(
                                        config = config,
                                        prefs = prefs,
                                        libraryCount = library.size,
                                        quarkLoggedIn = quarkLoggedIn,
                                        net115LoggedIn = net115LoggedIn,
                                        baiduLoggedIn = baiduLoggedIn,
                                        adaptive = adaptive,
                                        externalPlayers = detectedExternalPlayers,
                                        contentFocusRequester = contentFocusRequester,
                                        sidebarFocusRequester = if (adaptive.useNavigationRail) sidebarFocusRequesters[AppTab.SETTINGS] else null,
                                        onLoginClick = { prov ->
                                            loginInitialProvider = prov
                                            showLoginDialog = true
                                        },
                                        onLogoutQuarkClick = {
                                            quark.clearAuth()
                                            scope.launch { snackbarHostState.showSnackbar("已退出夸克账号") }
                                        },
                                        onLogout115Click = {
                                            net115.clearAuth()
                                            scope.launch { snackbarHostState.showSnackbar("已断开 115 网盘") }
                                        },
                                        onLogoutBaiduClick = {
                                            baidu.clearAuth()
                                            scope.launch { snackbarHostState.showSnackbar("已断开百度网盘") }
                                        },
                                        onAddBaiduFolderClick = {
                                            cloudRequestedProvider = "baidu"
                                            cloudRequestedProviderToken++
                                            currentTab = AppTab.CLOUD
                                            if (isTvMode) pendingFocusRightToken++
                                        },
                                        onClearDuplicatePlatformChoices = {
                                            store.clearDuplicatePlatformChoices()
                                            scope.launch { snackbarHostState.showSnackbar("已清除跨网盘重复平台记忆") }
                                        },
                                        onUpdateAutoMatch = { enabled ->
                                            store.updateConfig { it.copy(autoMatch = enabled) }
                                        },
                                        onUpdateSmartIntentFilter = { enabled ->
                                            store.updateConfig { it.copy(smartIntentFilter = enabled) }
                                        },
                                        onUpdatePreferOriginalStream = { enabled ->
                                            store.updateConfig { it.copy(preferOriginalStream = enabled) }
                                        },
                                        onUpdatePrefs = { transform -> store.updatePrefs(transform) },
                                        onUpdateTmdbConfig = { prefer, apiKey, apiBase, imgBase ->
                                            store.updateConfig {
                                                it.copy(
                                                    preferTmdbScraper = prefer,
                                                    tmdbApiKey = apiKey.trim(),
                                                    tmdbApiBase = apiBase.trim().ifBlank { "https://api.tmdb.org/3" },
                                                    tmdbImageBase = imgBase.trim().ifBlank { "https://image.tmdb.org/t/p/w500" }
                                                )
                                            }
                                        },
                                        onTestTmdb = { k, b -> metadata.testTmdbConnection(k, b) },
                                        onLanSyncPull = { url -> LibrarySyncService.syncFromLanUrl(url, store) },
                                        onExportSyncJson = {
                                            runCatching {
                                                exportSyncLauncher.launch("quarkbox-library-sync.json")
                                            }.onFailure { err ->
                                                scope.launch { snackbarHostState.showSnackbar("当前系统不支持文件选择器：${err.message}") }
                                            }
                                        },
                                        onImportSyncJson = {
                                            runCatching {
                                                importSyncLauncher.launch(arrayOf("application/json", "*/*"))
                                            }.onFailure { err ->
                                                scope.launch { snackbarHostState.showSnackbar("当前系统不支持文件选择器：${err.message}") }
                                            }
                                        },
                                        onToggleAutoCloudSync = { enabled ->
                                            store.updateConfig { it.copy(autoCloudSync = enabled) }
                                        },
                                        onCloudSyncNow = {
                                            val pull = LibrarySyncService.pullFromQuarkCloud(store, quark)
                                            val pushed = LibrarySyncService.pushToQuarkCloud(store, quark, forceIfEmpty = true)
                                            val mi = pull?.mergedItems ?: 0
                                            val mp = pull?.mergedProgress ?: 0
                                            if (pushed) "云端同步完成：合并 $mi 部影视 / $mp 条进度并已更新云端快照"
                                            else "云端同步完成：合并 $mi 部影视 / $mp 条进度"
                                        },
                                        onSyncNow = {
                                            currentTab = AppTab.LIBRARY
                                            scanner.startScan()
                                        },
                                        onDeepReorganize = {
                                            currentTab = AppTab.LIBRARY
                                            scanner.startScan(forceRevalidateMeta = true)
                                        },
                                        onEnrichPosters = {
                                            currentTab = AppTab.LIBRARY
                                            scanner.enrichMissingPosters()
                                        },
                                        onClearCovers = {
                                            val n = store.clearCoverCache()
                                            scope.launch { snackbarHostState.showSnackbar("已清理 $n 张本地海报缓存") }
                                        },
                                        onClearLibrary = {
                                            store.clearLibrary()
                                            scope.launch { snackbarHostState.showSnackbar("已清空本地片库") }
                                        },
                                        checkingUpdate = checkingUpdate,
                                        availableUpdate = availableUpdate,
                                        onCheckUpdate = {
                                            val pending = availableUpdate
                                            if (pending != null && pending.hasUpdate) {
                                                updateError = ""
                                                updateProgress = null
                                                updateNeedPerm = false
                                                downloadedApk = null
                                                updateInfo = pending
                                            } else {
                                                triggerCheckUpdate(silent = false)
                                            }
                                        }
                                    )
                                }
                            }
                        }
                    }

                    // Layer 2: MediaDetailScreen overlay (composed after Layer 1 so its BackHandler has highest priority)
                    AnimatedContent(
                        targetState = selectedCustomFolder?.id,
                        transitionSpec = {
                            (fadeIn(tween(220)) + slideInVertically(tween(260)) { it / 18 }) togetherWith
                                (fadeOut(tween(160)) + slideOutVertically(tween(200)) { it / 20 })
                        },
                        label = "customFolderOverlay"
                    ) { folderId ->
                        val isCurrentFolder = folderId == selectedCustomFolder?.id
                        val activeFolder = folderId?.let { id -> config.customFolders.firstOrNull { it.id == id } }
                        if (activeFolder != null) {
                            BackHandler(enabled = isCurrentFolder) {
                                selectedCustomFolderId = null
                                homeFocusRestoreToken++
                            }
                            Box(
                                modifier = Modifier
                                    .fillMaxSize()
                                    .background(ObsidianColors.Bg)
                                    .onFocusChanged { if (isCurrentFolder) folderDetailHasFocus = it.hasFocus }
                                    .focusProperties {
                                        if (!isCurrentFolder) {
                                            enter = { FocusRequester.Cancel }
                                        }
                                    }
                                    .focusGroup()
                            ) {
                                CustomFolderDetailScreen(
                                    folder = activeFolder,
                                    allFolders = config.customFolders,
                                    library = library,
                                    progressMap = progressMap,
                                    store = store,
                                    adaptive = adaptive,
                                    isVisible = isCurrentFolder,
                                    designMode = cinemaDesignMode,
                                    contentFocusRequester = folderDetailFocusRequester,
                                    onToggleDesignMode = { cinemaDesignMode = !cinemaDesignMode },
                                    onBack = {
                                        selectedCustomFolderId = null
                                        homeFocusRestoreToken++
                                    },
                                    onPlayItem = { it, fid -> launchPlayback(it.id, fid ?: it.defaultFid) },
                                    onOpenDetail = { item ->
                                        openRematchOnDetail = false
                                        selectedDetailId = item.id
                                    }
                                )
                            }
                        }
                    }

                    AnimatedContent(
                        targetState = detailItem?.id,
                        transitionSpec = {
                            val enteringDetail = initialState == null && targetState != null
                            val leavingDetail = initialState != null && targetState == null
                            when {
                                enteringDetail -> {
                                    (fadeIn(tween(280, easing = FastOutSlowInEasing)) +
                                        scaleIn(initialScale = 0.94f, animationSpec = tween(300, easing = FastOutSlowInEasing)) +
                                        slideInVertically(tween(300, easing = FastOutSlowInEasing)) { it / 16 }) togetherWith
                                        (fadeOut(tween(180)) +
                                            scaleOut(targetScale = 0.98f, animationSpec = tween(200)))
                                }
                                leavingDetail -> {
                                    (fadeIn(tween(240, easing = FastOutSlowInEasing)) +
                                        scaleIn(initialScale = 0.97f, animationSpec = tween(260, easing = FastOutSlowInEasing))) togetherWith
                                        (fadeOut(tween(190)) +
                                            scaleOut(targetScale = 0.95f, animationSpec = tween(210)) +
                                            slideOutVertically(tween(210)) { it / 18 })
                                }
                                else -> fadeIn(tween(160)) togetherWith fadeOut(tween(140))
                            }
                        },
                        label = "detailOverlay"
                    ) { detailId ->
                        val isCurrentDetail = detailId == detailItem?.id
                        val activeDetail = detailId?.let { id -> library.firstOrNull { it.id == id } }
                        if (activeDetail != null) {
                            BackHandler(enabled = isCurrentDetail) {
                                openRematchOnDetail = false
                                selectedDetailId = null
                                homeFocusRestoreToken++
                            }
                            Box(
                                modifier = Modifier
                                    .fillMaxSize()
                                    .onFocusChanged { if (isCurrentDetail) detailHasFocus = it.hasFocus }
                                    .focusProperties {
                                        if (!isCurrentDetail) {
                                            enter = { FocusRequester.Cancel }
                                        }
                                    }
                                    .focusGroup()
                            ) {
                                MediaDetailScreen(
                                    item = activeDetail,
                                    progress = progressMap[activeDetail.id],
                                    store = store,
                                    metadataService = metadata,
                                    adaptive = adaptive,
                                    initialOpenRematch = openRematchOnDetail,
                                    contentFocusRequester = detailFocusRequester,
                                    onBack = {
                                        openRematchOnDetail = false
                                        selectedDetailId = null
                                        homeFocusRestoreToken++
                                    },
                                    onPlay = { it, file -> launchPlayback(it.id, file.fid) },
                                    onPlayExternal = { it, file -> launchExternalPlayback(it, file) },
                                    onItemUpdated = { updated ->
                                        store.updateMediaItem(updated)
                                        if (quarkLoggedIn && store.config.autoCloudSync) {
                                            scope.launch { LibrarySyncService.pushToQuarkCloud(store, quark) }
                                        }
                                    },
                                    onDeleteItem = { id ->
                                        store.removeMediaItem(id)
                                        openRematchOnDetail = false
                                        selectedDetailId = null
                                        homeFocusRestoreToken++
                                        scope.launch { snackbarHostState.showSnackbar("已从本地片库移除") }
                                    }
                                )
                            }
                        }
                    }
                }
            }
        }

        pendingExternalPick?.let { (pickItem, pickFile) ->
            androidx.compose.material3.AlertDialog(
                onDismissRequest = { pendingExternalPick = null },
                containerColor = ObsidianColors.Surface,
                title = { Text("选择外部播放器", color = ObsidianColors.TextPrimary) },
                text = {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        detectedExternalPlayers.forEach { opt ->
                            androidx.compose.material3.Button(
                                onClick = {
                                    pendingExternalPick = null
                                    launchExternalWithPackage(pickItem, pickFile, opt.packageName)
                                },
                                colors = androidx.compose.material3.ButtonDefaults.buttonColors(
                                    containerColor = ObsidianColors.Card,
                                    contentColor = ObsidianColors.TextPrimary
                                ),
                                modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Text("${opt.label} (${opt.packageName})", maxLines = 1)
                            }
                        }
                        androidx.compose.material3.OutlinedButton(
                            onClick = {
                                pendingExternalPick = null
                                launchExternalWithPackage(pickItem, pickFile, "")
                            },
                            modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("系统默认选择器", color = ObsidianColors.AmberBright)
                        }
                    }
                },
                confirmButton = {},
                dismissButton = {
                    androidx.compose.material3.TextButton(
                        onClick = { pendingExternalPick = null },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                    ) {
                        Text("取消", color = ObsidianColors.TextMuted)
                    }
                }
            )
        }

        if (showLoginDialog) {
            QuarkLoginDialog(
                quarkClient = quark,
                netdisk115Client = net115,
                baidu = baidu,
                initialProvider = loginInitialProvider,
                adaptive = adaptive,
                onDismiss = { showLoginDialog = false },
                onLoginSuccess = { prov ->
                    showLoginDialog = false
                    val name = when (prov) {
                        "115" -> "115 网盘"
                        "baidu" -> "百度网盘"
                        else -> "夸克网盘"
                    }
                    scope.launch {
                        snackbarHostState.showSnackbar("${name}已连接！可前往「网盘」勾选影视文件夹或直接同步")
                    }
                }
            )
        }

        if (pendingDuplicateConflicts.isNotEmpty()) {
            DuplicateConflictDialog(
                conflicts = pendingDuplicateConflicts,
                adaptive = adaptive,
                onDismiss = { scanner.dismissDuplicateConflicts() },
                onConfirm = { choices, remember ->
                    scanner.resolveDuplicateConflicts(choices, remember)
                    if (quarkLoggedIn && store.config.autoCloudSync) {
                        scope.launch { LibrarySyncService.pushToQuarkCloud(store, quark) }
                    }
                    scope.launch { snackbarHostState.showSnackbar("已完成跨网盘重复去重") }
                }
            )
        }

        val activeUpdate = updateInfo
        if (activeUpdate != null) {
            AppUpdateDialog(
                info = activeUpdate,
                downloading = updateDownloading,
                progress = updateProgress,
                errorMsg = updateError,
                needInstallPermission = updateNeedPerm,
                downloadedReady = downloadedApk != null,
                onStartDownload = {
                    if (updateDownloading) return@AppUpdateDialog
                    updateDownloading = true
                    updateError = ""
                    updateNeedPerm = false
                    downloadJob = scope.launch {
                        try {
                            val apk = UpdateService.downloadAndVerifyApk(context, activeUpdate) { prog ->
                                updateProgress = prog
                            }
                            downloadedApk = apk
                            updateDownloading = false
                            installApkIfPermitted(apk)
                        } catch (e: Exception) {
                            updateDownloading = false
                            updateError = e.message ?: "下载失败"
                        }
                    }
                },
                onInstallDownloaded = {
                    downloadedApk?.let { installApkIfPermitted(it) }
                },
                onOpenPermissionSettings = {
                    UpdateService.openInstallPermissionSettings(context)
                },
                onOpenReleasePage = {
                    UpdateService.openReleasePage(context, activeUpdate.htmlUrl)
                },
                onDismiss = {
                    downloadJob?.cancel()
                    downloadJob = null
                    updateDownloading = false
                    updateInfo = null
                }
            )
        }
    }
    }
    }
}

@OptIn(ExperimentalComposeUiApi::class)
@Composable
private fun TabletNavigationChrome(
    adaptive: AdaptiveLayout,
    currentTab: AppTab,
    hasUpdateBadge: Boolean = false,
    tabFocusRequesters: Map<AppTab, FocusRequester> = emptyMap(),
    onSidebarFocusChanged: (Boolean) -> Unit = {},
    onMoveFocusRight: (AppTab) -> Boolean = { false },
    cinemaDesignMode: Boolean = false,
    onToggleCinemaDesignMode: () -> Unit = {},
    onSelectTab: (AppTab) -> Unit
) {
    if (adaptive.useWideSidebar) {
        // Large Tablet / TV sleek cinema sidebar
        Column(
            modifier = Modifier
                .width(204.dp)
                .fillMaxHeight()
                .background(ObsidianColors.Surface)
                .navigationBarsPadding()
                .padding(horizontal = 14.dp, vertical = 18.dp)
                .onFocusChanged { onSidebarFocusChanged(it.hasFocus) }
                .focusProperties {
                    enter = { tabFocusRequesters[currentTab] ?: FocusRequester.Default }
                }
                .focusGroup()
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.padding(horizontal = 8.dp, vertical = 8.dp)
            ) {
                Box(
                    modifier = Modifier
                        .size(34.dp)
                        .clip(RoundedCornerShape(10.dp))
                        .background(ObsidianColors.Amber),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.Theaters, null, tint = ObsidianColors.OnAmber, modifier = Modifier.size(20.dp))
                }
                Spacer(Modifier.width(10.dp))
                Column {
                    Text("QuarkBox", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.ExtraBold)
                    Text(
                        if (adaptive.isTv) "TV 大屏影院" else "私人影院",
                        color = if (adaptive.isTv) ObsidianColors.AmberBright else ObsidianColors.TextMuted,
                        style = MaterialTheme.typography.labelSmall
                    )
                }
            }

            Spacer(Modifier.height(22.dp))

            AppTab.entries.forEach { tab ->
                val selected = currentTab == tab
                val tabInteraction = remember { MutableInteractionSource() }
                val tabFocused by tabInteraction.collectIsFocusedAsState()
                val tabHovered by tabInteraction.collectIsHoveredAsState()
                val tabHighlight = tabFocused || tabHovered
                val bgColor by animateColorAsState(
                    targetValue = when {
                        tabFocused -> ObsidianColors.Amber.copy(alpha = 0.34f)
                        selected -> ObsidianColors.AmberDim
                        tabHovered -> ObsidianColors.CardHover
                        else -> Color.Transparent
                    },
                    animationSpec = tween(180),
                    label = "tabBg"
                )
                val borderColor by animateColorAsState(
                    targetValue = when {
                        tabFocused -> Color(0xFFFFF7DC)
                        selected -> ObsidianColors.Amber.copy(alpha = 0.45f)
                        else -> Color.Transparent
                    },
                    animationSpec = tween(180),
                    label = "tabBorder"
                )
                val iconTint by animateColorAsState(
                    targetValue = if (tabFocused) Color(0xFFFFF7DC) else if (selected || tabHighlight) ObsidianColors.AmberBright else ObsidianColors.TextSecondary,
                    animationSpec = tween(180),
                    label = "tabIcon"
                )
                val textTint by animateColorAsState(
                    targetValue = if (tabFocused) Color(0xFFFFF7DC) else if (selected || tabHighlight) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                    animationSpec = tween(180),
                    label = "tabText"
                )
                val tabRequester = tabFocusRequesters[tab]
                Surface(
                    onClick = { onSelectTab(tab) },
                    interactionSource = tabInteraction,
                    shape = RoundedCornerShape(12.dp),
                    color = bgColor,
                    border = if (selected || tabFocused) BorderStroke(if (tabFocused) 3.dp else 1.dp, borderColor) else null,
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(vertical = 4.dp)
                        .let { m -> if (tabRequester != null) m.focusRequester(tabRequester) else m }
                        .onPreviewKeyEvent { ev ->
                            if (ev.type == KeyEventType.KeyDown && ev.key == Key.DirectionRight) {
                                onMoveFocusRight(tab)
                            } else {
                                false
                            }
                        }
                        .graphicsLayer {
                            val sc = if (tabFocused) 1.04f else 1f
                            scaleX = sc
                            scaleY = sc
                        }
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 12.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .width(4.dp)
                                .height(18.dp)
                                .clip(RoundedCornerShape(2.dp))
                                .background(
                                    when {
                                        tabFocused -> Color(0xFFFFF7DC)
                                        selected -> ObsidianColors.Amber
                                        else -> Color.Transparent
                                    }
                                )
                        )
                        Spacer(Modifier.width(8.dp))
                        Icon(
                            imageVector = tab.icon,
                            contentDescription = tab.label,
                            tint = iconTint,
                            modifier = Modifier.size(22.dp)
                        )
                        Spacer(Modifier.width(12.dp))
                        Text(
                            text = tab.label,
                            color = textTint,
                            fontWeight = if (selected || tabFocused) FontWeight.Bold else FontWeight.Medium,
                            style = MaterialTheme.typography.titleMedium
                        )
                        if (tab == AppTab.SETTINGS && hasUpdateBadge) {
                            Spacer(Modifier.weight(1f))
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .clip(CircleShape)
                                    .background(ObsidianColors.AmberBright)
                            )
                        }
                    }
                }
            }

            Spacer(Modifier.height(10.dp))
            Surface(
                onClick = onToggleCinemaDesignMode,
                shape = RoundedCornerShape(12.dp),
                color = if (cinemaDesignMode) ObsidianColors.Amber else ObsidianColors.Card,
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.75f)),
                modifier = Modifier
                    .fillMaxWidth()
                    .tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.03f)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp)
                ) {
                    Icon(
                        imageVector = if (cinemaDesignMode) Icons.Rounded.CheckCircle else Icons.Rounded.AutoAwesome,
                        contentDescription = null,
                        tint = if (cinemaDesignMode) ObsidianColors.OnAmber else ObsidianColors.AmberBright,
                        modifier = Modifier.size(18.dp)
                    )
                    Spacer(Modifier.width(8.dp))
                    Text(
                        text = if (cinemaDesignMode) "完成设计" else "自设计私人影院",
                        color = if (cinemaDesignMode) ObsidianColors.OnAmber else ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelLarge,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }
            }
        }
    } else {
        // Medium Tablet / Foldable / Landscape Phone compact NavigationRail
        NavigationRail(
            containerColor = ObsidianColors.Surface,
            modifier = Modifier
                .navigationBarsPadding()
                .onFocusChanged { onSidebarFocusChanged(it.hasFocus) }
                .focusProperties {
                    enter = { tabFocusRequesters[currentTab] ?: FocusRequester.Default }
                }
                .focusGroup(),
            header = {
                Box(
                    modifier = Modifier
                        .padding(top = 12.dp, bottom = 10.dp)
                        .size(36.dp)
                        .clip(RoundedCornerShape(10.dp))
                        .background(ObsidianColors.Amber),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.Theaters, null, tint = ObsidianColors.OnAmber, modifier = Modifier.size(20.dp))
                }
            }
        ) {
            Spacer(Modifier.height(6.dp))
            AppTab.entries.forEach { tab ->
                val selected = currentTab == tab
                val showUpdDot = tab == AppTab.SETTINGS && hasUpdateBadge
                val railRequester = tabFocusRequesters[tab]
                NavigationRailItem(
                    selected = selected,
                    onClick = { onSelectTab(tab) },
                    modifier = Modifier
                        .let { m -> if (railRequester != null) m.focusRequester(railRequester) else m }
                        .tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.03f, strokeWidth = 2.5.dp)
                        .onPreviewKeyEvent { ev ->
                            if (ev.type == KeyEventType.KeyDown && ev.key == Key.DirectionRight) {
                                onMoveFocusRight(tab)
                            } else {
                                false
                            }
                        },
                    icon = {
                        Box {
                            Icon(tab.icon, contentDescription = tab.label)
                            if (showUpdDot) {
                                Box(
                                    modifier = Modifier
                                        .size(8.dp)
                                        .align(Alignment.TopEnd)
                                        .clip(CircleShape)
                                        .background(ObsidianColors.AmberBright)
                                )
                            }
                        }
                    },
                    label = { Text(tab.label) },
                    colors = NavigationRailItemDefaults.colors(
                        selectedIconColor = ObsidianColors.OnAmber,
                        selectedTextColor = ObsidianColors.AmberBright,
                        indicatorColor = ObsidianColors.Amber,
                        unselectedIconColor = ObsidianColors.TextSecondary,
                        unselectedTextColor = ObsidianColors.TextMuted
                    )
                )
            }
            Spacer(Modifier.height(6.dp))
            Surface(
                onClick = onToggleCinemaDesignMode,
                shape = RoundedCornerShape(12.dp),
                color = if (cinemaDesignMode) ObsidianColors.Amber else ObsidianColors.Card,
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.75f)),
                modifier = Modifier
                    .padding(horizontal = 6.dp)
                    .fillMaxWidth()
                    .tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.03f)
            ) {
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    modifier = Modifier.padding(vertical = 8.dp)
                ) {
                    Icon(
                        imageVector = if (cinemaDesignMode) Icons.Rounded.CheckCircle else Icons.Rounded.AutoAwesome,
                        contentDescription = "自设计私人影院",
                        tint = if (cinemaDesignMode) ObsidianColors.OnAmber else ObsidianColors.AmberBright,
                        modifier = Modifier.size(20.dp)
                    )
                    Text(
                        text = if (cinemaDesignMode) "完成设计" else "自设计",
                        color = if (cinemaDesignMode) ObsidianColors.OnAmber else ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelSmall,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }
            }
        }
    }
}
