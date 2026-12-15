$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
[void][System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path $repoRoot 'release\QuarkBox-Native\QuarkBox.exe')))

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERTION FAILED: $msg" }
    Write-Host "[PASS] $msg" -ForegroundColor Green
}

# === PART 1: Nested Subtitle Folders & Episode Parsing Regressions (MediaParser) ===
$videos = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'
$subs = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'

for ($e = 1; $e -le 7; $e++) {
    $se = ('S01E{0:D2}' -f $e)
    $vf = New-Object QuarkBoxNative.QuarkFileEntry
    $vf.Fid = "v_$e"
    $vf.Name = "Andor.$se.1080p.mkv"
    $vf.Path = "/剧集/安多/Season 1/Andor.$se.1080p.mkv"
    $vf.Size = 2147483648
    $videos.Add($vf)
}

# E01: Bracketed fansub [01] inside nested Subs/Season 1/简体/
$s1 = New-Object QuarkBoxNative.QuarkFileEntry
$s1.Fid = 'sub_1'; $s1.Name = '[SubGroup] Andor [01][1080p].chs.ass'
$s1.Path = '/剧集/安多/Subs/Season 1/简体/[SubGroup] Andor [01][1080p].chs.ass'
$subs.Add($s1)

# E02: 【02】 inside 字幕/双语/
$s2 = New-Object QuarkBoxNative.QuarkFileEntry
$s2.Fid = 'sub_2'; $s2.Name = '安多 【02】.ass'
$s2.Path = '/剧集/安多/字幕/双语/安多 【02】.ass'
$subs.Add($s2)

# E03: Trailing dash/space number "Andor - 03.chs.ass" + also an unparsed generic "Special.Commentary.ass" in Season 1!
$s3 = New-Object QuarkBoxNative.QuarkFileEntry
$s3.Fid = 'sub_3'; $s3.Name = 'Andor - 03.chs.ass'
$s3.Path = '/剧集/安多/Season 1/Andor - 03.chs.ass'
$subs.Add($s3)

$sUnparsed = New-Object QuarkBoxNative.QuarkFileEntry
$sUnparsed.Fid = 'sub_unparsed'; $sUnparsed.Name = '安多花絮访谈.chs&eng.ass'
$sUnparsed.Path = '/剧集/安多/Season 1/安多花絮访谈.chs&eng.ass'
$subs.Add($sUnparsed)

# E04: Parent dir carries episode (RARBG style: Subs/Andor.S01E04.1080p/2_Chinese.srt)
$s4 = New-Object QuarkBoxNative.QuarkFileEntry
$s4.Fid = 'sub_4'; $s4.Name = '2_Chinese.srt'
$s4.Path = '/剧集/安多/Subs/Andor.S01E04.1080p/2_Chinese.srt'
$subs.Add($s4)

# E05 & E06: Chinese numeral episodes (第五集.ass, 第十二集.srt -> test E05 matches 第五集 and not 第十二集!)
$s5 = New-Object QuarkBoxNative.QuarkFileEntry
$s5.Fid = 'sub_5'; $s5.Name = '安多 第五集.ass'
$s5.Path = '/剧集/安多/Season 1/外挂/安多 第五集.ass'
$subs.Add($s5)

# E07: .sup image subtitle under Season 1/Subs/
$s7 = New-Object QuarkBoxNative.QuarkFileEntry
$s7.Fid = 'sub_7'; $s7.Name = 'Andor.S01E07.chs.sup'
$s7.Path = '/剧集/安多/Season 1/Subs/Andor.S01E07.chs.sup'
$subs.Add($s7)

$grouped = [QuarkBoxNative.MediaParser]::GroupMedia($videos, $subs, '剧集')
Assert-True ($grouped.Count -eq 1) "Nested-sub TV test grouped 1 show"
$show = $grouped[0]
Assert-True ($show.Subtitles.Count -eq 7) "ALL 7 nested/sup/cn subtitles collected across multi-level subdirs (got $($show.Subtitles.Count))"

$f1 = $show.Files | Where-Object { $_.Episode -eq 1 } | Select-Object -First 1
$p1 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $f1, $true)
Assert-True ($p1 -ne $null -and $p1.Fid -eq 'sub_1') "E01 matched bracketed nested [SubGroup] Andor [01][1080p].chs.ass"

$f2 = $show.Files | Where-Object { $_.Episode -eq 2 } | Select-Object -First 1
$p2 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $f2, $true)
Assert-True ($p2 -ne $null -and $p2.Fid -eq 'sub_2') "E02 matched nested 【02】 subtitle"

$f3 = $show.Files | Where-Object { $_.Episode -eq 3 } | Select-Object -First 1
$p3 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $f3, $true)
Assert-True ($p3 -ne $null -and $p3.Fid -eq 'sub_3') "E03 matched trailing number Andor - 03.chs.ass"

$f4 = $show.Files | Where-Object { $_.Episode -eq 4 } | Select-Object -First 1
$p4 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $f4, $true)
Assert-True ($p4 -ne $null -and $p4.Fid -eq 'sub_4') "E04 matched RARBG parent-dir Subs/Andor.S01E04.1080p/2_Chinese.srt"

$f5 = $show.Files | Where-Object { $_.Episode -eq 5 } | Select-Object -First 1
$p5 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $f5, $true)
Assert-True ($p5 -ne $null -and $p5.Fid -eq 'sub_5') "E05 matched Chinese numeral 第五集"

# E06 has NO episode-6 subtitle; Season 1/ has unparsed '安多花絮访谈.chs&eng.ass' -> MUST NOT false-attach!
$f6 = $show.Files | Where-Object { $_.Episode -eq 6 } | Select-Object -First 1
$p6 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $f6, $true)
Assert-True ($p6 -eq $null) "E06 with unparsed/wrong subs in Season 1 safely returns null (no wrong-episode auto-attach!)"

