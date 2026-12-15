using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;

namespace QuarkBoxNative
{
    public static class MpvApi
    {
        public const int MPV_FORMAT_STRING = 1;
        public const int MPV_FORMAT_FLAG = 3;
        public const int MPV_FORMAT_INT64 = 4;
        public const int MPV_FORMAT_DOUBLE = 5;

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr mpv_create();

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_initialize(IntPtr ctx);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void mpv_terminate_destroy(IntPtr ctx);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_set_option(IntPtr ctx, byte[] name, int format, ref long data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_set_option_string(IntPtr ctx, byte[] name, byte[] data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_set_property_string(IntPtr ctx, byte[] name, byte[] data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_set_property(IntPtr ctx, byte[] name, int format, ref double data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_set_property(IntPtr ctx, byte[] name, int format, ref long data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_set_property(IntPtr ctx, byte[] name, int format, ref int data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_get_property(IntPtr ctx, byte[] name, int format, out double data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_get_property(IntPtr ctx, byte[] name, int format, out long data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_get_property(IntPtr ctx, byte[] name, int format, out int data);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr mpv_get_property_string(IntPtr ctx, byte[] name);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void mpv_free(IntPtr ptr);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_command(IntPtr ctx, IntPtr[] args);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int mpv_command_async(IntPtr ctx, ulong replyUserdata, IntPtr[] args);

        [DllImport("libmpv-2.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr mpv_error_string(int error);

        public static byte[] Utf8Z(string s)
        {
            byte[] raw = Encoding.UTF8.GetBytes(s ?? "");
            byte[] z = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, z, 0, raw.Length);
            return z;
        }

        public static string PtrToUtf8(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        public static int Command(IntPtr ctx, bool asyncCall, params string[] args)
        {
            if (ctx == IntPtr.Zero) return -1;
            var ptrs = new IntPtr[args.Length + 1];
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    byte[] z = Utf8Z(args[i]);
                    IntPtr p = Marshal.AllocHGlobal(z.Length);
                    Marshal.Copy(z, 0, p, z.Length);
                    ptrs[i] = p;
                }
                ptrs[args.Length] = IntPtr.Zero;
                return asyncCall ? mpv_command_async(ctx, 0, ptrs) : mpv_command(ctx, ptrs);
            }
            finally
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (ptrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(ptrs[i]);
                }
            }
        }
    }

    /// <summary>
    /// Native Win32 HWND host embedding libmpv GPU hardware-accelerated video inside WPF.
    /// </summary>
    public class MpvVideoHost : HwndHost
    {
        private const int WS_CHILD = 0x40000000;
        private const int WS_VISIBLE = 0x10000000;
        private const int WS_CLIPCHILDREN = 0x02000000;
        private const int WS_CLIPSIBLINGS = 0x04000000;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(
            int exStyle, string className, string windowName, int style,
            int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmAssociateContext(IntPtr hWnd, IntPtr hIMC);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        private IntPtr _hwnd = IntPtr.Zero;
        private IntPtr _mpv = IntPtr.Zero;
        private readonly AppStore _store;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private bool _initialized;

        public event Action Ready;
        public string InitError { get; private set; }

        public MpvVideoHost(AppStore store)
        {
            _store = store;
            InitError = "";
        }

        public bool IsReady { get { return _initialized && _mpv != IntPtr.Zero; } }

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            _hwnd = CreateWindowEx(
                0, "static", "",
                WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
                0, 0, Math.Max(1, (int)ActualWidth), Math.Max(1, (int)ActualHeight),
                hwndParent.Handle, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);

            try { ImmAssociateContext(_hwnd, IntPtr.Zero); } catch { }
            InitMpv();
            return new HandleRef(this, _hwnd);
        }

        private void InitMpv()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dllPath = Path.Combine(baseDir, "libmpv-2.dll");
                if (File.Exists(dllPath)) LoadLibrary(dllPath);

                _mpv = MpvApi.mpv_create();
                if (_mpv == IntPtr.Zero)
                {
                    InitError = "无法初始化 libmpv 视频引擎";
                    return;
                }

                long wid = _hwnd.ToInt64();
                // Try gpu-next (libplacebo: Dolby Vision P5/P8/P7-RPU tone mapping & HDR) first,
                // cleanly falling back to standard gpu if an older graphics driver rejects gpu-next.
                bool initOk = ConfigureAndInitializeMpv(wid, true);
                if (!initOk)
                {
                    _mpv = MpvApi.mpv_create();
                    if (_mpv != IntPtr.Zero)
                        initOk = ConfigureAndInitializeMpv(wid, false);
                }
                if (!initOk)
                {
                    return;
                }

                _initialized = true;
                var r = Ready;
                if (r != null) r();
            }
            catch (Exception ex)
            {
                InitError = "加载视频引擎异常：" + ex.Message;
                _store.Log(InitError);
            }
        }

        private bool ConfigureAndInitializeMpv(long wid, bool tryGpuNext)
        {
            MpvApi.mpv_set_option(_mpv, MpvApi.Utf8Z("wid"), MpvApi.MPV_FORMAT_INT64, ref wid);
            SetOpt("vo", tryGpuNext ? "gpu-next" : "gpu");
            SetOpt("hwdec", "auto-safe");
            SetOpt("tone-mapping", "auto");
            SetOpt("hdr-compute-peak", "yes");
            if (tryGpuNext) SetOpt("target-colorspace-hint", "yes");
            SetOpt("keep-open", "yes");
            SetOpt("idle", "yes");
            SetOpt("osc", "no");
            SetOpt("osd-level", "0");
            SetOpt("input-default-bindings", "no");
            SetOpt("input-vo-keyboard", "no");
            SetOpt("cursor-autohide", "no");
            SetOpt("force-window", "no");

            // Network & streaming optimization for 4K Quark / 115 CDN
            SetOpt("user-agent", QuarkClient.WEB_UA);
            SetOpt("referrer", "https://pan.quark.cn/");
            SetOpt("cache", "yes");
            SetOpt("demuxer-max-bytes", "512MiB");
            SetOpt("demuxer-max-back-bytes", "64MiB");
            SetOpt("demuxer-readahead-secs", "240");
            SetOpt("cache-secs", "240");
            SetOpt("cache-pause-wait", "3");
            SetOpt("network-timeout", "45");
            SetOpt("stream-lavf-o", "reconnect=1,reconnect_streamed=1,reconnect_delay_max=5");
            SetOpt("tls-verify", "no");

            // Native libass + PGS embedded & external Chinese subtitle rendering
            SetOpt("sub-auto", "no");
            SetOpt("sub-visibility", "yes");
            SetOpt("secondary-sid", "no");
            SetOpt("embeddedfonts", "yes");
            SetOpt("sub-fix-timing", "yes");
            SetOpt("sub-ass-override", "no");
            SetOpt("sub-font", "Microsoft YaHei UI");
            SetOpt("sub-font-size", "46");
            SetOpt("sub-bold", "yes");
            SetOpt("sub-back-color", "#00000000");
            SetOpt("sub-border-style", "outline-and-shadow");
            SetOpt("sub-border-size", "2.0");
            SetOpt("sub-border-color", "#CC000000");
            SetOpt("sub-shadow-offset", "1.0");
            SetOpt("sub-shadow-color", "#80000000");
            SetOpt("sub-margin-y", "48");
            SetOpt("sub-codepage", "gb18030");
            SetOpt("slang", "zh,chi,chs,cht,sc,tc,zho,cmn,en,eng");
            SetOpt("alang", "zh,chi,cmn,en,eng");
            SetOpt("audio-channels", _store != null ? _store.GetPrefStr("audioChannels", "auto-safe") : "auto-safe");
            SetOpt("reset-on-next-file", "aid");

            int err = MpvApi.mpv_initialize(_mpv);
            if (err < 0)
            {
                string errStr = MpvApi.PtrToUtf8(MpvApi.mpv_error_string(err));
                _store.Log("libmpv init (" + (tryGpuNext ? "gpu-next" : "gpu") + ") failed: " + errStr);
                if (!tryGpuNext) InitError = "libmpv 启动失败：" + errStr;
                MpvApi.mpv_terminate_destroy(_mpv);
                _mpv = IntPtr.Zero;
                return false;
            }
            return true;
        }

        private void SetOpt(string name, string val)
        {
            if (_mpv == IntPtr.Zero) return;
            MpvApi.mpv_set_option_string(_mpv, MpvApi.Utf8Z(name), MpvApi.Utf8Z(val));
        }

        public void SetCookieHeaders(string cookie, string referer = "https://pan.quark.cn/", string origin = "https://pan.quark.cn", string userAgent = null)
        {
            if (!IsReady) return;
            MpvApi.Command(_mpv, false, "change-list", "http-header-fields", "clr", "");
            if (!string.IsNullOrEmpty(cookie))
                MpvApi.Command(_mpv, false, "change-list", "http-header-fields", "append", "Cookie: " + cookie);
            if (!string.IsNullOrEmpty(origin))
                MpvApi.Command(_mpv, false, "change-list", "http-header-fields", "append", "Origin: " + origin);
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("referrer"), MpvApi.Utf8Z(referer ?? ""));
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("user-agent"), MpvApi.Utf8Z(string.IsNullOrEmpty(userAgent) ? QuarkClient.WEB_UA : userAgent));
        }

        public void LoadMedia(string url, double startSeconds = 0)
        {
            if (!IsReady || string.IsNullOrEmpty(url)) return;
            ResetAudioTrack();
            if (startSeconds > 2)
            {
                string opt = "start=" + startSeconds.ToString("0.00", CultureInfo.InvariantCulture);
                // libmpv v2 loadfile: loadfile <url> <flags> <index> <options>
                int res = MpvApi.Command(_mpv, true, "loadfile", url, "replace", "-1", opt);
                if (res < 0)
                {
                    // Fallback for older 3-arg syntax
                    MpvApi.Command(_mpv, true, "loadfile", url, "replace", opt);
                }
            }
            else
            {
                MpvApi.Command(_mpv, true, "loadfile", url, "replace");
            }
            SetPaused(false);
        }

        public void StopPlayback()
        {
            if (!IsReady) return;
            MpvApi.Command(_mpv, false, "stop");
        }

        public bool CaptureRawVideoFrame(string outputPath)
        {
            if (!IsReady || string.IsNullOrEmpty(outputPath)) return false;
            try
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(outputPath)) File.Delete(outputPath);
                int rc = MpvApi.Command(_mpv, false, "screenshot-to-file", outputPath, "video");
                return rc >= 0 && File.Exists(outputPath);
            }
            catch
            {
                return false;
            }
        }

        public void RemoveExternalSubtitles()
        {
            if (!IsReady) return;
            var exts = GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "sub" && t.External; });
            foreach (var t in exts)
            {
                MpvApi.Command(_mpv, false, "sub-remove", t.Id.ToString(CultureInfo.InvariantCulture));
            }
        }

