package com.quarkbox.app.ui.screens

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.LocalIndication
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.hoverable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.interaction.collectIsHoveredAsState
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.OpenInNew
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Image
import androidx.compose.material.icons.rounded.Info
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.Subtitles
import androidx.compose.material.icons.rounded.VideoFile
import androidx.compose.material3.AlertDialog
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
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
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
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusProperties
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.zIndex
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import coil.compose.AsyncImage
import com.quarkbox.app.data.AppStore
import com.quarkbox.app.data.MediaFile
import com.quarkbox.app.data.MediaItem
import com.quarkbox.app.data.MediaMeta
import com.quarkbox.app.data.MetaSearchResult
import com.quarkbox.app.data.MetadataService
import com.quarkbox.app.data.WatchProgress
import com.quarkbox.app.data.formatDurationMs
import com.quarkbox.app.data.formatFileSize
import com.quarkbox.app.ui.components.MetaPill
import com.quarkbox.app.ui.components.PosterArtwork
import com.quarkbox.app.ui.components.TvFocusRingColor
import com.quarkbox.app.ui.components.optionalFocusRequester
import com.quarkbox.app.ui.components.tvFieldKeyNav
import com.quarkbox.app.ui.components.tvFocusHighlight
import com.quarkbox.app.ui.theme.AdaptiveLayout
import com.quarkbox.app.ui.theme.ObsidianColors
import com.quarkbox.app.ui.theme.ScreenSizeClass
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch
import java.io.File

