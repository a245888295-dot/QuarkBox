$ErrorActionPreference = 'Stop'
$asm = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')))
$parser = $asm.GetType("QuarkBoxNative.MediaParser")
$scanner = $asm.GetType("QuarkBoxNative.LibraryScanner")
$entryType = $asm.GetType("QuarkBoxNative.QuarkFileEntry")
$itemType = $asm.GetType("QuarkBoxNative.MediaItem")
$subType = $asm.GetType("QuarkBoxNative.SubtitleTrack")
$folderType = $asm.GetType("QuarkBoxNative.CustomFolder")
$folderHelper = $asm.GetType("QuarkBoxNative.CustomFolderHelper")
$storeType = $asm.GetType("QuarkBoxNative.AppStore")
$entryListType = [System.Collections.Generic.List``1].MakeGenericType($entryType)
$itemListType = [System.Collections.Generic.List``1].MakeGenericType($itemType)
$strDictType = [System.Collections.Generic.Dictionary``2].MakeGenericType([string], [string])
$groupMethod = $parser.GetMethod("GroupMediaWithIntent")
$mergeMethod = $scanner.GetMethod("MergeDuplicateItemsByMeta")
$detectMethod = $scanner.GetMethod("DetectCrossCloudConflicts")
$applyMethod = $scanner.GetMethod("ApplyDuplicatePlatformChoices")
$hasOverlapMethod = $scanner.GetMethod("HasOverlappingCrossCloudDuplicate")
$getCoverMethod = $folderHelper.GetMethod("GetCoverItem")
$moveMethod = $folderHelper.GetMethod("MoveItemToFolder")
$removeMethod = $folderHelper.GetMethod("RemoveItemFromFolder")
$deleteFolderMethod = $folderHelper.GetMethod("DeleteFolder")
$removeMediaItemMethod = $storeType.GetMethod("RemoveMediaItem")

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERT FAILED: $msg" }
}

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

function To-ItemList($items) {
    $l = [Activator]::CreateInstance($itemListType)
    foreach ($x in @($items)) { if ($x -ne $null) { $l.Add($x) } }
    return ,$l
}

function Group-And-Merge($entries, $subs = @(), $rootName = "全部文件") {
    $vids = [Activator]::CreateInstance($entryListType)
    $sList = [Activator]::CreateInstance($entryListType)
    foreach ($x in $entries) { $vids.Add($x) }
    foreach ($s in $subs) { $sList.Add($s) }
    $grouped = $groupMethod.Invoke($null, @($vids, $sList, $rootName, $true)).Items
    return $mergeMethod.Invoke($null, @(,$grouped))
}

# 1. Baidu-only classification must NOT count as Quark
$bOnly = @(Group-And-Merge @(
    (Make-Entry "baidu" "99001" "奥本海默.2023.4K.mkv" "/电影/奥本海默.2023.4K.mkv" 24GB "/电影/奥本海默.2023.4K.mkv")
))
Assert-True ($bOnly.Count -eq 1) "Case 1 expected 1 item"
Assert-True (-not $bOnly[0].HasQuark -and -not $bOnly[0].Has115 -and $bOnly[0].HasBaidu) "Case 1 Baidu-only must have HasQuark=false, Has115=false, HasBaidu=true"
Assert-True (-not $bOnly[0].HasMultipleProviders -and $bOnly[0].ProviderBadgeLabel -eq "百度") "Case 1 badge expected '百度', got '$($bOnly[0].ProviderBadgeLabel)'"
Assert-True ($bOnly[0].GetDisplayFiles("baidu").Count -eq 1 -and $bOnly[0].GetDisplayFiles("quark").Count -eq 0) "Case 1 DisplayFiles filter failed"
Write-Host "[PASS] Test 1: Baidu-only item isolates cleanly from Quark & 115"

