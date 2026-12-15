$ErrorActionPreference = 'Stop'
[void][System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')))

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERTION FAILED: $msg" }
    Write-Host "[PASS] $msg"
}

# === 1. Documentary Chinese-numeral Episodes & Folder Clustering ===
$docVideos = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'
foreach ($name in @('航拍中国.第一集.新疆.mp4', '航拍中国.第二集.海南.mp4', '航拍中国.第03集.黑龙江.mp4')) {
    $e = New-Object QuarkBoxNative.QuarkFileEntry
    $e.Fid = "doc_" + $name
    $e.Name = $name
    $e.Path = "/纪录片/航拍中国/$name"
    $e.Size = 900MB
    $e.Provider = 'quark'
    $docVideos.Add($e)
}
$docSubs = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'
$docRes = [QuarkBoxNative.MediaParser]::GroupMediaWithIntent($docVideos, $docSubs, '纪录片', $true)
Assert-True ($docRes.Items.Count -eq 1) "Documentary Chinese-numeral 3 episodes clustered into 1 series item (got $($docRes.Items.Count))"
Assert-True ($docRes.Items[0].Kind -eq 'tv') "Documentary multi-episode item marked Kind='tv' (got $($docRes.Items[0].Kind))"
Assert-True ($docRes.Items[0].Category -eq 'documentary') "Documentary multi-episode item marked Category='documentary' (got $($docRes.Items[0].Category))"
Assert-True ($docRes.Items[0].Files.Count -eq 3 -and $docRes.Items[0].Files[0].Episode -eq 1 -and $docRes.Items[0].Files[2].Episode -eq 3) "Parsed Chinese numeral episodes 1..3"

# Multi-episode documentary folder with non-E01 names ("Part 1", "02", "03")
$docFolderVids = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'
foreach ($fn in @('01 蓝色星球 浅海.mkv', '02 蓝色星球 深海.mkv', '03 蓝色星球 珊瑚礁.mkv')) {
    $e = New-Object QuarkBoxNative.QuarkFileEntry
    $e.Fid = "bp_" + $fn
    $e.Name = $fn
    $e.Path = "/纪录片/蓝色星球 第二季/$fn"
    $e.Size = 1500MB
    $e.Provider = 'quark'
    $docFolderVids.Add($e)
}
$bpRes = [QuarkBoxNative.MediaParser]::GroupMediaWithIntent($docFolderVids, $docSubs, '纪录片', $true)
Assert-True ($bpRes.Items.Count -eq 1 -and $bpRes.Items[0].Kind -eq 'tv' -and $bpRes.Items[0].Files.Count -eq 3) "Numbered documentary folder files stay grouped as 1 TV/documentary item"

# === 2. CCTV Channel Prefix Stripping & Short-ASCII-in-CJK Similarity Guard ===
$cctvList = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'
$ce = New-Object QuarkBoxNative.QuarkFileEntry
$ce.Fid = 'cctv_1'; $ce.Name = '[CCTV9] 航拍中国.S01E01.2017.1080p.mp4'; $ce.Path = '/纪录片/航拍中国/[CCTV9] 航拍中国.S01E01.2017.1080p.mp4'; $ce.Size = 800MB; $ce.Provider = 'quark'
$cctvList.Add($ce)
$cctvGrouped = [QuarkBoxNative.MediaParser]::GroupMediaWithIntent($cctvList, $docSubs, '纪录片', $true)
Assert-True ($cctvGrouped.Items.Count -eq 1 -and $cctvGrouped.Items[0].Title -eq '航拍中国') "Channel prefix stripped cleanly ('[CCTV9] 航拍中国' -> '$($cctvGrouped.Items[0].Title)')"

$simCctv = [QuarkBoxNative.MetadataService]::TitleSimilarity('CCTV', '', 'CCTV杀人案件', '')
Assert-True ($simCctv -eq 0.0) "Short-ASCII-in-CJK guard blocks 'CCTV' vs 'CCTV杀人案件' (sim=$simCctv)"