        public void AddSubtitle(string localFilePath, bool select = true)
        {
            if (!IsReady || string.IsNullOrEmpty(localFilePath) || !File.Exists(localFilePath)) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("secondary-sid"), MpvApi.Utf8Z("no"));
            // Avoid stacking duplicate external subtitle tracks if already attached to current stream
            var existing = GetTracks().Find(delegate(MpvTrackInfo t)
            {
                return t.Type == "sub" && t.External &&
                       string.Equals(t.ExternalFilename, localFilePath, StringComparison.OrdinalIgnoreCase);
            });
            if (existing != null)
            {
                if (select)
                {
                    SetSubTrack(existing.Id);
                    SetSubVisible(true);
                }
                return;
            }
            MpvApi.Command(_mpv, false, "sub-add", localFilePath, select ? "select" : "auto");
            if (select)
            {
                MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("secondary-sid"), MpvApi.Utf8Z("no"));
                SetSubVisible(true);
            }
        }

        public void SetSubTrack(int id)
        {
            if (!IsReady) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("secondary-sid"), MpvApi.Utf8Z("no"));
            if (id <= 0)
            {
                MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("sid"), MpvApi.Utf8Z("no"));
            }
            else
            {
                MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("sid"), MpvApi.Utf8Z(id.ToString(CultureInfo.InvariantCulture)));
                SetSubVisible(true);
            }
        }

        public void SetSubVisible(bool visible)
        {
            if (!IsReady) return;
            int flag = visible ? 1 : 0;
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("sub-visibility"), MpvApi.MPV_FORMAT_FLAG, ref flag);
        }

        public void SetAudioTrack(int id)
        {
            if (!IsReady || id <= 0) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("aid"), MpvApi.Utf8Z(id.ToString(CultureInfo.InvariantCulture)));
        }

        public void ResetAudioTrack()
        {
            if (!IsReady) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("aid"), MpvApi.Utf8Z("auto"));
        }

        public void SetAudioChannels(string channels)
        {
            if (!IsReady || string.IsNullOrEmpty(channels)) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("audio-channels"), MpvApi.Utf8Z(channels));
        }

        public void SetSubScale(double scale)
        {
            if (!IsReady) return;
            double clamped = Math.Max(0.5, Math.Min(2.5, scale));
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("sub-scale"), MpvApi.MPV_FORMAT_DOUBLE, ref clamped);
        }

        public void SetSubDelay(double delaySec)
        {
            if (!IsReady) return;
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("sub-delay"), MpvApi.MPV_FORMAT_DOUBLE, ref delaySec);
        }

        internal static double ClampSubPos(double pos)
        {
            return double.IsNaN(pos) ? 100.0 : Math.Max(5.0, Math.Min(100.0, pos));
        }

        public void SetSubPos(double pos)
        {
            if (!IsReady) return;
            double clamped = ClampSubPos(pos);
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("sub-pos"), MpvApi.MPV_FORMAT_DOUBLE, ref clamped);
        }

        internal static string NormalizeSubAlignX(string align)
        {
            string value = (align ?? "").Trim();
            if (string.Equals(value, "left", StringComparison.OrdinalIgnoreCase)) return "left";
            if (string.Equals(value, "right", StringComparison.OrdinalIgnoreCase)) return "right";
            return "center";
        }

        public void SetSubAlignX(string align)
        {
            if (!IsReady) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("sub-align-x"), MpvApi.Utf8Z(NormalizeSubAlignX(align)));
        }

        public void SetSubMarginX(int px)
        {
            if (!IsReady) return;
            long clamped = Math.Max(0, Math.Min(300, px));
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("sub-margin-x"), MpvApi.MPV_FORMAT_INT64, ref clamped);
        }

        public void SetSubAssOverride(string mode)
        {
            if (!IsReady) return;
            string val = string.Equals(mode, "force", StringComparison.OrdinalIgnoreCase) ? "force" : "no";
            SetPropStr("sub-ass-override", val);
        }

        private void SetPropStr(string name, string val)
        {
            if (!IsReady) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z(name), MpvApi.Utf8Z(val ?? ""));
        }

        public void SetPaused(bool paused)
        {
            if (!IsReady) return;
            int flag = paused ? 1 : 0;
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("pause"), MpvApi.MPV_FORMAT_FLAG, ref flag);
        }

        public void TogglePause()
        {
            if (!IsReady) return;
            SetPaused(!GetPaused());
        }

        public void SeekAbsolute(double seconds)
        {
            if (!IsReady) return;
            if (seconds < 0) seconds = 0;
            MpvApi.Command(_mpv, true, "seek", seconds.ToString("0.00", CultureInfo.InvariantCulture), "absolute");
        }

        public void SeekRelative(double deltaSeconds)
        {
            if (!IsReady) return;
            MpvApi.Command(_mpv, true, "seek", deltaSeconds.ToString("0.00", CultureInfo.InvariantCulture), "relative");
        }

        public void SetVolume(double vol0To100)
        {
            if (!IsReady) return;
            double v = Math.Max(0, Math.Min(130, vol0To100));
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("volume"), MpvApi.MPV_FORMAT_DOUBLE, ref v);
        }

        public void SetMute(bool muted)
        {
            if (!IsReady) return;
            int flag = muted ? 1 : 0;
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("mute"), MpvApi.MPV_FORMAT_FLAG, ref flag);
        }

        public void SetSpeed(double speed)
        {
            if (!IsReady) return;
            double s = Math.Max(0.25, Math.Min(3.0, speed));
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z("speed"), MpvApi.MPV_FORMAT_DOUBLE, ref s);
        }

        public void SetBrightness(double val) { SetDouble("brightness", Math.Max(-100, Math.Min(100, val))); }
        public void SetContrast(double val) { SetDouble("contrast", Math.Max(-100, Math.Min(100, val))); }
        public void SetSaturation(double val) { SetDouble("saturation", Math.Max(-100, Math.Min(100, val))); }
        public void SetGamma(double val) { SetDouble("gamma", Math.Max(-100, Math.Min(100, val))); }

        public void SetAspectMode(string mode)
        {
            if (!IsReady) return;
            string m = (mode ?? "auto").ToLowerInvariant();
            if (m == "fill")
            {
                MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("video-aspect-override"), MpvApi.Utf8Z("-1"));
                SetDouble("panscan", 1.0);
            }
            else if (m == "16:9" || m == "4:3" || m == "21:9")
            {
                MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("video-aspect-override"), MpvApi.Utf8Z(m));
                SetDouble("panscan", 0.0);
            }
            else
            {
                MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("video-aspect-override"), MpvApi.Utf8Z("-1"));
                SetDouble("panscan", 0.0);
            }
        }

        public void SetHwdec(bool enabled)
        {
            if (!IsReady) return;
            MpvApi.mpv_set_property_string(_mpv, MpvApi.Utf8Z("hwdec"), MpvApi.Utf8Z(enabled ? "auto-safe" : "no"));
        }

        public void SetDouble(string prop, double val)
        {
            if (!IsReady) return;
            double v = val;
            MpvApi.mpv_set_property(_mpv, MpvApi.Utf8Z(prop), MpvApi.MPV_FORMAT_DOUBLE, ref v);
        }

        public double GetDouble(string prop, double fallback = 0)
        {
            if (!IsReady) return fallback;
            double v;
            if (MpvApi.mpv_get_property(_mpv, MpvApi.Utf8Z(prop), MpvApi.MPV_FORMAT_DOUBLE, out v) >= 0 && !double.IsNaN(v))
                return v;
            return fallback;
        }

        public long GetInt64(string prop, long fallback = 0)
        {
            if (!IsReady) return fallback;
            long v;
            if (MpvApi.mpv_get_property(_mpv, MpvApi.Utf8Z(prop), MpvApi.MPV_FORMAT_INT64, out v) >= 0)
                return v;
            return fallback;
        }

        public bool GetFlag(string prop, bool fallback = false)
        {
            if (!IsReady) return fallback;
            int v;
            if (MpvApi.mpv_get_property(_mpv, MpvApi.Utf8Z(prop), MpvApi.MPV_FORMAT_FLAG, out v) >= 0)
                return v != 0;
            return fallback;
        }

        public string GetString(string prop)
        {
            if (!IsReady) return null;
            IntPtr ptr = MpvApi.mpv_get_property_string(_mpv, MpvApi.Utf8Z(prop));
            if (ptr == IntPtr.Zero) return null;
            try { return MpvApi.PtrToUtf8(ptr); }
            finally { MpvApi.mpv_free(ptr); }
        }

        public bool GetPaused() { return GetFlag("pause", false); }
        public double GetTimePos() { return GetDouble("time-pos", 0); }
        public double GetDuration() { return GetDouble("duration", 0); }
        public double GetCacheEnd() { return GetDouble("demuxer-cache-time", 0); }
        public bool IsBuffering() { return GetFlag("paused-for-cache", false) || GetFlag("core-idle", false) && !GetPaused() && GetDuration() <= 0; }
        public bool IsEofReached() { return GetFlag("eof-reached", false); }

        public List<MpvTrackInfo> GetTracks()
        {
            var result = new List<MpvTrackInfo>();
            string raw = GetString("track-list");
            if (string.IsNullOrWhiteSpace(raw)) return result;
            try
            {
                var arr = _json.DeserializeObject(raw) as object[];
                if (arr == null) return result;
                foreach (var obj in arr)
                {
                    var d = obj as Dictionary<string, object>;
                    if (d == null) continue;
                    result.Add(new MpvTrackInfo
                    {
                        Id = JsonHelper.Int(d, "id"),
                        Type = JsonHelper.Str(d, "type"),
                        Title = JsonHelper.Str(d, "title"),
                        Lang = JsonHelper.Str(d, "lang"),
                        Codec = JsonHelper.Str(d, "codec"),
                        Selected = JsonHelper.Bool(d, "selected"),
                        External = JsonHelper.Bool(d, "external"),
                        ExternalFilename = JsonHelper.Str(d, "external-filename")
                    });
                }
            }
            catch { }
            return result;
        }

        public void Shutdown()
        {
            if (_mpv != IntPtr.Zero)
            {
                try { MpvApi.mpv_terminate_destroy(_mpv); } catch { }
                _mpv = IntPtr.Zero;
                _initialized = false;
            }
        }

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
            Shutdown();
            if (_hwnd != IntPtr.Zero)
            {
                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }
        }
    }
}