# 2. 3-cloud merge + badge + conflict detection
$tri = @(Group-And-Merge @(
    (Make-Entry "quark" "q_t1" "沙丘2.2024.1080p.mkv" "/沙丘2/沙丘2.2024.1080p.mkv" 6GB),
    (Make-Entry "115" "n_t1" "沙丘2.2024.1080p.mkv" "/115/沙丘2.2024.1080p.mkv" 8GB "pc_t1"),
    (Make-Entry "baidu" "b_t1" "沙丘2.2024.2160p.4K.mkv" "/百度/沙丘2.2024.2160p.4K.mkv" 22GB "/百度/沙丘2.2024.2160p.4K.mkv")
) @(
    (Make-Entry "quark" "q_sub" "沙丘2.2024.chs.srt" "/沙丘2/沙丘2.2024.chs.srt" 90KB),
    (Make-Entry "baidu" "b_sub" "沙丘2.2024.chs.ass" "/百度/沙丘2.2024.chs.ass" 120KB "/百度/沙丘2.2024.chs.ass")
))
Assert-True ($tri.Count -eq 1) "Case 2 expected 1 merged item"
Assert-True ($tri[0].HasQuark -and $tri[0].Has115 -and $tri[0].HasBaidu -and $tri[0].HasMultipleProviders) "Case 2 expected all 3 clouds"
Assert-True ($tri[0].ProviderBadgeLabel -eq "夸克 · 115 · 百度") "Case 2 badge expected '夸克 · 115 · 百度', got '$($tri[0].ProviderBadgeLabel)'"

$emptySaved = [Activator]::CreateInstance($strDictType)
$triList = To-ItemList $tri
$conflicts = @($detectMethod.Invoke($null, @($triList, $emptySaved)))
Assert-True ($conflicts.Count -eq 1 -and $conflicts[0].Options.Count -eq 3) "Case 2 expected 1 conflict with 3 options, got $($conflicts.Count)"
Assert-True ($conflicts[0].DefaultProvider -eq "baidu") "Case 2 expected default 'baidu' (4K 22GB), got '$($conflicts[0].DefaultProvider)'"
Write-Host "[PASS] Test 2: 3-cloud overlap detected cleanly with 4K Baidu smart default"

# 3. ApplyDuplicatePlatformChoices strips duplicate clouds & subtitles
$choices = [Activator]::CreateInstance($strDictType)
$choices.Add($conflicts[0].ConflictKey, "baidu")
$changed = $applyMethod.Invoke($null, @($triList, $choices))
Assert-True ($changed -eq 1) "Case 3 expected changed=1, got $changed"
Assert-True ($tri[0].Files.Count -eq 1 -and $tri[0].Files[0].Provider -eq "baidu") "Case 3 expected only baidu file kept"
Assert-True ($tri[0].Subtitles.Count -eq 1 -and $tri[0].Subtitles[0].Provider -eq "baidu") "Case 3 expected only baidu sub kept"
Assert-True (-not $tri[0].HasMultipleProviders) "Case 3 expected HasMultipleProviders=false after resolution"
Write-Host "[PASS] Test 3: ApplyDuplicatePlatformChoices removes duplicate cloud copies and updates defaults"

# 4. Complementary TV episodes across clouds MUST NOT trigger false duplicate conflict!
$compTv = Group-And-Merge @(
    (Make-Entry "quark" "q_e1" "黑镜.S01E01.mkv" "/黑镜/黑镜.S01E01.mkv" 1.2GB),
    (Make-Entry "baidu" "b_e2" "黑镜.S01E02.mkv" "/黑镜/黑镜.S01E02.mkv" 1.3GB "/黑镜/黑镜.S01E02.mkv")
)
Assert-True ($compTv.Count -eq 1) "Case 4 expected 1 stitched TV show"
Assert-True (-not $hasOverlapMethod.Invoke($null, @($compTv[0]))) "Case 4 complementary episodes (Ep1 Quark + Ep2 Baidu) must NOT flag duplicate conflict"
Write-Host "[PASS] Test 4: Complementary TV episodes across clouds stay stitched without conflict prompt"

# 5. Overlapping TV episodes across clouds DO trigger conflict
$ovTv = Group-And-Merge @(
    (Make-Entry "quark" "q_e1" "漫长的季节.S01E01.1080p.mkv" "/漫长/漫长的季节.S01E01.1080p.mkv" 1.5GB),
    (Make-Entry "baidu" "b_e1" "漫长的季节.S01E01.4K.mkv" "/漫长/漫长的季节.S01E01.4K.mkv" 3.2GB "/漫长/漫长的季节.S01E01.4K.mkv")
)
Assert-True ($hasOverlapMethod.Invoke($null, @($ovTv[0]))) "Case 5 overlapping TV Ep1 across Quark + Baidu must flag duplicate conflict"
Write-Host "[PASS] Test 5: Overlapping TV episode across clouds triggers duplicate picker"

