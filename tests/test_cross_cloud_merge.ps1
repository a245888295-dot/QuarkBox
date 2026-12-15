$ErrorActionPreference = 'Stop'
$asm = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')))
$parser = $asm.GetType("QuarkBoxNative.MediaParser")
$scanner = $asm.GetType("QuarkBoxNative.LibraryScanner")
$entryType = $asm.GetType("QuarkBoxNative.QuarkFileEntry")
$itemType = $asm.GetType("QuarkBoxNative.MediaItem")
$metaType = $asm.GetType("QuarkBoxNative.MediaMeta")
$entryListType = [System.Collections.Generic.List``1].MakeGenericType($entryType)
$itemListType = [System.Collections.Generic.List``1].MakeGenericType($itemType)
$groupMethod = $parser.GetMethod("GroupMediaWithIntent")
$mergeMethod = $scanner.GetMethod("MergeDuplicateItemsByMeta")

function Make-Entry($provider, $fid, $name, $path, $size = 2GB, $pickCode = "") {
    $e = [Activator]::CreateInstance($entryType)
    $entryType.GetField("Provider").SetValue($e, $provider)
    $entryType.GetField("Fid").SetValue($e, $fid)
    $entryType.GetField("PickCode").SetValue($e, $pickCode)
    $entryType.GetField("Name").SetValue($e, $name)
    $entryType.GetField("Path").SetValue($e, $path)
    $entryType.GetField("Size").SetValue($e, [long]$size)
    return $e
}

function Make-Meta($id, $title, $orig, $year, $source = "douban", $isTv = $false) {
    $m = [Activator]::CreateInstance($metaType)
    $metaType.GetField("DoubanId").SetValue($m, $id)
    $metaType.GetField("Title").SetValue($m, $title)
    $metaType.GetField("OriginalTitle").SetValue($m, $orig)
    if ($year -ne $null) { $metaType.GetField("Year").SetValue($m, [int]$year) }
    $metaType.GetField("Source").SetValue($m, $source)
    $metaType.GetField("IsTv").SetValue($m, [bool]$isTv)
    return $m
}

function Group-And-Merge($entries, $subs = @(), $rootName = "全部文件") {
    $vids = [Activator]::CreateInstance($entryListType)
    $sList = [Activator]::CreateInstance($entryListType)
    foreach ($x in $entries) { $vids.Add($x) }
    foreach ($s in $subs) { $sList.Add($s) }
    $grouped = $groupMethod.Invoke($null, @($vids, $sList, $rootName, $true)).Items
    return $mergeMethod.Invoke($null, @(,$grouped))
}

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERT FAILED: $msg" }
}

# Case 1: Same movie exists on BOTH Quark and 115 (exact same title + year)
$r1 = Group-And-Merge @(
    (Make-Entry "quark" "q_m1" "盗梦空间.2010.2160p.4K.HDR.mkv" "/电影/盗梦空间.2010.2160p.4K.HDR.mkv" 18GB),
    (Make-Entry "115" "n_m1" "盗梦空间.2010.1080p.BluRay.mkv" "/115电影/盗梦空间.2010.1080p.BluRay.mkv" 8GB "pc_115_m1")
)
Assert-True ($r1.Count -eq 1) "Case 1 expected 1 merged movie, got $($r1.Count)"
Assert-True ($r1[0].HasQuark -and $r1[0].Has115 -and $r1[0].HasMultipleProviders) "Case 1 expected HasMultipleProviders"
Assert-True ($r1[0].Files.Count -eq 2) "Case 1 expected 2 preserved versions, got $($r1[0].Files.Count)"
Assert-True ($r1[0].ProviderBadgeLabel -eq "夸克 · 115") "Case 1 expected badge '夸克 · 115', got '$($r1[0].ProviderBadgeLabel)'"
Write-Host "[PASS] Case 1: Exact same movie on Quark + 115 => 1 unified card, 2 versions ($($r1[0].ProviderBadgeLabel))"

# Case 2: Same movie where Quark carries release year and 115 omits year (PRE-METADATA merge!)
$r2 = Group-And-Merge @(
    (Make-Entry "quark" "q_m2" "星际穿越.2014.4K.mkv" "/电影/星际穿越 (2014)/星际穿越.2014.4K.mkv" 22GB),
    (Make-Entry "115" "n_m2" "星际穿越.1080p.mkv" "/电影/星际穿越/星际穿越.1080p.mkv" 9GB "pc_115_m2")
)
Assert-True ($r2.Count -eq 1) "Case 2 expected 1 merged movie (year vs no-year), got $($r2.Count)"
Assert-True ($r2[0].HasMultipleProviders -and $r2[0].Files.Count -eq 2 -and $r2[0].Year -eq 2014) "Case 2 expected dual-cloud & year=2014"
Write-Host "[PASS] Case 2: Movie with year on Quark + no year on 115 => merged pre-meta, year=$($r2[0].Year), files=$($r2[0].Files.Count)"

