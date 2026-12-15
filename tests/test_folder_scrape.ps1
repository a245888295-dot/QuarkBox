$ErrorActionPreference = 'Stop'
$asm = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')))
$parser = $asm.GetType("QuarkBoxNative.MediaParser")
$entryType = $asm.GetType("QuarkBoxNative.QuarkFileEntry")
$listType = [System.Collections.Generic.List``1].MakeGenericType($entryType)
$groupMethod = $parser.GetMethod("GroupMediaWithIntent")

function Make-Entry($fid, $name, $path, $size = 500MB) {
    $e = [Activator]::CreateInstance($entryType)
    $entryType.GetField("Fid").SetValue($e, $fid)
    $entryType.GetField("Name").SetValue($e, $name)
    $entryType.GetField("Path").SetValue($e, $path)
    $entryType.GetField("Size").SetValue($e, [long]$size)
    $entryType.GetField("Provider").SetValue($e, "quark")
    return $e
}

function Run-Case($caseName, $entries, $rootName, $expectTitle, $expectKind, $expectCount, $expectEpCount) {
    $vids = [Activator]::CreateInstance($listType)
    $subs = [Activator]::CreateInstance($listType)
    foreach ($x in $entries) { $vids.Add($x) }
    $res = $groupMethod.Invoke($null, @($vids, $subs, $rootName, $true))
    $items = $res.Items
    $ok = ($items.Count -eq $expectCount)
    if ($ok -and $items.Count -gt 0) {
        $first = $items[0]
        if ($expectTitle -ne $null -and $first.Title -ne $expectTitle) { $ok = $false }
        if ($expectKind -ne $null -and $first.Kind -ne $expectKind) { $ok = $false }
        if ($expectEpCount -gt 0 -and $first.Files.Count -ne $expectEpCount) { $ok = $false }
    }
    if ($ok) {
        $t = if ($items.Count -gt 0) { "$($items[0].Title) [$($items[0].Kind), $($items[0].Files.Count) files, year=$($items[0].Year)]" } else { "empty" }
        Write-Host "[PASS] $caseName => $t"
    } else {
        Write-Host "[FAIL] $caseName => count=$($items.Count) (expect $expectCount)"
        foreach ($it in $items) {
            Write-Host "       got: Title='$($it.Title)' Kind='$($it.Kind)' Year=$($it.Year) Files=$($it.Files.Count) Alt='$($it.AltTitle)'"
        }
        throw "Test failed: $caseName"
    }
}

# 1. Classic bare numbered episodes in folder (01.mkv, 02.mkv, 03.mkv)
Run-Case "Bare 01.mkv in folder" @(
    (Make-Entry "f1" "01.mkv" "/剧集/狂飙/01.mkv"),
    (Make-Entry "f2" "02.mkv" "/剧集/狂飙/02.mkv"),
    (Make-Entry "f3" "03.mkv" "/剧集/狂飙/03.mkv")
) "剧集" "狂飙" "tv" 1 3

# 2. Bracketed folder title + 01.mkv (【庆余年】4K高码率/01.mkv)
Run-Case "Bracketed folder 【庆余年】4K高码率" @(
    (Make-Entry "f1" "01.mkv" "/【庆余年】4K高码率/01.mkv"),
    (Make-Entry "f2" "02.mkv" "/【庆余年】4K高码率/02.mkv")
) "全部文件" "庆余年" "tv" 1 2

# 3. Scan root IS the show folder + Season 1 subfolder + 01.mkv
Run-Case "ScanRoot=黑镜 + Season 1/01.mkv (single ep)" @(
    (Make-Entry "f1" "01.mkv" "/黑镜/Season 1/01.mkv")
) "黑镜" "黑镜" "tv" 1 1

# 4. Per-episode subtitles in specific show folder (01 漫长的秋天.mkv)
Run-Case "Episode subtitle filenames in show folder" @(
    (Make-Entry "f1" "01 漫长的秋天.mkv" "/漫长的季节/01 漫长的秋天.mkv"),
    (Make-Entry "f2" "02 响亮的名字.mkv" "/漫长的季节/02 响亮的名字.mkv"),
    (Make-Entry "f3" "03 碎尸案.mkv" "/漫长的季节/03 碎尸案.mkv")
) "全部文件" "漫长的季节" "tv" 1 3

# 5. EP01.mkv inside English folder (must NOT pick EP01 as title!)
Run-Case "English folder + EP01.mkv" @(
    (Make-Entry "f1" "EP01.mkv" "/Black Mirror/EP01.mkv"),
    (Make-Entry "f2" "EP02.mkv" "/Black Mirror/EP02.mkv")
) "全部文件" "Black Mirror" "tv" 1 2

# 6. 01集.mkv inside Chinese folder
Run-Case "01集.mkv in folder" @(
    (Make-Entry "f1" "01集.mkv" "/三体/01集.mkv"),
    (Make-Entry "f2" "02集.mkv" "/三体/02集.mkv")
) "全部文件" "三体" "tv" 1 2

# 7. Duplicate episode editions in same folder (01.mkv + 01_4K.mkv + 02.mkv)
Run-Case "Duplicate episode editions in bare folder" @(
    (Make-Entry "f1" "01.mkv" "/权力的游戏/01.mkv" 600MB),
    (Make-Entry "f2" "01_4K.mkv" "/权力的游戏/01_4K.mkv" 1800MB),
    (Make-Entry "f3" "02.mkv" "/权力的游戏/02.mkv" 900MB)
) "全部文件" "权力的游戏" "tv" 1 2

# 8. Generic movie filename (movie.mkv / 1080P.mkv) inside movie folder
Run-Case "Movie folder + movie.mkv" @(
    (Make-Entry "f1" "movie.mkv" "/电影/盗梦空间 (2010)/movie.mkv" 4GB)
) "电影" "盗梦空间" "movie" 1 1

# 9. English movie folder + video.mkv
Run-Case "English movie folder + video.mkv" @(
    (Make-Entry "f1" "video.mkv" "/Movies/Inception (2010)/video.mkv" 4GB)
) "Movies" "Inception" "movie" 1 1

# 10. Anti-regression: Movie collection folder must NOT collapse into TV show!
Run-Case "Movie collection /豆瓣Top250/01..03 stays 3 movies" @(
    (Make-Entry "f1" "01.肖申克的救赎.mkv" "/豆瓣Top250/01.肖申克的救赎.mkv" 3GB),
    (Make-Entry "f2" "02.霸王别姬.mkv" "/豆瓣Top250/02.霸王别姬.mkv" 3GB),
    (Make-Entry "f3" "03.盗梦空间.mkv" "/豆瓣Top250/03.盗梦空间.mkv" 3GB)
) "全部文件" $null "movie" 3 0

# 11. Year-as-title movie folder (/2012 (2009)/01.mkv)
Run-Case "Year-as-title movie /2012 (2009)/01.mkv" @(
    (Make-Entry "f1" "01.mkv" "/电影/2012 (2009)/01.mkv" 5GB)
) "电影" "2012" "movie" 1 1

# 12. Anti-censorship vertical bar separator folder (/黑丨镜/01.mkv)
Run-Case "Anti-censor separator folder /黑丨镜/01.mkv" @(
    (Make-Entry "f1" "01.mkv" "/黑丨镜/01.mkv"),
    (Make-Entry "f2" "02.mkv" "/黑丨镜/02.mkv")
) "全部文件" "黑镜" "tv" 1 2

Write-Host "ALL_12_FOLDER_SCRAPING_TESTS_PASSED"
