$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$exe = (Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')
$asm = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($exe))
$hsType = $asm.GetType('QuarkBoxNative.HardsubDetector')
$ossType = $asm.GetType('QuarkBoxNative.OnlineSubtitleService')
$storeType = $asm.GetType('QuarkBoxNative.AppStore')
$itemType = $asm.GetType('QuarkBoxNative.MediaItem')
$fileType = $asm.GetType('QuarkBoxNative.MediaFile')
$metaType = $asm.GetType('QuarkBoxNative.MediaMeta')
$epsType = $asm.GetType('QuarkBoxNative.ExternalPlayerService')
$mpvHostType = $asm.GetType('QuarkBoxNative.MpvVideoHost')

$passed = 0
$failed = 0
function Assert-True($cond, $msg) {
    if ($cond) {
        $script:passed++
        Write-Host "[PASS] $msg"
    } else {
        $script:failed++
        Write-Host "[FAIL] $msg" -ForegroundColor Red
    }
}

$tmpDir = Join-Path $env:TEMP ('qb_sub_test_' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

try {
    # 1. Optional screenshot check via QB_REAL_HARDSUB_SHOT env var (synthetic frames always run below)
    $realShot = $env:QB_REAL_HARDSUB_SHOT
    if (-not [string]::IsNullOrEmpty($realShot) -and (Test-Path $realShot)) {
        $anaReal = $hsType.GetMethod('AnalyzeImageFile').Invoke($null, @($realShot))
        Assert-True ($anaReal.LetterboxHit -eq $true) "Real screenshot detected as LetterboxHit (textRows=$($anaReal.LetterboxTextRows), score=$($anaReal.LetterboxScore))"
    }

    # 2. Helper to generate synthetic 640x360 test PNGs
    function Save-SynthFrame($path, $mode) {
        $bmp = New-Object System.Drawing.Bitmap(640, 360)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

        # Textured gradient background so picture is active
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.Point(0, 0)),
            (New-Object System.Drawing.Point(640, 360)),
            [System.Drawing.Color]::FromArgb(72, 118, 155),
            [System.Drawing.Color]::FromArgb(40, 82, 54)
        )
        $g.FillRectangle($brush, 0, 0, 640, 360)
        $brush.Dispose()

        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(95, 130, 105), 2)
        for ($i = 0; $i -lt 30; $i++) {
            $g.DrawLine($pen, ($i * 25) % 640, 20, (($i * 47) + 90) % 640, 240)
        }
        $pen.Dispose()

        if ($mode -eq 'lb_clean' -or $mode -eq 'lb_sub') {
            $blk = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::Black)
            $g.FillRectangle($blk, 0, 300, 640, 60)
            $blk.Dispose()
        }

        if ($mode -eq 'lb_sub') {
            $sf = New-Object System.Drawing.StringFormat
            $sf.Alignment = [System.Drawing.StringAlignment]::Center
            $fontZh = New-Object System.Drawing.Font('Microsoft YaHei UI', 16, [System.Drawing.FontStyle]::Bold)
            $fontEn = New-Object System.Drawing.Font('Arial', 12, [System.Drawing.FontStyle]::Bold)
            $wBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
            $oBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(245, 175, 85))
            $g.DrawString('投得好 孩子 快接住这个', $fontZh, $wBrush, 320, 306, $sf)
            $g.DrawString('Nice throw, kiddo. Here we go!', $fontEn, $oBrush, 320, 333, $sf)
            $fontZh.Dispose(); $fontEn.Dispose(); $wBrush.Dispose(); $oBrush.Dispose(); $sf.Dispose()
        }
        elseif ($mode -eq 'ff_sub_1' -or $mode -eq 'ff_sub_2' -or $mode -eq 'static_logo') {
            $sf = New-Object System.Drawing.StringFormat
            $sf.Alignment = [System.Drawing.StringAlignment]::Center
            $font = New-Object System.Drawing.Font('Microsoft YaHei UI', 16, [System.Drawing.FontStyle]::Bold)
            $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
            $txt = if ($mode -eq 'ff_sub_1') { '我们必须立刻前往基地' } elseif ($mode -eq 'ff_sub_2') { '不要回头一直往前跑！' } else { 'CCTV电影频道 独家高清' }
            $gp.AddString($txt, $font.FontFamily, [int][System.Drawing.FontStyle]::Bold, 22, (New-Object System.Drawing.Point(320, 298)), $sf)
            $outPen = New-Object System.Drawing.Pen([System.Drawing.Color]::Black, 5)
            $outPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
            $g.DrawPath($outPen, $gp)
            $fillB = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
            $g.FillPath($fillB, $gp)
            $gp.Dispose(); $outPen.Dispose(); $fillB.Dispose(); $font.Dispose(); $sf.Dispose()
        }

        $g.Dispose()
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    }

    $pLbClean = [string](Join-Path $tmpDir 'lb_clean.png')
    $pLbSub1 = [string](Join-Path $tmpDir 'lb_sub1.png')
    $pLbSub2 = [string](Join-Path $tmpDir 'lb_sub2.png')
    $pFfClean = [string](Join-Path $tmpDir 'ff_clean.png')
    $pFfSub1 = [string](Join-Path $tmpDir 'ff_sub1.png')
    $pFfSub2 = [string](Join-Path $tmpDir 'ff_sub2.png')
    $pLogo1 = [string](Join-Path $tmpDir 'logo1.png')
    $pLogo2 = [string](Join-Path $tmpDir 'logo2.png')

    Save-SynthFrame $pLbClean 'lb_clean'
    Save-SynthFrame $pLbSub1 'lb_sub'
    Save-SynthFrame $pLbSub2 'lb_sub'
    Save-SynthFrame $pFfClean 'ff_clean'
    Save-SynthFrame $pFfSub1 'ff_sub_1'
    Save-SynthFrame $pFfSub2 'ff_sub_2'
    Save-SynthFrame $pLogo1 'static_logo'
    Save-SynthFrame $pLogo2 'static_logo'

    $aLbClean = $hsType.GetMethod('AnalyzeImageFile').Invoke($null, @($pLbClean))
    Assert-True (-not $aLbClean.LetterboxHit -and -not $aLbClean.FullFrameHit) 'Clean letterbox frame without subs -> NO false positive'

    $fLb1 = $hsType.GetMethod('DecodeImageFile').Invoke($null, @($pLbSub1))
    $fLb2 = $hsType.GetMethod('DecodeImageFile').Invoke($null, @($pLbSub2))
    $pairLb = $hsType.GetMethod('CompareFramePair').Invoke($null, @($fLb1, $fLb2))
    Assert-True ($pairLb.ConfirmedLetterbox) "Letterbox white+orange frame pair -> ConfirmedLetterbox=True (stat=$([math]::Round($pairLb.StationarityRatio,2)))"

    $aFfClean = $hsType.GetMethod('AnalyzeImageFile').Invoke($null, @($pFfClean))
    Assert-True (-not $aFfClean.LetterboxHit -and -not $aFfClean.FullFrameHit) 'Clean full-frame scene without subs -> NO false positive'

    $fFf1a = $hsType.GetMethod('DecodeImageFile').Invoke($null, @($pFfSub1))
    $fFf2a = $hsType.GetMethod('DecodeImageFile').Invoke($null, @($pFfSub2))
    $pairFf1 = $hsType.GetMethod('CompareFramePair').Invoke($null, @($fFf1a, $fFf1a))
    $pairFf2 = $hsType.GetMethod('CompareFramePair').Invoke($null, @($fFf2a, $fFf2a))
    $changedFf = $hsType.GetMethod('HasSubtitleChangedBetween').Invoke($null, @($pairFf1, $pairFf2))
    Assert-True ($pairFf1.HasFullFrameCandidate -and $pairFf2.HasFullFrameCandidate -and $changedFf) 'Full-frame outlined subtitle pair changing over dialogue -> Detected=True'

    $fLog1 = $hsType.GetMethod('DecodeImageFile').Invoke($null, @($pLogo1))
    $pairLogo1 = $hsType.GetMethod('CompareFramePair').Invoke($null, @($fLog1, $fLog1))
    $pairLogo2 = $hsType.GetMethod('CompareFramePair').Invoke($null, @($fLog1, $fLog1))
    $changedLogo = $hsType.GetMethod('HasSubtitleChangedBetween').Invoke($null, @($pairLogo1, $pairLogo2))
    Assert-True (-not $changedLogo) 'Static unchanged watermark/banner across dialogue moments -> HasSubtitleChangedBetween=False (rejected)'

    # 3. Filename hardsub markers
    $fnMethod = $hsType.GetMethod('HasExplicitHardsubFilename')
    Assert-True ($fnMethod.Invoke($null, @('钢之炼金术师完结篇：复仇者斯卡（2022-5） 内嵌简中.mp4'))) 'Filename marker: 内嵌简中 -> True'
    Assert-True ($fnMethod.Invoke($null, @('Movie.2024.1080p.Hardsub.mp4'))) 'Filename marker: Hardsub -> True'
    Assert-True (-not $fnMethod.Invoke($null, @('复联4：终局之战「亓雨限定版」.mp4'))) 'Filename without hardsub tag -> False (relies on visual detector)'

    # 4. Live Thunder API Timeline & Scoring Tests
    $store = [Activator]::CreateInstance($storeType)
    $subTmp = Join-Path $tmpDir 'subs'
    New-Item -ItemType Directory -Force -Path $subTmp | Out-Null
    $storeType.GetProperty('SubDir').SetValue($store, $subTmp, $null)
    $storeType.GetProperty('DataDir').SetValue($store, $tmpDir, $null)

    function New-TestMedia($title, $orig, $year, $kind, $fname, $ep, $season) {
        $meta = [Activator]::CreateInstance($metaType)
        $meta.OriginalTitle = $orig
        $it = [Activator]::CreateInstance($itemType)
        $it.Id = 'test_' + [Guid]::NewGuid().ToString('N').Substring(0,6)
        $it.Title = $title
        $it.Kind = $kind
        if ($year -ne $null) { $it.Year = [int]$year }
        $it.Meta = $meta
        $mf = [Activator]::CreateInstance($fileType)
        $mf.Fid = 'fid_' + $it.Id
        $mf.Name = $fname
        $mf.Provider = 'quark'
        if ($ep -ne $null) { $mf.Episode = [int]$ep }
        if ($season -ne $null) { $mf.Season = [int]$season }
        return @($it, $mf)
    }

    $searchMethod = $ossType.GetMethod('SearchAsync')
    $dlMethod = $ossType.GetMethods() | Where-Object { $_.Name -eq 'DownloadToLocalAsync' -and $_.GetParameters().Count -eq 4 } | Select-Object -First 1
    $inspectMethod = $ossType.GetMethod('InspectSubtitleTimeline')

    # Case A: Avengers Endgame (2019, ~10872s)
    $mA = New-TestMedia '复仇者联盟4：终局之战' 'Avengers: Endgame' 2019 'movie' '复联4：终局之战「亓雨限定版」.mp4' $null $null
    $resA = $searchMethod.Invoke($null, @($mA[0], $mA[1], $null, [Threading.CancellationToken]::None, 10872.0)).GetAwaiter().GetResult()
    Assert-True ($resA.Count -gt 0) "Live Thunder search Endgame returned $($resA.Count) candidates"
    $topA = $resA[0]
    Assert-True ($topA.DurationSec -ge 10070 -and $topA.DurationSec -le 10100 -and $topA.Name -notmatch '\bCAM\b|HDRip') "Endgame top match is BluRay/WEB-DL consensus cluster: '$($topA.Name)' (dur=$($topA.DurationSec)s, score=$($topA.Score))"
    $dlA = $dlMethod.Invoke($null, @($store, $topA, 10872.0, [Threading.CancellationToken]::None)).GetAwaiter().GetResult()
    Assert-True (-not [string]::IsNullOrEmpty($dlA) -and (Test-Path $dlA)) "Endgame top subtitle downloaded & passed timeline validation: $dlA"

    # Case B: Fullmetal Alchemist The Revenge of Scar (2022, ~7500s) -> must reject 24-min anime (~1430s) and 2017/2011/2003
    $mB = New-TestMedia '钢之炼金术师 完结篇 复仇者斯卡' 'Fullmetal Alchemist: The Revenge of Scar' 2022 'movie' '钢之炼金术师完结篇：复仇者斯卡（2022-5）.mp4' $null $null
    $resB = $searchMethod.Invoke($null, @($mB[0], $mB[1], $null, [Threading.CancellationToken]::None, 7500.0)).GetAwaiter().GetResult()
    $badB = @($resB | Where-Object { ($_.DurationSec -gt 30 -and $_.DurationSec -lt 4125) -or $_.Name -match '2003|2011|2017|FA\(|Sacred\.Star|Conqueror' })
    Assert-True ($badB.Count -eq 0) "FMA Revenge of Scar (2022) rejected all 24-min episodes & wrong-year 2003/2011/2017 entries (remaining=$($resB.Count), bad=$($badB.Count))"

    # Case C: Blade Runner 2049 (2017, ~9800s) -> rejects 1982 (~6735s)
    $mC = New-TestMedia '银翼杀手2049' 'Blade Runner 2049' 2017 'movie' 'Blade.Runner.2049.2017.2160p.BluRay.x265.mkv' $null $null
    $resC = $searchMethod.Invoke($null, @($mC[0], $mC[1], $null, [Threading.CancellationToken]::None, 9800.0)).GetAwaiter().GetResult()
    Assert-True ($resC.Count -gt 0 -and $resC[0].Name -match '2049|2017' -and $resC[0].Name -notmatch '1982') "Blade Runner 2049 (2017) top pick is 2049/2017 (not 1982): '$($resC[0].Name)'"

    # Case D: Black Sails S01E01 (~3400s)
    $mD = New-TestMedia '黑帆' 'Black Sails' 2014 'tv' 'Black.Sails.S01E01.1080p.BluRay.mkv' 1 1
    $resD = $searchMethod.Invoke($null, @($mD[0], $mD[1], $null, [Threading.CancellationToken]::None, 3400.0)).GetAwaiter().GetResult()
    Assert-True ($resD.Count -gt 0 -and $resD[0].Name -notmatch 'S01E02|S02E01') "Black Sails S01E01 exact episode match: '$($resD[0].Name)'"

    # 5. InspectSubtitleTimeline rejects short/invalid and mismatched-duration subtitles
    $fakeShort = "1`r`n00:00:01,000 --> 00:00:03,000`r`nTest`r`n"
    $repShort = $inspectMethod.Invoke($null, @($fakeShort, 6000.0))
    Assert-True (-not $repShort.IsValid) 'InspectSubtitleTimeline rejects subtitle with < 10 cues'

    $fakeEpText = (1..25 | ForEach-Object {
        $s = $_ * 40
        $e = $s + 3
        $t1 = [TimeSpan]::FromSeconds($s).ToString('hh\:mm\:ss') + ',000'
        $t2 = [TimeSpan]::FromSeconds($e).ToString('hh\:mm\:ss') + ',000'
        "$($_)`r`n$t1 --> $t2`r`nHello dialogue line $($_)"
    }) -join "`r`n`r`n"
    $repDurMismatch = $inspectMethod.Invoke($null, @($fakeEpText, 7200.0))
    Assert-True (-not $repDurMismatch.IsValid) 'InspectSubtitleTimeline rejects 1000s episode subtitle when videoDuration=7200s'
    $repDurOk = $inspectMethod.Invoke($null, @($fakeEpText, 1200.0))
    Assert-True ($repDurOk.IsValid -and $repDurOk.ProbeTimesSec.Count -ge 3) "InspectSubtitleTimeline accepts matching 1200s video and extracts $($repDurOk.ProbeTimesSec.Count) probe times"

    # 6. ExternalPlayerService BuildArguments verification
    $buildArgs = $epsType.GetMethod('BuildArguments')
    $rawArgs = $buildArgs.Invoke($null, @('C:\PotPlayer\PotPlayerMini64.exe', 'http://127.0.0.1:43929/s/abc.mkv', '复仇者联盟4', ''))
    Assert-True ($rawArgs -notmatch '/sub=') 'ExternalPlayerService omits /sub= when no cloud/transcode subtitle needed'

    # 7. MpvVideoHost CaptureRawVideoFrame & RemoveExternalSubtitles signatures exist
    Assert-True ($mpvHostType.GetMethod('CaptureRawVideoFrame') -ne $null) 'MpvVideoHost.CaptureRawVideoFrame exists'
    Assert-True ($mpvHostType.GetMethod('RemoveExternalSubtitles') -ne $null) 'MpvVideoHost.RemoveExternalSubtitles exists'
}
finally {
    Remove-Item -Recurse -Force $tmpDir -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "SUMMARY: $passed passed, $failed failed"
if ($failed -gt 0) { exit 1 } else { exit 0 }
