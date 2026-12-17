package com.quarkbox.app.player

import android.app.ActivityManager
import android.app.PictureInPictureParams
import android.content.Context
import android.content.Intent
import android.content.pm.ActivityInfo
import android.content.res.Configuration
import android.graphics.Bitmap
import android.graphics.Typeface
import android.media.AudioManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.text.Spanned
import android.text.style.ForegroundColorSpan
import android.text.style.RelativeSizeSpan
import android.text.style.StyleSpan
import android.util.Rational
import android.view.KeyEvent
import android.view.PixelCopy
import android.view.SurfaceView
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.annotation.OptIn
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.focusGroup
import androidx.compose.foundation.focusable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.displayCutoutPadding
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.itemsIndexed
import androidx.compose.foundation.lazy.grid.LazyGridState
import androidx.compose.foundation.lazy.grid.rememberLazyGridState
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.List
import androidx.compose.material.icons.automirrored.rounded.VolumeUp
import androidx.compose.material.icons.rounded.AspectRatio
import androidx.compose.material.icons.rounded.Audiotrack
import androidx.compose.material.icons.rounded.Brightness6
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.FastForward
import androidx.compose.material.icons.rounded.FastRewind
import androidx.compose.material.icons.rounded.FolderOpen
import androidx.compose.material.icons.rounded.Hd
import androidx.compose.material.icons.rounded.Info
import androidx.compose.material.icons.automirrored.rounded.OpenInNew
import androidx.compose.material.icons.rounded.Lock
import androidx.compose.material.icons.rounded.LockOpen
import androidx.compose.material.icons.rounded.Pause
import androidx.compose.material.icons.rounded.PictureInPictureAlt
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.ScreenRotation
import androidx.compose.material.icons.rounded.SkipNext
import androidx.compose.material.icons.rounded.Speed
import androidx.compose.material.icons.rounded.Subtitles
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.ExperimentalComposeUiApi
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusProperties
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shadow
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.PointerType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.Format
import androidx.media3.common.MediaItem as Media3Item
import androidx.media3.common.PlaybackException
import androidx.media3.common.PlaybackParameters
import androidx.media3.common.Player
import androidx.media3.common.TrackSelectionOverride
import androidx.media3.common.Tracks
import androidx.media3.common.audio.AudioProcessor
import androidx.media3.common.audio.BaseAudioProcessor
import androidx.media3.common.text.CueGroup
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.okhttp.OkHttpDataSource
import androidx.media3.exoplayer.DefaultLoadControl
import androidx.media3.exoplayer.DefaultRenderersFactory
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.audio.AudioCapabilities
import androidx.media3.exoplayer.audio.AudioRendererEventListener
import androidx.media3.exoplayer.audio.AudioSink
import androidx.media3.exoplayer.audio.DefaultAudioSink
import androidx.media3.exoplayer.mediacodec.MediaCodecSelector
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.exoplayer.Renderer
import androidx.media3.ui.AspectRatioFrameLayout
import androidx.media3.ui.PlayerView
import com.quarkbox.app.QuarkBoxApp
import com.quarkbox.app.data.BaiduClient
import com.quarkbox.app.data.ExternalPlayerLauncher
import com.quarkbox.app.data.HardsubDetector
import com.quarkbox.app.data.HardsubPairResult
import com.quarkbox.app.data.LibrarySyncService
import com.quarkbox.app.data.LocalStreamProxy
import com.quarkbox.app.data.MediaFile
import com.quarkbox.app.data.MediaItem
import com.quarkbox.app.data.MediaParser
import com.quarkbox.app.data.Netdisk115Client
import com.quarkbox.app.data.OnlineSubtitleCandidate
import com.quarkbox.app.data.OnlineSubtitleService
import com.quarkbox.app.data.RawVideoFrame
import com.quarkbox.app.data.PlayStreamInfo
import com.quarkbox.app.data.QuarkClient
import com.quarkbox.app.data.SubtitleCue
import com.quarkbox.app.data.SubtitleDecoder
import com.quarkbox.app.data.SubtitleSpan
import com.quarkbox.app.data.SubtitleTrack
import com.quarkbox.app.data.VideoVariant
import com.quarkbox.app.data.WatchProgress
import com.quarkbox.app.data.formatDurationMs
import com.quarkbox.app.data.formatFileSize
import com.quarkbox.app.ui.theme.ObsidianColors
import com.quarkbox.app.ui.theme.QuarkBoxTheme
import com.quarkbox.app.ui.theme.isTelevisionDevice
import kotlinx.coroutines.delay
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch
import okhttp3.OkHttpClient
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicReference
import kotlin.math.abs
import kotlin.math.roundToInt

private enum class DrawerType { NONE, QUALITY, SUBTITLE, AUDIO, SPEED, SETTINGS, EPISODES }

private enum class AspectScaleMode(val label: String, val resizeMode: Int) {
    FIT("自适应", AspectRatioFrameLayout.RESIZE_MODE_FIT),
    ZOOM("铺满", AspectRatioFrameLayout.RESIZE_MODE_ZOOM),
    FILL("拉伸", AspectRatioFrameLayout.RESIZE_MODE_FILL)
}

private data class EmbeddedTrackOption(
    val id: String,
    val label: String,
    val groupIndex: Int,
    val trackIndex: Int,
    val group: Tracks.Group,
    val supported: Boolean = true
)

@OptIn(UnstableApi::class)
private class StereoDownmixAudioProcessor(@Volatile var enabled: Boolean) : BaseAudioProcessor() {
    override fun onConfigure(inputAudioFormat: AudioProcessor.AudioFormat): AudioProcessor.AudioFormat {
        if (!enabled || inputAudioFormat.encoding != C.ENCODING_PCM_16BIT || inputAudioFormat.channelCount <= 2) {
            return AudioProcessor.AudioFormat.NOT_SET
        }
        return AudioProcessor.AudioFormat(inputAudioFormat.sampleRate, 2, C.ENCODING_PCM_16BIT)
    }

    override fun queueInput(inputBuffer: ByteBuffer) {
        val ch = inputAudioFormat.channelCount
        if (ch <= 2 || inputAudioFormat.encoding != C.ENCODING_PCM_16BIT) return
        val remaining = inputBuffer.remaining()
        val frameBytes = ch * 2
        val frames = remaining / frameBytes
        if (frames <= 0) return

        val outBuf = replaceOutputBuffer(frames * 4).order(ByteOrder.LITTLE_ENDIAN)
        val inOrd = inputBuffer.order(ByteOrder.LITTLE_ENDIAN)
        for (i in 0 until frames) {
            var left = 0f
            var right = 0f
            when (ch) {
                3 -> {
                    val fl = inOrd.short.toFloat()
                    val fr = inOrd.short.toFloat()
                    val fc = inOrd.short.toFloat()
                    left = fl + 0.707f * fc
                    right = fr + 0.707f * fc
                }
                4 -> {
                    val fl = inOrd.short.toFloat()
                    val fr = inOrd.short.toFloat()
                    val bl = inOrd.short.toFloat()
                    val br = inOrd.short.toFloat()
                    left = fl + 0.707f * bl
                    right = fr + 0.707f * br
                }
                6 -> {
                    val fl = inOrd.short.toFloat()
                    val fr = inOrd.short.toFloat()
                    val fc = inOrd.short.toFloat()
                    inOrd.short // LFE omitted cleanly for stereo speakers
                    val bl = inOrd.short.toFloat()
                    val br = inOrd.short.toFloat()
                    left = fl + 0.707f * fc + 0.707f * bl
                    right = fr + 0.707f * fc + 0.707f * br
                }
                8 -> {
                    val fl = inOrd.short.toFloat()
                    val fr = inOrd.short.toFloat()
                    val fc = inOrd.short.toFloat()
                    inOrd.short // LFE
                    val bl = inOrd.short.toFloat()
                    val br = inOrd.short.toFloat()
                    val sl = inOrd.short.toFloat()
                    val sr = inOrd.short.toFloat()
                    left = fl + 0.707f * fc + 0.5f * bl + 0.5f * sl
                    right = fr + 0.707f * fc + 0.5f * br + 0.5f * sr
                }
                else -> {
                    for (c in 0 until ch) {
                        val s = inOrd.short.toFloat()
                        if ((c and 1) == 0) left += s * 0.6f else right += s * 0.6f
                    }
                }
            }
            outBuf.putShort(left.coerceIn(Short.MIN_VALUE.toFloat(), Short.MAX_VALUE.toFloat()).toInt().toShort())
            outBuf.putShort(right.coerceIn(Short.MIN_VALUE.toFloat(), Short.MAX_VALUE.toFloat()).toInt().toShort())
        }
        outBuf.flip()
    }
}

private enum class GestureOverlayKind { NONE, SEEK, BRIGHTNESS, VOLUME, SPEED_2X, DOUBLE_TAP_LEFT, DOUBLE_TAP_RIGHT }

class PlayerActivity : ComponentActivity() {

    private val baidu by lazy { QuarkBoxApp.instance.baiduClient }
    private val isInPipState = mutableStateOf(false)
    private var activePlayerRef: ExoPlayer? = null
    private var saveProgressCallback: (() -> Unit)? = null
    private var tvKeyHandler: ((KeyEvent) -> Boolean)? = null
    private val consumedDownKeys = HashSet<Int>()

    companion object {
        private const val EXTRA_ITEM_ID = "item_id"
        private const val EXTRA_FID = "fid"
        private const val EXTRA_DIRECT_TITLE = "direct_title"
        private const val EXTRA_PROVIDER = "provider"
        private const val EXTRA_PICK_CODE = "pick_code"

        fun createIntent(context: Context, itemId: String, fid: String): Intent =
            Intent(context, PlayerActivity::class.java).apply {
                putExtra(EXTRA_ITEM_ID, itemId)
                putExtra(EXTRA_FID, fid)
            }

        fun createDirectIntent(
            context: Context,
            fid: String,
            title: String,
            provider: String = "quark",
            pickCode: String = ""
        ): Intent =
            Intent(context, PlayerActivity::class.java).apply {
                putExtra(EXTRA_FID, fid)
                putExtra(EXTRA_DIRECT_TITLE, title)
                putExtra(EXTRA_PROVIDER, provider)
                putExtra(EXTRA_PICK_CODE, pickCode)
            }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        applyImmersiveSystemBars()

        val app = QuarkBoxApp.instance
        val isTv = isTelevisionDevice(this) || app.store.prefs.tvModeOverride
        val isTablet = resources.configuration.smallestScreenWidthDp >= 600
        if (!isTv && !isTablet && app.store.prefs.autoLandscapeOnPhone) {
            requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        } else if (isTv) {
            requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
        } else {
            requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_FULL_USER
        }

        val itemId = intent.getStringExtra(EXTRA_ITEM_ID).orEmpty()
        val initialFid = intent.getStringExtra(EXTRA_FID).orEmpty()
        val directTitle = intent.getStringExtra(EXTRA_DIRECT_TITLE).orEmpty()
        val directProvider = intent.getStringExtra(EXTRA_PROVIDER).orEmpty().ifBlank { "quark" }
        val directPickCode = intent.getStringExtra(EXTRA_PICK_CODE).orEmpty()

        val mediaItem = if (itemId.isNotBlank()) app.store.findMediaItem(itemId) else null

        setContent {
            QuarkBoxTheme(isTv = isTv) {
                CinemaPlayerRoot(
                    activity = this,
                    mediaItem = mediaItem,
                    initialFid = initialFid,
                    directTitle = directTitle,
                    directProvider = directProvider,
                    directPickCode = directPickCode,
                    isInPip = isInPipState.value,
                    onBindPlayer = { player, saver ->
                        activePlayerRef = player
                        saveProgressCallback = saver
                    },
                    onBindKeyHandler = { handler -> tvKeyHandler = handler },
                    onEnterPip = { enterPipIfSupported() },
                    onToggleOrientation = { toggleScreenOrientation() },
                    onExit = { finish() }
                )
            }
        }
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        val code = event.keyCode
        if (event.action == KeyEvent.ACTION_UP && consumedDownKeys.remove(code)) {
            return true
        }
        if (tvKeyHandler?.invoke(event) == true) {
            if (event.action == KeyEvent.ACTION_DOWN) {
                consumedDownKeys.add(code)
            }
            return true
        }
        return super.dispatchKeyEvent(event)
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) applyImmersiveSystemBars()
    }

    override fun onUserLeaveHint() {
        super.onUserLeaveHint()
        if (activePlayerRef?.isPlaying == true) {
            enterPipIfSupported()
        }
    }

    override fun onPictureInPictureModeChanged(
        isInPictureInPictureMode: Boolean,
        newConfig: Configuration
    ) {
        super.onPictureInPictureModeChanged(isInPictureInPictureMode, newConfig)
        isInPipState.value = isInPictureInPictureMode
        if (!isInPictureInPictureMode) {
            applyImmersiveSystemBars()
        }
    }

    override fun onPause() {
        super.onPause()
        saveProgressCallback?.invoke()
        if (!isInPipState.value) {
            activePlayerRef?.pause()
        }
    }

    override fun onStop() {
        super.onStop()
        saveProgressCallback?.invoke()
    }

    private fun applyImmersiveSystemBars() {
        WindowCompat.setDecorFitsSystemWindows(window, false)
        val controller = WindowInsetsControllerCompat(window, window.decorView)
        controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        controller.hide(WindowInsetsCompat.Type.systemBars())
    }

    private fun enterPipIfSupported() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            runCatching {
                val params = PictureInPictureParams.Builder()
                    .setAspectRatio(Rational(16, 9))
                    .build()
                enterPictureInPictureMode(params)
            }
        }
    }

    private fun toggleScreenOrientation() {
        val currentlyLandscape = resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE
        requestedOrientation = if (currentlyLandscape) {
            ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT
        } else {
            ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        }
    }
}

@OptIn(UnstableApi::class)
private fun buildPlayerLoadControl(context: Context): DefaultLoadControl {
    val memory = context.getSystemService(Context.ACTIVITY_SERVICE) as ActivityManager
    val regular = !memory.isLowRamDevice && memory.largeMemoryClass >= 384
    val builder = DefaultLoadControl.Builder()
    if (regular) {
        builder.setBufferDurationsMs(75_000, 150_000, 1_800, 4_000)
            .setTargetBufferBytes(160 * 1024 * 1024)
            .setBackBuffer(15_000, true)
            .setPrioritizeTimeOverSizeThresholds(false)
    } else {
        builder.setBufferDurationsMs(22_000, 90_000, 2_000, 4_000)
            .setTargetBufferBytes(88 * 1024 * 1024)
            .setBackBuffer(15_000, true)
            .setPrioritizeTimeOverSizeThresholds(false)
    }
    return builder.build()
}