# 6. CustomFolder: first item entered defines cover; moving preserves exclusivity; deletion safe
$tmpDir = Join-Path $env:TEMP ("qb_test_folders_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
$origLocal = $env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA = $tmpDir
    $store = [Activator]::CreateInstance($storeType)
    # Point DataDir explicitly to isolated $tmpDir so real user config is never touched
    $dataProp = $storeType.GetProperty("DataDir")
    $dataProp.SetValue($store, $tmpDir, $null)

    $m1 = [Activator]::CreateInstance($itemType); $m1.Id = "m1"; $m1.Title = "第一部"; $m1.Cover = "cover_first.jpg"
    $m2 = [Activator]::CreateInstance($itemType); $m2.Id = "m2"; $m2.Title = "第二部"; $m2.Cover = "cover_second.jpg"
    $fA = [Activator]::CreateInstance($folderType); $fA.Id = "cf_a"; $fA.Name = "科幻精选"
    $fB = [Activator]::CreateInstance($folderType); $fB.Id = "cf_b"; $fB.Name = "二刷清单"
    $store.Config.CustomFolders.Add($fA)
    $store.Config.CustomFolders.Add($fB)

    $lib = [Activator]::CreateInstance($itemListType)
    $lib.Add($m1); $lib.Add($m2)

    $moveMethod.Invoke($null, @($store, "m1", "cf_a"))
    $moveMethod.Invoke($null, @($store, "m2", "cf_a"))
    $cov1 = $getCoverMethod.Invoke($null, @($fA, $lib))
    Assert-True ($cov1.Id -eq "m1" -and $cov1.Cover -eq "cover_first.jpg") "Case 6 folder cover must be FIRST entered item (m1)"

    # Move m1 from fA -> fB: removes from fA cleanly, promotes m2 as cover of fA
    $moveMethod.Invoke($null, @($store, "m1", "cf_b"))
    Assert-True ($fA.ItemIds.Count -eq 1 -and $fA.ItemIds[0] -eq "m2") "Case 6 moving m1 out of fA must leave m2"
    $covA2 = $getCoverMethod.Invoke($null, @($fA, $lib))
    Assert-True ($covA2.Id -eq "m2") "Case 6 after m1 moved out, m2 becomes fA cover"
    Assert-True ($fB.ItemIds.Count -eq 1 -and $fB.ItemIds[0] -eq "m1") "Case 6 fB must contain m1"

    # Reload AppStore from isolated disk to confirm CustomFolders & DuplicatePlatformChoices persistence!
    $store.Config.DuplicatePlatformChoices["movie:test"] = "baidu"
    $store.SaveConfig()
    Assert-True (Test-Path (Join-Path $tmpDir "config.json")) "Case 6 config.json must exist in tmpDir"

    $store2 = [Activator]::CreateInstance($storeType)
    $dataProp.SetValue($store2, $tmpDir, $null)
    $loadCfg = $storeType.GetMethod("LoadConfig", [System.Reflection.BindingFlags]"NonPublic,Instance")
    $loadCfg.Invoke($store2, @())
    Assert-True ($store2.Config.CustomFolders.Count -eq 2 -and $store2.Config.CustomFolders[1].ItemIds[0] -eq "m1") "Case 6 persistence reload CustomFolders failed"
    Assert-True ($store2.Config.DuplicatePlatformChoices["movie:test"] -eq "baidu") "Case 6 persistence reload DuplicatePlatformChoices failed"

    $removeMethod.Invoke($null, @($store2, "m1", "cf_b"))
    Assert-True ($store2.Config.CustomFolders[1].ItemIds.Count -eq 0) "Case 6 RemoveItemFromFolder failed"
    $deleteFolderMethod.Invoke($null, @($store2, "cf_b"))
    Assert-True ($store2.Config.CustomFolders.Count -eq 1) "Case 6 DeleteFolder failed"
Write-Host "[PASS] Test 6: CustomFolder first-item cover, exclusive move, remove/delete, & disk persistence verified"
} finally {
    $env:LOCALAPPDATA = $origLocal
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $tmpDir
}