# Case 3: Bilingual / English on 115 + Chinese on Quark via Douban vs Maoyan cross-engine meta!
$raw3 = [Activator]::CreateInstance($entryListType)
$raw3.Add((Make-Entry "quark" "q_m3" "盗梦空间.2010.mkv" "/电影/盗梦空间.2010.mkv" 12GB))
$raw3.Add((Make-Entry "115" "n_m3" "Inception.2010.4K.mkv" "/115/Inception.2010.4K.mkv" 25GB "pc_inc"))
$emptySubs = [Activator]::CreateInstance($entryListType)
$g3 = $groupMethod.Invoke($null, @($raw3, $emptySubs, "全部文件", $true)).Items
Assert-True ($g3.Count -eq 2) "Case 3 setup expected 2 pre-meta items (Chinese vs English)"
# Simulate Quark matched Douban (id=3541415), 115 matched Maoyan (id=my_416, same canonical title!)
$g3[0].Meta = Make-Meta "3541415" "盗梦空间" "Inception" 2010 "douban" $false
$g3[1].Meta = Make-Meta "my_416" "盗梦空间" "Inception" 2010 "maoyan" $false
$r3 = $mergeMethod.Invoke($null, @(,$g3))
Assert-True ($r3.Count -eq 1) "Case 3 expected 1 merged movie across Douban+Maoyan, got $($r3.Count)"
Assert-True ($r3[0].HasMultipleProviders -and $r3[0].Files.Count -eq 2) "Case 3 expected both clouds preserved"
Write-Host "[PASS] Case 3: Chinese (Douban) on Quark + English (Maoyan) on 115 => merged into 1 movie, 2 sources"

# Case 4: Same TV series (S01E01..E03) exists on BOTH Quark and 115
$r4 = Group-And-Merge @(
    (Make-Entry "quark" "q_e1" "狂飙.S01E01.1080p.mkv" "/剧集/狂飙/狂飙.S01E01.1080p.mkv" 1.2GB),
    (Make-Entry "quark" "q_e2" "狂飙.S01E02.1080p.mkv" "/剧集/狂飙/狂飙.S01E02.1080p.mkv" 1.2GB),
    (Make-Entry "quark" "q_e3" "狂飙.S01E03.1080p.mkv" "/剧集/狂飙/狂飙.S01E03.1080p.mkv" 1.2GB),
    (Make-Entry "115" "n_e1" "狂飙.S01E01.2160p.4K.mkv" "/115剧集/狂飙/狂飙.S01E01.2160p.4K.mkv" 3.5GB "pc_kb1"),
    (Make-Entry "115" "n_e2" "狂飙.S01E02.2160p.4K.mkv" "/115剧集/狂飙/狂飙.S01E02.2160p.4K.mkv" 3.5GB "pc_kb2"),
    (Make-Entry "115" "n_e3" "狂飙.S01E03.2160p.4K.mkv" "/115剧集/狂飙/狂飙.S01E03.2160p.4K.mkv" 3.5GB "pc_kb3")
)
Assert-True ($r4.Count -eq 1) "Case 4 expected 1 merged TV show, got $($r4.Count)"
Assert-True ($r4[0].HasMultipleProviders) "Case 4 expected dual cloud"
Assert-True ($r4[0].Files.Count -eq 6) "Case 4 expected 6 total files (3 Quark + 3 115), got $($r4[0].Files.Count)"
Assert-True ($r4[0].EpisodeTotal -eq 3) "Case 4 expected EpisodeTotal=3 (NOT 6!), got $($r4[0].EpisodeTotal)"
$autoDisp = $r4[0].GetDisplayFiles("all")
$qDisp = $r4[0].GetDisplayFiles("quark")
$nDisp = $r4[0].GetDisplayFiles("115")
Assert-True ($autoDisp.Count -eq 3) "Case 4 auto display expected 3 distinct episodes, got $($autoDisp.Count)"
Assert-True ($qDisp.Count -eq 3 -and $nDisp.Count -eq 3) "Case 4 filtered counts expected 3 & 3"
Assert-True ($autoDisp[0].Provider -eq "115") "Case 4 auto-best expected 4K 115 copy to win over 1080p Quark!"
Write-Host "[PASS] Case 4: Same TV S01E01-E03 on Quark(1080p) + 115(4K) => 1 card, EpisodeTotal=3, auto picks 4K 115, filters 3/3"

