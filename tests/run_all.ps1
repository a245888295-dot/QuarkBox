$ErrorActionPreference = 'Stop'

$testsDir = $PSScriptRoot
$repoRoot = Split-Path -Parent $testsDir
$exe = Join-Path $repoRoot 'release\QuarkBox-Native\QuarkBox.exe'

if (-not (Test-Path $exe)) {
    Write-Host "[run_all] Missing QuarkBox.exe at $exe — running build-native.cjs first..."
    Push-Location $repoRoot
    node scripts\build-native.cjs
    Pop-Location
}

$suites = @(
    'test_subtitle_detection_and_sync.ps1',
    'test_stream_proxy_and_cloud_sync.ps1',
    'test_live_fixes.ps1',
    'test_community_bugfixes.ps1',
    'test_collections_and_subs.ps1',
    'test_cross_cloud_merge.ps1',
    'test_baidu_dedup_folders.ps1',
    'test_update_service.ps1',
    'test_folder_scrape.ps1',
    'test_community_residuals.ps1'
)

$totalSuites = 0
$failedSuites = @()

foreach ($s in $suites) {
    $path = Join-Path $testsDir $s
    $totalSuites++
    Write-Host ""
    Write-Host "============================================================"
    Write-Host "  SUITE: $s"
    Write-Host "============================================================"
    & powershell -NoProfile -ExecutionPolicy Bypass -File $path
    if ($LASTEXITCODE -ne 0) {
        $failedSuites += "$s (exit $LASTEXITCODE)"
    }
}

$totalSuites++
Write-Host ""
Write-Host "============================================================"
Write-Host "  SUITE: check_apple_swift.py"
Write-Host "============================================================"
& py (Join-Path $testsDir 'check_apple_swift.py')
if ($LASTEXITCODE -ne 0) {
    $failedSuites += "check_apple_swift.py (exit $LASTEXITCODE)"
}

Write-Host ""
Write-Host "============================================================"
Write-Host "  FINAL TEST REPORT: $($totalSuites - $failedSuites.Count)/$totalSuites suites passed"
Write-Host "============================================================"
if ($failedSuites.Count -gt 0) {
    foreach ($f in $failedSuites) {
        Write-Host "  [FAILED SUITE] $f" -ForegroundColor Red
    }
    exit 1
}
Write-Host "[ALL PASS] Every suite passed with 0 failures." -ForegroundColor Green
exit 0
