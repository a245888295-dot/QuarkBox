$ErrorActionPreference = 'Stop'
[void][System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')))

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERTION FAILED: $msg" }
    Write-Host "[PASS] $msg"
}

# Helper to construct a MediaItem
function New-Movie($id, $title, $year, $path) {
    $m = New-Object QuarkBoxNative.MediaItem
    $m.Id = $id
    $m.Kind = 'movie'
    $m.Title = $title
    if ($year -gt 0) { $m.Year = $year }
    $m.SourcePath = $path
    $f = New-Object QuarkBoxNative.MediaFile
    $f.Fid = "fid_$id"
    $f.Name = "$title.mkv"
    $f.Path = "$path/$title.mkv"
    $m.Files.Add($f)
    return $m
}

# === PART 1: Movie Series Collections ===
$movies = New-Object 'System.Collections.Generic.List[QuarkBoxNative.MediaItem]'
# Series 1: 生化危机 1-3 (colon + number)
$movies.Add((New-Movie 're1' '生化危机' 2002 '/电影'))
$movies.Add((New-Movie 're2' '生化危机2：启示录' 2004 '/电影'))
$movies.Add((New-Movie 're3' '生化危机3：灭绝' 2007 '/电影'))
# Series 2: 哈利·波特 (CJK joiner "与")
$movies.Add((New-Movie 'hp1' '哈利·波特与魔法石' 2001 '/电影'))
$movies.Add((New-Movie 'hp2' '哈利·波特与密室' 2002 '/电影'))
$movies.Add((New-Movie 'hp3' '哈利·波特与阿兹卡班的囚徒' 2004 '/电影'))
# Series 3: 银翼杀手 + 银翼杀手2049 (year sequel)
$movies.Add((New-Movie 'br1' '银翼杀手' 1982 '/电影'))
$movies.Add((New-Movie 'br2' '银翼杀手2049' 2017 '/电影'))
# Series 4: 流浪地球 + 流浪地球2 (digit suffix)
$movies.Add((New-Movie 'we1' '流浪地球' 2019 '/电影'))
$movies.Add((New-Movie 'we2' '流浪地球2' 2023 '/电影'))
# Series 5: Folder-based franchise (different titles inside explicit "漫威电影宇宙" folder)
$movies.Add((New-Movie 'mcu1' '钢铁侠' 2008 '/电影/漫威电影宇宙'))
$movies.Add((New-Movie 'mcu2' '美国队长' 2011 '/电影/漫威电影宇宙'))
$movies.Add((New-Movie 'mcu3' '复仇者联盟' 2012 '/电影/漫威电影宇宙'))
# Anti-false-positive standalone movies (MUST NOT merge!)
$movies.Add((New-Movie 's1' '我的少女时代' 2015 '/电影'))
$movies.Add((New-Movie 's2' '我的父亲母亲' 1999 '/电影'))
$movies.Add((New-Movie 's3' '2012' 2009 '/电影'))
$movies.Add((New-Movie 's4' '1917' 2019 '/电影'))
$movies.Add((New-Movie 's5' '盗梦空间' 2010 '/电影'))

$entries = [QuarkBoxNative.MediaParser]::BuildLibraryDisplayEntries($movies, $true, 'recent')
$cols = @($entries | Where-Object { $_.IsCollection } | ForEach-Object { $_.Collection })
$singles = @($entries | Where-Object { -not $_.IsCollection } | ForEach-Object { $_.Item })

Assert-True ($cols.Count -eq 5) "Grouped into exactly 5 collections (got $($cols.Count): $(($cols | ForEach-Object { $_.Title + '(' + $_.Items.Count + ')' }) -join ', '))"
Assert-True ($singles.Count -eq 5) "Kept all 5 unrelated standalone movies separate (got $($singles.Count): $(($singles | ForEach-Object { $_.Title }) -join ', '))"

$reCol = $cols | Where-Object { $_.Title -like '*生化危机*' } | Select-Object -First 1
Assert-True ($reCol -ne $null -and $reCol.Items.Count -eq 3 -and $reCol.Items[0].Year -eq 2002 -and $reCol.Items[2].Year -eq 2007) "生化危机系列 grouped 3 movies in chronological order (2002->2004->2007)"

$hpCol = $cols | Where-Object { $_.Title -like '*哈利·波特*' } | Select-Object -First 1
Assert-True ($hpCol -ne $null -and $hpCol.Items.Count -eq 3) "哈利·波特系列 grouped 3 movies via CJK joiner"

