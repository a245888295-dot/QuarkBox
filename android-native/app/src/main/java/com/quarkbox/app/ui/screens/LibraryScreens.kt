package com.quarkbox.app.ui.screens

import android.os.SystemClock
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.focusable
import androidx.compose.foundation.focusGroup
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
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
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.grid.rememberLazyGridState
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.Logout
import androidx.compose.material.icons.automirrored.rounded.Sort
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.ChevronRight
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.CloudDownload
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Description
import androidx.compose.material.icons.rounded.DriveFileRenameOutline
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.Folder
import androidx.compose.material.icons.rounded.FolderOpen
import androidx.compose.material.icons.rounded.History
import androidx.compose.material.icons.rounded.Movie
import androidx.compose.material.icons.rounded.Person
import androidx.compose.material.icons.rounded.PlayCircle
import androidx.compose.material.icons.rounded.RadioButtonUnchecked
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Subtitles
import androidx.compose.material.icons.rounded.Sync
import androidx.compose.material.icons.rounded.SystemUpdate
import androidx.compose.material.icons.rounded.UploadFile
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusDirection
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusProperties
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.sp
import androidx.compose.ui.zIndex
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import coil.compose.AsyncImage
import com.quarkbox.app.BuildConfig
import com.quarkbox.app.QuarkBoxApp
import com.quarkbox.app.data.AppConfig
import com.quarkbox.app.data.AppStore
import com.quarkbox.app.data.AppUpdateInfo
import com.quarkbox.app.data.BaiduClient
import com.quarkbox.app.data.CustomFolder
import com.quarkbox.app.data.DuplicateConflict
import com.quarkbox.app.data.DuplicateProviderOption
import com.quarkbox.app.data.ExternalPlayerOption
import com.quarkbox.app.data.MediaItem
import com.quarkbox.app.data.MediaParser
import com.quarkbox.app.data.MovieCollection
import com.quarkbox.app.data.Netdisk115Client
import com.quarkbox.app.data.PlayerPrefs
import com.quarkbox.app.data.QuarkClient
import com.quarkbox.app.data.UpdateDownloadProgress
import com.quarkbox.app.data.QuarkFileEntry
import com.quarkbox.app.data.ScanProgressState
import com.quarkbox.app.data.ScanRoot
import com.quarkbox.app.data.SyncResultSummary
import com.quarkbox.app.data.WatchProgress
import com.quarkbox.app.data.formatFileSize
import com.quarkbox.app.ui.components.CollectionPosterCard
import com.quarkbox.app.ui.components.ContinueWatchingCard
import com.quarkbox.app.ui.components.EmptyLibraryPrompt
import com.quarkbox.app.ui.components.HeroCarousel
import com.quarkbox.app.ui.components.PosterCard
import com.quarkbox.app.ui.components.ScanStatusBanner
import com.quarkbox.app.ui.components.TvFocusRingColor
import com.quarkbox.app.ui.components.TvSafeTextField
import com.quarkbox.app.ui.components.optionalFocusRequester
import com.quarkbox.app.ui.components.tvFieldKeyNav
import com.quarkbox.app.ui.components.tvFocusHighlight
import com.quarkbox.app.ui.theme.AdaptiveLayout
import com.quarkbox.app.ui.theme.ObsidianColors
import com.quarkbox.app.ui.theme.ScreenSizeClass
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

enum class LibraryFilter(val label: String) {
    ALL("全部"),
    MOVIE("电影"),
    TV("剧集"),
    ANIME("动漫"),
    DOC("纪录片"),
    UHD("4K / HDR")
}

enum class LibrarySort(val label: String) {
    ADDED("最近添加"),
    RATING("豆瓣评分"),
    YEAR("上映年份"),
    TITLE("影片名称")
}

internal fun providerBadge(provider: String): String = when (provider.lowercase()) {
    "115" -> "[115]"
    "baidu" -> "[百度]"
    else -> "[夸克]"
}

internal fun providerDisplayName(provider: String): String = when (provider.lowercase()) {
    "115" -> "115"
    "baidu" -> "百度"
    else -> "夸克"
}

@Composable
fun HomeLibraryScreen(
    library: List<MediaItem>,
    progressMap: Map<String, WatchProgress>,
    config: AppConfig,
    scanState: ScanProgressState,
    store: AppStore,
    adaptive: AdaptiveLayout,
    loggedIn: Boolean,
    contentFocusRequester: FocusRequester? = null,
    isVisible: Boolean = true,
    restoreFocusToken: Int = 0,
    cinemaDesignMode: Boolean = false,
    onToggleCinemaDesignMode: () -> Unit = {},
    onOpenCustomFolder: (CustomFolder) -> Unit = {},
    onStatusMessage: (String) -> Unit = {},
    onLoginClick: () -> Unit,
    onChooseFolders: () -> Unit,
    onSyncNow: () -> Unit,
    onCancelScan: () -> Unit,
    onOpenDetail: (MediaItem) -> Unit,
    onPlayItem: (MediaItem, String?) -> Unit,
    onEditItem: (MediaItem) -> Unit = {},
    onDeleteItem: (String) -> Unit = {}
) {
    var searchQuery by remember { mutableStateOf("") }
    var searchExpanded by remember { mutableStateOf(false) }
    var activeFilter by remember { mutableStateOf(LibraryFilter.ALL) }
    var activeSort by remember { mutableStateOf(LibrarySort.ADDED) }
    var showSortMenu by remember { mutableStateOf(false) }
    var groupCollections by remember { mutableStateOf(true) }
    var activeCollectionId by remember { mutableStateOf<String?>(null) }
    var quickActionItem by remember { mutableStateOf<MediaItem?>(null) }
    var pendingDeleteItem by remember { mutableStateOf<MediaItem?>(null) }
    var showNewFolderDialog by remember { mutableStateOf(false) }
    var pendingCreateFolderForItem by remember { mutableStateOf<MediaItem?>(null) }
    var renameFolderTarget by remember { mutableStateOf<CustomFolder?>(null) }
    var deleteFolderTarget by remember { mutableStateOf<CustomFolder?>(null) }
    var assignItemTarget by remember { mutableStateOf<MediaItem?>(null) }
    var dragItem by remember { mutableStateOf<MediaItem?>(null) }
    var dragOffset by remember { mutableStateOf(Offset.Zero) }
    var containerRootPos by remember { mutableStateOf(Offset.Zero) }
    var hoverFolderId by remember { mutableStateOf<String?>(null) }
    var hoverCollectionId by remember { mutableStateOf<String?>(null) }
    var hoverDockNewFolder by remember { mutableStateOf(false) }
    var newFolderDockBounds by remember { mutableStateOf(Rect.Zero) }
    val dockFolderBounds = remember { mutableStateMapOf<String, Rect>() }
    val folderBounds = remember { mutableStateMapOf<String, Rect>() }
    val collectionBounds = remember { mutableStateMapOf<String, Rect>() }
    LaunchedEffect(cinemaDesignMode, isVisible) {
        dragItem = null
        dragOffset = Offset.Zero
        hoverFolderId = null
        hoverCollectionId = null
        hoverDockNewFolder = false
        if (!cinemaDesignMode) {
            newFolderDockBounds = Rect.Zero
            dockFolderBounds.clear()
        }
    }
    val density = LocalDensity.current
    val haptic = LocalHapticFeedback.current
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current
    val homeGridState = rememberLazyGridState()
    val fallbackFilterRequester = remember { FocusRequester() }
    val homeRestoreRequester = remember { FocusRequester() }
    val colItemRestoreRequester = remember { FocusRequester() }
    val searchFieldRequester = remember { FocusRequester() }
    val searchButtonRequester = remember { FocusRequester() }
    val searchCloseRequester = remember { FocusRequester() }
    val homeScope = rememberCoroutineScope()
    var lastOpenedEntryKey by remember { mutableStateOf<String?>(null) }
    var lastOpenedColMovieId by remember { mutableStateOf<String?>(null) }
    var colEnterToken by remember { mutableIntStateOf(0) }
    var colReturnToken by remember { mutableIntStateOf(0) }
    var consumedRestoreToken by remember { mutableIntStateOf(0) }
    var consumedColReturnToken by remember { mutableIntStateOf(0) }
    LaunchedEffect(searchExpanded) {
        if (searchExpanded) {
            delay(60L)
            runCatching { searchFieldRequester.requestFocus() }
        }
    }
    LaunchedEffect(homeGridState.isScrollInProgress) {
        if (homeGridState.isScrollInProgress && (searchExpanded || !adaptive.isTv)) {
            keyboardController?.hide()
            hideSoftKeyboard(view, clearViewFocus = false)
        }
    }

    LaunchedEffect(colReturnToken, restoreFocusToken, isVisible) {
        if (!adaptive.isTv || !isVisible || activeCollectionId != null) return@LaunchedEffect
        if (colReturnToken <= 0 && restoreFocusToken <= 0) return@LaunchedEffect
        val freshColReturn = colReturnToken != consumedColReturnToken
        val freshRestore = restoreFocusToken != consumedRestoreToken
        if (!freshColReturn && !freshRestore) return@LaunchedEffect
        consumedColReturnToken = colReturnToken
        consumedRestoreToken = restoreFocusToken
        val delays = longArrayOf(60L, 110L, 170L)
        for ((attempt, waitMs) in delays.withIndex()) {
            delay(waitMs)
            val focused = when (lastOpenedEntryKey) {
                "hero" -> contentFocusRequester != null && runCatching { contentFocusRequester.requestFocus() }.isSuccess
                null -> false
                else -> runCatching { homeRestoreRequester.requestFocus() }.isSuccess
            }
            if (focused) break
            if (attempt == delays.lastIndex) {
                runCatching { contentFocusRequester?.requestFocus() }
            }
        }
    }

    val continueItems = remember(library, progressMap) {
        val byId = library.associateBy { it.id }
        progressMap.values
            .filter { it.positionMs > 10_000L && !it.isCompleted && byId.containsKey(it.itemId) }
            .sortedByDescending { it.updatedAt }
            .take(12)
            .mapNotNull { p -> byId[p.itemId]?.let { it to p } }
    }

    val heroItems = remember(library) {
        library
            .sortedWith(
                compareByDescending<MediaItem> { it.coverLocal.isNotBlank() || it.coverRemote.isNotBlank() }
                    .thenByDescending { it.rating }
                    .thenByDescending { it.has4K }
                    .thenByDescending { it.addedAt }
            )
            .take(5)
    }

    val folderedItemIds = remember(config.customFolders) {
        config.customFolders.flatMap { it.itemIds }.toSet()
    }
    val filtered = remember(library, searchQuery, activeFilter, activeSort, folderedItemIds) {
        val q = searchQuery.trim().lowercase()
        library
            .asSequence()
            .filter { item -> q.isNotEmpty() || item.id !in folderedItemIds }
            .filter { item ->
                when (activeFilter) {
                    LibraryFilter.ALL -> true
                    LibraryFilter.MOVIE -> item.effectiveCategory == "movie"
                    LibraryFilter.TV -> item.effectiveCategory == "tv" || item.effectiveCategory == "variety"
                    LibraryFilter.ANIME -> item.effectiveCategory == "anime"
                    LibraryFilter.DOC -> item.effectiveCategory == "documentary"
                    LibraryFilter.UHD -> item.has4K || item.hasHdr
                }
            }
            .filter { item ->
                if (q.isEmpty()) true
                else item.title.lowercase().contains(q) ||
                    item.meta?.originalTitle?.lowercase()?.contains(q) == true ||
                    item.meta?.actors?.any { it.lowercase().contains(q) } == true ||
                    item.meta?.directors?.any { it.lowercase().contains(q) } == true ||
                    item.meta?.genres?.any { it.lowercase().contains(q) } == true
            }
            .let { seq ->
                when (activeSort) {
                    LibrarySort.ADDED -> seq.sortedByDescending { it.addedAt }
                    LibrarySort.RATING -> seq.sortedWith(compareByDescending<MediaItem> { it.rating }.thenByDescending { it.year ?: 0 })
                    LibrarySort.YEAR -> seq.sortedByDescending { it.year ?: 0 }
                    LibrarySort.TITLE -> seq.sortedBy { it.title.lowercase() }
                }
            }
            .toList()
    }

    val displayEntries = remember(filtered, groupCollections, searchQuery, activeFilter) {
        val enableCols = groupCollections && searchQuery.isBlank() && activeFilter != LibraryFilter.TV
        MediaParser.buildLibraryDisplayEntries(filtered, enableCols)
    }

    val customFolders = config.customFolders
    val liveLibraryIds = remember(library) { library.map { it.id }.toSet() }
    val folderCoverById = remember(customFolders, library) {
        customFolders.associate { f -> f.id to store.getFolderCoverItem(f) }
    }
    val allCollections = remember(library, folderedItemIds) {
        MediaParser.buildLibraryDisplayEntries(library.filter { it.id !in folderedItemIds }, true)
            .mapNotNull { it.collection }
    }
    val currentFoldersState by rememberUpdatedState(customFolders)
    val currentCollectionsState by rememberUpdatedState(allCollections)

    val hPad = adaptive.horizontalPadding

    // Dedicated Movie Series Collection Drill-Down Screen
    val openedCol = activeCollectionId?.let { id ->
        displayEntries.firstOrNull { it.collection?.id == id }?.collection
    }
    fun closeCollection() {
        activeCollectionId = null
        colReturnToken++
    }
    LaunchedEffect(activeCollectionId, openedCol == null) {
        if (activeCollectionId != null && openedCol == null) closeCollection()
    }
    BackHandler(enabled = isVisible && (openedCol != null || searchExpanded)) {
        if (openedCol != null) {
            closeCollection()
        } else {
            searchQuery = ""
            searchExpanded = false
            if (!adaptive.isTv) focusManager.clearFocus()
            keyboardController?.hide()
            hideSoftKeyboard(view, clearViewFocus = false)
        }
    }
    Box(
        modifier = Modifier
            .fillMaxSize()
            .onGloballyPositioned { containerRootPos = it.positionInRoot() }
    ) {
    if (openedCol != null) {
        HomeCollectionDrillDown(
            openedCol = openedCol,
            progressMap = progressMap,
            store = store,
            adaptive = adaptive,
            isVisible = isVisible,
            cinemaDesignMode = cinemaDesignMode,
            colEnterToken = colEnterToken,
            restoreFocusToken = restoreFocusToken,
            lastOpenedColMovieId = lastOpenedColMovieId,
            contentFocusRequester = contentFocusRequester,
            colItemRestoreRequester = colItemRestoreRequester,
            onBack = { closeCollection() },
            onToggleCinemaDesignMode = onToggleCinemaDesignMode,
            onPlayItem = onPlayItem,
            onSelectMovie = { movie ->
                if (cinemaDesignMode) {
                    assignItemTarget = movie
                } else {
                    lastOpenedColMovieId = movie.id
                    onOpenDetail(movie)
                }
            },
            onLongClickMovie = { movie -> quickActionItem = movie }
        )
    } else {
        Column(modifier = Modifier.fillMaxSize()) {
            HomeLibraryTopBar(
                hPad = hPad,
                adaptive = adaptive,
                loggedIn = loggedIn,
                nickname = config.user?.nickname,
                libraryCount = library.size,
                searchExpanded = searchExpanded,
                searchQuery = searchQuery,
                scanRunning = scanState.running,
                cinemaDesignMode = cinemaDesignMode,
                onToggleCinemaDesignMode = {
                    if (searchExpanded) {
                        searchQuery = ""
                        searchExpanded = false
                        keyboardController?.hide()
                        hideSoftKeyboard(view, clearViewFocus = false)
                    }
                    onToggleCinemaDesignMode()
                },
                onSearchQueryChange = { searchQuery = it },
                onExpandSearch = { searchExpanded = true },
                onCloseSearch = {
                    searchQuery = ""
                    searchExpanded = false
                    if (!adaptive.isTv) focusManager.clearFocus()
                    keyboardController?.hide()
                    hideSoftKeyboard(view, clearViewFocus = false)
                    if (adaptive.isTv) {
                        homeScope.launch {
                            delay(60L)
                            runCatching { searchButtonRequester.requestFocus() }
                        }
                    }
                },
                onHideIme = {
                    if (!adaptive.isTv) focusManager.clearFocus()
                    keyboardController?.hide()
                    hideSoftKeyboard(view, clearViewFocus = false)
                },
                searchFieldRequester = searchFieldRequester,
                searchButtonRequester = searchButtonRequester,
                searchCloseRequester = searchCloseRequester,
                onSyncClick = { if (scanState.running) onCancelScan() else onSyncNow() },
                onLoginClick = onLoginClick
            )

            if (cinemaDesignMode) {
                StickyFolderDropDock(
                    hPad = hPad,
                    adaptive = adaptive,
                    folders = customFolders,
                    folderCoverById = folderCoverById,
                    liveLibraryIds = liveLibraryIds,
                    store = store,
                    isDragging = dragItem != null,
                    hoverFolderId = hoverFolderId,
                    hoverNewFolder = hoverDockNewFolder,
                    onNewFolderBounds = { newFolderDockBounds = it },
                    onFolderBounds = { id, rect -> dockFolderBounds[id] = rect },
                    onFolderDispose = { id -> dockFolderBounds.remove(id) },
                    onNewFolderClick = { showNewFolderDialog = true },
                    onOpenFolder = { folder -> onOpenCustomFolder(folder) }
                )
            }

            // Unified Smooth Scrolling Cinema Feed & Adaptive Poster Grid
            LazyVerticalGrid(
                state = homeGridState,
                userScrollEnabled = dragItem == null,
                columns = GridCells.Fixed(adaptive.posterColumns),
                contentPadding = PaddingValues(
                    start = hPad,
                    end = hPad,
                    top = 4.dp,
                    bottom = if (adaptive.isTv) 88.dp else 28.dp
                ),
                horizontalArrangement = Arrangement.spacedBy(if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 11.dp else 16.dp),
                verticalArrangement = Arrangement.spacedBy(18.dp),
                modifier = Modifier.fillMaxSize()
            ) {
                if (scanState.running || scanState.phase == "error") {
                    item(span = { GridItemSpan(maxLineSpan) }) {
                        ScanStatusBanner(state = scanState, onCancel = onCancelScan)
                    }
                }

                val showHeroBanner = searchQuery.isBlank() && heroItems.isNotEmpty() && activeFilter == LibraryFilter.ALL && !cinemaDesignMode
                val filterRowFocusRequester = if (!showHeroBanner && contentFocusRequester != null) {
                    contentFocusRequester
                } else {
                    fallbackFilterRequester
                }
                val visibleFolders = customFolders
                if (library.isEmpty() && visibleFolders.isEmpty()) {
                    item(span = { GridItemSpan(maxLineSpan) }) {
                        EmptyLibraryPrompt(
                            loggedIn = loggedIn,
                            onLoginClick = onLoginClick,
                            onChooseFolders = onChooseFolders,
                            onScanAll = onSyncNow,
                            primaryFocusRequester = contentFocusRequester,
                            modifier = Modifier.padding(top = 12.dp)
                        )
                    }
                } else {
                    // Featured Hero Carousel (collapsed in design mode so posters/folders are immediately reachable)
                    if (showHeroBanner) {
                        item(span = { GridItemSpan(maxLineSpan) }) {
                            HeroCarousel(
                                items = heroItems,
                                store = store,
                                adaptive = adaptive,
                                primaryFocusRequester = contentFocusRequester,
                                onPlay = { item ->
                                    val saved = progressMap[item.id]
                                    onPlayItem(item, saved?.fid ?: item.defaultFid)
                                },
                                onDetail = {
                                    lastOpenedEntryKey = "hero"
                                    onOpenDetail(it)
                                }
                            )
                        }
                    }

                    // Continue Watching Horizontal Shelf
                    if (searchQuery.isBlank() && continueItems.isNotEmpty() && !cinemaDesignMode) {
                        item(span = { GridItemSpan(maxLineSpan) }) {
                            Column {
                                Text(
                                    text = "继续观看",
                                    color = ObsidianColors.TextPrimary,
                                    style = MaterialTheme.typography.titleLarge,
                                    modifier = Modifier.padding(bottom = 10.dp)
                                )
                                LazyRow(
                                    horizontalArrangement = Arrangement.spacedBy(12.dp)
                                ) {
                                    items(continueItems, key = { it.first.id }) { (item, prog) ->
                                        ContinueWatchingCard(
                                            item = item,
                                            progress = prog,
                                            store = store,
                                            onPlay = { onPlayItem(item, prog.fid.ifBlank { item.defaultFid }) },
                                            onOpenDetail = {
                                                lastOpenedEntryKey = "cw:${item.id}"
                                                onOpenDetail(item)
                                            },
                                            primaryFocusRequester = if (lastOpenedEntryKey == "cw:${item.id}") homeRestoreRequester else null,
                                            downFocusRequester = filterRowFocusRequester,
                                            modifier = Modifier.width(if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 275.dp else 310.dp)
                                        )
                                    }
                                }
                            }
                        }
                    }

                    // Filter Chips & Sort Controls Row
                    item(span = { GridItemSpan(maxLineSpan) }) {
                        HomeFilterSortBar(
                            adaptive = adaptive,
                            activeFilter = activeFilter,
                            activeSort = activeSort,
                            groupCollections = groupCollections,
                            showCollectionsToggle = searchQuery.isBlank() && activeFilter != LibraryFilter.TV,
                            showSortMenu = showSortMenu,
                            filterRowFocusRequester = filterRowFocusRequester,
                            onSelectFilter = { f ->
                                if (searchExpanded) {
                                    if (!adaptive.isTv) focusManager.clearFocus()
                                    keyboardController?.hide()
                                    hideSoftKeyboard(view, clearViewFocus = false)
                                }
                                activeFilter = f
                            },
                            onToggleCollections = { groupCollections = !groupCollections },
                            onShowSortMenuChange = { showSortMenu = it },
                            onSelectSort = { activeSort = it }
                        )
                    }

                    if (visibleFolders.isNotEmpty()) {
                        items(visibleFolders, key = { "cf_${it.id}" }) { folder ->
                            DisposableEffect(folder.id) {
                                onDispose { folderBounds.remove(folder.id) }
                            }
                            val hovered = hoverFolderId == folder.id && dragItem != null
                            CustomFolderCard(
                                folder = folder,
                                coverItem = folderCoverById[folder.id],
                                store = store,
                                adaptive = adaptive,
                                designMode = cinemaDesignMode,
                                dropHovered = hovered,
                                validCount = folder.itemIds.count { it in liveLibraryIds },
                                onOpen = { onOpenCustomFolder(folder) },
                                onRename = { renameFolderTarget = folder },
                                onDelete = { deleteFolderTarget = folder },
                                modifier = Modifier.onGloballyPositioned { coords ->
                                    folderBounds[folder.id] = coords.boundsInRoot()
                                }
                            )
                        }
                    }

                    if (displayEntries.isEmpty() && visibleFolders.isEmpty()) {
                        item(span = { GridItemSpan(maxLineSpan) }) {
                            Box(
                                contentAlignment = Alignment.Center,
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(vertical = 48.dp)
                            ) {
                                Text("没有匹配的影视作品", color = ObsidianColors.TextMuted)
                            }
                        }
                    } else {
                        items(displayEntries, key = { it.key }) { entry ->
                            val col = entry.collection
                            val it = entry.item
                            if (col != null) {
                                DisposableEffect(col.id) {
                                    onDispose { collectionBounds.remove(col.id) }
                                }
                                val colHovered = hoverCollectionId == col.id && dragItem != null
                                CollectionPosterCard(
                                    collection = col,
                                    store = store,
                                    onClick = {
                                        lastOpenedEntryKey = entry.key
                                        lastOpenedColMovieId = null
                                        activeCollectionId = col.id
                                        colEnterToken++
                                    },
                                    modifier = Modifier
                                        .onGloballyPositioned { coords ->
                                            collectionBounds[col.id] = coords.boundsInRoot()
                                        }
                                        .let { m ->
                                            if (colHovered) {
                                                m.border(2.5.dp, ObsidianColors.AmberBright, RoundedCornerShape(14.dp))
                                            } else m
                                        }
                                        .optionalFocusRequester(
                                            if (entry.key == lastOpenedEntryKey) homeRestoreRequester else null
                                        )
                                )
                            } else if (it != null) {
                                val itemRef by rememberUpdatedState(it)
                                var cardRootPos by remember(it.id) { mutableStateOf(Offset.Zero) }
                                val latestCardPos by rememberUpdatedState(cardRootPos)
                                val dragModifier = if (cinemaDesignMode && !adaptive.isTv) {
                                    Modifier
                                        .onGloballyPositioned { cardRootPos = it.positionInRoot() }
                                        .pointerInput(it.id) {
                                            awaitEachGesture {
                                                val down = awaitFirstDown(requireUnconsumed = false)
                                                val slop = viewConfiguration.touchSlop
                                                val pressStartMs = SystemClock.uptimeMillis()
                                                var cancelledByMove = false
                                                var releasedEarly = false
                                                var lastPos = down.position
                                                var dragStarted = false
                                                val longPressTimeoutMs = 220L

                                                while (true) {
                                                    val remainMs = (longPressTimeoutMs - (SystemClock.uptimeMillis() - pressStartMs)).coerceAtLeast(1L)
                                                    val ev = withTimeoutOrNull(remainMs) {
                                                        awaitPointerEvent(PointerEventPass.Main)
                                                    }
                                                    if (ev == null) {
                                                        dragStarted = true
                                                        break
                                                    }
                                                    val ch = ev.changes.firstOrNull { c -> c.id == down.id }
                                                    if (ch == null || !ch.pressed) {
                                                        releasedEarly = true
                                                        break
                                                    }
                                                    lastPos = ch.position
                                                    if ((ch.position - down.position).getDistance() > slop) {
                                                        cancelledByMove = true
                                                        break
                                                    }
                                                }

                                                if (releasedEarly && !cancelledByMove) {
                                                    assignItemTarget = itemRef
                                                    return@awaitEachGesture
                                                }
                                                if (!dragStarted) return@awaitEachGesture

                                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                                try {
                                                    dragItem = itemRef
                                                    var curRoot = latestCardPos + lastPos
                                                    dragOffset = curRoot

                                                    fun updateHit(pt: Offset) {
                                                        hoverDockNewFolder = newFolderDockBounds != Rect.Zero && newFolderDockBounds.contains(pt)
                                                        hoverFolderId = if (hoverDockNewFolder) null else {
                                                            dockFolderBounds.entries.firstOrNull { (_, r) -> r.contains(pt) }?.key
                                                                ?: folderBounds.entries.firstOrNull { (_, r) -> r.contains(pt) }?.key
                                                        }
                                                        hoverCollectionId = if (!hoverDockNewFolder && hoverFolderId == null) {
                                                            collectionBounds.entries.firstOrNull { (_, r) -> r.contains(pt) }?.key
                                                        } else null
                                                    }
                                                    updateHit(curRoot)

                                                    while (true) {
                                                        val ev = awaitPointerEvent(PointerEventPass.Main)
                                                        val ch = ev.changes.firstOrNull { c -> c.id == down.id } ?: ev.changes.firstOrNull()
                                                        if (ch == null || !ch.pressed) break
                                                        ch.consume()
                                                        curRoot = latestCardPos + ch.position
                                                        dragOffset = curRoot
                                                        updateHit(curRoot)
                                                    }

                                                    val dragged = dragItem
                                                    val targetFId = hoverFolderId
                                                    val targetColId = hoverCollectionId
                                                    val dropOnNew = hoverDockNewFolder
                                                    dragItem = null
                                                    dragOffset = Offset.Zero
                                                    hoverFolderId = null
                                                    hoverCollectionId = null
                                                    hoverDockNewFolder = false

                                                    if (dragged != null) {
                                                        when {
                                                            dropOnNew -> pendingCreateFolderForItem = dragged
                                                            targetFId != null -> {
                                                                val fName = currentFoldersState.firstOrNull { f -> f.id == targetFId }?.name ?: "文件夹"
                                                                store.moveItemToCustomFolder(dragged.id, targetFId)
                                                                onStatusMessage("已放入「$fName」")
                                                            }
                                                            targetColId != null -> {
                                                                val hitCol = currentCollectionsState.firstOrNull { c -> c.id == targetColId }
                                                                if (hitCol != null) {
                                                                    store.adoptCollectionAsCustomFolder(
                                                                        hitCol.title,
                                                                        hitCol.items.map { m -> m.id } + dragged.id
                                                                    )
                                                                    onStatusMessage("已将「${hitCol.title}」建为自定义文件夹并放入《${dragged.title}》")
                                                                }
                                                            }
                                                        }
                                                    }
                                                } finally {
                                                    if (dragItem?.id == itemRef.id) {
                                                        dragItem = null
                                                        dragOffset = Offset.Zero
                                                        hoverFolderId = null
                                                        hoverCollectionId = null
                                                        hoverDockNewFolder = false
                                                    }
                                                }
                                            }
                                        }
                                } else {
                                    Modifier
                                }
                                PosterCard(
                                    item = it,
                                    store = store,
                                    progress = progressMap[it.id],
                                    clickEnabled = !(cinemaDesignMode && !adaptive.isTv),
                                    designModeHint = cinemaDesignMode,
                                    onClick = {
                                        if (searchExpanded) {
                                            if (!adaptive.isTv) focusManager.clearFocus()
                                            keyboardController?.hide()
                                            hideSoftKeyboard(view, clearViewFocus = false)
                                        }
                                        if (cinemaDesignMode) {
                                            assignItemTarget = it
                                        } else {
                                            lastOpenedEntryKey = entry.key
                                            onOpenDetail(it)
                                        }
                                    },
                                    onLongClick = if (cinemaDesignMode) null else { { quickActionItem = it } },
                                    modifier = dragModifier
                                        .optionalFocusRequester(
                                            if (entry.key == lastOpenedEntryKey) homeRestoreRequester else null
                                        )
                                )
                            }
                        }
                    }
                }
            }
        }
    }

    if (dragItem != null) {
        DragGhostOverlay(
            item = dragItem!!,
            store = store,
            dragOffset = dragOffset,
            containerRootPos = containerRootPos,
            density = density,
            modifier = Modifier.zIndex(50f)
        )
    }
    }

    quickActionItem?.let { qItem ->
        fun openFromQuickActions(open: (MediaItem) -> Unit) {
            if (openedCol != null) {
                lastOpenedColMovieId = qItem.id
            } else {
                lastOpenedEntryKey = displayEntries.firstOrNull { it.item?.id == qItem.id }?.key
            }
            quickActionItem = null
            open(qItem)
        }
        HomeQuickActionDialog(
            item = qItem,
            onDismiss = { quickActionItem = null },
            onDetail = { openFromQuickActions(onOpenDetail) },
            onPlay = { quickActionItem = null; onPlayItem(qItem, progressMap[qItem.id]?.fid ?: qItem.defaultFid) },
            onAssignFolder = { quickActionItem = null; assignItemTarget = qItem },
            onEdit = { openFromQuickActions(onEditItem) },
            onDelete = { quickActionItem = null; pendingDeleteItem = qItem }
        )
    }

    if (showNewFolderDialog) {
        CustomFolderNameDialog(
            title = "新建自定义文件夹",
            initialName = "",
            confirmLabel = "创建",
            onDismiss = { showNewFolderDialog = false },
            onConfirm = { name ->
                val folder = store.createCustomFolder(name)
                showNewFolderDialog = false
                onStatusMessage("已创建文件夹「${folder.name}」，长按拖动或轻点影片即可放入")
            }
        )
    }

    pendingCreateFolderForItem?.let { dropItem ->
        CustomFolderNameDialog(
            title = "新建文件夹并放入",
            initialName = dropItem.title.take(12),
            confirmLabel = "创建并放入",
            onDismiss = { pendingCreateFolderForItem = null },
            onConfirm = { name ->
                val created = store.createCustomFolder(name)
                store.moveItemToCustomFolder(dropItem.id, created.id)
                pendingCreateFolderForItem = null
                onStatusMessage("已放入新文件夹「${created.name}」")
            }
        )
    }

    renameFolderTarget?.let { folder ->
        CustomFolderNameDialog(
            title = "重命名文件夹",
            initialName = folder.name,
            confirmLabel = "保存",
            onDismiss = { renameFolderTarget = null },
            onConfirm = { name ->
                store.renameCustomFolder(folder.id, name)
                renameFolderTarget = null
            }
        )
    }

    deleteFolderTarget?.let { folder ->
        AlertDialog(
            onDismissRequest = { deleteFolderTarget = null },
            containerColor = ObsidianColors.Surface,
            title = { Text("删除文件夹？", color = ObsidianColors.TextPrimary) },
            text = {
                Text(
                    "仅删除自定义文件夹「${folder.name}」，其中的 ${folder.itemIds.count { it in liveLibraryIds }} 部影片会回到主海报墙，不会删除网盘文件。",
                    color = ObsidianColors.TextSecondary
                )
            },
            confirmButton = {
                Button(
                    onClick = {
                        store.deleteCustomFolder(folder.id)
                        folderBounds.remove(folder.id)
                        dockFolderBounds.remove(folder.id)
                        deleteFolderTarget = null
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Error, contentColor = Color.White),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) { Text("确认删除") }
            },
            dismissButton = {
                TextButton(onClick = { deleteFolderTarget = null }, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                    Text("取消", color = ObsidianColors.TextSecondary)
                }
            }
        )
    }

    assignItemTarget?.let { target ->
        FolderAssignPickerDialog(
            item = target,
            folders = customFolders,
            collections = allCollections,
            libraryIds = liveLibraryIds,
            currentFolderId = customFolders.firstOrNull { it.itemIds.contains(target.id) }?.id,
            onDismiss = { assignItemTarget = null },
            onMoveTo = { folderId ->
                val fName = customFolders.firstOrNull { it.id == folderId }?.name ?: "文件夹"
                store.moveItemToCustomFolder(target.id, folderId)
                assignItemTarget = null
                onStatusMessage("已放入「$fName」")
            },
            onAdoptCollection = { col ->
                store.adoptCollectionAsCustomFolder(col.title, col.items.map { it.id } + target.id)
                assignItemTarget = null
                onStatusMessage("已将「${col.title}」建为自定义文件夹并放入《${target.title}》")
            },
            onRemoveFrom = { folderId ->
                store.removeItemFromCustomFolder(target.id, folderId)
                assignItemTarget = null
                onStatusMessage("已移出文件夹")
            },
            onCreateAndMove = { name ->
                val created = store.createCustomFolder(name)
                store.moveItemToCustomFolder(target.id, created.id)
                assignItemTarget = null
                onStatusMessage("已放入新文件夹「${created.name}」")
            }
        )
    }

    pendingDeleteItem?.let { dItem ->
        HomeDeleteConfirmDialog(
            item = dItem,
            onDismiss = { pendingDeleteItem = null },
            onConfirm = { pendingDeleteItem = null; onDeleteItem(dItem.id) }
        )
    }
}

