using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace QuarkBoxNative
{
    public class ExternalPlayerOption
    {
        public string Name = "";
        public string Path = "";
    }

    public static class ExternalPlayerService
    {
        public static List<ExternalPlayerOption> DetectInstalledPlayers()
        {
            var found = new List<ExternalPlayerOption>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string, string> addIfExists = delegate(string label, string exePath)
            {
                if (string.IsNullOrWhiteSpace(exePath)) return;
                try
                {
                    string full = Path.GetFullPath(exePath.Trim('"', ' '));
                    if (File.Exists(full) && seen.Add(full))
                        found.Add(new ExternalPlayerOption { Name = label, Path = full });
                }
                catch { }
            };

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            // 1. PotPlayer (registry + standard folders)
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\DAUM\PotPlayer64"))
                {
                    if (k != null) addIfExists("PotPlayer (64位)", Convert.ToString(k.GetValue("ProgramPath")));
                }
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\DAUM\PotPlayerMini"))
                {
                    if (k != null) addIfExists("PotPlayer", Convert.ToString(k.GetValue("ProgramPath")));
                }
            }
            catch { }

            string[] potDirs = new[]
            {
                Path.Combine(pf, "DAUM", "PotPlayer"),
                Path.Combine(pf86, "DAUM", "PotPlayer"),
                Path.Combine(localApp, "Programs", "PotPlayer"),
                @"C:\Program Files\DAUM\PotPlayer",
                @"C:\Program Files (x86)\DAUM\PotPlayer"
            };
            foreach (var d in potDirs)
            {
                addIfExists("PotPlayer (64位)", Path.Combine(d, "PotPlayerMini64.exe"));
                addIfExists("PotPlayer", Path.Combine(d, "PotPlayerMini.exe"));
                addIfExists("PotPlayer (64位)", Path.Combine(d, "PotPlayer64.exe"));
            }

            // 2. VLC
            addIfExists("VLC Media Player", Path.Combine(pf, "VideoLAN", "VLC", "vlc.exe"));
            addIfExists("VLC Media Player (x86)", Path.Combine(pf86, "VideoLAN", "VLC", "vlc.exe"));

            // 3. mpv
            addIfExists("mpv", Path.Combine(pf, "mpv", "mpv.exe"));
            addIfExists("mpv", Path.Combine(localApp, "Programs", "mpv", "mpv.exe"));

            // 4. MPC-HC / MPC-BE
            addIfExists("MPC-HC", Path.Combine(pf, "MPC-HC", "mpc-hc64.exe"));
            addIfExists("MPC-BE", Path.Combine(pf, "MPC-BE x64", "mpc-be64.exe"));
            addIfExists("MPC-HC", Path.Combine(pf86, "K-Lite Codec Pack", "MPC-HC64", "mpc-hc64.exe"));

            return found;
        }

        public static string BuildArguments(string playerExe, string streamUrl, string title, string localSubtitlePath = "")
        {
            string exeName = string.IsNullOrEmpty(playerExe) ? "" : Path.GetFileName(playerExe).ToLowerInvariant();
            string qUrl = "\"" + (streamUrl ?? "").Replace("\"", "") + "\"";
            string safeTitle = (title ?? "").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ").Replace("\\", "-").Trim();
            string safeSub = string.IsNullOrEmpty(localSubtitlePath) ? "" : localSubtitlePath.Replace("\"", "");

            if (exeName.Contains("potplayer"))
            {
                string args = qUrl;
                if (!string.IsNullOrEmpty(safeTitle)) args += " /title=\"" + safeTitle + "\"";
                if (!string.IsNullOrEmpty(safeSub)) args += " /sub=\"" + safeSub + "\"";
                return args;
            }
            if (exeName.Contains("vlc"))
            {
                string args = qUrl;
                if (!string.IsNullOrEmpty(safeTitle)) args += " --meta-title=\"" + safeTitle + "\"";
                if (!string.IsNullOrEmpty(safeSub)) args += " --sub-file=\"" + safeSub + "\"";
                return args;
            }
            if (exeName.Contains("mpv"))
            {
                string args = qUrl;
                if (!string.IsNullOrEmpty(safeTitle)) args += " --force-media-title=\"" + safeTitle + "\"";
                if (!string.IsNullOrEmpty(safeSub)) args += " --sub-file=\"" + safeSub + "\"";
                return args;
            }
            if (exeName.Contains("mpc"))
            {
                string args = qUrl;
                if (!string.IsNullOrEmpty(safeSub)) args += " /sub \"" + safeSub + "\"";
                return args;
            }
            return qUrl;
        }

        public static string ResolvePlayerExe(AppStore store)
        {
            string custom = store != null && store.Config != null ? (store.Config.ExternalPlayerPath ?? "").Trim('"', ' ') : "";
            if (!string.IsNullOrEmpty(custom) && File.Exists(custom)) return custom;
            var list = DetectInstalledPlayers();
            return list.Count > 0 ? list[0].Path : "";
        }

        private static bool IsRawVariant(VideoVariant v)
        {
            if (v == null) return false;
            string r = (v.Resolution ?? "").ToLowerInvariant();
            string fmt = (v.Format ?? "").ToLowerInvariant();
            return r == "raw" || r == "original" || fmt == "direct";
        }

        private static VideoVariant PickBestHlsVariant(PlayStreamInfo info)
        {
            if (info == null || info.All == null) return null;
            foreach (var v in info.All)
            {
                if (string.Equals(v.Format, "fmp4", StringComparison.OrdinalIgnoreCase)) continue;
                if (!IsRawVariant(v) && !string.IsNullOrEmpty(v.Url)) return v;
            }
            return null;
        }

        public static async Task<Tuple<bool, string>> LaunchExternalAsync(
            AppStore store,
            QuarkClient quark,
            Netdisk115Client net115,
            MediaItem item,
            MediaFile file,
            string explicitExe = "",
            BaiduClient baidu = null)
        {
            if (item == null || file == null)
                return Tuple.Create(false, "未选择可播放的文件");

            if (store != null)
                LocalStreamProxy.Instance.Logger = store.Log;

            string playerExe = (!string.IsNullOrEmpty(explicitExe) && File.Exists(explicitExe))
                ? explicitExe
                : ResolvePlayerExe(store);
            if (string.IsNullOrEmpty(playerExe))
                return Tuple.Create(false, "未检测到 PotPlayer / VLC / mpv，请在「设置」中指定外部播放器路径");

            try
            {
                bool is115 = string.Equals(file.Provider, "115", StringComparison.OrdinalIgnoreCase);
                bool isBaidu = string.Equals(file.Provider, "baidu", StringComparison.OrdinalIgnoreCase);
                string ext = !string.IsNullOrEmpty(file.Ext) ? file.Ext : "mkv";
                string launchedProxyUrl = "";
                string modeLabel = "原画加速";
                string lastErr = "";
                bool isTranscodeStream = false;

                if (isBaidu && baidu != null)
                {
                    string bdPath = !string.IsNullOrEmpty(file.Path) ? file.Path : file.PickCode;
                    PlayStreamInfo info = null;
                    try
                    {
                        info = await baidu.GetPlayStreamAsync(file.Fid, bdPath, "auto", true).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        lastErr = ex.Message;
                        if (store != null) store.Log("ExternalPlayer Baidu stream error: " + ex.Message);
                    }
                    if (info != null && info.All != null)
                    {
                        VideoVariant rawVar = info.All.Find(IsRawVariant);
                        if (rawVar != null && !string.IsNullOrEmpty(rawVar.Url))
                        {
                            string ck = !string.IsNullOrEmpty(rawVar.Cookie) ? rawVar.Cookie : baidu.Cookie;
                            string ua = !string.IsNullOrEmpty(rawVar.UserAgent) ? rawVar.UserAgent : BaiduClient.UA_BAIDU_DOWNLOAD;
                            string rf = !string.IsNullOrEmpty(rawVar.Referer) ? rawVar.Referer : BaiduClient.REFERER_BAIDU;
                            long sz = rawVar.Size > 0 ? rawVar.Size : file.Size;
                            Func<CancellationToken, Task<string>> refreshBaidu = async delegate(CancellationToken ct)
                            {
                                try
                                {
                                    var r = await baidu.GetPlayStreamAsync(file.Fid, bdPath, "original", true, ct).ConfigureAwait(false);
                                    if (r == null || r.All == null) return null;
                                    var v = r.All.Find(IsRawVariant);
                                    return v != null ? v.Url : null;
                                }
                                catch { return null; }
                            };
                            Func<CancellationToken, Task<Tuple<string, string>>> refreshAuthBaidu = async delegate(CancellationToken ct)
                            {
                                try
                                {
                                    var r = await baidu.GetPlayStreamAsync(file.Fid, bdPath, "original", true, ct).ConfigureAwait(false);
                                    if (r == null || r.All == null) return null;
                                    var v = r.All.Find(IsRawVariant);
                                    if (v == null || string.IsNullOrEmpty(v.Url)) return null;
                                    return Tuple.Create(v.Url, !string.IsNullOrEmpty(v.Cookie) ? v.Cookie : baidu.Cookie);
                                }
                                catch { return null; }
                            };
                            string candUrl = LocalStreamProxy.Instance.RegisterStream(rawVar.Url, ck, ua, rf, BaiduClient.ORIGIN_BAIDU, sz, ext, refreshBaidu, refreshAuthBaidu);
                            var pr = await LocalStreamProxy.Instance.ProbeStreamAsync(candUrl, CancellationToken.None).ConfigureAwait(false);
                            if (pr.Item1) launchedProxyUrl = candUrl;
                            else
                            {
                                LocalStreamProxy.Instance.UnregisterStream(candUrl);
                                lastErr = pr.Item2;
                                if (store != null) store.Log("ExternalPlayer Baidu raw probe failed: " + pr.Item2);
                            }
                        }
                        if (string.IsNullOrEmpty(launchedProxyUrl))
                        {
                            var hlsVar = PickBestHlsVariant(info);
                            if (hlsVar != null)
                            {
                                string ck = !string.IsNullOrEmpty(hlsVar.Cookie) ? hlsVar.Cookie : baidu.Cookie;
                                string ua = !string.IsNullOrEmpty(hlsVar.UserAgent) ? hlsVar.UserAgent : BaiduClient.UA_WEB;
                                string rf = !string.IsNullOrEmpty(hlsVar.Referer) ? hlsVar.Referer : BaiduClient.REFERER_BAIDU;
                                string hlsUrl = LocalStreamProxy.Instance.RegisterHlsStream(hlsVar.Url, ck, ua, rf, BaiduClient.ORIGIN_BAIDU);
                                var pr = await LocalStreamProxy.Instance.ProbeHlsAsync(hlsUrl, CancellationToken.None).ConfigureAwait(false);
                                if (pr.Item1)
                                {
                                    launchedProxyUrl = hlsUrl;
                                    modeLabel = hlsVar.DisplayLabel + " 代理流";
                                    isTranscodeStream = true;
                                }
                                else
                                {
                                    lastErr = pr.Item2;
                                }
                            }
                        }
                    }
                }
                else if (is115 && net115 != null)
                {
                    var info = await net115.GetPlayStreamAsync(file.Fid, "raw", true).ConfigureAwait(false);
                    VideoVariant rawVar = (info != null && info.All != null) ? info.All.Find(IsRawVariant) : null;
                    if (rawVar != null && !string.IsNullOrEmpty(rawVar.Url))
                    {
                        string ck = !string.IsNullOrEmpty(rawVar.Cookie) ? rawVar.Cookie : net115.Cookie;
                        string ua = !string.IsNullOrEmpty(rawVar.UserAgent) ? rawVar.UserAgent : Netdisk115Client.UA_115_BROWSER;
                        string rf = !string.IsNullOrEmpty(rawVar.Referer) ? rawVar.Referer : Netdisk115Client.REFERER_115;
                        long sz = rawVar.Size > 0 ? rawVar.Size : file.Size;
                        Func<CancellationToken, Task<string>> refresh115 = async delegate(CancellationToken ct)
                        {
                            var r = await net115.GetDownloadUrlWithCookieAsync(file.Fid, true, ct).ConfigureAwait(false);
                            return r != null ? r.Item1 : null;
                        };
                        Func<CancellationToken, Task<Tuple<string, string>>> refreshAuth115 = async delegate(CancellationToken ct)
                        {
                            var r = await net115.GetDownloadUrlWithCookieAsync(file.Fid, true, ct).ConfigureAwait(false);
                            return r;
                        };
                        string candUrl = LocalStreamProxy.Instance.RegisterStream(rawVar.Url, ck, ua, rf, Netdisk115Client.ORIGIN_115, sz, ext, refresh115, refreshAuth115);
                        var pr = await LocalStreamProxy.Instance.ProbeStreamAsync(candUrl, CancellationToken.None).ConfigureAwait(false);
                        if (pr.Item1)
                            launchedProxyUrl = candUrl;
                        else
                        {
                            LocalStreamProxy.Instance.UnregisterStream(candUrl);
                            lastErr = pr.Item2;
                            if (store != null) store.Log("ExternalPlayer 115 raw probe failed: " + pr.Item2);
                        }
                    }
                    if (string.IsNullOrEmpty(launchedProxyUrl))
                    {
                        var hlsVar = PickBestHlsVariant(info);
                        if (hlsVar != null)
                        {
                            string ck = !string.IsNullOrEmpty(hlsVar.Cookie) ? hlsVar.Cookie : net115.Cookie;
                            string ua = !string.IsNullOrEmpty(hlsVar.UserAgent) ? hlsVar.UserAgent : Netdisk115Client.UA_115_BROWSER;
                            string rf = !string.IsNullOrEmpty(hlsVar.Referer) ? hlsVar.Referer : Netdisk115Client.REFERER_115;
                            string hlsUrl = LocalStreamProxy.Instance.RegisterHlsStream(hlsVar.Url, ck, ua, rf, Netdisk115Client.ORIGIN_115);
                            var pr = await LocalStreamProxy.Instance.ProbeHlsAsync(hlsUrl, CancellationToken.None).ConfigureAwait(false);
                            if (pr.Item1)
                            {
                                launchedProxyUrl = hlsUrl;
                                modeLabel = hlsVar.DisplayLabel + " 代理流";
                                isTranscodeStream = true;
                            }
                            else
                            {
                                lastErr = pr.Item2;
                            }
                        }
                    }
                }
                else if (quark != null)
                {
                    // 1. Try fresh Quark raw direct URL first & verify initial bytes before launching PotPlayer
                    try
                    {
                        string dl = await quark.GetDownloadUrlAsync(file.Fid, true).ConfigureAwait(false);
                        if (!string.IsNullOrEmpty(dl))
                        {
                            long sz = file.Size;
                            Func<CancellationToken, Task<string>> refreshQuark = async delegate(CancellationToken ct)
                            {
                                return await quark.GetDownloadUrlAsync(file.Fid, true, ct).ConfigureAwait(false);
                            };
                            string candUrl = LocalStreamProxy.Instance.RegisterStream(
                                dl, quark.Cookie, QuarkClient.PC_CLIENT_UA, "https://pan.quark.cn/", "https://pan.quark.cn", sz, ext, refreshQuark);
                            var pr = await LocalStreamProxy.Instance.ProbeStreamAsync(candUrl, CancellationToken.None).ConfigureAwait(false);
                            if (pr.Item1)
                            {
                                launchedProxyUrl = candUrl;
                            }
                            else
                            {
                                LocalStreamProxy.Instance.UnregisterStream(candUrl);
                                lastErr = pr.Item2;
                                if (store != null) store.Log("ExternalPlayer Quark raw probe failed: " + pr.Item2);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        lastErr = ex.Message;
                        if (store != null) store.Log("ExternalPlayer Quark raw URL error: " + ex.Message);
                    }

                    // 2. Fallback to Quark 4K/2K/1080P HLS stream through LocalStreamProxy (injects Cookie + Referer!)
                    if (string.IsNullOrEmpty(launchedProxyUrl))
                    {
                        try
                        {
                            var info = await quark.GetTranscodeStreamAsync(file.Fid, "4k", true).ConfigureAwait(false);
                            var hlsVar = PickBestHlsVariant(info);
                            if (hlsVar != null)
                            {
                                string hlsUrl = LocalStreamProxy.Instance.RegisterHlsStream(
                                    hlsVar.Url,
                                    quark.Cookie,
                                    !string.IsNullOrEmpty(hlsVar.UserAgent) ? hlsVar.UserAgent : QuarkClient.WEB_UA,
                                    !string.IsNullOrEmpty(hlsVar.Referer) ? hlsVar.Referer : "https://pan.quark.cn/",
                                    "https://pan.quark.cn");
                                var pr = await LocalStreamProxy.Instance.ProbeHlsAsync(hlsUrl, CancellationToken.None).ConfigureAwait(false);
                                if (pr.Item1)
                                {
                                    launchedProxyUrl = hlsUrl;
                                    modeLabel = hlsVar.DisplayLabel + " 代理流";
                                    isTranscodeStream = true;
                                }
                                else
                                {
                                    lastErr = pr.Item2;
                                    if (store != null) store.Log("ExternalPlayer Quark HLS probe failed: " + pr.Item2);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            lastErr = ex.Message;
                        }
                    }
                }

                if (string.IsNullOrEmpty(launchedProxyUrl))
                    return Tuple.Create(false, "无法连接网盘视频流：" + (string.IsNullOrEmpty(lastErr) ? "请检查账号登录状态" : lastErr));

                // Download best-matched cloud folder subtitle, or fast-match online subtitle (2.5s cap)
                string localSubPath = "";
                if (item.Subtitles != null && item.Subtitles.Count > 0)
                {
                    bool isTv = item.Kind == "tv";
                    var bestSub = MediaParser.PickBestSubtitleForFile(item.Subtitles, file, isTv);
                    if (bestSub != null)
                    {
                        try
                        {
                            if (string.Equals(bestSub.Provider, "baidu", StringComparison.OrdinalIgnoreCase) && baidu != null)
                                localSubPath = await baidu.DownloadSubtitleToLocalAsync(bestSub).ConfigureAwait(false);
                            else if (string.Equals(bestSub.Provider, "115", StringComparison.OrdinalIgnoreCase) && net115 != null)
                                localSubPath = await net115.DownloadSubtitleToLocalAsync(bestSub).ConfigureAwait(false);
                            else
                                localSubPath = quark != null ? await quark.DownloadSubtitleToLocalAsync(bestSub).ConfigureAwait(false) : "";
                        }
                        catch { }
                    }
                }
                bool skipOnlineBecauseHardsub = HardsubDetector.HasExplicitHardsubFilename(file.Name)
                    || (store != null && store.GetPrefStr("hardsub:" + file.Fid, "") == "1");
                if (isTranscodeStream && !skipOnlineBecauseHardsub && string.IsNullOrEmpty(localSubPath) && store != null)
                {
                    try
                    {
                        using (var subCts = new CancellationTokenSource(2500))
                        {
                            var online = await OnlineSubtitleService.SearchAsync(item, file, net115, subCts.Token).ConfigureAwait(false);
                            if (online != null && online.Count > 0)
                                localSubPath = await OnlineSubtitleService.DownloadToLocalAsync(store, online[0], subCts.Token).ConfigureAwait(false);
                        }
                    }
                    catch { }
                }

                string displayTitle = (item.Kind == "tv" && file.Episode.HasValue)
                    ? (item.DisplayTitle + " - 第 " + file.Episode.Value + " 集")
                    : item.DisplayTitle;

                string args = BuildArguments(playerExe, launchedProxyUrl, displayTitle, localSubPath);
                if (store != null)
                    store.Log("LaunchExternal: exe=" + Path.GetFileName(playerExe) + ", mode=" + modeLabel + ", url=" + launchedProxyUrl);

                var psi = new ProcessStartInfo
                {
                    FileName = playerExe,
                    Arguments = args,
                    UseShellExecute = false
                };
                Process.Start(psi);
                return Tuple.Create(true, "已调起 " + Path.GetFileNameWithoutExtension(playerExe) + "（" + modeLabel + "）");
            }
            catch (Exception ex)
            {
                return Tuple.Create(false, "启动外部播放器失败：" + ex.Message);
            }
        }
    }
}