@OptIn(UnstableApi::class)
@kotlin.OptIn(ExperimentalComposeUiApi::class)
@Composable
private fun CinemaPlayerRoot(
    activity: PlayerActivity,
    mediaItem: MediaItem?,
    initialFid: String,
    directTitle: String,
    directProvider: String,
    directPickCode: String,
    isInPip: Boolean,
    onBindPlayer: (ExoPlayer, () -> Unit) -> Unit,
    onBindKeyHandler: ((KeyEvent) -> Boolean) -> Unit,
    onEnterPip: () -> Unit,
    onToggleOrientation: () -> Unit,
    onExit: () -> Unit
) {
    val app = QuarkBoxApp.instance
    val store = app.store
    val quark = app.quarkClient
    val net115 = app.netdisk115Client
    val baidu = app.baiduClient
    val scope = rememberCoroutineScope()
    val config = LocalConfiguration.current
    val isTablet = config.smallestScreenWidthDp >= 600
    val isTvMode = isTelevisionDevice(activity) || store.prefs.tvModeOverride
    var remoteInputDetected by remember { mutableStateOf(false) }
    val effectiveTvMode = isTvMode || remoteInputDetected
    val controlsFocusRequester = remember { FocusRequester() }
    val retryFocusRequester = remember { FocusRequester() }
    val episodesPillFocusRequester = remember { FocusRequester() }
    val speedPillFocusRequester = remember { FocusRequester() }
    val audioPillFocusRequester = remember { FocusRequester() }
    val subtitlePillFocusRequester = remember { FocusRequester() }
    val qualityPillFocusRequester = remember { FocusRequester() }
    val settingsPillFocusRequester = remember { FocusRequester() }
    val drawerFocusRequester = remember { FocusRequester() }
    val drawerOptionFocusRequester = remember { FocusRequester() }

    val files = remember(mediaItem, initialFid) {
        if (mediaItem == null) emptyList()
        else if (!mediaItem.isTv || !mediaItem.hasMultipleProviders) mediaItem.files
        else {
            val initFile = mediaItem.files.firstOrNull { it.fid == initialFid }
            val prefProv = initFile?.provider?.ifBlank { "quark" }?.lowercase() ?: ""
            val bestOrdered = mediaItem.displayFiles("all")
            if (prefProv.isBlank()) bestOrdered
            else bestOrdered.map { ep ->
                if (ep.episode != null) {
                    mediaItem.files.firstOrNull {
                        it.provider.ifBlank { "quark" }.equals(prefProv, ignoreCase = true) &&
                            (it.season ?: 1) == (ep.season ?: 1) &&
                            it.episode == ep.episode
                    } ?: ep
                } else ep
            }
        }
    }
    var currentFileIndex by remember {
        mutableIntStateOf(
            files.indexOfFirst { it.fid == initialFid }.takeIf { it >= 0 } ?: 0
        )
    }
    val currentFile: MediaFile? = files.getOrNull(currentFileIndex)
    val currentFid = currentFile?.fid ?: initialFid
    val currentProvider = (currentFile?.provider?.ifBlank { mediaItem?.provider.orEmpty() } ?: mediaItem?.provider.orEmpty())
        .ifBlank { directProvider }.ifBlank { "quark" }
    val currentPickCode = (currentFile?.pickCode ?: "").ifBlank { directPickCode }
    val isBaidu = currentProvider.equals("baidu", ignoreCase = true)
    val providerKind = providerKindOf(currentProvider)
    val latestCurrentFile by rememberUpdatedState(currentFile)
    val latestCurrentFid by rememberUpdatedState(currentFid)
    val latestCurrentProvider by rememberUpdatedState(currentProvider)
    val latestCurrentPickCode by rememberUpdatedState(currentPickCode)
    val latestProviderKind by rememberUpdatedState(providerKind)
    val activeProxy = remember { AtomicReference<String?>(null) }
    val displayTitle = remember(mediaItem, currentFile, currentFileIndex, directTitle, providerKind) {
        when {
            mediaItem == null -> directTitle.ifBlank {
                when (providerKind) {
                    "115" -> "115 视频"
                    "baidu" -> "百度视频"
                    else -> "夸克视频"
                }
            }
            mediaItem.isTv && currentFile != null -> "${mediaItem.title} · ${currentFile.displayEpisodeLabel(currentFileIndex)}"
            else -> mediaItem.title
        }
    }

    // Stream & Playback state
    var streamInfo by remember { mutableStateOf<PlayStreamInfo?>(null) }
    var activeVariant by remember { mutableStateOf<VideoVariant?>(null) }
    var loadingStream by remember { mutableStateOf(true) }
    var buffering by remember { mutableStateOf(false) }
    var errorMsg by remember { mutableStateOf("") }

    var isPlaying by remember { mutableStateOf(false) }
    var positionMs by remember { mutableLongStateOf(0L) }
    var durationMs by remember { mutableLongStateOf(0L) }
    var bufferedMs by remember { mutableLongStateOf(0L) }
    var isScrubbing by remember { mutableStateOf(false) }
    var scrubTargetMs by remember { mutableLongStateOf(0L) }

    // Controls & UX state
    var controlsVisible by remember { mutableStateOf(true) }
    var isLocked by remember { mutableStateOf(false) }
    var activeDrawer by remember { mutableStateOf(DrawerType.NONE) }
    var lastOpenedDrawer by remember { mutableStateOf(DrawerType.NONE) }
    var aspectMode by remember { mutableStateOf(AspectScaleMode.FIT) }
    var playbackSpeed by remember { mutableFloatStateOf(store.prefs.defaultSpeed) }
    var hudAutoHideTrigger by remember { mutableIntStateOf(0) }
    var showStatsOverlay by remember { mutableStateOf(false) }
    var statsSummary by remember { mutableStateOf("正在读取媒体流参数…") }
    var screenBrightness by remember { mutableFloatStateOf(activity.window.attributes.screenBrightness) }
    var dimOverlayAlpha by remember { mutableFloatStateOf(0f) }
    var autoPlayNext by remember { mutableStateOf(store.prefs.autoPlayNext) }
    var stereoDownmix by remember { mutableStateOf(store.prefs.stereoDownmix) }
    var audioPassthrough by remember { mutableStateOf(store.prefs.audioPassthrough) }
    val downmixProcessor = remember { StereoDownmixAudioProcessor(store.prefs.stereoDownmix) }

    // Resume prompt & Next episode countdown
    var resumeBannerText by remember { mutableStateOf("") }
    var nextEpCountdown by remember { mutableIntStateOf(-1) }
    var retryToken by remember { mutableIntStateOf(0) }
    var loadGeneration by remember { mutableIntStateOf(0) }
    var subtitleRevision by remember { mutableIntStateOf(0) }
    var subtitleDragActive by remember { mutableStateOf(false) }
    var audioPrefMediaId by remember { mutableStateOf<String?>(null) }
    val triedFallbackUrls = remember { HashSet<String>() }
    var refreshedOnError by remember { mutableStateOf(false) }

    // Subtitles state (External Cloud + Local SAF + Embedded MKV/MP4 Text & PGS/VobSub Bitmap)
    var externalCues by remember { mutableStateOf<List<SubtitleCue>>(emptyList()) }
    var onlineSubs by remember { mutableStateOf<List<OnlineSubtitleCandidate>>(emptyList()) }
    var onlineSubSearching by remember { mutableStateOf(false) }
    var onlineSubSearched by remember { mutableStateOf(false) }
    var externalSubIsAutoOnline by remember { mutableStateOf(false) }
    var userManualSubOverride by remember { mutableStateOf(false) }
    var detectedHardsub by remember { mutableStateOf(false) }
    var hardsubGuardRunning by remember { mutableStateOf(false) }
    var playerViewRef by remember { mutableStateOf<PlayerView?>(null) }
    val hardsubPrefs = remember { activity.getSharedPreferences("qb_hardsub_cache", Context.MODE_PRIVATE) }
    var embeddedCaptionText by remember { mutableStateOf("") }
    var embeddedCaptionCues by remember { mutableStateOf<List<SubtitleCue>>(emptyList()) }
    var embeddedCaptionBitmaps by remember { mutableStateOf<List<Bitmap>>(emptyList()) }
    var activeSubId by remember { mutableStateOf("auto") } // "auto" | "off" | "cloud:<fid>" | "online:<url>" | "local:<name>" | "emb_<g>_<t>"
    var preferredEmbeddedSubLabel by remember { mutableStateOf("") }
    var preferredAudioLabel by remember { mutableStateOf("") }
    var localSubTracks by remember { mutableStateOf<List<Pair<String, List<SubtitleCue>>>>(emptyList()) }
    var subOffsetMs by remember { mutableLongStateOf(0L) }
    var subSizeSp by remember { mutableFloatStateOf(store.prefs.subtitleSizeSp) }
    var subOffsetXFrac by remember { mutableFloatStateOf(store.prefs.subtitleOffsetXFrac.coerceIn(-0.40f, 0.40f)) }
    var subOffsetYFrac by remember { mutableFloatStateOf(store.prefs.subtitleOffsetYFrac.coerceIn(-0.72f, 0.15f)) }
    var playerContainerWidthPx by remember { mutableIntStateOf(0) }
    var playerContainerHeightPx by remember { mutableIntStateOf(0) }
    var subStatusToast by remember { mutableStateOf("") }

    // Embedded tracks discovered by ExoPlayer
    var embeddedAudioTracks by remember { mutableStateOf<List<EmbeddedTrackOption>>(emptyList()) }
    var embeddedSubTracks by remember { mutableStateOf<List<EmbeddedTrackOption>>(emptyList()) }
    var activeAudioId by remember { mutableStateOf("") }

    // Gesture feedback HUD
    var gestureKind by remember { mutableStateOf(GestureOverlayKind.NONE) }
    var gestureText by remember { mutableStateOf("") }
    var gesturePercent by remember { mutableFloatStateOf(0f) }

    // Dynamic HTTP header holder so ExoPlayer seamlessly injects exact Quark or 115Browser headers per stream
    val activeStreamHeaders = remember { AtomicReference<Map<String, String>>(quark.playerHeaders()) }

    fun applyHeadersForVariant(variant: VideoVariant?, provider: String) {
        when (providerKindOf(provider)) {
            "115" -> activeStreamHeaders.set(net115.playerHeaders(variant))
            "baidu" -> activeStreamHeaders.set(baidu.playerHeaders(variant))
            else -> activeStreamHeaders.set(quark.playerHeaders(variant))
        }
    }

    fun resolvePlayableUrl(variant: VideoVariant, provider: String, file: MediaFile?): String {
        activeProxy.getAndSet(null)?.let(LocalStreamProxy::unregisterStream)
        val isDirect = variant.resolution.equals("original", true) ||
            variant.resolution.equals("raw", true) ||
            variant.format.equals("direct", true)
        if (!isDirect) return variant.url
        val kind = providerKindOf(provider)
        val ck = when (kind) {
            "115" -> variant.cookie.ifBlank { net115.cookie }
            "baidu" -> variant.cookie.ifBlank { baidu.cookie }
            else -> quark.cookie
        }
        val ua = when (kind) {
            "115" -> variant.userAgent.ifBlank { Netdisk115Client.UA_115_BROWSER }
            "baidu" -> variant.userAgent.ifBlank { BaiduClient.UA_BAIDU_DOWNLOAD }
            else -> variant.userAgent.ifBlank { QuarkClient.PC_CLIENT_UA }
        }
        val ref = when (kind) {
            "115" -> variant.referer.ifBlank { Netdisk115Client.REFERER_115 }
            "baidu" -> variant.referer.ifBlank { BaiduClient.REFERER_BAIDU }
            else -> variant.referer.ifBlank { "https://pan.quark.cn/" }
        }
        val orig = when (kind) {
            "115" -> Netdisk115Client.ORIGIN_115
            "baidu" -> BaiduClient.ORIGIN_BAIDU
            else -> "https://pan.quark.cn"
        }
        val sz = if (variant.size > 0L) variant.size else (file?.size ?: 0L)
        val ext = file?.ext?.ifBlank { "mkv" } ?: "mkv"
        val fidSnap = file?.fid.orEmpty().ifBlank { latestCurrentFid }
        val pcSnap = file?.pickCode.orEmpty().ifBlank { latestCurrentPickCode }
        val refreshCb: (suspend () -> Pair<String, String>?)? = if (fidSnap.isNotBlank() || pcSnap.isNotBlank()) {
            {
                when (kind) {
                    "115" -> net115.getDownloadUrlWithCookie(pcSnap.ifBlank { fidSnap }, force = true).let { (url, cookie) ->
                        url to cookie.ifBlank { net115.cookie }
                    }
                    "baidu" -> {
                        val info = baidu.getPlayStream(fidSnap, file?.path.orEmpty().ifBlank { pcSnap }, "original", forceRefresh = true)
                        // Range-proxy refresh must ONLY use the original/direct variant, never an M3U8 transcode.
                        val direct = info.all.firstOrNull {
                            it.resolution.equals("original", true) ||
                                it.resolution.equals("raw", true) ||
                                it.format.equals("direct", true)
                        } ?: info.selected.takeIf {
                            it.resolution.equals("original", true) ||
                                it.resolution.equals("raw", true) ||
                                it.format.equals("direct", true)
                        }
                        direct?.let { it.url to it.cookie.ifBlank { baidu.cookie } }
                    }
                    else -> quark.getDownloadUrl(fidSnap, force = true) to quark.cookie
                }
            }
        } else null
        return runCatching {
            LocalStreamProxy.registerStream(
                remoteUrl = variant.url,
                cookie = ck,
                userAgent = ua,
                referer = ref,
                origin = orig,
                knownSize = sz,
                ext = ext,
                refreshAuth = refreshCb
            )
        }.onSuccess { activeProxy.set(it) }.getOrDefault(variant.url)
    }

    suspend fun fetchStreamForCurrent(prefer: String, forceRefresh: Boolean): PlayStreamInfo {
        return when (latestProviderKind) {
            "115" -> net115.getPlayStream(latestCurrentPickCode.ifBlank { latestCurrentFid }, prefer, forceRefresh)
            "baidu" -> baidu.getPlayStream(
                latestCurrentFid,
                latestCurrentFile?.path.orEmpty().ifBlank { latestCurrentPickCode },
                prefer,
                forceRefresh
            )
            else -> quark.getPlayStream(latestCurrentFid, prefer, forceRefresh)
        }
    }

    suspend fun downloadCloudSubtitle(sub: SubtitleTrack) =
        when (providerKindOf(sub.provider)) {
            "115" -> net115.downloadSubtitleToLocal(sub)
            "baidu" -> baidu.downloadSubtitleToLocal(sub)
            else -> quark.downloadSubtitleToLocal(sub)
        }

    lateinit var selectOnlineSubtitleFn: (OnlineSubtitleCandidate, Boolean) -> Unit
    lateinit var ensureOnlineSubtitleFallbackFn: (Boolean, Boolean) -> Unit

    fun selectOnlineSubtitle(sub: OnlineSubtitleCandidate, silent: Boolean = false) =
        selectOnlineSubtitleFn(sub, silent)

    fun ensureOnlineSubtitleFallback(autoAttach: Boolean, forceRefresh: Boolean = false) =
        ensureOnlineSubtitleFallbackFn(autoAttach, forceRefresh)

    // Build ExoPlayer with FFmpeg Audio FIRST for raw AC3/EAC3/DTS/TrueHD/FLAC (video stays hardware MediaCodec!)
    val exoPlayer = remember {
        val playerOkHttp = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(60, TimeUnit.SECONDS)
            .writeTimeout(20, TimeUnit.SECONDS)
            .followRedirects(true)
            .addInterceptor { chain ->
                val b = chain.request().newBuilder()
                for ((k, v) in activeStreamHeaders.get()) {
                    if (v.isNotBlank()) b.header(k, v)
                }
                chain.proceed(b.build())
            }
            .build()
        val dataSourceFactory = OkHttpDataSource.Factory(playerOkHttp)
        val audioAttrs = AudioAttributes.Builder()
            .setUsage(C.USAGE_MEDIA)
            .setContentType(C.AUDIO_CONTENT_TYPE_MOVIE)
            .build()
        val loadControl = buildPlayerLoadControl(activity)
        val renderersFactory = object : DefaultRenderersFactory(activity) {
            override fun buildAudioRenderers(
                context: Context,
                extensionRendererMode: Int,
                mediaCodecSelector: MediaCodecSelector,
                enableDecoderFallback: Boolean,
                audioSink: AudioSink,
                eventHandler: Handler,
                eventListener: AudioRendererEventListener,
                out: ArrayList<Renderer>
            ) {
                val mode = if (store.prefs.preferSoftwareAudio && !store.prefs.audioPassthrough) {
                    EXTENSION_RENDERER_MODE_PREFER
                } else {
                    extensionRendererMode
                }
                super.buildAudioRenderers(
                    context, mode, mediaCodecSelector, enableDecoderFallback,
                    audioSink, eventHandler, eventListener, out
                )
            }

            override fun buildAudioSink(
                context: Context,
                enableFloatOutput: Boolean,
                enableAudioTrackPlaybackParams: Boolean
            ): AudioSink {
                val builder = DefaultAudioSink.Builder(context)
                    .setAudioProcessors(arrayOf(downmixProcessor))
                    .setEnableFloatOutput(false)
                    .setEnableAudioTrackPlaybackParams(enableAudioTrackPlaybackParams)
                if (!store.prefs.audioPassthrough) {
                    builder.setAudioCapabilities(AudioCapabilities.DEFAULT_AUDIO_CAPABILITIES)
                }
                return builder.build()
            }
        }
            .setExtensionRendererMode(DefaultRenderersFactory.EXTENSION_RENDERER_MODE_ON)
            .setEnableDecoderFallback(true)
        ExoPlayer.Builder(activity, renderersFactory)
            .setLoadControl(loadControl)
            .setMediaSourceFactory(DefaultMediaSourceFactory(dataSourceFactory))
            .setAudioAttributes(audioAttrs, true)
            .setHandleAudioBecomingNoisy(true)
            .build().apply {
                trackSelectionParameters = trackSelectionParameters.buildUpon()
                    .setPreferredAudioLanguages("zh", "chi", "zho", "cmn", "en", "eng")
                    .setPreferredTextLanguages("zh", "chi", "zho", "zh-CN", "zh-Hans", "zh-Hant", "cmn", "en")
                    .setSelectUndeterminedTextLanguage(true)
                    .build()
            }
    }

    fun setPlayableVariant(variant: VideoVariant) {
        applyHeadersForVariant(variant, latestCurrentProvider)
        val uri = resolvePlayableUrl(variant, latestCurrentProvider, latestCurrentFile)
        exoPlayer.setMediaItem(Media3Item.Builder().setUri(uri).setMediaId(latestCurrentFid).build())
    }

    fun persistProgressNow() {
        val fid = latestCurrentFid
        if (exoPlayer.currentMediaItem?.mediaId != fid) return
        val file = latestCurrentFile
        val item = mediaItem ?: return
        val dur = exoPlayer.duration.takeIf { it > 0L } ?: durationMs
        val pos = exoPlayer.currentPosition.coerceAtLeast(0L)
        if (pos < 3000L && dur <= 0L) return
        val epLabel = if (item.isTv && file != null) file.displayEpisodeLabel(currentFileIndex) else ""
        store.saveProgress(
            WatchProgress(
                itemId = item.id,
                fid = fid,
                positionMs = pos,
                durationMs = dur,
                updatedAt = System.currentTimeMillis(),
                episodeLabel = epLabel
            )
        )
        LibrarySyncService.scheduleCloudPush(store, quark)
    }

    DisposableEffect(exoPlayer) {
        onBindPlayer(exoPlayer) { persistProgressNow() }
        val listener = object : Player.Listener {
            override fun onIsPlayingChanged(playing: Boolean) {
                isPlaying = playing
            }

            override fun onPlaybackStateChanged(state: Int) {
                buffering = state == Player.STATE_BUFFERING
                if (state == Player.STATE_READY) {
                    errorMsg = ""
                    durationMs = exoPlayer.duration.coerceAtLeast(0L)
                }
                if (state == Player.STATE_ENDED) {
                    persistProgressNow()
                    if (mediaItem?.isTv == true && store.prefs.autoPlayNext && currentFileIndex + 1 < files.size) {
                        nextEpCountdown = 5
                    } else {
                        controlsVisible = true
                    }
                }
            }

            override fun onTracksChanged(tracks: Tracks) {
                val audios = ArrayList<EmbeddedTrackOption>()
                val subs = ArrayList<EmbeddedTrackOption>()
                var selectedSubOpt: EmbeddedTrackOption? = null
                var nextActiveAudioId = ""
                tracks.groups.forEachIndexed { gIdx, group ->
                    when (group.type) {
                        C.TRACK_TYPE_AUDIO -> {
                            for (tIdx in 0 until group.length) {
                                val fmt = group.getTrackFormat(tIdx)
                                val supported = group.isTrackSupported(tIdx)
                                val lang = fmt.language?.uppercase().orEmpty()
                                val chDesc = when {
                                    fmt.channelCount >= 8 -> "7.1"
                                    fmt.channelCount >= 6 -> "5.1"
                                    fmt.channelCount == 2 -> "立体声"
                                    fmt.channelCount == 1 -> "单声道"
                                    else -> null
                                }
                                val lbl = listOfNotNull(
                                    fmt.label?.takeIf { it.isNotBlank() },
                                    lang.takeIf { it.isNotBlank() },
                                    chDesc,
                                    if (!supported) "当前解码器不支持" else null
                                ).joinToString(" · ").ifBlank { "音轨 ${audios.size + 1}" }
                                val id = "a_${gIdx}_$tIdx"
                                audios.add(EmbeddedTrackOption(id, lbl, gIdx, tIdx, group, supported))
                                if (group.isTrackSelected(tIdx)) nextActiveAudioId = id
                            }
                        }
                        C.TRACK_TYPE_TEXT -> {
                            for (tIdx in 0 until group.length) {
                                val fmt = group.getTrackFormat(tIdx)
                                val lbl = listOfNotNull(
                                    fmt.label?.takeIf { it.isNotBlank() },
                                    fmt.language?.uppercase()?.takeIf { it.isNotBlank() }
                                ).joinToString(" · ").ifBlank { "内封字幕 ${subs.size + 1}" }
                                val opt = EmbeddedTrackOption("emb_${gIdx}_$tIdx", lbl, gIdx, tIdx, group, group.isTrackSupported(tIdx))
                                subs.add(opt)
                                if (group.isTrackSelected(tIdx)) selectedSubOpt = opt
                            }
                        }
                    }
                }
                embeddedAudioTracks = audios
                embeddedSubTracks = subs
                activeAudioId = nextActiveAudioId

                // Restore manually preferred audio track if present & supported, else ensure first supported audio is active
                val prefMatch = if (preferredAudioLabel.isNotBlank()) audios.firstOrNull { it.label == preferredAudioLabel && it.supported } else null
                if (prefMatch != null && prefMatch.id != activeAudioId) {
                    activeAudioId = prefMatch.id
                    exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                        .buildUpon()
                        .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, false)
                        .setOverrideForType(TrackSelectionOverride(prefMatch.group.mediaTrackGroup, prefMatch.trackIndex))
                        .build()
                } else if (audios.isNotEmpty() && activeAudioId.isEmpty()) {
                    val firstSupported = audios.firstOrNull { it.supported }
                    if (firstSupported != null) {
                        activeAudioId = firstSupported.id
                        exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                            .buildUpon()
                            .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, false)
                            .setOverrideForType(TrackSelectionOverride(firstSupported.group.mediaTrackGroup, firstSupported.trackIndex))
                            .build()
                    } else if (exoPlayer.playbackState == Player.STATE_READY) {
                        subStatusToast = "当前原画音轨格式暂不支持，可尝试在设置开启「多声道转立体声」或切换云端转码"
                    }
                }

                // Keep subtitle state consistent across initial load & resolution switches
                if (!detectedHardsub) when {
                    activeSubId == "off" || (externalCues.isNotEmpty() && !(subs.isNotEmpty() && externalSubIsAutoOnline && !userManualSubOverride)) -> {
                        if (!exoPlayer.trackSelectionParameters.disabledTrackTypes.contains(C.TRACK_TYPE_TEXT)) {
                            exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                                .buildUpon()
                                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                                .build()
                        }
                        embeddedCaptionText = ""
                        embeddedCaptionCues = emptyList()
                        embeddedCaptionBitmaps = emptyList()
                    }
                    subs.isNotEmpty() && (activeSubId == "auto" || (externalSubIsAutoOnline && !userManualSubOverride)) -> {
                        if (externalSubIsAutoOnline && !userManualSubOverride) {
                            externalCues = emptyList()
                            externalSubIsAutoOnline = false
                        }
                        val pick = if (preferredEmbeddedSubLabel.isNotBlank()) {
                            subs.firstOrNull { it.label == preferredEmbeddedSubLabel }
                        } else null
                        val zhMatch = subs.firstOrNull {
                            Regex("""(zh|chi|chs|cht|zho|cmn|中文|简|繁|国语|双语)""", RegexOption.IGNORE_CASE).containsMatchIn(it.label)
                        }
                        // If embedded tracks contain NO Chinese at all and TV show/movie has a matched cloud subtitle, skip auto-attaching English embedded here (handled below)
                        val cloudMatch = MediaParser.pickBestSubtitleForFile(mediaItem?.subtitles.orEmpty(), latestCurrentFile, mediaItem?.isTv == true)
                        if (pick == null && zhMatch == null && cloudMatch != null && activeSubId == "auto" && !userManualSubOverride) {
                            if (!exoPlayer.trackSelectionParameters.disabledTrackTypes.contains(C.TRACK_TYPE_TEXT)) {
                                exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                                    .buildUpon()
                                    .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                                    .build()
                            }
                            return
                        }
                        val chosen = pick ?: zhMatch ?: selectedSubOpt ?: subs.first()
                        activeSubId = chosen.id
                        preferredEmbeddedSubLabel = chosen.label
                        if (selectedSubOpt?.id != chosen.id || exoPlayer.trackSelectionParameters.disabledTrackTypes.contains(C.TRACK_TYPE_TEXT)) {
                            exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                                .buildUpon()
                                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
                                .setSelectUndeterminedTextLanguage(true)
                                .setOverrideForType(TrackSelectionOverride(chosen.group.mediaTrackGroup, chosen.trackIndex))
                                .build()
                        }
                    }
                    exoPlayer.playbackState == Player.STATE_READY && durationMs > 0L && activeSubId == "auto" && subs.isEmpty() && externalCues.isEmpty() && !onlineSubSearched && !onlineSubSearching -> {
                        ensureOnlineSubtitleFallback(autoAttach = true)
                    }
                }
            }

            override fun onCues(cueGroup: CueGroup) {
                if (activeSubId != "off" && externalCues.isEmpty() && (activeSubId.startsWith("emb_") || activeSubId == "auto")) {
                    val outCues = ArrayList<SubtitleCue>(cueGroup.cues.size)
                    val plainTexts = ArrayList<String>(cueGroup.cues.size)
                    for (cue in cueGroup.cues) {
                        val cs = cue.text ?: continue
                        val rawStr = cs.toString().trim()
                        if (rawStr.isEmpty()) continue
                        val repaired = SubtitleDecoder.repairLatin1Mojibake(rawStr)
                        val useOriginalSpans = (repaired == rawStr && cs is Spanned)
                        val spans = if (useOriginalSpans) {
                            extractAndroidSpans(cs as Spanned)
                        } else {
                            emptyList()
                        }
                        val align = if (cue.line != androidx.media3.common.text.Cue.DIMEN_UNSET && cue.line in 0f..0.35f) 8 else 2
                        outCues.add(SubtitleCue(0L, Long.MAX_VALUE, repaired, spans, align))
                        plainTexts.add(repaired)
                    }
                    embeddedCaptionCues = outCues
                    embeddedCaptionText = plainTexts.joinToString("\n")
                    embeddedCaptionBitmaps = cueGroup.cues.mapNotNull { it.bitmap }
                } else {
                    embeddedCaptionCues = emptyList()
                    embeddedCaptionText = ""
                    embeddedCaptionCues = emptyList()
                    embeddedCaptionBitmaps = emptyList()
                }
            }

            override fun onPlayerError(error: PlaybackException) {
                val failedFid = latestCurrentFid
                if (exoPlayer.currentMediaItem?.mediaId != failedFid) return
                val isAudioSinkErr = error.errorCode == PlaybackException.ERROR_CODE_AUDIO_TRACK_INIT_FAILED ||
                    error.errorCode == PlaybackException.ERROR_CODE_AUDIO_TRACK_WRITE_FAILED
                if (isAudioSinkErr && !stereoDownmix) {
                    val resumeAt = exoPlayer.currentPosition.coerceAtLeast(0L)
                    stereoDownmix = true
                    downmixProcessor.enabled = true
                    store.updatePrefs { it.copy(stereoDownmix = true) }
                    exoPlayer.prepare()
                    if (resumeAt > 1000L) exoPlayer.seekTo(resumeAt)
                    exoPlayer.playWhenReady = true
                    subStatusToast = "检测到多声道音频输出异常，已自动开启立体声下混"
                    return
                }
                val curr = activeVariant
                if (curr != null) triedFallbackUrls.add(curr.url)
                val all = streamInfo?.all.orEmpty()
                val nextAlt = all.firstOrNull { it.url !in triedFallbackUrls }
                if (nextAlt != null) {
                    val resumeAt = exoPlayer.currentPosition.coerceAtLeast(0L)
                    activeVariant = nextAlt
                    embeddedCaptionText = ""
                    embeddedCaptionCues = emptyList()
                    embeddedCaptionBitmaps = emptyList()
                    setPlayableVariant(nextAlt)
                    exoPlayer.prepare()
                    if (resumeAt > 1000L) exoPlayer.seekTo(resumeAt)
                    exoPlayer.playWhenReady = true
                    subStatusToast = "当前流异常，已自动切换至 ${nextAlt.label}"
                } else if (!refreshedOnError && failedFid.isNotBlank()) {
                    // Stream URLs may have expired — silently refresh once before failing
                    refreshedOnError = true
                    val resumeAt = exoPlayer.currentPosition.coerceAtLeast(0L)
                    val targetPref = activeVariant?.resolution ?: store.prefs.preferredResolution
                    val gen = ++loadGeneration
                    scope.launch {
                        runCatching {
                            val fresh = fetchStreamForCurrent(targetPref, forceRefresh = true)
                            if (gen != loadGeneration || latestCurrentFid != failedFid) return@launch
                            streamInfo = fresh
                            activeVariant = fresh.selected
                            triedFallbackUrls.clear()
                            embeddedCaptionText = ""
                            embeddedCaptionBitmaps = emptyList()
                            setPlayableVariant(fresh.selected)
                            exoPlayer.playbackParameters = PlaybackParameters(playbackSpeed)
                            exoPlayer.prepare()
                            if (resumeAt > 1000L) exoPlayer.seekTo(resumeAt)
                            exoPlayer.playWhenReady = true
                            subStatusToast = "播放链接已自动刷新"
                        }.onFailure {
                            if (gen != loadGeneration || latestCurrentFid != failedFid) return@launch
                            errorMsg = "播放出错：${error.errorCodeName}（${it.message ?: "请切换清晰度或重试"}）"
                            controlsVisible = true
                        }
                    }
                } else {
                    errorMsg = "播放出错：${error.errorCodeName}（${error.localizedMessage ?: "请切换清晰度或重试"}）"
                    controlsVisible = true
                }
            }
        }
        exoPlayer.addListener(listener)
        onDispose {
            persistProgressNow()
            loadGeneration++
            exoPlayer.removeListener(listener)
            activeProxy.getAndSet(null)?.let(LocalStreamProxy::unregisterStream)
            exoPlayer.release()
        }
    }

    // Local subtitle SAF picker (Zero permissions, Zero root!)
    val localSubLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenDocument()
    ) { uri: Uri? ->
        if (uri == null) return@rememberLauncherForActivityResult
        scope.launch {
            runCatching {
                val bytes = activity.contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return@runCatching
                val name = uri.lastPathSegment?.substringAfterLast('/')?.ifBlank { "本地字幕.srt" } ?: "本地字幕.srt"
                val decoded = SubtitleDecoder.decodeBytes(bytes)
                val cues = SubtitleDecoder.parseCues(decoded, name.substringAfterLast('.', "srt"))
                if (cues.isNotEmpty()) {
                    userManualSubOverride = true
                    externalSubIsAutoOnline = false
                    hardsubPrefs.edit().putString("hs_$currentFid", "").apply()
                    localSubTracks = localSubTracks + (name to cues)
                    externalCues = cues
                    embeddedCaptionText = ""
                    embeddedCaptionCues = emptyList()
                    embeddedCaptionBitmaps = emptyList()
                    activeSubId = "local:$name"
                    subtitleRevision++
                    exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                        .buildUpon()
                        .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                        .build()
                    subStatusToast = "已加载本地字幕：$name（${cues.size} 条）"
                } else {
                    subStatusToast = "字幕文件未解析到有效时间轴"
                }
            }.onFailure {
                subStatusToast = "读取本地字幕失败：${it.message}"
            }
        }
    }

    fun openCurrentInExternalPlayer() {
        val v = activeVariant ?: return
        val kind = providerKindOf(currentProvider)
        val isDirect = v.resolution.equals("original", true) || v.resolution.equals("raw", true) || v.format.equals("direct", true)
        val baseCookie = when (kind) {
            "115" -> v.cookie.ifBlank { net115.cookie }
            "baidu" -> v.cookie.ifBlank { baidu.cookie }
            else -> quark.cookie
        }
        val ua = when (kind) {
            "115" -> v.userAgent.ifBlank { Netdisk115Client.UA_115_BROWSER }
            "baidu" -> v.userAgent.ifBlank { BaiduClient.UA_BAIDU_DOWNLOAD }
            else -> v.userAgent.ifBlank { QuarkClient.PC_CLIENT_UA }
        }
        val ref = when (kind) {
            "115" -> v.referer.ifBlank { Netdisk115Client.REFERER_115 }
            "baidu" -> v.referer.ifBlank { BaiduClient.REFERER_BAIDU }
            else -> v.referer.ifBlank { "https://pan.quark.cn/" }
        }
        val orig = when (kind) {
            "115" -> Netdisk115Client.ORIGIN_115
            "baidu" -> BaiduClient.ORIGIN_BAIDU
            else -> "https://pan.quark.cn"
        }
        exoPlayer.pause()
        val preferredPkg = store.prefs.externalPlayerPackage.ifBlank {
            ExternalPlayerLauncher.detectInstalledPlayers(activity).firstOrNull()?.packageName.orEmpty()
        }
        val knownSize = if (v.size > 0L) v.size else (currentFile?.size ?: 0L)
        val ext = currentFile?.ext?.ifBlank { "mkv" } ?: "mkv"
        scope.launch {
            // Refresh the stream URL first so stale (>5 min) links don't 403 inside the external player.
            var launchUrl = v.url
            var launchCookie = baseCookie
            runCatching {
                val fresh = fetchStreamForCurrent(v.resolution, forceRefresh = true)
                val target = fresh.all.firstOrNull {
                    it.resolution.equals(v.resolution, true) && it.format.equals(v.format, true)
                } ?: fresh.selected
                if (target.url.isNotBlank()) {
                    launchUrl = target.url
                    launchCookie = target.cookie.ifBlank { launchCookie }
                }
            }
            ExternalPlayerLauncher.launch(
                context = activity,
                title = displayTitle,
                remoteUrl = launchUrl,
                cookie = launchCookie,
                userAgent = ua,
                referer = ref,
                origin = orig,
                knownSize = knownSize,
                ext = ext,
                isDirectRaw = isDirect,
                preferredPackage = preferredPkg
            ).onFailure {
                subStatusToast = "未找到外部播放器（推荐安装芝杜 / Kodi / Nova / MX / VLC）"
            }
        }
    }

    // Bind Android TV / Projector Remote Control D-Pad & Media Keys
    LaunchedEffect(exoPlayer) {
        onBindKeyHandler { event ->
            if (event.action != KeyEvent.ACTION_DOWN) return@onBindKeyHandler false
            when (event.keyCode) {
                KeyEvent.KEYCODE_DPAD_UP,
                KeyEvent.KEYCODE_DPAD_DOWN,
                KeyEvent.KEYCODE_DPAD_LEFT,
                KeyEvent.KEYCODE_DPAD_RIGHT,
                KeyEvent.KEYCODE_MENU -> remoteInputDetected = true
            }
            when (event.keyCode) {
                KeyEvent.KEYCODE_SPACE -> {
                    if (isLocked) return@onBindKeyHandler false
                    if (event.repeatCount == 0) {
                        if (exoPlayer.isPlaying) exoPlayer.pause() else exoPlayer.play()
                        controlsVisible = true
                        hudAutoHideTrigger++
                    }
                    true
                }
                KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE -> {
                    if (exoPlayer.isPlaying) exoPlayer.pause() else exoPlayer.play()
                    controlsVisible = true
                    hudAutoHideTrigger++
                    true
                }
                KeyEvent.KEYCODE_MEDIA_PLAY -> {
                    exoPlayer.play()
                    controlsVisible = true
                    hudAutoHideTrigger++
                    true
                }
                KeyEvent.KEYCODE_MEDIA_PAUSE -> {
                    exoPlayer.pause()
                    controlsVisible = true
                    hudAutoHideTrigger++
                    true
                }
                KeyEvent.KEYCODE_MEDIA_FAST_FORWARD -> {
                    val target = (exoPlayer.currentPosition + 15_000L).coerceAtMost(exoPlayer.duration.takeIf { it > 0L } ?: Long.MAX_VALUE)
                    exoPlayer.seekTo(target)
                    subStatusToast = "快进 15 秒 (${formatDurationMs(target)})"
                    controlsVisible = true
                    hudAutoHideTrigger++
                    true
                }
                KeyEvent.KEYCODE_MEDIA_REWIND -> {
                    val target = (exoPlayer.currentPosition - 15_000L).coerceAtLeast(0L)
                    exoPlayer.seekTo(target)
                    subStatusToast = "快退 15 秒 (${formatDurationMs(target)})"
                    controlsVisible = true
                    hudAutoHideTrigger++
                    true
                }
                KeyEvent.KEYCODE_DPAD_CENTER, KeyEvent.KEYCODE_ENTER, KeyEvent.KEYCODE_NUMPAD_ENTER, KeyEvent.KEYCODE_BUTTON_A -> {
                    if (isLocked) {
                        isLocked = false
                        controlsVisible = true
                        hudAutoHideTrigger++
                        true
                    } else if (!controlsVisible && activeDrawer == DrawerType.NONE) {
                        controlsVisible = true
                        hudAutoHideTrigger++
                        true
                    } else {
                        hudAutoHideTrigger++
                        false
                    }
                }
                KeyEvent.KEYCODE_DPAD_RIGHT -> {
                    if (!isLocked && !controlsVisible && activeDrawer == DrawerType.NONE) {
                        val target = (exoPlayer.currentPosition + 15_000L).coerceAtMost(exoPlayer.duration.takeIf { it > 0L } ?: Long.MAX_VALUE)
                        exoPlayer.seekTo(target)
                        subStatusToast = "快进 15 秒 (${formatDurationMs(target)})"
                        hudAutoHideTrigger++
                        true
                    } else {
                        hudAutoHideTrigger++
                        false
                    }
                }
                KeyEvent.KEYCODE_DPAD_LEFT -> {
                    if (!isLocked && !controlsVisible && activeDrawer == DrawerType.NONE) {
                        val target = (exoPlayer.currentPosition - 15_000L).coerceAtLeast(0L)
                        exoPlayer.seekTo(target)
                        subStatusToast = "快退 15 秒 (${formatDurationMs(target)})"
                        hudAutoHideTrigger++
                        true
                    } else {
                        hudAutoHideTrigger++
                        false
                    }
                }
                KeyEvent.KEYCODE_DPAD_UP, KeyEvent.KEYCODE_DPAD_DOWN -> {
                    if (isLocked) isLocked = false
                    if (!controlsVisible && activeDrawer == DrawerType.NONE) {
                        controlsVisible = true
                        hudAutoHideTrigger++
                        true
                    } else {
                        hudAutoHideTrigger++
                        false
                    }
                }
                KeyEvent.KEYCODE_MENU -> {
                    if (event.repeatCount != 0) return@onBindKeyHandler true
                    if (isLocked) isLocked = false
                    when {
                        !controlsVisible -> {
                            controlsVisible = true
                            hudAutoHideTrigger++
                        }
                        activeDrawer == DrawerType.NONE -> {
                            lastOpenedDrawer = DrawerType.SUBTITLE
                            activeDrawer = DrawerType.SUBTITLE
                            hudAutoHideTrigger++
                        }
                        else -> activeDrawer = DrawerType.NONE
                    }
                    true
                }
                KeyEvent.KEYCODE_INFO -> {
                    showStatsOverlay = !showStatsOverlay
                    if (showStatsOverlay) {
                        statsSummary = buildExoStatsSummary(
                            exoPlayer = exoPlayer,
                            variant = activeVariant,
                            file = latestCurrentFile,
                            provider = latestCurrentProvider,
                            durationMs = durationMs,
                            positionMs = positionMs,
                            bufferedMs = bufferedMs
                        )
                    }
                    hudAutoHideTrigger++
                    true
                }
                KeyEvent.KEYCODE_MEDIA_NEXT -> {
                    if (currentFileIndex + 1 < files.size) {
                        persistProgressNow()
                        currentFileIndex += 1
                        true
                    } else false
                }
                KeyEvent.KEYCODE_MEDIA_PREVIOUS -> {
                    if (currentFileIndex > 0) {
                        persistProgressNow()
                        currentFileIndex -= 1
                        true
                    } else false
                }
                else -> false
            }
        }
    }

    // Load stream + auto-match cloud subtitle whenever currentFid or retryToken changes
    LaunchedEffect(currentFid, retryToken) {
        if (exoPlayer.currentMediaItem?.mediaId != currentFid) {
            exoPlayer.clearMediaItems()
            activeProxy.getAndSet(null)?.let(LocalStreamProxy::unregisterStream)
            durationMs = 0L
            positionMs = 0L
            streamInfo = null
            activeVariant = null
        }
        if (currentFid.isBlank()) {
            errorMsg = "缺少视频文件 ID"
            loadingStream = false
            return@LaunchedEffect
        }
        loadingStream = true
        errorMsg = ""
        nextEpCountdown = -1
        externalCues = emptyList()
        onlineSubs = emptyList()
        onlineSubSearched = false
        onlineSubSearching = false
        externalSubIsAutoOnline = false
        userManualSubOverride = false
        detectedHardsub = hardsubPrefs.getString("hs_$currentFid", "") == "1"
        hardsubGuardRunning = false
        subOffsetMs = 0L
        embeddedCaptionText = ""
        embeddedCaptionCues = emptyList()
        embeddedCaptionBitmaps = emptyList()
        activeSubId = "auto"
        val mediaId = mediaItem?.id
        if (audioPrefMediaId != mediaId) {
            preferredAudioLabel = ""
            audioPrefMediaId = mediaId
        }
        localSubTracks = emptyList()
        resumeBannerText = ""
        subtitleRevision++
        subtitleDragActive = false
        triedFallbackUrls.clear()
        refreshedOnError = false
        val gen = ++loadGeneration

        try {
            val info = fetchStreamForCurrent(
                prefer = store.prefs.preferredResolution,
                forceRefresh = retryToken > 0
            )
            if (gen != loadGeneration) return@LaunchedEffect
            streamInfo = info
            activeVariant = info.selected

            exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                .buildUpon()
                .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, false)
                .setPreferredAudioLanguages("zh", "chi", "zho", "cmn", "en", "eng")
                .clearOverridesOfType(C.TRACK_TYPE_AUDIO)
                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
                .setPreferredTextLanguages("zh", "chi", "zho", "zh-CN", "zh-Hans", "zh-Hant", "cmn", "en")
                .setSelectUndeterminedTextLanguage(true)
                .clearOverridesOfType(C.TRACK_TYPE_TEXT)
                .build()
            setPlayableVariant(info.selected)
            exoPlayer.playbackParameters = PlaybackParameters(playbackSpeed)
            exoPlayer.prepare()

            // Restore watch progress if matching current file
            val saved = mediaItem?.let { store.getProgress(it.id) }
            if (saved != null && saved.fid == currentFid && saved.positionMs > 10_000L && !saved.isCompleted) {
                exoPlayer.seekTo(saved.positionMs)
                resumeBannerText = "已从 ${formatDurationMs(saved.positionMs)} 继续播放"
            }
            exoPlayer.playWhenReady = true
            loadingStream = false
            hudAutoHideTrigger++
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            if (gen != loadGeneration) return@LaunchedEffect
            loadingStream = false
            errorMsg = e.message ?: "获取视频播放流失败"
            controlsVisible = true
        }

        // Priority (1) Embedded soft track -> (2) Cloud folder sub -> (3) Hardsub check -> (4) Timeline-verified online fallback
        for (w in 0 until 20) {
            if (gen != loadGeneration) return@LaunchedEffect
            if (exoPlayer.playbackState == Player.STATE_READY && exoPlayer.duration > 0L) {
                delay(400L)
                break
            }
            delay(150L)
        }
        if (gen != loadGeneration) return@LaunchedEffect

        val hasZhEmbedded = embeddedSubTracks.any {
            Regex("""(zh|chi|chs|cht|zho|cmn|中文|简|繁|国语|双语)""", RegexOption.IGNORE_CASE).containsMatchIn(it.label)
        }
        val subs = mediaItem?.subtitles.orEmpty()
        val bestSub = if (subs.isNotEmpty()) MediaParser.pickBestSubtitleForFile(subs, currentFile, mediaItem?.isTv == true) else null
        if (detectedHardsub || (embeddedSubTracks.isNotEmpty() && (hasZhEmbedded || bestSub == null))) {
            return@LaunchedEffect
        }

        val cloudSubRev = subtitleRevision
        var attachedCloud = false
        if (bestSub != null) {
            runCatching {
                val file = downloadCloudSubtitle(bestSub)
                val cues = SubtitleDecoder.parseCues(SubtitleDecoder.decodeBytes(file.readBytes()), bestSub.ext)
                if (cues.isNotEmpty() && gen == loadGeneration && cloudSubRev == subtitleRevision) {
                    externalCues = cues
                    externalSubIsAutoOnline = false
                    embeddedCaptionText = ""
                    embeddedCaptionCues = emptyList()
                    embeddedCaptionBitmaps = emptyList()
                    activeSubId = "cloud:${bestSub.fid}"
                    subtitleRevision++
                    attachedCloud = true
                    exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                        .buildUpon()
                        .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                        .build()
                }
            }
        }
        if (!attachedCloud && gen == loadGeneration && cloudSubRev == subtitleRevision && embeddedSubTracks.isEmpty()) {
            ensureOnlineSubtitleFallback(autoAttach = true)
        }
    }

    // Poll playback position smoothly every 250ms (keeps subtitle overlay & progress bar silky smooth)
    LaunchedEffect(exoPlayer) {
        var tick = 0
        while (true) {
            delay(250L)
            if (!isScrubbing) {
                positionMs = exoPlayer.currentPosition.coerceAtLeast(0L)
            }
            durationMs = exoPlayer.duration.coerceAtLeast(0L)
            bufferedMs = exoPlayer.bufferedPosition.coerceAtLeast(0L)
            tick++
            if (showStatsOverlay && tick % 3 == 0) {
                statsSummary = buildExoStatsSummary(
                    exoPlayer = exoPlayer,
                    variant = activeVariant,
                    file = latestCurrentFile,
                    provider = latestCurrentProvider,
                    durationMs = durationMs,
                    positionMs = positionMs,
                    bufferedMs = bufferedMs
                )
            }
            if (tick % 20 == 0 && exoPlayer.isPlaying) {
                persistProgressNow()
            }
        }
    }

    // Auto-hide HUD after playing while no drawer open (longer on TV / Projector for remote navigation)
    LaunchedEffect(controlsVisible, isPlaying, activeDrawer, hudAutoHideTrigger, effectiveTvMode, isScrubbing, subtitleDragActive) {
        if (controlsVisible && isPlaying && activeDrawer == DrawerType.NONE && !isScrubbing && !subtitleDragActive) {
            delay(if (effectiveTvMode) 8000L else 4500L)
            controlsVisible = false
        }
    }

    // Move D-pad focus into controls or right-side drawer automatically for TV / Projector remotes (restore pill focus when drawer closes!)
    val showPlaybackError = errorMsg.isNotBlank() && !isInPip && activeDrawer == DrawerType.NONE
    LaunchedEffect(controlsVisible, activeDrawer, isLocked, effectiveTvMode, isInPip, showPlaybackError) {
        if (!effectiveTvMode || isInPip || activeDrawer != DrawerType.NONE) return@LaunchedEffect
        if (showPlaybackError) {
            delay(60L)
            runCatching { retryFocusRequester.requestFocus() }
        } else if (controlsVisible && !isLocked) {
            val restoreTarget = when (lastOpenedDrawer) {
                DrawerType.EPISODES -> episodesPillFocusRequester
                DrawerType.SPEED -> speedPillFocusRequester
                DrawerType.AUDIO -> audioPillFocusRequester
                DrawerType.SUBTITLE -> subtitlePillFocusRequester
                DrawerType.QUALITY -> qualityPillFocusRequester
                DrawerType.SETTINGS -> settingsPillFocusRequester
                DrawerType.NONE -> controlsFocusRequester
            }
            repeat(4) { attempt ->
                delay(if (attempt == 0) 60L else 90L)
                if (runCatching { restoreTarget.requestFocus() }.isSuccess) {
                    if (attempt > 0 || lastOpenedDrawer != DrawerType.NONE) lastOpenedDrawer = DrawerType.NONE
                    return@LaunchedEffect
                }
            }
            runCatching { controlsFocusRequester.requestFocus() }
            lastOpenedDrawer = DrawerType.NONE
        }
    }

    // Clear resume toast & subtitle toast automatically
    LaunchedEffect(resumeBannerText) {
        if (resumeBannerText.isNotBlank()) {
            delay(5000L)
            resumeBannerText = ""
        }
    }
    LaunchedEffect(subStatusToast) {
        if (subStatusToast.isNotBlank()) {
            delay(3200L)
            subStatusToast = ""
        }
    }

    // Next-episode countdown ticker
    LaunchedEffect(nextEpCountdown) {
        if (nextEpCountdown > 0) {
            delay(1000L)
            nextEpCountdown--
        } else if (nextEpCountdown == 0) {
            if (currentFileIndex + 1 < files.size) {
                persistProgressNow()
                currentFileIndex++
            }
            nextEpCountdown = -1
        }
    }

    // Natural Android Back gesture / TV Back remote handling
    BackHandler {
        when {
            activeDrawer != DrawerType.NONE -> activeDrawer = DrawerType.NONE
            isLocked -> {
                isLocked = false
                controlsVisible = true
                hudAutoHideTrigger++
            }
            effectiveTvMode && controlsVisible -> controlsVisible = false
            else -> {
                persistProgressNow()
                onExit()
            }
        }
    }

    fun switchResolution(variant: VideoVariant) {
        if (errorMsg.isBlank() && variant.resolution == activeVariant?.resolution && variant.url == activeVariant?.url) {
            activeDrawer = DrawerType.NONE
            return
        }
        val savedPos = exoPlayer.currentPosition.coerceAtLeast(0L)
        val shouldPlay = exoPlayer.playWhenReady
        activeDrawer = DrawerType.NONE
        store.updatePrefs { it.copy(preferredResolution = variant.resolution) }

        val gen = ++loadGeneration
        val subRev = subtitleRevision
        val needRefresh = (streamInfo?.expiresAt ?: 0L) - System.currentTimeMillis() < 60_000L
        scope.launch {
            var targetVariant = variant
            if (needRefresh && currentFid.isNotBlank()) {
                subStatusToast = "正在刷新 ${variant.label} 播放流…"
                val fresh = runCatching {
                    fetchStreamForCurrent(variant.resolution, forceRefresh = true)
                }.getOrNull()
                if (gen != loadGeneration) return@launch
                if (fresh != null) {
                    streamInfo = fresh
                    targetVariant = fresh.selected
                }
            }
            if (gen != loadGeneration) return@launch

            activeVariant = targetVariant
            triedFallbackUrls.clear()
            refreshedOnError = false
            embeddedCaptionText = ""
            embeddedCaptionCues = emptyList()
            embeddedCaptionBitmaps = emptyList()
            val paramBuilder = exoPlayer.trackSelectionParameters.buildUpon()
                .setTrackTypeDisabled(C.TRACK_TYPE_AUDIO, false)
                .clearOverridesOfType(C.TRACK_TYPE_AUDIO)
            // Preserve embedded subtitle preference across resolution switch (re-matched in onTracksChanged)
            if (activeSubId.startsWith("emb_") || activeSubId == "auto" || (externalSubIsAutoOnline && !userManualSubOverride)) {
                if (activeSubId.startsWith("emb_")) activeSubId = "auto"
                paramBuilder
                    .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
                    .setPreferredTextLanguages("zh", "chi", "zho", "zh-CN", "zh-Hans", "zh-Hant", "cmn", "en")
                    .setSelectUndeterminedTextLanguage(true)
                    .clearOverridesOfType(C.TRACK_TYPE_TEXT)
            } else if (activeSubId == "off" || externalCues.isNotEmpty()) {
                paramBuilder.setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
            }
            exoPlayer.trackSelectionParameters = paramBuilder.build()
            setPlayableVariant(targetVariant)
            errorMsg = ""
            exoPlayer.playbackParameters = PlaybackParameters(playbackSpeed)
            exoPlayer.prepare()
            if (savedPos > 1000L) exoPlayer.seekTo(savedPos)
            exoPlayer.playWhenReady = shouldPlay
            subStatusToast = "已切换至 ${targetVariant.label}"

            val targetIsTranscode = !targetVariant.resolution.equals("original", true) &&
                !targetVariant.resolution.equals("raw", true) &&
                !targetVariant.format.equals("direct", true)
            if (targetIsTranscode && activeSubId != "off" && externalCues.isEmpty()) {
                val cloudBest = MediaParser.pickBestSubtitleForFile(mediaItem?.subtitles.orEmpty(), currentFile, mediaItem?.isTv == true)
                if (cloudBest != null) {
                    scope.launch {
                        subStatusToast = "正在加载字幕：${cloudBest.name}…"
                        runCatching {
                            val subF = downloadCloudSubtitle(cloudBest)
                            if (gen != loadGeneration || subRev != subtitleRevision) return@runCatching
                            val cues = SubtitleDecoder.parseCues(SubtitleDecoder.decodeBytes(subF.readBytes()), cloudBest.ext)
                            if (gen != loadGeneration || subRev != subtitleRevision) return@runCatching
                            externalCues = cues
                            externalSubIsAutoOnline = false
                            embeddedCaptionText = ""
                            embeddedCaptionCues = emptyList()
                            embeddedCaptionBitmaps = emptyList()
                            preferredEmbeddedSubLabel = ""
                            activeSubId = "cloud:${cloudBest.fid}"
                            subtitleRevision++
                            exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                                .buildUpon()
                                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                                .build()
                            subStatusToast = "已启用字幕：${cloudBest.name}"
                        }
                    }
                } else if (!detectedHardsub) {
                    ensureOnlineSubtitleFallback(autoAttach = true)
                }
            }
        }
    }

    suspend fun captureRawFramePixelCopy(): RawVideoFrame? {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return null
        val sv = playerViewRef?.videoSurfaceView as? SurfaceView ?: return null
        if (!sv.holder.surface.isValid || sv.width < 16 || sv.height < 16) return null
        val dstW = 480
        val dstH = (480.0 * sv.height / sv.width).toInt().coerceIn(120, 480)
        val bmp = Bitmap.createBitmap(dstW, dstH, Bitmap.Config.ARGB_8888)
        val ok = kotlinx.coroutines.suspendCancellableCoroutine<Boolean> { cont ->
            runCatching {
                PixelCopy.request(sv, bmp, { code ->
                    if (cont.isActive) cont.resume(code == PixelCopy.SUCCESS) {}
                }, Handler(Looper.getMainLooper()))
            }.onFailure {
                if (cont.isActive) cont.resume(false) {}
            }
        }
        if (!ok) {
            bmp.recycle()
            return null
        }
        val frame = HardsubDetector.extractRawFrame(bmp)
        bmp.recycle()
        return frame
    }

    suspend fun captureAndAnalyzePair(gen: Int): HardsubPairResult? {
        if (gen != loadGeneration) return null
        val f1 = captureRawFramePixelCopy() ?: return null
        delay(360L)
        if (gen != loadGeneration) return null
        val f2 = captureRawFramePixelCopy() ?: return null
        return HardsubDetector.compareFramePair(f1, f2)
    }

    fun confirmDetectedHardsub(gen: Int, fid: String) {
        if (gen != loadGeneration || userManualSubOverride) return
        detectedHardsub = true
        hardsubPrefs.edit().putString("hs_$fid", "1").apply()
        if (externalSubIsAutoOnline) {
            externalCues = emptyList()
            externalSubIsAutoOnline = false
            activeSubId = "off"
            subStatusToast = "检测到视频内嵌硬字幕，已自动关闭重叠的在线字幕"
        }
    }

    fun detachAutoOnlineOnCaptureFailure(gen: Int) {
        if (gen != loadGeneration || userManualSubOverride) return
        if (externalSubIsAutoOnline) {
            externalCues = emptyList()
            externalSubIsAutoOnline = false
            activeSubId = "off"
            subStatusToast = "当前画面无法检测硬字幕，已取消自动在线字幕以避免重叠，可在字幕菜单手动选择"
        }
    }

    fun runHardsubGuard(gen: Int, fid: String, probeTimes: List<Double>) {
        if (hardsubGuardRunning || fid.isBlank()) return
        val subRev = subtitleRevision
        hardsubGuardRunning = true
        scope.launch {
            try {
                var samples = 0
                var captureFailures = 0
                var firstFullFrame: HardsubPairResult? = null
                var firstFullFrameSec = -1.0
                while (gen == loadGeneration && samples < 6 && !userManualSubOverride && externalSubIsAutoOnline) {
                    delay(3500L)
                    if (gen != loadGeneration || userManualSubOverride || !externalSubIsAutoOnline) return@launch
                    if (!exoPlayer.isPlaying || exoPlayer.duration <= 0L) continue
                    val posSec = exoPlayer.currentPosition / 1000.0
                    if (posSec < 8.0) continue
                    val nextProbe = probeTimes.firstOrNull { it - posSec in 0.3..2.2 }
                    if (nextProbe != null) delay(((nextProbe - posSec) * 1000.0).toLong())
                    if (gen != loadGeneration || userManualSubOverride || !externalSubIsAutoOnline || !exoPlayer.isPlaying) continue

                    samples++
                    val pair = captureAndAnalyzePair(gen)
                    if (pair == null) {
                        if (gen != loadGeneration || userManualSubOverride || !externalSubIsAutoOnline) return@launch
                        captureFailures++
                        if (captureFailures >= 2) {
                            detachAutoOnlineOnCaptureFailure(gen)
                            return@launch
                        }
                        continue
                    }
                    captureFailures = 0
                    if (pair.confirmedLetterbox) {
                        confirmDetectedHardsub(gen, fid)
                        return@launch
                    }
                    if (pair.hasFullFrameCandidate) {
                        val nowSec = exoPlayer.currentPosition / 1000.0
                        if (firstFullFrame == null) {
                            firstFullFrame = pair
                            firstFullFrameSec = nowSec
                        } else if (kotlin.math.abs(nowSec - firstFullFrameSec) >= 2.5 &&
                            HardsubDetector.hasSubtitleChangedBetween(firstFullFrame, pair)
                        ) {
                            confirmDetectedHardsub(gen, fid)
                            return@launch
                        }
                    }
                }
                if (gen == loadGeneration && samples >= 6 && !detectedHardsub && !userManualSubOverride) {
                    if (hardsubPrefs.getString("hs_$fid", "").isNullOrEmpty()) {
                        hardsubPrefs.edit().putString("hs_$fid", "0").apply()
                    }
                }
            } finally {
                if (gen == loadGeneration && subRev == subtitleRevision) hardsubGuardRunning = false
            }
        }
    }

    selectOnlineSubtitleFn = { sub: OnlineSubtitleCandidate, silent: Boolean ->
        val gen = loadGeneration
        val subRev = subtitleRevision
        val vidDurSec = (exoPlayer.duration.takeIf { it > 0L } ?: durationMs) / 1000.0
        scope.launch {
            if (!silent) subStatusToast = "正在下载在线字幕：${sub.name}…"
            val file = OnlineSubtitleService.downloadToLocal(store, sub, vidDurSec)
            if (gen != loadGeneration || subRev != subtitleRevision) return@launch
            if (file == null) {
                if (!silent) subStatusToast = "在线字幕文件无效或时间轴不匹配"
                return@launch
            }
            val cues = SubtitleDecoder.parseCues(SubtitleDecoder.decodeBytes(file.readBytes()), sub.ext)
            if (cues.isEmpty()) {
                if (!silent) subStatusToast = "在线字幕内容为空"
                return@launch
            }
            userManualSubOverride = true
            externalSubIsAutoOnline = false
            hardsubPrefs.edit().putString("hs_$currentFid", "").apply()
            externalCues = cues
            embeddedCaptionText = ""
            embeddedCaptionCues = emptyList()
            embeddedCaptionBitmaps = emptyList()
            preferredEmbeddedSubLabel = ""
            activeSubId = "online:${sub.url}"
            subtitleRevision++
            exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                .buildUpon()
                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                .build()
            if (!silent) {
                val shortName = sub.name.substringBeforeLast('.').take(22)
                subStatusToast = "已切换在线字幕：$shortName"
            }
        }
    }

    ensureOnlineSubtitleFallbackFn = { autoAttach: Boolean, forceRefresh: Boolean ->
        val item = mediaItem
        val file = currentFile
        if (item != null && file != null) {
            val gen = loadGeneration
            val subRev = subtitleRevision
            scope.launch {
                val vidDurSec = (exoPlayer.duration.takeIf { it > 0L } ?: durationMs) / 1000.0
                val cachedHs = hardsubPrefs.getString("hs_${file.fid}", "")
                if (autoAttach && !userManualSubOverride) {
                    if (cachedHs == "1") {
                        detectedHardsub = true
                        activeSubId = "off"
                        return@launch
                    }
                    if (HardsubDetector.hasExplicitHardsubFilename(file.name) && cachedHs != "0") {
                        detectedHardsub = true
                        hardsubPrefs.edit().putString("hs_${file.fid}", "1").apply()
                        activeSubId = "off"
                        subStatusToast = "检测到内嵌硬字幕片源，已跳过在线字幕"
                        return@launch
                    }
                }
                if ((!onlineSubSearched || forceRefresh) && !onlineSubSearching) {
                    onlineSubSearching = true
                    val found = runCatching {
                        OnlineSubtitleService.search(item, file, if (providerKind == "115") net115 else null, vidDurSec)
                    }.getOrDefault(emptyList())
                    onlineSubSearching = false
                    if (gen != loadGeneration || subRev != subtitleRevision) return@launch
                    onlineSubs = found
                    onlineSubSearched = true
                }
                if (autoAttach && gen == loadGeneration && subRev == subtitleRevision && activeSubId != "off" && !userManualSubOverride && !detectedHardsub && externalCues.isEmpty() && onlineSubs.isNotEmpty()) {
                    if (cachedHs != "0" && exoPlayer.currentPosition > 6000L && exoPlayer.isPlaying) {
                        val prePair = captureAndAnalyzePair(gen)
                        if (gen != loadGeneration) return@launch
                        if (prePair == null) {
                            activeSubId = "off"
                            subStatusToast = "当前画面无法检测硬字幕，已暂不自动挂载在线字幕，可在字幕菜单手动选择"
                            return@launch
                        }
                        if (prePair.confirmedLetterbox) {
                            detectedHardsub = true
                            hardsubPrefs.edit().putString("hs_${file.fid}", "1").apply()
                            activeSubId = "off"
                            subStatusToast = "检测到视频内嵌硬字幕，已跳过在线字幕"
                            return@launch
                        }
                    }
                    for (cand in onlineSubs.take(3)) {
                        if (gen != loadGeneration || subRev != subtitleRevision || activeSubId == "off" || userManualSubOverride || externalCues.isNotEmpty()) break
                        val subFile = OnlineSubtitleService.downloadToLocal(store, cand, vidDurSec)
                        if (subFile != null && gen == loadGeneration && subRev == subtitleRevision) {
                            val cues = SubtitleDecoder.parseCues(SubtitleDecoder.decodeBytes(subFile.readBytes()), cand.ext)
                            val rep = OnlineSubtitleService.inspectSubtitleTimeline(cues, vidDurSec)
                            if (cues.isNotEmpty() && rep.isValid) {
                                externalCues = cues
                                externalSubIsAutoOnline = true
                                embeddedCaptionText = ""
                                embeddedCaptionCues = emptyList()
                                embeddedCaptionBitmaps = emptyList()
                                preferredEmbeddedSubLabel = ""
                                activeSubId = "online:${cand.url}"
                                subtitleRevision++
                                exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                                    .buildUpon()
                                    .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                                    .build()
                                val shortName = cand.name.substringBeforeLast('.').take(22)
                                subStatusToast = "已自动匹配在线字幕：$shortName"
                                if (cachedHs != "0") {
                                    runHardsubGuard(gen, file.fid, rep.probeTimesSec)
                                }
                                break
                            }
                        }
                    }
                }
            }
        }
    }

    fun selectCloudSubtitle(sub: SubtitleTrack) {
        val expectedGen = loadGeneration
        val expectedFid = latestCurrentFid
        val subRev = subtitleRevision
        scope.launch {
            subStatusToast = "正在加载字幕：${sub.name}…"
            runCatching {
                val file = downloadCloudSubtitle(sub)
                if (expectedGen != loadGeneration || expectedFid != latestCurrentFid || subRev != subtitleRevision) return@launch
                val cues = SubtitleDecoder.parseCues(SubtitleDecoder.decodeBytes(file.readBytes()), sub.ext)
                if (expectedGen != loadGeneration || expectedFid != latestCurrentFid || subRev != subtitleRevision) return@launch
                userManualSubOverride = true
                externalSubIsAutoOnline = false
                hardsubPrefs.edit().putString("hs_$currentFid", "").apply()
                externalCues = cues
                embeddedCaptionText = ""
                embeddedCaptionCues = emptyList()
                embeddedCaptionBitmaps = emptyList()
                preferredEmbeddedSubLabel = ""
                activeSubId = "cloud:${sub.fid}"
                subtitleRevision++
                exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                    .buildUpon()
                    .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                    .build()
                subStatusToast = "已启用字幕：${sub.name}"
            }.onFailure {
                if (expectedGen != loadGeneration || expectedFid != latestCurrentFid) return@launch
                subStatusToast = "字幕加载失败：${it.message}"
            }
        }
    }

    fun selectEmbeddedSubtitle(opt: EmbeddedTrackOption) {
        userManualSubOverride = true
        externalSubIsAutoOnline = false
        hardsubPrefs.edit().putString("hs_$currentFid", "").apply()
        externalCues = emptyList()
        embeddedCaptionText = ""
        embeddedCaptionCues = emptyList()
        embeddedCaptionBitmaps = emptyList()
        activeSubId = opt.id
        subtitleRevision++
        preferredEmbeddedSubLabel = opt.label
        exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
            .buildUpon()
            .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
            .setSelectUndeterminedTextLanguage(true)
            .setOverrideForType(TrackSelectionOverride(opt.group.mediaTrackGroup, opt.trackIndex))
            .build()
        subStatusToast = "已切换内封字幕：${opt.label}"
    }

    fun disableSubtitles() {
        userManualSubOverride = true
        externalSubIsAutoOnline = false
        externalCues = emptyList()
        embeddedCaptionText = ""
        embeddedCaptionCues = emptyList()
        embeddedCaptionBitmaps = emptyList()
        preferredEmbeddedSubLabel = ""
        activeSubId = "off"
        subtitleRevision++
        exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
            .buildUpon()
            .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
            .build()
    }

    fun selectAudioTrack(opt: EmbeddedTrackOption) {
        activeAudioId = opt.id
        preferredAudioLabel = opt.label
        exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
            .buildUpon()
            .setOverrideForType(TrackSelectionOverride(opt.group.mediaTrackGroup, opt.trackIndex))
            .build()
        activeDrawer = DrawerType.NONE
        subStatusToast = "已切换音轨：${opt.label}"
    }

    val activeStyledCues = remember(externalCues, embeddedCaptionCues, positionMs, subOffsetMs, activeSubId) {
        when {
            activeSubId == "off" -> emptyList()
            externalCues.isNotEmpty() -> SubtitleDecoder.activeCuesAt(externalCues, positionMs, subOffsetMs)
            else -> embeddedCaptionCues
        }
    }
    val canMoveExternalSub = !effectiveTvMode && !isInPip && !isLocked && externalCues.isNotEmpty() && activeSubId != "off"
    val canOffsetExternalSub = !effectiveTvMode && !isInPip && externalCues.isNotEmpty() && activeSubId != "off" &&
        playerContainerWidthPx > 0 && playerContainerHeightPx > 0
    val readOnlySubOffsetModifier = if (canOffsetExternalSub) {
        Modifier.offset {
            IntOffset((subOffsetXFrac * playerContainerWidthPx).roundToInt(), (subOffsetYFrac * playerContainerHeightPx).roundToInt())
        }
    } else Modifier
    fun saveSubtitlePosition(x: Float, y: Float) {
        subOffsetXFrac = x.coerceIn(-0.40f, 0.40f)
        subOffsetYFrac = y.coerceIn(-0.72f, 0.15f)
        store.updatePrefs {
            it.copy(subtitleOffsetXFrac = subOffsetXFrac, subtitleOffsetYFrac = subOffsetYFrac)
        }
    }

    val audioManager = remember { activity.getSystemService(Context.AUDIO_SERVICE) as AudioManager }
    val maxVolume = remember { audioManager.getStreamMaxVolume(AudioManager.STREAM_MUSIC).coerceAtLeast(1) }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black)
            .then(if (effectiveTvMode) Modifier else Modifier.onSizeChanged {
                playerContainerWidthPx = it.width
                playerContainerHeightPx = it.height
            })
            .pointerInput(isTvMode) {
                if (!isTvMode) awaitEachGesture {
                    val down = awaitFirstDown(requireUnconsumed = false, pass = PointerEventPass.Initial)
                    if (down.type == PointerType.Touch) remoteInputDetected = false
                }
            }
    ) {
        // 1. Native Media3 Hardware Video Surface
        // IMPORTANT: Hide PlayerView's built-in SubtitleView so ONLY our unified Obsidian Compose
        // subtitle overlay renders embedded & external subtitles (prevents duplicate dual captions!).
        AndroidView(
            modifier = Modifier.fillMaxSize(),
            factory = { ctx ->
                PlayerView(ctx).apply {
                    playerViewRef = this
                    player = exoPlayer
                    useController = false
                    keepScreenOn = true
                    resizeMode = aspectMode.resizeMode
                    subtitleView?.visibility = View.GONE
                    isFocusable = false
                    isFocusableInTouchMode = false
                    descendantFocusability = ViewGroup.FOCUS_BLOCK_DESCENDANTS
                    layoutParams = FrameLayout.LayoutParams(
                        ViewGroup.LayoutParams.MATCH_PARENT,
                        ViewGroup.LayoutParams.MATCH_PARENT
                    )
                }
            },
            update = { view ->
                view.resizeMode = aspectMode.resizeMode
                if (view.subtitleView?.visibility != View.GONE) {
                    view.subtitleView?.visibility = View.GONE
                }
            }
        )

        // Optional night-mode soft dimming overlay over video surface
        if (dimOverlayAlpha > 0.01f) {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Color.Black.copy(alpha = dimOverlayAlpha.coerceIn(0f, 0.72f)))
            )
        }

        // 2. Cinema Gesture Layer (Tap / Double-Tap / Long-Press 2x / Horizontal Seek / Brightness / Volume)
        if (!isInPip) {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .pointerInput(isLocked, activeDrawer, playbackSpeed) {
                        detectTapGestures(
                            onTap = {
                                if (activeDrawer != DrawerType.NONE) {
                                    activeDrawer = DrawerType.NONE
                                } else {
                                    controlsVisible = !controlsVisible
                                    if (controlsVisible) hudAutoHideTrigger++
                                }
                            },
                            onDoubleTap = { offset ->
                                if (isLocked || activeDrawer != DrawerType.NONE) return@detectTapGestures
                                val w = size.width.toFloat().coerceAtLeast(1f)
                                val ratio = offset.x / w
                                when {
                                    ratio < 0.30f -> {
                                        val target = (exoPlayer.currentPosition - 10_000L).coerceAtLeast(0L)
                                        exoPlayer.seekTo(target)
                                        positionMs = target
                                        gestureKind = GestureOverlayKind.DOUBLE_TAP_LEFT
                                        gestureText = "« 快退 10 秒"
                                        scope.launch {
                                            delay(650L)
                                            if (gestureKind == GestureOverlayKind.DOUBLE_TAP_LEFT) gestureKind = GestureOverlayKind.NONE
                                        }
                                    }
                                    ratio > 0.70f -> {
                                        val dur = exoPlayer.duration.coerceAtLeast(0L)
                                        val target = (exoPlayer.currentPosition + 10_000L).let { if (dur > 0) minOf(it, dur) else it }
                                        exoPlayer.seekTo(target)
                                        positionMs = target
                                        gestureKind = GestureOverlayKind.DOUBLE_TAP_RIGHT
                                        gestureText = "快进 10 秒 »"
                                        scope.launch {
                                            delay(650L)
                                            if (gestureKind == GestureOverlayKind.DOUBLE_TAP_RIGHT) gestureKind = GestureOverlayKind.NONE
                                        }
                                    }
                                    else -> {
                                        if (exoPlayer.isPlaying) exoPlayer.pause() else exoPlayer.play()
                                        controlsVisible = true
                                        hudAutoHideTrigger++
                                    }
                                }
                            },
                            onLongPress = {
                                if (isLocked || activeDrawer != DrawerType.NONE) return@detectTapGestures
                                if (exoPlayer.isPlaying) {
                                    exoPlayer.playbackParameters = PlaybackParameters(2.0f)
                                    gestureKind = GestureOverlayKind.SPEED_2X
                                    gestureText = "2.0× 倍速快进中"
                                }
                            },
                            onPress = {
                                try {
                                    tryAwaitRelease()
                                } finally {
                                    if (gestureKind == GestureOverlayKind.SPEED_2X) {
                                        exoPlayer.playbackParameters = PlaybackParameters(playbackSpeed)
                                        gestureKind = GestureOverlayKind.NONE
                                    }
                                }
                            }
                        )
                    }
                    .pointerInput(isLocked, activeDrawer, currentFid) {
                        awaitEachGesture {
                            val down = awaitFirstDown(requireUnconsumed = false)
                            if (isLocked || activeDrawer != DrawerType.NONE) return@awaitEachGesture
                            val startX = down.position.x
                            val width = size.width.toFloat().coerceAtLeast(1f)
                            val height = size.height.toFloat().coerceAtLeast(1f)

                            var mode = 0 // 0=undecided, 1=seek, 2=brightness, 3=volume
                            val startPosMs = exoPlayer.currentPosition.coerceAtLeast(0L)
                            val totalDurMs = exoPlayer.duration.coerceAtLeast(0L)
                            var curBrightness = activity.window.attributes.screenBrightness.let { if (it < 0f) 0.5f else it }
                            var curVolume = audioManager.getStreamVolume(AudioManager.STREAM_MUSIC).toFloat() / maxVolume.toFloat()
                            var totalDx = 0f
                            var totalDy = 0f

                            try {
                                while (true) {
                                    val event = awaitPointerEvent()
                                    val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                    if (gestureKind == GestureOverlayKind.SPEED_2X) {
                                        if (!change.pressed) break
                                        continue
                                    }
                                    if (!change.pressed) {
                                        if (mode == 1) {
                                            exoPlayer.seekTo(scrubTargetMs)
                                            positionMs = scrubTargetMs
                                        }
                                        break
                                    }
                                    val delta = change.positionChange()
                                    totalDx += delta.x
                                    totalDy += delta.y

                                    if (mode == 0 && (abs(totalDx) > 32f || abs(totalDy) > 32f)) {
                                        mode = when {
                                            abs(totalDx) > abs(totalDy) -> 1
                                            startX < width * 0.5f -> 2
                                            else -> 3
                                        }
                                        if (mode == 1) {
                                            if (totalDurMs <= 0L) return@awaitEachGesture
                                            isScrubbing = true
                                        }
                                    }

                                    when (mode) {
                                        1 -> {
                                            change.consume()
                                            val spanMs = minOf(totalDurMs, 180_000L)
                                            val deltaMs = ((totalDx / width) * spanMs).toLong()
                                            val target = (startPosMs + deltaMs).coerceIn(0L, totalDurMs)
                                            scrubTargetMs = target
                                            positionMs = target
                                            val sign = if (deltaMs >= 0) "+" else "-"
                                            gestureKind = GestureOverlayKind.SEEK
                                            gestureText = "${formatDurationMs(target)} / ${formatDurationMs(totalDurMs)}  ($sign${formatDurationMs(abs(deltaMs))})"
                                        }
                                        2 -> {
                                            change.consume()
                                            curBrightness = (curBrightness - delta.y / (height * 0.72f)).coerceIn(0.02f, 1f)
                                            screenBrightness = curBrightness
                                            val lp = activity.window.attributes
                                            lp.screenBrightness = curBrightness
                                            activity.window.attributes = lp
                                            gestureKind = GestureOverlayKind.BRIGHTNESS
                                            gesturePercent = curBrightness
                                            gestureText = "亮度 ${(curBrightness * 100).roundToInt()}%"
                                        }
                                        3 -> {
                                            change.consume()
                                            curVolume = (curVolume - delta.y / (height * 0.72f)).coerceIn(0f, 1f)
                                            audioManager.setStreamVolume(
                                                AudioManager.STREAM_MUSIC,
                                                (curVolume * maxVolume).roundToInt().coerceIn(0, maxVolume),
                                                0
                                            )
                                            gestureKind = GestureOverlayKind.VOLUME
                                            gesturePercent = curVolume
                                            gestureText = "音量 ${(curVolume * 100).roundToInt()}%"
                                        }
                                    }
                                }
                            } finally {
                                if (mode == 1) isScrubbing = false
                                if (mode != 0) gestureKind = GestureOverlayKind.NONE
                            }
                        }
                    }
            )
        }

        // 3. Obsidian Cinema Subtitle Overlay (text + PGS/VobSub bitmap embedded subs, fullscreen & PiP!)
        val subtitleBottomPad = when {
            isInPip -> 8.dp
            controlsVisible && !isLocked -> 112.dp
            else -> 28.dp
        }
        if (activeSubId != "off" && externalCues.isEmpty() && embeddedCaptionBitmaps.isNotEmpty()) {
            Column(
                horizontalAlignment = Alignment.CenterHorizontally,
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .fillMaxWidth(0.86f)
                    .padding(bottom = subtitleBottomPad)
            ) {
                embeddedCaptionBitmaps.forEach { bmp ->
                    Image(
                        bitmap = bmp.asImageBitmap(),
                        contentDescription = null,
                        contentScale = ContentScale.Fit,
                        modifier = Modifier.fillMaxWidth()
                    )
                }
            }
        } else if (canMoveExternalSub && playerContainerWidthPx > 0 && playerContainerHeightPx > 0) {
            MovableExternalSubtitleContainer(
                cues = activeStyledCues,
                subSizeSp = subSizeSp,
                showControls = controlsVisible,
                subtitleBottomPad = subtitleBottomPad,
                canMoveExternalSub = canMoveExternalSub,
                widthPx = playerContainerWidthPx,
                heightPx = playerContainerHeightPx,
                savedOffset = Offset(subOffsetXFrac, subOffsetYFrac),
                onSave = ::saveSubtitlePosition,
                onToggleControls = {
                    controlsVisible = !controlsVisible
                    if (controlsVisible) hudAutoHideTrigger++
                },
                onDraggingChange = { subtitleDragActive = it }
            )
        } else if (activeStyledCues.isNotEmpty()) {
            StyledSubtitleOverlay(
                activeStyledCues, subSizeSp, isInPip, controlsVisible && !isLocked, subtitleBottomPad, readOnlySubOffsetModifier
            )
        }

        // 4. Loading / Buffering / Error Overlays
        if (loadingStream || buffering) {
            Column(
                horizontalAlignment = Alignment.CenterHorizontally,
                modifier = Modifier.align(Alignment.Center)
            ) {
                CircularProgressIndicator(color = ObsidianColors.Amber, strokeWidth = 3.dp)
                if (loadingStream) {
                    Spacer(Modifier.height(10.dp))
                    Text(
                        text = providerStreamLabel(currentProvider),
                        color = ObsidianColors.TextPrimary,
                        style = MaterialTheme.typography.labelLarge
                    )
                }
            }
        }

        if (showPlaybackError) {
            Surface(
                shape = RoundedCornerShape(16.dp),
                color = Color(0xE6111319),
                border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.5f)),
                modifier = Modifier
                    .align(Alignment.Center)
                    .padding(24.dp)
            ) {
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    modifier = Modifier.padding(20.dp)
                ) {
                    Text(errorMsg, color = ObsidianColors.Error, textAlign = TextAlign.Center)
                    Spacer(Modifier.height(14.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        Button(
                            onClick = { retryToken++ },
                            modifier = Modifier.focusRequester(retryFocusRequester),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = ObsidianColors.Amber,
                                contentColor = ObsidianColors.OnAmber
                            )
                        ) {
                            Icon(Icons.Rounded.Refresh, null, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("重新加载", fontWeight = FontWeight.Bold)
                        }
                        OutlinedButton(onClick = onExit) {
                            Text("返回", color = ObsidianColors.TextPrimary)
                        }
                    }
                }
            }
        }

        // 5. Gesture Feedback Floating Pill HUD
        if (gestureKind != GestureOverlayKind.NONE && !isInPip) {
            val align = when (gestureKind) {
                GestureOverlayKind.SPEED_2X -> Alignment.TopCenter
                GestureOverlayKind.DOUBLE_TAP_LEFT -> Alignment.CenterStart
                GestureOverlayKind.DOUBLE_TAP_RIGHT -> Alignment.CenterEnd
                else -> Alignment.Center
            }
            Surface(
                shape = RoundedCornerShape(14.dp),
                color = Color(0xD8111319),
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.45f)),
                modifier = Modifier
                    .align(align)
                    .padding(horizontal = 42.dp, vertical = 28.dp)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.padding(horizontal = 16.dp, vertical = 10.dp)
                ) {
                    val icon = when (gestureKind) {
                        GestureOverlayKind.BRIGHTNESS -> Icons.Rounded.Brightness6
                        GestureOverlayKind.VOLUME -> Icons.AutoMirrored.Rounded.VolumeUp
                        GestureOverlayKind.SPEED_2X, GestureOverlayKind.DOUBLE_TAP_RIGHT -> Icons.Rounded.FastForward
                        GestureOverlayKind.DOUBLE_TAP_LEFT -> Icons.Rounded.FastRewind
                        else -> Icons.Rounded.PlayArrow
                    }
                    Icon(icon, null, tint = ObsidianColors.Amber, modifier = Modifier.size(20.dp))
                    Text(gestureText, color = Color.White, fontWeight = FontWeight.Bold, fontSize = 14.sp)
                }
            }
        }

        // 6. Resume / Toast Pill
        if (!isInPip && (resumeBannerText.isNotBlank() || subStatusToast.isNotBlank())) {
            val isResume = resumeBannerText.isNotBlank()
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = Color(0xDC111319),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                modifier = Modifier
                    .align(Alignment.BottomStart)
                    .displayCutoutPadding()
                    .padding(start = 20.dp, bottom = if (controlsVisible && !isLocked) 112.dp else 24.dp)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.padding(horizontal = 14.dp, vertical = 8.dp)
                ) {
                    Text(
                        text = if (isResume) resumeBannerText else subStatusToast,
                        color = ObsidianColors.TextPrimary,
                        style = MaterialTheme.typography.labelLarge
                    )
                    if (isResume) {
                        Spacer(Modifier.width(10.dp))
                        Text(
                            text = "从头播放",
                            color = ObsidianColors.Amber,
                            fontWeight = FontWeight.Bold,
                            style = MaterialTheme.typography.labelLarge,
                            modifier = Modifier.clickable {
                                exoPlayer.seekTo(0L)
                                positionMs = 0L
                                resumeBannerText = ""
                            }
                        )
                    }
                }
            }
        }

        // 7. Auto Next-Episode Countdown Banner
        if (!isInPip && nextEpCountdown >= 0 && currentFileIndex + 1 < files.size) {
            val nextFile = files[currentFileIndex + 1]
            Surface(
                shape = RoundedCornerShape(14.dp),
                color = Color(0xE8111319),
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                modifier = Modifier
                    .align(Alignment.BottomEnd)
                    .displayCutoutPadding()
                    .padding(24.dp)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp),
                    modifier = Modifier.padding(horizontal = 16.dp, vertical = 12.dp)
                ) {
                    Column {
                        Text("${nextEpCountdown} 秒后自动播放下一集", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelLarge)
                        Text(nextFile.displayEpisodeLabel(currentFileIndex + 1), color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                    }
                    Button(
                        onClick = {
                            nextEpCountdown = -1
                            persistProgressNow()
                            currentFileIndex++
                        },
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber)
                    ) {
                        Text("立即播放", fontWeight = FontWeight.Bold)
                    }
                    TextButton(onClick = { nextEpCountdown = -1 }) {
                        Text("取消", color = ObsidianColors.TextSecondary)
                    }
                }
            }
        }

        // 8. Screen Lock Floating Button (Left Edge)
        if (!isInPip && showStatsOverlay) {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = Color(0xDC0E1018),
                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.45f)),
                modifier = Modifier
                    .align(Alignment.TopStart)
                    .displayCutoutPadding()
                    .padding(
                        start = 16.dp,
                        top = if (controlsVisible && !isLocked && activeDrawer == DrawerType.NONE) 66.dp else 14.dp
                    )
                    .width(if (isTablet) 360.dp else 300.dp)
            ) {
                Column(modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(
                            text = "视频参数与实时码率",
                            color = ObsidianColors.AmberBright,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.weight(1f)
                        )
                        Icon(
                            imageVector = Icons.Rounded.Close,
                            contentDescription = "关闭信息面板",
                            tint = ObsidianColors.TextSecondary,
                            modifier = Modifier
                                .size(18.dp)
                                .clickable { showStatsOverlay = false }
                        )
                    }
                    Spacer(Modifier.height(6.dp))
                    Text(
                        text = statsSummary,
                        color = ObsidianColors.TextPrimary,
                        fontSize = 11.sp,
                        lineHeight = 16.sp,
                        fontFamily = FontFamily.Monospace
                    )
                }
            }
        }

        if (!isInPip && !effectiveTvMode) {
            AnimatedVisibility(
                visible = controlsVisible && activeDrawer == DrawerType.NONE,
                enter = fadeIn(),
                exit = fadeOut(),
                modifier = Modifier
                    .align(Alignment.CenterStart)
                    .displayCutoutPadding()
                    .padding(start = 16.dp)
            ) {
                PlayerFocusIconButton(
                    onClick = {
                        isLocked = !isLocked
                        hudAutoHideTrigger++
                    },
                    containerColor = Color(0x88111319)
                ) {
                    Icon(
                        imageVector = if (isLocked) Icons.Rounded.Lock else Icons.Rounded.LockOpen,
                        contentDescription = if (isLocked) "解锁屏幕" else "锁定屏幕",
                        tint = if (isLocked) ObsidianColors.Amber else Color.White
                    )
                }
            }
        }

        // 9. Top & Bottom Obsidian Cinema Control Bars
        if (!isInPip && !isLocked) {
            // Top Bar
            AnimatedVisibility(
                visible = controlsVisible && activeDrawer == DrawerType.NONE,
                enter = fadeIn() + slideInVertically { -it / 2 },
                exit = fadeOut() + slideOutVertically { -it / 2 },
                modifier = Modifier.align(Alignment.TopCenter)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .background(Brush.verticalGradient(listOf(Color(0xCC06070A), Color.Transparent)))
                        .displayCutoutPadding()
                        .padding(horizontal = 14.dp, vertical = 12.dp)
                ) {
                    PlayerFocusIconButton(onClick = {
                        persistProgressNow()
                        onExit()
                    }) {
                        Icon(Icons.AutoMirrored.Rounded.ArrowBack, "返回", tint = Color.White)
                    }
                    Spacer(Modifier.width(4.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = displayTitle,
                            color = Color.White,
                            style = MaterialTheme.typography.titleLarge,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        activeVariant?.techSpec?.takeIf { it.isNotBlank() }?.let { spec ->
                            Text(spec, color = ObsidianColors.AmberBright.copy(alpha = 0.85f), style = MaterialTheme.typography.labelSmall)
                        }
                    }

                    // Live Video Info / Bitrate HUD toggle
                    PlayerFocusIconButton(onClick = {
                        showStatsOverlay = !showStatsOverlay
                        if (showStatsOverlay) {
                            statsSummary = buildExoStatsSummary(
                                exoPlayer = exoPlayer,
                                variant = activeVariant,
                                file = currentFile,
                                provider = currentProvider,
                                durationMs = durationMs,
                                positionMs = positionMs,
                                bufferedMs = bufferedMs
                            )
                        }
                        hudAutoHideTrigger++
                    }) {
                        Icon(
                            Icons.Rounded.Info,
                            "视频信息与码率",
                            tint = if (showStatsOverlay) ObsidianColors.AmberBright else Color.White
                        )
                    }

                    // Aspect ratio cycle
                    PlayerFocusIconButton(onClick = {
                        val all = AspectScaleMode.entries
                        aspectMode = all[(all.indexOf(aspectMode) + 1) % all.size]
                        subStatusToast = "画面比例：${aspectMode.label}"
                        hudAutoHideTrigger++
                    }) {
                        Icon(Icons.Rounded.AspectRatio, "画面比例", tint = Color.White)
                    }

                    // Rotation & PiP toggles (touch/mobile only)
                    if (!effectiveTvMode) {
                        PlayerFocusIconButton(onClick = {
                            onToggleOrientation()
                            hudAutoHideTrigger++
                        }) {
                            Icon(Icons.Rounded.ScreenRotation, "旋转画面", tint = Color.White)
                        }

                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                            PlayerFocusIconButton(onClick = onEnterPip) {
                                Icon(Icons.Rounded.PictureInPictureAlt, "画中画", tint = Color.White)
                            }
                        }
                    }
                }
            }

            // Bottom Controls Bar
            AnimatedVisibility(
                visible = controlsVisible && activeDrawer == DrawerType.NONE,
                enter = fadeIn() + slideInVertically { it / 2 },
                exit = fadeOut() + slideOutVertically { it / 2 },
                modifier = Modifier.align(Alignment.BottomCenter)
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .background(Brush.verticalGradient(listOf(Color.Transparent, Color(0xDC06070A))))
                        .displayCutoutPadding()
                        .padding(horizontal = 16.dp, vertical = 10.dp)
                ) {
                    // Sleek Obsidian Cinema Scrubber Bar (touch + D-Pad left/right seek!)
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Text(
                            text = formatDurationMs(positionMs),
                            color = Color.White,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Medium
                        )
                        CinemaScrubberBar(
                            progress = if (durationMs > 0L) (positionMs.toFloat() / durationMs.toFloat()).coerceIn(0f, 1f) else 0f,
                            buffered = if (durationMs > 0L) (bufferedMs.toFloat() / durationMs.toFloat()).coerceIn(0f, 1f) else 0f,
                            isScrubbing = isScrubbing,
                            gestureKey = currentFid,
                            onScrubChange = change@{ frac ->
                                val duration = exoPlayer.duration.takeIf { it > 0L } ?: return@change
                                isScrubbing = true
                                scrubTargetMs = (frac.toDouble() * duration).toLong().coerceIn(0L, duration)
                                positionMs = scrubTargetMs
                                hudAutoHideTrigger++
                            },
                            onScrubFinish = finish@{ frac ->
                                try {
                                    if (frac == null) return@finish
                                    val duration = exoPlayer.duration.takeIf { it > 0L } ?: return@finish
                                    val target = (frac.toDouble() * duration).toLong().coerceIn(0L, duration)
                                    exoPlayer.seekTo(target)
                                    positionMs = target
                                } finally {
                                    isScrubbing = false
                                    hudAutoHideTrigger++
                                }
                            },
                            onStepSeek = step@{ deltaMs ->
                                val dur = exoPlayer.duration.takeIf { it > 0L } ?: return@step
                                val target = (exoPlayer.currentPosition + deltaMs).coerceIn(0L, dur)
                                exoPlayer.seekTo(target)
                                positionMs = target
                                subStatusToast = (if (deltaMs >= 0) "快进 " else "快退 ") + "${abs(deltaMs) / 1000} 秒 (${formatDurationMs(target)})"
                                hudAutoHideTrigger++
                            },
                            modifier = Modifier.weight(1f)
                        )
                        Text(
                            text = formatDurationMs(durationMs),
                            color = ObsidianColors.TextSecondary,
                            fontSize = 12.sp
                        )
                    }

                    // Bottom Action Buttons Row
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        PlayerFocusIconButton(
                            onClick = {
                                if (exoPlayer.isPlaying) exoPlayer.pause() else exoPlayer.play()
                                hudAutoHideTrigger++
                            },
                            modifier = Modifier.focusRequester(controlsFocusRequester)
                        ) {
                            Icon(
                                imageVector = if (isPlaying) Icons.Rounded.Pause else Icons.Rounded.PlayArrow,
                                contentDescription = if (isPlaying) "暂停" else "播放",
                                tint = Color.White,
                                modifier = Modifier.size(30.dp)
                            )
                        }

                        if (mediaItem?.isTv == true && currentFileIndex + 1 < files.size) {
                            PlayerFocusIconButton(onClick = {
                                persistProgressNow()
                                currentFileIndex++
                            }) {
                                Icon(Icons.Rounded.SkipNext, "下一集", tint = Color.White, modifier = Modifier.size(26.dp))
                            }
                        }

                        Spacer(Modifier.weight(1f))

                        val hasOrigOption = streamInfo?.all?.any {
                            it.resolution.equals("original", true) || it.resolution.equals("raw", true)
                        } == true
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                            if (mediaItem?.isTv == true && files.size > 1) {
                                PlayerControlPill(
                                    label = "选集",
                                    icon = Icons.AutoMirrored.Rounded.List,
                                    modifier = Modifier.focusRequester(episodesPillFocusRequester),
                                    onClick = {
                                        lastOpenedDrawer = DrawerType.EPISODES
                                        activeDrawer = DrawerType.EPISODES
                                    }
                                )
                            }
                            PlayerControlPill(
                                label = "${playbackSpeed}×",
                                icon = Icons.Rounded.Speed,
                                highlight = playbackSpeed != 1.0f,
                                modifier = Modifier.focusRequester(speedPillFocusRequester),
                                onClick = {
                                    lastOpenedDrawer = DrawerType.SPEED
                                    activeDrawer = DrawerType.SPEED
                                }
                            )
                            if (embeddedAudioTracks.isNotEmpty() || hasOrigOption) {
                                PlayerControlPill(
                                    label = "音轨",
                                    icon = Icons.Rounded.Audiotrack,
                                    highlight = embeddedAudioTracks.size > 1 || stereoDownmix,
                                    modifier = Modifier.focusRequester(audioPillFocusRequester),
                                    onClick = {
                                        lastOpenedDrawer = DrawerType.AUDIO
                                        activeDrawer = DrawerType.AUDIO
                                    }
                                )
                            }
                            PlayerControlPill(
                                label = "字幕",
                                icon = Icons.Rounded.Subtitles,
                                highlight = activeSubId != "off" && (externalCues.isNotEmpty() || activeSubId.startsWith("emb_")),
                                modifier = Modifier.focusRequester(subtitlePillFocusRequester),
                                onClick = {
                                    lastOpenedDrawer = DrawerType.SUBTITLE
                                    activeDrawer = DrawerType.SUBTITLE
                                }
                            )
                            PlayerControlPill(
                                label = activeVariant?.shortBadge ?: "画质",
                                icon = Icons.Rounded.Hd,
                                highlight = activeVariant?.resolution.equals("4k", true),
                                modifier = Modifier.focusRequester(qualityPillFocusRequester),
                                onClick = {
                                    lastOpenedDrawer = DrawerType.QUALITY
                                    activeDrawer = DrawerType.QUALITY
                                }
                            )
                            PlayerControlPill(
                                label = "设置",
                                icon = Icons.Rounded.Tune,
                                highlight = showStatsOverlay || dimOverlayAlpha > 0.01f || stereoDownmix,
                                modifier = Modifier.focusRequester(settingsPillFocusRequester),
                                onClick = {
                                    lastOpenedDrawer = DrawerType.SETTINGS
                                    activeDrawer = DrawerType.SETTINGS
                                }
                            )
                        }
                    }
                }
            }
        }

        // 10. Right Slide-In Obsidian Drawers (Adaptive width for Phone vs Tablet + D-Pad focus trapped!)
        AnimatedVisibility(
            visible = !isInPip && activeDrawer != DrawerType.NONE,
            enter = fadeIn() + slideInHorizontally { it },
            exit = fadeOut() + slideOutHorizontally { it },
            modifier = Modifier.align(Alignment.CenterEnd)
        ) {
            val episodeGridState = rememberLazyGridState()
            LaunchedEffect(activeDrawer, currentFileIndex) {
                if (activeDrawer != DrawerType.NONE) {
                    if (activeDrawer == DrawerType.EPISODES && files.isNotEmpty()) {
                        episodeGridState.scrollToItem(currentFileIndex.coerceAtLeast(0))
                    }
                    repeat(5) { attempt ->
                        delay(if (attempt == 0) 60L else 90L)
                        if (runCatching { drawerOptionFocusRequester.requestFocus() }.isSuccess) {
                            return@LaunchedEffect
                        }
                    }
                    runCatching { drawerFocusRequester.requestFocus() }
                }
            }
            val drawerWidth = if (isTablet) 380.dp else 310.dp
            Surface(
                color = Color(0xF0111319),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                modifier = Modifier
                    .fillMaxHeight()
                    .width(drawerWidth)
                    .displayCutoutPadding()
                    .focusGroup()
                    .focusProperties {
                        left = FocusRequester.Cancel
                        right = FocusRequester.Cancel
                    }
            ) {
                Column(modifier = Modifier.fillMaxSize().padding(16.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        val title = when (activeDrawer) {
                            DrawerType.QUALITY -> "清晰度切换"
                            DrawerType.SUBTITLE -> "字幕设置"
                            DrawerType.AUDIO -> "音轨选择"
                            DrawerType.SPEED -> "播放倍速"
                            DrawerType.SETTINGS -> "播放与画面设置"
                            DrawerType.EPISODES -> "选集 (${files.size})"
                            DrawerType.NONE -> ""
                        }
                        Text(title, color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f))
                        PlayerFocusIconButton(
                            onClick = { activeDrawer = DrawerType.NONE },
                            modifier = Modifier.focusRequester(drawerFocusRequester)
                        ) {
                            Icon(Icons.Rounded.Close, "关闭", tint = ObsidianColors.TextSecondary)
                        }
                    }
                    Spacer(Modifier.height(10.dp))

                    when (activeDrawer) {
                        DrawerType.QUALITY -> {
                            val variants = streamInfo?.all.orEmpty()
                            val targetIdx = variants.indexOfFirst { it.resolution == activeVariant?.resolution }.let { if (it >= 0) it else 0 }
                            LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                items(variants.size, key = { "${variants[it].resolution}_${variants[it].url.hashCode()}" }) { idx ->
                                    val v = variants[idx]
                                    val selected = v.resolution == activeVariant?.resolution
                                    DrawerOptionTile(
                                        title = v.label,
                                        subtitle = v.techSpec.ifBlank { if (v.resolution == "original") "原始源文件直连流" else "" },
                                        selected = selected,
                                        modifier = if (idx == targetIdx) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                                        onClick = { switchResolution(v) }
                                    )
                                }
                            }
                        }

                        DrawerType.SPEED -> {
                            val speeds = listOf(0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 3.0f)
                            val targetIdx = speeds.indexOf(playbackSpeed).let { if (it >= 0) it else 2 }
                            LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                items(speeds.size) { idx ->
                                    val sp = speeds[idx]
                                    DrawerOptionTile(
                                        title = "${sp}×",
                                        subtitle = if (sp == 1.0f) "正常速度" else "",
                                        selected = playbackSpeed == sp,
                                        modifier = if (idx == targetIdx) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                                        onClick = {
                                            playbackSpeed = sp
                                            exoPlayer.playbackParameters = PlaybackParameters(sp)
                                            store.updatePrefs { it.copy(defaultSpeed = sp) }
                                            activeDrawer = DrawerType.NONE
                                        }
                                    )
                                }
                            }
                        }

                        DrawerType.AUDIO -> {
                            val origVariant = streamInfo?.all?.firstOrNull {
                                it.resolution.equals("original", true) || it.resolution.equals("raw", true)
                            }
                            val isTranscode = activeVariant != null &&
                                !activeVariant!!.resolution.equals("original", true) &&
                                !activeVariant!!.resolution.equals("raw", true)
                            val targetIdx = embeddedAudioTracks.indexOfFirst { it.id == activeAudioId }.let { if (it >= 0) it else 0 }
                            LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                if (isTranscode && origVariant != null && embeddedAudioTracks.size <= 1) {
                                    item {
                                        DrawerOptionTile(
                                            title = "切换「原画直链」获取全部原片音轨",
                                            subtitle = "云端转码仅保留单一默认立体声音轨",
                                            selected = false,
                                            modifier = if (embeddedAudioTracks.isEmpty()) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                                            onClick = { switchResolution(origVariant) }
                                        )
                                    }
                                }
                                items(embeddedAudioTracks.size, key = { embeddedAudioTracks[it].id }) { idx ->
                                    val tr = embeddedAudioTracks[idx]
                                    DrawerOptionTile(
                                        title = tr.label,
                                        subtitle = if (tr.supported) "" else "可尝试开启多声道转立体声或切云端转码",
                                        selected = tr.id == activeAudioId,
                                        modifier = if (idx == targetIdx) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                                        onClick = { selectAudioTrack(tr) }
                                    )
                                }
                                item {
                                    val stInt = remember { MutableInteractionSource() }
                                    val stFocused by stInt.collectIsFocusedAsState()
                                    Surface(
                                        onClick = {
                                            val next = !stereoDownmix
                                            stereoDownmix = next
                                            downmixProcessor.enabled = next
                                            store.updatePrefs { it.copy(stereoDownmix = next) }
                                            val posNow = exoPlayer.currentPosition.coerceAtLeast(0L)
                                            exoPlayer.prepare()
                                            if (posNow > 1000L) exoPlayer.seekTo(posNow)
                                            subStatusToast = if (next) "已开启 2.0 立体声下混" else "已关闭强制立体声下混"
                                        },
                                        interactionSource = stInt,
                                        shape = RoundedCornerShape(10.dp),
                                        color = if (stFocused) ObsidianColors.Amber.copy(alpha = 0.25f) else ObsidianColors.Card,
                                        border = BorderStroke(if (stFocused) 2.dp else 1.dp, if (stFocused) ObsidianColors.AmberBright else ObsidianColors.BorderSubtle),
                                        modifier = Modifier.fillMaxWidth().focusable(interactionSource = stInt)
                                    ) {
                                        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(12.dp)) {
                                            Column(modifier = Modifier.weight(1f)) {
                                                Text("多声道强制转立体声", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                                                Text("修复 TV/盒子/蓝牙播放 5.1/DTS 原画无声", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                                            }
                                            Switch(
                                                checked = stereoDownmix,
                                                onCheckedChange = null,
                                                colors = SwitchDefaults.colors(checkedThumbColor = ObsidianColors.OnAmber, checkedTrackColor = ObsidianColors.Amber)
                                            )
                                        }
                                    }
                                }
                            }
                        }
                        DrawerType.SUBTITLE -> {
                            val origVariant = streamInfo?.all?.firstOrNull {
                                it.resolution.equals("original", true) || it.resolution.equals("raw", true)
                            }
                            val isTranscodeWithoutSubs = activeVariant != null &&
                                !activeVariant!!.resolution.equals("original", true) &&
                                !activeVariant!!.resolution.equals("raw", true) &&
                                embeddedSubTracks.isEmpty()
                            val isTvItem = mediaItem?.isTv == true
                            val orderedCloudSubs = MediaParser.sortSubtitlesForFile(mediaItem?.subtitles.orEmpty(), currentFile, isTvItem)
                            val focusTargetIsOff = activeSubId == "off" || (orderedCloudSubs.isEmpty() && localSubTracks.isEmpty() && onlineSubs.isEmpty() && embeddedSubTracks.isEmpty())
                            PlayerSubtitleDrawerContent(
                                origVariant = origVariant,
                                isTranscodeWithoutSubs = isTranscodeWithoutSubs,
                                isTvItem = isTvItem,
                                currentFile = currentFile,
                                orderedCloudSubs = orderedCloudSubs,
                                focusTargetIsOff = focusTargetIsOff,
                                activeSubId = activeSubId,
                                localSubTracks = localSubTracks,
                                onlineSubs = onlineSubs,
                                onlineSubSearching = onlineSubSearching,
                                embeddedSubTracks = embeddedSubTracks,
                                detectedHardsub = detectedHardsub,
                                effectiveTvMode = effectiveTvMode,
                                externalCues = externalCues,
                                subSizeSp = subSizeSp,
                                subOffsetMs = subOffsetMs,
                                subOffsetXFrac = subOffsetXFrac,
                                subOffsetYFrac = subOffsetYFrac,
                                drawerOptionFocusRequester = drawerOptionFocusRequester,
                                onSwitchToOriginal = {
                                    activeSubId = "auto"
                                    if (origVariant != null) switchResolution(origVariant)
                                },
                                onDisable = {
                                    disableSubtitles()
                                    activeDrawer = DrawerType.NONE
                                },
                                onSelectCloud = { sub ->
                                    selectCloudSubtitle(sub)
                                    activeDrawer = DrawerType.NONE
                                },
                                onSelectEmbedded = { emb ->
                                    selectEmbeddedSubtitle(emb)
                                    activeDrawer = DrawerType.NONE
                                },
                                onSelectLocal = { name, cues ->
                                    userManualSubOverride = true
                                    externalSubIsAutoOnline = false
                                    hardsubPrefs.edit().putString("hs_$currentFid", "").apply()
                                    externalCues = cues
                                    embeddedCaptionText = ""
                                    embeddedCaptionCues = emptyList()
                                    embeddedCaptionBitmaps = emptyList()
                                    preferredEmbeddedSubLabel = ""
                                    activeSubId = "local:$name"
                                    subtitleRevision++
                                    exoPlayer.trackSelectionParameters = exoPlayer.trackSelectionParameters
                                        .buildUpon()
                                        .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                                        .build()
                                    activeDrawer = DrawerType.NONE
                                },
                                onSelectOnline = { oSub ->
                                    selectOnlineSubtitle(oSub)
                                    activeDrawer = DrawerType.NONE
                                },
                                onSetSubSize = { sp ->
                                    subSizeSp = sp
                                    store.updatePrefs { it.copy(subtitleSizeSp = sp) }
                                },
                                onSetSubOffsetMs = { subOffsetMs = it },
                                saveSubtitlePosition = { x, y -> saveSubtitlePosition(x, y) },
                                onSearchOnline = { ensureOnlineSubtitleFallback(autoAttach = false, forceRefresh = true) },
                                onLaunchLocalPicker = {
                                    runCatching { localSubLauncher.launch(arrayOf("*/*")) }
                                        .onFailure { subStatusToast = "当前电视设备无系统文件选择器，请直接使用网盘同目录字幕或在线字幕" }
                                }
                            )
                        }

                        DrawerType.SETTINGS -> {
                            PlayerSettingsDrawerContent(
                                activity = activity,
                                effectiveTvMode = effectiveTvMode,
                                screenBrightness = screenBrightness,
                                onScreenBrightnessChange = { v ->
                                    screenBrightness = v
                                    val lp = activity.window.attributes
                                    lp.screenBrightness = v
                                    activity.window.attributes = lp
                                },
                                dimOverlayAlpha = dimOverlayAlpha,
                                onDimOverlayAlphaChange = { dimOverlayAlpha = it },
                                aspectMode = aspectMode,
                                onAspectModeChange = { m ->
                                    aspectMode = m
                                    subStatusToast = "画面比例：${m.label}"
                                },
                                showStatsOverlay = showStatsOverlay,
                                onToggleStatsOverlay = {
                                    val checked = !showStatsOverlay
                                    showStatsOverlay = checked
                                    if (checked) {
                                        statsSummary = buildExoStatsSummary(
                                            exoPlayer = exoPlayer,
                                            variant = activeVariant,
                                            file = currentFile,
                                            provider = currentProvider,
                                            durationMs = durationMs,
                                            positionMs = positionMs,
                                            bufferedMs = bufferedMs
                                        )
                                    }
                                },
                                autoPlayNext = autoPlayNext,
                                onAutoPlayNextChange = { checked ->
                                    autoPlayNext = checked
                                    store.updatePrefs { it.copy(autoPlayNext = checked) }
                                },
                                stereoDownmix = stereoDownmix,
                                onStereoDownmixChange = {
                                    val next = !stereoDownmix
                                    stereoDownmix = next
                                    downmixProcessor.enabled = next
                                    store.updatePrefs { it.copy(stereoDownmix = next) }
                                    val posNow = exoPlayer.currentPosition.coerceAtLeast(0L)
                                    exoPlayer.prepare()
                                    if (posNow > 1000L) exoPlayer.seekTo(posNow)
                                    subStatusToast = if (next) "已开启 2.0 立体声下混" else "已恢复原始声道输出"
                                },
                                audioPassthrough = audioPassthrough,
                                onAudioPassthroughChange = {
                                    val next = !audioPassthrough
                                    audioPassthrough = next
                                    store.updatePrefs { it.copy(audioPassthrough = next) }
                                    subStatusToast = "已保存 HDMI 源码透传设置，下次进入播放生效"
                                },
                                drawerOptionFocusRequester = drawerOptionFocusRequester
                            )
                        }

                        DrawerType.EPISODES -> {
                            PlayerEpisodesDrawerContent(
                                files = files,
                                currentFileIndex = currentFileIndex,
                                isTablet = isTablet,
                                gridState = episodeGridState,
                                drawerOptionFocusRequester = drawerOptionFocusRequester,
                                onSelectEpisode = { idx ->
                                    if (idx != currentFileIndex) {
                                        persistProgressNow()
                                        currentFileIndex = idx
                                    }
                                    activeDrawer = DrawerType.NONE
                                }
                            )
                        }
                        DrawerType.NONE -> Unit
                    }
                }
            }
        }
    }
}