@Composable
private fun HomeCollectionDrillDown(
    openedCol: MovieCollection,
    progressMap: Map<String, WatchProgress>,
    store: AppStore,
    adaptive: AdaptiveLayout,
    isVisible: Boolean,
    cinemaDesignMode: Boolean = false,
    colEnterToken: Int,
    restoreFocusToken: Int,
    lastOpenedColMovieId: String?,
    contentFocusRequester: FocusRequester?,
    colItemRestoreRequester: FocusRequester,
    onBack: () -> Unit,
    onToggleCinemaDesignMode: () -> Unit = {},
    onPlayItem: (MediaItem, String?) -> Unit,
    onSelectMovie: (MediaItem) -> Unit,
    onLongClickMovie: (MediaItem) -> Unit
) {
    val hPad = adaptive.horizontalPadding
    val colTargetMovieId = remember(openedCol, lastOpenedColMovieId) {
        lastOpenedColMovieId?.takeIf { id -> openedCol.items.any { it.id == id } }
            ?: openedCol.items.firstOrNull()?.id
    }
    LaunchedEffect(openedCol.id, colEnterToken, restoreFocusToken, isVisible) {
        if (!adaptive.isTv || !isVisible) return@LaunchedEffect
        for (waitMs in longArrayOf(60L, 110L, 160L)) {
            delay(waitMs)
            if (runCatching { colItemRestoreRequester.requestFocus() }.isSuccess) break
        }
    }
    Column(modifier = Modifier.fillMaxSize()) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = hPad, vertical = 12.dp)
        ) {
            IconButton(
                onClick = onBack,
                modifier = Modifier
                    .let { m -> if (colTargetMovieId == null) m.optionalFocusRequester(contentFocusRequester) else m }
                    .tvFocusHighlight(CircleShape)
            ) {
                Icon(Icons.AutoMirrored.Rounded.ArrowBack, contentDescription = "返回片库", tint = ObsidianColors.TextPrimary)
            }
            Spacer(Modifier.width(4.dp))
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = openedCol.title,
                    color = ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Text(
                    text = if (cinemaDesignMode) "点击影片即可放入自定义文件夹" else "电影系列合集 · ${openedCol.yearSpan}",
                    color = ObsidianColors.AmberBright,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
            Spacer(Modifier.width(8.dp))
            if (cinemaDesignMode) {
                OutlinedButton(
                    onClick = onToggleCinemaDesignMode,
                    shape = RoundedCornerShape(10.dp),
                    border = BorderStroke(1.dp, ObsidianColors.Amber),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 8.dp),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text("完成设计", color = ObsidianColors.AmberBright, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                }
            } else {
                openedCol.items.firstOrNull()?.let { firstMovie ->
                    Button(
                        onClick = { onPlayItem(firstMovie, progressMap[firstMovie.id]?.fid?.ifBlank { null } ?: firstMovie.defaultFid) },
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text("播第 1 部", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                    }
                }
            }
        }

        LazyVerticalGrid(
            columns = GridCells.Fixed(adaptive.posterColumns),
            contentPadding = PaddingValues(
                start = hPad,
                end = hPad,
                top = 8.dp,
                bottom = if (adaptive.isTv) 88.dp else 24.dp
            ),
            horizontalArrangement = Arrangement.spacedBy(if (adaptive.isTv) 18.dp else 11.dp),
            verticalArrangement = Arrangement.spacedBy(if (adaptive.isTv) 22.dp else 16.dp),
            modifier = Modifier.fillMaxSize()
        ) {
            items(openedCol.items, key = { it.id }) { movie ->
                PosterCard(
                    item = movie,
                    store = store,
                    progress = progressMap[movie.id],
                    designModeHint = cinemaDesignMode,
                    onClick = { onSelectMovie(movie) },
                    onLongClick = if (cinemaDesignMode) null else { { onLongClickMovie(movie) } },
                    modifier = Modifier.optionalFocusRequester(
                        if (movie.id == colTargetMovieId) colItemRestoreRequester else null
                    )
                )
            }
        }
    }
}