# 7. Partial-overlap TV: Quark E01+E02 vs Baidu E01 -> choosing Baidu removes Quark E01 but PRESERVES Quark E02
$partialTv = @(Group-And-Merge @(
    (Make-Entry "quark" "q_p1" "繁花.S01E01.1080p.mkv" "/繁花/繁花.S01E01.1080p.mkv" 1.4GB),
    (Make-Entry "quark" "q_p2" "繁花.S01E02.1080p.mkv" "/繁花/繁花.S01E02.1080p.mkv" 1.5GB),
    (Make-Entry "baidu" "b_p1" "繁花.S01E01.4K.mkv" "/繁花/繁花.S01E01.4K.mkv" 3.1GB "/繁花/繁花.S01E01.4K.mkv")
))
Assert-True ($partialTv.Count -eq 1) "Case 7 expected 1 stitched TV item, got $($partialTv.Count)"
Assert-True ($partialTv[0].Files.Count -eq 3) "Case 7 expected 3 files before dedup, got $($partialTv[0].Files.Count)"
Assert-True ($hasOverlapMethod.Invoke($null, @($partialTv[0]))) "Case 7 partial overlap must flag duplicate conflict"
$partialList = To-ItemList $partialTv
$partialConflicts = @($detectMethod.Invoke($null, @($partialList, $emptySaved)))
Assert-True ($partialConflicts.Count -eq 1) "Case 7 expected 1 conflict, got $($partialConflicts.Count)"
$partialChoices = [Activator]::CreateInstance($strDictType)
$partialChoices.Add($partialConflicts[0].ConflictKey, "baidu")
$partialChanged = $applyMethod.Invoke($null, @($partialList, $partialChoices))
Assert-True ($partialChanged -eq 1) "Case 7 expected changed=1, got $partialChanged"
Assert-True ($partialTv[0].Files.Count -eq 2) "Case 7 expected 2 files (baidu E01 + quark E02), got $($partialTv[0].Files.Count)"
$keptQ = @($partialTv[0].Files | Where-Object { $_.Provider -eq "quark" })
$keptB = @($partialTv[0].Files | Where-Object { $_.Provider -eq "baidu" })
Assert-True ($keptB.Count -eq 1 -and $keptB[0].Episode -eq 1) "Case 7 Baidu E01 must be kept"
Assert-True ($keptQ.Count -eq 1 -and $keptQ[0].Episode -eq 2) "Case 7 Quark E02 must be PRESERVED (only E01 removed), got $(@($keptQ | ForEach-Object { $_.Episode }) -join ',')"
Write-Host "[PASS] Test 7: Partial-overlap TV keeps complementary episodes on other clouds"

# 8. RemoveMediaItem prunes stale item ids from CustomFolders and persists
$tmpDir2 = Join-Path $env:TEMP ("qb_test_prune_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir2 | Out-Null
$origLocal2 = $env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA = $tmpDir2
    $store3 = [Activator]::CreateInstance($storeType)
    $dataProp.SetValue($store3, $tmpDir2, $null)
    $m3 = [Activator]::CreateInstance($itemType); $m3.Id = "m3"; $m3.Title = "待移除影片"; $m3.Cover = ""
    $m4 = [Activator]::CreateInstance($itemType); $m4.Id = "m4"; $m4.Title = "保留影片"; $m4.Cover = ""
    $store3.Library.Add($m3)
    $store3.Library.Add($m4)
    $fC = [Activator]::CreateInstance($folderType); $fC.Id = "cf_c"; $fC.Name = "收藏夹"; $fC.UpdatedAt = 1000
    $fC.ItemIds.Add("m3"); $fC.ItemIds.Add("m4")
    $store3.Config.CustomFolders.Add($fC)
    $store3.SaveConfig()
    $removed = $removeMediaItemMethod.Invoke($store3, @("m3"))
    Assert-True ($removed -eq $true) "Case 8 RemoveMediaItem must return true"
    Assert-True ($fC.ItemIds.Count -eq 1 -and $fC.ItemIds[0] -eq "m4") "Case 8 stale folder id m3 must be pruned, remaining: $($fC.ItemIds -join ',')"
    Assert-True ($fC.UpdatedAt -gt 1000) "Case 8 folder UpdatedAt must be bumped after pruning"
    $store4 = [Activator]::CreateInstance($storeType)
    $dataProp.SetValue($store4, $tmpDir2, $null)
    $loadCfg = $storeType.GetMethod("LoadConfig", [System.Reflection.BindingFlags]"NonPublic,Instance")
    $loadCfg.Invoke($store4, @())
    Assert-True ($store4.Config.CustomFolders[0].ItemIds.Count -eq 1 -and $store4.Config.CustomFolders[0].ItemIds[0] -eq "m4") "Case 8 pruned folder ids must be persisted to disk"
    Write-Host "[PASS] Test 8: RemoveMediaItem prunes stale folder item ids"
} finally {
    $env:LOCALAPPDATA = $origLocal2
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $tmpDir2
}