private fun extractAndroidSpans(sp: Spanned): List<SubtitleSpan> {
    val raw = sp.toString()
    if (raw.isEmpty()) return emptyList()
    val boundaries = sortedSetOf(0, raw.length)
    val allSpans = sp.getSpans(0, raw.length, Any::class.java)
    for (s in allSpans) {
        if (s is ForegroundColorSpan || s is StyleSpan || s is RelativeSizeSpan) {
            boundaries.add(sp.getSpanStart(s).coerceIn(0, raw.length))
            boundaries.add(sp.getSpanEnd(s).coerceIn(0, raw.length))
        }
    }
    val pts = boundaries.toList()
    val result = ArrayList<SubtitleSpan>(pts.size)
    for (i in 0 until pts.size - 1) {
        val st = pts[i]
        val en = pts[i + 1]
        if (en <= st) continue
        val seg = raw.substring(st, en)
        var colorArgb: Int? = null
        var bold = false
        var italic = false
        var scale = 1f
        for (fg in sp.getSpans(st, en, ForegroundColorSpan::class.java)) {
            if (sp.getSpanStart(fg) <= st && sp.getSpanEnd(fg) >= en) {
                colorArgb = fg.foregroundColor
            }
        }
        for (sty in sp.getSpans(st, en, StyleSpan::class.java)) {
            if (sp.getSpanStart(sty) <= st && sp.getSpanEnd(sty) >= en) {
                if (sty.style == Typeface.BOLD || sty.style == Typeface.BOLD_ITALIC) bold = true
                if (sty.style == Typeface.ITALIC || sty.style == Typeface.BOLD_ITALIC) italic = true
            }
        }
        for (rel in sp.getSpans(st, en, RelativeSizeSpan::class.java)) {
            if (sp.getSpanStart(rel) <= st && sp.getSpanEnd(rel) >= en) {
                scale = rel.sizeChange.coerceIn(0.65f, 1.55f)
            }
        }
        result.add(SubtitleSpan(seg, colorArgb, bold, italic, scale))
    }
    return result
}