@Composable
private fun HomeLibraryTopBar(
    hPad: androidx.compose.ui.unit.Dp,
    adaptive: AdaptiveLayout,
    loggedIn: Boolean,
    nickname: String?,
    libraryCount: Int,
    searchExpanded: Boolean,
    searchQuery: String,
    scanRunning: Boolean,
    cinemaDesignMode: Boolean = false,
    onToggleCinemaDesignMode: () -> Unit = {},
    onSearchQueryChange: (String) -> Unit,
    onExpandSearch: () -> Unit,
    onCloseSearch: () -> Unit,
    onHideIme: () -> Unit,
    searchFieldRequester: FocusRequester,
    searchButtonRequester: FocusRequester,
    searchCloseRequester: FocusRequester,
    onSyncClick: () -> Unit,
    onLoginClick: () -> Unit
) {
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current
    var fieldValue by remember { mutableStateOf(TextFieldValue(searchQuery)) }
    LaunchedEffect(searchQuery) {
        if (fieldValue.text != searchQuery) fieldValue = TextFieldValue(searchQuery)
    }
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(10.dp),
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = hPad, vertical = 12.dp)
    ) {
        if (!searchExpanded || adaptive.sizeClass != ScreenSizeClass.COMPACT) {
            Column(modifier = Modifier.weight(if (!searchExpanded || adaptive.sizeClass == ScreenSizeClass.COMPACT) 1f else 0.7f)) {
                Text(
                    text = "QuarkBox",
                    color = ObsidianColors.Amber,
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.ExtraBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                val subtitle = when {
                    !loggedIn -> "未连接夸克网盘"
                    libraryCount == 0 -> "已登录：${nickname ?: "夸克用户"}"
                    else -> "$libraryCount 部影视 · ${nickname ?: "私人影院"}"
                }
                Text(
                    text = subtitle,
                    color = ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
        }

        if (searchExpanded) {
            OutlinedTextField(
                value = fieldValue,
                onValueChange = {
                    fieldValue = it
                    onSearchQueryChange(it.text)
                },
                singleLine = true,
                placeholder = { Text("搜索片名、演员、导演、类型…", color = ObsidianColors.TextMuted) },
                leadingIcon = { Icon(Icons.Rounded.Search, null, tint = ObsidianColors.TextMuted) },
                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
                keyboardActions = KeyboardActions(
                    onSearch = { onHideIme() },
                    onDone = { onHideIme() }
                ),
                trailingIcon = {
                    IconButton(
                        onClick = onCloseSearch,
                        modifier = Modifier
                            .focusRequester(searchCloseRequester)
                            .tvFocusHighlight(CircleShape)
                    ) {
                        Icon(Icons.Rounded.Close, "关闭搜索", tint = ObsidianColors.TextSecondary)
                    }
                },
                shape = RoundedCornerShape(12.dp),
                colors = OutlinedTextFieldDefaults.colors(
                    focusedBorderColor = ObsidianColors.Amber,
                    unfocusedBorderColor = ObsidianColors.Border,
                    focusedContainerColor = ObsidianColors.Surface,
                    unfocusedContainerColor = ObsidianColors.Surface,
                    focusedTextColor = ObsidianColors.TextPrimary,
                    unfocusedTextColor = ObsidianColors.TextPrimary
                ),
                modifier = Modifier
                    .weight(1f)
                    .height(50.dp)
                    .focusRequester(searchFieldRequester)
                    .onPreviewKeyEvent { event ->
                        if (event.type != KeyEventType.KeyDown) return@onPreviewKeyEvent false
                        when (event.key) {
                            Key.DirectionDown -> {
                                focusManager.moveFocus(FocusDirection.Down)
                                true
                            }
                            Key.DirectionRight -> {
                                if (fieldValue.text.isEmpty() || fieldValue.selection == TextRange(fieldValue.text.length)) {
                                    runCatching { searchCloseRequester.requestFocus() }.isSuccess
                                } else false
                            }
                            Key.DirectionLeft -> {
                                if (fieldValue.text.isEmpty() || fieldValue.selection == TextRange(0)) {
                                    focusManager.moveFocus(FocusDirection.Left)
                                    true
                                } else false
                            }
                            Key.Back -> {
                                onCloseSearch()
                                fieldValue = TextFieldValue("")
                                keyboardController?.hide()
                                hideSoftKeyboard(view, clearViewFocus = false)
                                true
                            }
                            else -> false
                        }
                    }
            )
        } else {
            OutlinedButton(
                onClick = onExpandSearch,
                shape = RoundedCornerShape(12.dp),
                border = BorderStroke(1.dp, ObsidianColors.Border),
                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                modifier = Modifier
                    .focusRequester(searchButtonRequester)
                    .tvFocusHighlight(RoundedCornerShape(12.dp))
            ) {
                Icon(Icons.Rounded.Search, "搜索", tint = ObsidianColors.TextPrimary, modifier = Modifier.size(18.dp))
                if (adaptive.sizeClass != ScreenSizeClass.COMPACT) {
                    Spacer(Modifier.width(6.dp))
                    Text("搜索", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelLarge)
                }
            }
        }

        if (loggedIn) {
            OutlinedButton(
                onClick = onToggleCinemaDesignMode,
                shape = RoundedCornerShape(10.dp),
                border = BorderStroke(
                    1.dp,
                    if (cinemaDesignMode) ObsidianColors.Amber else ObsidianColors.Border
                ),
                contentPadding = PaddingValues(
                    horizontal = if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 10.dp else 12.dp,
                    vertical = 8.dp
                ),
                colors = ButtonDefaults.outlinedButtonColors(
                    containerColor = if (cinemaDesignMode) ObsidianColors.AmberDim else Color.Transparent,
                    contentColor = if (cinemaDesignMode) ObsidianColors.AmberBright else ObsidianColors.TextPrimary
                ),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                Icon(
                    imageVector = if (cinemaDesignMode) Icons.Rounded.CheckCircle else Icons.Rounded.Edit,
                    contentDescription = if (cinemaDesignMode) "完成设计" else "自设计私人影院",
                    tint = if (cinemaDesignMode) ObsidianColors.AmberBright else ObsidianColors.Amber,
                    modifier = Modifier.size(16.dp)
                )
                Spacer(Modifier.width(4.dp))
                Text(
                    text = when {
                        cinemaDesignMode && adaptive.sizeClass == ScreenSizeClass.COMPACT -> "完成"
                        cinemaDesignMode -> "完成设计"
                        adaptive.sizeClass == ScreenSizeClass.COMPACT -> "设计影院"
                        else -> "自设计私人影院"
                    },
                    color = if (cinemaDesignMode) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.labelLarge,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    softWrap = false
                )
            }
            IconButton(
                onClick = onSyncClick,
                modifier = Modifier.tvFocusHighlight(CircleShape)
            ) {
                Icon(
                    imageVector = Icons.Rounded.Sync,
                    contentDescription = "同步片库",
                    tint = if (scanRunning) ObsidianColors.Amber else ObsidianColors.TextPrimary
                )
            }
        } else {
            Button(
                onClick = onLoginClick,
                colors = ButtonDefaults.buttonColors(
                    containerColor = ObsidianColors.Amber,
                    contentColor = ObsidianColors.OnAmber
                ),
                shape = RoundedCornerShape(10.dp),
                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 8.dp),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
            ) {
                Text("登录", fontWeight = FontWeight.Bold)
            }
        }
    }
}

@Composable
private fun HomeFilterSortBar(
    adaptive: AdaptiveLayout,
    activeFilter: LibraryFilter,
    activeSort: LibrarySort,
    groupCollections: Boolean,
    showCollectionsToggle: Boolean,
    showSortMenu: Boolean,
    filterRowFocusRequester: FocusRequester,
    onSelectFilter: (LibraryFilter) -> Unit,
    onToggleCollections: () -> Unit,
    onShowSortMenuChange: (Boolean) -> Unit,
    onSelectSort: (LibrarySort) -> Unit
) {
    val isCompact = adaptive.sizeClass == ScreenSizeClass.COMPACT

    @Composable
    fun filterChipsLazyRow(rowModifier: Modifier) {
        LazyRow(
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            modifier = rowModifier
        ) {
            items(LibraryFilter.entries) { f ->
                val selected = activeFilter == f
                FilterChip(
                    selected = selected,
                    onClick = { onSelectFilter(f) },
                    modifier = Modifier
                        .let { m ->
                            if (f == LibraryFilter.ALL) m.focusRequester(filterRowFocusRequester)
                            else m
                        }
                        .tvFocusHighlight(RoundedCornerShape(8.dp)),
                    label = {
                        Text(
                            text = f.label,
                            fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                            maxLines = 1,
                            softWrap = false
                        )
                    },
                    colors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = ObsidianColors.AmberDim,
                        selectedLabelColor = ObsidianColors.AmberBright,
                        containerColor = ObsidianColors.Surface,
                        labelColor = ObsidianColors.TextSecondary
                    ),
                    border = FilterChipDefaults.filterChipBorder(
                        enabled = true,
                        selected = selected,
                        borderColor = ObsidianColors.Border,
                        selectedBorderColor = ObsidianColors.Amber.copy(alpha = 0.6f)
                    )
                )
            }
        }
    }

    @Composable
    fun collectionChip(startPad: androidx.compose.ui.unit.Dp) {
        if (showCollectionsToggle) {
            FilterChip(
                selected = groupCollections,
                onClick = onToggleCollections,
                label = {
                    Text(
                        text = if (isCompact) "系列合集" else "合集",
                        fontWeight = if (groupCollections) FontWeight.Bold else FontWeight.Medium,
                        maxLines = 1,
                        softWrap = false
                    )
                },
                colors = FilterChipDefaults.filterChipColors(
                    selectedContainerColor = ObsidianColors.AmberDim,
                    selectedLabelColor = ObsidianColors.AmberBright,
                    containerColor = ObsidianColors.Surface,
                    labelColor = ObsidianColors.TextSecondary
                ),
                border = FilterChipDefaults.filterChipBorder(
                    enabled = true,
                    selected = groupCollections,
                    borderColor = ObsidianColors.Border,
                    selectedBorderColor = ObsidianColors.Amber.copy(alpha = 0.6f)
                ),
                modifier = Modifier.padding(start = startPad).tvFocusHighlight(RoundedCornerShape(8.dp))
            )
        }
    }

    @Composable
    fun sortDropdownBox() {
        Box {
            TextButton(
                onClick = { onShowSortMenuChange(true) },
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
            ) {
                Icon(Icons.AutoMirrored.Rounded.Sort, null, tint = ObsidianColors.Amber, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(4.dp))
                Text(activeSort.label, color = ObsidianColors.TextSecondary, maxLines = 1, softWrap = false)
            }
            DropdownMenu(
                expanded = showSortMenu,
                onDismissRequest = { onShowSortMenuChange(false) },
                containerColor = ObsidianColors.SurfaceElevated
            ) {
                LibrarySort.entries.forEach { s ->
                    DropdownMenuItem(
                        text = {
                            Text(
                                s.label,
                                color = if (s == activeSort) ObsidianColors.Amber else ObsidianColors.TextPrimary
                            )
                        },
                        onClick = {
                            onSelectSort(s)
                            onShowSortMenuChange(false)
                        }
                    )
                }
            }
        }
    }

    if (isCompact) {
        // Two-row compact layout eliminates clipping/occlusion of category FilterChips on narrow phones
        Column(modifier = Modifier.fillMaxWidth()) {
            filterChipsLazyRow(Modifier.fillMaxWidth())
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth()
            ) {
                collectionChip(startPad = 0.dp)
                Spacer(Modifier.weight(1f))
                sortDropdownBox()
            }
        }
    } else {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.fillMaxWidth()
        ) {
            filterChipsLazyRow(Modifier.weight(1f))
            collectionChip(startPad = 8.dp)
            Spacer(Modifier.width(4.dp))
            sortDropdownBox()
        }
    }
}

@Composable
private fun HomeQuickActionDialog(
    item: MediaItem,
    onDismiss: () -> Unit,
    onDetail: () -> Unit,
    onPlay: () -> Unit,
    onAssignFolder: () -> Unit = {},
    onEdit: () -> Unit,
    onDelete: () -> Unit
) {
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ObsidianColors.Surface,
        title = { Text(item.title, color = ObsidianColors.TextPrimary, maxLines = 1, overflow = TextOverflow.Ellipsis) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(
                    onClick = onPlay,
                    colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                    modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                ) { Text("立即播放", fontWeight = FontWeight.Bold) }
                OutlinedButton(
                    onClick = onDetail,
                    modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text("查看详情", color = ObsidianColors.TextPrimary)
                }
                OutlinedButton(
                    onClick = onAssignFolder,
                    border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                    modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Icon(Icons.Rounded.Folder, null, tint = ObsidianColors.Amber, modifier = Modifier.size(17.dp))
                    Spacer(Modifier.width(6.dp))
                    Text("放入文件夹", color = ObsidianColors.AmberBright)
                }
                OutlinedButton(
                    onClick = onEdit,
                    modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text("编辑片名 / 海报 / 简介", color = ObsidianColors.AmberBright)
                }
                OutlinedButton(
                    onClick = onDelete,
                    border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.6f)),
                    modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text("从本地片库移除", color = ObsidianColors.Error)
                }
            }
        },
        confirmButton = {},
        dismissButton = {
            TextButton(onClick = onDismiss, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) { Text("关闭", color = ObsidianColors.TextMuted) }
        }
    )
}

@Composable
private fun HomeDeleteConfirmDialog(
    item: MediaItem,
    onDismiss: () -> Unit,
    onConfirm: () -> Unit
) {
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ObsidianColors.Surface,
        title = { Text("从本地片库移除？", color = ObsidianColors.TextPrimary) },
        text = { Text("仅移除本地索引与记录，不会删除网盘原文件：《${item.title}》", color = ObsidianColors.TextSecondary) },
        confirmButton = {
            Button(
                onClick = onConfirm,
                colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Error, contentColor = Color.White),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
            ) { Text("确认移除") }
        },
        dismissButton = {
            TextButton(onClick = onDismiss, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) { Text("取消", color = ObsidianColors.TextSecondary) }
        }
    )
}

/* ==================== Continue Watching Tab ==================== */

@Composable
fun ContinueWatchingScreen(
    library: List<MediaItem>,
    progressMap: Map<String, WatchProgress>,
    store: AppStore,
    adaptive: AdaptiveLayout,
    contentFocusRequester: FocusRequester? = null,
    onPlayItem: (MediaItem, String) -> Unit,
    onOpenDetail: (MediaItem) -> Unit,
    onRemoveProgress: (String) -> Unit,
    onBrowseLibrary: () -> Unit = {}
) {
    val entries = remember(library, progressMap) {
        val byId = library.associateBy { it.id }
        progressMap.values
            .filter { byId.containsKey(it.itemId) && it.positionMs > 0L }
            .sortedByDescending { it.updatedAt }
            .mapNotNull { p -> byId[p.itemId]?.let { it to p } }
    }

    val hPad = adaptive.horizontalPadding

    Column(modifier = Modifier.fillMaxSize()) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = hPad, vertical = 16.dp)
        ) {
            Icon(Icons.Rounded.History, null, tint = ObsidianColors.Amber, modifier = Modifier.size(24.dp))
            Spacer(Modifier.width(10.dp))
            Text("观看记录", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.headlineMedium)
            Spacer(Modifier.weight(1f))
            if (entries.isNotEmpty()) {
                Text("${entries.size} 条记录", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelLarge)
            }
        }

        if (entries.isEmpty()) {
            Box(
                modifier = Modifier.fillMaxSize().padding(horizontal = hPad),
                contentAlignment = Alignment.Center
            ) {
                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Icon(
                        Icons.Rounded.PlayCircle,
                        null,
                        tint = ObsidianColors.TextMuted.copy(alpha = 0.5f),
                        modifier = Modifier.size(54.dp)
                    )
                    Spacer(Modifier.height(12.dp))
                    Text("还没有观看记录", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.titleMedium)
                    Spacer(Modifier.height(4.dp))
                    Text(
                        "开始观看任意影片后，这里会自动记录续播进度",
                        color = ObsidianColors.TextMuted,
                        style = MaterialTheme.typography.bodyMedium,
                        textAlign = androidx.compose.ui.text.style.TextAlign.Center
                    )
                    Spacer(Modifier.height(16.dp))
                    OutlinedButton(
                        onClick = onBrowseLibrary,
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                        modifier = Modifier
                            .optionalFocusRequester(contentFocusRequester)
                            .tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text("前往片库挑选影片", color = ObsidianColors.AmberBright, fontWeight = FontWeight.SemiBold)
                    }
                }
            }
        } else {
            LazyVerticalGrid(
                columns = GridCells.Fixed(adaptive.continueGridColumns),
                contentPadding = PaddingValues(
                    start = hPad,
                    end = hPad,
                    top = 8.dp,
                    bottom = if (adaptive.isTv) 72.dp else 24.dp
                ),
                horizontalArrangement = Arrangement.spacedBy(14.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier.fillMaxSize()
            ) {
                items(entries.size, key = { idx -> entries[idx].first.id }) { idx ->
                    val (item, prog) = entries[idx]
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        ContinueWatchingCard(
                            item = item,
                            progress = prog,
                            store = store,
                            onPlay = { onPlayItem(item, prog.fid.ifBlank { item.defaultFid }) },
                            onOpenDetail = { onOpenDetail(item) },
                            primaryFocusRequester = if (idx == 0) contentFocusRequester else null,
                            modifier = Modifier.weight(1f)
                        )
                        IconButton(
                            onClick = { onRemoveProgress(item.id) },
                            modifier = Modifier.tvFocusHighlight(CircleShape)
                        ) {
                            Icon(
                                Icons.Rounded.DeleteOutline,
                                contentDescription = "删除记录",
                                tint = ObsidianColors.TextMuted
                            )
                        }
                    }
                }
            }
        }
    }
}

/* ==================== Cloud Drive Folder Browser ==================== */

private data class CloudDirNavState(
    val firstVisibleIndex: Int = 0,
    val firstVisibleOffset: Int = 0,
    val focusedFid: String? = null
)