@Composable
fun MediaDetailScreen(
    item: MediaItem,
    progress: WatchProgress?,
    store: AppStore,
    metadataService: MetadataService,
    adaptive: AdaptiveLayout,
    initialOpenRematch: Boolean = false,
    contentFocusRequester: FocusRequester? = null,
    onBack: () -> Unit,
    onPlay: (MediaItem, MediaFile) -> Unit,
    onPlayExternal: (MediaItem, MediaFile) -> Unit = { _, _ -> },
    onItemUpdated: (MediaItem) -> Unit,
    onDeleteItem: (String) -> Unit = {}
) {
    var showRematchDialog by remember(item.id, initialOpenRematch) { mutableStateOf(initialOpenRematch) }
    var showDeleteConfirm by remember { mutableStateOf(false) }
    var inspectFile by remember { mutableStateOf<MediaFile?>(null) }
    var entered by remember(item.id) { mutableStateOf(false) }
    LaunchedEffect(item.id) { entered = true }
    val enterAlpha by animateFloatAsState(
        targetValue = if (entered) 1f else 0f,
        animationSpec = tween(320, easing = FastOutSlowInEasing),
        label = "detailAlpha"
    )
    val enterOffsetY by animateFloatAsState(
        targetValue = if (entered) 0f else 28f,
        animationSpec = tween(340, easing = FastOutSlowInEasing),
        label = "detailOffsetY"
    )

    var selectedProvider by remember(item.id) { mutableStateOf("all") }
    val primaryFile = remember(item, progress, selectedProvider) {
        val pool = if (selectedProvider == "all") item.files else item.displayFiles(selectedProvider)
        if (progress != null && progress.fid.isNotBlank()) {
            pool.firstOrNull { it.fid == progress.fid }
                ?: if (selectedProvider == "all") item.files.firstOrNull { it.fid == item.defaultFid } ?: pool.firstOrNull()
                else pool.firstOrNull()
        } else {
            pool.firstOrNull { it.fid == item.defaultFid } ?: pool.firstOrNull()
        }
    }
    val backButtonRequester = remember(primaryFile == null, contentFocusRequester) {
        if (primaryFile == null && contentFocusRequester != null) contentFocusRequester else FocusRequester()
    }
    val primaryActionRequester = remember(primaryFile != null, contentFocusRequester) {
        if (primaryFile != null && contentFocusRequester != null) contentFocusRequester else FocusRequester()
    }
    val rightSectionRequester = remember { FocusRequester() }
    val hasRightFocusableItems = item.files.isNotEmpty()

    Box(modifier = Modifier.fillMaxSize().background(ObsidianColors.Bg)) {
        // Soft blurred cinema backdrop across top
        Box(modifier = Modifier.fillMaxWidth().height(340.dp)) {
            PosterArtwork(
                item = item,
                store = store,
                contentScale = ContentScale.Crop,
                modifier = Modifier
                    .fillMaxSize()
                    .blur(30.dp)
            )
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(
                        Brush.verticalGradient(
                            listOf(Color(0x9908090C), Color(0xE808090C), ObsidianColors.Bg)
                        )
                    )
            )
        }

        Column(
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer {
                    alpha = enterAlpha
                    translationY = enterOffsetY
                }
        ) {
            // Top Nav Bar
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 10.dp, vertical = 8.dp)
            ) {
                IconButton(
                    onClick = onBack,
                    modifier = Modifier
                        .focusRequester(backButtonRequester)
                        .let { m -> if (primaryFile != null) m.focusProperties { down = primaryActionRequester } else m }
                        .clip(CircleShape)
                        .background(Color(0x7008090C))
                        .tvFocusHighlight(CircleShape)
                ) {
                    Icon(
                        Icons.AutoMirrored.Rounded.ArrowBack,
                        contentDescription = "返回",
                        tint = ObsidianColors.TextPrimary
                    )
                }
                Spacer(Modifier.width(10.dp))
                Text(
                    text = item.title,
                    color = ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.titleLarge,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
                Spacer(Modifier.width(8.dp))
                OutlinedButton(
                    onClick = { showRematchDialog = true },
                    shape = RoundedCornerShape(10.dp),
                    border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.55f)),
                    contentPadding = PaddingValues(
                        horizontal = if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 10.dp else 12.dp,
                        vertical = 6.dp
                    ),
                    modifier = Modifier
                        .let { m -> if (adaptive.useSplitDetail && hasRightFocusableItems) m.focusProperties { down = rightSectionRequester } else m }
                        .tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Icon(Icons.Rounded.AutoAwesome, null, tint = ObsidianColors.Amber, modifier = Modifier.size(16.dp))
                    Spacer(Modifier.width(4.dp))
                    Text(
                        text = if (adaptive.sizeClass == ScreenSizeClass.COMPACT) "编辑" else "编辑 / 识别",
                        color = ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelLarge,
                        maxLines = 1,
                        softWrap = false
                    )
                }
                Spacer(Modifier.width(6.dp))
                IconButton(
                    onClick = { showDeleteConfirm = true },
                    modifier = Modifier
                        .let { m -> if (adaptive.useSplitDetail && hasRightFocusableItems) m.focusProperties { down = rightSectionRequester } else m }
                        .clip(CircleShape)
                        .background(Color(0x7008090C))
                        .tvFocusHighlight(CircleShape)
                ) {
                    Icon(
                        Icons.Rounded.DeleteOutline,
                        contentDescription = "从片库移除",
                        tint = ObsidianColors.Error
                    )
                }
            }

            if (adaptive.useSplitDetail) {
                // Tablet / Foldable / Landscape 2-Pane Split Layout
                Row(
                    horizontalArrangement = Arrangement.spacedBy(28.dp),
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(horizontal = adaptive.horizontalPadding, vertical = 10.dp)
                ) {
                    // Left fixed poster + action column
                    Column(
                        modifier = Modifier
                            .width(260.dp)
                            .verticalScroll(rememberScrollState())
                            .padding(bottom = if (adaptive.isTv) 72.dp else 24.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .aspectRatio(2f / 3f)
                                .clip(RoundedCornerShape(16.dp))
                                .border(1.dp, Color.White.copy(alpha = 0.14f), RoundedCornerShape(16.dp))
                        ) {
                            PosterArtwork(item = item, store = store, modifier = Modifier.fillMaxSize())
                        }
                        Spacer(Modifier.height(16.dp))
                        if (primaryFile != null) {
                            PlayPrimaryButton(
                                item = item,
                                primaryFile = primaryFile,
                                progress = progress,
                                onClick = { onPlay(item, primaryFile) },
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .focusRequester(primaryActionRequester)
                                    .focusProperties {
                                        up = backButtonRequester
                                        if (hasRightFocusableItems) right = rightSectionRequester
                                    }
                            )
                            Spacer(Modifier.height(8.dp))
                            OutlinedButton(
                                onClick = { onPlayExternal(item, primaryFile) },
                                shape = RoundedCornerShape(12.dp),
                                border = BorderStroke(1.dp, ObsidianColors.Border),
                                contentPadding = PaddingValues(vertical = 11.dp, horizontal = 14.dp),
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .let { m -> if (hasRightFocusableItems) m.focusProperties { right = rightSectionRequester } else m }
                                    .tvFocusHighlight(RoundedCornerShape(12.dp))
                            ) {
                                Icon(Icons.AutoMirrored.Rounded.OpenInNew, null, tint = ObsidianColors.AmberBright, modifier = Modifier.size(18.dp))
                                Spacer(Modifier.width(6.dp))
                                Text(
                                    if (adaptive.isTv) "外部播放器 (Kodi / Nova)" else "调用外部播放器",
                                    color = ObsidianColors.TextPrimary,
                                    fontWeight = FontWeight.SemiBold,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                        Spacer(Modifier.height(10.dp))
                        DetailTechCard(item = item, selectedFile = primaryFile)
                    }

                    // Right scrollable metadata & episode grid
                    Column(
                        modifier = Modifier
                            .weight(1f)
                            .verticalScroll(rememberScrollState())
                            .padding(bottom = if (adaptive.isTv) 72.dp else 32.dp)
                    ) {
                        DetailMetadataBlock(item = item)
                        Spacer(Modifier.height(20.dp))
                        DetailEpisodesAndFiles(
                            item = item,
                            progress = progress,
                            adaptive = adaptive,
                            selectedProvider = selectedProvider,
                            onSelectProvider = { selectedProvider = it },
                            firstItemFocusRequester = rightSectionRequester,
                            leftReturnFocusRequester = if (primaryFile != null) primaryActionRequester else backButtonRequester,
                            onPlayFile = { onPlay(item, it) },
                            onInspectFile = { inspectFile = it }
                        )
                    }
                }
            } else {
                // Compact Phone Vertical Layout
                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .verticalScroll(rememberScrollState())
                        .padding(horizontal = adaptive.horizontalPadding)
                        .padding(top = 8.dp, bottom = 32.dp)
                ) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(16.dp),
                        verticalAlignment = Alignment.Top,
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Box(
                            modifier = Modifier
                                .width(122.dp)
                                .aspectRatio(2f / 3f)
                                .clip(RoundedCornerShape(14.dp))
                                .border(1.dp, Color.White.copy(alpha = 0.15f), RoundedCornerShape(14.dp))
                        ) {
                            PosterArtwork(item = item, store = store, modifier = Modifier.fillMaxSize())
                        }

                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = item.title,
                                color = ObsidianColors.TextPrimary,
                                style = MaterialTheme.typography.headlineMedium,
                                maxLines = 2,
                                overflow = TextOverflow.Ellipsis
                            )
                            val orig = item.meta?.originalTitle.orEmpty()
                            if (orig.isNotBlank() && orig != item.title) {
                                Text(
                                    text = orig,
                                    color = ObsidianColors.TextMuted,
                                    style = MaterialTheme.typography.labelLarge,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                            Spacer(Modifier.height(10.dp))
                            DetailBadgesRow(item = item)
                            val dirs = item.meta?.directors?.take(2)?.joinToString(" / ").orEmpty()
                            if (dirs.isNotBlank()) {
                                Spacer(Modifier.height(8.dp))
                                Text(
                                    text = "导演：$dirs",
                                    color = ObsidianColors.TextSecondary,
                                    style = MaterialTheme.typography.labelMedium,
                                    maxLines = 2,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                    }

                    Spacer(Modifier.height(18.dp))
                    if (primaryFile != null) {
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            PlayPrimaryButton(
                                item = item,
                                primaryFile = primaryFile,
                                progress = progress,
                                onClick = { onPlay(item, primaryFile) },
                                modifier = Modifier
                                    .weight(1f)
                                    .focusRequester(primaryActionRequester)
                            )
                            OutlinedButton(
                                onClick = { onPlayExternal(item, primaryFile) },
                                shape = RoundedCornerShape(12.dp),
                                border = BorderStroke(1.dp, ObsidianColors.Border),
                                contentPadding = PaddingValues(vertical = 13.dp, horizontal = 12.dp),
                                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(12.dp))
                            ) {
                                Icon(Icons.AutoMirrored.Rounded.OpenInNew, "外部播放器", tint = ObsidianColors.AmberBright, modifier = Modifier.size(20.dp))
                            }
                        }
                    }

                    Spacer(Modifier.height(16.dp))
                    DetailTechCard(item = item, selectedFile = primaryFile)
                    Spacer(Modifier.height(16.dp))
                    DetailSynopsisAndCast(item = item)
                    Spacer(Modifier.height(20.dp))
                    DetailEpisodesAndFiles(
                        item = item,
                        progress = progress,
                        adaptive = adaptive,
                        selectedProvider = selectedProvider,
                        onSelectProvider = { selectedProvider = it },
                        onPlayFile = { onPlay(item, it) },
                        onInspectFile = { inspectFile = it }
                    )
                }
            }
        }
    }

    if (showDeleteConfirm) {
        AlertDialog(
            onDismissRequest = { showDeleteConfirm = false },
            containerColor = ObsidianColors.Surface,
            title = { Text("从本地片库移除？", color = ObsidianColors.TextPrimary) },
            text = {
                Text(
                    "将从本机片库移除《${item.title}》及播放记录，绝不会删除网盘内的原视频文件。",
                    color = ObsidianColors.TextSecondary
                )
            },
            confirmButton = {
                Button(
                    onClick = {
                        showDeleteConfirm = false
                        onDeleteItem(item.id)
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Error, contentColor = Color.White),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) { Text("确认移除") }
            },
            dismissButton = {
                TextButton(
                    onClick = { showDeleteConfirm = false },
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                ) {
                    Text("取消", color = ObsidianColors.TextSecondary)
                }
            }
        )
    }

    inspectFile?.let { targetFile ->
        FileInspectDialog(
            item = item,
            file = targetFile,
            onDismiss = { inspectFile = null },
            onPlay = {
                inspectFile = null
                onPlay(item, targetFile)
            },
            onPlayExternal = {
                inspectFile = null
                onPlayExternal(item, targetFile)
            }
        )
    }

    if (showRematchDialog) {
        MetadataRematchDialog(
            item = item,
            store = store,
            metadataService = metadataService,
            isTv = adaptive.isTv,
            onDismiss = { showRematchDialog = false },
            onApplied = { updated ->
                onItemUpdated(updated)
                showRematchDialog = false
            }
        )
    }
}

