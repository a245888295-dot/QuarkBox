$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
$exeBytes = [System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe'))
$asm = [System.Reflection.Assembly]::Load($exeBytes)
$updType = $asm.GetType('QuarkBoxNative.UpdateService')

$pass = 0
$fail = 0
function Assert($cond, $msg) {
    if ($cond) {
        $script:pass++
        Write-Host "[PASS] $msg" -ForegroundColor Green
    } else {
        $script:fail++
        Write-Host "[FAIL] $msg" -ForegroundColor Red
    }
}

# 1. ExtractVersion boundary safety (ignore x64, arm64, macos15.2, ios16, take last match)
Assert (($updType.GetMethod('ExtractVersion').Invoke($null, @('QuarkBox-Windows-x64-Native-v2.0.0.zip'))) -eq '2.0.0') "ExtractVersion from win zip"
Assert (($updType.GetMethod('ExtractVersion').Invoke($null, @('v2.1.3-hotfix'))) -eq '2.1.3') "ExtractVersion from tag v2.1.3-hotfix"
Assert (($updType.GetMethod('ExtractVersion').Invoke($null, @('QuarkBox-iOS-arm64-v2.0.5.ipa'))) -eq '2.0.5') "ExtractVersion from ipa"
Assert (($updType.GetMethod('ExtractVersion').Invoke($null, @('macos15.2-build-v2.0.1'))) -eq '2.0.1') "ExtractVersion ignores embedded digits macos15.2"

# 2. CompareVersions
$cmp = $updType.GetMethod('CompareVersions')
Assert (($cmp.Invoke($null, @('2.0.1', '2.0.0')) -gt 0)) "CompareVersions 2.0.1 > 2.0.0"
Assert (($cmp.Invoke($null, @('2.1.0', '2.0.9')) -gt 0)) "CompareVersions 2.1.0 > 2.0.9"
Assert (($cmp.Invoke($null, @('2.2.0', '2.1.0')) -gt 0)) "CompareVersions 2.2.0 > 2.1.0"
Assert (($cmp.Invoke($null, @('v2.0.0', '2.0.0')) -eq 0)) "CompareVersions v2.0.0 == 2.0.0"
Assert (($cmp.Invoke($null, @('1.9.9', '2.0.0')) -lt 0)) "CompareVersions 1.9.9 < 2.0.0"

# 3. ParseReleasesArray (ignores draft & prerelease, picks strictly highest semver even if out of order)
$ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$releasesJson = @'
[
  {"tag_name": "v2.9.0-beta", "name": "Draft", "draft": true, "prerelease": false, "published_at": "2026-12-08T00:00:00Z", "assets": []},
  {"tag_name": "v2.8.0-rc1", "name": "Pre", "draft": false, "prerelease": true, "published_at": "2026-12-08T00:00:00Z", "assets": []},
  {"tag_name": "v2.2.1", "name": "QuarkBox 2.2.1", "draft": false, "prerelease": false, "published_at": "2026-12-10T00:00:00Z", "assets": [{"name": "QuarkBox-Windows-x64-Native-v2.2.1.zip", "browser_download_url": "https://github.com/hongyanmo/QuarkBox/releases/download/v2.2.1/QuarkBox-Windows-x64-Native-v2.2.1.zip", "size": 100}]},
  {"tag_name": "v2.3.0", "name": "QuarkBox 2.3.0", "draft": false, "prerelease": false, "published_at": "2026-12-11T00:00:00Z", "assets": [{"name": "QuarkBox-Windows-x64-Native-v2.3.0.zip", "browser_download_url": "https://github.com/hongyanmo/QuarkBox/releases/download/v2.3.0/QuarkBox-Windows-x64-Native-v2.3.0.zip", "size": 200}, {"name": "SHA256SUMS.txt", "browser_download_url": "https://github.com/hongyanmo/QuarkBox/releases/download/v2.3.0/SHA256SUMS.txt", "size": 50}]}
]
'@
$arrObj = $ser.DeserializeObject($releasesJson)
$picked = $updType.GetMethod('ParseReleasesArray').Invoke($null, @(,$arrObj))
Assert ($picked -ne $null -and $picked.LatestVersion -eq '2.3.0') "ParseReleasesArray picks highest non-draft non-prerelease 2.3.0"
Assert ($picked.HasUpdate -eq $true) "ParseReleasesArray detects HasUpdate for 2.3.0 > 2.2.0"
Assert ($picked.AssetName -eq 'QuarkBox-Windows-x64-Native-v2.3.0.zip') "ParseReleasesArray selects Windows asset"
Assert ($picked.Sha256Url -like '*SHA256SUMS.txt') "ParseReleasesArray captures SHA256SUMS.txt"

# 4. ParseExpandedAssetsHtml
$sampleHtml = '<a href="/hongyanmo/QuarkBox/releases/download/v2.3.0/QuarkBox-iOS-Native-v2.3.0.ipa">ios</a><a href="/hongyanmo/QuarkBox/releases/download/v2.3.0/QuarkBox-Windows-x64-Native-v2.3.0.zip">win</a><a href="/hongyanmo/QuarkBox/releases/download/v2.3.0/SHA256SUMS.txt">sha</a>'
$webParsed = $updType.GetMethod('ParseExpandedAssetsHtml').Invoke($null, @('v2.3.0', $sampleHtml))
Assert ($webParsed.LatestVersion -eq '2.3.0') "ParseExpandedAssetsHtml extracts tag version 2.3.0"
Assert ($webParsed.HasUpdate -eq $true) "ParseExpandedAssetsHtml marks HasUpdate true for 2.3.0"
Assert ($webParsed.AssetName -eq 'QuarkBox-Windows-x64-Native-v2.3.0.zip') "ParseExpandedAssetsHtml selects Windows zip over ipa"
Assert ($webParsed.Source -eq 'github-web') "ParseExpandedAssetsHtml sets source=github-web"

# 5. ParseReleaseDict on local release-manifest.json
$manifestJson = [System.IO.File]::ReadAllText('E:\dsh_proj\quark_box\release-manifest.json', [System.Text.Encoding]::UTF8)
$manifestDict = $ser.DeserializeObject($manifestJson)
$manifestParsed = $updType.GetMethod('ParseReleaseDict').Invoke($null, @($manifestDict))
Assert ($manifestParsed.LatestVersion -eq '2.2.0') "release-manifest.json LatestVersion == 2.2.0"
Assert ($manifestParsed.AssetName -eq 'QuarkBox-Windows-x64-Native-v2.2.0.zip') "release-manifest.json selects Windows asset"
Assert ($manifestParsed.HasUpdate -eq $false) "release-manifest.json HasUpdate == false for current 2.2.0"

# 6. Live CheckForUpdateAsync against real GitHub (Stage 1 Web redirect avoids API 403 rate limit)
$task = $updType.GetMethod('CheckForUpdateAsync').Invoke($null, @([System.Threading.CancellationToken]::None))
$liveInfo = $task.GetAwaiter().GetResult()
Assert ($liveInfo -ne $null -and ($liveInfo.LatestVersion -match '^\d+\.\d+\.\d+$')) "Live CheckForUpdateAsync returns valid semver v$($liveInfo.LatestVersion) (source=$($liveInfo.Source))"
Assert ($liveInfo.Source -eq 'github-web' -or $liveInfo.Source -eq 'cdn-mirror') "Live CheckForUpdateAsync uses zero-rate-limit Stage 1/2 ($($liveInfo.Source)) before API"
Assert ($liveInfo.HasUpdate -eq $false) "Live CheckForUpdateAsync HasUpdate==false when client v2.2.0 >= remote v$($liveInfo.LatestVersion)"

Write-Host "`nTotal: $pass passed, $fail failed"
if ($fail -gt 0) { exit 1 }