@Composable
fun CloudBrowserScreen(
    quarkClient: QuarkClient,
    netdisk115Client: Netdisk115Client,
    baiduClient: BaiduClient = QuarkBoxApp.instance.baiduClient,
    config: AppConfig,
    quarkLoggedIn: Boolean,
    net115LoggedIn: Boolean,
    adaptive: AdaptiveLayout,
    contentFocusRequester: FocusRequester? = null,
    isVisible: Boolean = true,
    sidebarFocusRequester: FocusRequester? = null,
    requestedProvider: String? = null,
    requestedProviderToken: Int = 0,
    onLoginClick: (String) -> Unit,
    onSaveRootsAndScan: (List<ScanRoot>) -> Unit,
    onAppendRootAndScan: (ScanRoot) -> Unit = {},
    onRemoveSavedRoot: (ScanRoot) -> Unit = {},
    onDirectPlayFile: (QuarkFileEntry) -> Unit
) {
    val scope = rememberCoroutineScope()
    val baiduLoggedIn = config.cookiesBaidu.contains("BDUSS=")
    var activeProvider by remember {
        mutableStateOf(
            when {
                requestedProvider != null -> requestedProvider
                quarkLoggedIn -> "quark"
                net115LoggedIn -> "115"
                baiduLoggedIn -> "baidu"
                else -> "quark"
            }
        )
    }
    LaunchedEffect(requestedProviderToken) {
        if (requestedProviderToken > 0 && !requestedProvider.isNullOrBlank()) {
            activeProvider = requestedProvider
        }
    }
    val providerLoggedIn = when (activeProvider) {
        "115" -> net115LoggedIn
        "baidu" -> baiduLoggedIn
        else -> quarkLoggedIn
    }
    val providerBreadcrumbs = remember {
        mapOf(
            "quark" to mutableStateListOf(ScanRoot("0", "夸克全部文件", "/", "quark")),
            "115" to mutableStateListOf(ScanRoot("0", "115 全部文件", "/", "115")),
            "baidu" to mutableStateListOf(ScanRoot("/", "百度全部文件", "/", "baidu"))
        )
    }
    val providerDirMemory = remember {
        mutableMapOf<String, MutableMap<String, CloudDirNavState>>()
    }
    val breadcrumbs = providerBreadcrumbs.getValue(activeProvider)
    val currentDir = breadcrumbs.last()
    val dirMemory = providerDirMemory.getOrPut(activeProvider) { mutableMapOf() }
    val listState = rememberLazyListState()
    val providerCaches = remember {
        mutableMapOf<String, MutableMap<String, List<QuarkFileEntry>>>()
    }
    var pendingRestore by remember { mutableStateOf<CloudDirNavState?>(null) }
    var focusedRowFid by remember(activeProvider, currentDir.fid) { mutableStateOf<String?>(null) }
    var navFocusRequestToken by remember { mutableIntStateOf(0) }
    var consumedNavToken by remember { mutableIntStateOf(-1) }
    var loadSeq by remember { mutableIntStateOf(0) }
    var cloudPaneHasFocus by remember { mutableStateOf(false) }
    var pendingRemoveRoot by remember { mutableStateOf<ScanRoot?>(null) }
    val targetRowFocusRequester = remember { FocusRequester() }
    val backUpFocusRequester = remember { FocusRequester() }
    val loadingHoldRequester = remember { FocusRequester() }

    // Bind the first rendered list to this directory, even when two cached lists have the same size.
    val cachedEntries = providerCaches[activeProvider]?.get(currentDir.fid)
    var entries by remember(activeProvider, currentDir.fid) { mutableStateOf(cachedEntries.orEmpty()) }
    var loading by remember(activeProvider, currentDir.fid) { mutableStateOf(providerLoggedIn && cachedEntries == null) }
    var errorMsg by remember(activeProvider, currentDir.fid) { mutableStateOf("") }
    var selectedRoots by remember(config.scanRoots) {
        mutableStateOf(config.scanRoots.associateBy { "${it.provider}:${it.fid}" })
    }

    fun savePosition(focusedFid: String?) {
        dirMemory[currentDir.fid] = CloudDirNavState(
            firstVisibleIndex = listState.firstVisibleItemIndex,
            firstVisibleOffset = listState.firstVisibleItemScrollOffset,
            focusedFid = focusedFid
        )
    }

    fun switchProvider(provider: String) {
        if (provider == activeProvider) return
        if (entries.isNotEmpty()) savePosition(focusedRowFid ?: pendingRestore?.focusedFid)
        loadSeq++
        pendingRestore = providerDirMemory[provider]?.get(providerBreadcrumbs.getValue(provider).last().fid)
        navFocusRequestToken++
        activeProvider = provider
    }

    fun navigateIntoDir(entry: QuarkFileEntry) {
        savePosition(entry.fid)
        pendingRestore = null
        navFocusRequestToken++
        breadcrumbs.add(ScanRoot(entry.fid, entry.name, entry.path, entry.provider))
    }

    fun navigateBackToIndex(targetIdx: Int) {
        if (targetIdx !in 0 until breadcrumbs.lastIndex) return
        val targetDir = breadcrumbs[targetIdx]
        pendingRestore = dirMemory[targetDir.fid]
        navFocusRequestToken++
        while (breadcrumbs.size > targetIdx + 1) {
            breadcrumbs.removeAt(breadcrumbs.lastIndex)
        }
    }

    BackHandler(enabled = isVisible && breadcrumbs.size > 1) {
        navigateBackToIndex(breadcrumbs.lastIndex - 1)
    }

    fun loadFolder(dir: ScanRoot, forceRefresh: Boolean = false) {
        val targetProvider = activeProvider
        if (dir.provider != targetProvider) return
        val seq = ++loadSeq
        fun isCurrent() = seq == loadSeq && targetProvider == activeProvider
        if (!isCurrent()) return
        errorMsg = ""
        if (!providerLoggedIn) {
            entries = emptyList()
            loading = false
            return
        }
        val dirEntriesCache = providerCaches.getOrPut(targetProvider) { mutableMapOf() }
        val cached = if (!forceRefresh) dirEntriesCache[dir.fid] else null
        entries = cached.orEmpty()
        loading = cached == null
        scope.launch {
            try {
                val rawList = when (targetProvider) {
                    "115" -> netdisk115Client.listDir(dir.fid)
                    "baidu" -> baiduClient.listDir(if (dir.fid == "0") "/" else dir.fid)
                    else -> quarkClient.listDir(dir.fid)
                }
                if (!isCurrent()) return@launch
                val prefix = if (dir.path == "/") "" else dir.path.trimEnd('/')
                val mapped = rawList.map {
                    it.copy(path = "$prefix/${it.name}", provider = targetProvider)
                }
                dirEntriesCache[dir.fid] = mapped
                entries = mapped
            } catch (e: Exception) {
                if (isCurrent() && cached == null) {
                    errorMsg = e.message ?: "读取目录失败"
                }
            } finally {
                if (isCurrent()) {
                    loading = false
                }
            }
        }
    }

    LaunchedEffect(activeProvider, quarkLoggedIn, net115LoggedIn, baiduLoggedIn, currentDir.fid) {
        loadFolder(currentDir)
    }

    val navToken = navFocusRequestToken
    LaunchedEffect(activeProvider, loading, navToken, isVisible) {
        if (isVisible && loading && adaptive.isTv && navToken != consumedNavToken && cloudPaneHasFocus) {
            runCatching { loadingHoldRequester.requestFocus() }
        }
    }

    val targetFocusIndex = remember(entries, pendingRestore) {
        val saved = pendingRestore
        val fid = saved?.focusedFid
        if (fid != null) entries.indexOfFirst { it.fid == fid }.coerceAtLeast(0)
        else (saved?.firstVisibleIndex ?: 0).coerceAtMost(entries.lastIndex.coerceAtLeast(0))
    }
    // A cache refresh can change the list while the focus request is pending.
    LaunchedEffect(activeProvider, currentDir.fid, loading, navToken, isVisible) {
        if (!providerLoggedIn || loading || !isVisible || navToken == consumedNavToken) return@LaunchedEffect
        val requestFocus = adaptive.isTv && cloudPaneHasFocus
        if (entries.isNotEmpty()) {
            val saved = pendingRestore
            if (saved != null) {
                listState.scrollToItem(
                    saved.firstVisibleIndex.coerceIn(0, entries.lastIndex),
                    saved.firstVisibleOffset
                )
                if (listState.layoutInfo.visibleItemsInfo.none { it.index == targetFocusIndex }) {
                    listState.scrollToItem((targetFocusIndex - 1).coerceAtLeast(0), 0)
                }
            } else if (navToken > 0) {
                listState.scrollToItem(0, 0)
            }
            if (requestFocus) {
                for (waitMs in longArrayOf(30L, 70L, 120L, 180L)) {
                    delay(waitMs)
                    if (runCatching { targetRowFocusRequester.requestFocus() }.isSuccess) break
                }
            }
        } else if (requestFocus && breadcrumbs.size > 1) {
            delay(50L)
            runCatching { backUpFocusRequester.requestFocus() }
        }
        consumedNavToken = navToken
    }

    val hPad = adaptive.horizontalPadding

    Column(
        modifier = Modifier
            .fillMaxSize()
            .onFocusChanged { cloudPaneHasFocus = it.hasFocus }
    ) {
        LaunchedEffect(cloudPaneHasFocus) {
            if (!cloudPaneHasFocus && entries.isNotEmpty()) {
                savePosition(focusedRowFid ?: pendingRestore?.focusedFid)
            }
        }
        val isCompact = adaptive.sizeClass == ScreenSizeClass.COMPACT
        @Composable
        fun cloudActionButtons(modifier: Modifier = Modifier) {
            Row(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically,
                modifier = modifier
            ) {
                IconButton(
                    onClick = { loadFolder(currentDir, forceRefresh = true) },
                    modifier = Modifier.size(38.dp).tvFocusHighlight(CircleShape)
                ) {
                    Icon(Icons.Rounded.Refresh, contentDescription = "刷新目录", tint = ObsidianColors.TextSecondary)
                }
                OutlinedButton(
                    onClick = { onAppendRootAndScan(currentDir) },
                    border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.65f)),
                    shape = RoundedCornerShape(10.dp),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 8.dp),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Icon(Icons.Rounded.Add, null, tint = ObsidianColors.AmberBright, modifier = Modifier.size(16.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("追加此目录", color = ObsidianColors.AmberBright, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false)
                }
                Button(
                    onClick = {
                        val list = if (selectedRoots.isEmpty()) listOf(currentDir) else selectedRoots.values.toList()
                        onSaveRootsAndScan(list)
                    },
                    colors = ButtonDefaults.buttonColors(
                        containerColor = ObsidianColors.Amber,
                        contentColor = ObsidianColors.OnAmber
                    ),
                    shape = RoundedCornerShape(10.dp),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Icon(Icons.Rounded.Sync, null, modifier = Modifier.size(17.dp))
                    Spacer(Modifier.width(5.dp))
                    Text(
                        if (selectedRoots.isEmpty()) "扫描本目录" else "同步所选 (${selectedRoots.size})",
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                }
            }
        }

        // Header + Action button
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = hPad, vertical = 12.dp)
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth()
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = when (activeProvider) {
                            "115" -> "115 网盘目录"
                            "baidu" -> "百度网盘目录"
                            else -> "夸克网盘目录"
                        },
                        color = ObsidianColors.TextPrimary,
                        style = MaterialTheme.typography.headlineMedium,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    Text(
                        text = if (selectedRoots.isEmpty()) "勾选影视文件夹加入片库，或直接点击视频播放"
                        else "已选 ${selectedRoots.size} 个同步目录：${selectedRoots.values.joinToString("、") { providerBadge(it.provider) + it.name }}",
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.labelMedium,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                if (providerLoggedIn && !isCompact) {
                    Spacer(Modifier.width(12.dp))
                    cloudActionButtons()
                }
            }
            if (providerLoggedIn && isCompact) {
                Spacer(Modifier.height(8.dp))
                cloudActionButtons(Modifier.fillMaxWidth())
            }
        }

        // Cloud Provider Switcher Bar (LazyRow prevents clipping on 360dp phones)
        LazyRow(
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            contentPadding = PaddingValues(horizontal = hPad),
            modifier = Modifier
                .fillMaxWidth()
                .padding(bottom = 8.dp)
        ) {
            item {
                FilterChip(
                    selected = activeProvider == "quark",
                    onClick = { switchProvider("quark") },
                    label = {
                        Text(
                            text = if (quarkLoggedIn) (if (isCompact) "夸克 · 已连" else "夸克网盘 · 已连") else "夸克网盘",
                            maxLines = 1,
                            softWrap = false
                        )
                    },
                    modifier = Modifier
                        .let { m -> if (providerLoggedIn && entries.isEmpty()) m.optionalFocusRequester(contentFocusRequester) else m }
                        .let { m -> if (sidebarFocusRequester != null) m.focusProperties { left = sidebarFocusRequester } else m }
                        .tvFocusHighlight(RoundedCornerShape(8.dp)),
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
                    selected = activeProvider == "115",
                    onClick = { switchProvider("115") },
                    label = {
                        Text(
                            text = if (net115LoggedIn) (if (isCompact) "115 · 已连" else "115 网盘 · 已连") else "115 网盘",
                            maxLines = 1,
                            softWrap = false
                        )
                    },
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
                    selected = activeProvider == "baidu",
                    onClick = { switchProvider("baidu") },
                    label = {
                        Text(
                            text = if (baiduLoggedIn) (if (isCompact) "百度 · 已连" else "百度网盘 · 已连") else "百度网盘",
                            maxLines = 1,
                            softWrap = false
                        )
                    },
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

        // Saved scan root chips for quick inspection & removal
        if (config.scanRoots.isNotEmpty()) {
            LazyRow(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                contentPadding = PaddingValues(horizontal = hPad),
                modifier = Modifier.fillMaxWidth().padding(bottom = 8.dp)
            ) {
                items(config.scanRoots, key = { "${it.provider}:${it.fid}" }) { sr ->
                    FilterChip(
                        selected = true,
                        onClick = { pendingRemoveRoot = sr },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                        label = {
                            Text("${providerBadge(sr.provider)} ${sr.name}", maxLines = 1, softWrap = false)
                        },
                        trailingIcon = {
                            Icon(Icons.Rounded.Close, contentDescription = "移除目录", modifier = Modifier.size(15.dp))
                        },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = ObsidianColors.SurfaceElevated,
                            selectedLabelColor = ObsidianColors.TextPrimary
                        )
                    )
                }
            }
        }
        pendingRemoveRoot?.let { rm ->
            AlertDialog(
                onDismissRequest = { pendingRemoveRoot = null },
                containerColor = ObsidianColors.Surface,
                title = { Text("移除同步目录？", color = ObsidianColors.TextPrimary) },
                text = { Text("确定要从同步目录列表移除「${providerBadge(rm.provider)} ${rm.name}」吗？", color = ObsidianColors.TextSecondary) },
                confirmButton = {
                    Button(
                        onClick = {
                            pendingRemoveRoot = null
                            onRemoveSavedRoot(rm)
                        },
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Error, contentColor = Color.White),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) { Text("移除") }
                },
                dismissButton = {
                    TextButton(onClick = { pendingRemoveRoot = null }, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                        Text("取消", color = ObsidianColors.TextSecondary)
                    }
                }
            )
        }

        if (!providerLoggedIn) {
            Box(modifier = Modifier.fillMaxSize().padding(hPad), contentAlignment = Alignment.Center) {
                EmptyLibraryPrompt(
                    loggedIn = false,
                    primaryFocusRequester = contentFocusRequester,
                    providerLabel = when (activeProvider) {
                        "115" -> "115 网盘"
                        "baidu" -> "百度网盘"
                        else -> "夸克网盘"
                    },
                    onLoginClick = { onLoginClick(activeProvider) },
                    onChooseFolders = {},
                    onScanAll = {}
                )
            }
            return
        }

        // Breadcrumb Navigation Bar with Back button
        LazyRow(
            contentPadding = PaddingValues(horizontal = hPad),
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .background(ObsidianColors.Surface)
                .padding(vertical = 8.dp)
        ) {
            if (breadcrumbs.size > 1) {
                item {
                    OutlinedButton(
                        onClick = { navigateBackToIndex(breadcrumbs.lastIndex - 1) },
                        border = BorderStroke(1.dp, ObsidianColors.Border),
                        shape = RoundedCornerShape(8.dp),
                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp),
                        modifier = Modifier
                            .padding(end = 8.dp)
                            .height(30.dp)
                            .focusRequester(backUpFocusRequester)
                            .let { m -> if (sidebarFocusRequester != null) m.focusProperties { left = sidebarFocusRequester } else m }
                            .tvFocusHighlight(RoundedCornerShape(8.dp))
                    ) {
                        Icon(Icons.AutoMirrored.Rounded.ArrowBack, null, tint = ObsidianColors.AmberBright, modifier = Modifier.size(14.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("返回上一级", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelMedium)
                    }
                }
            }
            items(breadcrumbs.size) { index ->
                val crumb = breadcrumbs[index]
                val isLast = index == breadcrumbs.lastIndex
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        text = crumb.name,
                        color = if (isLast) ObsidianColors.AmberBright else ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.labelLarge,
                        modifier = Modifier
                            .clip(RoundedCornerShape(6.dp))
                            .tvFocusHighlight(RoundedCornerShape(6.dp))
                            .clickable(enabled = !isLast) {
                                navigateBackToIndex(index)
                            }
                            .padding(horizontal = 6.dp, vertical = 4.dp)
                    )
                    if (!isLast) {
                        Icon(
                            Icons.Rounded.ChevronRight,
                            null,
                            tint = ObsidianColors.TextMuted,
                            modifier = Modifier.size(16.dp)
                        )
                    }
                }
            }
        }
        HorizontalDivider(color = ObsidianColors.BorderSubtle)

        when {
            loading -> {
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .focusRequester(loadingHoldRequester)
                        .focusable(),
                    contentAlignment = Alignment.Center
                ) {
                    CircularProgressIndicator(color = ObsidianColors.Amber)
                }
            }
            errorMsg.isNotBlank() -> {
                Box(modifier = Modifier.fillMaxSize().padding(24.dp), contentAlignment = Alignment.Center) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(errorMsg, color = ObsidianColors.Error)
                        Spacer(Modifier.height(12.dp))
                        OutlinedButton(
                            onClick = {
                                navFocusRequestToken++
                                loadFolder(currentDir, forceRefresh = true)
                            },
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Icon(Icons.Rounded.Refresh, null, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("重新加载", color = ObsidianColors.TextPrimary)
                        }
                    }
                }
            }
            entries.isEmpty() -> {
                Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                    Text("此文件夹为空", color = ObsidianColors.TextMuted)
                }
            }
            else -> {
                LazyColumn(
                    state = listState,
                    contentPadding = PaddingValues(
                        start = hPad,
                        end = hPad,
                        top = 10.dp,
                        bottom = if (adaptive.isTv) 88.dp else 24.dp
                    ),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.fillMaxSize()
                ) {
                    items(entries.size, key = { idx -> "${entries[idx].provider}:${entries[idx].fid}" }) { idx ->
                        val entry = entries[idx]
                        val rootKey = "${entry.provider}:${entry.fid}"
                        val checked = selectedRoots.containsKey(rootKey)
                        val isTargetRow = idx == targetFocusIndex
                        CloudBrowserEntryRow(
                            entry = entry,
                            checked = checked,
                            rowFocusRequester = if (isTargetRow) targetRowFocusRequester else null,
                            onFocused = { focusedRowFid = entry.fid },
                            contentFocusRequester = if (isTargetRow) contentFocusRequester else null,
                            sidebarFocusRequester = sidebarFocusRequester,
                            onEnterDir = { navigateIntoDir(entry) },
                            onDirectPlay = { onDirectPlayFile(entry) },
                            onToggleRoot = {
                                selectedRoots = selectedRoots.toMutableMap().apply {
                                    if (checked) remove(rootKey)
                                    else put(rootKey, ScanRoot(entry.fid, entry.name, entry.path, entry.provider))
                                }
                            }
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun CloudBrowserEntryRow(
    entry: QuarkFileEntry,
    checked: Boolean,
    rowFocusRequester: FocusRequester?,
    onFocused: () -> Unit,
    contentFocusRequester: FocusRequester?,
    sidebarFocusRequester: FocusRequester?,
    onEnterDir: () -> Unit,
    onDirectPlay: () -> Unit,
    onToggleRoot: () -> Unit
) {
    val isVideo = !entry.isDir && MediaParser.isVideoOrDisc(entry.name)
    val isSub = !entry.isDir && MediaParser.isSubtitle(entry.name)

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier.fillMaxWidth()
    ) {
        Surface(
            enabled = entry.isDir || isVideo,
            onClick = {
                when {
                    entry.isDir -> onEnterDir()
                    isVideo -> onDirectPlay()
                }
            },
            shape = RoundedCornerShape(12.dp),
            color = ObsidianColors.Surface,
            border = BorderStroke(
                1.dp,
                if (checked) ObsidianColors.Amber.copy(alpha = 0.65f) else ObsidianColors.BorderSubtle
            ),
            modifier = Modifier
                .weight(1f)
                .onFocusChanged { if (it.isFocused) onFocused() }
                .optionalFocusRequester(rowFocusRequester)
                .optionalFocusRequester(contentFocusRequester)
                .let { m -> if (sidebarFocusRequester != null) m.focusProperties { left = sidebarFocusRequester } else m }
                .tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.015f)
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.padding(horizontal = 14.dp, vertical = 12.dp)
            ) {
                Icon(
                    imageVector = when {
                        entry.isDir -> Icons.Rounded.Folder
                        isVideo -> Icons.Rounded.Movie
                        isSub -> Icons.Rounded.Subtitles
                        else -> Icons.Rounded.Description
                    },
                    contentDescription = null,
                    tint = when {
                        entry.isDir -> ObsidianColors.Amber
                        isVideo -> ObsidianColors.Info
                        isSub -> ObsidianColors.Success
                        else -> ObsidianColors.TextMuted
                    },
                    modifier = Modifier.size(26.dp)
                )
                Spacer(Modifier.width(12.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = entry.name,
                        color = ObsidianColors.TextPrimary,
                        style = MaterialTheme.typography.titleMedium,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    val sub = when {
                        entry.isDir -> "文件夹 · 点击进入"
                        isVideo -> "${formatFileSize(entry.size)} · 点击直接播放"
                        isSub -> "外挂字幕 · ${formatFileSize(entry.size)}"
                        else -> formatFileSize(entry.size)
                    }
                    Text(sub, color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                }

                if (isVideo) {
                    Icon(
                        Icons.Rounded.PlayCircle,
                        contentDescription = "播放",
                        tint = ObsidianColors.Amber,
                        modifier = Modifier.size(24.dp)
                    )
                }
            }
        }

        if (entry.isDir) {
            IconButton(
                onClick = onToggleRoot,
                modifier = Modifier.tvFocusHighlight(CircleShape)
            ) {
                Icon(
                    imageVector = if (checked) Icons.Rounded.CheckCircle else Icons.Rounded.RadioButtonUnchecked,
                    contentDescription = "选为影视目录",
                    tint = if (checked) ObsidianColors.Amber else ObsidianColors.TextMuted
                )
            }
        }
    }
}

/* ==================== Adaptive Settings Screen ==================== */

/* ==================== 「自设计私人影院」 Design Mode Components ==================== */

@Composable
private fun StickyFolderDropDock(
    hPad: androidx.compose.ui.unit.Dp,
    adaptive: AdaptiveLayout,
    folders: List<CustomFolder>,
    folderCoverById: Map<String, MediaItem?>,
    liveLibraryIds: Set<String>,
    store: AppStore,
    isDragging: Boolean,
    hoverFolderId: String?,
    hoverNewFolder: Boolean,
    onNewFolderBounds: (Rect) -> Unit,
    onFolderBounds: (String, Rect) -> Unit,
    onFolderDispose: (String) -> Unit,
    onNewFolderClick: () -> Unit,
    onOpenFolder: (CustomFolder) -> Unit
) {
    Surface(
        shape = RoundedCornerShape(14.dp),
        color = Color(0x22F59E0B),
        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.72f)),
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = hPad)
            .padding(bottom = 10.dp)
    ) {
        Column(modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                Icon(
                    imageVector = Icons.Rounded.AutoAwesome,
                    contentDescription = null,
                    tint = ObsidianColors.AmberBright,
                    modifier = Modifier.size(16.dp)
                )
                Spacer(Modifier.width(6.dp))
                Text(
                    text = when {
                        isDragging -> "拖动到下方任意文件夹松手放入（或放到新建槽）"
                        adaptive.isTv -> "按确认键点选影片归类"
                        else -> "长按影片拖入以下文件夹，或轻点影片归类"
                    },
                    color = ObsidianColors.AmberBright,
                    style = MaterialTheme.typography.labelMedium,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
            }
            Spacer(Modifier.height(8.dp))
            LazyRow(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth()
            ) {
                item(key = "dock_new_folder") {
                    Surface(
                        onClick = onNewFolderClick,
                        shape = RoundedCornerShape(10.dp),
                        color = if (hoverNewFolder) ObsidianColors.Amber else ObsidianColors.AmberDim,
                        border = BorderStroke(
                            if (hoverNewFolder) 2.dp else 1.dp,
                            if (hoverNewFolder) ObsidianColors.AmberBright else ObsidianColors.Amber.copy(alpha = 0.7f)
                        ),
                        modifier = Modifier
                            .height(52.dp)
                            .onGloballyPositioned { onNewFolderBounds(it.boundsInRoot()) }
                            .tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(horizontal = 12.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Add,
                                contentDescription = null,
                                tint = if (hoverNewFolder) ObsidianColors.OnAmber else ObsidianColors.AmberBright,
                                modifier = Modifier.size(18.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = if (hoverNewFolder) "松手新建并放入" else "新建文件夹",
                                color = if (hoverNewFolder) ObsidianColors.OnAmber else ObsidianColors.AmberBright,
                                style = MaterialTheme.typography.labelLarge,
                                fontWeight = FontWeight.Bold,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
                items(folders, key = { "dock_${it.id}" }) { folder ->
                    DisposableEffect(folder.id) {
                        onDispose { onFolderDispose(folder.id) }
                    }
                    val hovered = isDragging && hoverFolderId == folder.id
                    val count = folder.itemIds.count { it in liveLibraryIds }
                    val coverItem = folderCoverById[folder.id]
                    val coverModel = coverItem?.let { store.resolveCoverModel(it) }
                    Surface(
                        onClick = { onOpenFolder(folder) },
                        shape = RoundedCornerShape(10.dp),
                        color = if (hovered) Color(0x4DF59E0B) else ObsidianColors.Card,
                        border = BorderStroke(
                            if (hovered) 2.dp else 1.dp,
                            if (hovered) ObsidianColors.AmberBright else ObsidianColors.Border
                        ),
                        modifier = Modifier
                            .height(52.dp)
                            .widthIn(min = 124.dp, max = 186.dp)
                            .onGloballyPositioned { onFolderBounds(folder.id, it.boundsInRoot()) }
                            .tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(horizontal = 8.dp, vertical = 6.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(34.dp, 40.dp)
                                    .clip(RoundedCornerShape(6.dp))
                                    .background(ObsidianColors.SurfaceElevated),
                                contentAlignment = Alignment.Center
                            ) {
                                if (coverModel != null) {
                                    AsyncImage(
                                        model = coverModel,
                                        contentDescription = folder.name,
                                        contentScale = ContentScale.Crop,
                                        modifier = Modifier.fillMaxSize()
                                    )
                                } else {
                                    Icon(
                                        imageVector = Icons.Rounded.Folder,
                                        contentDescription = null,
                                        tint = ObsidianColors.Amber,
                                        modifier = Modifier.size(18.dp)
                                    )
                                }
                            }
                            Spacer(Modifier.width(8.dp))
                            Column(modifier = Modifier.weight(1f, fill = false)) {
                                Text(
                                    text = if (hovered) "松手放入" else folder.name,
                                    color = if (hovered) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                                    style = MaterialTheme.typography.labelLarge,
                                    fontWeight = FontWeight.Bold,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Text(
                                    text = "${count} 部",
                                    color = ObsidianColors.TextMuted,
                                    style = MaterialTheme.typography.labelSmall,
                                    maxLines = 1
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun CustomFolderCard(
    folder: CustomFolder,
    coverItem: MediaItem?,
    store: AppStore,
    adaptive: AdaptiveLayout,
    designMode: Boolean,
    dropHovered: Boolean,
    validCount: Int,
    onOpen: () -> Unit,
    onRename: () -> Unit,
    onDelete: () -> Unit,
    modifier: Modifier = Modifier
) {
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()
    val borderColor = when {
        focused -> TvFocusRingColor
        dropHovered -> ObsidianColors.AmberBright
        designMode -> ObsidianColors.Amber.copy(alpha = 0.8f)
        else -> ObsidianColors.Border
    }
    val borderWidth = when {
        focused -> 3.dp
        dropHovered -> 3.dp
        designMode -> 1.6.dp
        else -> 1.dp
    }
    Column(modifier = modifier.zIndex(if (dropHovered) 5f else if (focused) 2f else 0f)) {
        Surface(
            onClick = onOpen,
            interactionSource = interaction,
            shape = RoundedCornerShape(12.dp),
            color = if (dropHovered) Color(0x33F59E0B) else ObsidianColors.Card,
            border = BorderStroke(borderWidth, borderColor),
            modifier = Modifier
                .fillMaxWidth()
                .tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.03f)
        ) {
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .aspectRatio(2f / 3f)
                    .clip(RoundedCornerShape(12.dp))
                    .background(ObsidianColors.SurfaceElevated)
            ) {
                val coverModel = coverItem?.let { store.resolveCoverModel(it) }
                if (coverModel != null) {
                    AsyncImage(
                        model = coverModel,
                        contentDescription = folder.name,
                        contentScale = ContentScale.Crop,
                        modifier = Modifier.fillMaxSize()
                    )
                } else {
                    Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                        Icon(
                            imageVector = Icons.Rounded.Folder,
                            contentDescription = null,
                            tint = ObsidianColors.Amber.copy(alpha = 0.7f),
                            modifier = Modifier.size(44.dp)
                        )
                    }
                }
                Box(
                    modifier = Modifier
                        .align(Alignment.BottomStart)
                        .fillMaxWidth()
                        .height(48.dp)
                        .background(Brush.verticalGradient(listOf(Color.Transparent, Color(0xDD08090C))))
                )
                Box(
                    modifier = Modifier
                        .align(if (designMode) Alignment.BottomStart else Alignment.TopStart)
                        .padding(5.dp)
                        .clip(RoundedCornerShape(5.dp))
                        .background(ObsidianColors.Amber)
                        .padding(horizontal = 5.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = "自定义·${validCount}部",
                        color = ObsidianColors.OnAmber,
                        fontSize = 9.sp,
                        fontWeight = FontWeight.ExtraBold,
                        maxLines = 1
                    )
                }
                if (designMode) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        modifier = Modifier
                            .align(Alignment.TopEnd)
                            .padding(5.dp)
                    ) {
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .size(24.dp)
                                .clip(CircleShape)
                                .background(Color(0xD8090B10))
                                .clickable(onClick = onRename)
                                .tvFocusHighlight(CircleShape)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.DriveFileRenameOutline,
                                contentDescription = "重命名文件夹",
                                tint = ObsidianColors.AmberBright,
                                modifier = Modifier.size(13.dp)
                            )
                        }
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .size(24.dp)
                                .clip(CircleShape)
                                .background(Color(0xD8090B10))
                                .clickable(onClick = onDelete)
                                .tvFocusHighlight(CircleShape)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.DeleteOutline,
                                contentDescription = "删除文件夹",
                                tint = ObsidianColors.Error,
                                modifier = Modifier.size(13.dp)
                            )
                        }
                    }
                }
                if (dropHovered) {
                    Box(
                        modifier = Modifier
                            .align(Alignment.Center)
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color(0xE6F59E0B))
                            .padding(horizontal = 10.dp, vertical = 6.dp)
                    ) {
                        Text(
                            text = "松手放入",
                            color = ObsidianColors.OnAmber,
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.ExtraBold
                        )
                    }
                }
            }
        }
        Spacer(Modifier.height(7.dp))
        Text(
            text = folder.name,
            color = if (dropHovered) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
            style = MaterialTheme.typography.titleMedium.copy(fontSize = 13.5.sp),
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
        Text(
            text = "自定义文件夹 · ${validCount} 部",
            color = ObsidianColors.TextMuted,
            style = MaterialTheme.typography.labelSmall,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
private fun DragGhostOverlay(
    item: MediaItem,
    store: AppStore,
    dragOffset: Offset,
    containerRootPos: Offset,
    density: androidx.compose.ui.unit.Density,
    modifier: Modifier = Modifier
) {
    val sizeDp = 86.dp
    val sizePx = with(density) { sizeDp.toPx() }
    Box(
        modifier = modifier.offset {
            IntOffset(
                x = (dragOffset.x - containerRootPos.x - sizePx / 2f).toInt(),
                y = (dragOffset.y - containerRootPos.y - sizePx * 0.85f).toInt()
            )
        }
    ) {
        Surface(
            shape = RoundedCornerShape(10.dp),
            color = ObsidianColors.Card,
            border = BorderStroke(2.dp, ObsidianColors.AmberBright),
            modifier = Modifier
                .size(sizeDp)
                .graphicsLayer {
                    alpha = 0.90f
                    scaleX = 1.06f
                    scaleY = 1.06f
                }
        ) {
            val model = store.resolveCoverModel(item)
            if (model != null) {
                AsyncImage(
                    model = model,
                    contentDescription = item.title,
                    contentScale = ContentScale.Crop,
                    modifier = Modifier.fillMaxSize()
                )
            } else {
                Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                    Text(
                        text = item.title,
                        color = ObsidianColors.AmberBright,
                        fontSize = 10.sp,
                        maxLines = 3,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.padding(4.dp)
                    )
                }
            }
        }
    }
}

@Composable
private fun CustomFolderNameDialog(
    title: String,
    initialName: String,
    confirmLabel: String,
    onDismiss: () -> Unit,
    onConfirm: (String) -> Unit
) {
    var name by remember { mutableStateOf(initialName) }
    val focusRequester = remember { FocusRequester() }
    LaunchedEffect(Unit) {
        delay(80L)
        runCatching { focusRequester.requestFocus() }
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ObsidianColors.Surface,
        title = { Text(title, color = ObsidianColors.TextPrimary) },
        text = {
            OutlinedTextField(
                value = name,
                onValueChange = { name = it },
                singleLine = true,
                placeholder = { Text("例如：2024 年度片单 / 周末爆米花", color = ObsidianColors.TextMuted) },
                colors = OutlinedTextFieldDefaults.colors(
                    focusedBorderColor = ObsidianColors.Amber,
                    unfocusedBorderColor = ObsidianColors.Border,
                    focusedTextColor = ObsidianColors.TextPrimary,
                    unfocusedTextColor = ObsidianColors.TextPrimary
                ),
                modifier = Modifier
                    .fillMaxWidth()
                    .focusRequester(focusRequester)
                    .tvFieldKeyNav(LocalFocusManager.current)
            )
        },
        confirmButton = {
            Button(
                enabled = name.isNotBlank(),
                onClick = { onConfirm(name.trim()) },
                colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
            ) { Text(confirmLabel, fontWeight = FontWeight.Bold) }
        },
        dismissButton = {
            TextButton(onClick = onDismiss, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                Text("取消", color = ObsidianColors.TextSecondary)
            }
        }
    )
}

@Composable
private fun FolderAssignPickerDialog(
    item: MediaItem,
    folders: List<CustomFolder>,
    collections: List<MovieCollection> = emptyList(),
    libraryIds: Set<String>,
    currentFolderId: String?,
    onDismiss: () -> Unit,
    onMoveTo: (String) -> Unit,
    onAdoptCollection: (MovieCollection) -> Unit = {},
    onRemoveFrom: (String) -> Unit,
    onCreateAndMove: (String) -> Unit
) {
    var creatingNew by remember { mutableStateOf(false) }
    val firstRequester = remember { FocusRequester() }
    val newFolderFieldRequester = remember { FocusRequester() }
    val adoptableCollections = remember(collections, item.id) {
        collections.filter { col -> col.items.none { m -> m.id == item.id } }
    }
    LaunchedEffect(folders.size, creatingNew) {
        if (!creatingNew) {
            delay(70L)
            runCatching { firstRequester.requestFocus() }
        }
    }
    LaunchedEffect(creatingNew) {
        if (creatingNew) {
            delay(70L)
            runCatching { newFolderFieldRequester.requestFocus() }
        }
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ObsidianColors.Surface,
        title = {
            Column {
                Text("选择要放入的文件夹", color = ObsidianColors.TextPrimary)
                Text(
                    text = item.title,
                    color = ObsidianColors.AmberBright,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
        },
        text = {
            if (creatingNew) {
                var newName by remember { mutableStateOf("") }
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    OutlinedTextField(
                        value = newName,
                        onValueChange = { newName = it },
                        singleLine = true,
                        placeholder = { Text("输入新文件夹名称", color = ObsidianColors.TextMuted) },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = ObsidianColors.Amber,
                            unfocusedBorderColor = ObsidianColors.Border,
                            focusedTextColor = ObsidianColors.TextPrimary,
                            unfocusedTextColor = ObsidianColors.TextPrimary
                        ),
                        modifier = Modifier
                            .fillMaxWidth()
                            .focusRequester(newFolderFieldRequester)
                            .tvFieldKeyNav(LocalFocusManager.current)
                    )
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Button(
                            enabled = newName.isNotBlank(),
                            onClick = { onCreateAndMove(newName.trim()) },
                            colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("创建并放入", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                        }
                        OutlinedButton(
                            onClick = { creatingNew = false },
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("返回列表", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            } else {
                Column(
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.heightIn(max = 340.dp).verticalScroll(rememberScrollState())
                ) {
                    if (folders.isNotEmpty()) {
                        Text("我的自定义文件夹", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall)
                        folders.forEachIndexed { idx, folder ->
                            val isCurrent = folder.id == currentFolderId
                            Button(
                                onClick = { onMoveTo(folder.id) },
                                colors = ButtonDefaults.buttonColors(
                                    containerColor = if (isCurrent) ObsidianColors.AmberDim else ObsidianColors.Card,
                                    contentColor = if (isCurrent) ObsidianColors.AmberBright else ObsidianColors.TextPrimary
                                ),
                                shape = RoundedCornerShape(10.dp),
                                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 10.dp),
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .let { m -> if (idx == 0) m.focusRequester(firstRequester) else m }
                                    .tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Icon(Icons.Rounded.Folder, null, tint = ObsidianColors.Amber, modifier = Modifier.size(18.dp))
                                Spacer(Modifier.width(8.dp))
                                Text(
                                    text = if (isCurrent) "${folder.name}（当前所在）" else folder.name,
                                    modifier = Modifier.weight(1f),
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Spacer(Modifier.width(6.dp))
                                Text("${folder.itemIds.count { it in libraryIds }} 部", color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelSmall, maxLines = 1)
                            }
                        }
                    } else {
                        Text(
                            text = "还没有自定义文件夹：可点击下方新建，或直接合并到现有系列合集",
                            color = ObsidianColors.TextMuted,
                            style = MaterialTheme.typography.labelMedium,
                            modifier = Modifier.padding(bottom = 2.dp)
                        )
                    }

                    if (adoptableCollections.isNotEmpty()) {
                        Spacer(Modifier.height(2.dp))
                        Text(
                            text = "现有系列合集（点击合并为自定义文件夹）",
                            color = ObsidianColors.TextMuted,
                            style = MaterialTheme.typography.labelSmall
                        )
                        adoptableCollections.forEachIndexed { cIdx, col ->
                            OutlinedButton(
                                onClick = { onAdoptCollection(col) },
                                border = BorderStroke(1.dp, ObsidianColors.Border),
                                shape = RoundedCornerShape(10.dp),
                                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 10.dp),
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .let { m -> if (folders.isEmpty() && cIdx == 0) m.focusRequester(firstRequester) else m }
                                    .tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Icon(Icons.Rounded.AutoAwesome, null, tint = ObsidianColors.Amber, modifier = Modifier.size(17.dp))
                                Spacer(Modifier.width(8.dp))
                                Text(
                                    text = col.title,
                                    color = ObsidianColors.TextPrimary,
                                    modifier = Modifier.weight(1f),
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Spacer(Modifier.width(6.dp))
                                Text("${col.items.size} 部", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelSmall, maxLines = 1)
                            }
                        }
                    }

                    if (currentFolderId != null) {
                        OutlinedButton(
                            onClick = { onRemoveFrom(currentFolderId) },
                            border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.6f)),
                            shape = RoundedCornerShape(10.dp),
                            modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Icon(Icons.Rounded.Close, null, tint = ObsidianColors.Error, modifier = Modifier.size(17.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("移出当前文件夹", color = ObsidianColors.Error, maxLines = 1)
                        }
                    }
                }
            }
        },
        confirmButton = {
            if (!creatingNew) {
                OutlinedButton(
                    onClick = { creatingNew = true },
                    border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.65f)),
                    shape = RoundedCornerShape(10.dp),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                    modifier = Modifier
                        .let { m -> if (folders.isEmpty() && adoptableCollections.isEmpty()) m.focusRequester(firstRequester) else m }
                        .tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Icon(Icons.Rounded.Add, null, tint = ObsidianColors.AmberBright, modifier = Modifier.size(16.dp))
                    Spacer(Modifier.width(4.dp))
                    Text("新建文件夹并放入", color = ObsidianColors.AmberBright, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false)
                }
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                Text("取消", color = ObsidianColors.TextMuted)
            }
        }
    )
}

/* ==================== Custom Folder Detail (Layer 2) ==================== */

@Composable
fun CustomFolderDetailScreen(
    folder: CustomFolder,
    allFolders: List<CustomFolder> = emptyList(),
    library: List<MediaItem>,
    progressMap: Map<String, WatchProgress>,
    store: AppStore,
    adaptive: AdaptiveLayout,
    isVisible: Boolean = true,
    designMode: Boolean = false,
    contentFocusRequester: FocusRequester? = null,
    onToggleDesignMode: () -> Unit = {},
    onBack: () -> Unit,
    onPlayItem: (MediaItem, String?) -> Unit,
    onOpenDetail: (MediaItem) -> Unit
) {
    val byId = remember(library) { library.associateBy { it.id } }
    val liveLibraryIds = remember(library) { library.map { it.id }.toSet() }
    val folderItems = remember(folder.itemIds, library) {
        folder.itemIds.mapNotNull { byId[it] }
    }
    val coverItem = remember(folder.itemIds, library) { store.getFolderCoverItem(folder) }
    val coverModel = coverItem?.let { store.resolveCoverModel(it) }
    var renameTarget by remember { mutableStateOf<CustomFolder?>(null) }
    var deleteConfirm by remember { mutableStateOf(false) }
    var reassignItem by remember { mutableStateOf<MediaItem?>(null) }
    val hPad = adaptive.horizontalPadding
    val folderList = allFolders.ifEmpty { listOf(folder) }

    Column(modifier = Modifier.fillMaxSize()) {
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 156.dp else 190.dp)
        ) {
            if (coverModel != null) {
                AsyncImage(
                    model = coverModel,
                    contentDescription = folder.name,
                    contentScale = ContentScale.Crop,
                    modifier = Modifier.fillMaxSize()
                )
            } else {
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .background(ObsidianColors.SurfaceElevated),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Rounded.FolderOpen, null, tint = ObsidianColors.Amber.copy(alpha = 0.6f), modifier = Modifier.size(56.dp))
                }
            }
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Brush.verticalGradient(listOf(Color(0x9908090C), Color(0xEC08090C))))
            )
            // Top controls row (Back on left; manage / rename / delete on right -> avoids crushing title)
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .align(Alignment.TopStart)
                    .fillMaxWidth()
                    .padding(horizontal = hPad, vertical = 10.dp)
            ) {
                IconButton(
                    onClick = onBack,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color(0x6608090C))
                        .tvFocusHighlight(CircleShape)
                ) {
                    Icon(Icons.AutoMirrored.Rounded.ArrowBack, contentDescription = "返回", tint = ObsidianColors.TextPrimary)
                }
                Spacer(Modifier.weight(1f))
                if (designMode) {
                    OutlinedButton(
                        onClick = { renameTarget = folder },
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.DriveFileRenameOutline, null, tint = ObsidianColors.AmberBright, modifier = Modifier.size(15.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("重命名", color = ObsidianColors.AmberBright, maxLines = 1, softWrap = false)
                    }
                    Spacer(Modifier.width(6.dp))
                    OutlinedButton(
                        onClick = { deleteConfirm = true },
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.6f)),
                        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.DeleteOutline, null, tint = ObsidianColors.Error, modifier = Modifier.size(15.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("删除", color = ObsidianColors.Error, maxLines = 1, softWrap = false)
                    }
                    Spacer(Modifier.width(6.dp))
                }
                OutlinedButton(
                    onClick = onToggleDesignMode,
                    shape = RoundedCornerShape(10.dp),
                    border = BorderStroke(1.dp, if (designMode) ObsidianColors.Amber else ObsidianColors.Border),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = if (designMode) ObsidianColors.AmberDim else Color(0x88090B10)
                    ),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text(
                        if (designMode) "完成" else "管理",
                        color = if (designMode) ObsidianColors.AmberBright else ObsidianColors.TextPrimary,
                        maxLines = 1,
                        softWrap = false
                    )
                }
            }
            // Bottom-left full-width folder title + count (never crushed!)
            Column(
                modifier = Modifier
                    .align(Alignment.BottomStart)
                    .fillMaxWidth()
                    .padding(horizontal = hPad, vertical = 12.dp)
            ) {
                Text(
                    text = folder.name,
                    color = ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Text(
                    text = if (designMode) "自定义文件夹 · ${folderItems.size} 部影片（点击影片可换组或移出）"
                    else "自定义私人影院文件夹 · ${folderItems.size} 部影片",
                    color = ObsidianColors.AmberBright,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
        }

        if (folderItems.isEmpty()) {
            Box(
                modifier = Modifier.fillMaxSize().padding(24.dp),
                contentAlignment = Alignment.Center
            ) {
                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Icon(Icons.Rounded.FolderOpen, null, tint = ObsidianColors.TextMuted, modifier = Modifier.size(48.dp))
                    Spacer(Modifier.height(12.dp))
                    Text("这个自定义文件夹还是空的", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.titleMedium)
                    Spacer(Modifier.height(6.dp))
                    Text(
                        text = "返回片库开启「自设计私人影院」，长按拖动或点选影片即可放入",
                        color = ObsidianColors.TextMuted,
                        style = MaterialTheme.typography.labelMedium,
                        textAlign = androidx.compose.ui.text.style.TextAlign.Center
                    )
                    Spacer(Modifier.height(16.dp))
                    Button(
                        onClick = onBack,
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier
                            .optionalFocusRequester(contentFocusRequester)
                            .tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text("返回片库挑选影片", fontWeight = FontWeight.Bold)
                    }
                }
            }
        } else {
            LazyVerticalGrid(
                columns = GridCells.Fixed(adaptive.posterColumns),
                contentPadding = PaddingValues(
                    start = hPad,
                    end = hPad,
                    top = 12.dp,
                    bottom = if (adaptive.isTv) 88.dp else 28.dp
                ),
                horizontalArrangement = Arrangement.spacedBy(if (adaptive.sizeClass == ScreenSizeClass.COMPACT) 11.dp else 16.dp),
                verticalArrangement = Arrangement.spacedBy(16.dp),
                modifier = Modifier.fillMaxSize()
            ) {
                items(folderItems, key = { it.id }) { item ->
                    Column {
                        PosterCard(
                            item = item,
                            store = store,
                            progress = progressMap[item.id],
                            designModeHint = designMode,
                            onClick = {
                                if (designMode) reassignItem = item else onOpenDetail(item)
                            },
                            onLongClick = if (designMode) null else {
                                { onPlayItem(item, progressMap[item.id]?.fid ?: item.defaultFid) }
                            },
                            modifier = Modifier.optionalFocusRequester(
                                if (folderItems.firstOrNull()?.id == item.id) contentFocusRequester else null
                            )
                        )
                        if (designMode) {
                            Spacer(Modifier.height(6.dp))
                            OutlinedButton(
                                onClick = { store.removeItemFromCustomFolder(item.id, folder.id) },
                                shape = RoundedCornerShape(8.dp),
                                border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.55f)),
                                contentPadding = PaddingValues(horizontal = 6.dp, vertical = 4.dp),
                                modifier = Modifier.fillMaxWidth().tvFocusHighlight(RoundedCornerShape(8.dp))
                            ) {
                                Text("移出", color = ObsidianColors.Error, style = MaterialTheme.typography.labelMedium, maxLines = 1, softWrap = false)
                            }
                        }
                    }
                }
            }
        }
    }

    reassignItem?.let { target ->
        FolderAssignPickerDialog(
            item = target,
            folders = folderList,
            libraryIds = liveLibraryIds,
            currentFolderId = folder.id,
            onDismiss = { reassignItem = null },
            onMoveTo = { targetId ->
                store.moveItemToCustomFolder(target.id, targetId)
                reassignItem = null
            },
            onRemoveFrom = { curId ->
                store.removeItemFromCustomFolder(target.id, curId)
                reassignItem = null
            },
            onCreateAndMove = { name ->
                val created = store.createCustomFolder(name)
                store.moveItemToCustomFolder(target.id, created.id)
                reassignItem = null
            }
        )
    }

    renameTarget?.let { target ->
        CustomFolderNameDialog(
            title = "重命名文件夹",
            initialName = target.name,
            confirmLabel = "保存",
            onDismiss = { renameTarget = null },
            onConfirm = { newName ->
                store.renameCustomFolder(target.id, newName)
                renameTarget = null
            }
        )
    }
    if (deleteConfirm) {
        AlertDialog(
            onDismissRequest = { deleteConfirm = false },
            containerColor = ObsidianColors.Surface,
            title = { Text("删除文件夹？", color = ObsidianColors.TextPrimary) },
            text = { Text("仅删除自定义文件夹「${folder.name}」，其中 ${folderItems.size} 部影片会回到主海报墙。", color = ObsidianColors.TextSecondary) },
            confirmButton = {
                Button(
                    onClick = {
                        deleteConfirm = false
                        store.deleteCustomFolder(folder.id)
                        onBack()
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Error, contentColor = Color.White),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) { Text("确认删除") }
            },
            dismissButton = {
                TextButton(onClick = { deleteConfirm = false }, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                    Text("取消", color = ObsidianColors.TextSecondary)
                }
            }
        )
    }
}