# 9. Partial-overlap TV: ApplyDuplicatePlatformChoices picks chosen provider (not Files[0]) & drops orphan subs
$mfileType = $asm.GetType("QuarkBoxNative.MediaFile")
$m9 = [Activator]::CreateInstance($itemType)
$m9.Id = "m9"; $m9.Key = "tv:fanhua"; $m9.Kind = "tv"; $m9.Title = "繁花"
$fQ9 = [Activator]::CreateInstance($mfileType); $fQ9.Provider = "quark"; $fQ9.Fid = "q9_e2"; $fQ9.Season = 1; $fQ9.Episode = 2; $fQ9.Name = "繁花.S01E02.mkv"
$fB9 = [Activator]::CreateInstance($mfileType); $fB9.Provider = "baidu"; $fB9.Fid = "b9_e1"; $fB9.Season = 1; $fB9.Episode = 1; $fB9.Name = "繁花.S01E01.4K.mkv"
$m9.Files.Add($fQ9); $m9.Files.Add($fB9)
$m9.Provider = "quark"; $m9.DefaultFid = "q9_e2"
$s115 = [Activator]::CreateInstance($subType); $s115.Provider = "115"; $s115.Fid = "sub115"; $s115.Name = "115.srt"
$sQ9 = [Activator]::CreateInstance($subType); $sQ9.Provider = "quark"; $sQ9.Fid = "sub_q9"; $sQ9.Name = "q9.srt"
$sB9 = [Activator]::CreateInstance($subType); $sB9.Provider = "baidu"; $sB9.Fid = "sub_b9"; $sB9.Name = "b9.srt"
$m9.Subtitles.Add($s115); $m9.Subtitles.Add($sQ9); $m9.Subtitles.Add($sB9)
$m9.DefaultSubtitle = "sub115"
$key9 = $scanner.GetMethod("BuildDuplicateConflictKey").Invoke($null, @($m9))
$ch9 = [Activator]::CreateInstance($strDictType)
$ch9.Add($key9, "baidu")
$chg9 = $applyMethod.Invoke($null, @((To-ItemList @($m9)), $ch9))
Assert-True ($chg9 -eq 1) "Case 9 expected changed=1, got $chg9"
Assert-True ($m9.Files.Count -eq 2) "Case 9 expected 2 files (quark E02 + baidu E01), got $($m9.Files.Count)"
Assert-True ($m9.Provider -eq "baidu" -and $m9.DefaultFid -eq "b9_e1") "Case 9 Provider/DefaultFid must follow chosen baidu file, got $($m9.Provider)/$($m9.DefaultFid)"
Assert-True ($m9.Subtitles.Count -eq 2) "Case 9 orphan 115 sub must be dropped, got $($m9.Subtitles.Count)"
Assert-True (@($m9.Subtitles | Where-Object { $_.Provider -eq "115" }).Count -eq 0) "Case 9 no 115 sub may remain"
Assert-True ($m9.DefaultSubtitle -ne "sub115" -and $m9.DefaultSubtitle -eq $m9.Subtitles[0].Fid) "Case 9 stale DefaultSubtitle must be recomputed, got $($m9.DefaultSubtitle)"
Write-Host "[PASS] Test 9: Partial-overlap TV picks chosen provider default and drops orphan subtitles"