# === 3. Blu-ray .iso Disc Support & OS ISO Blacklist ===
Assert-True ([QuarkBoxNative.MediaParser]::IsVideoOrDisc('阿凡达.2009.4K.Remux.iso')) "BD movie .iso accepted by IsVideoOrDisc"
Assert-True ([QuarkBoxNative.MediaParser]::IsBlurayIso('阿凡达.2009.4K.Remux.iso')) "BD movie .iso flagged by IsBlurayIso"
Assert-True (-not [QuarkBoxNative.MediaParser]::IsVideoOrDisc('Windows11_24H2_x64.iso')) "Windows OS .iso rejected"
Assert-True (-not [QuarkBoxNative.MediaParser]::IsVideoOrDisc('Ubuntu-24.04-desktop-amd64.iso')) "Ubuntu OS .iso rejected"
$isoQuality = [QuarkBoxNative.MediaParser]::ParseQuality('阿凡达.2009.BluRay.iso', '/电影/阿凡达.2009.BluRay.iso')
Assert-True ($isoQuality.Source -eq 'BD-ISO') "BD .iso quality source set to BD-ISO (got $($isoQuality.Source))"

# === 4. Live Douban subject_suggest + Parsing ===
$tempDir1 = Join-Path $env:TEMP ("qb_test1_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$tempDir2 = Join-Path $env:TEMP ("qb_test2_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
function New-IsolatedStore($dir) {
    [void][System.IO.Directory]::CreateDirectory($dir)
    [void][System.IO.Directory]::CreateDirectory((Join-Path $dir 'covers'))
    $st = New-Object QuarkBoxNative.AppStore
    $t = $st.GetType()
    $t.GetProperty('DataDir').SetValue($st, $dir)
    $t.GetProperty('CoverDir').SetValue($st, (Join-Path $dir 'covers'))
    $st.Library.Clear()
    $st.Progress.Clear()
    $st.Config.Cookies = ''
    $st.Config.Cookies115 = ''
    $st.Config.TmdbApiKey = ''
    $st.Config.ScanRoots.Clear()
    return $st
}

try {
    $store = New-IsolatedStore $tempDir1
    $metaSvc = New-Object QuarkBoxNative.MetadataService($store)

    $wc = New-Object System.Net.WebClient
    $wc.Encoding = [System.Text.Encoding]::UTF8
    $wc.Headers.Add('User-Agent', 'Mozilla/5.0')
    $wc.Headers.Add('Referer', 'https://movie.douban.com/')
    $suggestJson = $wc.DownloadString('https://movie.douban.com/j/subject_suggest?q=Inception')
    $suggestItems = $metaSvc.ParseDoubanSuggestJson($suggestJson)
    Assert-True ($suggestItems.Count -ge 1 -and ($suggestItems | Where-Object { $_.OriginalTitle -match 'Inception' }).Count -ge 1) "Live Douban subject_suggest returned Inception with originalTitle ($($suggestItems[0].Title) / $($suggestItems[0].OriginalTitle))"

    # === 5. Placeholder Poster URL & Image Magic-Byte Validation ===
    Assert-True ([QuarkBoxNative.MetadataService]::IsPlaceholderPosterUrl('https://img1.doubanio.com/f/movie/b6dc761f5e4cf04032faa969826986efbecd54bb/pics/movie/movie_default_large.png')) "Rejects Douban movie_default_large placeholder"
    Assert-True ([QuarkBoxNative.MetadataService]::IsValidImageHeader([byte[]]@(0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10))) "Accepts JPEG magic header"
    Assert-True ([QuarkBoxNative.MetadataService]::IsValidImageHeader([byte[]]@(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A))) "Accepts PNG magic header"
    Assert-True ([QuarkBoxNative.MetadataService]::IsValidImageHeader([byte[]]@(0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50))) "Accepts WebP magic header"
    Assert-True (-not [QuarkBoxNative.MetadataService]::IsValidImageHeader([System.Text.Encoding]::UTF8.GetBytes('<html>403 Forbidden</html>'))) "Rejects HTML error payload bytes"

    # === 6. TMDB CN Auth Requests + belongs_to_collection Grouping ===
    $v3Req = [QuarkBoxNative.MetadataService]::BuildTmdbRequest('https://api.tmdb.org/3/search/multi?language=zh-CN&query=test', 'v3_short_key_12345')
    Assert-True ($v3Req.RequestUri.AbsoluteUri -match 'api_key=v3_short_key_12345') "TMDB v3 key appended as ?api_key query param"
    $v4Req = [QuarkBoxNative.MetadataService]::BuildTmdbRequest('https://api.tmdb.org/3/configuration', 'eyJhbGciOiJIUzI1NiJ9.eyJhdWQiOiIxMjM0NTY3ODkwMTIzNDU2Nzg5MCJ9.abcdef')
    Assert-True ($v4Req.Headers.Authorization.Scheme -eq 'Bearer') "TMDB v4 JWT sets Authorization: Bearer header"

    [void][System.Reflection.Assembly]::LoadWithPartialName('System.Web.Extensions')
    $js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $tmdbDetailType = [System.Collections.Generic.Dictionary[string, object]]
    $fakeDetail = $js.Deserialize('{"genres":[{"name":"奇幻"},{"name":"冒险"}],"belongs_to_collection":{"id":119,"name":"指环王（系列）"},"credits":{"crew":[{"job":"Director","name":"彼得·杰克逊"}],"cast":[{"name":"伊莱贾·伍德"}]}}', $tmdbDetailType)
    $fakeRes = New-Object QuarkBoxNative.MetaSearchResult
    $fakeRes.Title = '指环王1：护戒使者'
    [QuarkBoxNative.MetadataService]::ApplyTmdbDetailDict($fakeRes, $fakeDetail, 'https://image.tmdb.org/t/p/w500')
    Assert-True ($fakeRes.CollectionName -eq '指环王（系列）' -and $fakeRes.Directors[0] -eq '彼得·杰克逊' -and $fakeRes.Actors[0] -eq '伊莱贾·伍德') "ApplyTmdbDetailDict parses belongs_to_collection, directors, and actors ($($fakeRes.CollectionName))"

    $colMovies = New-Object 'System.Collections.Generic.List[QuarkBoxNative.MediaItem]'
    foreach ($pair in @(@('m1', '魔戒现身', 2001), @('m2', '双塔奇兵', 2002), @('m3', '王者无敌', 2003))) {
        $m = New-Object QuarkBoxNative.MediaItem
        $m.Id = $pair[0]; $m.Kind = 'movie'; $m.Title = $pair[1]; $m.Year = $pair[2]
        $m.Meta = New-Object QuarkBoxNative.MediaMeta
        $m.Meta.CollectionName = '指环王（系列）'
        $colMovies.Add($m)
    }
    $colDisp = [QuarkBoxNative.MediaParser]::BuildLibraryDisplayEntries($colMovies, $true, 'year')
    Assert-True ($colDisp.Count -eq 1 -and $colDisp[0].IsCollection -and $colDisp[0].Collection.Items.Count -eq 3) "TMDB collectionName groups differently-titled trilogy into 1 collection"

    # === 7. RemoveMediaItem & 8. Incremental ScanRoots Append ===
    $store.Config.Cookies = '__puus=SECRET_COOKIE_SHOULD_NOT_EXPORT'
    $store.Config.Cookies115 = 'UID=SECRET_115_UID;CID=SECRET_115_CID'
    $store.Config.TmdbApiKey = 'SECRET_TMDB_KEY_DO_NOT_EXPORT'
    $r1 = New-Object QuarkBoxNative.ScanRoot; $r1.Provider = 'quark'; $r1.Fid = 'fid1'; $r1.Name = '电影'
    $r2 = New-Object QuarkBoxNative.ScanRoot; $r2.Provider = 'quark'; $r2.Fid = 'fid2'; $r2.Name = '纪录片'
    $lr1 = New-Object 'System.Collections.Generic.List[QuarkBoxNative.ScanRoot]'; $lr1.Add($r1)
    $lr2 = New-Object 'System.Collections.Generic.List[QuarkBoxNative.ScanRoot]'; $lr2.Add($r2); $lr2.Add($r1)
    [QuarkBoxNative.LibraryScanner]::MergeScanRootsIntoConfig($store, $lr1)
    [QuarkBoxNative.LibraryScanner]::MergeScanRootsIntoConfig($store, $lr2)
    Assert-True ($store.Config.ScanRoots.Count -eq 2) "Incremental ScanRoots append preserves r1 and adds r2 without duplicates (count=$($store.Config.ScanRoots.Count))"

    $itemKeep = New-Object QuarkBoxNative.MediaItem
    $itemKeep.Id = 'keep_1'; $itemKeep.Key = 'movie:keep:2020'; $itemKeep.Title = '星际穿越'; $itemKeep.ManualLocked = $true; $itemKeep.UpdatedAt = 2000
    $fKeep = New-Object QuarkBoxNative.MediaFile; $fKeep.Fid = 'fk1'; $fKeep.Name = '星际穿越.mkv'; $itemKeep.Files.Add($fKeep)
    $itemDel = New-Object QuarkBoxNative.MediaItem
    $itemDel.Id = 'del_1'; $itemDel.Key = 'movie:del:2021'; $itemDel.Title = '待删除影片'; $itemDel.UpdatedAt = 1000
    $store.Library.Add($itemKeep)
    $store.Library.Add($itemDel)
    $store.SaveProgress('keep_1', 'fk1', 120.5, 5000.0)
    $store.SaveProgress('del_1', 'fd1', 50.0, 1000.0)

    $removedOk = $store.RemoveMediaItem('del_1')
    Assert-True ($removedOk -and $store.Library.Count -eq 1 -and -not $store.Progress.ContainsKey('del_1')) "RemoveMediaItem deletes target item & its progress cleanly"

    # === 9. ExternalPlayerService Arguments ===
    $potArgs = [QuarkBoxNative.ExternalPlayerService]::BuildArguments('C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe', 'http://127.0.0.1:9999/s/abc.mkv', '星际穿越', 'C:\subs\test.ass')
    Assert-True ($potArgs -match '/title="星际穿越"' -and $potArgs -match '/sub="C:\\subs\\test\.ass"') "PotPlayer CLI args include /title and /sub ($potArgs)"
    $vlcArgs = [QuarkBoxNative.ExternalPlayerService]::BuildArguments('vlc.exe', 'http://127.0.0.1:9999/s/abc.mkv', '星际穿越', 'C:\subs\test.srt')
    Assert-True ($vlcArgs -match '--meta-title=' -and $vlcArgs -match '--sub-file=') "VLC CLI args include --meta-title and --sub-file"

    # === 10. LibrarySyncService Zero-Cookie Export & Smart Merge Import ===
    $exportJson = [QuarkBoxNative.LibrarySyncService]::BuildExportJson($store)
    Assert-True ($exportJson.Contains('quarkbox-sync-v1')) "Sync export carries quarkbox-sync-v1 schema"
    Assert-True (-not $exportJson.Contains('SECRET_COOKIE_SHOULD_NOT_EXPORT') -and -not $exportJson.Contains('SECRET_115_UID') -and -not $exportJson.Contains('SECRET_TMDB_KEY_DO_NOT_EXPORT')) "Sync export strictly excludes Quark cookies, 115 cookies & TMDB API Key"

    $store2 = New-IsolatedStore $tempDir2
    $impRes = [QuarkBoxNative.LibrarySyncService]::ImportFromJson($store2, $exportJson)
    Assert-True ($impRes.Item1 -eq 1 -and $store2.Library.Count -eq 1 -and $store2.Config.ScanRoots.Count -eq 2 -and $store2.Progress.ContainsKey('keep_1')) "ImportFromJson merged 1 item, 2 scanRoots, and progress cleanly"
    Assert-True ([string]::IsNullOrEmpty($store2.Config.Cookies) -and [string]::IsNullOrEmpty($store2.Config.TmdbApiKey)) "Destination store stays isolated without importing credentials"
}
finally {
    if (Test-Path $tempDir1) { Remove-Item $tempDir1 -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path $tempDir2) { Remove-Item $tempDir2 -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Host "`nALL COMMUNITY BUGFIX VERIFICATIONS PASSED!"