/* ==================== Cross-Cloud Duplicate Platform Picker ==================== */

@Composable
fun DuplicateConflictDialog(
    conflicts: List<DuplicateConflict>,
    adaptive: AdaptiveLayout,
    onConfirm: (choices: Map<String, String>, remember: Boolean) -> Unit,
    onDismiss: () -> Unit
) {
    if (conflicts.isEmpty()) return
    val presentProviders = remember(conflicts) {
        conflicts.flatMap { c -> c.options.map { it.provider.lowercase() } }.toSet()
    }
    val choices = remember(conflicts) {
        mutableStateMapOf<String, String>().apply {
            conflicts.forEach { c ->
                val opts = c.options
                val def = c.defaultProvider.takeIf { d -> opts.any { it.provider.equals(d, true) } }
                    ?: opts.firstOrNull()?.provider
                    ?: "quark"
                put(c.conflictKey, def)
            }
        }
    }
    var rememberChoice by remember { mutableStateOf(true) }
    val firstChipRequester = remember { FocusRequester() }
    val confirmRequester = remember { FocusRequester() }
    val isCompact = adaptive.sizeClass == ScreenSizeClass.COMPACT
    LaunchedEffect(conflicts.size) {
        delay(90L)
        runCatching { firstChipRequester.requestFocus() }
    }

    fun providerLabel(p: String): String = when (p.lowercase()) {
        "115" -> "115"
        "baidu" -> "百度"
        else -> "夸克"
    }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Surface(
            shape = RoundedCornerShape(20.dp),
            color = ObsidianColors.Surface,
            border = BorderStroke(1.dp, ObsidianColors.Border),
            modifier = Modifier
                .padding(horizontal = if (isCompact) 12.dp else 32.dp, vertical = 20.dp)
                .widthIn(max = 720.dp)
                .fillMaxWidth()
                .heightIn(max = 720.dp)
                .focusGroup()
        ) {
            Column(modifier = Modifier.fillMaxWidth().padding(if (isCompact) 16.dp else 20.dp)) {
                Text(
                    text = "发现 ${conflicts.size} 部跨网盘重复影片",
                    color = ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold
                )
                Spacer(Modifier.height(4.dp))
                Text(
                    text = "同一部影片在多个网盘都有片源，请选择优先保留哪个网盘（去重后仍可随时重新同步找回）",
                    color = ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.labelMedium
                )
                Spacer(Modifier.height(12.dp))

                val batchButtons = buildList {
                    if ("quark" in presentProviders) add(Triple("quark", if (isCompact) "全选夸克" else "全部优先夸克", ObsidianColors.AmberDim to ObsidianColors.AmberBright))
                    if ("115" in presentProviders) add(Triple("115", if (isCompact) "全选 115" else "全部优先 115", Color(0xFF102A43) to Color(0xFF7DD3FC)))
                    if ("baidu" in presentProviders) add(Triple("baidu", if (isCompact) "全选百度" else "全部优先百度", Color(0xFF0F2A1D) to Color(0xFF86EFAC)))
                }
                if (batchButtons.isNotEmpty()) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        batchButtons.forEach { (prov, label, colorsPair) ->
                            OutlinedButton(
                                onClick = {
                                    conflicts.forEach { c ->
                                        if (c.options.any { it.provider.equals(prov, true) }) {
                                            choices[c.conflictKey] = prov
                                        }
                                    }
                                },
                                shape = RoundedCornerShape(10.dp),
                                border = BorderStroke(1.dp, colorsPair.second.copy(alpha = 0.55f)),
                                colors = ButtonDefaults.outlinedButtonColors(containerColor = colorsPair.first, contentColor = colorsPair.second),
                                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 6.dp),
                                modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Text(label, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, fontSize = 12.sp, overflow = TextOverflow.Ellipsis)
                            }
                        }
                    }
                    Spacer(Modifier.height(12.dp))
                }
                HorizontalDivider(color = ObsidianColors.BorderSubtle)
                Spacer(Modifier.height(8.dp))

                LazyColumn(
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                    modifier = Modifier.weight(1f, fill = false)
                ) {
                    items(conflicts.size, key = { idx -> conflicts[idx].conflictKey }) { cIdx ->
                        val conflict = conflicts[cIdx]
                        val selected = choices[conflict.conflictKey] ?: conflict.defaultProvider
                        Surface(
                            shape = RoundedCornerShape(14.dp),
                            color = ObsidianColors.Card,
                            border = BorderStroke(1.dp, ObsidianColors.BorderSubtle),
                            modifier = Modifier.fillMaxWidth()
                        ) {
                            Column(modifier = Modifier.padding(12.dp)) {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Text(
                                        text = conflict.title,
                                        color = ObsidianColors.TextPrimary,
                                        style = MaterialTheme.typography.titleMedium,
                                        fontWeight = FontWeight.Bold,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.weight(1f)
                                    )
                                    if (conflict.year != null) {
                                        Spacer(Modifier.width(6.dp))
                                        Text(
                                            text = conflict.year.toString(),
                                            color = ObsidianColors.TextMuted,
                                            style = MaterialTheme.typography.labelMedium
                                        )
                                    }
                                }
                                Spacer(Modifier.height(8.dp))
                                val useVerticalOptions = isCompact && conflict.options.size >= 3
                                @Composable
                                fun optionButton(oIdx: Int, opt: DuplicateProviderOption, btnModifier: Modifier) {
                                    val isSel = opt.provider.equals(selected, ignoreCase = true)
                                    val metaParts = buildList {
                                        add("${opt.fileCount}个文件")
                                        if (opt.bestResolution.isNotBlank()) add(opt.bestResolution)
                                        formatFileSize(opt.totalSize).takeIf { it.isNotBlank() }?.let { add(it) }
                                    }.joinToString(" · ")
                                    val chipBg = when (opt.provider.lowercase()) {
                                        "115" -> Color(0xFF102A43)
                                        "baidu" -> Color(0xFF0F2A1D)
                                        else -> ObsidianColors.AmberDim
                                    }
                                    val chipFg = when (opt.provider.lowercase()) {
                                        "115" -> Color(0xFF7DD3FC)
                                        "baidu" -> Color(0xFF86EFAC)
                                        else -> ObsidianColors.AmberBright
                                    }
                                    OutlinedButton(
                                        onClick = { choices[conflict.conflictKey] = opt.provider },
                                        shape = RoundedCornerShape(10.dp),
                                        border = BorderStroke(
                                            if (isSel) 2.dp else 1.dp,
                                            if (isSel) ObsidianColors.AmberBright else ObsidianColors.Border
                                        ),
                                        colors = ButtonDefaults.outlinedButtonColors(
                                            containerColor = if (isSel) chipBg else ObsidianColors.SurfaceElevated,
                                            contentColor = if (isSel) chipFg else ObsidianColors.TextSecondary
                                        ),
                                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 7.dp),
                                        modifier = btnModifier
                                            .let { m -> if (cIdx == 0 && oIdx == 0) m.focusRequester(firstChipRequester) else m }
                                            .tvFocusHighlight(RoundedCornerShape(10.dp))
                                    ) {
                                        Column(
                                            horizontalAlignment = if (useVerticalOptions) Alignment.Start else Alignment.CenterHorizontally,
                                            modifier = if (useVerticalOptions) Modifier.fillMaxWidth() else Modifier
                                        ) {
                                            Row(verticalAlignment = Alignment.CenterVertically) {
                                                Text(
                                                    text = (if (isSel) "✓ " else "") + providerLabel(opt.provider),
                                                    fontWeight = FontWeight.Bold,
                                                    fontSize = 13.sp,
                                                    maxLines = 1
                                                )
                                                if (useVerticalOptions) {
                                                    Spacer(Modifier.width(8.dp))
                                                    Text(
                                                        text = metaParts,
                                                        color = if (isSel) chipFg.copy(alpha = 0.9f) else ObsidianColors.TextMuted,
                                                        fontSize = 11.sp,
                                                        maxLines = 1,
                                                        overflow = TextOverflow.Ellipsis
                                                    )
                                                }
                                            }
                                            if (!useVerticalOptions) {
                                                Text(
                                                    text = metaParts,
                                                    color = if (isSel) chipFg.copy(alpha = 0.9f) else ObsidianColors.TextMuted,
                                                    fontSize = 10.sp,
                                                    maxLines = 1,
                                                    overflow = TextOverflow.Ellipsis
                                                )
                                            } else if (opt.sampleFileName.isNotBlank()) {
                                                Text(
                                                    text = opt.sampleFileName,
                                                    color = ObsidianColors.TextMuted,
                                                    fontSize = 10.sp,
                                                    maxLines = 1,
                                                    overflow = TextOverflow.Ellipsis
                                                )
                                            }
                                        }
                                    }
                                }

                                if (useVerticalOptions) {
                                    Column(verticalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth()) {
                                        conflict.options.forEachIndexed { oIdx, opt ->
                                            optionButton(oIdx, opt, Modifier.fillMaxWidth())
                                        }
                                    }
                                } else {
                                    Row(
                                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                                        modifier = Modifier.fillMaxWidth()
                                    ) {
                                        conflict.options.forEachIndexed { oIdx, opt ->
                                            optionButton(oIdx, opt, Modifier.weight(1f))
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                Spacer(Modifier.height(12.dp))
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .clickable { rememberChoice = !rememberChoice }
                        .tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Checkbox(
                        checked = rememberChoice,
                        onCheckedChange = { rememberChoice = it },
                        modifier = Modifier.focusable(false),
                        colors = CheckboxDefaults.colors(
                            checkedColor = ObsidianColors.Amber,
                            uncheckedColor = ObsidianColors.TextMuted,
                            checkmarkColor = ObsidianColors.OnAmber
                        )
                    )
                    Spacer(Modifier.width(4.dp))
                    Text(
                        text = "记住本次选择（下次同步自动处理）",
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.bodyMedium
                    )
                }

                Spacer(Modifier.height(12.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                    OutlinedButton(
                        onClick = onDismiss,
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Border),
                        modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) { Text("暂不处理", color = ObsidianColors.TextSecondary) }
                    Button(
                        onClick = { onConfirm(choices.toMap(), rememberChoice) },
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier.weight(1f).focusRequester(confirmRequester).tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) { Text("确认并去重", fontWeight = FontWeight.Bold) }
                }
            }
        }
    }
}