@Composable
private fun BoxScope.MovableExternalSubtitleContainer(
    cues: List<SubtitleCue>,
    subSizeSp: Float,
    showControls: Boolean,
    subtitleBottomPad: Dp,
    canMoveExternalSub: Boolean,
    widthPx: Int,
    heightPx: Int,
    savedOffset: Offset,
    onSave: (Float, Float) -> Unit,
    onToggleControls: () -> Unit,
    onDraggingChange: (Boolean) -> Unit
) {
    val context = LocalContext.current
    val latestCues by rememberUpdatedState(cues)
    val latestSave by rememberUpdatedState(onSave)
    val latestOffset by rememberUpdatedState(savedOffset)
    val latestToggleControls by rememberUpdatedState(onToggleControls)
    val latestDraggingChange by rememberUpdatedState(onDraggingChange)
    // Keep the touched block mounted even if playback crosses a cue boundary.
    var dragCues by remember(widthPx, heightPx) { mutableStateOf<List<SubtitleCue>?>(null) }
    var dragOffset by remember(widthPx, heightPx) { mutableStateOf(Offset.Zero) }
    val visibleCues = dragCues ?: cues
    if (visibleCues.isEmpty()) return
    DisposableEffect(Unit) { onDispose { latestDraggingChange(false) } }

    // Apply input only inside each subtitle block, excluding the surrounding player padding.
    val cueModifier = Modifier
        .offset {
            val (offsetXFrac, offsetYFrac) = if (dragCues != null) dragOffset else savedOffset
            IntOffset((offsetXFrac * widthPx).roundToInt(), (offsetYFrac * heightPx).roundToInt())
        }
        .pointerInput(canMoveExternalSub, widthPx, heightPx) {
            detectTapGestures(onDoubleTap = { latestSave(0f, 0f); Toast.makeText(context, "已重置字幕位置", Toast.LENGTH_SHORT).show() }, onTap = { latestToggleControls() })
        }
        .pointerInput(canMoveExternalSub, widthPx, heightPx) {
            detectDragGestures(
                onDragStart = {
                    dragOffset = latestOffset
                    dragCues = latestCues
                    latestDraggingChange(true)
                },
                onDragCancel = {
                    dragCues = null
                    latestDraggingChange(false)
                },
                onDragEnd = {
                    latestSave(dragOffset.x, dragOffset.y)
                    dragCues = null
                    latestDraggingChange(false)
                }
            ) { change, delta ->
                change.consume()
                dragOffset = Offset(
                    (dragOffset.x + delta.x / widthPx).coerceIn(-0.40f, 0.40f),
                    (dragOffset.y + delta.y / heightPx).coerceIn(-0.68f, 0.08f)
                )
            }
        }
        .then(
            if (dragCues != null) Modifier.border(1.dp, ObsidianColors.Amber.copy(alpha = 0.65f), RoundedCornerShape(6.dp))
            else Modifier
        )

    StyledSubtitleOverlay(visibleCues, subSizeSp, false, showControls, subtitleBottomPad, cueModifier)
    if (dragCues != null) {
        Text(
            "松手保存字幕位置",
            color = ObsidianColors.AmberBright,
            style = MaterialTheme.typography.labelSmall,
            modifier = Modifier
                .align(Alignment.TopCenter)
                .padding(top = if (showControls) 68.dp else 16.dp)
                .background(Color.Black.copy(alpha = 0.72f), RoundedCornerShape(12.dp))
                .padding(horizontal = 10.dp, vertical = 4.dp)
        )
    }
}