$brCol = $cols | Where-Object { $_.Title -like '*银翼杀手*' } | Select-Object -First 1
Assert-True ($brCol -ne $null -and $brCol.Items.Count -eq 2) "银翼杀手 + 银翼杀手2049 grouped together"

$weCol = $cols | Where-Object { $_.Title -like '*流浪地球*' } | Select-Object -First 1
Assert-True ($weCol -ne $null -and $weCol.Items.Count -eq 2) "流浪地球 + 流浪地球2 grouped together"

$mcuCol = $cols | Where-Object { $_.Title -like '*漫威电影宇宙*' } | Select-Object -First 1
Assert-True ($mcuCol -ne $null -and $mcuCol.Items.Count -eq 3) "漫威电影宇宙 folder grouped 3 distinct franchise titles"

# === PART 2: Multi-Season TV Subtitles (Full Retention + Exact Season+Episode Matching) ===
$tvVideos = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'
$tvSubs = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'

for ($s = 1; $s -le 3; $s++) {
    for ($e = 1; $e -le 10; $e++) {
        $se = ('S{0:D2}E{1:D2}' -f $s, $e)
        $vf = New-Object QuarkBoxNative.QuarkFileEntry
        $vf.Fid = "v_$se"
        $vf.Name = "Downton.Abbey.$se.1080p.mkv"
        $vf.Path = "/剧集/唐顿庄园/Season $s/Downton.Abbey.$se.1080p.mkv"
        $vf.Size = 2147483648
        $tvVideos.Add($vf)

        # Skip S03E09 subtitle to test missing-episode safety!
        if (-not ($s -eq 3 -and $e -eq 9)) {
            $sf = New-Object QuarkBoxNative.QuarkFileEntry
            $sf.Fid = "sub_$se"
            # Test bare episode filename in Season 3 folder for E04!
            if ($s -eq 3 -and $e -eq 4) {
                $sf.Name = "04.chs.ass"
                $sf.Path = "/剧集/唐顿庄园/Season 3/subs/04.chs.ass"
            } else {
                $sf.Name = "Downton.Abbey.$se.chs&eng.ass"
                $sf.Path = "/剧集/唐顿庄园/Season $s/Downton.Abbey.$se.chs&eng.ass"
            }
            $tvSubs.Add($sf)
        }
    }
}

$grouped = [QuarkBoxNative.MediaParser]::GroupMedia($tvVideos, $tvSubs, '剧集')
Assert-True ($grouped.Count -eq 1) "30 episodes across 3 seasons grouped into 1 TV show"
$show = $grouped[0]
Assert-True ($show.Subtitles.Count -eq 29) "ALL 29 cloud subtitles retained (no 10-track truncation! got $($show.Subtitles.Count))"

# Play S03E03 -> MUST pick S03E03, NEVER S01E03!
$fS03E03 = $show.Files | Where-Object { $_.Season -eq 3 -and $_.Episode -eq 3 } | Select-Object -First 1
$picked33 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $fS03E03, $true)
Assert-True ($picked33 -ne $null -and $picked33.Fid -eq 'sub_S03E03') "S03E03 picked exact sub_S03E03 (got $($picked33.Name))"

# Play S03E04 -> bare 04.chs.ass inside /Season 3/subs/ MUST match S03E04!
$fS03E04 = $show.Files | Where-Object { $_.Season -eq 3 -and $_.Episode -eq 4 } | Select-Object -First 1
$picked34 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $fS03E04, $true)
Assert-True ($picked34 -ne $null -and $picked34.Fid -eq 'sub_S03E04') "S03E04 matched bare subfolder subtitle /Season 3/subs/04.chs.ass (got $($picked34.Name))"

# Play S03E09 (no subtitle exists) -> MUST return null instead of loading S01E09 or S01E01!
$fS03E09 = $show.Files | Where-Object { $_.Season -eq 3 -and $_.Episode -eq 9 } | Select-Object -First 1
$picked39 = [QuarkBoxNative.MediaParser]::PickBestSubtitleForFile($show.Subtitles, $fS03E09, $true)
Assert-True ($picked39 -eq $null) "S03E09 with missing subtitle safely returns null instead of wrong-season subtitle"

# SortSubtitlesForFile floats S03E03 to index 0 while preserving all 29 selectable tracks
$sorted33 = [QuarkBoxNative.MediaParser]::SortSubtitlesForFile($show.Subtitles, $fS03E03, $true)
Assert-True ($sorted33.Count -eq 29 -and $sorted33[0].Fid -eq 'sub_S03E03') "SortSubtitlesForFile puts S03E03 first while keeping all 29 tracks selectable"

Write-Host "ALL_13_COLLECTION_AND_SUBTITLE_TESTS_PASSED"