/* ==================== Adaptive Settings Screen ==================== */

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun SettingsScreen(
    config: AppConfig,
    prefs: PlayerPrefs,
    libraryCount: Int,
    quarkLoggedIn: Boolean,
    net115LoggedIn: Boolean,
    baiduLoggedIn: Boolean = false,
    adaptive: AdaptiveLayout,
    externalPlayers: List<ExternalPlayerOption> = emptyList(),
    contentFocusRequester: FocusRequester? = null,
    sidebarFocusRequester: FocusRequester? = null,
    onLoginClick: (String) -> Unit,
    onLogoutQuarkClick: () -> Unit,
    onLogout115Click: () -> Unit,
    onLogoutBaiduClick: () -> Unit = {},
    onAddBaiduFolderClick: () -> Unit = {},
    onClearDuplicatePlatformChoices: () -> Unit = {},
    onUpdateAutoMatch: (Boolean) -> Unit,
    onUpdateSmartIntentFilter: (Boolean) -> Unit,
    onUpdatePreferOriginalStream: (Boolean) -> Unit,
    onUpdatePrefs: ((PlayerPrefs) -> PlayerPrefs) -> Unit,
    onUpdateTmdbConfig: (Boolean, String, String, String) -> Unit = { _, _, _, _ -> },
    onTestTmdb: suspend (String, String) -> Pair<Boolean, String> = { _, _ -> false to "" },
    onLanSyncPull: suspend (String) -> SyncResultSummary = { SyncResultSummary(0, 0, 0) },
    onExportSyncJson: () -> Unit = {},
    onImportSyncJson: () -> Unit = {},
    onToggleAutoCloudSync: (Boolean) -> Unit = {},
    onCloudSyncNow: suspend () -> String = { "" },
    onSyncNow: () -> Unit,
    onDeepReorganize: () -> Unit,
    onEnrichPosters: () -> Unit,
    onClearCovers: () -> Unit,
    onClearLibrary: () -> Unit,
    checkingUpdate: Boolean,
    availableUpdate: AppUpdateInfo? = null,
    onCheckUpdate: () -> Unit
) {
    val loggedIn = quarkLoggedIn || net115LoggedIn || baiduLoggedIn
    val hPad = adaptive.horizontalPadding
    val scroll = rememberScrollState()
    val scope = rememberCoroutineScope()
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current
    LaunchedEffect(scroll.isScrollInProgress) {
        if (scroll.isScrollInProgress && !adaptive.isTv) {
            keyboardController?.hide()
            hideSoftKeyboard(view, clearViewFocus = false)
        }
    }

    var preferTmdb by remember(config.preferTmdbScraper) { mutableStateOf(config.preferTmdbScraper) }
    var tmdbApiKeyInput by remember(config.tmdbApiKey) { mutableStateOf(config.tmdbApiKey) }
    var tmdbApiBaseInput by remember(config.tmdbApiBase) { mutableStateOf(config.tmdbApiBase) }
    var tmdbImageBaseInput by remember(config.tmdbImageBase) { mutableStateOf(config.tmdbImageBase) }
    var tmdbTestMsg by remember { mutableStateOf("") }
    var testingTmdb by remember { mutableStateOf(false) }

    var lanSyncUrlInput by remember { mutableStateOf("") }
    var lanSyncMsg by remember { mutableStateOf("") }
    var lanSyncing by remember { mutableStateOf(false) }
    var autoCloudSync by remember(config.autoCloudSync) { mutableStateOf(config.autoCloudSync) }
    var cloudSyncing by remember { mutableStateOf(false) }
    var cloudSyncMsg by remember { mutableStateOf("") }
    var pendingConfirm by remember { mutableStateOf<Triple<String, String, () -> Unit>?>(null) }
    val isCompact = adaptive.sizeClass == ScreenSizeClass.COMPACT

    fun Modifier.leftToSidebar(): Modifier =
        if (sidebarFocusRequester != null) this.focusProperties { left = sidebarFocusRequester } else this

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(scroll)
            .padding(horizontal = hPad, vertical = 16.dp)
    ) {
        Column(modifier = Modifier.widthIn(max = 980.dp).fillMaxWidth()) {
            Text(
                text = "设置与偏好",
                color = ObsidianColors.TextPrimary,
                style = MaterialTheme.typography.headlineMedium,
                modifier = Modifier.padding(bottom = 16.dp)
            )

            // Quark Account Card
            SettingsCard(title = "夸克网盘账号") {
                @Composable
                fun quarkActionBtn(btnMod: Modifier = Modifier) {
                    if (quarkLoggedIn) {
                        OutlinedButton(
                            onClick = {
                                pendingConfirm = Triple("退出夸克账号？", "退出后仅清除本机夸克登录凭据与夸克同步目录，不会删除网盘原文件。") {
                                    onLogoutQuarkClick()
                                }
                            },
                            border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.5f)),
                            shape = RoundedCornerShape(10.dp),
                            modifier = btnMod
                                .optionalFocusRequester(contentFocusRequester)
                                .leftToSidebar()
                                .tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Icon(Icons.AutoMirrored.Rounded.Logout, null, tint = ObsidianColors.Error, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("退出", color = ObsidianColors.Error, maxLines = 1, softWrap = false)
                        }
                    } else {
                        Button(
                            onClick = { onLoginClick("quark") },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = ObsidianColors.Amber,
                                contentColor = ObsidianColors.OnAmber
                            ),
                            shape = RoundedCornerShape(10.dp),
                            modifier = btnMod
                                .optionalFocusRequester(contentFocusRequester)
                                .leftToSidebar()
                                .tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("登录夸克", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                        }
                    }
                }
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Box(
                        modifier = Modifier
                            .size(52.dp)
                            .clip(CircleShape)
                            .background(ObsidianColors.Card),
                        contentAlignment = Alignment.Center
                    ) {
                        val avatar = config.user?.avatar.orEmpty()
                        if (quarkLoggedIn && avatar.isNotBlank()) {
                            AsyncImage(
                                model = avatar,
                                contentDescription = null,
                                contentScale = ContentScale.Crop,
                                modifier = Modifier.fillMaxSize()
                            )
                        } else {
                            Icon(Icons.Rounded.Person, null, tint = ObsidianColors.Amber, modifier = Modifier.size(28.dp))
                        }
                    }
                    Spacer(Modifier.width(14.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = if (quarkLoggedIn) (config.user?.nickname ?: "夸克用户") else "未登录",
                            color = ObsidianColors.TextPrimary,
                            style = MaterialTheme.typography.titleLarge,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        val member = config.member
                        val capText = if (quarkLoggedIn && member != null && member.totalCapacity > 0L) {
                            "已用 ${formatFileSize(member.useCapacity)} / 共 ${formatFileSize(member.totalCapacity)}"
                        } else if (quarkLoggedIn) {
                            "已连接夸克网盘"
                        } else {
                            "支持网页一键登录、平板扫码登录与 Cookie 导入"
                        }
                        Text(capText, color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
                    }
                    if (!isCompact) {
                        Spacer(Modifier.width(10.dp))
                        quarkActionBtn()
                    }
                }
                if (isCompact) {
                    Spacer(Modifier.height(10.dp))
                    quarkActionBtn(Modifier.fillMaxWidth())
                }
            }

            Spacer(Modifier.height(14.dp))

            // 115 Cloud Drive Account Card
            SettingsCard(title = "115 网盘账号（多云盘共建海报墙）") {
                @Composable
                fun net115ActionBtn(btnMod: Modifier = Modifier) {
                    if (net115LoggedIn) {
                        OutlinedButton(
                            onClick = {
                                pendingConfirm = Triple("断开 115 网盘？", "断开后将清除本机 115 登录态与 115 同步目录，不会删除网盘原文件。") {
                                    onLogout115Click()
                                }
                            },
                            border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.5f)),
                            shape = RoundedCornerShape(10.dp),
                            modifier = btnMod
                                .leftToSidebar()
                                .tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Icon(Icons.AutoMirrored.Rounded.Logout, null, tint = ObsidianColors.Error, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("断开", color = ObsidianColors.Error, maxLines = 1, softWrap = false)
                        }
                    } else {
                        Button(
                            onClick = { onLoginClick("115") },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = ObsidianColors.Amber,
                                contentColor = ObsidianColors.OnAmber
                            ),
                            shape = RoundedCornerShape(10.dp),
                            modifier = btnMod
                                .leftToSidebar()
                                .tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("连接 115", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                        }
                    }
                }
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Box(
                        modifier = Modifier
                            .size(52.dp)
                            .clip(CircleShape)
                            .background(ObsidianColors.Card),
                        contentAlignment = Alignment.Center
                    ) {
                        val avatar115 = config.user115?.avatar.orEmpty()
                        if (net115LoggedIn && avatar115.isNotBlank()) {
                            AsyncImage(
                                model = avatar115,
                                contentDescription = null,
                                contentScale = ContentScale.Crop,
                                modifier = Modifier.fillMaxSize()
                            )
                        } else {
                            Icon(Icons.Rounded.Person, null, tint = ObsidianColors.Amber, modifier = Modifier.size(28.dp))
                        }
                    }
                    Spacer(Modifier.width(14.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = if (net115LoggedIn) (config.user115?.nickname ?: "115 用户") else "未连接 115 网盘",
                            color = ObsidianColors.TextPrimary,
                            style = MaterialTheme.typography.titleLarge,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        val m115 = config.member115
                        val cap115 = if (net115LoggedIn && m115 != null && m115.totalCapacity > 0L) {
                            "已用 ${formatFileSize(m115.useCapacity)} / 共 ${formatFileSize(m115.totalCapacity)}"
                        } else if (net115LoggedIn) {
                            "已连接 115 网盘 · 支持原画直链与在线转码流"
                        } else {
                            "支持 115 App 扫码、网页登录与 Cookie 导入，可与夸克/百度共存"
                        }
                        Text(cap115, color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
                    }
                    if (!isCompact) {
                        Spacer(Modifier.width(10.dp))
                        net115ActionBtn()
                    }
                }
                if (isCompact) {
                    Spacer(Modifier.height(10.dp))
                    net115ActionBtn(Modifier.fillMaxWidth())
                }
            }

            Spacer(Modifier.height(14.dp))

            // Baidu Netdisk Account Card
            SettingsCard(title = "百度网盘账号（三云盘共建海报墙）") {
                @Composable
                fun baiduActionsRow(fullWidth: Boolean) {
                    if (baiduLoggedIn) {
                        FlowRow(
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                            verticalArrangement = Arrangement.spacedBy(8.dp),
                            modifier = if (fullWidth) Modifier.fillMaxWidth() else Modifier
                        ) {
                            OutlinedButton(
                                onClick = { onLoginClick("baidu") },
                                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                                shape = RoundedCornerShape(10.dp),
                                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                                modifier = Modifier.leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Text("重新登录", color = ObsidianColors.AmberBright, maxLines = 1, softWrap = false)
                            }
                            OutlinedButton(
                                onClick = {
                                    pendingConfirm = Triple("断开百度网盘？", "断开后将清除本机百度登录凭据与百度同步目录，不会删除网盘原文件。") {
                                        onLogoutBaiduClick()
                                    }
                                },
                                border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.5f)),
                                shape = RoundedCornerShape(10.dp),
                                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                                modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Icon(Icons.AutoMirrored.Rounded.Logout, null, tint = ObsidianColors.Error, modifier = Modifier.size(16.dp))
                                Spacer(Modifier.width(4.dp))
                                Text("断开百度", color = ObsidianColors.Error, maxLines = 1, softWrap = false)
                            }
                            OutlinedButton(
                                onClick = onAddBaiduFolderClick,
                                border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.65f)),
                                shape = RoundedCornerShape(10.dp),
                                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                                modifier = Modifier.leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                            ) {
                                Icon(Icons.Rounded.Add, null, tint = ObsidianColors.AmberBright, modifier = Modifier.size(16.dp))
                                Spacer(Modifier.width(4.dp))
                                Text("添加百度目录", color = ObsidianColors.AmberBright, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false)
                            }
                        }
                    } else {
                        Button(
                            onClick = { onLoginClick("baidu") },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = ObsidianColors.Amber,
                                contentColor = ObsidianColors.OnAmber
                            ),
                            shape = RoundedCornerShape(10.dp),
                            modifier = (if (fullWidth) Modifier.fillMaxWidth() else Modifier)
                                .leftToSidebar()
                                .tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("连接百度网盘", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                        }
                    }
                }
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Box(
                        modifier = Modifier
                            .size(52.dp)
                            .clip(CircleShape)
                            .background(ObsidianColors.Card),
                        contentAlignment = Alignment.Center
                    ) {
                        val avatarBaidu = config.userBaidu?.avatar.orEmpty()
                        if (baiduLoggedIn && avatarBaidu.isNotBlank()) {
                            AsyncImage(
                                model = avatarBaidu,
                                contentDescription = null,
                                contentScale = ContentScale.Crop,
                                modifier = Modifier.fillMaxSize()
                            )
                        } else {
                            Icon(Icons.Rounded.Person, null, tint = ObsidianColors.Amber, modifier = Modifier.size(28.dp))
                        }
                    }
                    Spacer(Modifier.width(14.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        val baiduNick = config.userBaidu?.nickname.orEmpty().ifBlank { "百度网盘用户" }
                        Text(
                            text = if (baiduLoggedIn) baiduNick else "未连接百度网盘",
                            color = ObsidianColors.TextPrimary,
                            style = MaterialTheme.typography.titleLarge,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        val mBaidu = config.memberBaidu
                        val capBaidu = if (baiduLoggedIn && mBaidu != null && mBaidu.totalCapacity > 0L) {
                            "已用 ${formatFileSize(mBaidu.useCapacity)} / 共 ${formatFileSize(mBaidu.totalCapacity)}"
                        } else if (baiduLoggedIn) {
                            "已连接百度网盘 · 支持直链代理与云端转码流"
                        } else {
                            "支持百度 App 扫码与 BDUSS + STOKEN Cookie 导入，与夸克、115 共存"
                        }
                        Text(capBaidu, color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.labelMedium)
                        if (baiduLoggedIn) {
                            val mType = config.memberBaidu?.memberType.orEmpty()
                            if (mType.isNotBlank()) {
                                Text("会员类型：$mType", color = ObsidianColors.AmberBright, style = MaterialTheme.typography.labelSmall)
                            }
                        }
                    }
                    if (!isCompact && !baiduLoggedIn) {
                        Spacer(Modifier.width(10.dp))
                        baiduActionsRow(fullWidth = false)
                    }
                }
                if (isCompact || baiduLoggedIn) {
                    Spacer(Modifier.height(10.dp))
                    baiduActionsRow(fullWidth = true)
                }
            }

            Spacer(Modifier.height(14.dp))

            // Library & Poster Matching Card
            SettingsCard(title = "影视库与高清海报匹配") {
                val rootsDesc = if (config.scanRoots.isEmpty()) "全部已登录网盘文件（可在「网盘」页勾选专属文件夹）"
                else config.scanRoots.joinToString("、") { root ->
                    val badge = when (root.provider.lowercase()) {
                        "115" -> "[115]"
                        "baidu" -> "[百度]"
                        else -> "[夸克]"
                    }
                    badge + root.name
                }
                Text("同步目录：$rootsDesc", color = ObsidianColors.TextSecondary, style = MaterialTheme.typography.bodyMedium)
                Spacer(Modifier.height(10.dp))

                SettingsToggleRow(
                    title = "智能影视意图识别与杂项过滤",
                    subtitle = "自动过滤花絮/预告/录屏/课程/蓝光碎片，严控置信度杜绝乱匹配陌生电影",
                    checked = config.smartIntentFilter,
                    onCheckedChange = onUpdateSmartIntentFilter,
                    leftFocusRequester = sidebarFocusRequester
                )

                SettingsToggleRow(
                    title = "同步时自动匹配豆瓣 / 猫眼高清海报",
                    subtitle = "包含豆瓣评分、剧情简介、演职员与高清竖版封面",
                    checked = config.autoMatch,
                    onCheckedChange = onUpdateAutoMatch,
                    leftFocusRequester = sidebarFocusRequester
                )

                Spacer(Modifier.height(12.dp))
                Row(
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Button(
                        enabled = loggedIn,
                        onClick = onSyncNow,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                        modifier = Modifier.weight(1f).leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.Sync, null, modifier = Modifier.size(17.dp))
                        Spacer(Modifier.width(5.dp))
                        Text("同步片库", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                    }
                    OutlinedButton(
                        enabled = libraryCount > 0,
                        onClick = onEnrichPosters,
                        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.5f)),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                        modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.AutoAwesome, null, tint = ObsidianColors.Amber, modifier = Modifier.size(17.dp))
                        Spacer(Modifier.width(5.dp))
                        Text("补全缺失海报", color = ObsidianColors.AmberBright, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                    }
                }

                Spacer(Modifier.height(8.dp))
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    TextButton(
                        enabled = loggedIn,
                        onClick = {
                            pendingConfirm = Triple("深度智能重整片库？", "将强制重新匹配与校正全部影视海报、分类及片源关联（已手动锁定的条目保留）。") {
                                onDeepReorganize()
                            }
                        },
                        modifier = Modifier.leftToSidebar().tvFocusHighlight(RoundedCornerShape(8.dp))
                    ) {
                        Text("深度智能重整片库", color = ObsidianColors.AmberBright, maxLines = 1, softWrap = false)
                    }
                    TextButton(onClick = onClearCovers, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                        Text("清理海报缓存", color = ObsidianColors.TextSecondary, maxLines = 1, softWrap = false)
                    }
                    TextButton(
                        onClick = {
                            pendingConfirm = Triple("清空本地片库？", "将清除本机索引与片库列表（共 $libraryCount 部），不会删除任何网盘原文件。") {
                                onClearLibrary()
                            }
                        },
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                    ) {
                        Text("清空本地片库 ($libraryCount)", color = ObsidianColors.Error, maxLines = 1, softWrap = false)
                    }
                }
                if (config.duplicatePlatformChoices.isNotEmpty()) {
                    Spacer(Modifier.height(8.dp))
                    HorizontalDivider(color = ObsidianColors.BorderSubtle)
                    Spacer(Modifier.height(10.dp))
                    OutlinedButton(
                        onClick = {
                            pendingConfirm = Triple("清除重复平台记忆？", "清除已保存的 ${config.duplicatePlatformChoices.size} 条跨网盘优先选择后，下次同步将重新弹出选择窗口。") {
                                onClearDuplicatePlatformChoices()
                            }
                        },
                        border = BorderStroke(1.dp, ObsidianColors.Error.copy(alpha = 0.55f)),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier.fillMaxWidth().leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.DeleteOutline, null, tint = ObsidianColors.Error, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(4.dp))
                        Text(
                            "清除跨网盘重复平台记忆 (${config.duplicatePlatformChoices.size} 条)",
                            color = ObsidianColors.Error,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                }
            }

            Spacer(Modifier.height(14.dp))

            // TMDB CN Scraper Card
            SettingsCard(title = "TMDB CN 优化刮削器（免 Host 国内直连）") {
                SettingsToggleRow(
                    title = "优先使用 TMDB CN 中文刮削",
                    subtitle = "直连 api.tmdb.org，支持电影系列合集自动归集与 4x 并发提速；留空 Key 时自动回退豆瓣 / 猫眼",
                    checked = preferTmdb,
                    onCheckedChange = { v ->
                        preferTmdb = v
                        onUpdateTmdbConfig(v, tmdbApiKeyInput, tmdbApiBaseInput, tmdbImageBaseInput)
                    },
                    leftFocusRequester = sidebarFocusRequester
                )
                Spacer(Modifier.height(8.dp))
                TvSafeTextField(
                    value = tmdbApiKeyInput,
                    onValueChange = { tmdbApiKeyInput = it },
                    label = "TMDB API Key (v3) 或 Read Access Token (v4)",
                    isTv = adaptive.isTv,
                    modifier = Modifier.fillMaxWidth().leftToSidebar()
                )
                Spacer(Modifier.height(8.dp))
                if (isCompact) {
                    TvSafeTextField(
                        value = tmdbApiBaseInput,
                        onValueChange = { tmdbApiBaseInput = it },
                        label = "API Base",
                        isTv = adaptive.isTv,
                        modifier = Modifier.fillMaxWidth().leftToSidebar()
                    )
                    Spacer(Modifier.height(8.dp))
                    TvSafeTextField(
                        value = tmdbImageBaseInput,
                        onValueChange = { tmdbImageBaseInput = it },
                        label = "图片 CDN Base",
                        isTv = adaptive.isTv,
                        modifier = Modifier.fillMaxWidth().leftToSidebar()
                    )
                } else {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        TvSafeTextField(
                            value = tmdbApiBaseInput,
                            onValueChange = { tmdbApiBaseInput = it },
                            label = "API Base",
                            isTv = adaptive.isTv,
                            modifier = Modifier.weight(1f).leftToSidebar()
                        )
                        TvSafeTextField(
                            value = tmdbImageBaseInput,
                            onValueChange = { tmdbImageBaseInput = it },
                            label = "图片 CDN Base",
                            isTv = adaptive.isTv,
                            modifier = Modifier.weight(1f)
                        )
                    }
                }
                if (tmdbTestMsg.isNotBlank()) {
                    Text(
                        text = tmdbTestMsg,
                        color = if (tmdbTestMsg.contains("成功") || tmdbTestMsg.contains("已保存")) ObsidianColors.Success else ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelMedium,
                        modifier = Modifier.padding(top = 6.dp)
                    )
                }
                Spacer(Modifier.height(10.dp))
                Row(
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Button(
                        onClick = {
                            if (!adaptive.isTv) focusManager.clearFocus()
                            keyboardController?.hide()
                            hideSoftKeyboard(view, clearViewFocus = false)
                            onUpdateTmdbConfig(preferTmdb, tmdbApiKeyInput, tmdbApiBaseInput, tmdbImageBaseInput)
                            tmdbTestMsg = "已保存 TMDB 配置"
                        },
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier.leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) { Text("保存 TMDB 设置", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false) }
                    OutlinedButton(
                        enabled = !testingTmdb,
                        onClick = {
                            if (!adaptive.isTv) focusManager.clearFocus()
                            keyboardController?.hide()
                            hideSoftKeyboard(view, clearViewFocus = false)
                            testingTmdb = true
                            tmdbTestMsg = "正在测试连通性…"
                            scope.launch {
                                val (_, msg) = onTestTmdb(tmdbApiKeyInput, tmdbApiBaseInput)
                                tmdbTestMsg = msg
                                testingTmdb = false
                            }
                        },
                        shape = RoundedCornerShape(10.dp),
                        border = BorderStroke(1.dp, ObsidianColors.Border),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) { Text(if (testingTmdb) "测试中…" else "测试连通性", color = ObsidianColors.TextPrimary) }
                }
            }

            Spacer(Modifier.height(14.dp))

            // Cross-device Account + LAN Sync Card
            SettingsCard(title = "跨端账号互通与局域网同步") {
                Text(
                    text = "登录同一夸克账号自动互通片库、手动海报匹配与观看进度（存入网盘 QuarkBox同步 目录，严格不含任何 Cookie 或 Key）",
                    color = ObsidianColors.TextSecondary,
                    style = MaterialTheme.typography.labelMedium
                )
                Spacer(Modifier.height(8.dp))
                SettingsToggleRow(
                    title = "账号云端自动互通",
                    subtitle = "启动与登录后自动拉取云端片库/进度，扫描、编辑与播放结束自动上传更新",
                    checked = autoCloudSync,
                    onCheckedChange = { v ->
                        autoCloudSync = v
                        onToggleAutoCloudSync(v)
                    },
                    leftFocusRequester = sidebarFocusRequester
                )
                Spacer(Modifier.height(8.dp))
                Button(
                    enabled = quarkLoggedIn && !cloudSyncing,
                    onClick = {
                        cloudSyncing = true
                            cloudSyncMsg = "正在双向同步夸克云端片库与进度…"
                        scope.launch {
                                cloudSyncMsg = runCatching { onCloudSyncNow() }.getOrElse { "云端同步失败：${it.message}" }
                            cloudSyncing = false
                        }
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                    shape = RoundedCornerShape(10.dp),
                    modifier = Modifier.fillMaxWidth().leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Icon(Icons.Rounded.Sync, null, modifier = Modifier.size(16.dp))
                    Spacer(Modifier.width(6.dp))
                    Text(if (cloudSyncing) "正在云端同步…" else "立即云端双向同步", fontWeight = FontWeight.Bold)
                }
                if (cloudSyncMsg.isNotBlank()) {
                    Text(
                        text = cloudSyncMsg,
                        color = if (cloudSyncMsg.contains("完成")) ObsidianColors.Success else ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelMedium,
                        modifier = Modifier.padding(top = 6.dp)
                    )
                }
                Spacer(Modifier.height(10.dp))
                TvSafeTextField(
                    value = lanSyncUrlInput,
                    onValueChange = { lanSyncUrlInput = it },
                    label = "电脑端局域网同步地址",
                    placeholder = "http://192.168.x.x:端口/sync?pin=xxxxxx",
                    isTv = adaptive.isTv,
                    modifier = Modifier.fillMaxWidth().leftToSidebar()
                )
                if (lanSyncMsg.isNotBlank()) {
                    Text(
                        text = lanSyncMsg,
                        color = if (lanSyncMsg.contains("完成")) ObsidianColors.Success else ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelMedium,
                        modifier = Modifier.padding(top = 6.dp)
                    )
                }
                Spacer(Modifier.height(10.dp))
                @Composable
                fun pullLanBtn(btnMod: Modifier) {
                    Button(
                        enabled = !lanSyncing && lanSyncUrlInput.isNotBlank(),
                        onClick = {
                            lanSyncing = true
                            lanSyncMsg = "正在从电脑拉取片库与自定义海报…"
                            scope.launch {
                                runCatching { onLanSyncPull(lanSyncUrlInput) }
                                    .onSuccess { res ->
                                        lanSyncMsg = "同步完成：合并 ${res.mergedItems} 部影视，${res.mergedProgress} 条进度，${res.downloadedCovers} 张海报"
                                    }
                                    .onFailure { err ->
                                        lanSyncMsg = "同步失败：${err.message ?: "请检查同一 Wi-Fi 与地址"}"
                                    }
                                lanSyncing = false
                            }
                        },
                        colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Amber, contentColor = ObsidianColors.OnAmber),
                        shape = RoundedCornerShape(10.dp),
                        modifier = btnMod.leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Icon(Icons.Rounded.CloudDownload, null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(4.dp))
                        Text("从电脑拉取", fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                    }
                }
                if (isCompact) {
                    pullLanBtn(Modifier.fillMaxWidth())
                    Spacer(Modifier.height(8.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        OutlinedButton(
                            onClick = onExportSyncJson,
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, ObsidianColors.Border),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f).leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Icon(Icons.Rounded.UploadFile, null, tint = ObsidianColors.TextPrimary, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("导出 JSON", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false)
                        }
                        OutlinedButton(
                            onClick = onImportSyncJson,
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, ObsidianColors.Border),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f).tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) { Text("导入 JSON", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false) }
                    }
                } else {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        pullLanBtn(Modifier.weight(1f))
                        OutlinedButton(
                            onClick = onExportSyncJson,
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, ObsidianColors.Border),
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Icon(Icons.Rounded.UploadFile, null, tint = ObsidianColors.TextPrimary, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("导出 JSON", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false)
                        }
                        OutlinedButton(
                            onClick = onImportSyncJson,
                            shape = RoundedCornerShape(10.dp),
                            border = BorderStroke(1.dp, ObsidianColors.Border),
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) { Text("导入 JSON", color = ObsidianColors.TextPrimary, maxLines = 1, softWrap = false) }
                    }
                }
            }

            Spacer(Modifier.height(14.dp))

            // Playback Preferences Card
            SettingsCard(title = "原生播放器与多设备适配") {
                Text("默认首选画质", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                Spacer(Modifier.height(8.dp))
                val resOptions = listOf(
                    "auto" to "自动最高",
                    "4k" to "4K",
                    "2k" to "2K",
                    "super" to "超清",
                    "high" to "高清",
                    "original" to "原画直链"
                )
                LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    items(resOptions) { (key, label) ->
                        val sel = prefs.preferredResolution.equals(key, ignoreCase = true)
                        FilterChip(
                            selected = sel,
                            onClick = { onUpdatePrefs { it.copy(preferredResolution = key) } },
                            label = { Text(label) },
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

                Spacer(Modifier.height(12.dp))
                Text("外挂字幕默认字号", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                Spacer(Modifier.height(8.dp))
                val sizeOptions = listOf(14f to "小", 18f to "标准", 22f to "大", 26f to "特大")
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    sizeOptions.forEach { (sp, label) ->
                        val sel = prefs.subtitleSizeSp == sp
                        FilterChip(
                            selected = sel,
                            onClick = { onUpdatePrefs { it.copy(subtitleSizeSp = sp) } },
                            label = { Text(label) },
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

                Spacer(Modifier.height(10.dp))
                SettingsToggleRow(
                    title = "默认优先「原画直链」播放",
                    subtitle = "保留 MKV/MP4 内嵌多国字幕、次音轨与杜比视界原画，避免网盘转码剥离内嵌字幕",
                    checked = config.preferOriginalStream,
                    onCheckedChange = onUpdatePreferOriginalStream,
                    leftFocusRequester = sidebarFocusRequester
                )
                SettingsToggleRow(
                    title = "剧集自动连播下一集",
                    subtitle = "单集播完后自动倒计时切换至下一集",
                    checked = prefs.autoPlayNext,
                    onCheckedChange = { v -> onUpdatePrefs { it.copy(autoPlayNext = v) } },
                    leftFocusRequester = sidebarFocusRequester
                )
                SettingsToggleRow(
                    title = "手机进入播放页自动横屏",
                    subtitle = "平板端默认随设备当前方向自由旋转，手机端自动切换影院横屏",
                    checked = prefs.autoLandscapeOnPhone,
                    onCheckedChange = { v -> onUpdatePrefs { it.copy(autoLandscapeOnPhone = v) } },
                    leftFocusRequester = sidebarFocusRequester
                )
                SettingsToggleRow(
                    title = "TV / 投影仪大屏遥控模式",
                    subtitle = "电视与投影仪自动开启 10 英尺安全边距与遥控器焦点；普通盒子或平板也可手动启用",
                    checked = prefs.tvModeOverride,
                    onCheckedChange = { v -> onUpdatePrefs { it.copy(tvModeOverride = v) } },
                    leftFocusRequester = sidebarFocusRequester
                )

                Spacer(Modifier.height(10.dp))
                Text("默认外部播放器（支持芝杜 / Kodi / Nova / MX / VLC）", color = ObsidianColors.TextPrimary, style = MaterialTheme.typography.titleMedium)
                Spacer(Modifier.height(8.dp))
                LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    item {
                        val sel = prefs.externalPlayerPackage.isBlank()
                        FilterChip(
                            selected = sel,
                            onClick = { onUpdatePrefs { it.copy(externalPlayerPackage = "") } },
                            label = { Text("自动 / 弹窗选择") },
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp)),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = ObsidianColors.AmberDim,
                                selectedLabelColor = ObsidianColors.AmberBright,
                                containerColor = ObsidianColors.Card,
                                labelColor = ObsidianColors.TextSecondary
                            )
                        )
                    }
                    items(externalPlayers, key = { it.packageName }) { opt ->
                        val sel = prefs.externalPlayerPackage == opt.packageName
                        FilterChip(
                            selected = sel,
                            onClick = { onUpdatePrefs { it.copy(externalPlayerPackage = opt.packageName) } },
                            label = { Text(opt.label) },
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
            }

            Spacer(Modifier.height(14.dp))

            // Version & Auto Update Card
            SettingsCard(title = "软件版本与更新") {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    val hasPendingUpd = availableUpdate != null && availableUpdate.hasUpdate
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "QuarkBox Android Native v${BuildConfig.VERSION_NAME}",
                            color = ObsidianColors.TextPrimary,
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold
                        )
                        Spacer(Modifier.height(3.dp))
                        Text(
                            text = if (hasPendingUpd) {
                                "发现新版本 v${availableUpdate!!.latestVersion}，点击右侧按钮一键下载安装并保留全部片库数据"
                            } else {
                                "从 GitHub Releases 自动检查最新版本，确认后一键下载校验并无损覆盖升级"
                            },
                            color = if (hasPendingUpd) ObsidianColors.AmberBright else ObsidianColors.TextSecondary,
                            style = MaterialTheme.typography.labelMedium
                        )
                    }
                    Spacer(Modifier.width(12.dp))
                    Button(
                        enabled = !checkingUpdate,
                        onClick = onCheckUpdate,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier.leftToSidebar().tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        if (checkingUpdate) {
                            CircularProgressIndicator(
                                color = ObsidianColors.OnAmber,
                                strokeWidth = 2.dp,
                                modifier = Modifier.size(16.dp)
                            )
                            Spacer(Modifier.width(6.dp))
                            Text("检查中…", fontWeight = FontWeight.Bold)
                        } else {
                            Icon(Icons.Rounded.SystemUpdate, null, modifier = Modifier.size(18.dp))
                            Spacer(Modifier.width(6.dp))
                            Text(if (hasPendingUpd) "更新 v${availableUpdate!!.latestVersion}" else "检查更新", fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }

            Spacer(Modifier.height(14.dp))

            // Gesture & Device Info Card
            SettingsCard(title = "手势操作指南") {
                val tips = listOf(
                    "单击画面：显示 / 隐藏播放控制栏",
                    "双击左 / 右侧：快退 / 快进 10 秒，双击中间：暂停 / 播放",
                    "长按屏幕：临时 2.0× 倍速快进，松手即恢复原速",
                    "左右滑动：精准拖拽进度预览；左侧上下滑调亮度，右侧上下滑调音量",
                    "画中画 (PiP)：播放时点右上角画中画或返回桌面即可悬浮小窗观看"
                )
                tips.forEach { line ->
                    Text(
                        text = "• $line",
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.bodyMedium,
                        modifier = Modifier.padding(vertical = 3.dp)
                    )
                }
                Spacer(Modifier.height(10.dp))
                Text(
                    text = "QuarkBox Android Native v${BuildConfig.VERSION_NAME} · 智能意图归类 v3 + Jetpack Compose + Media3 硬解 · 免 Root",
                    color = ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.labelMedium
                )
            }

            Spacer(Modifier.height(if (adaptive.isTv) 72.dp else 24.dp))
        }
    }

    pendingConfirm?.let { (title, message, action) ->
        AlertDialog(
            onDismissRequest = { pendingConfirm = null },
            containerColor = ObsidianColors.Surface,
            title = { Text(title, color = ObsidianColors.TextPrimary) },
            text = { Text(message, color = ObsidianColors.TextSecondary) },
            confirmButton = {
                Button(
                    onClick = {
                        pendingConfirm = null
                        action()
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = ObsidianColors.Error, contentColor = Color.White),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) { Text("确认继续", fontWeight = FontWeight.Bold) }
            },
            dismissButton = {
                TextButton(onClick = { pendingConfirm = null }, modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))) {
                    Text("取消", color = ObsidianColors.TextSecondary)
                }
            }
        )
    }
}

@Composable
private fun SettingsCard(title: String, content: @Composable () -> Unit) {
    Surface(
        shape = RoundedCornerShape(16.dp),
        color = ObsidianColors.Surface,
        border = BorderStroke(1.dp, ObsidianColors.Border),
        modifier = Modifier.fillMaxWidth()
    ) {
        Column(modifier = Modifier.padding(18.dp)) {
            Text(
                text = title,
                color = ObsidianColors.AmberBright,
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.Bold
            )
            Spacer(Modifier.height(12.dp))
            content()
        }
    }
}

@Composable
private fun SettingsToggleRow(
    title: String,
    subtitle: String,
    checked: Boolean,
    onCheckedChange: (Boolean) -> Unit,
    leftFocusRequester: FocusRequester? = null
) {
    val rowInteraction = remember { MutableInteractionSource() }
    val rowFocused by rowInteraction.collectIsFocusedAsState()
    Surface(
        onClick = { onCheckedChange(!checked) },
        interactionSource = rowInteraction,
        shape = RoundedCornerShape(12.dp),
        color = if (rowFocused) ObsidianColors.CardHover else Color.Transparent,
        modifier = Modifier
            .fillMaxWidth()
            .padding(vertical = 3.dp)
            .let { m -> if (leftFocusRequester != null) m.focusProperties { left = leftFocusRequester } else m }
            .tvFocusHighlight(RoundedCornerShape(12.dp), focusedScale = 1.015f)
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 10.dp, vertical = 8.dp)
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    title,
                    color = if (rowFocused) TvFocusRingColor else ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.bodyLarge
                )
                Text(subtitle, color = ObsidianColors.TextMuted, style = MaterialTheme.typography.labelMedium)
            }
            Spacer(Modifier.width(12.dp))
            Switch(
                checked = checked,
                onCheckedChange = null,
                modifier = Modifier.focusProperties { canFocus = false },
                colors = SwitchDefaults.colors(
                    checkedThumbColor = ObsidianColors.OnAmber,
                    checkedTrackColor = ObsidianColors.Amber,
                    uncheckedThumbColor = ObsidianColors.TextSecondary,
                    uncheckedTrackColor = ObsidianColors.Card
                )
            )
        }
    }
}