@Composable
private fun BoxScope.StyledSubtitleOverlay(
    activeStyledCues: List<SubtitleCue>,
    subSizeSp: Float,
    isInPip: Boolean,
    showControls: Boolean,
    subtitleBottomPad: Dp,
    cueModifier: Modifier = Modifier
) {
    val topCues = activeStyledCues.filter { it.alignment >= 7 }
    val midCues = activeStyledCues.filter { it.alignment in 4..6 }
    val botCues = activeStyledCues.filter { it.alignment <= 3 }
    val captionFontSize = if (isInPip) 11.sp else subSizeSp.sp
    val captionLineHeight = if (isInPip) 14.sp else (subSizeSp * 1.32f).sp
    val strokePx = with(LocalDensity.current) { (if (isInPip) 2.2.dp else 3.2.dp).toPx() }
    if (topCues.isNotEmpty()) {
        StyledSubtitleOverlayBlock(
            cues = topCues,
            fontSize = captionFontSize,
            lineHeight = captionLineHeight,
            strokePx = strokePx,
            modifier = Modifier
                .align(Alignment.TopCenter)
                .padding(horizontal = if (isInPip) 10.dp else 36.dp)
                .padding(top = if (isInPip) 8.dp else if (showControls) 68.dp else 22.dp)
        )
    }
    if (midCues.isNotEmpty()) {
        StyledSubtitleOverlayBlock(
            cues = midCues,
            fontSize = captionFontSize,
            lineHeight = captionLineHeight,
            strokePx = strokePx,
            modifier = Modifier
                .align(Alignment.Center)
                .padding(horizontal = if (isInPip) 10.dp else 36.dp)
                .then(cueModifier)
        )
    }
    if (botCues.isNotEmpty()) {
        StyledSubtitleOverlayBlock(
            cues = botCues,
            fontSize = captionFontSize,
            lineHeight = captionLineHeight,
            strokePx = strokePx,
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .padding(horizontal = if (isInPip) 10.dp else 36.dp)
                .padding(bottom = subtitleBottomPad)
                .then(cueModifier)
        )
    }
}