@Composable
private fun PlayPrimaryButton(
    item: MediaItem,
    primaryFile: MediaFile,
    progress: WatchProgress?,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    val label = if (progress != null && progress.positionMs > 10_000L && !progress.isCompleted) {
        val ep = if (item.isTv && progress.episodeLabel.isNotBlank()) "${progress.episodeLabel} · " else ""
        "继续播放 ${ep}${formatDurationMs(progress.positionMs)}"
    } else if (item.isTv) {
        "播放 ${primaryFile.displayEpisodeLabel(0)}"
    } else {
        "立即播放"
    }

    Button(
        onClick = onClick,
        colors = ButtonDefaults.buttonColors(
            containerColor = ObsidianColors.Amber,
            contentColor = ObsidianColors.OnAmber
        ),
        shape = RoundedCornerShape(12.dp),
        contentPadding = PaddingValues(vertical = 13.dp, horizontal = 18.dp),
        modifier = modifier.tvFocusHighlight(RoundedCornerShape(12.dp))
    ) {
        Icon(Icons.Rounded.PlayArrow, null, modifier = Modifier.size(22.dp))
        Spacer(Modifier.width(6.dp))
        Text(label, fontWeight = FontWeight.Bold, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun DetailBadgesRow(item: MediaItem) {
    FlowRow(
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        verticalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        if (item.rating > 0.1) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .clip(RoundedCornerShape(6.dp))
                    .background(ObsidianColors.AmberDim)
                    .padding(horizontal = 8.dp, vertical = 3.dp)
            ) {
                Icon(Icons.Rounded.Star, null, tint = ObsidianColors.Amber, modifier = Modifier.size(13.dp))
                Spacer(Modifier.width(3.dp))
                Text(
                    text = String.format("%.1f 豆瓣", item.rating),
                    color = ObsidianColors.AmberBright,
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Bold
                )
            }
        }
        if (item.hasMultipleProviders) {
            val names = buildList {
                if (item.hasQuark) add("夸克")
                if (item.has115) add("115")
                if (item.hasBaidu) add("百度")
            }
            MetaPill("${names.joinToString(" + ")} ${names.size} 源已合并", accent = true)
        } else if (item.hasBaidu) {
            MetaPill("百度网盘", accent = true)
        } else if (item.has115) {
            MetaPill("115 网盘", accent = true)
        } else if (item.hasQuark) {
            MetaPill("夸克网盘")
        }
        if (item.manualLocked) MetaPill("已手动锁定")
        if (item.year != null) MetaPill(item.year.toString())
        if (item.bestQuality.label.isNotBlank()) MetaPill(item.bestQuality.label, accent = item.has4K)
        item.meta?.durations?.firstOrNull()?.let { MetaPill(it) }
        item.meta?.countries?.firstOrNull()?.let { MetaPill(it) }
    }
}

@Composable
private fun DetailMetadataBlock(item: MediaItem) {
    Text(
        text = item.title,
        color = ObsidianColors.TextPrimary,
        style = MaterialTheme.typography.headlineLarge
    )
    val orig = item.meta?.originalTitle.orEmpty()
    if (orig.isNotBlank() && orig != item.title) {
        Spacer(Modifier.height(4.dp))
        Text(orig, color = ObsidianColors.TextMuted, style = MaterialTheme.typography.titleMedium)
    }
    Spacer(Modifier.height(12.dp))
    DetailBadgesRow(item = item)
    val genres = item.meta?.genres?.joinToString(" / ").orEmpty()
    if (genres.isNotBlank()) {
        Spacer(Modifier.height(10.dp))
        Text(genres, color = ObsidianColors.AmberBright.copy(alpha = 0.9f), style = MaterialTheme.typography.labelLarge)
    }
    Spacer(Modifier.height(14.dp))
    DetailSynopsisAndCast(item = item)
}

@Composable
private fun DetailSynopsisAndCast(item: MediaItem) {
    val intro = item.meta?.intro.orEmpty()
    if (intro.isNotBlank()) {
        Text("剧情简介", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
        Spacer(Modifier.height(6.dp))
        Text(intro, color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.bodyMedium)
        Spacer(Modifier.height(14.dp))
    }
    val dirs = item.meta?.directors.orEmpty()
    val acts = item.meta?.actors.orEmpty()
    if (dirs.isNotEmpty() || acts.isNotEmpty()) {
        Surface(
            shape = RoundedCornerShape(14.dp),
            color = ObsidianColors.Surface,
            border = BorderStroke(1.dp, ObsidianColors.BorderSubtle),
            modifier = Modifier.fillMaxWidth()
        ) {
            Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                if (dirs.isNotEmpty()) {
                    Text(
                        text = "导演：${dirs.joinToString(" / ")}",
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.bodyMedium
                    )
                }
                if (acts.isNotEmpty()) {
                    Text(
                        text = "主演：${acts.take(10).joinToString(" / ")}",
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.bodyMedium
                    )
                }
            }
        }
    }
}

@Composable
private fun DetailTechCard(item: MediaItem, selectedFile: MediaFile? = null) {
    Surface(
        shape = RoundedCornerShape(14.dp),
        color = ObsidianColors.Surface,
        border = BorderStroke(1.dp, ObsidianColors.BorderSubtle),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text("资源信息", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelLarge)
            if (item.hasMultipleProviders) {
                val names = buildList {
                    if (item.hasQuark) add("夸克")
                    if (item.has115) add("115")
                    if (item.hasBaidu) add("百度")
                }
                Text(
                    "片源：${names.joinToString(" + ")} 多网盘 (${item.files.size} 个文件)",
                    color = ObsidianColors.AmberBright.copy(alpha = 0.9f),
                    style = MaterialTheme.typography.labelMedium
                )
            } else if (item.hasBaidu) {
                Text("片源：百度网盘", color = Color(0xFF86EFAC), style = MaterialTheme.typography.labelMedium)
            } else if (item.has115) {
                Text("片源：115 网盘", color = Color(0xFF7DD3FC), style = MaterialTheme.typography.labelMedium)
            } else {
                Text("片源：夸克网盘", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
            }
            val f = selectedFile ?: item.files.firstOrNull()
            if (f != null) {
                Text("格式：${f.ext.uppercase()} · ${formatFileSize(f.size)}", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
                if (f.quality.codec.isNotBlank()) {
                    Text("编码：${f.quality.codec}", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
                }
            }
            Text("外挂字幕：${item.subtitles.size} 条已匹配", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
            if (item.sourceRootName.isNotBlank()) {
                Text(
                    "来源目录：${item.sourceRootName}",
                    color = ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.labelSmall,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
        }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun DetailEpisodesAndFiles(
    item: MediaItem,
    progress: WatchProgress?,
    adaptive: AdaptiveLayout,
    selectedProvider: String = "all",
    onSelectProvider: (String) -> Unit = {},
    firstItemFocusRequester: FocusRequester? = null,
    leftReturnFocusRequester: FocusRequester? = null,
    onPlayFile: (MediaFile) -> Unit,
    onInspectFile: (MediaFile) -> Unit
) {
    val displayFiles = remember(item.files, selectedProvider) {
        item.displayFiles(selectedProvider)
    }
    val providerClaimsFirst = item.hasMultipleProviders && item.files.isNotEmpty()

    if (providerClaimsFirst) {
        val quarkCount = remember(item.files) { item.files.count { it.provider.isBlank() || it.provider.equals("quark", ignoreCase = true) } }
        val p115Count = remember(item.files) { item.files.count { it.provider.equals("115", ignoreCase = true) } }
        val pBaiduCount = remember(item.files) { item.files.count { it.provider.equals("baidu", ignoreCase = true) } }
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            modifier = Modifier.padding(bottom = 12.dp)
        ) {
            val sourceOptions = buildList {
                add(Triple("all", if (item.isTv) "自动最优" else "全部片源 (${item.files.size})", true))
                if (quarkCount > 0) add(Triple("quark", "夸克网盘 ($quarkCount)", false))
                if (p115Count > 0) add(Triple("115", "115 网盘 ($p115Count)", false))
                if (pBaiduCount > 0) add(Triple("baidu", "百度网盘 ($pBaiduCount)", false))
            }
            LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                itemsIndexed(sourceOptions) { idx, (key, label, _) ->
                    val sel = selectedProvider == key
                    FilterChip(
                        selected = sel,
                        onClick = { onSelectProvider(key) },
                        label = { Text(label, fontWeight = if (sel) FontWeight.Bold else FontWeight.Medium) },
                        modifier = Modifier
                            .let { m -> if (idx == 0) m.optionalFocusRequester(firstItemFocusRequester) else m }
                            .let { m ->
                                if (idx == 0 && leftReturnFocusRequester != null) {
                                    m.focusProperties { left = leftReturnFocusRequester }
                                } else m
                            }
                            .tvFocusHighlight(RoundedCornerShape(8.dp)),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = when (key) {
                                "115" -> Color(0xFF102A43)
                                "baidu" -> Color(0xFF0F2A1D)
                                else -> ObsidianColors.AmberDim
                            },
                            selectedLabelColor = when (key) {
                                "115" -> Color(0xFF7DD3FC)
                                "baidu" -> Color(0xFF86EFAC)
                                else -> ObsidianColors.AmberBright
                            },
                            containerColor = ObsidianColors.Surface,
                            labelColor = ObsidianColors.TextSecondary
                        )
                    )
                }
            }
        }
    }

    if (item.isTv && displayFiles.isNotEmpty()) {
        val seasons = remember(displayFiles) {
            displayFiles.map { it.season ?: 1 }.distinct().sorted()
        }
        val progressSeason = remember(displayFiles, progress?.fid) {
            val pfid = progress?.fid.orEmpty()
            if (pfid.isBlank()) null else displayFiles.firstOrNull { it.fid == pfid }?.season
        }
        var selectedSeason by remember(seasons, progressSeason) {
            mutableStateOf(progressSeason?.takeIf { it in seasons } ?: seasons.firstOrNull() ?: 1)
        }
        val seasonFiles = remember(displayFiles, selectedSeason) {
            displayFiles.filter { (it.season ?: 1) == selectedSeason }
        }
        val seasonClaimsFirst = !providerClaimsFirst && seasons.size > 1
        val episodeClaimsFirst = !providerClaimsFirst && !seasonClaimsFirst

        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("选集播放", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleLarge)
            Spacer(Modifier.width(8.dp))
            val epSummary = if (item.hasMultipleProviders && selectedProvider == "all") {
                "共 ${item.distinctEpisodeCount} 集 · 多源已合并"
            } else {
                "共 ${displayFiles.size} 集"
            }
            Text(epSummary, color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelMedium)
        }

        if (seasons.size > 1) {
            Spacer(Modifier.height(10.dp))
            LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                itemsIndexed(seasons) { idx, s ->
                    val sel = s == selectedSeason
                    FilterChip(
                        selected = sel,
                        onClick = { selectedSeason = s },
                        label = { Text("第 $s 季") },
                        modifier = Modifier
                            .let { m -> if (seasonClaimsFirst && idx == 0) m.optionalFocusRequester(firstItemFocusRequester) else m }
                            .let { m ->
                                if (idx == 0 && leftReturnFocusRequester != null) {
                                    m.focusProperties { left = leftReturnFocusRequester }
                                } else m
                            }
                            .tvFocusHighlight(RoundedCornerShape(8.dp)),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = ObsidianColors.AmberDim,
                            selectedLabelColor = ObsidianColors.AmberBright,
                            containerColor = ObsidianColors.Surface,
                            labelColor = ObsidianColors.TextSecondary
                        )
                    )
                }
            }
        }

        Spacer(Modifier.height(12.dp))
        val cols = adaptive.episodeColumns
        val rows = seasonFiles.chunked(cols)
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            rows.forEachIndexed { rIdx, rowFiles ->
                Row(
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    rowFiles.forEachIndexed { cIdx, file ->
                        val globalIdx = rIdx * cols + cIdx
                        val isPlayingThis = progress?.fid == file.fid
                        val epNum = file.episode?.toString() ?: (globalIdx + 1).toString()
                        val tileInteraction = remember { MutableInteractionSource() }
                        val tileHovered by tileInteraction.collectIsHoveredAsState()
                        val tileFocused by tileInteraction.collectIsFocusedAsState()
                        val tilePressed by tileInteraction.collectIsPressedAsState()
                        val tileActive = tileHovered || tileFocused
                        val tileScale by animateFloatAsState(
                            targetValue = when {
                                tilePressed -> 0.94f
                                tileActive -> 1.05f
                                else -> 1f
                            },
                            animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy),
                            label = "epScale"
                        )
                        val tileBorder by animateColorAsState(
                            targetValue = when {
                                tileFocused -> TvFocusRingColor
                                isPlayingThis || tileActive -> ObsidianColors.Amber
                                else -> ObsidianColors.Border
                            },
                            animationSpec = tween(180),
                            label = "epBorder"
                        )
                        val is115File = file.provider.equals("115", ignoreCase = true)
                        val isBaiduFile = file.provider.equals("baidu", ignoreCase = true)

                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = if (isPlayingThis) ObsidianColors.AmberDim else ObsidianColors.SurfaceElevated,
                            border = BorderStroke(if (tileFocused) 3.dp else if (isPlayingThis || tileActive) 1.6.dp else 1.dp, tileBorder),
                            modifier = Modifier
                                .weight(1f)
                                .height(48.dp)
                                .let { m -> if (episodeClaimsFirst && rIdx == 0 && cIdx == 0) m.optionalFocusRequester(firstItemFocusRequester) else m }
                                .let { m ->
                                    if (cIdx == 0 && leftReturnFocusRequester != null) {
                                        m.focusProperties { left = leftReturnFocusRequester }
                                    } else m
                                }
                                .zIndex(if (tileActive) 2f else 0f)
                                .clip(RoundedCornerShape(10.dp))
                                .graphicsLayer {
                                    scaleX = tileScale
                                    scaleY = tileScale
                                }
                                .hoverable(interactionSource = tileInteraction)
                                .combinedClickable(
                                    interactionSource = tileInteraction,
                                    indication = LocalIndication.current,
                                    onClick = { onPlayFile(file) },
                                    onLongClick = { onInspectFile(file) }
                                )
                        ) {
                            Box(modifier = Modifier.fillMaxSize()) {
                                Text(
                                    text = epNum,
                                    color = if (tileFocused) TvFocusRingColor else if (isPlayingThis || tileActive) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                                    fontWeight = if (isPlayingThis || tileActive) FontWeight.Bold else FontWeight.Medium,
                                    fontSize = 15.sp,
                                    modifier = Modifier.align(Alignment.Center)
                                )
                                if (item.hasMultipleProviders) {
                                    Text(
                                        text = when {
                                            isBaiduFile -> "百"
                                            is115File -> "115"
                                            else -> "夸"
                                        },
                                        color = when {
                                            isBaiduFile -> Color(0xFF86EFAC)
                                            is115File -> Color(0xFF7DD3FC)
                                            else -> ObsidianColors.Amber.copy(alpha = 0.85f)
                                        },
                                        fontSize = 8.5.sp,
                                        fontWeight = FontWeight.Bold,
                                        modifier = Modifier
                                            .align(Alignment.BottomEnd)
                                            .padding(end = 4.dp, bottom = 2.dp)
                                    )
                                }
                            }
                        }
                    }
                    repeat(cols - rowFiles.size) {
                        Spacer(Modifier.weight(1f))
                    }
                }
            }
        }
    } else if (displayFiles.isNotEmpty()) {
        // Movie file version list (supports merged Quark + 115 versions)
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(
                text = if (item.hasMultipleProviders) "多网盘片源版本" else "视频文件",
                color = ObsidianColors.TextPrimary,
                style = MaterialTheme.typography.titleLarge
            )
            Spacer(Modifier.width(8.dp))
            Text("共 ${displayFiles.size} 个版本", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelMedium)
        }
        Spacer(Modifier.height(10.dp))
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            displayFiles.forEachIndexed { idx, file ->
                val is115File = file.provider.equals("115", ignoreCase = true)
                val isBaiduFile = file.provider.equals("baidu", ignoreCase = true)
                val rowInteraction = remember { MutableInteractionSource() }
                val rowHovered by rowInteraction.collectIsHoveredAsState()
                val rowFocused by rowInteraction.collectIsFocusedAsState()
                val rowPressed by rowInteraction.collectIsPressedAsState()
                val rowActive = rowHovered || rowFocused
                val rowScale by animateFloatAsState(
                    targetValue = when {
                        rowPressed -> 0.985f
                        rowActive -> 1.015f
                        else -> 1f
                    },
                    animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy),
                    label = "verScale"
                )
                val rowBorder by animateColorAsState(
                    targetValue = when {
                        rowFocused -> TvFocusRingColor
                        rowActive -> ObsidianColors.Amber.copy(alpha = 0.8f)
                        else -> ObsidianColors.BorderSubtle
                    },
                    animationSpec = tween(180),
                    label = "verBorder"
                )

                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = ObsidianColors.Surface,
                        border = BorderStroke(if (rowFocused) 3.dp else if (rowActive) 1.3.dp else 1.dp, rowBorder),
                        modifier = Modifier
                            .weight(1f)
                            .let { m -> if (!providerClaimsFirst && idx == 0) m.optionalFocusRequester(firstItemFocusRequester) else m }
                            .let { m ->
                                if (leftReturnFocusRequester != null) {
                                    m.focusProperties { left = leftReturnFocusRequester }
                                } else m
                            }
                            .zIndex(if (rowActive) 2f else 0f)
                            .clip(RoundedCornerShape(12.dp))
                            .graphicsLayer {
                                scaleX = rowScale
                                scaleY = rowScale
                            }
                            .hoverable(interactionSource = rowInteraction)
                            .combinedClickable(
                                interactionSource = rowInteraction,
                                indication = LocalIndication.current,
                                onClick = { onPlayFile(file) },
                                onLongClick = { onInspectFile(file) }
                            )
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(14.dp)
                        ) {
                            Icon(
                                Icons.Rounded.VideoFile,
                                null,
                                tint = when {
                                    isBaiduFile -> Color(0xFF34D399)
                                    is115File -> Color(0xFF38BDF8)
                                    else -> ObsidianColors.Amber
                                },
                                modifier = Modifier.size(24.dp)
                            )
                            Spacer(Modifier.width(12.dp))
                            Column(modifier = Modifier.weight(1f)) {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                                ) {
                                    if (item.hasMultipleProviders || is115File || isBaiduFile) {
                                        Box(
                                            modifier = Modifier
                                                .clip(RoundedCornerShape(5.dp))
                                                .background(
                                                    when {
                                                        isBaiduFile -> Color(0xFF0F2A1D)
                                                        is115File -> Color(0xFF102A43)
                                                        else -> ObsidianColors.AmberDim
                                                    }
                                                )
                                                .padding(horizontal = 6.dp, vertical = 1.dp)
                                        ) {
                                            Text(
                                                text = when {
                                                    isBaiduFile -> "百度"
                                                    is115File -> "115"
                                                    else -> "夸克"
                                                },
                                                color = when {
                                                    isBaiduFile -> Color(0xFF86EFAC)
                                                    is115File -> Color(0xFF7DD3FC)
                                                    else -> ObsidianColors.AmberBright
                                                },
                                                fontSize = 10.sp,
                                                fontWeight = FontWeight.Bold
                                            )
                                        }
                                    }
                                    Text(
                                        text = file.name,
                                        color = if (rowFocused) TvFocusRingColor else if (rowActive) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                                        style = MaterialTheme.typography.bodyMedium,
                                        maxLines = 2,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.weight(1f, fill = false)
                                    )
                                }
                                Spacer(Modifier.height(2.dp))
                                Text(
                                    text = listOfNotNull(
                                        file.quality.label.ifBlank { null },
                                        formatFileSize(file.size).ifBlank { null }
                                    ).joinToString(" · "),
                                    color = ObsidianColors.TextMuted,
                                    style = MaterialTheme.typography.labelSmall,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                            Spacer(Modifier.width(8.dp))
                            Icon(Icons.Rounded.PlayArrow, null, tint = ObsidianColors.Amber)
                        }
                    }
                    IconButton(
                        onClick = { onInspectFile(file) },
                        modifier = Modifier.tvFocusHighlight(CircleShape)
                    ) {
                        Icon(Icons.Rounded.Info, contentDescription = "文件详情", tint = ObsidianColors.TextSecondary, modifier = Modifier.size(20.dp))
                    }
                }
            }
        }
    }

    if (item.subtitles.isNotEmpty()) {
        Spacer(Modifier.height(20.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Rounded.Subtitles, null, tint = ObsidianColors.Success, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(6.dp))
            Text("已自动关联云端外挂字幕 (${item.subtitles.size})", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
        }
        Spacer(Modifier.height(8.dp))
        Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
            item.subtitles.take(5).forEach { sub ->
                Text(
                    text = "• ${sub.name}",
                    color = ObsidianColors.TextSecondary,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
            if (item.subtitles.size > 5) {
                Text(
                    text = "… 还有 ${item.subtitles.size - 5} 条备用字幕（播放时可在字幕菜单切换）",
                    color = ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.labelSmall
                )
            }
        }
    }
}

/* ==================== File Detail Viewer Dialog ==================== */

@Composable
private fun FileInspectDialog(
    item: MediaItem,
    file: MediaFile,
    onDismiss: () -> Unit,
    onPlay: () -> Unit,
    onPlayExternal: () -> Unit
) {
    val clipboard = LocalClipboardManager.current
    var copied by remember { mutableStateOf(false) }

    Dialog(onDismissRequest = onDismiss) {
        Surface(
            shape = RoundedCornerShape(18.dp),
            color = ObsidianColors.Surface,
            border = BorderStroke(1.dp, ObsidianColors.Border),
            modifier = Modifier.fillMaxWidth()
        ) {
            Column(
                modifier = Modifier
                    .padding(20.dp)
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text("视频文件详情", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleLarge)
                Text(file.name, color = ObsidianColors.AmberBright, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold)
                val pathStr = file.path.ifBlank { item.sourcePath }.ifBlank { "/" }
                Text("网盘路径：$pathStr", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
                val provStr = when {
                    file.provider.equals("115", true) -> "115 网盘"
                    file.provider.equals("baidu", true) -> "百度网盘"
                    else -> "夸克网盘"
                }
                val metaParts = listOfNotNull(
                    provStr,
                    file.ext.uppercase().ifBlank { null },
                    formatFileSize(file.size).ifBlank { null },
                    file.quality.label.ifBlank { null }
                ).joinToString(" · ")
                Text("规格：$metaParts", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelMedium)

                Spacer(Modifier.height(6.dp))
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    OutlinedButton(
                        onClick = {
                            clipboard.setText(AnnotatedString(file.name))
                            copied = true
                        },
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Border),
                        contentPadding = PaddingValues(horizontal = 6.dp, vertical = 10.dp),
                        modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.ContentCopy, null, modifier = Modifier.size(15.dp), tint = ObsidianColors.TextPrimary)
                        Spacer(Modifier.width(3.dp))
                        Text(if (copied) "已复制" else "复制名", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false, fontSize = 12.sp)
                    }
                    OutlinedButton(
                        onClick = onPlayExternal,
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.5f)),
                        contentPadding = PaddingValues(horizontal = 6.dp, vertical = 10.dp),
                        modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text("外部播", color = ObsidianColors.AmberBright, maxLines = 1, softWrap = false, fontSize = 12.sp)
                    }
                    Button(
                        onClick = onPlay,
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 6.dp, vertical = 10.dp),
                        modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text("播放", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, fontSize = 12.sp)
                    }
                }
            }
        }
    }
}

