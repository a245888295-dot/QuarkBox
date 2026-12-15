using System;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Windows;

namespace QuarkBoxNative
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            // Enable modern TLS 1.2 + optional TLS 1.3 for Quark & GitHub HTTPS APIs
            // Separate assignments so Win10 / .NET 4.x builds without TLS 1.3 never discard TLS 1.2 or connection limits
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; } catch { }
            try { ServicePointManager.DefaultConnectionLimit = 16; } catch { }

            var store = new AppStore();

            // Optional CLI self-test mode: QuarkBox.exe --selftest
            if (Array.IndexOf(args, "--selftest") >= 0)
            {
                string mpvDll = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libmpv-2.dll");
                Console.WriteLine("QuarkBox Native SelfTest OK");
                Console.WriteLine("DataDir: " + store.DataDir);
                Console.WriteLine("LibraryItems: " + store.Library.Count);
                Console.WriteLine("HasCookie: " + (!string.IsNullOrEmpty(store.Config.Cookies)));
                Console.WriteLine("libmpv-2.dll: " + File.Exists(mpvDll));
                // Test QR encoding
                var mat = QrCodeEncoder.EncodeMatrix("https://su.quark.cn/4_eMHBJ?token=test-1234-5678&client_id=532&ssb=weblogin&uc_param_str=&uc_biz_str=S%3Acustom%7COPT%3ASAREA%400");
                Console.WriteLine("QrMatrix: " + mat.GetLength(0) + "x" + mat.GetLength(1));
                return 0;
            }

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs ex)
            {
                store.Log("UI UnhandledException: " + ex.Exception);
                ex.Handled = true;
            };

            try
            {
                var win = new MainWindow(store);
                app.MainWindow = win;
                win.Show();
                return app.Run();
            }
            catch (Exception ex)
            {
                store.Log("FATAL: " + ex);
                MessageBox.Show("QuarkBox 启动异常：\n\n" + ex.Message, "QuarkBox", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