@Composable
private fun StyledSubtitleOverlayBlock(
    cues: List<SubtitleCue>,
    fontSize: androidx.compose.ui.unit.TextUnit,
    lineHeight: androidx.compose.ui.unit.TextUnit,
    strokePx: Float,
    modifier: Modifier = Modifier
) {
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(4.dp),
        modifier = modifier
    ) {
        cues.forEach { cue ->
            val outlineAnnotated: AnnotatedString
            val fillAnnotated: AnnotatedString
            if (cue.spans.isEmpty()) {
                outlineAnnotated = AnnotatedString(cue.text)
                fillAnnotated = AnnotatedString(cue.text)
            } else {
                outlineAnnotated = buildAnnotatedString {
                    cue.spans.forEach { sp ->
                        withStyle(
                            SpanStyle(
                                color = Color.Black.copy(alpha = 0.92f),
                                fontWeight = if (sp.bold) FontWeight.Bold else FontWeight.SemiBold,
                                fontStyle = if (sp.italic) FontStyle.Italic else FontStyle.Normal,
                                fontSize = fontSize * sp.fontSizeScale
                            )
                        ) { append(sp.text) }
                    }
                }
                fillAnnotated = buildAnnotatedString {
                    cue.spans.forEach { sp ->
                        withStyle(
                            SpanStyle(
                                color = sp.colorArgb?.let { Color(it) } ?: Color.White,
                                fontWeight = if (sp.bold) FontWeight.Bold else FontWeight.SemiBold,
                                fontStyle = if (sp.italic) FontStyle.Italic else FontStyle.Normal,
                                fontSize = fontSize * sp.fontSizeScale
                            )
                        ) { append(sp.text) }
                    }
                }
            }
            Box(contentAlignment = Alignment.Center) {
                Text(
                    text = outlineAnnotated,
                    color = Color.Black.copy(alpha = 0.92f),
                    fontSize = fontSize,
                    lineHeight = lineHeight,
                    fontWeight = FontWeight.SemiBold,
                    textAlign = TextAlign.Center,
                    style = TextStyle(
                        drawStyle = Stroke(miter = 6f, width = strokePx, join = StrokeJoin.Round),
                        shadow = Shadow(color = Color.Black.copy(alpha = 0.78f), offset = Offset(0f, 3f), blurRadius = 6f)
                    )
                )
                Text(
                    text = fillAnnotated,
                    color = Color.White,
                    fontSize = fontSize,
                    lineHeight = lineHeight,
                    fontWeight = FontWeight.SemiBold,
                    textAlign = TextAlign.Center
                )
            }
        }
    }
}

