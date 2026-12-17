package com.quarkbox.app.ui.components

import android.graphics.Bitmap
import android.graphics.Color as AndroidColor
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.hoverable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.interaction.collectIsHoveredAsState
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.CloudDone
import androidx.compose.material.icons.rounded.DragIndicator
import androidx.compose.material.icons.rounded.FolderOpen
import androidx.compose.material.icons.rounded.Info
import androidx.compose.material.icons.rounded.Movie
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Star
import androidx.compose.material.icons.rounded.Sync
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.draw.scale
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusProperties
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.zIndex
import coil.compose.SubcomposeAsyncImage
import com.google.zxing.BarcodeFormat
import com.google.zxing.EncodeHintType
import com.google.zxing.qrcode.QRCodeWriter
import com.quarkbox.app.data.AppStore
import com.quarkbox.app.data.MediaItem
import com.quarkbox.app.data.MovieCollection
import com.quarkbox.app.data.ScanProgressState
import com.quarkbox.app.data.WatchProgress
import com.quarkbox.app.data.formatDurationMs
import com.quarkbox.app.ui.theme.AdaptiveLayout
import com.quarkbox.app.ui.theme.ObsidianColors
import com.quarkbox.app.ui.theme.ScreenSizeClass
import kotlinx.coroutines.delay
import kotlin.math.abs

@Composable
fun PosterArtwork(
    item: MediaItem,
    store: AppStore,
    modifier: Modifier = Modifier,
    contentScale: ContentScale = ContentScale.Crop,
    compact: Boolean = false
) {
    val model = remember(item.coverLocal, item.coverRemote, item.meta?.coverLocal, item.meta?.coverUrl) {
        store.resolveCoverModel(item)
    }
    if (model != null) {
        SubcomposeAsyncImage(
            model = model,
            contentDescription = item.title,
            contentScale = contentScale,
            modifier = modifier,
            loading = { FallbackPosterArt(title = item.title, year = item.year, modifier = Modifier.fillMaxSize(), compact = compact) },
            error = { FallbackPosterArt(title = item.title, year = item.year, modifier = Modifier.fillMaxSize(), compact = compact) }
        )
    } else {
        FallbackPosterArt(title = item.title, year = item.year, modifier = modifier, compact = compact)
    }
}

@Composable
fun FallbackPosterArt(
    title: String,
    year: Int?,
    modifier: Modifier = Modifier,
    compact: Boolean = false
) {
    val palette = remember(title) {
        val h = abs(title.hashCode())
        val pairs = listOf(
            Color(0xFF1F2937) to Color(0xFF0F172A),
            Color(0xFF2D1F37) to Color(0xFF13111E),
            Color(0xFF1E2D2F) to Color(0xFF0E1618),
            Color(0xFF332417) to Color(0xFF16110D),
            Color(0xFF1C2538) to Color(0xFF0D111A)
        )
        pairs[h % pairs.size]
    }
    Box(
        modifier = modifier.background(Brush.verticalGradient(listOf(palette.first, palette.second))),
        contentAlignment = Alignment.Center
    ) {
        if (!compact) {
            Column(
                horizontalAlignment = Alignment.CenterHorizontally,
                modifier = Modifier.padding(12.dp)
            ) {
                Icon(
                    imageVector = Icons.Rounded.Movie,
                    contentDescription = null,
                    tint = ObsidianColors.Amber.copy(alpha = 0.55f),
                    modifier = Modifier.size(30.dp)
                )
                Spacer(Modifier.height(8.dp))
                Text(
                    text = title,
                    color = ObsidianColors.TextPrimary.copy(alpha = 0.85f),
                    style = MaterialTheme.typography.labelLarge,
                    maxLines = 3,
                    overflow = TextOverflow.Ellipsis
                )
                if (year != null) {
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = year.toString(),
                        color = ObsidianColors.TextMuted,
                        style = MaterialTheme.typography.labelSmall
                    )
                }
            }
        }
    }
}

