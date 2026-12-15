$ErrorActionPreference = 'Stop'
[void][System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $PSScriptRoot) 'release\QuarkBox-Native\QuarkBox.exe')))

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERTION FAILED: $msg" }
    Write-Host "[PASS] $msg"
}

$tmpRoot = Join-Path $env:TEMP ("qb_live_" + [Guid]::NewGuid().ToString("N").Substring(0,8))
New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
try {
    $store = New-Object QuarkBoxNative.AppStore
    $dataProp = $store.GetType().GetProperty('DataDir')
    $subProp = $store.GetType().GetProperty('SubDir')
    $coverProp = $store.GetType().GetProperty('CoverDir')
    $subDir = Join-Path $tmpRoot 'subs'
    $coverDir = Join-Path $tmpRoot 'covers'
    New-Item -ItemType Directory -Path $subDir -Force | Out-Null
    New-Item -ItemType Directory -Path $coverDir -Force | Out-Null
    $dataProp.SetValue($store, $tmpRoot, $null)
    $subProp.SetValue($store, $subDir, $null)
    $coverProp.SetValue($store, $coverDir, $null)
    $store.Config.Cookies = ""
    $store.Config.Cookies115 = ""
    $store.Config.TmdbApiKey = ""

    # === 1. OnlineSubtitleService Live Search & Scoring & Download ===
    $brItem = New-Object QuarkBoxNative.MediaItem
    $brItem.Id = 'm_br2049'; $brItem.Kind = 'movie'; $brItem.Title = '银翼杀手2049'; $brItem.RawTitle = '银翼杀手2049'; $brItem.Year = 2017
    $brItem.Meta = New-Object QuarkBoxNative.MediaMeta
    $brItem.Meta.Title = '银翼杀手2049'; $brItem.Meta.OriginalTitle = 'Blade Runner 2049'
    $brFile = New-Object QuarkBoxNative.MediaFile
    $brFile.Fid = 'f_br'; $brFile.Name = 'Blade.Runner.2049.2017.1080p.MA.WEB-DL.DDP5.1.Atmos.H264-Pan.mkv'; $brFile.Ext = 'mkv'
    $brSubs = [QuarkBoxNative.OnlineSubtitleService]::SearchAsync($brItem, $brFile, $null, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-True ($brSubs.Count -gt 0) "Live Thunder search for Blade Runner 2049 returned $($brSubs.Count) candidates"
    Assert-True ($brSubs[0].Name -match '2049|2017') "Top subtitle for Blade Runner 2049 is actually 2049 (got: $($brSubs[0].Name))"

    $avItem = New-Object QuarkBoxNative.MediaItem
    $avItem.Id = 'm_av4'; $avItem.Kind = 'movie'; $avItem.Title = '复仇者联盟4：终局之战'; $avItem.RawTitle = '复仇者联盟4：终局之战'; $avItem.Year = 2019
    $avFile = New-Object QuarkBoxNative.MediaFile
    $avFile.Fid = 'f_av'; $avFile.Name = '复联4：终局之战「亓雨限定版」.mp4'; $avFile.Ext = 'mp4'
    $avSubs = [QuarkBoxNative.OnlineSubtitleService]::SearchAsync($avItem, $avFile, $null, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-True ($avSubs.Count -gt 0) "Live Thunder search for Avengers Endgame returned $($avSubs.Count) candidates"
    $dlPath = [QuarkBoxNative.OnlineSubtitleService]::DownloadToLocalAsync($store, $avSubs[0], [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-True (-not [string]::IsNullOrEmpty($dlPath) -and (Test-Path $dlPath)) "Downloaded online subtitle saved to UTF-8 local file: $dlPath"
    $dlText = [System.IO.File]::ReadAllText($dlPath, [System.Text.Encoding]::UTF8)
    Assert-True ($dlText -match '-->|Dialogue:') "Downloaded online subtitle contains valid subtitle cues (len=$($dlText.Length))"

    $tvItem = New-Object QuarkBoxNative.MediaItem
    $tvItem.Id = 't_bs'; $tvItem.Kind = 'tv'; $tvItem.Title = '黑帆'; $tvItem.RawTitle = '黑帆'; $tvItem.Year = 2014
    $tvFile = New-Object QuarkBoxNative.MediaFile
    $tvFile.Fid = 'f_bs1'; $tvFile.Name = 'Black.Sails.S01E01.I.1080p.BluRay.REMUX.mkv'; $tvFile.Season = 1; $tvFile.Episode = 1; $tvFile.Ext = 'mkv'
    $wrongEp = New-Object QuarkBoxNative.OnlineSubtitleCandidate; $wrongEp.Name = 'Black.Sails.S01E02.chs.srt'; $wrongEp.Ext = 'srt'; $wrongEp.Language = '简体'; $wrongEp.Url = 'https://example.com/e2.srt'
    $wrongSeason = New-Object QuarkBoxNative.OnlineSubtitleCandidate; $wrongSeason.Name = 'Black.Sails.S02E01.chs.srt'; $wrongSeason.Ext = 'srt'; $wrongSeason.Language = '简体'; $wrongSeason.Url = 'https://example.com/s2e1.srt'
    $rightEp = New-Object QuarkBoxNative.OnlineSubtitleCandidate; $rightEp.Name = 'Black.Sails.S01E01.chs.srt'; $rightEp.Ext = 'srt'; $rightEp.Language = '简体'; $rightEp.Url = 'https://example.com/s1e1.srt'
    Assert-True (([QuarkBoxNative.OnlineSubtitleService]::ScoreCandidate($wrongEp, $tvItem, $tvFile) -lt -100)) "TV online subtitle scoring rejects wrong episode S01E02"
    Assert-True (([QuarkBoxNative.OnlineSubtitleService]::ScoreCandidate($wrongSeason, $tvItem, $tvFile) -lt -100)) "TV online subtitle scoring rejects wrong season S02E01"
    Assert-True (([QuarkBoxNative.OnlineSubtitleService]::ScoreCandidate($rightEp, $tvItem, $tvFile) -ge 700)) "TV online subtitle scoring heavily rewards exact S01E01 match"

    $tvSubs = [QuarkBoxNative.OnlineSubtitleService]::SearchAsync($tvItem, $tvFile, $null, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-True ($tvSubs.Count -gt 0 -and ($tvSubs[0].Name -match 'S01E01|01')) "Live Thunder search for Black Sails S01E01 picks S01E01 (got: $($tvSubs[0].Name))"

    # === 2. LocalStreamProxy Raw + Multi-Stream + OPTIONS + Proxy-Form URI + HLS Proxy ===
    $mockListener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $mockListener.Start()
    $mockPort = ([System.Net.IPEndPoint]$mockListener.LocalEndpoint).Port
    $mockPayload = [System.Text.Encoding]::ASCII.GetBytes(("MP4_MOCK_DATA_0123456789ABCDEF_" * 150))
    $tsPayload = [System.Text.Encoding]::ASCII.GetBytes("MOCK_MPEG_TS_SEGMENT_BYTES_OK")
    $m3u8Body = "#EXTM3U`n#EXT-X-VERSION:3`n#EXT-X-TARGETDURATION:10`n#EXTINF:5.0,`nseg0.ts?auth=abc`n#EXT-X-ENDLIST`n"

    $mockStop = $false
    $mockJob = Start-Job -ScriptBlock {
        param($port, $mp4Bytes, $tsBytes, $m3u8Str)
        # Note: cannot pass bound listener cleanly across Start-Job; handled via inline Runspace instead below
    } -ArgumentList $mockPort, $mockPayload, $tsPayload, $m3u8Body
    Remove-Job $mockJob -Force -ErrorAction SilentlyContinue

    $rs = [runspacefactory]::CreateRunspace()
    $rs.Open()
    $psMock = [powershell]::Create()
    $psMock.Runspace = $rs
    [void]$psMock.AddScript({
        param($listener, $mp4Bytes, $tsBytes, $m3u8Str)
        $seenHeaders = New-Object System.Collections.ArrayList
        while ($true) {
            try {
                $cli = $listener.AcceptTcpClient()
            } catch { break }
            try {
                $ns = $cli.GetStream()
                $buf = New-Object byte[] 4096
                $n = $ns.Read($buf, 0, $buf.Length)
                $reqTxt = [System.Text.Encoding]::ASCII.GetString($buf, 0, $n)
                [void]$seenHeaders.Add($reqTxt)
                $firstLine = ($reqTxt -split "`r`n")[0]
                if ($firstLine -match 'playlist\.m3u8') {
                    $b = [System.Text.Encoding]::UTF8.GetBytes($m3u8Str)
                    $hdr = "HTTP/1.1 200 OK`r`nContent-Type: application/vnd.apple.mpegurl`r`nContent-Length: $($b.Length)`r`nConnection: close`r`n`r`n"
                    $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                    $ns.Write($hb, 0, $hb.Length); $ns.Write($b, 0, $b.Length)
                } elseif ($firstLine -match 'seg0\.ts') {
                    $hdr = "HTTP/1.1 200 OK`r`nContent-Type: video/mp2t`r`nContent-Length: $($tsBytes.Length)`r`nConnection: close`r`n`r`n"
                    $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                    $ns.Write($hb, 0, $hb.Length); $ns.Write($tsBytes, 0, $tsBytes.Length)
                } else {
                    $start = 0; $end = $mp4Bytes.Length - 1; $isRange = $false
                    if ($reqTxt -match 'Range:\s*bytes=(\d+)-(\d*)') {
                        $start = [int]$matches[1]
                        if ($matches[2]) { $end = [Math]::Min($mp4Bytes.Length - 1, [int]$matches[2]) }
                        $isRange = $true
                    }
                    $len = $end - $start + 1
                    $hdr = if ($isRange) {
                        "HTTP/1.1 206 Partial Content`r`nContent-Range: bytes $start-$end/$($mp4Bytes.Length)`r`nContent-Type: video/mp4`r`nContent-Length: $len`r`nConnection: close`r`n`r`n"
                    } else {
                        "HTTP/1.1 200 OK`r`nContent-Type: video/mp4`r`nContent-Length: $len`r`nConnection: close`r`n`r`n"
                    }
                    $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                    $ns.Write($hb, 0, $hb.Length); $ns.Write($mp4Bytes, $start, $len)
                }
                $ns.Flush(); $cli.Close()
            } catch { try { $cli.Close() } catch {} }
        }
    }).AddArgument($mockListener).AddArgument($mockPayload).AddArgument($tsPayload).AddArgument($m3u8Body)
    $mockAsync = $psMock.BeginInvoke()

    try {
        $proxy = [QuarkBoxNative.LocalStreamProxy]::Instance
        $u1 = $proxy.RegisterStream("http://127.0.0.1:$mockPort/video1.mp4", "ck=1", "UA1", "https://pan.quark.cn/", "https://pan.quark.cn", $mockPayload.Length, "mp4")
        $u2 = $proxy.RegisterStream("http://127.0.0.1:$mockPort/video2.mp4", "ck=2", "UA2", "https://115.com/", "https://115.com", $mockPayload.Length, "mp4")
        $p1 = $proxy.ProbeStreamAsync($u1, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
        $p2 = $proxy.ProbeStreamAsync($u2, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
        Assert-True ($p1.Item1 -and $p2.Item1) "LocalStreamProxy keeps concurrent streams alive & ProbeStreamAsync succeeded on both"

        $hc = New-Object System.Net.Http.HttpClient
        $rGet = $hc.GetAsync($u1).GetAwaiter().GetResult()
        $gotBytes = $rGet.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
        Assert-True ($rGet.StatusCode -eq [System.Net.HttpStatusCode]::OK -and $gotBytes.Length -eq $mockPayload.Length) "Proxy serves full MP4 body cleanly ($($gotBytes.Length) bytes)"

        $reqOpt = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Options, $u1)
        $rOpt = $hc.SendAsync($reqOpt).GetAwaiter().GetResult()
        Assert-True ($rOpt.StatusCode -eq [System.Net.HttpStatusCode]::OK) "Proxy responds 200 OK to HTTP OPTIONS"

        $reqHead = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Head, $u1)
        $rHead = $hc.SendAsync($reqHead).GetAwaiter().GetResult()
        Assert-True ($rHead.StatusCode -eq [System.Net.HttpStatusCode]::OK) "Proxy responds 200 OK to HTTP HEAD"

        $reqRange = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Get, $u2)
        $reqRange.Headers.Range = New-Object System.Net.Http.Headers.RangeHeaderValue(0, 1023)
        $rRange = $hc.SendAsync($reqRange).GetAwaiter().GetResult()
        $rangeBytes = $rRange.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
        Assert-True ($rRange.StatusCode -eq [System.Net.HttpStatusCode]::PartialContent -and $rangeBytes.Length -eq 1024) "Proxy serves 206 Range bytes=0-1023 (1024 bytes)"

        # Proxy-form absolute URI check
        $uriObj = [System.Uri]$u1
        $tcp = New-Object System.Net.Sockets.TcpClient('127.0.0.1', $uriObj.Port)
        $tns = $tcp.GetStream()
        $absReq = [System.Text.Encoding]::ASCII.GetBytes("GET $u1 HTTP/1.1`r`nHost: 127.0.0.1:$($uriObj.Port)`r`nConnection: close`r`n`r`n")
        $tns.Write($absReq, 0, $absReq.Length); $tns.Flush()
        $sr = New-Object System.IO.StreamReader($tns)
        $firstResp = $sr.ReadLine()
        $tcp.Close()
        Assert-True ($firstResp -match '200 OK') "Proxy accepts proxy-form absolute URI in GET line ($firstResp)"

        # HLS M3U8 proxy check
        $hlsUrl = $proxy.RegisterHlsStream("http://127.0.0.1:$mockPort/playlist.m3u8", "hlsck=ok", "QuarkUA", "https://pan.quark.cn/", "https://pan.quark.cn")
        $phls = $proxy.ProbeHlsAsync($hlsUrl, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
        Assert-True ($phls.Item1) "ProbeHlsAsync verified remote M3U8"
        $rwM3u8 = $hc.GetStringAsync($hlsUrl).GetAwaiter().GetResult()
        Assert-True ($rwM3u8 -match 'http://127\.0\.0\.1:\d+/hls/[a-f0-9]+/seg\?u=') "M3U8 playlist rewritten to localhost proxy segment URL"
        $segLine = ($rwM3u8 -split "`n" | Where-Object { $_ -match '^http://' } | Select-Object -First 1).Trim()
        $segGot = $hc.GetByteArrayAsync($segLine).GetAwaiter().GetResult()
        Assert-True ([System.Text.Encoding]::ASCII.GetString($segGot) -eq 'MOCK_MPEG_TS_SEGMENT_BYTES_OK') "Proxied HLS segment served intact from mock upstream"

        # ExternalPlayerService.BuildArguments check
        $potArgs = [QuarkBoxNative.ExternalPlayerService]::BuildArguments('C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe', $u1, '复仇者联盟4：终局之战', $dlPath)
        Assert-True ($potArgs.StartsWith("`"$u1`"") -and $potArgs.Contains('/title="复仇者联盟4：终局之战"') -and $potArgs.Contains("/sub=`"$dlPath`"")) "PotPlayer CLI args place URL first followed by /title and /sub"
    } finally {
        try { $mockListener.Stop() } catch {}
        try { $psMock.Dispose(); $rs.Close() } catch {}
    }

    # === 3. Movie Collections: Fullmetal Alchemist 4 Movies Merge + No False Positives ===
    $colList = New-Object 'System.Collections.Generic.List[QuarkBoxNative.MediaItem]'
    foreach ($pair in @(
        @('fm1', '钢之炼金术师：香巴拉的征服者', '2005'),
        @('fm2', '钢之炼金术师：叹息之丘的圣星', '2011'),
        @('fm3', '钢之炼金术师 完结篇 复仇者斯卡', '2022'),
        @('fm4', '钢之炼金术师 完结篇 最后的炼成', '2022'),
        @('bm1', '黑镜：圣诞特别篇', '2014'),
        @('bm2', '黑镜：潘达斯奈基', '2018'),
        @('fp1', '超级 战舰', '2012'),
        @('fp2', '超级 英雄', '2015')
    )) {
        $m = New-Object QuarkBoxNative.MediaItem
        $m.Id = $pair[0]; $m.Kind = 'movie'; $m.Title = $pair[1]; $m.Year = [int]$pair[2]
        $colList.Add($m)
    }
    $entries = [QuarkBoxNative.MediaParser]::BuildLibraryDisplayEntries($colList, $true, 'title')
    $cols = @($entries | Where-Object { $_.IsCollection })
    $singles = @($entries | Where-Object { -not $_.IsCollection })
    $fmCol = @($cols | Where-Object { $_.Collection.Title -match '钢之炼金术师' })
    Assert-True ($fmCol.Count -eq 1 -and $fmCol[0].Collection.Items.Count -eq 4) "All 4 Fullmetal Alchemist movies grouped into 1 collection (count=$($fmCol[0].Collection.Items.Count))"
    Assert-True (@($cols | Where-Object { $_.Collection.Title -match '黑镜' }).Count -eq 1) "Black Mirror movies grouped cleanly"
    Assert-True ($singles.Count -eq 2) "Unrelated 2-char space-separated movies ('超级 战舰', '超级 英雄') stayed separate ($($singles.Count))"

    # === 4. Corner Bracket Hygiene & Avengers 4 (2019 vs 2026) Live Scrape ===
    $avEntry = New-Object QuarkBoxNative.QuarkFileEntry
    $avEntry.Fid = 'av_q1'; $avEntry.Name = '复联4：终局之战「亓雨限定版」.mp4'; $avEntry.Path = '/电影/复联4：终局之战「亓雨限定版」.mp4'; $avEntry.Size = 2000MB; $avEntry.Provider = 'quark'
    $avList = New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'; $avList.Add($avEntry)
    $avGrouped = [QuarkBoxNative.MediaParser]::GroupMediaWithIntent($avList, (New-Object 'System.Collections.Generic.List[QuarkBoxNative.QuarkFileEntry]'), '电影', $true)
    Assert-True ($avGrouped.Items.Count -eq 1 -and -not $avGrouped.Items[0].Title.Contains('亓雨')) "Cleaned corner bracket edition from '复联4：终局之战「亓雨限定版」.mp4' -> '$($avGrouped.Items[0].Title)'"

    $metaSvc = New-Object QuarkBoxNative.MetadataService($store)
    $okAv = $metaSvc.MatchAndApplyAsync($avGrouped.Items[0], [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-True ($okAv -and $avGrouped.Items[0].Meta -ne $null) "Live match succeeded for '$($avGrouped.Items[0].Title)' -> '$($avGrouped.Items[0].Meta.Title)' ($($avGrouped.Items[0].Meta.Year), src=$($avGrouped.Items[0].Meta.Source))"
    Assert-True ($avGrouped.Items[0].Meta.Year -eq 2019) "Avengers Endgame matched canonical release year 2019 (got $($avGrouped.Items[0].Meta.Year))"

    Write-Host "`nALL LIVE FIX ASSERTIONS PASSED!"
} finally {
    try { Remove-Item -Recurse -Force $tmpRoot -ErrorAction SilentlyContinue } catch {}
}