@Composable
private fun PlayerFocusIconButton(
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    containerColor: Color = Color.Transparent,
    content: @Composable () -> Unit
) {
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()
    Surface(
        onClick = onClick,
        interactionSource = interaction,
        shape = CircleShape,
        color = when {
            focused -> ObsidianColors.Amber.copy(alpha = 0.34f)
            containerColor != Color.Transparent -> containerColor
            else -> Color.Transparent
        },
        border = if (focused) BorderStroke(2.dp, ObsidianColors.AmberBright) else null,
        modifier = modifier
            .size(44.dp)
            .scale(if (focused) 1.08f else 1f)
            .focusable(interactionSource = interaction)
    ) {
        Box(contentAlignment = Alignment.Center) {
            content()
        }
    }
}

@Composable
private fun CinemaScrubberBar(
    progress: Float,
    buffered: Float,
    isScrubbing: Boolean,
    onScrubChange: (Float) -> Unit,
    gestureKey: String,
    onScrubFinish: (Float?) -> Unit,
    onStepSeek: (Long) -> Unit,
    modifier: Modifier = Modifier
) {
    var dragFraction by remember { mutableFloatStateOf(progress) }
    val shownProgress = if (isScrubbing) dragFraction else progress
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()

    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .height(34.dp)
            .clip(RoundedCornerShape(8.dp))
            .then(
                if (focused) Modifier.background(ObsidianColors.Amber.copy(alpha = 0.14f))
                else Modifier
            )
            .focusable(interactionSource = interaction)
            .onKeyEvent { ke ->
                if (ke.nativeKeyEvent.action != KeyEvent.ACTION_DOWN) return@onKeyEvent false
                when (ke.nativeKeyEvent.keyCode) {
                    KeyEvent.KEYCODE_DPAD_LEFT -> { onStepSeek(-10_000L); true }
                    KeyEvent.KEYCODE_DPAD_RIGHT -> { onStepSeek(10_000L); true }
                    else -> false
                }
            }
            .pointerInput(gestureKey) {
                awaitEachGesture {
                    val down = awaitFirstDown()
                    val width = size.width.toFloat().coerceAtLeast(1f)
                    var commit = false
                    try {
                        down.consume()
                        dragFraction = (down.position.x / width).coerceIn(0f, 1f)
                        onScrubChange(dragFraction)
                        while (true) {
                            val change = awaitPointerEvent().changes.firstOrNull { it.id == down.id } ?: break
                            if (change.isConsumed) break
                            dragFraction = (change.position.x / width).coerceIn(0f, 1f)
                            change.consume()
                            if (!change.pressed) {
                                commit = true
                                break
                            }
                            onScrubChange(dragFraction)
                        }
                    } finally {
                        onScrubFinish(if (commit) dragFraction else null)
                    }
                }
            }
    ) {
        Canvas(
            modifier = Modifier
                .fillMaxWidth()
                .height(20.dp)
        ) {
            val trackH = if (isScrubbing) 5.dp.toPx() else 3.5.dp.toPx()
            val cy = size.height / 2f
            val corner = CornerRadius(trackH / 2f, trackH / 2f)

            // Base translucent track
            drawRoundRect(
                color = Color.White.copy(alpha = 0.22f),
                topLeft = Offset(0f, cy - trackH / 2f),
                size = Size(size.width, trackH),
                cornerRadius = corner
            )
            // Buffered progress track
            val bufW = size.width * buffered.coerceIn(0f, 1f)
            if (bufW > 0f) {
                drawRoundRect(
                    color = Color.White.copy(alpha = 0.42f),
                    topLeft = Offset(0f, cy - trackH / 2f),
                    size = Size(bufW, trackH),
                    cornerRadius = corner
                )
            }
            // Active amber played track
            val playW = size.width * shownProgress.coerceIn(0f, 1f)
            if (playW > 0f) {
                drawRoundRect(
                    color = ObsidianColors.Amber,
                    topLeft = Offset(0f, cy - trackH / 2f),
                    size = Size(playW, trackH),
                    cornerRadius = corner
                )
            }
            // Glowing circular thumb
            val thumbX = playW.coerceIn(0f, size.width)
            val glowRadius = if (isScrubbing) 12.dp.toPx() else 8.dp.toPx()
            val thumbRadius = if (isScrubbing) 7.dp.toPx() else 5.5.dp.toPx()
            drawCircle(
                color = ObsidianColors.Amber.copy(alpha = if (isScrubbing) 0.35f else 0.22f),
                radius = glowRadius,
                center = Offset(thumbX, cy)
            )
            drawCircle(
                color = Color.White,
                radius = thumbRadius,
                center = Offset(thumbX, cy)
            )
            drawCircle(
                color = ObsidianColors.Amber,
                radius = thumbRadius * 0.65f,
                center = Offset(thumbX, cy)
            )
        }
    }
}

@Composable
private fun PlayerControlPill(
    label: String,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    highlight: Boolean = false,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()
    Surface(
        onClick = onClick,
        interactionSource = interaction,
        shape = RoundedCornerShape(8.dp),
        color = when {
            focused -> ObsidianColors.Amber.copy(alpha = 0.34f)
            highlight -> ObsidianColors.AmberDim
            else -> Color(0x78141720)
        },
        border = BorderStroke(
            if (focused) 2.dp else 1.dp,
            when {
                focused -> ObsidianColors.AmberBright
                highlight -> ObsidianColors.Amber.copy(alpha = 0.65f)
                else -> Color.White.copy(alpha = 0.16f)
            }
        ),
        modifier = modifier.focusable(interactionSource = interaction)
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp)
        ) {
            Icon(
                imageVector = icon,
                contentDescription = label,
                tint = if (highlight || focused) ObsidianColors.AmberBright else Color.White,
                modifier = Modifier.size(16.dp)
            )
            Spacer(Modifier.width(4.dp))
            Text(
                text = label,
                color = if (highlight || focused) ObsidianColors.AmberBright else Color.White,
                fontSize = 12.sp,
                fontWeight = FontWeight.SemiBold,
                maxLines = 1
            )
        }
    }
}

@Composable
private fun DrawerOptionTile(
    title: String,
    subtitle: String,
    selected: Boolean,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()
    Surface(
        onClick = onClick,
        interactionSource = interaction,
        shape = RoundedCornerShape(10.dp),
        color = when {
            focused -> ObsidianColors.Amber.copy(alpha = 0.28f)
            selected -> ObsidianColors.AmberDim
            else -> ObsidianColors.Card
        },
        border = BorderStroke(
            if (focused) 2.dp else 1.dp,
            when {
                focused -> ObsidianColors.AmberBright
                selected -> ObsidianColors.Amber
                else -> ObsidianColors.BorderSubtle
            }
        ),
        modifier = modifier.fillMaxWidth().focusable(interactionSource = interaction)
    ) {
        Column(modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp)) {
            Text(
                text = title,
                color = if (selected || focused) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                style = MaterialTheme.typography.titleMedium,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis
            )
            if (subtitle.isNotBlank()) {
                Spacer(Modifier.height(2.dp))
                Text(subtitle, color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
            }
        }
    }
}

@Composable
private fun SmallOffsetChip(label: String, onClick: () -> Unit) {
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()
    Surface(
        onClick = onClick,
        interactionSource = interaction,
        shape = RoundedCornerShape(6.dp),
        color = if (focused) ObsidianColors.AmberDim else ObsidianColors.SurfaceElevated,
        border = if (focused) BorderStroke(1.5.dp, ObsidianColors.AmberBright) else null,
        modifier = Modifier.focusable(interactionSource = interaction)
    ) {
        Text(
            text = label,
            color = if (focused) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
            fontSize = 11.sp,
            fontWeight = FontWeight.Medium,
            modifier = Modifier.padding(horizontal = 7.dp, vertical = 4.dp)
        )
    }
}

private fun pickBestSubtitleForFile(subs: List<SubtitleTrack>, file: MediaFile?): SubtitleTrack? =
    MediaParser.pickBestSubtitleForFile(subs, file, file?.episode != null)

private fun providerKindOf(provider: String?): String = when {
    provider.equals("115", ignoreCase = true) -> "115"
    provider.equals("baidu", ignoreCase = true) -> "baidu"
    else -> "quark"
}

private fun providerDisplayName(provider: String?): String = when (providerKindOf(provider)) {
    "115" -> "115网盘"
    "baidu" -> "百度网盘"
    else -> "夸克网盘"
}

private fun providerStreamLabel(provider: String?): String = when (providerKindOf(provider)) {
    "115" -> "正在连接 115 高清流…"
    "baidu" -> "正在连接百度网盘高清流…"
    else -> "正在连接夸克高清流…"
}

@OptIn(UnstableApi::class)
private fun buildExoStatsSummary(
    exoPlayer: ExoPlayer,
    variant: VideoVariant?,
    file: MediaFile?,
    provider: String,
    durationMs: Long,
    positionMs: Long,
    bufferedMs: Long
): String {
    val vf = exoPlayer.videoFormat
    val af = exoPlayer.audioFormat
    val vs = exoPlayer.videoSize
    val w = if (vs.width > 0) vs.width else (vf?.width?.takeIf { it > 0 } ?: variant?.width ?: 0)
    val h = if (vs.height > 0) vs.height else (vf?.height?.takeIf { it > 0 } ?: variant?.height ?: 0)
    val fps = vf?.frameRate?.takeIf { it > 0f }
    val fpsStr = if (fps != null) String.format("%.2f fps", fps) else "—"

    val mime = vf?.sampleMimeType.orEmpty()
    val vCodecName = when {
        mime.contains("dolby-vision", true) -> "Dolby Vision"
        mime.contains("hevc", true) -> "H.265 / HEVC"
        mime.contains("avc", true) -> "H.264 / AVC"
        mime.contains("av01", true) -> "AV1"
        mime.contains("vp9", true) -> "VP9"
        mime.isNotBlank() -> mime.substringAfter('/').uppercase()
        else -> variant?.codec?.uppercase().orEmpty().ifBlank { "读取中…" }
    }
    val vProfile = vf?.codecs?.takeIf { it.isNotBlank() }?.let { " ($it)" }.orEmpty()

    val transfer = vf?.colorInfo?.colorTransfer ?: Format.NO_VALUE
    val hdrTag = when {
        mime.contains("dolby-vision", true) -> "Dolby Vision"
        transfer == C.COLOR_TRANSFER_ST2084 -> "HDR10 / PQ"
        transfer == C.COLOR_TRANSFER_HLG -> "HDR HLG"
        else -> "SDR"
    }

    val isRaw = variant == null || variant.resolution.equals("raw", ignoreCase = true) || variant.resolution.equals("original", ignoreCase = true) || variant.format.equals("direct", ignoreCase = true)
    val varBytes = variant?.size?.takeIf { it > 0L } ?: 0L
    val origBytes = file?.size?.takeIf { it > 0L } ?: 0L
    val durSec = durationMs / 1000.0
    val rawApiBps = variant?.bitrate?.takeIf { it > 0L }?.let { if (it < 100_000L) it * 1000L else it } ?: 0L
    val fmtVBps = vf?.bitrate?.takeIf { it > 0 }?.toLong() ?: 0L
    val vBitrateStr = when {
        fmtVBps > 1000L -> "${formatBitrateBps(fmtVBps.toDouble())}（码流）"
        rawApiBps > 1000L -> "${formatBitrateBps(rawApiBps.toDouble())}${if (isRaw) "（原片码率）" else "（转码档位码率）"}"
        isRaw && (varBytes > 0L || origBytes > 0L) && durSec > 1.0 ->
            "~${formatBitrateBps(((if (varBytes > 0L) varBytes else origBytes) * 8.0) / durSec)}（原片平均总码率）"
        !isRaw && varBytes > 0L && durSec > 1.0 ->
            "~${formatBitrateBps((varBytes * 8.0) / durSec)}（转码流平均码率）"
        !isRaw && origBytes > 0L && durSec > 1.0 ->
            "原片均码 ~${formatBitrateBps((origBytes * 8.0) / durSec)}（当前转码流受限）"
        else -> "读取中…"
    }

    val aMime = af?.sampleMimeType.orEmpty().substringAfter('/').uppercase()
    val aCh = when (val ch = af?.channelCount ?: 0) {
        8 -> "7.1"
        6 -> "5.1"
        2 -> "立体声"
        1 -> "单声道"
        else -> if (ch > 0) "${ch}ch" else ""
    }
    val aRate = af?.sampleRate?.takeIf { it > 0 }?.let { String.format("%.1f kHz", it / 1000.0) }.orEmpty()
    val aBps = af?.bitrate?.takeIf { it > 0 }?.let { formatBitrateBps(it.toDouble()) }.orEmpty()
    val aDec = if (aMime.contains("AC3") || aMime.contains("DTS") || aMime.contains("TRUEHD") || aMime.contains("MLP")) "FFmpeg 扩展解码" else ""
    val audioLine = listOf(aMime, aCh, aRate, aBps, aDec).filter { it.isNotBlank() }.joinToString(" · ").ifBlank { "—" }

    val drops = exoPlayer.videoDecoderCounters?.droppedBufferCount ?: 0
    val bufAheadSec = ((bufferedMs - positionMs).coerceAtLeast(0L)) / 1000.0
    val provLabel = providerDisplayName(provider)
    val varLabel = variant?.label ?: "默认流"
    val streamTag = if (isRaw) "$varLabel（多线程加速）" else "$varLabel（云端转码）"
    val sizeStr = if (isRaw) {
        val sz = if (varBytes > 0L) varBytes else origBytes
        if (sz > 0L) " · ${formatFileSize(sz)}" else ""
    } else {
        buildString {
            if (varBytes > 0L) append(" · 转码 ${formatFileSize(varBytes)}")
            if (origBytes > 0L) append(" · 原片 ${formatFileSize(origBytes)}")
        }
    }

    return buildString {
        appendLine("片源通道：$provLabel · $streamTag$sizeStr")
        appendLine("画面规格：${if (w > 0 && h > 0) "${w}×${h}" else "—"} · $fpsStr")
        appendLine("视频编码：$vCodecName$vProfile")
        appendLine("色彩动态：$hdrTag")
        appendLine("视频码率：$vBitrateStr")
        appendLine("音频参数：$audioLine")
        val proxySpeed = if (isRaw) LocalStreamProxy.currentSpeedBytesPerSec else 0.0
        val speedPart = if (proxySpeed > 1024.0) " · 加速拉流 ${formatFileSize(proxySpeed.toLong())}/s" else ""
        append("硬解丢帧：$drops  ·  前方缓冲：${String.format("%.1fs", bufAheadSec)}$speedPart")
        if (isRaw) {
            val proxyAheadBytes = LocalStreamProxy.currentBufferedAheadBytes
            appendLine()
            append("代理预读 ${formatFileSize(proxyAheadBytes)}")
            if (LocalStreamProxy.isThrottled) append(" · 限流退避中")
        } else {
            appendLine()
            append("提示：云端转码会压低码率并转为 SDR/立体声，切「清晰度 → 原画直链」可享原片高码率")
        }
    }
}