@Composable
fun CollectionPosterCard(
    collection: MovieCollection,
    store: AppStore,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val hovered by interaction.collectIsHoveredAsState()
    val focused by interaction.collectIsFocusedAsState()
    val active = hovered || focused

    val cardScale by animateFloatAsState(
        targetValue = when {
            pressed -> 0.955f
            active -> 1.045f
            else -> 1f
        },
        animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy, stiffness = Spring.StiffnessMediumLow),
        label = "colScale"
    )
    val liftPx by animateFloatAsState(
        targetValue = if (active && !pressed) -10f else 0f,
        animationSpec = spring(dampingRatio = Spring.DampingRatioNoBouncy, stiffness = Spring.StiffnessMediumLow),
        label = "colLift"
    )
    val borderColor by animateColorAsState(
        targetValue = when {
            focused -> TvFocusRingColor
            active -> ObsidianColors.AmberBright
            else -> ObsidianColors.Amber.copy(alpha = 0.55f)
        },
        animationSpec = tween(220),
        label = "colBorder"
    )

    Column(
        modifier = modifier
            .zIndex(if (active) 2f else 0f)
            .graphicsLayer {
                scaleX = cardScale
                scaleY = cardScale
                translationY = liftPx
            }
            .hoverable(interactionSource = interaction)
            .clickable(interactionSource = interaction, indication = null, onClick = onClick)
    ) {
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .aspectRatio(2f / 3f)
        ) {
            // Subtle stacked box-set deck cue kept inside the shared 2:3 bounds so row baselines stay aligned
            Box(
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .fillMaxWidth(0.84f)
                    .height(4.dp)
                    .clip(RoundedCornerShape(topStart = 8.dp, topEnd = 8.dp))
                    .background(ObsidianColors.Amber.copy(alpha = 0.28f))
            )
            Box(
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .padding(top = 3.dp)
                    .fillMaxWidth(0.92f)
                    .height(4.dp)
                    .clip(RoundedCornerShape(topStart = 8.dp, topEnd = 8.dp))
                    .background(ObsidianColors.Amber.copy(alpha = 0.48f))
            )

            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(top = 6.dp)
                    .shadow(
                        elevation = if (active) 14.dp else 4.dp,
                        shape = RoundedCornerShape(12.dp),
                        ambientColor = ObsidianColors.Amber.copy(alpha = 0.45f),
                        spotColor = ObsidianColors.Amber.copy(alpha = 0.55f)
                    )
                    .clip(RoundedCornerShape(12.dp))
                    .background(ObsidianColors.Card)
                    .border(if (focused) 3.dp else if (active) 2.dp else 1.2.dp, borderColor, RoundedCornerShape(12.dp))
            ) {
                val cover = collection.coverItem
                if (cover != null) {
                    PosterArtwork(item = cover, store = store, modifier = Modifier.fillMaxSize())
                } else {
                    FallbackPosterArt(title = collection.title, year = null, modifier = Modifier.fillMaxSize())
                }

                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(64.dp)
                        .align(Alignment.BottomCenter)
                        .background(Brush.verticalGradient(listOf(Color.Transparent, Color(0xCC08090C))))
                )

                // Top-left Amber Collection Badge (compact padding so 3-col phone cards don't collide with rating)
                Box(
                    modifier = Modifier
                        .align(Alignment.TopStart)
                        .padding(5.dp)
                        .clip(RoundedCornerShape(5.dp))
                        .background(ObsidianColors.Amber)
                        .padding(horizontal = 5.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = "合集·${collection.items.size}部",
                        color = ObsidianColors.OnAmber,
                        fontSize = 9.sp,
                        fontWeight = FontWeight.ExtraBold,
                        maxLines = 1
                    )
                }

                if (collection.bestRating > 0.1) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier
                            .align(Alignment.TopEnd)
                            .padding(5.dp)
                            .clip(RoundedCornerShape(5.dp))
                            .background(Color(0xCC090B10))
                            .padding(horizontal = 4.dp, vertical = 2.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Star,
                            contentDescription = null,
                            tint = ObsidianColors.Amber,
                            modifier = Modifier.size(10.dp)
                        )
                        Spacer(Modifier.width(2.dp))
                        Text(
                            text = String.format("%.1f", collection.bestRating),
                            color = ObsidianColors.AmberBright,
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1
                        )
                    }
                }
            }
        }

        Spacer(Modifier.height(7.dp))
        Text(
            text = collection.title,
            color = if (active) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
            style = MaterialTheme.typography.titleMedium.copy(fontSize = 13.5.sp),
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
        Text(
            text = collection.yearSpan.ifBlank { "电影系列" },
            color = ObsidianColors.Amber,
            style = MaterialTheme.typography.labelSmall,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun PosterCard(
    item: MediaItem,
    store: AppStore,
    progress: WatchProgress?,
    onClick: () -> Unit,
    onLongClick: (() -> Unit)? = null,
    modifier: Modifier = Modifier,
    clickEnabled: Boolean = true,
    designModeHint: Boolean = false
) {
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val hovered by interaction.collectIsHoveredAsState()
    val focused by interaction.collectIsFocusedAsState()
    val active = hovered || focused

    val cardScale by animateFloatAsState(
        targetValue = when {
            pressed -> 0.955f
            active -> 1.045f
            else -> 1f
        },
        animationSpec = spring(
            dampingRatio = Spring.DampingRatioMediumBouncy,
            stiffness = Spring.StiffnessMediumLow
        ),
        label = "cardScale"
    )
    val liftPx by animateFloatAsState(
        targetValue = if (active && !pressed) -10f else 0f,
        animationSpec = spring(
            dampingRatio = Spring.DampingRatioNoBouncy,
            stiffness = Spring.StiffnessMediumLow
        ),
        label = "cardLift"
    )
    val artScale by animateFloatAsState(
        targetValue = if (active && !pressed) 1.08f else 1f,
        animationSpec = tween(durationMillis = 360, easing = FastOutSlowInEasing),
        label = "artScale"
    )
    val playReveal by animateFloatAsState(
        targetValue = if (active) 1f else 0f,
        animationSpec = tween(durationMillis = 220, easing = FastOutSlowInEasing),
        label = "playReveal"
    )
    val sheenSweep by animateFloatAsState(
        targetValue = if (active) 1.45f else -0.55f,
        animationSpec = tween(durationMillis = if (active) 560 else 180, easing = FastOutSlowInEasing),
        label = "sheenSweep"
    )
    val borderColor by animateColorAsState(
        targetValue = when {
            focused -> TvFocusRingColor
            designModeHint -> ObsidianColors.Amber.copy(alpha = 0.78f)
            active -> ObsidianColors.Amber.copy(alpha = 0.92f)
            else -> ObsidianColors.Border.copy(alpha = 0.65f)
        },
        animationSpec = tween(220),
        label = "cardBorder"
    )
    val borderWidth by animateDpAsState(
        targetValue = when {
            focused -> 3.dp
            designModeHint -> 1.5.dp
            active -> 1.8.dp
            else -> 1.dp
        },
        animationSpec = tween(200),
        label = "cardBorderW"
    )
    val cardElevation by animateDpAsState(
        targetValue = if (active && !pressed) 14.dp else 2.dp,
        animationSpec = tween(240),
        label = "cardShadow"
    )
    val titleColor by animateColorAsState(
        targetValue = if (focused) TvFocusRingColor else if (active) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
        animationSpec = tween(200),
        label = "titleTint"
    )

    Column(
        modifier = modifier
            .zIndex(if (active) 2f else 0f)
            .graphicsLayer {
                scaleX = cardScale
                scaleY = cardScale
                translationY = liftPx
            }
            .hoverable(interactionSource = interaction)
            .then(
                if (clickEnabled) {
                    Modifier.combinedClickable(
                        interactionSource = interaction,
                        indication = null,
                        onClick = onClick,
                        onLongClick = onLongClick
                    )
                } else {
                    Modifier
                }
            )
    ) {
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .aspectRatio(2f / 3f)
                .shadow(
                    elevation = cardElevation,
                    shape = RoundedCornerShape(12.dp),
                    ambientColor = if (active) ObsidianColors.Amber.copy(alpha = 0.45f) else Color.Black,
                    spotColor = if (active) ObsidianColors.Amber.copy(alpha = 0.55f) else Color.Black
                )
                .clip(RoundedCornerShape(12.dp))
                .background(ObsidianColors.Card)
                .border(borderWidth, borderColor, RoundedCornerShape(12.dp))
        ) {
            PosterArtwork(
                item = item,
                store = store,
                modifier = Modifier
                    .fillMaxSize()
                    .graphicsLayer {
                        scaleX = artScale
                        scaleY = artScale
                    }
                    .drawWithContent {
                        drawContent()
                        if (sheenSweep > -0.4f && sheenSweep < 1.35f) {
                            val cx = size.width * sheenSweep
                            val stripeW = size.width * 0.48f
                            drawRect(
                                brush = Brush.linearGradient(
                                    colors = listOf(
                                        Color.Transparent,
                                        Color(0x28FFF6DC),
                                        Color(0x14F59E0B),
                                        Color.Transparent
                                    ),
                                    start = Offset(cx - stripeW, 0f),
                                    end = Offset(cx + stripeW * 0.6f, size.height)
                                )
                            )
                        }
                    }
            )

            // Subtle bottom vignette for badge legibility (deepens gently on hover/focus)
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(if (active) 76.dp else 54.dp)
                    .align(Alignment.BottomCenter)
                    .background(
                        Brush.verticalGradient(
                            listOf(
                                Color.Transparent,
                                Color(if (active) 0xE606070A else 0xCC06070A)
                            )
                        )
                    )
            )

            // Center Play FAB reveal on hover / focus (only when real cover art is present so fallback title text stays legible)
            val hasCover = remember(item.coverLocal, item.coverRemote, item.meta?.coverLocal, item.meta?.coverUrl) {
                store.resolveCoverModel(item) != null
            }
            if (hasCover && playReveal > 0.02f && !designModeHint) {
                Box(
                    modifier = Modifier
                        .align(Alignment.Center)
                        .graphicsLayer {
                            alpha = playReveal
                            val s = 0.72f + 0.28f * playReveal
                            scaleX = s
                            scaleY = s
                        }
                        .size(44.dp)
                        .shadow(10.dp, CircleShape, spotColor = ObsidianColors.Amber)
                        .clip(CircleShape)
                        .background(ObsidianColors.Amber.copy(alpha = 0.94f)),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Rounded.PlayArrow,
                        contentDescription = "播放",
                        tint = ObsidianColors.OnAmber,
                        modifier = Modifier.size(26.dp)
                    )
                }
            }

            if (designModeHint) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .align(Alignment.Center)
                        .clip(RoundedCornerShape(8.dp))
                        .background(Color(0xCF0C0E14))
                        .border(1.dp, ObsidianColors.Amber.copy(alpha = 0.8f), RoundedCornerShape(8.dp))
                        .padding(horizontal = 7.dp, vertical = 4.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.DragIndicator,
                        contentDescription = null,
                        tint = ObsidianColors.AmberBright,
                        modifier = Modifier.size(13.dp)
                    )
                    Spacer(Modifier.width(2.dp))
                    Text(
                        text = if (clickEnabled) "点选归类" else "拖入 / 点选",
                        color = ObsidianColors.AmberBright,
                        fontSize = 9.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }
            }

            // Top-left quality badge (4K / 2K / HDR)
            val qLabel = when {
                item.has4K && item.hasHdr -> "4K HDR"
                item.has4K -> "4K"
                item.bestQuality.resolution.isNotBlank() -> item.bestQuality.resolution
                else -> ""
            }
            if (qLabel.isNotBlank()) {
                Box(
                    modifier = Modifier
                        .align(Alignment.TopStart)
                        .padding(5.dp)
                        .clip(RoundedCornerShape(5.dp))
                        .background(
                            if (item.has4K) ObsidianColors.Amber.copy(alpha = 0.92f)
                            else Color(0xB8111319)
                        )
                        .padding(horizontal = 5.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = qLabel,
                        color = if (item.has4K) ObsidianColors.OnAmber else ObsidianColors.TextPrimary,
                        fontSize = 8.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }
            }

            // Top-right Douban rating
            if (item.rating > 0.1) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .align(Alignment.TopEnd)
                        .padding(5.dp)
                        .clip(RoundedCornerShape(5.dp))
                        .background(Color(0xC2090B10))
                        .padding(horizontal = 4.dp, vertical = 2.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Star,
                        contentDescription = null,
                        tint = ObsidianColors.Amber,
                        modifier = Modifier.size(10.dp)
                    )
                    Spacer(Modifier.width(2.dp))
                    Text(
                        text = String.format("%.1f", item.rating),
                        color = ObsidianColors.AmberBright,
                        fontSize = 9.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                }
            }

            // Bottom-left TV episode count (uses distinctEpisodeCount for merged dual-cloud series)
            val epCount = item.distinctEpisodeCount
            if (item.isTv && epCount > 1) {
                Box(
                    modifier = Modifier
                        .align(Alignment.BottomStart)
                        .padding(horizontal = 5.dp, vertical = 6.dp)
                        .clip(RoundedCornerShape(5.dp))
                        .background(Color(0xC2090B10))
                        .padding(horizontal = 4.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = "全${epCount}集",
                        color = ObsidianColors.TextPrimary,
                        fontSize = 8.5.sp,
                        fontWeight = FontWeight.Medium,
                        maxLines = 1
                    )
                }
            }

            // Bottom-right multi-cloud / provider badge (bounded width for 3-col compact cards)
            val rawBadge = item.providerBadgeLabel
            val provBadge = if (item.hasMultipleProviders && rawBadge.length > 7) "多源" else rawBadge
            if (provBadge.isNotBlank()) {
                val isDual = item.hasMultipleProviders
                Box(
                    modifier = Modifier
                        .align(Alignment.BottomEnd)
                        .padding(horizontal = 5.dp, vertical = 6.dp)
                        .widthIn(max = 56.dp)
                        .clip(RoundedCornerShape(5.dp))
                        .background(if (isDual) Color(0xDC2A1F0B) else Color(0xCC0D1B2E))
                        .border(
                            0.8.dp,
                            if (isDual) ObsidianColors.Amber.copy(alpha = 0.65f) else Color(0xFF38BDF8).copy(alpha = 0.55f),
                            RoundedCornerShape(5.dp)
                        )
                        .padding(horizontal = 4.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = provBadge,
                        color = if (isDual) ObsidianColors.AmberBright else Color(0xFF7DD3FC),
                        fontSize = 8.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            }

            // Bottom watch progress bar
            if (progress != null && progress.fraction > 0.02f && !progress.isCompleted) {
                Box(
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .fillMaxWidth()
                        .height(3.dp)
                        .background(Color(0x66FFFFFF))
                ) {
                    Box(
                        modifier = Modifier
                            .fillMaxHeight()
                            .fillMaxWidth(progress.fraction)
                            .background(ObsidianColors.Amber)
                    )
                }
            }
        }

        Spacer(Modifier.height(7.dp))
        Text(
            text = item.title,
            color = titleColor,
            style = MaterialTheme.typography.titleMedium.copy(fontSize = 13.5.sp),
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
        val sub = buildList {
            if (item.year != null) add(item.year.toString())
            item.meta?.genres?.firstOrNull()?.let { add(it) }
            if (item.isTv && item.meta?.genres.isNullOrEmpty()) add("剧集")
        }.joinToString(" · ")
        Text(
            text = sub.ifBlank { " " },
            color = ObsidianColors.TextMuted,
            style = MaterialTheme.typography.labelSmall,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
fun ContinueWatchingCard(
    item: MediaItem,
    progress: WatchProgress,
    store: AppStore,
    onPlay: () -> Unit,
    onOpenDetail: () -> Unit,
    modifier: Modifier = Modifier,
    primaryFocusRequester: FocusRequester? = null,
    downFocusRequester: FocusRequester? = null
) {
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val hovered by interaction.collectIsHoveredAsState()
    val focused by interaction.collectIsFocusedAsState()
    val active = hovered || focused

    val cardScale by animateFloatAsState(
        targetValue = when {
            pressed -> 0.97f
            active -> 1.025f
            else -> 1f
        },
        animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy, stiffness = Spring.StiffnessMediumLow),
        label = "cwScale"
    )
    val artScale by animateFloatAsState(
        targetValue = if (active) 1.08f else 1f,
        animationSpec = tween(320, easing = FastOutSlowInEasing),
        label = "cwArtScale"
    )
    val playScale by animateFloatAsState(
        targetValue = if (active) 1.14f else 1f,
        animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy),
        label = "cwPlayScale"
    )
    val borderColor by animateColorAsState(
        targetValue = when {
            focused -> TvFocusRingColor
            active -> ObsidianColors.Amber.copy(alpha = 0.85f)
            else -> ObsidianColors.Border
        },
        animationSpec = tween(200),
        label = "cwBorder"
    )

    Surface(
        onClick = onPlay,
        interactionSource = interaction,
        shape = RoundedCornerShape(14.dp),
        color = ObsidianColors.SurfaceElevated,
        border = BorderStroke(if (focused) 3.dp else if (active) 1.4.dp else 1.dp, borderColor),
        modifier = modifier
            .zIndex(if (active) 2f else 0f)
            .optionalFocusRequester(primaryFocusRequester)
            .let { m -> if (downFocusRequester != null) m.focusProperties { down = downFocusRequester } else m }
            .graphicsLayer {
                scaleX = cardScale
                scaleY = cardScale
                translationY = if (active && !pressed) -5f else 0f
            }
            .hoverable(interactionSource = interaction)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(98.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box(
                modifier = Modifier
                    .width(72.dp)
                    .fillMaxHeight()
                    .clip(RoundedCornerShape(topStart = 14.dp, bottomStart = 14.dp))
            ) {
                PosterArtwork(
                    item = item,
                    store = store,
                    compact = true,
                    modifier = Modifier
                        .fillMaxSize()
                        .graphicsLayer {
                            scaleX = artScale
                            scaleY = artScale
                        }
                )
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .background(Color(if (active) 0x26000000 else 0x40000000)),
                    contentAlignment = Alignment.Center
                ) {
                    Box(
                        modifier = Modifier
                            .scale(playScale)
                            .size(32.dp)
                            .clip(CircleShape)
                            .background(ObsidianColors.Amber.copy(alpha = 0.94f)),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.PlayArrow,
                            contentDescription = "继续播放",
                            tint = ObsidianColors.OnAmber,
                            modifier = Modifier.size(20.dp)
                        )
                    }
                }
            }

            Column(
                modifier = Modifier
                    .weight(1f)
                    .padding(horizontal = 12.dp, vertical = 10.dp),
                verticalArrangement = Arrangement.SpaceBetween
            ) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        text = item.title,
                        color = if (active) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                        style = MaterialTheme.typography.titleMedium,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f)
                    )
                    if (item.hasMultipleProviders) {
                        Spacer(Modifier.width(6.dp))
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(4.dp))
                                .background(ObsidianColors.AmberDim)
                                .padding(horizontal = 5.dp, vertical = 1.dp)
                        ) {
                            Text(
                                text = if (item.providerBadgeLabel.length > 7) "多源" else item.providerBadgeLabel.ifBlank { "多源" },
                                color = ObsidianColors.AmberBright,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }
                    IconButton(
                        onClick = onOpenDetail,
                        modifier = Modifier
                            .size(26.dp)
                            .let { m -> if (downFocusRequester != null) m.focusProperties { down = downFocusRequester } else m }
                            .tvFocusHighlight(CircleShape)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Info,
                            contentDescription = "详情",
                            tint = if (active) ObsidianColors.AmberBright else ObsidianColors.TextMuted,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                }

                val epPrefix = if (progress.episodeLabel.isNotBlank()) "${progress.episodeLabel} · " else ""
                val timeText = if (progress.durationMs > 0L) {
                    val remain = (progress.durationMs - progress.positionMs).coerceAtLeast(0L)
                    "${epPrefix}已看 ${formatDurationMs(progress.positionMs)} · 剩 ${formatDurationMs(remain)}"
                } else {
                    "${epPrefix}已看 ${formatDurationMs(progress.positionMs)}"
                }
                Text(
                    text = timeText,
                    color = ObsidianColors.TextSecondary,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )

                Spacer(Modifier.height(6.dp))
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(4.dp)
                        .clip(CircleShape)
                        .background(ObsidianColors.Border)
                ) {
                    Box(
                        modifier = Modifier
                            .fillMaxHeight()
                            .fillMaxWidth(progress.fraction.coerceIn(0.03f, 1f))
                            .clip(CircleShape)
                            .background(ObsidianColors.Amber)
                    )
                }
            }
        }
    }
}