# Manual selection list MUST still retain all 7 subtitles for E06
$sorted6 = [QuarkBoxNative.MediaParser]::SortSubtitlesForFile($show.Subtitles, $f6, $true)
Assert-True ($sorted6.Count -eq 7) "SortSubtitlesForFile retains all 7 cloud subtitles for manual selection"

# === PART 2: Static Multi-Platform Regression Guards ===
$checks = @(
    @{ File = 'native\Program.cs'; Pattern = 'SecurityProtocol \|= SecurityProtocolType\.Tls12'; Desc = 'Windows Program.cs separates TLS 1.2 from optional TLS 1.3' },
    @{ File = 'native\UpdateService.cs'; Pattern = 'CheckViaGitHubWebAsync'; Desc = 'Windows UpdateService prioritizes web redirect' },
    @{ File = 'native\MpvNative.cs'; Pattern = 'reset-on-next-file.*aid'; Desc = 'Windows MpvNative sets reset-on-next-file=aid' },
    @{ File = 'native\MpvNative.cs'; Pattern = 'ImmAssociateContext'; Desc = 'Windows MpvNative disables IME on video HWND' },
    @{ File = 'native\PlayerOverlayWindow.cs'; Pattern = 'InputMethod\.SetIsInputMethodEnabled'; Desc = 'Windows PlayerOverlayWindow disables IME' },
    @{ File = 'native\PlayerOverlayWindow.cs'; Pattern = 'Key\.ImeProcessed'; Desc = 'Windows PlayerOverlayWindow handles ImeProcessed hotkeys' },
    @{ File = 'native\MainWindow.cs'; Pattern = 'PreviewKeyDown'; Desc = 'Windows MainWindow searchBox uses PreviewKeyDown and clears focus' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt'; Pattern = 'EXTENSION_RENDERER_MODE_PREFER'; Desc = 'Android PlayerActivity prioritizes FfmpegAudioRenderer for audio' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt'; Pattern = 'AudioCapabilities\.DEFAULT_AUDIO_CAPABILITIES'; Desc = 'Android PlayerActivity disables broken passthrough by default' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt'; Pattern = 'StereoDownmixAudioProcessor'; Desc = 'Android PlayerActivity includes StereoDownmixAudioProcessor' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt'; Pattern = 'PlayerFocusIconButton'; Desc = 'Android PlayerActivity uses TV focus-bordered icon buttons' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt'; Pattern = 'focusGroup\(\)'; Desc = 'Android PlayerActivity traps D-Pad focus inside drawers' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\player\PlayerActivity.kt'; Pattern = 'runCatching \{ localSubLauncher\.launch'; Desc = 'Android PlayerActivity protects TV devices without SAF picker' },
    @{ File = 'android-native\app\src\main\AndroidManifest.xml'; Pattern = 'windowSoftInputMode="stateAlwaysHidden"'; Desc = 'Android PlayerActivity forces soft keyboard hidden' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LoginDialog.kt'; Pattern = 'hideSoftKeyboard\(webViewRef,\s*clearViewFocus\s*=\s*true\)'; Desc = 'Android LoginDialog hides IME before WebView.destroy()' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\components\TvFocusComponents.kt'; Pattern = 'fun Modifier\.tvFocusHighlight'; Desc = 'Android TV UI defines high-contrast tvFocusHighlight modifier' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\components\TvFocusComponents.kt'; Pattern = 'object TvSafeMarginBringIntoViewSpec'; Desc = 'Android TV UI defines TvSafeMarginBringIntoViewSpec overscan scroll margin' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'LocalBringIntoViewSpec provides bringIntoViewSpec'; Desc = 'Android MainActivity provides TvSafeMarginBringIntoViewSpec in TV mode' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\components\CinemaComponents.kt'; Pattern = 'downFocusRequester'; Desc = 'Android ContinueWatchingCard wires downFocusRequester to prevent horizontal DPAD_DOWN trap' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'detailFocusRequester'; Desc = 'Android MainActivity layers detail overlay focus separately from preserved tab state' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'homeFocusRestoreToken'; Desc = 'Android MainActivity triggers Home/Collection focus restoration when leaving Detail' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'data class CloudDirNavState'; Desc = 'Android CloudBrowserScreen tracks per-folder scroll and focus memory' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'dirEntriesCache'; Desc = 'Android CloudBrowserScreen caches folder entries to eliminate loading unmount on Back' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'fun navigateIntoDir'; Desc = 'Android CloudBrowserScreen saves folder state before navigating into child directory' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'fun navigateBackToIndex'; Desc = 'Android CloudBrowserScreen restores parent folder focus on Back navigation' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'homeRestoreRequester'; Desc = 'Android HomeLibraryScreen restores exact card/collection focus after Back' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'colItemRestoreRequester'; Desc = 'Android HomeLibraryScreen focuses movie inside collection and restores on Detail Back' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'sidebarFocusRequester: FocusRequester\? = null'; Desc = 'Android SettingsScreen accepts sidebarFocusRequester for clean DPAD_LEFT return' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\components\TvFocusComponents.kt'; Pattern = 'fun TvSafeTextField'; Desc = 'Android TV UI defines TvSafeTextField dialog editor' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'Key\.DirectionRight'; Desc = 'Android MainActivity bridges DPAD_RIGHT from sidebar to right pane' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'KEYCODE_DPAD_RIGHT'; Desc = 'Android MainActivity auto-detects TV remote D-pad keys' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'contentFocusRequester'; Desc = 'Android MainActivity passes contentFocusRequester into active pane' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'pendingFocusRightToken'; Desc = 'Android MainActivity retries DPAD_RIGHT focus across unselected-tab AnimatedContent transitions' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'; Pattern = 'enter = \{ tabFocusRequesters\[currentTab\]'; Desc = 'Android MainActivity restores focus onto active sidebar tab when entering from right pane' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'; Pattern = 'TvSafeTextField\('; Desc = 'Android SettingsScreen uses TvSafeTextField to prevent auto-IME popup during D-pad scroll' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\MediaDetailScreen.kt'; Pattern = 'firstItemFocusRequester'; Desc = 'Android MediaDetailScreen wires explicit firstItemFocusRequester onto split-pane target' },
    @{ File = 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\MediaDetailScreen.kt'; Pattern = 'leftReturnFocusRequester'; Desc = 'Android MediaDetailScreen wires explicit leftReturnFocusRequester back to primary action' },
    @{ File = 'macos\Sources\QuarkBox\MpvPlayerEngine.swift'; Pattern = 'reset-on-next-file'; Desc = 'macOS MpvPlayerEngine resets aid on next file' },
    @{ File = 'ios\Sources\App\PlayerViewIOS.swift'; Pattern = 'embeddedAudibleTracks'; Desc = 'iOS PlayerViewIOS supports audible track inspection/picker' }
)

foreach ($c in $checks) {
    $full = Join-Path $repoRoot $c.File
    $txt = [System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8)
    Assert-True ([System.Text.RegularExpressions.Regex]::IsMatch($txt, $c.Pattern)) $c.Desc
}

$mainText = [System.IO.File]::ReadAllText((Join-Path $repoRoot 'android-native\app\src\main\java\com\quarkbox\app\MainActivity.kt'), [System.Text.Encoding]::UTF8)
Assert-True (-not $mainText.Contains('canFocus = isCurrentTarget')) 'Android MainActivity does NOT set canFocus = true on ScrollableNode descendants inside AnimatedContent'

$libText = [System.IO.File]::ReadAllText((Join-Path $repoRoot 'android-native\app\src\main\java\com\quarkbox\app\ui\screens\LibraryScreens.kt'), [System.Text.Encoding]::UTF8)
Assert-True (-not [System.Text.RegularExpressions.Regex]::IsMatch($libText, 'isScrollInProgress[\s\S]{0,160}clearFocus\(\)')) 'Android LibraryScreens has zero isScrollInProgress -> clearFocus() traps'

# === PART 3: Android Original-Quality Buffering & 88VIP Throttling ===
$androidRoot = Join-Path $repoRoot 'android-native\app\src\main\java\com\quarkbox\app'
$appText = [IO.File]::ReadAllText((Join-Path $androidRoot 'QuarkBoxApp.kt'), [Text.Encoding]::UTF8)
$proxyText = [IO.File]::ReadAllText((Join-Path $androidRoot 'data\LocalStreamProxy.kt'), [Text.Encoding]::UTF8)
$playerText = [IO.File]::ReadAllText((Join-Path $androidRoot 'player\PlayerActivity.kt'), [Text.Encoding]::UTF8)

# Limit each match to the Kotlin block ending at the same indentation.
function Get-KotlinBlock($source, $startPattern) {
    $pattern = '(?ms)^(?<indent>[ \t]*)' + $startPattern + '.*?^\k<indent>\}'
    return [regex]::Match($source, $pattern).Value -replace '(?m)^[ \t]*//.*$', ''
}

$onCreate = Get-KotlinBlock $appText 'override fun onCreate\(\)'
Assert-True ($onCreate -cmatch 'LocalStreamProxy\.initCacheDir\(cacheDir\)') 'Android onCreate initializes the stream cache'
$initCache = Get-KotlinBlock $proxyText 'fun initCacheDir\('
Assert-True ($initCache -cmatch 'File\(cacheDir,\s*"qb_stream_cache"\)' -and $initCache -cmatch 'cacheRoot = root') 'Android proxy uses qb_stream_cache for disk chunks'

$depth = [regex]::Match($proxyText, 'var prefetchAhead\s*=\s*if\s*\(totalSize > LARGE_STREAM\)\s*(\d+)L?\s+else\s+(\d+)L?')
Assert-True ($depth.Success -and [int]$depth.Groups[2].Value -ge 96 -and [int]$depth.Groups[1].Value -ge 192) 'Android prefetch depth reaches at least 96 chunks and 192 for large streams'
$prefetch = Get-KotlinBlock $proxyText 'private fun triggerPrefetch\('
Assert-True ($prefetch -cmatch 'if \(entry\.diskAvailable\) entry\.prefetchAhead' -and $prefetch -cmatch 'currentChunk \+ ahead') 'Android disk-backed prefetch uses the dynamic window'
$completed = Get-KotlinBlock $proxyText 'private fun cacheChunkLocked\('
Assert-True ($completed -cmatch '(?s)putRamLocked\(entry, idx, data\).*?fetchPool\.execute\s*\{\s*triggerPrefetch\(entry, entry\.lastReadChunk\)') 'Android completed chunks chain prefetch from the latest read position'

$probe = Get-KotlinBlock $proxyText 'private fun probeSize\('
$readChunk = Get-KotlinBlock $proxyText 'private fun readChunk\('
Assert-True ($probe -cmatch '429,\s*503\s*->\s*\{\s*throttle\(entry, res\)') 'Android size probes throttle on 429 and 503'
Assert-True ($readChunk -cmatch 'if \(res\.code == 429 \|\| res\.code == 503\) throttle\(entry, res\)') 'Android chunk reads throttle on 429 and 503'
$throttle = Get-KotlinBlock $proxyText 'private fun throttle\('
Assert-True ($throttle -cmatch 'res\.header\("Retry-After"\).*toLongOrNull\(\).*times\(1000L\)' -and
    $throttle -cmatch 'res\.headers\.getDate\("Retry-After"\)' -and
    $throttle -cmatch 'entry\.retryAfterUntilMs = .*now \+ retryMs') 'Android throttle honors Retry-After seconds and HTTP dates'
Assert-True ($proxyText -cmatch 'const val MIN_CONCURRENCY\s*=\s*2\b' -and
    $throttle -cmatch 'maxOf\(MIN_CONCURRENCY, entry\.activeConcurrency / 2\)' -and
    $prefetch -cmatch 'currentTimeMillis\(\) < entry\.backoffUntilMs\) MIN_CONCURRENCY') 'Android backoff reduces prefetch concurrency to a floor of 2'
$attempt = Get-KotlinBlock $proxyText 'private fun fetchSingleAttempt\('
$wait = [regex]::Match($attempt, 'val waitMs = if \(now < entry\.backoffUntilMs\) (\d+)L else (\d+)L')
Assert-True ($wait.Success -and [long]$wait.Groups[1].Value -gt [long]$wait.Groups[2].Value -and
    $attempt -cmatch '(?s)if \(item\.isPriority && !rescued && [^{]*!progressed\.get\(\) &&\s*!first\.isDone && now - started > waitMs && now >= entry\.retryAfterUntilMs\)\s*\{[^}]*item\.hedgeCall = call') 'Android delays hedging during backoff and blocks rescue during Retry-After or after progress'

$unregister = Get-KotlinBlock $proxyText 'fun unregisterStream\('
Assert-True ($unregister -cmatch 'entries\.remove\(token\)' -and $unregister -cmatch 'entry\.cancelled\.set\(true\)' -and
    $unregister -cmatch 'pending\.forEach \{ it\.cancelNow\(\) \}' -and $unregister -cmatch 'entry\.diskDir\?\.deleteRecursively\(\)') 'Android unregisterStream cancels outstanding work and deletes disk chunks'
$refresh = Get-KotlinBlock $proxyText 'private fun refresh\('
Assert-True ($refresh -cmatch '(?s)synchronized\(entry\.refreshLock\).*?entry\.refreshAuth\?\.invoke\(\).*?synchronized\(entry\.lock\)\s*\{\s*entry\.remoteUrl = auth\.first\s+entry\.cookie = auth\.second' -and
    $playerText -cmatch 'refreshAuth = refreshCb') 'Android refreshAuth updates URL and Cookie together under lock'

$loadControl = Get-KotlinBlock $playerText 'private fun buildPlayerLoadControl\('
Assert-True ($loadControl -cmatch 'val regular = !memory\.isLowRamDevice && memory\.largeMemoryClass >=' -and
    $playerText -cmatch 'val loadControl = buildPlayerLoadControl\(activity\)' -and $playerText -cmatch '\.setLoadControl\(loadControl\)') 'Android ExoPlayer uses memory-tiered load control'
$tierPattern = 'builder\.setBufferDurationsMs\(([\d_]+),\s*([\d_]+),[^)]*\)\s*\.setTargetBufferBytes\(([\d_]+)\s*\*\s*1024\s*\*\s*1024\)'
$regular = [regex]::Match($loadControl, 'if \(regular\)\s*\{\s*' + $tierPattern)
$low = [regex]::Match($loadControl, '\}\s*else\s*\{\s*' + $tierPattern + '[^}]*\.setPrioritizeTimeOverSizeThresholds\(false\)')
Assert-True ($regular.Success -and [int]($regular.Groups[1].Value -replace '_', '') -ge 75000 -and
    [int]($regular.Groups[3].Value -replace '_', '') -ge 160) 'Android regular devices buffer at least 75 seconds with a target of at least 160 MiB'
Assert-True ($low.Success -and [int]($low.Groups[2].Value -replace '_', '') -lt 120000 -and
    [int]($low.Groups[3].Value -replace '_', '') -le 88) 'Android low-memory devices prioritize bytes with a target at most 88 MiB and a maximum below 120 seconds'

Assert-True ($playerText -cmatch 'playerOkHttp = OkHttpClient\.Builder\(\)[^{]*\.readTimeout\(60L?,\s*TimeUnit\.SECONDS\)') 'Android player HTTP read timeout is 60 seconds'
$releaseProxy = 'activeProxy\.getAndSet\(null\)\?\.let\(LocalStreamProxy::unregisterStream\)'
Assert-True ((Get-KotlinBlock $playerText 'onDispose \{') -cmatch ($releaseProxy + '\s+exoPlayer\.release\(\)')) 'Android disposal unregisters the proxy before releasing ExoPlayer'
Assert-True ((Get-KotlinBlock $playerText 'fun resolvePlayableUrl\(') -cmatch ('\{\s*' + $releaseProxy)) 'Android variant switches unregister the previous proxy before resolving playback'
Assert-True ((Get-KotlinBlock $playerText 'LaunchedEffect\(currentFid, retryToken\)') -cmatch ('exoPlayer\.clearMediaItems\(\)\s*' + $releaseProxy)) 'Android file switches unregister the previous proxy when clearing media'

# === PART 4: macOS deep buffering, sync and playback controls ===
$macRoot = Join-Path $repoRoot 'macos\Sources\QuarkBox'
$coreRoot = Join-Path $repoRoot 'apple-core\Sources\QuarkBoxCore'

function Read-SwiftSource($root, $name) {
    $source = [IO.File]::ReadAllText((Join-Path $root $name), [Text.Encoding]::UTF8)
    return $source -creplace '(?m)^[ \t]*//.*$', ''
}

function Get-SwiftBlock($source, $declaration) {
    $pattern = '(?ms)^(?<indent>[ \t]*)' + [regex]::Escape($declaration) + '.*?^\k<indent>\}'
    $block = [regex]::Match($source, $pattern)
    if (!$block.Success) { throw "Missing Swift block: $declaration" }
    return $block.Value
}

$engine = Get-SwiftBlock (Read-SwiftSource $macRoot 'MpvPlayerEngine.swift') 'private func initializeEngine('
Assert-True ($engine -cmatch 'setOption\("demuxer-max-bytes",\s*"512MiB"\)') 'macOS mpv demuxer buffers 512 MiB'
Assert-True ($engine -cmatch 'setOption\("demuxer-readahead-secs",\s*"240"\)') 'macOS mpv reads ahead 240 seconds'
Assert-True ($engine -cmatch 'setOption\("cache-secs",\s*"240"\)') 'macOS mpv caches 240 seconds'
Assert-True ($engine -cmatch 'setOption\("stream-lavf-o",\s*"(?:[^",]+,)*reconnect=1(?:,|")') 'macOS mpv enables lavf reconnect'

$swiftProxy = Read-SwiftSource $coreRoot 'LocalStreamProxy.swift'
$platforms = [regex]::Match($swiftProxy, '#if os\(macOS\)(?<mac>[^#]*)#else(?<other>[^#]*)#endif')
Assert-True ($platforms.Success -and $platforms.Groups['mac'].Value -cmatch 'let baseConcurrency =' -and
    $platforms.Groups['other'].Value -cmatch 'let baseConcurrency =') 'Apple proxy keeps separate macOS and fallback concurrency settings'
Assert-True ($platforms.Groups['mac'].Value -cmatch '(?s)let cacheRoot = [^\n]*\.cachesDirectory.*?\.appendingPathComponent\("qb_stream_cache",\s*isDirectory: true\)' -and
    $platforms.Groups['other'].Value -cnotmatch 'qb_stream_cache') 'macOS proxy stores disk chunks under qb_stream_cache'

$statusError = Get-SwiftBlock $swiftProxy 'private struct UpstreamStatusError:'
$needsRefresh = Get-SwiftBlock $swiftProxy 'private func needsRefresh('
$retryWait = Get-SwiftBlock $swiftProxy 'private func waitForRetry('
Assert-True ($statusError -cmatch 'value\(forHTTPHeaderField: "Retry-After"\)' -and
    $statusError -cmatch 'var seconds = Double\(value\)' -and $statusError -cmatch 'formatter\.date\(from: value\)\?\.timeIntervalSinceNow' -and
    $statusError -cmatch 'retryMs = .*seconds.*\* 1000') 'Apple proxy parses Retry-After seconds and HTTP dates'
Assert-True ($needsRefresh -cmatch 'if error\.code == 429 \|\| error\.code == 503 \{[^}]*entry\.retryAfterMs = max\(entry\.retryAfterMs, now \+ max\(\d+, error\.retryMs\)\)' -and
    $retryWait -cmatch '(?s)entry\.retryAfterMs.*?max\(earliest, deadline\).*?Task\.sleep' -and
    (Get-SwiftBlock $swiftProxy 'private func fetchSingleAttempt(') -cmatch '(?s)await waitForRetry\(.*?needsRefresh\(error,') 'Apple proxy honors the shared 429/503 retry deadline on chunk requests'

$swiftPrefetch = Get-SwiftBlock $swiftProxy 'private func triggerPrefetch('
$floor = [regex]::Match($swiftProxy, 'let minConcurrency\s*=\s*(\d+)\b')
Assert-True ($floor.Success -and [int]$floor.Groups[1].Value -ge 2 -and
    $needsRefresh -cmatch 'max\(minConcurrency, entry\.activeConcurrency / 2\)' -and
    $swiftPrefetch -cmatch 'entry\.backoffUntilMs \{ conc = minConcurrency \}' -and
    $swiftPrefetch -cmatch 'entry\.inFlight\.count >= conc') 'Apple proxy keeps at least two prefetch slots during backoff'
$storedChunk = Get-SwiftBlock $swiftProxy 'private func storeChunkInCache('
Assert-True ((Get-SwiftBlock $swiftProxy 'private func startChunkLocked(') -cmatch 'storeChunkInCache\(entry: entry,' -and
    $storedChunk -cmatch '(?s)entry\.chunks\[idx\] = data.*?return entry\.lastReadChunk >= 0 \? entry\.lastReadChunk : nil.*?if let current = current \{\s*queue\.async [^\n]*triggerPrefetch\(entry: entry, currentChunk: current\)') 'Apple proxy chains prefetch from the latest read position after caching a chunk'

$swiftUnregister = Get-SwiftBlock $swiftProxy 'public func unregisterStream('
$cancelStream = Get-SwiftBlock $swiftProxy 'private func cancelStream('
Assert-True ($swiftUnregister -cmatch '(?s)entries\.removeValue\(forKey: String\(token\)\).*?cancelStream\(entry\)' -and
    $cancelStream -cmatch 'entry\.cancelled = true' -and $cancelStream -cmatch 'task\.cancel\(\)' -and
    $cancelStream -cmatch '#if os\(macOS\)[^#]*removeItem\(at: dir\)') 'Apple unregisterStream cancels tasks and removes macOS disk chunks'
$swiftRefresh = Get-SwiftBlock $swiftProxy 'func refresh(entry:'
Assert-True ($swiftProxy -cmatch 'refreshAuth: refreshAuth\b' -and
    $swiftRefresh -cmatch '(?s)if let refresh = entry\.refreshAuth.*?await refresh\(\).*?entry\.lock\.withLock \{.*?entry\.remoteUrl = url\s+entry\.cookie = auth\.cookie') 'Apple refreshAuth updates the stream URL and cookie together'

$syncSource = Read-SwiftSource $coreRoot 'LibrarySyncService.swift'
$syncImport = Get-SwiftBlock $syncSource 'public static func importSyncJson('
Assert-True ($syncImport -cmatch 'let current = store\.progress\[itemId\]\s+var ip = current \?\? ItemProgress\(\)\s+for \(fid, value\) in filesDict where !fid\.isEmpty' -and
    $syncImport -cmatch 'let at = JsonHelper\.int64Val\(fd, "at"\)\s+if let local = ip\.files\[fid\], local\.at >= at \{ continue \}\s+ip\.files\[fid\] = FileProgress\(' -and
    $syncImport -cmatch 'if current != ip \{\s*store\.progress\[itemId\] = ip') 'Apple sync merges each fid independently and keeps newer or equal local progress'
$syncPush = Get-SwiftBlock $syncSource 'func push('
# Missing snapshots allow a first upload. A thrown download or import must skip it.
Assert-True ($syncPush -cmatch 'do \{\s*if let remoteJson = try await quark\.downloadSyncSnapshot\(\), !remoteJson\.isEmpty \{\s*try LibrarySyncService\.importSyncJson\(remoteJson, store: store\)\s*\}\s*let json = LibrarySyncService\.buildExportJson\(store: store\)\s*_ = try await quark\.uploadSyncSnapshot\(json\)' -and
    $syncPush -cmatch '\} catch \{[^}]*return false\s*\}' -and
    [regex]::Matches($syncPush, 'uploadSyncSnapshot\(').Count -eq 1) 'Apple push skips upload when snapshot download or import throws'

$settingsSource = Read-SwiftSource $macRoot 'SettingsView.swift'
$tmdbTest = Get-SwiftBlock $settingsSource 'private func testTmdb('
Assert-True ($tmdbTest -cmatch 'await app\.metaService\.testTmdbConnection\(' -and
    $settingsSource -cnotmatch '\bapp\.meta\.') 'macOS TMDB connection test uses app.metaService'
Assert-True ((Get-SwiftBlock $settingsSource 'private func invalidateTmdbTest(') -cmatch 'tmdbTestSeq &\+= 1' -and
    $tmdbTest -cmatch '(?s)tmdbTestSeq &\+= 1\s+let seq = tmdbTestSeq.*?await app\.metaService\.testTmdbConnection\(.*?guard seq == tmdbTestSeq, snapshot == tmdbSnapshot else \{ return \}\s+tmdbStatusMsg = msg') 'macOS TMDB ignores stale connection results'

$detailSource = Read-SwiftSource $macRoot 'DetailView.swift'
$externalMenu = Get-SwiftBlock $detailSource 'private var externalPlayerMenu:'
Assert-True ($externalMenu -cmatch 'Menu \{\s*ForEach\(ExternalPlayer\.allCases' -and
    $externalMenu -cmatch 'await openExternal\(player, file: file\)' -and
    $detailSource -cmatch '(?m)^[ \t]*externalPlayerMenu\s*$') 'macOS DetailView exposes the external player menu'
$bottomDock = Get-SwiftBlock (Read-SwiftSource $macRoot 'PlayerView.swift') 'private var floatingBottomDock:'
Assert-True ($bottomDock -cmatch 'togglePlayPauseWithFeedback\(' -and
    $bottomDock -cnotmatch 'externalPlayerMenu|ExternalPlayer|openExternal\(|外部播放器') 'macOS PlayerView keeps external player actions out of playback controls'

# === PART 5: Movable external subtitles and Android TV isolation ===
# Ignore full-line comments and normalize spacing for literal source checks.
function Read-RegressionSource($root, $name) {
    $source = [IO.File]::ReadAllText((Join-Path $root $name), [Text.Encoding]::UTF8)
    return $source -creplace '(?m)^[ \t]*//.*$', ''
}

function Assert-Snippets($source, $snippets, $message) {
    $flat = $source -replace '\s+', ' '
    foreach ($snippet in $snippets) {
        if (!$flat.Contains($snippet)) { throw "ASSERTION FAILED: $message (missing $snippet)" }
    }
    Assert-True $true $message
}

$models = Read-RegressionSource $androidRoot 'data\Models.kt'
foreach ($key in 'subtitleOffsetXFrac', 'subtitleOffsetYFrac') {
    Assert-Snippets $models @("val $key", ('put("' + $key + '"'), ('optDouble("' + $key + '"')) "Android persists and restores $key"
}
$subPlayer = $playerText -creplace '(?m)^[ \t]*//.*$', ''
Assert-True ($subPlayer -cmatch '(?m)^\s*val effectiveTvMode = isTvMode \|\| remoteInputDetected\s*$' -and
    $subPlayer -cmatch '(?m)^\s*val canMoveExternalSub = !effectiveTvMode && !isInPip && !isLocked && externalCues\.isNotEmpty\(\) && activeSubId != "off"\s*$' -and
    $subPlayer -cmatch 'if \(canMoveExternalSub && [^|{}]+\) \{\s*MovableExternalSubtitleContainer\(' -and
    [regex]::Matches($subPlayer, '(?m)^\s*MovableExternalSubtitleContainer\(').Count -eq 1) 'Android excludes TV and remote input from the movable subtitle overlay'
$subMenu = Get-KotlinBlock $subPlayer 'if \(!effectiveTvMode && externalCues\.isNotEmpty\(\)\) \{'
Assert-Snippets $subMenu @('saveSubtitlePosition(0f, 0f)', 'subOffsetYFrac - 0.05f', 'subOffsetYFrac + 0.05f') 'Android hides subtitle position controls on TV'
$movable = Get-KotlinBlock $subPlayer 'private fun BoxScope\.MovableExternalSubtitleContainer\('
Assert-Snippets $movable @('detectDragGestures(', 'onDragEnd = { latestSave(dragOffset.x, dragOffset.y)',
    'detectTapGestures(onDoubleTap = { latestSave(0f, 0f)') 'Android subtitle drag saves both offsets and double tap resets them'

$nativeRoot = Join-Path $repoRoot 'native'
$winMpv = Read-RegressionSource $nativeRoot 'MpvNative.cs'
$overlay = Read-RegressionSource $nativeRoot 'PlayerOverlayWindow.cs'
Assert-True ($winMpv -cmatch 'void SetSubPos\([^}]*"sub-pos"' -and
    $winMpv -cmatch 'void SetSubAlignX\([^}]*"sub-align-x"') 'Windows mpv exposes vertical position and horizontal alignment'
Assert-Snippets $overlay @('bool IsExternalSubtitleActive()', 'bool visible = _root.IsVisible && IsExternalSubtitleActive() &&',
    '_subDragZone.IsEnabled = visible;', '_subDragZone.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;',
    '_subDragZone.MouseMove += OnSubMouseMove;', 'if (_subDoubleClick) ResetSubPosition();') 'Windows gates subtitle dragging and reset on active external subtitles'

$macMpv = Read-SwiftSource $macRoot 'MpvPlayerEngine.swift'
$macPlayer = Read-SwiftSource $macRoot 'PlayerView.swift'
$macDrag = Get-SwiftBlock $macPlayer 'private var subtitleDragArea:'
$macReset = Get-SwiftBlock $macPlayer 'private func resetSubtitlePosition('
Assert-True ((Get-SwiftBlock $macMpv 'public func setSubPos(') -cmatch 'setPropertyDouble\("sub-pos",' -and
    (Get-SwiftBlock $macMpv 'public func setSubAlignX(') -cmatch 'setPropertyString\("sub-align-x",') 'macOS mpv exposes vertical position and horizontal alignment'
Assert-True ($macPlayer -cmatch 'if isExternalSubtitleActive && [^{]+\{\s*subtitleDragArea' -and
    $macDrag -cmatch '(?s)DragGesture\(.*?\.onChanged.*?engine\.setSubPos\(subPos\).*?engine\.setSubAlignX\(subAlignX\).*?\.onEnded.*?saveSubtitlePosition\(\)') 'macOS external subtitle drag updates and saves both axes'
Assert-True ($macDrag -cmatch '\.onTapGesture\(count: 2\) \{\s*resetSubtitlePosition\(\)' -and
    $macReset -cmatch 'subPos = 100\s+subAlignX = "center"' -and $macReset -cmatch 'saveSubtitlePosition\(\)') 'macOS double click restores bottom-center subtitles'

$iosPlayer = Read-SwiftSource $repoRoot 'ios\Sources\App\PlayerViewIOS.swift'
$iosDrag = Get-SwiftBlock $iosPlayer 'private func draggableSubtitle<'
Assert-Snippets $iosPlayer @('var subOffsetXFrac: CGFloat', 'var subOffsetYFrac: CGFloat', 'draggableSubtitle(in: geo.size)',
    '.offset(x: subOffsetXFrac * geo.size.width, y: subOffsetYFrac * geo.size.height)') 'iOS renders subtitle offsets relative to the player size'
Assert-Snippets $iosDrag @('DragGesture(', '.onChanged', 'setSubtitleOffset(', 'value.translation.width / size.width',
    'value.translation.height / size.height', 'saveSubtitleOffset(x: subOffsetXFrac, y: subOffsetYFrac)',
    '.onTapGesture(count: 2) { saveSubtitleOffset(x: 0, y: 0) }') 'iOS subtitle drag saves both offsets and double tap resets them'

# === PART 6: Fast metadata batches on Android, Windows and shared macOS/iOS core ===
$ktMeta = Read-RegressionSource $androidRoot 'data\MetadataService.kt'
$ktBatch = Get-KotlinBlock (Read-RegressionSource $androidRoot 'data\LibraryScanner.kt') 'private suspend fun enrichUnmatched\('
Assert-True ($ktMeta -cmatch 'val skipDetail = fastBatchMode && chosen\.source == "douban"' -and
    $ktMeta -cmatch 'suspend fun ensureCoverDownloaded\(' -and
    $ktBatch -cmatch 'if \(coverOnly\) metadata\.ensureCoverDownloaded\(current\)\s+else metadata\.matchAndApply\(current, fastBatchMode = true\)') 'Android separates cover downloads from fast metadata matching'
$ktResponse = Get-KotlinBlock $ktMeta 'private suspend fun recordDoubanResponse\('
Assert-True ($ktMeta -cmatch 'var doubanInterval = 360L\b' -and $ktMeta -cmatch 'lastDoubanAt \+ doubanInterval - now' -and
    $ktResponse -cmatch '(?s)res\.code == 403 \|\| res\.code == 429.*?doubanInterval = 950L.*?res\.isSuccessful.*?doubanInterval = 360L') 'Android Douban pacing backs off from 360 ms and recovers after success'
Assert-Snippets $ktMeta @('val rexxar = async { searchSource { searchDouban(q) } } val suggest = async { searchSource { searchDoubanSuggest(q) } } val maoyan = if',
    'async { searchSource { searchMaoyan(q) } } } else null val douban = rexxar.await()') 'Android starts eligible Douban, suggestion and Maoyan searches before awaiting results'
Assert-Snippets $ktBatch @('coverSlots = Semaphore(8)', 'searchSlots = if (useTmdb) Semaphore(8) else Semaphore(4)',
    'slots = if (coverOnly) coverSlots else searchSlots', 'slots.withPermit') 'Android limits covers to 8 and searches to 4 or 8 with TMDB'
Assert-Snippets $ktBatch @('fun flush() { store.setLibrary(merged.toList()) pending = 0',
    'pending >= 4 || System.nanoTime() - lastSave >= 800_000_000L)) { flush()',
    'remaining = 800L -', 'onTimeout(remaining', 'if (result == null) { flush()') 'Android flushes metadata after 4 results or 800 ms even while waiting'

$winMeta = Read-RegressionSource $nativeRoot 'MetadataService.cs'
$winScanner = Read-RegressionSource $nativeRoot 'LibraryScanner.cs'
Assert-True ($winMeta -cmatch 'fastBatchMode && HasCompleteDoubanCard\(best\)' -and
    $winMeta -cmatch 'Task<bool> EnsureCoverDownloadedAsync\(' -and
    $winScanner -cmatch 'if \(coverOnly\)\s*ok = await _meta\.EnsureCoverDownloadedAsync\(' -and
    $winScanner -cmatch '_meta\.MatchAndApplyAsync\(item, ct, fastBatchMode: true\)') 'Windows separates cover downloads from fast metadata matching'
Assert-True ($winMeta -cmatch 'private int _interval = 360;' -and $winMeta -cmatch '_lastDoubanAt \+ _interval - now' -and
    $winMeta -cmatch '(?s)code == 403 \|\| code == 429.*?_interval = 950;.*?response\.IsSuccessStatusCode.*?_interval = 360;' -and
    $winMeta -cmatch '_rexxar\.WaitDoubanSlotAsync\(' -and $winMeta -cmatch '_rexxar\.Record\(') 'Windows Douban pacing backs off from 360 ms and recovers after success'
Assert-Snippets $winMeta @('rexxar = QueryAsync("rexxar:" + q, () => SearchDoubanAsync(',
    'suggest = () => QueryAsync("suggest:" + q, () => SearchDoubanSuggestAsync(',
    'maoyan = () => QueryAsync("maoyan:" + q, () => SearchMaoyanAsync(',
    'await Task.WhenAll(rexxar, suggest(), maoyan())') 'Windows searches Douban, suggestions and Maoyan in parallel'
Assert-Snippets $winScanner @('RunPhaseAsync(covers, 8, true,', 'RunPhaseAsync(searches, tmdb ? 8 : 4, false,',
    'new SemaphoreSlim(concurrency)', 'await slots.WaitAsync(') 'Windows limits covers to 8 and searches to 4 or 8 with TMDB'
Assert-Snippets $winScanner @('void SaveAndNotify() { _store.SaveLibrary();',
    'Action flush = delegate { SaveAndNotify(); pending = 0; elapsed.Restart();',
    'remaining = 800 - elapsed.ElapsedMilliseconds; if (pending >= 4 || remaining <= 0) flush();',
    'if (pending == 1) timer.Change((int)remaining,') 'Windows flushes metadata after 4 results or 800 ms with a timer for slow requests'

$appleMeta = Read-SwiftSource $coreRoot 'MetadataService.swift'
$appleScanner = Read-SwiftSource $coreRoot 'LibraryScanner.swift'
$appleBatch = Get-SwiftBlock $appleScanner 'private func enrichBatch('
$pacer = Get-SwiftBlock $appleMeta 'private actor RequestPacer'
Assert-True ($appleMeta -cmatch 'fastBatchMode && Self\.completeDoubanCard\(chosen\)' -and
    $appleMeta -cmatch 'func ensureCoverDownloaded\(' -and
    $appleBatch -cmatch 'if coverOnly \{\s*_ = await meta\.ensureCoverDownloaded\(item: &copy\)' -and
    $appleBatch -cmatch 'meta\.matchAndApply\(item: &copy, fastBatchMode: true\)') 'Apple Core separates cover downloads from fast metadata matching'
Assert-True ($appleMeta -cmatch 'let douban = RequestPacer\(\)' -and $appleMeta -cmatch 'metadataData\(for: req, pacer: douban' -and
    $pacer -cmatch 'interval: Duration = \.milliseconds\(360\)' -and $pacer -cmatch 'cooldown == nil \? normal : \.milliseconds\(950\)' -and
    $pacer -cmatch '(?s)status == 403 \|\| status == 429.*?cooldown = ContinuousClock\.now.*?200\.\.<300.*?cooldown = nil') 'Apple Core Douban pacing backs off from 360 ms and recovers after success'
Assert-Snippets $appleMeta @('async let direct = searchDouban(q) async let suggest = searchDoubanSuggest(q) async let maoyan = searchMaoyan(q)',
    'absorb(await direct) absorb(await suggest) absorb(await maoyan)') 'Apple Core searches Douban, suggestions and Maoyan in parallel'
Assert-Snippets $appleBatch @('coverLimit = 8 ', 'matchLimit = useTmdb ? 8 : 4 ',
    'min(coverLimit, covers.count) { enqueue(coverOnly: true)', 'min(matchLimit, matches.count) { enqueue(coverOnly: false)') 'Apple Core limits covers to 8 and searches to 4 or 8 with TMDB'
Assert-True ((Get-SwiftBlock $appleScanner 'private func commit(') -cmatch 'store\.saveLibrary\(\)' -and
    $appleBatch -cmatch 'pending >= 4 \|\| ContinuousClock\.now >= deadline\) \{\s*guard await self\.commit\(items,' -and
    $appleBatch -cmatch 'pending = 0\s+deadline = ContinuousClock\.now \+ \.milliseconds\(800\)' -and
    $appleBatch -cmatch 'Task\.sleep\(until: wake, clock: \.continuous\)\s+return \.flush') 'Apple Core flushes metadata after 4 results or 800 ms even while waiting'

Write-Host "`nALL_COMMUNITY_RESIDUAL_TESTS_PASSED" -ForegroundColor Green