# Case 5: Complementary TV episodes (Quark has Ep 1-2, 115 has Ep 3-4) stitched into 1 complete show
$r5 = Group-And-Merge @(
    (Make-Entry "quark" "q_c1" "三体.S01E01.mkv" "/三体/三体.S01E01.mkv" 1.5GB),
    (Make-Entry "quark" "q_c2" "三体.S01E02.mkv" "/三体/三体.S01E02.mkv" 1.5GB),
    (Make-Entry "115" "n_c3" "三体.S01E03.mkv" "/三体/三体.S01E03.mkv" 1.6GB "pc_st3"),
    (Make-Entry "115" "n_c4" "三体.S01E04.mkv" "/三体/三体.S01E04.mkv" 1.6GB "pc_st4")
)
Assert-True ($r5.Count -eq 1) "Case 5 expected 1 stitched TV show, got $($r5.Count)"
Assert-True ($r5[0].EpisodeTotal -eq 4 -and $r5[0].GetDisplayFiles("all").Count -eq 4) "Case 5 expected 4 stitched episodes"
Write-Host "[PASS] Case 5: Complementary TV eps (Quark 1-2 + 115 3-4) => stitched into 1 series, 4 seamless episodes"

# Case 6: Subtitles from BOTH clouds preserved and deduplicated properly
$r6 = Group-And-Merge @(
    (Make-Entry "quark" "q_s1" "沙丘2.2024.4K.mkv" "/沙丘2/沙丘2.2024.4K.mkv" 20GB),
    (Make-Entry "115" "n_s1" "沙丘2.2024.1080p.mkv" "/沙丘2/沙丘2.2024.1080p.mkv" 8GB "pc_d2")
) @(
    (Make-Entry "quark" "q_sub1" "沙丘2.2024.chs.ass" "/沙丘2/沙丘2.2024.chs.ass" 120KB),
    (Make-Entry "115" "n_sub1" "沙丘2.2024.cht.srt" "/沙丘2/沙丘2.2024.cht.srt" 95KB "pc_sub1")
)
Assert-True ($r6.Count -eq 1 -and $r6[0].Subtitles.Count -eq 2) "Case 6 expected both clouds' subtitles preserved (got $($r6[0].Subtitles.Count))"
Write-Host "[PASS] Case 6: Cloud subtitles from Quark + 115 both preserved on merged item (2 tracks)"

# Case 7: Same provider duplicate TV editions still collapse to 1 best copy per episode, while cross-cloud keeps 1 best per cloud
$r7 = Group-And-Merge @(
    (Make-Entry "quark" "q_dup1" "权力的游戏.S01E01.720p.mkv" "/权游/权力的游戏.S01E01.720p.mkv" 700MB),
    (Make-Entry "quark" "q_dup2" "权力的游戏.S01E01.2160p.4K.mkv" "/权游/权力的游戏.S01E01.2160p.4K.mkv" 4GB),
    (Make-Entry "115" "n_dup1" "权力的游戏.S01E01.1080p.mkv" "/权游/权力的游戏.S01E01.1080p.mkv" 2GB "pc_got")
)
Assert-True ($r7.Count -eq 1) "Case 7 expected 1 TV item"
Assert-True ($r7[0].Files.Count -eq 2) "Case 7 expected 2 files (best Quark 4K + best 115 1080p), got $($r7[0].Files.Count)"
Assert-True ($r7[0].EpisodeTotal -eq 1) "Case 7 expected EpisodeTotal=1"
Assert-True ($r7[0].GetDisplayFiles("all")[0].Fid -eq "q_dup2") "Case 7 expected auto-best to select Quark 4K copy"
Write-Host "[PASS] Case 7: Per-cloud edition dedup (Quark 720p+4K -> keeps 4K; 115 1080p preserved; auto picks 4K)"

# Case 8: Anti-regression - Remake movies with different Douban IDs & year gap >= 3 must NOT falsely merge!
$g8 = [Activator]::CreateInstance($itemListType)
$remake1 = [Activator]::CreateInstance($itemType)
$remake1.Id = "r1"; $remake1.Kind = "movie"; $remake1.Title = "全城热恋"; $remake1.RawTitle = "全城热恋"; $remake1.Year = 2003
$remake1.Meta = Make-Meta "1111111" "全城热恋" "" 2003 "douban" $false
$remake2 = [Activator]::CreateInstance($itemType)
$remake2.Id = "r2"; $remake2.Kind = "movie"; $remake2.Title = "全城热恋"; $remake2.RawTitle = "全城热恋"; $remake2.Year = 2010
$remake2.Meta = Make-Meta "2222222" "全城热恋" "" 2010 "douban" $false
$g8.Add($remake1); $g8.Add($remake2)
$r8 = $mergeMethod.Invoke($null, @(,$g8))
Assert-True ($r8.Count -eq 2) "Case 8 expected 2 separate remakes (2003 vs 2010), got $($r8.Count)"
Write-Host "[PASS] Case 8: Anti-regression - Same-name remakes (2003 vs 2010, distinct Douban IDs) stay 2 separate movies"

Write-Host "ALL_8_CROSS_CLOUD_MERGE_TESTS_PASSED"