# 10. Cross-cloud append merge preserves existing files + tombstone prevents folder resurrection
$old10 = [Activator]::CreateInstance($itemType)
$old10.Id = "m10"; $old10.Key = "movie:t10"; $old10.Kind = "movie"; $old10.Title = "跨云测试影片"; $old10.Provider = "quark"; $old10.DefaultFid = "q10"
$oq10 = [Activator]::CreateInstance($mfileType); $oq10.Provider = "quark"; $oq10.Fid = "q10"; $oq10.Name = "t10.mkv"
$ob10 = [Activator]::CreateInstance($mfileType); $ob10.Provider = "baidu"; $ob10.Fid = "b10"; $ob10.Name = "t10.4k.mkv"
$old10.Files.Add($oq10); $old10.Files.Add($ob10)
$new10 = [Activator]::CreateInstance($itemType)
$new10.Id = "m10b"; $new10.Key = "movie:t10"; $new10.Kind = "movie"; $new10.Title = "跨云测试影片"; $new10.Provider = "quark"; $new10.DefaultFid = "q10"
$nq10 = [Activator]::CreateInstance($mfileType); $nq10.Provider = "quark"; $nq10.Fid = "q10"; $nq10.Name = "t10.mkv"
$new10.Files.Add($nq10)
$appendMethod = $scanner.GetMethod("MergeAppendScanResults", [System.Reflection.BindingFlags]"NonPublic,Static")
$merged10 = @($appendMethod.Invoke($null, @((To-ItemList @($old10)), (To-ItemList @($new10)))))
Assert-True ($merged10.Count -eq 1) "Case 10 expected 1 merged item, got $($merged10.Count)"
$provs10 = @($merged10[0].Files | ForEach-Object { $_.Provider })
Assert-True ($merged10[0].Files.Count -eq 2) "Case 10 append merge must keep both cloud files, got $($provs10 -join ',')"
Assert-True (($provs10 -contains "quark") -and ($provs10 -contains "baidu")) "Case 10 cross-cloud files must be preserved, got $($provs10 -join ',')"

$tmpDir3 = Join-Path $env:TEMP ("qb_test_sync_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir3 | Out-Null
$origLocal3 = $env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA = $tmpDir3
    $store5 = [Activator]::CreateInstance($storeType)
    $dataProp.SetValue($store5, $tmpDir3, $null)
    $now10 = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $fDel = [Activator]::CreateInstance($folderType); $fDel.Id = "cf_del"; $fDel.Name = "已删文件夹"; $fDel.UpdatedAt = $now10 - 5000
    $store5.Config.CustomFolders.Add($fDel)
    $syncType = $asm.GetType("QuarkBoxNative.LibrarySyncService")
    $importMethod = $syncType.GetMethod("ImportFromJson")
    $futureTs = $now10 + 999999999999
    $json10 = '{"schema":3,"scanRoots":[],"library":[],"progress":{},"customFolders":[{"id":"cf_del","name":"已删文件夹","itemIds":[],"createdAt":' + ($now10 - 9000) + ',"updatedAt":' + ($now10 - 5000) + '}],"deletedCustomFolders":{"cf_del":' + $futureTs + '},"duplicatePlatformChoices":{}}'
    $importMethod.Invoke($null, @($store5, $json10))
    $stillThere = @($store5.Config.CustomFolders | Where-Object { $_.Id -eq "cf_del" })
    Assert-True ($stillThere.Count -eq 0) "Case 10 tombstone must prevent deleted folder resurrection"
    $storedTomb = [long]$store5.Config.DeletedCustomFolders["cf_del"]
    Assert-True ($storedTomb -le ($now10 + 660000)) "Case 10 future tombstone must be clock-skew clamped, got $storedTomb vs $($now10 + 660000)"
    Write-Host "[PASS] Test 10: Cross-cloud append merge preserves files & tombstone blocks folder resurrection"
} finally {
    $env:LOCALAPPDATA = $origLocal3
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $tmpDir3
}

Write-Host "ALL_BAIDU_DEDUP_FOLDER_TESTS_PASSED"