private fun formatBitrateBps(bps: Double): String =
    if (bps >= 1_000_000.0) String.format("%.2f Mbps", bps / 1_000_000.0)
    else "${(bps / 1000.0).roundToInt()} Kbps"

@Composable
private fun PlayerSubtitleDrawerContent(
    origVariant: VideoVariant?,
    isTranscodeWithoutSubs: Boolean,
    isTvItem: Boolean,
    currentFile: MediaFile?,
    orderedCloudSubs: List<SubtitleTrack>,
    focusTargetIsOff: Boolean,
    activeSubId: String,
    localSubTracks: List<Pair<String, List<SubtitleCue>>>,
    onlineSubs: List<OnlineSubtitleCandidate>,
    onlineSubSearching: Boolean,
    embeddedSubTracks: List<EmbeddedTrackOption>,
    detectedHardsub: Boolean,
    effectiveTvMode: Boolean,
    externalCues: List<SubtitleCue>,
    subSizeSp: Float,
    subOffsetMs: Long,
    subOffsetXFrac: Float,
    subOffsetYFrac: Float,
    drawerOptionFocusRequester: FocusRequester,
    onSwitchToOriginal: () -> Unit,
    onDisable: () -> Unit,
    onSelectCloud: (SubtitleTrack) -> Unit,
    onSelectEmbedded: (EmbeddedTrackOption) -> Unit,
    onSelectLocal: (String, List<SubtitleCue>) -> Unit,
    onSelectOnline: (OnlineSubtitleCandidate) -> Unit,
    onSetSubSize: (Float) -> Unit,
    onSetSubOffsetMs: (Long) -> Unit,
    saveSubtitlePosition: (Float, Float) -> Unit,
    onSearchOnline: () -> Unit,
    onLaunchLocalPicker: () -> Unit
) {
    LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        if (isTranscodeWithoutSubs && origVariant != null) {
            item {
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    color = ObsidianColors.AmberDim,
                    border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.7f)),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Column(modifier = Modifier.padding(12.dp)) {
                        Text(
                            text = "提示：网盘云端转码流会剥离 MKV 内嵌字幕",
                            color = ObsidianColors.AmberBright,
                            style = MaterialTheme.typography.labelLarge,
                            fontWeight = FontWeight.Bold
                        )
                        Spacer(Modifier.height(6.dp))
                        val origBtnInt = remember { MutableInteractionSource() }
                        val origBtnFoc by origBtnInt.collectIsFocusedAsState()
                        Button(
                            onClick = onSwitchToOriginal,
                            interactionSource = origBtnInt,
                            colors = ButtonDefaults.buttonColors(
                                containerColor = if (origBtnFoc) ObsidianColors.AmberBright else ObsidianColors.Amber,
                                contentColor = ObsidianColors.OnAmber
                            ),
                            border = if (origBtnFoc) BorderStroke(2.dp, Color.White) else null,
                            shape = RoundedCornerShape(8.dp),
                            modifier = Modifier.fillMaxWidth().focusable(interactionSource = origBtnInt)
                        ) {
                            Text("一键切换「原画直链」加载内嵌字幕", fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }
        }

        if (detectedHardsub) {
            item {
                Surface(
                    shape = RoundedCornerShape(10.dp),
                    color = ObsidianColors.AmberDim,
                    border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.65f)),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Text(
                        text = "已检测到画面内嵌硬字幕（已自动停用重叠外挂，仍可手动切换）",
                        color = ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.bodySmall,
                        modifier = Modifier.padding(10.dp)
                    )
                }
            }
        }

        item {
            DrawerOptionTile(
                title = "关闭字幕",
                subtitle = "",
                selected = activeSubId == "off",
                modifier = if (focusTargetIsOff) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                onClick = onDisable
            )
        }

        items(orderedCloudSubs.size, key = { "c_${orderedCloudSubs[it].fid}" }) { idx ->
            val sub = orderedCloudSubs[idx]
            val sc = MediaParser.scoreSubtitleForFile(sub, currentFile, isTvItem)
            val tag = if (isTvItem && sc >= 450) "本集匹配" else "云端字幕"
            val sel = activeSubId == "cloud:${sub.fid}"
            val shouldFocus = !focusTargetIsOff && (sel || (idx == 0 && !activeSubId.startsWith("cloud:") && !activeSubId.startsWith("local:") && !activeSubId.startsWith("online:") && !activeSubId.startsWith("emb_")))
            DrawerOptionTile(
                title = sub.name,
                subtitle = "$tag · ${sub.ext.uppercase()} · 保留 ASS 样式",
                selected = sel,
                modifier = if (shouldFocus) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                onClick = { onSelectCloud(sub) }
            )
        }

        items(embeddedSubTracks.size, key = { embeddedSubTracks[it].id }) { idx ->
            val emb = embeddedSubTracks[idx]
            val sel = activeSubId == emb.id
            val shouldFocus = !focusTargetIsOff && (sel || (idx == 0 && orderedCloudSubs.isEmpty() && localSubTracks.isEmpty() && onlineSubs.isEmpty()))
            DrawerOptionTile(
                title = emb.label,
                subtitle = "视频内封字幕轨",
                selected = sel,
                modifier = if (shouldFocus) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                onClick = { onSelectEmbedded(emb) }
            )
        }

        items(localSubTracks.size, key = { "l_${localSubTracks[it].first}" }) { idx ->
            val (name, cues) = localSubTracks[idx]
            val sel = activeSubId == "local:$name"
            val shouldFocus = !focusTargetIsOff && sel
            DrawerOptionTile(
                title = name,
                subtitle = "本地导入 · ${cues.size} 条字幕",
                selected = sel,
                modifier = if (shouldFocus) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                onClick = { onSelectLocal(name, cues) }
            )
        }

        items(onlineSubs.take(10), key = { "o_${it.url}" }) { oSub ->
            val sel = activeSubId == "online:${oSub.url}"
            DrawerOptionTile(
                title = oSub.name,
                subtitle = "在线 · ${oSub.language} · ${oSub.ext.uppercase()}",
                selected = sel,
                modifier = if (!focusTargetIsOff && sel) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier,
                onClick = { onSelectOnline(oSub) }
            )
        }

        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = ObsidianColors.Card,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text("字号", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelLarge)
                        Spacer(Modifier.weight(1f))
                        listOf(14f to "小", 18f to "标准", 22f to "大", 26f to "特大").forEach { (sp, lbl) ->
                            val sel = subSizeSp == sp
                            val chipInt = remember { MutableInteractionSource() }
                            val chipFoc by chipInt.collectIsFocusedAsState()
                            Surface(
                                onClick = { onSetSubSize(sp) },
                                interactionSource = chipInt,
                                shape = RoundedCornerShape(6.dp),
                                color = when {
                                    sel -> ObsidianColors.Amber
                                    chipFoc -> ObsidianColors.AmberDim
                                    else -> ObsidianColors.SurfaceElevated
                                },
                                border = if (chipFoc) BorderStroke(1.5.dp, Color.White) else null,
                                modifier = Modifier.padding(start = 6.dp).focusable(interactionSource = chipInt)
                            ) {
                                Text(
                                    text = lbl,
                                    color = if (sel) ObsidianColors.OnAmber else if (chipFoc) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 12.sp,
                                    modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp)
                                )
                            }
                        }
                    }

                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text("时间偏移", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelLarge)
                        Spacer(Modifier.weight(1f))
                        Text(
                            text = String.format("%+.2fs", subOffsetMs / 1000.0),
                            color = ObsidianColors.AmberBright,
                            fontWeight = FontWeight.Bold,
                            fontSize = 12.sp
                        )
                        Spacer(Modifier.width(8.dp))
                        SmallOffsetChip("-0.5s") { onSetSubOffsetMs(subOffsetMs - 500L) }
                        Spacer(Modifier.width(4.dp))
                        SmallOffsetChip("0") { onSetSubOffsetMs(0L) }
                        Spacer(Modifier.width(4.dp))
                        SmallOffsetChip("+0.5s") { onSetSubOffsetMs(subOffsetMs + 500L) }
                    }
                    if (!effectiveTvMode && externalCues.isNotEmpty()) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("外挂字幕位置", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelLarge)
                            Spacer(Modifier.weight(1f))
                            SmallOffsetChip("上移") { saveSubtitlePosition(subOffsetXFrac, subOffsetYFrac - 0.05f) }
                            Spacer(Modifier.width(4.dp))
                            SmallOffsetChip("复位") { saveSubtitlePosition(0f, 0f) }
                            Spacer(Modifier.width(4.dp))
                            SmallOffsetChip("下移") { saveSubtitlePosition(subOffsetXFrac, subOffsetYFrac + 0.05f) }
                        }
                        Text(
                            "也可按住画面中的外挂字幕自由拖动 · 双击复位",
                            color = ObsidianColors.TextMuted,
                            style = MaterialTheme.typography.labelSmall
                        )
                    }
                }
            }
        }

        item {
            val olInt = remember { MutableInteractionSource() }
            val olFoc by olInt.collectIsFocusedAsState()
            OutlinedButton(
                onClick = onSearchOnline,
                interactionSource = olInt,
                border = BorderStroke(if (olFoc) 2.dp else 1.dp, if (olFoc) ObsidianColors.AmberBright else ObsidianColors.Border),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.fillMaxWidth().focusable(interactionSource = olInt)
            ) {
                Text(
                    text = if (onlineSubSearching) "正在搜索在线字幕…" else "搜索 / 刷新在线字幕 (115 / 迅雷)",
                    color = if (olFoc) ObsidianColors.AmberBright else ObsidianColors.TextPrimary
                )
            }
        }

        item {
            val locInt = remember { MutableInteractionSource() }
            val locFoc by locInt.collectIsFocusedAsState()
            OutlinedButton(
                onClick = onLaunchLocalPicker,
                interactionSource = locInt,
                border = BorderStroke(if (locFoc) 2.dp else 1.dp, if (locFoc) ObsidianColors.AmberBright else ObsidianColors.Amber.copy(alpha = 0.65f)),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.fillMaxWidth().focusable(interactionSource = locInt)
            ) {
                Icon(Icons.Rounded.FolderOpen, null, tint = ObsidianColors.Amber, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text("导入本地字幕 (.srt / .ass / .vtt)", color = ObsidianColors.AmberBright)
            }
        }
    }
}

@Composable
private fun PlayerSettingsDrawerContent(
    activity: PlayerActivity,
    effectiveTvMode: Boolean,
    screenBrightness: Float,
    onScreenBrightnessChange: (Float) -> Unit,
    dimOverlayAlpha: Float,
    onDimOverlayAlphaChange: (Float) -> Unit,
    aspectMode: AspectScaleMode,
    onAspectModeChange: (AspectScaleMode) -> Unit,
    showStatsOverlay: Boolean,
    onToggleStatsOverlay: () -> Unit,
    autoPlayNext: Boolean,
    onAutoPlayNextChange: (Boolean) -> Unit,
    stereoDownmix: Boolean,
    onStereoDownmixChange: () -> Unit,
    audioPassthrough: Boolean,
    onAudioPassthroughChange: () -> Unit,
    drawerOptionFocusRequester: FocusRequester
) {
    LazyColumn(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = ObsidianColors.Card,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(
                    modifier = Modifier.padding(12.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (!effectiveTvMode) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Rounded.Brightness6, null, tint = ObsidianColors.Amber, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("屏幕亮度", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                            Text(
                                text = if (screenBrightness < 0f) "跟随系统" else "${(screenBrightness * 100).roundToInt()}%",
                                color = ObsidianColors.AmberBright,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.width(8.dp))
                            SmallOffsetChip("系统") {
                                onScreenBrightnessChange(WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE)
                            }
                        }
                        Slider(
                            value = if (screenBrightness < 0f) 0.5f else screenBrightness.coerceIn(0.02f, 1f),
                            onValueChange = { v -> onScreenBrightnessChange(v.coerceIn(0.02f, 1f)) },
                            valueRange = 0.02f..1f,
                            colors = SliderDefaults.colors(
                                thumbColor = ObsidianColors.Amber,
                                activeTrackColor = ObsidianColors.Amber
                            )
                        )
                    }

                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text("暗光降亮遮罩", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelLarge, modifier = Modifier.weight(1f))
                        Text(
                            text = "${(dimOverlayAlpha * 100).roundToInt()}%",
                            color = ObsidianColors.AmberBright,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Spacer(Modifier.width(6.dp))
                        SmallOffsetChip("-10%") { onDimOverlayAlphaChange((dimOverlayAlpha - 0.1f).coerceIn(0f, 0.65f)) }
                        Spacer(Modifier.width(4.dp))
                        SmallOffsetChip("+10%") { onDimOverlayAlphaChange((dimOverlayAlpha + 0.1f).coerceIn(0f, 0.65f)) }
                        Spacer(Modifier.width(4.dp))
                        SmallOffsetChip("归零") { onDimOverlayAlphaChange(0f) }
                    }
                    if (!effectiveTvMode) {
                        Slider(
                            value = dimOverlayAlpha,
                            onValueChange = { onDimOverlayAlphaChange(it.coerceIn(0f, 0.65f)) },
                            valueRange = 0f..0.65f,
                            colors = SliderDefaults.colors(
                                thumbColor = ObsidianColors.Amber,
                                activeTrackColor = ObsidianColors.Amber
                            )
                        )
                    }
                }
            }
        }

        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = ObsidianColors.Card,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("画面比例", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelLarge)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        AspectScaleMode.entries.forEachIndexed { idx, m ->
                            val sel = m == aspectMode
                            val aspInt = remember { MutableInteractionSource() }
                            val aspFoc by aspInt.collectIsFocusedAsState()
                            Surface(
                                onClick = { onAspectModeChange(m) },
                                interactionSource = aspInt,
                                shape = RoundedCornerShape(8.dp),
                                color = when {
                                    aspFoc -> ObsidianColors.Amber.copy(alpha = 0.28f)
                                    sel -> ObsidianColors.Amber
                                    else -> ObsidianColors.SurfaceElevated
                                },
                                border = BorderStroke(
                                    if (aspFoc) 2.dp else 1.dp,
                                    if (aspFoc) ObsidianColors.AmberBright else if (sel) ObsidianColors.Amber else Color.Transparent
                                ),
                                modifier = Modifier
                                    .weight(1f)
                                    .then(if (idx == 0) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier)
                                    .focusable(interactionSource = aspInt)
                            ) {
                                Box(contentAlignment = Alignment.Center, modifier = Modifier.padding(vertical = 8.dp)) {
                                    Text(
                                        text = m.label,
                                        color = if (sel && !aspFoc) ObsidianColors.OnAmber else if (aspFoc) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.Bold
                                    )
                                }
                            }
                        }
                    }
                }
            }
        }

        item {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                val infoInt = remember { MutableInteractionSource() }
                val infoFoc by infoInt.collectIsFocusedAsState()
                Surface(
                    onClick = onToggleStatsOverlay,
                    interactionSource = infoInt,
                    shape = RoundedCornerShape(12.dp),
                    color = if (infoFoc) ObsidianColors.Amber.copy(alpha = 0.22f) else ObsidianColors.Card,
                    border = BorderStroke(if (infoFoc) 2.dp else 1.dp, if (infoFoc) ObsidianColors.AmberBright else ObsidianColors.BorderSubtle),
                    modifier = Modifier.fillMaxWidth().focusable(interactionSource = infoInt)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp)) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("显示视频信息与码率", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                            Text("分辨率 / 编码 / HDR / 实时码率 / 缓冲", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                        }
                        Switch(
                            checked = showStatsOverlay,
                            onCheckedChange = null,
                            colors = SwitchDefaults.colors(checkedThumbColor = ObsidianColors.OnAmber, checkedTrackColor = ObsidianColors.Amber)
                        )
                    }
                }

                val nextInt = remember { MutableInteractionSource() }
                val nextFoc by nextInt.collectIsFocusedAsState()
                Surface(
                    onClick = { onAutoPlayNextChange(!autoPlayNext) },
                    interactionSource = nextInt,
                    shape = RoundedCornerShape(12.dp),
                    color = if (nextFoc) ObsidianColors.Amber.copy(alpha = 0.22f) else ObsidianColors.Card,
                    border = BorderStroke(if (nextFoc) 2.dp else 1.dp, if (nextFoc) ObsidianColors.AmberBright else ObsidianColors.BorderSubtle),
                    modifier = Modifier.fillMaxWidth().focusable(interactionSource = nextInt)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp)) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("剧集播完自动连播下一集", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                            Text("结束时 5 秒倒计时自动续播", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                        }
                        Switch(
                            checked = autoPlayNext,
                            onCheckedChange = null,
                            colors = SwitchDefaults.colors(checkedThumbColor = ObsidianColors.OnAmber, checkedTrackColor = ObsidianColors.Amber)
                        )
                    }
                }

                val stereoInt = remember { MutableInteractionSource() }
                val stereoFoc by stereoInt.collectIsFocusedAsState()
                Surface(
                    onClick = onStereoDownmixChange,
                    interactionSource = stereoInt,
                    shape = RoundedCornerShape(12.dp),
                    color = if (stereoFoc) ObsidianColors.Amber.copy(alpha = 0.22f) else ObsidianColors.Card,
                    border = BorderStroke(if (stereoFoc) 2.dp else 1.dp, if (stereoFoc) ObsidianColors.AmberBright else ObsidianColors.BorderSubtle),
                    modifier = Modifier.fillMaxWidth().focusable(interactionSource = stereoInt)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp)) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("多声道强制转立体声", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                            Text("修复电视/投影/蓝牙播放原画无声或对白小", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                        }
                        Switch(
                            checked = stereoDownmix,
                            onCheckedChange = null,
                            colors = SwitchDefaults.colors(checkedThumbColor = ObsidianColors.OnAmber, checkedTrackColor = ObsidianColors.Amber)
                        )
                    }
                }

                val passInt = remember { MutableInteractionSource() }
                val passFoc by passInt.collectIsFocusedAsState()
                Surface(
                    onClick = onAudioPassthroughChange,
                    interactionSource = passInt,
                    shape = RoundedCornerShape(12.dp),
                    color = if (passFoc) ObsidianColors.Amber.copy(alpha = 0.22f) else ObsidianColors.Card,
                    border = BorderStroke(if (passFoc) 2.dp else 1.dp, if (passFoc) ObsidianColors.AmberBright else ObsidianColors.BorderSubtle),
                    modifier = Modifier.fillMaxWidth().focusable(interactionSource = passInt)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp)) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("HDMI 源码透传 (仅功放开启)", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                            Text("默认关闭，防止电视/投影误判直通导致静音", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                        }
                        Switch(
                            checked = audioPassthrough,
                            onCheckedChange = null,
                            colors = SwitchDefaults.colors(checkedThumbColor = ObsidianColors.OnAmber, checkedTrackColor = ObsidianColors.Amber)
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun PlayerEpisodesDrawerContent(
    files: List<MediaFile>,
    currentFileIndex: Int,
    isTablet: Boolean,
    gridState: LazyGridState,
    drawerOptionFocusRequester: FocusRequester,
    onSelectEpisode: (Int) -> Unit
) {
    LazyVerticalGrid(
        columns = GridCells.Fixed(if (isTablet) 4 else 3),
        state = gridState,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        itemsIndexed(files, key = { _, f -> f.fid }) { idx, f ->
            val isCur = idx == currentFileIndex
            val epInteraction = remember { MutableInteractionSource() }
            val epFocused by epInteraction.collectIsFocusedAsState()
            Surface(
                onClick = { onSelectEpisode(idx) },
                interactionSource = epInteraction,
                shape = RoundedCornerShape(10.dp),
                color = when {
                    epFocused -> ObsidianColors.Amber.copy(alpha = 0.28f)
                    isCur -> ObsidianColors.AmberDim
                    else -> ObsidianColors.Card
                },
                border = BorderStroke(
                    if (epFocused) 2.dp else 1.dp,
                    when {
                        epFocused -> ObsidianColors.AmberBright
                        isCur -> ObsidianColors.Amber
                        else -> ObsidianColors.Border
                    }
                ),
                modifier = Modifier
                    .height(48.dp)
                    .then(if (isCur || (currentFileIndex !in files.indices && idx == 0)) Modifier.focusRequester(drawerOptionFocusRequester) else Modifier)
                    .focusable(interactionSource = epInteraction)
            ) {
                Box(contentAlignment = Alignment.Center, modifier = Modifier.padding(horizontal = 4.dp)) {
                    Text(
                        text = f.episode?.toString() ?: (idx + 1).toString(),
                        color = if (isCur || epFocused) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                        fontWeight = if (isCur || epFocused) FontWeight.Bold else FontWeight.Medium
                    )
                }
            }
        }
    }
}