@Composable
fun HeroCarousel(
    items: List<MediaItem>,
    store: AppStore,
    adaptive: AdaptiveLayout,
    onPlay: (MediaItem) -> Unit,
    onDetail: (MediaItem) -> Unit,
    modifier: Modifier = Modifier,
    primaryFocusRequester: FocusRequester? = null
) {
    if (items.isEmpty()) return
    val pagerState = rememberPagerState(pageCount = { items.size })
    var heroHasFocus by remember { mutableStateOf(false) }

    LaunchedEffect(items.size, heroHasFocus) {
        if (items.size > 1 && !heroHasFocus) {
            while (true) {
                delay(6500L)
                if (!pagerState.isScrollInProgress && !heroHasFocus) {
                    val next = (pagerState.currentPage + 1) % items.size
                    pagerState.animateScrollToPage(next)
                }
            }
        }
    }

    val bannerHeight: Dp = when (adaptive.sizeClass) {
        ScreenSizeClass.COMPACT -> 290.dp
        ScreenSizeClass.MEDIUM -> 330.dp
        ScreenSizeClass.EXPANDED -> 370.dp
    }

    Column(modifier = modifier.onFocusChanged { heroHasFocus = it.hasFocus }) {
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(bannerHeight)
                .clip(RoundedCornerShape(18.dp))
                .background(ObsidianColors.SurfaceElevated)
                .border(1.dp, ObsidianColors.Border, RoundedCornerShape(18.dp))
        ) {
            HorizontalPager(
                state = pagerState,
                modifier = Modifier.fillMaxSize()
            ) { page ->
                val item = items[page]
                val pageOffset = ((pagerState.currentPage - page) + pagerState.currentPageOffsetFraction)
                    .coerceIn(-1f, 1f)
                HeroSlide(
                    item = item,
                    store = store,
                    isWide = adaptive.sizeClass != ScreenSizeClass.COMPACT,
                    pageOffset = pageOffset,
                    primaryFocusRequester = if (page == pagerState.currentPage) primaryFocusRequester else null,
                    onPlay = { onPlay(item) },
                    onDetail = { onDetail(item) }
                )
            }

            if (items.size > 1) {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .align(Alignment.BottomEnd)
                        .padding(horizontal = 16.dp, vertical = 14.dp)
                ) {
                    repeat(items.size) { idx ->
                        val active = idx == pagerState.currentPage
                        val dotW by animateDpAsState(
                            targetValue = if (active) 22.dp else 6.dp,
                            animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy, stiffness = Spring.StiffnessLow),
                            label = "dotW"
                        )
                        val dotColor by animateColorAsState(
                            targetValue = if (active) ObsidianColors.Amber else Color.White.copy(alpha = 0.35f),
                            animationSpec = tween(220),
                            label = "dotColor"
                        )
                        Box(
                            modifier = Modifier
                                .height(6.dp)
                                .width(dotW)
                                .clip(CircleShape)
                                .background(dotColor)
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun HeroSlide(
    item: MediaItem,
    store: AppStore,
    isWide: Boolean,
    pageOffset: Float = 0f,
    primaryFocusRequester: FocusRequester? = null,
    onPlay: () -> Unit,
    onDetail: () -> Unit
) {
    val absOffset = abs(pageOffset).coerceIn(0f, 1f)
    val contentAlpha = (1f - absOffset * 0.45f).coerceIn(0.35f, 1f)

    Box(
        modifier = Modifier
            .fillMaxSize()
            .pointerInput(item.id) {
                detectTapGestures { onDetail() }
            }
    ) {
        // Blurred ambient cinema backdrop with subtle parallax scale
        PosterArtwork(
            item = item,
            store = store,
            contentScale = ContentScale.Crop,
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer {
                    val s = 1.06f + absOffset * 0.06f
                    scaleX = s
                    scaleY = s
                    translationX = pageOffset * 48f
                }
                .blur(if (isWide) 24.dp else 14.dp)
        )

        // Rich obsidian cinema gradient scrim
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(
                    Brush.horizontalGradient(
                        colors = listOf(
                            Color(0xEC08090C),
                            Color(0xC208090C),
                            Color(0x7008090C)
                        )
                    )
                )
        )
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(
                    Brush.verticalGradient(
                        colors = listOf(Color(0x2208090C), Color(0xE808090C))
                    )
                )
        )

        Row(
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer {
                    alpha = contentAlpha
                    translationX = -pageOffset * 26f
                }
                .padding(horizontal = if (isWide) 28.dp else 18.dp, vertical = 20.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(20.dp)
        ) {
            if (isWide) {
                Box(
                    modifier = Modifier
                        .fillMaxHeight()
                        .aspectRatio(2f / 3f)
                        .graphicsLayer {
                            val s = 1f - absOffset * 0.06f
                            scaleX = s
                            scaleY = s
                        }
                        .clip(RoundedCornerShape(14.dp))
                        .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(14.dp))
                ) {
                    PosterArtwork(item = item, store = store, modifier = Modifier.fillMaxSize())
                }
            }

            Column(
                modifier = Modifier.weight(1f),
                verticalArrangement = Arrangement.Bottom
            ) {
                // Metadata badges row
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (item.rating > 0.1) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .clip(RoundedCornerShape(6.dp))
                                .background(ObsidianColors.AmberDim)
                                .padding(horizontal = 8.dp, vertical = 3.dp)
                        ) {
                            Icon(
                                Icons.Rounded.Star,
                                contentDescription = null,
                                tint = ObsidianColors.Amber,
                                modifier = Modifier.size(13.dp)
                            )
                            Spacer(Modifier.width(3.dp))
                            Text(
                                String.format("%.1f", item.rating),
                                color = ObsidianColors.AmberBright,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    }
                    if (item.year != null) {
                        MetaPill(item.year.toString())
                    }
                    if (item.bestQuality.label.isNotBlank()) {
                        MetaPill(item.bestQuality.label)
                    }
                    val epTotal = item.distinctEpisodeCount
                    if (item.isTv && epTotal > 1) {
                        MetaPill("全 $epTotal 集")
                    }
                    if (item.hasMultipleProviders) {
                        MetaPill("夸克 · 115 双源", accent = true)
                    } else if (item.has115) {
                        MetaPill("115 网盘")
                    }
                }

                Spacer(Modifier.height(10.dp))

                Text(
                    text = item.title,
                    color = ObsidianColors.TextPrimary,
                    style = if (isWide) MaterialTheme.typography.headlineLarge else MaterialTheme.typography.headlineMedium,
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis
                )

                val genres = item.meta?.genres?.take(4)?.joinToString(" / ").orEmpty()
                if (genres.isNotBlank()) {
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = genres,
                        color = ObsidianColors.AmberBright.copy(alpha = 0.85f),
                        style = MaterialTheme.typography.labelLarge,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }

                val intro = item.meta?.intro.orEmpty()
                if (intro.isNotBlank()) {
                    Spacer(Modifier.height(8.dp))
                    Text(
                        text = intro,
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.bodyMedium,
                        maxLines = if (isWide) 3 else 2,
                        overflow = TextOverflow.Ellipsis
                    )
                }

                Spacer(Modifier.height(16.dp))

                Row(horizontalArrangement = Arrangement.spacedBy(if (isWide) 10.dp else 8.dp)) {
                    Button(
                        onClick = onPlay,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = if (isWide) 20.dp else 12.dp, vertical = 10.dp),
                        modifier = Modifier
                            .optionalFocusRequester(primaryFocusRequester)
                            .tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.PlayArrow, contentDescription = null, modifier = Modifier.size(20.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("立即播放", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                    }

                    OutlinedButton(
                        onClick = onDetail,
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, Color.White.copy(alpha = 0.25f)),
                        colors = ButtonDefaults.outlinedButtonColors(
                            contentColor = ObsidianColors.TextPrimary,
                            containerColor = Color(0x44000000)
                        ),
                        contentPadding = PaddingValues(horizontal = if (isWide) 16.dp else 12.dp, vertical = 10.dp),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text(if (isWide) "影片详情" else "详情", maxLines = 1, softWrap = false)
                    }
                }
            }

            if (!isWide) {
                Box(
                    modifier = Modifier
                        .width(104.dp)
                        .aspectRatio(2f / 3f)
                        .clip(RoundedCornerShape(10.dp))
                        .border(1.dp, Color.White.copy(alpha = 0.16f), RoundedCornerShape(10.dp))
                ) {
                    PosterArtwork(item = item, store = store, modifier = Modifier.fillMaxSize())
                }
            }
        }
    }
}

@Composable
fun MetaPill(text: String, accent: Boolean = false) {
    Box(
        modifier = Modifier
            .clip(RoundedCornerShape(6.dp))
            .background(if (accent) ObsidianColors.AmberDim else Color(0x88161A24))
            .border(
                1.dp,
                if (accent) ObsidianColors.Amber.copy(alpha = 0.4f) else Color.White.copy(alpha = 0.12f),
                RoundedCornerShape(6.dp)
            )
            .padding(horizontal = 8.dp, vertical = 3.dp)
    ) {
        Text(
            text = text,
            color = if (accent) ObsidianColors.AmberBright else ObsidianColors.TextSecondary,
            fontSize = 11.5.sp,
            fontWeight = FontWeight.Medium,
            maxLines = 1
        )
    }
}

@Composable
fun ScanStatusBanner(
    state: ScanProgressState,
    onCancel: () -> Unit,
    modifier: Modifier = Modifier
) {
    val visible = state.running || state.phase == "error"
    AnimatedVisibility(visible = visible, enter = fadeIn(), exit = fadeOut(), modifier = modifier) {
        Surface(
            shape = RoundedCornerShape(14.dp),
            color = if (state.phase == "error") Color(0xFF281417) else ObsidianColors.SurfaceElevated,
            border = BorderStroke(
                1.dp,
                if (state.phase == "error") ObsidianColors.Error.copy(alpha = 0.5f)
                else ObsidianColors.Amber.copy(alpha = 0.45f)
            ),
            modifier = Modifier.fillMaxWidth()
        ) {
            Column(modifier = Modifier.padding(horizontal = 16.dp, vertical = 12.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(
                        imageVector = Icons.Rounded.Sync,
                        contentDescription = null,
                        tint = if (state.phase == "error") ObsidianColors.Error else ObsidianColors.Amber,
                        modifier = Modifier.size(18.dp)
                    )
                    Spacer(Modifier.width(10.dp))
                    Text(
                        text = state.message.ifBlank { "正在同步片库…" },
                        color = ObsidianColors.TextPrimary,
                        style = MaterialTheme.typography.bodyMedium,
                        maxLines = 2,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f)
                    )
                    if (state.running) {
                        IconButton(
                            onClick = onCancel,
                            modifier = Modifier.size(28.dp).tvFocusHighlight(CircleShape)
                        ) {
                            Icon(
                                Icons.Rounded.Close,
                                contentDescription = "取消扫描",
                                tint = ObsidianColors.TextSecondary,
                                modifier = Modifier.size(18.dp)
                            )
                        }
                    }
                }
                if (state.running) {
                    Spacer(Modifier.height(8.dp))
                    val frac = state.progressFraction
                    if (frac != null) {
                        LinearProgressIndicator(
                            progress = { frac },
                            color = ObsidianColors.Amber,
                            trackColor = ObsidianColors.Border,
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(4.dp)
                                .clip(CircleShape)
                        )
                    } else {
                        LinearProgressIndicator(
                            color = ObsidianColors.Amber,
                            trackColor = ObsidianColors.Border,
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(4.dp)
                                .clip(CircleShape)
                        )
                    }
                }
            }
        }
    }
}