/* ==================== Manual Poster / Metadata Rematch Dialog ==================== */

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun MetadataRematchDialog(
    item: MediaItem,
    store: AppStore,
    metadataService: MetadataService,
    isTv: Boolean = false,
    onDismiss: () -> Unit,
    onApplied: (MediaItem) -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var dismissRequested by remember { mutableStateOf(false) }
    var query by remember { mutableStateOf(item.title) }
    var yearText by remember { mutableStateOf(item.year?.toString().orEmpty()) }
    var kind by remember { mutableStateOf(item.kind.ifBlank { "movie" }) }
    var category by remember { mutableStateOf(item.category.ifBlank { if (kind == "tv") "tv" else "movie" }) }
    var introText by remember { mutableStateOf(item.meta?.intro.orEmpty()) }
    var posterUrlText by remember { mutableStateOf(item.coverRemote) }
    var importedLocalPath by remember { mutableStateOf("") }
    var manualMsg by remember { mutableStateOf("") }
    var searching by remember { mutableStateOf(false) }
    var searchSeq by remember { mutableIntStateOf(0) }
    var savingCustom by remember { mutableStateOf(false) }
    var applyingId by remember { mutableStateOf<String?>(null) }
    var results by remember { mutableStateOf<List<MetaSearchResult>>(emptyList()) }

    val imagePicker = rememberLauncherForActivityResult(ActivityResultContracts.GetContent()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        runCatching {
            val bytes = context.contentResolver.openInputStream(uri)?.use { it.readBytes() }
                ?: error("无法读取图片文件")
            require(bytes.size >= 500 && MetadataService.isValidImageHeader(bytes)) { "请选择有效的 JPG / PNG / WebP 图片" }
            store.coverDir.mkdirs()
            val dest = File(store.coverDir, "custom_${AppStore.sha1Short(item.id, 12)}.jpg")
            dest.writeBytes(bytes)
            importedLocalPath = dest.absolutePath
            manualMsg = "已导入本地海报图片"
        }.onFailure {
            manualMsg = "导入失败：${it.message ?: "请检查文件格式"}"
        }
    }

    fun doSearch() {
        val q = query.trim()
        val seq = ++searchSeq
        if (q.isEmpty()) {
            results = emptyList()
            searching = false
            return
        }
        searching = true
        scope.launch {
            val matches = runCatching { metadataService.search(q) }.getOrDefault(emptyList())
            if (seq != searchSeq) return@launch
            results = matches
            searching = false
        }
    }

    LaunchedEffect(Unit) { doSearch() }

    Dialog(
        onDismissRequest = { dismissRequested = true },
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        val focusManager = LocalFocusManager.current
        val keyboardController = LocalSoftwareKeyboardController.current
        val view = LocalView.current
        fun finishInput() {
            if (!isTv) focusManager.clearFocus(force = true)
            keyboardController?.hide()
            hideSoftKeyboard(view, clearViewFocus = false)
        }
        DisposableEffect(view, isTv) {
            onDispose { finishInput() }
        }
        LaunchedEffect(dismissRequested) {
            if (dismissRequested) {
                finishInput()
                onDismiss()
            }
        }

        fun submit(resultId: String? = null, update: suspend () -> MediaItem) {
            if (savingCustom || applyingId != null || dismissRequested) return
            savingCustom = resultId == null
            applyingId = resultId
            finishInput()
            scope.launch {
                val updated = try {
                    update()
                } catch (e: CancellationException) {
                    throw e
                } catch (e: Exception) {
                    manualMsg = "保存失败：${e.message ?: "请稍后重试"}"
                    savingCustom = false
                    applyingId = null
                    return@launch
                }
                onApplied(updated)
            }
        }
        val canSubmit = !savingCustom && applyingId == null
        Surface(
            shape = RoundedCornerShape(20.dp),
            color = ObsidianColors.Surface,
            border = BorderStroke(1.dp, ObsidianColors.Border),
            modifier = Modifier
                .padding(16.dp)
                .widthIn(max = 580.dp)
                .fillMaxWidth()
                .heightIn(max = 690.dp)
        ) {
            val scrollState = rememberScrollState()
            val formModifier = Modifier.verticalScroll(scrollState)
            Column(modifier = formModifier.padding(if (isTv) 14.dp else 18.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text("编辑片名 / 手动识别", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleLarge)
                        Text(
                            text = "仅修改本机片库并永久锁定，绝不改动网盘原文件名（防和谐）",
                            color = ObsidianColors.TextMuted,
                            style = MaterialTheme.typography.labelSmall
                        )
                    }
                    IconButton(
                        onClick = { dismissRequested = true },
                        modifier = Modifier.tvFocusHighlight(CircleShape)
                    ) {
                        Icon(Icons.Rounded.Close, "关闭", tint = ObsidianColors.TextSecondary)
                    }
                }
                Spacer(Modifier.height(if (isTv) 6.dp else 10.dp))

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    OutlinedTextField(
                        value = query,
                        onValueChange = { query = it },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
                        keyboardActions = KeyboardActions(onSearch = {
                            finishInput()
                            doSearch()
                        }),
                        label = { Text("本地片名 / 搜索词") },
                        placeholder = { Text("输入正确片名或英文原名…") },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = TvFocusRingColor,
                            unfocusedBorderColor = ObsidianColors.Border,
                            focusedTextColor = ObsidianColors.TextPrimary,
                            unfocusedTextColor = ObsidianColors.TextPrimary
                        ),
                        modifier = Modifier.weight(1f).tvFieldKeyNav(focusManager)
                    )
                    OutlinedTextField(
                        value = yearText,
                        onValueChange = { if (it.length <= 4) yearText = it.filter { ch -> ch.isDigit() } },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
                        keyboardActions = KeyboardActions(onDone = { finishInput() }),
                        label = { Text("年份") },
                        placeholder = { Text("可选") },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = TvFocusRingColor,
                            unfocusedBorderColor = ObsidianColors.Border,
                            focusedTextColor = ObsidianColors.TextPrimary,
                            unfocusedTextColor = ObsidianColors.TextPrimary
                        ),
                        modifier = Modifier.width(88.dp).tvFieldKeyNav(focusManager)
                    )
                }

                Spacer(Modifier.height(8.dp))
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    FilterChip(
                        selected = kind == "movie",
                        onClick = { kind = "movie" },
                        label = { Text("电影") },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = ObsidianColors.AmberDim,
                            selectedLabelColor = ObsidianColors.AmberBright,
                            containerColor = ObsidianColors.Card,
                            labelColor = ObsidianColors.TextSecondary
                        )
                    )
                    FilterChip(
                        selected = kind == "tv",
                        onClick = { kind = "tv" },
                        label = { Text("剧集") },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = ObsidianColors.AmberDim,
                            selectedLabelColor = ObsidianColors.AmberBright,
                            containerColor = ObsidianColors.Card,
                            labelColor = ObsidianColors.TextSecondary
                        )
                    )
                    OutlinedButton(
                        enabled = query.isNotBlank() && canSubmit,
                        onClick = {
                            submit {
                                val newTitle = query.trim()
                                val newYear = yearText.toIntOrNull()?.takeIf { it in 1900..2099 }
                                val urlTrim = posterUrlText.trim()
                                var coverLocalResolved = importedLocalPath.ifBlank { item.coverLocal }
                                if (importedLocalPath.isBlank() && urlTrim.isNotEmpty() && urlTrim != item.coverRemote) {
                                    val dl = metadataService.downloadCover("custom_${AppStore.sha1Short(item.id, 10)}", urlTrim)
                                    if (dl.isNotBlank()) coverLocalResolved = dl
                                }
                                val baseMeta = item.meta ?: MediaMeta(
                                    doubanId = "custom_${AppStore.sha1Short(item.id, 10)}",
                                    isTv = kind == "tv",
                                    source = "manual"
                                )
                                val nextMeta = baseMeta.copy(
                                    title = newTitle,
                                    isTv = kind == "tv",
                                    year = newYear ?: baseMeta.year ?: item.year,
                                    intro = introText.trim(),
                                    coverUrl = urlTrim.ifBlank { baseMeta.coverUrl },
                                    coverLocal = coverLocalResolved
                                )
                                item.copy(
                                    title = newTitle,
                                    year = newYear ?: item.year,
                                    kind = kind,
                                    category = category.ifBlank { if (kind == "tv") "tv" else "movie" },
                                    coverLocal = coverLocalResolved,
                                    coverRemote = urlTrim.ifBlank { item.coverRemote },
                                    meta = nextMeta,
                                    manualLocked = true,
                                    updatedAt = System.currentTimeMillis()
                                )
                            }
                        },
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.65f)),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text(if (savingCustom) "保存中…" else "保存自定义并锁定", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelLarge)
                    }
                    Button(
                        onClick = {
                            finishInput()
                            doSearch()
                        },
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.Search, null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("搜海报", fontWeight = FontWeight.Bold)
                    }
                }

                Spacer(Modifier.height(6.dp))
                FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    val catOpts = listOf("movie" to "电影", "tv" to "剧集", "anime" to "动漫", "documentary" to "纪录片", "variety" to "综艺")
                    catOpts.forEach { (ck, cl) ->
                        FilterChip(
                            selected = category == ck,
                            onClick = { category = ck },
                            label = { Text(cl, style = MaterialTheme.typography.labelSmall) },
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

                Spacer(Modifier.height(6.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    OutlinedTextField(
                        value = posterUrlText,
                        onValueChange = { posterUrlText = it },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
                        keyboardActions = KeyboardActions(onDone = { finishInput() }),
                        label = { Text("自定义海报 URL") },
                        placeholder = { Text("粘贴图片链接或点击右侧导入本地图") },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = TvFocusRingColor,
                            unfocusedBorderColor = ObsidianColors.Border,
                            focusedTextColor = ObsidianColors.TextPrimary,
                            unfocusedTextColor = ObsidianColors.TextPrimary
                        ),
                        modifier = Modifier.weight(1f).tvFieldKeyNav(focusManager)
                    )
                    OutlinedButton(
                        onClick = {
                            runCatching { imagePicker.launch("image/*") }
                                .onFailure { manualMsg = "当前设备不支持本地图库选择，请直接粘贴海报 URL" }
                        },
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Border),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.Image, null, tint = ObsidianColors.Amber, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("导入海报", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.labelMedium)
                    }
                }
                OutlinedTextField(
                    value = introText,
                    onValueChange = { introText = it },
                    maxLines = 2,
                    label = { Text("简介（手动补充）") },
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedBorderColor = TvFocusRingColor,
                        unfocusedBorderColor = ObsidianColors.Border,
                        focusedTextColor = ObsidianColors.TextPrimary,
                        unfocusedTextColor = ObsidianColors.TextPrimary
                    ),
                    modifier = Modifier.fillMaxWidth().padding(top = 6.dp).tvFieldKeyNav(focusManager)
                )
                if (manualMsg.isNotBlank()) {
                    Text(manualMsg, color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelSmall, modifier = Modifier.padding(top = 4.dp))
                }

                if (item.manualLocked) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier.padding(top = 4.dp)
                    ) {
                        Text(
                            text = "当前已锁定手动识别结果，重新同步不会被覆盖",
                            color = ObsidianColors.AmberBright,
                            style = MaterialTheme.typography.labelSmall,
                            modifier = Modifier.weight(1f)
                        )
                        OutlinedButton(
                            enabled = canSubmit,
                            onClick = {
                                submit { item.copy(manualLocked = false, updatedAt = System.currentTimeMillis()) }
                            },
                            shape = RoundedCornerShape(8.dp),
                            border = BorderStroke(1.dp, ObsidianColors.Border),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp),
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                        ) {
                            Text("解除锁定", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelSmall)
                        }
                    }
                }

                Spacer(Modifier.height(if (isTv) 6.dp else 10.dp))
                when {
                    searching -> {
                        Box(modifier = Modifier.fillMaxWidth().height(200.dp), contentAlignment = Alignment.Center) {
                            CircularProgressIndicator(color = ObsidianColors.Amber)
                        }
                    }
                    results.isEmpty() -> {
                        Box(modifier = Modifier.fillMaxWidth().height(120.dp), contentAlignment = Alignment.Center) {
                            Text("未找到海报结果，可精简片名重试，或点击「保存自定义并锁定」", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.bodySmall)
                        }
                    }
                    else -> {
                        Column(
                            verticalArrangement = Arrangement.spacedBy(10.dp),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            results.take(15).forEach { r ->
                                val isApplying = applyingId == r.id
                                Surface(
                                    enabled = canSubmit,
                                    onClick = {
                                        submit(r.id) {
                                            val base = item.copy(kind = kind, category = category, manualLocked = true)
                                            metadataService.applySearchResult(base, r)
                                                .copy(
                                                    kind = kind,
                                                    category = category.ifBlank { if (kind == "tv") "tv" else "movie" },
                                                    manualLocked = true
                                                )
                                        }
                                    },
                                    shape = RoundedCornerShape(12.dp),
                                    color = ObsidianColors.Card,
                                    border = BorderStroke(1.dp, ObsidianColors.BorderSubtle),
                                    modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.015f)
                                ) {
                                    Row(
                                        verticalAlignment = Alignment.CenterVertically,
                                        modifier = Modifier.padding(10.dp)
                                    ) {
                                        AsyncImage(
                                            model = r.img,
                                            contentDescription = r.title,
                                            contentScale = ContentScale.Crop,
                                            modifier = Modifier
                                                .width(56.dp)
                                                .height(82.dp)
                                                .clip(RoundedCornerShape(8.dp))
                                                .background(ObsidianColors.SurfaceElevated)
                                        )
                                        Spacer(Modifier.width(12.dp))
                                        Column(modifier = Modifier.weight(1f)) {
                                            Text(r.title, color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                            val metaLine = listOfNotNull(
                                                r.year?.toString(),
                                                if (r.rating > 0.1) "★ ${String.format("%.1f", r.rating)}" else null,
                                                if (r.isTv) "剧集" else "电影",
                                                r.source.uppercase()
                                            ).joinToString(" · ")
                                            Text(metaLine, color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelMedium)
                                            if (r.genres.isNotEmpty() || r.actors.isNotEmpty()) {
                                                Text(
                                                    text = (r.genres.take(3) + r.actors.take(3)).joinToString(" / "),
                                                    color = ObsidianColors.TextMuted,
                                                    style = MaterialTheme.typography.labelSmall,
                                                    maxLines = 2,
                                                    overflow = TextOverflow.Ellipsis
                                                )
                                            }
                                        }
                                        if (isApplying) {
                                            CircularProgressIndicator(
                                                color = ObsidianColors.Amber,
                                                strokeWidth = 2.dp,
                                                modifier = Modifier.size(20.dp)
                                            )
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