/* ==================== GitHub Release Auto-Update Dialog ==================== */

@Composable
fun AppUpdateDialog(
    info: AppUpdateInfo,
    downloading: Boolean,
    progress: UpdateDownloadProgress?,
    errorMsg: String,
    needInstallPermission: Boolean,
    downloadedReady: Boolean,
    onStartDownload: () -> Unit,
    onInstallDownloaded: () -> Unit,
    onOpenPermissionSettings: () -> Unit,
    onOpenReleasePage: () -> Unit,
    onDismiss: () -> Unit
) {
    AlertDialog(
        onDismissRequest = { if (!downloading) onDismiss() },
        containerColor = ObsidianColors.Surface,
        titleContentColor = ObsidianColors.TextPrimary,
        textContentColor = ObsidianColors.TextSecondary,
        title = {
            Column {
                Text(
                    text = "发现新版本，是否更新？",
                    color = ObsidianColors.TextPrimary,
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.Bold
                )
                Spacer(Modifier.height(6.dp))
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Surface(
                        shape = RoundedCornerShape(999.dp),
                        color = ObsidianColors.AmberDim,
                        border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.5f))
                    ) {
                        Text(
                            text = "v${info.currentVersion} → v${info.latestVersion}",
                            color = ObsidianColors.AmberBright,
                            style = MaterialTheme.typography.labelMedium,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 3.dp)
                        )
                    }
                    if (info.assetSize > 0L) {
                        Text(
                            text = formatFileSize(info.assetSize),
                            color = ObsidianColors.TextMuted,
                            style = MaterialTheme.typography.labelMedium
                        )
                    }
                }
            }
        },
        text = {
            Column(modifier = Modifier.fillMaxWidth()) {
                Surface(
                    shape = RoundedCornerShape(10.dp),
                    color = ObsidianColors.Bg,
                    border = BorderStroke(1.dp, ObsidianColors.BorderSubtle),
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(180.dp)
                ) {
                    val notesScroll = rememberScrollState()
                    Text(
                        text = info.releaseNotes.ifBlank { "本次更新包含功能升级与体验优化，建议更新到最新版本。" },
                        color = ObsidianColors.TextSecondary,
                        style = MaterialTheme.typography.bodySmall,
                        modifier = Modifier
                            .verticalScroll(notesScroll)
                            .padding(12.dp)
                    )
                }

                if (downloading && progress != null) {
                    Spacer(Modifier.height(12.dp))
                    val sizeText = if (progress.totalBytes > 0L) {
                        " (${formatFileSize(progress.bytesReceived)} / ${formatFileSize(progress.totalBytes)})"
                    } else ""
                    Text(
                        text = "${progress.stage}$sizeText",
                        color = ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.labelMedium,
                        maxLines = 2,
                        overflow = TextOverflow.Ellipsis
                    )
                    Spacer(Modifier.height(6.dp))
                    LinearProgressIndicator(
                        progress = { progress.percent.coerceIn(0f, 1f) },
                        color = ObsidianColors.Amber,
                        trackColor = ObsidianColors.Card,
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(6.dp)
                            .clip(RoundedCornerShape(3.dp))
                    )
                }

                if (needInstallPermission && downloadedReady) {
                    Spacer(Modifier.height(10.dp))
                    Text(
                        text = "安装包已下载并校验通过！请先允许本应用「安装未知应用」，授权后点击「立即安装」即可覆盖升级。",
                        color = ObsidianColors.AmberBright,
                        style = MaterialTheme.typography.bodySmall
                    )
                }

                if (errorMsg.isNotBlank()) {
                    Spacer(Modifier.height(10.dp))
                    Text(
                        text = errorMsg,
                        color = ObsidianColors.Error,
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }
        },
        confirmButton = {
            when {
                needInstallPermission && downloadedReady -> {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedButton(
                            onClick = onOpenPermissionSettings,
                            border = BorderStroke(1.dp, ObsidianColors.Amber.copy(alpha = 0.6f)),
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("去授权", color = ObsidianColors.AmberBright)
                        }
                        Button(
                            onClick = onInstallDownloaded,
                            colors = ButtonDefaults.buttonColors(
                                containerColor = ObsidianColors.Amber,
                                contentColor = ObsidianColors.OnAmber
                            ),
                            modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                        ) {
                            Text("立即安装", fontWeight = FontWeight.Bold)
                        }
                    }
                }
                downloadedReady && !downloading -> {
                    Button(
                        onClick = onInstallDownloaded,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text("立即安装", fontWeight = FontWeight.Bold)
                    }
                }
                else -> {
                    Button(
                        enabled = !downloading,
                        onClick = onStartDownload,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ObsidianColors.Amber,
                            contentColor = ObsidianColors.OnAmber
                        ),
                        modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                    ) {
                        Text(if (downloading) "正在下载…" else "立即更新", fontWeight = FontWeight.Bold)
                    }
                }
            }
        },
        dismissButton = {
            Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                TextButton(
                    enabled = !downloading,
                    onClick = onOpenReleasePage,
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                ) {
                    Text("发布页", color = ObsidianColors.TextSecondary)
                }
                TextButton(
                    onClick = onDismiss,
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                ) {
                    Text(if (downloading) "取消下载" else "暂不更新", color = ObsidianColors.TextSecondary)
                }
            }
        }
    )
}