@Composable
fun EmptyLibraryPrompt(
    loggedIn: Boolean,
    onLoginClick: () -> Unit,
    onChooseFolders: () -> Unit,
    onScanAll: () -> Unit,
    modifier: Modifier = Modifier,
    primaryFocusRequester: FocusRequester? = null,
    providerLabel: String = "夸克网盘"
) {
    Surface(
        shape = RoundedCornerShape(20.dp),
        color = ObsidianColors.Surface,
        border = BorderStroke(1.dp, ObsidianColors.Border),
        modifier = modifier.fillMaxWidth()
    ) {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = Modifier.padding(horizontal = 24.dp, vertical = 36.dp)
        ) {
            Box(
                modifier = Modifier
                    .size(64.dp)
                    .clip(RoundedCornerShape(18.dp))
                    .background(ObsidianColors.AmberDim),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = if (loggedIn) Icons.Rounded.FolderOpen else Icons.Rounded.CloudDone,
                    contentDescription = null,
                    tint = ObsidianColors.Amber,
                    modifier = Modifier.size(34.dp)
                )
            }
            Spacer(Modifier.height(16.dp))
            Text(
                text = if (loggedIn) "还没有同步影视库" else "欢迎来到 QuarkBox 私人影院",
                color = ObsidianColors.TextPrimary,
                style = MaterialTheme.typography.headlineMedium
            )
            Spacer(Modifier.height(8.dp))
            Text(
                text = if (loggedIn) {
                    "选择${providerLabel}中的电影或剧集文件夹，自动匹配高清海报、豆瓣评分与外挂中文字幕。"
                } else {
                    "直连你的${providerLabel}，原生 4K 硬解播放、丝滑清晰度切换、高清海报墙，支持手机与电视大屏全自适应。"
                },
                color = ObsidianColors.TextSecondary,
                style = MaterialTheme.typography.bodyMedium
            )
            Spacer(Modifier.height(24.dp))
            if (!loggedIn) {
                Button(
                    onClick = onLoginClick,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = ObsidianColors.Amber,
                        contentColor = ObsidianColors.OnAmber
                    ),
                    shape = RoundedCornerShape(12.dp),
                    contentPadding = PaddingValues(horizontal = 28.dp, vertical = 12.dp),
                    modifier = Modifier
                        .optionalFocusRequester(primaryFocusRequester)
                        .tvFocusHighlight(RoundedCornerShape(12.dp))
                ) {
                    Text("登录$providerLabel", fontWeight = FontWeight.Bold)
                }
            } else {
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Button(
                        onClick = onChooseFolders,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        shape = RoundedCornerShape(12.dp),
                        modifier = Modifier
                            .optionalFocusRequester(primaryFocusRequester)
                            .tvFocusHighlight(RoundedCornerShape(12.dp))
                    ) {
                        Text("选择网盘文件夹", fontWeight = FontWeight.Bold)
                    }
                    OutlinedButton(
                        onClick = onScanAll,
                        shape = RoundedCornerShape(12.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Border),
                        colors = ButtonDefaults.outlinedButtonColors(contentColor = ObsidianColors.TextPrimary),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(12.dp))
                    ) {
                        Text("扫描全部文件")
                    }
                }
            }
        }
    }
}

@Composable
fun QrCodeImage(content: String, sizeDp: Dp = 210.dp) {
    val bitmap = remember(content) { generateQrBitmap(content, 512) }
    if (bitmap != null) {
        Box(
            modifier = Modifier
                .size(sizeDp)
                .clip(RoundedCornerShape(16.dp))
                .background(Color.White)
                .padding(12.dp),
            contentAlignment = Alignment.Center
        ) {
            Image(
                bitmap = bitmap.asImageBitmap(),
                contentDescription = "夸克扫码登录二维码",
                modifier = Modifier.fillMaxSize()
            )
        }
    }
}

private fun generateQrBitmap(text: String, sizePx: Int): Bitmap? = runCatching {
    val hints = mapOf(
        EncodeHintType.MARGIN to 1,
        EncodeHintType.CHARACTER_SET to "UTF-8"
    )
    val matrix = QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, sizePx, sizePx, hints)
    val bmp = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.RGB_565)
    for (x in 0 until sizePx) {
        for (y in 0 until sizePx) {
            bmp.setPixel(x, y, if (matrix[x, y]) AndroidColor.BLACK else AndroidColor.WHITE)
        }
    }
    bmp
}.getOrNull()
