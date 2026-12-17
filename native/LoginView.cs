using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QuarkBoxNative
{
    public class LoginView : Grid
    {
        private readonly QuarkClient _quark;
        private readonly Netdisk115Client _net115;
        private readonly BaiduClient _baidu;
        private readonly Action _onLoginSuccess;
        private readonly Action<string> _onCookieClick;

        private string _provider = "quark"; // "quark" | "115" | "baidu"
        private readonly Button _tabQuark;
        private readonly Button _tab115;
        private readonly Button _tabBaidu;
        private readonly TextBlock _cardTitle;
        private readonly TextBlock _cardSub;
        private readonly Image _qrImage;
        private readonly Border _qrOverlay;
        private readonly TextBlock _qrOverlayText;
        private readonly Button _qrRefreshBtn;
        private readonly TextBlock _statusText;
        private readonly TextBlock _countdownText;
        private readonly Ellipse _statusDot;
        private readonly TextBlock _errorBanner;

        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _secTimer;
        private QrSessionInfo _session;
        private Qr115SessionInfo _session115;
        private QrBaiduSessionInfo _sessionBaidu;
        private int _remainSec;
        private bool _polling;
        private bool _disposed;

        public LoginView(QuarkClient quark, string initialError, Action onLoginSuccess, Action<string> onCookieClick, Netdisk115Client net115 = null, BaiduClient baidu = null)
        {
            _quark = quark;
            _net115 = net115;
            _baidu = baidu;
            _onLoginSuccess = onLoginSuccess;
            _onCookieClick = onCookieClick;

            Background = new LinearGradientBrush(
                Color.FromRgb(7, 8, 13),
                Color.FromRgb(11, 13, 21),
                135);

            // Ambient warm glow top-left
            var glow1 = new Ellipse
            {
                Width = 620,
                Height = 620,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(-180, -220, 0, 0),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(Color.FromArgb(44, 245, 181, 71), Color.FromArgb(0, 245, 181, 71))
            };
            var glow2 = new Ellipse
            {
                Width = 580,
                Height = 580,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -180, -220),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(Color.FromArgb(34, 99, 130, 246), Color.FromArgb(0, 99, 130, 246))
            };
            Children.Add(glow1);
            Children.Add(glow2);

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var center = new Grid
            {
                MaxWidth = 1000,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(40)
            };
            center.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            center.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            center.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(385) });

            /* ---- Left editorial column ---- */
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 26) };
            brandRow.Children.Add(CinemaTheme.CreateLogo(40));
            var bName = new TextBlock { FontSize = 22, FontWeight = FontWeights.ExtraBold, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            bName.Inlines.Add(new System.Windows.Documents.Run("Quark") { Foreground = CinemaTheme.TextBrush });
            bName.Inlines.Add(new System.Windows.Documents.Run("Box") { Foreground = CinemaTheme.AccentBrush });
            brandRow.Children.Add(bName);
            left.Children.Add(brandRow);

            var h1 = new TextBlock
            {
                FontSize = 40,
                FontWeight = FontWeights.ExtraBold,
                LineHeight = 50,
                TextWrapping = TextWrapping.Wrap,
                Foreground = CinemaTheme.TextBrush,
                Margin = new Thickness(0, 0, 0, 16)
            };
            h1.Inlines.Add(new System.Windows.Documents.Run("连接夸克 / 115 / 百度网盘，\n开启你的"));
            h1.Inlines.Add(new System.Windows.Documents.Run("私人影院") { Foreground = CinemaTheme.AccentBrush });
            left.Children.Add(h1);

            left.Children.Add(new TextBlock
            {
                Text = "Windows 原生桌面影院客户端。同时支持夸克网盘、115 网盘与百度网盘直连，扫码登录一次，即可自动整理电影剧集、匹配精美海报墙并硬解播放 4K 原画与内嵌字幕。",
                FontSize = 14.5,
                LineHeight = 24,
                Foreground = CinemaTheme.MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 28)
            });

            left.Children.Add(BuildPillar("cloud", "原生直连网盘", "无需下载占硬盘，4K / 超清 / 高清自由无缝切换"));
            left.Children.Add(BuildPillar("sparkles", "智能海报墙", "自动识别剧集分季、匹配海报评分与演职员表"));
            left.Children.Add(BuildPillar("subtitles", "原生 libmpv 硬件解码", "完美渲染 ASS / SSA / SRT 字幕，支持拖拽加载与同步微调"));

            _errorBanner = new TextBlock
            {
                Text = initialError ?? "",
                FontSize = 13,
                Foreground = CinemaTheme.DangerBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 14, 0, 0),
                Visibility = string.IsNullOrEmpty(initialError) ? Visibility.Collapsed : Visibility.Visible
            };
            left.Children.Add(_errorBanner);

            Grid.SetColumn(left, 0);
            center.Children.Add(left);

            /* ---- Right QR Login Card ---- */
            var card = new Border
            {
                CornerRadius = new CornerRadius(22),
                Background = new LinearGradientBrush(
                    Color.FromRgb(22, 26, 40),
                    Color.FromRgb(14, 17, 27),
                    90),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(28, 30, 28, 22)
            };
            var cardStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

            // Provider tabs: 夸克网盘 | 115 网盘
            var tabWrap = new Border
            {
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 16),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var tabRow = new StackPanel { Orientation = Orientation.Horizontal };
            _tabQuark = new Button
            {
                Content = new TextBlock { Text = "夸克网盘", FontSize = 12.5, FontWeight = FontWeights.Bold },
                Height = 30,
                Padding = new Thickness(16, 0, 16, 0),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(15)
            };
            _tab115 = new Button
            {
                Content = new TextBlock { Text = "115 网盘", FontSize = 12.5, FontWeight = FontWeights.Bold },
                Height = 30,
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(4, 0, 0, 0),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(15)
            };
            _tabBaidu = new Button
            {
                Content = new TextBlock { Text = "百度网盘", FontSize = 12.5, FontWeight = FontWeights.Bold },
                Height = 30,
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(4, 0, 0, 0),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(15)
            };
            tabRow.Children.Add(_tabQuark);
            if (_net115 != null) tabRow.Children.Add(_tab115);
            if (_baidu != null) tabRow.Children.Add(_tabBaidu);
            tabWrap.Child = tabRow;
            cardStack.Children.Add(tabWrap);

            _cardTitle = new TextBlock
            {
                Text = "夸克扫码登录",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            cardStack.Children.Add(_cardTitle);

            _cardSub = new TextBlock
            {
                Text = "打开手机夸克 App，点击「扫一扫」确认登录",
                FontSize = 12.5,
                Foreground = CinemaTheme.MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 20)
            };
            cardStack.Children.Add(_cardSub);

            _tabQuark.Click += delegate { SwitchProvider("quark"); };
            _tab115.Click += delegate { SwitchProvider("115"); };
            _tabBaidu.Click += delegate { SwitchProvider("baidu"); };
            UpdateProviderTabUi();

            var qrFrame = new Border
            {
                Width = 228,
                Height = 228,
                CornerRadius = new CornerRadius(18),
                Background = Brushes.White,
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(12),
                ClipToBounds = true
            };
            var qrGrid = new Grid();
            _qrImage = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_qrImage, BitmapScalingMode.NearestNeighbor);
            qrGrid.Children.Add(_qrImage);

            _qrOverlay = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(232, 11, 13, 20)),
                CornerRadius = new CornerRadius(10)
            };
            var ovStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _qrOverlayText = new TextBlock
            {
                Text = "正在获取二维码…",
                FontSize = 13,
                Foreground = CinemaTheme.TextBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12, 0, 12, 12)
            };
            _qrRefreshBtn = CinemaTheme.CreateIvoryButton("刷新二维码", "refresh", 34, 12.5);
            _qrRefreshBtn.Visibility = Visibility.Collapsed;
            _qrRefreshBtn.Click += delegate { LoadQrAsync(); };
            ovStack.Children.Add(_qrOverlayText);
            ovStack.Children.Add(_qrRefreshBtn);
            _qrOverlay.Child = ovStack;
            qrGrid.Children.Add(_qrOverlay);

            qrFrame.Child = qrGrid;
            cardStack.Children.Add(qrFrame);

            var statusPill = new Border
            {
                CornerRadius = new CornerRadius(999),
                Background = CinemaTheme.GlassLightBrush,
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 18, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 7, Height = 7, Fill = CinemaTheme.AccentBrush, Margin = new Thickness(0, 0, 8, 0) };
            _statusText = new TextBlock { Text = "等待扫码确认", FontSize = 12.5, Foreground = CinemaTheme.MutedBrush };
            _countdownText = new TextBlock { Text = "", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.AccentBrush, Margin = new Thickness(8, 0, 0, 0) };
            statusRow.Children.Add(_statusDot);
            statusRow.Children.Add(_statusText);
            statusRow.Children.Add(_countdownText);
            statusPill.Child = statusRow;
            cardStack.Children.Add(statusPill);

            cardStack.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(0, 22, 0, 14) });
            cardStack.Children.Add(new TextBlock
            {
                Text = "登录凭据仅保存在本机，绝不上传至第三方服务器",
                FontSize = 11.5,
                Foreground = CinemaTheme.Muted2Brush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var cookieLink = new Button
            {
                Content = new TextBlock { Text = "改用 Cookie 登录", FontSize = 12.5, Foreground = CinemaTheme.MutedBrush },
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(8, 4, 8, 4),
                Template = CinemaTheme.RoundedButtonTemplate(6)
            };
            cookieLink.MouseEnter += delegate { ((TextBlock)cookieLink.Content).Foreground = CinemaTheme.AccentBrush; };
            cookieLink.MouseLeave += delegate { ((TextBlock)cookieLink.Content).Foreground = CinemaTheme.MutedBrush; };
            cookieLink.Click += delegate { if (_onCookieClick != null) _onCookieClick(_provider); };
            cardStack.Children.Add(cookieLink);

            card.Child = cardStack;
            Grid.SetColumn(card, 2);
            center.Children.Add(card);
            scroll.Content = center;
            Children.Add(scroll);

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _pollTimer.Tick += OnPollTick;

            _secTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _secTimer.Tick += delegate
            {
                if (_remainSec <= 1)
                {
                    _remainSec = 0;
                    _secTimer.Stop();
                    _pollTimer.Stop();
                    ShowExpired("二维码已过期，请刷新");
                }
                else
                {
                    _remainSec--;
                    UpdateCountdown();
                }
            };

            Unloaded += delegate { StopTimers(); };
            LoadQrAsync();
        }

        private static Border BuildPillar(string icon, string title, string desc)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icBox = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = CinemaTheme.AccentSoftBrush,
                Margin = new Thickness(0, 0, 14, 0),
                Child = CinemaTheme.MakeIcon(icon, 17, CinemaTheme.AccentBrush)
            };
            Grid.SetColumn(icBox, 0);
            g.Children.Add(icBox);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush });
            sp.Children.Add(new TextBlock { Text = desc, FontSize = 12, Foreground = CinemaTheme.MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);

            b.Child = g;
            return b;
        }

        public void StopTimers()
        {
            _disposed = true;
            _pollTimer.Stop();
            _secTimer.Stop();
        }

        private void SwitchProvider(string prov)
        {
            if (_provider == prov) return;
            _provider = prov;
            _session = null;
            _session115 = null;
            _sessionBaidu = null;
            UpdateProviderTabUi();
            LoadQrAsync();
        }

        private void UpdateProviderTabUi()
        {
            bool is115 = _provider == "115";
            bool isBaidu = _provider == "baidu";
            bool isQuark = !is115 && !isBaidu;
            _tabQuark.Background = isQuark ? CinemaTheme.AccentBrush : Brushes.Transparent;
            ((TextBlock)_tabQuark.Content).Foreground = isQuark ? CinemaTheme.DarkTextBrush : CinemaTheme.MutedBrush;
            _tab115.Background = is115 ? CinemaTheme.AccentBrush : Brushes.Transparent;
            ((TextBlock)_tab115.Content).Foreground = is115 ? CinemaTheme.DarkTextBrush : CinemaTheme.MutedBrush;
            if (_tabBaidu != null)
            {
                _tabBaidu.Background = isBaidu ? CinemaTheme.AccentBrush : Brushes.Transparent;
                ((TextBlock)_tabBaidu.Content).Foreground = isBaidu ? CinemaTheme.DarkTextBrush : CinemaTheme.MutedBrush;
            }
            if (is115)
            {
                _cardTitle.Text = "115 网盘扫码登录";
                _cardSub.Text = "打开手机 115 App，扫一扫确认登录";
            }
            else if (isBaidu)
            {
                _cardTitle.Text = "百度网盘扫码登录";
                _cardSub.Text = "打开百度 App / 百度网盘 App，扫一扫确认登录";
            }
            else
            {
                _cardTitle.Text = "夸克扫码登录";
                _cardSub.Text = "打开手机夸克 App，点击「扫一扫」确认登录";
            }
        }

        private int _qrLoadGen = 0;

        private async void LoadQrAsync()
        {
            int gen = ++_qrLoadGen;
            string targetProv = _provider;
            _pollTimer.Stop();
            _secTimer.Stop();
            _qrOverlay.Visibility = Visibility.Visible;
            _qrOverlay.Background = new SolidColorBrush(Color.FromArgb(232, 11, 13, 20));
            _qrOverlayText.Foreground = CinemaTheme.TextBrush;
            _qrOverlayText.Text = "正在获取二维码…";
            _qrRefreshBtn.Visibility = Visibility.Collapsed;
            _statusText.Text = targetProv == "115" ? "正在连接 115 网盘…" : (targetProv == "baidu" ? "正在连接百度网盘…" : "正在连接夸克…");
            _countdownText.Text = "";

            try
            {
                if (targetProv == "115" && _net115 != null)
                {
                    var sess115 = await _net115.StartQrLoginAsync();
                    if (_disposed || gen != _qrLoadGen || _provider != "115") return;
                    _session115 = sess115;
                    _qrImage.Source = QrCodeEncoder.RenderToBitmap(sess115.QrUrl, 6, 2);
                    _qrOverlay.Visibility = Visibility.Collapsed;
                    _remainSec = Math.Max(30, (int)((sess115.ExpiresAt - JsonHelper.NowMs()) / 1000));
                }
                else if (targetProv == "baidu" && _baidu != null)
                {
                    var sessBaidu = await _baidu.StartQrLoginAsync();
                    if (_disposed || gen != _qrLoadGen || _provider != "baidu") return;
                    _sessionBaidu = sessBaidu;
                    byte[] qrBytes = null;
                    try { qrBytes = await _baidu.FetchQrImageBytesAsync(sessBaidu.QrImageUrl); } catch { }
                    if (_disposed || gen != _qrLoadGen || _provider != "baidu") return;
                    var bmp = (qrBytes != null && qrBytes.Length > 0) ? CreateBitmapFromBytes(qrBytes) : null;
                    _qrImage.Source = bmp != null ? (ImageSource)bmp : QrCodeEncoder.RenderToBitmap(sessBaidu.QrUrl, 6, 2);
                    _qrOverlay.Visibility = Visibility.Collapsed;
                    _remainSec = Math.Max(30, (int)((sessBaidu.ExpiresAt - JsonHelper.NowMs()) / 1000));
                }
                else
                {
                    var sess = await _quark.StartQrLoginAsync();
                    if (_disposed || gen != _qrLoadGen || _provider != "quark") return;
                    _session = sess;
                    _qrImage.Source = QrCodeEncoder.RenderToBitmap(sess.QrUrl, 6, 2);
                    _qrOverlay.Visibility = Visibility.Collapsed;
                    _remainSec = Math.Max(30, (int)((sess.ExpiresAt - JsonHelper.NowMs()) / 1000));
                }
                _statusDot.Fill = CinemaTheme.AccentBrush;
                _statusText.Text = "等待扫码确认";
                UpdateCountdown();
                _secTimer.Start();
                _pollTimer.Start();
            }
            catch (Exception ex)
            {
                if (_disposed || gen != _qrLoadGen || _provider != targetProv) return;
                ShowExpired("获取二维码失败：" + ex.Message);
            }
        }

        private static BitmapImage CreateBitmapFromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                var bmp = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                }
                return bmp;
            }
            catch { return null; }
        }

        private void ShowExpired(string msg)
        {
            _qrOverlay.Visibility = Visibility.Visible;
            _qrOverlayText.Text = msg;
            _qrRefreshBtn.Visibility = Visibility.Visible;
            _statusDot.Fill = CinemaTheme.Muted2Brush;
            _statusText.Text = "请刷新二维码";
            _countdownText.Text = "";
        }

        private void UpdateCountdown()
        {
            _countdownText.Text = string.Format("{0}:{1:00}", _remainSec / 60, _remainSec % 60);
        }

        private async void OnPollTick(object sender, EventArgs e)
        {
            if (_polling || _disposed) return;
            if (_provider == "115" && _session115 == null) return;
            if (_provider == "baidu" && _sessionBaidu == null) return;
            if (_provider != "115" && _provider != "baidu" && _session == null) return;
            string activeProv = _provider;
            _polling = true;
            try
            {
                if (activeProv == "baidu" && _baidu != null)
                {
                    string st = await _baidu.PollQrLoginAsync(_sessionBaidu);
                    if (_disposed || _provider != activeProv) return;
                    if (st == "confirmed")
                    {
                        _pollTimer.Stop();
                        _secTimer.Stop();
                        _statusDot.Fill = CinemaTheme.GreenBrush;
                        _statusText.Text = "登录成功，正在进入影院…";
                        _countdownText.Text = "";
                        _qrOverlay.Visibility = Visibility.Visible;
                        _qrOverlay.Background = new SolidColorBrush(Color.FromArgb(230, 10, 28, 22));
                        _qrOverlayText.Foreground = CinemaTheme.GreenBrush;
                        _qrOverlayText.Text = "✓ 登录成功";
                        _qrRefreshBtn.Visibility = Visibility.Collapsed;
                        await Task.Delay(500);
                        if (!_disposed && _onLoginSuccess != null) _onLoginSuccess();
                        return;
                    }
                    if (st == "scanned")
                    {
                        _statusDot.Fill = CinemaTheme.AccentBrush;
                        _statusText.Text = "已扫码，请在手机确认";
                        return;
                    }
                    if (st == "canceled")
                    {
                        _pollTimer.Stop();
                        _secTimer.Stop();
                        ShowExpired("已取消登录，请刷新二维码");
                        return;
                    }
                    if (st == "failed")
                    {
                        _pollTimer.Stop();
                        _secTimer.Stop();
                        ShowExpired("百度登录校验失败，请刷新二维码重试");
                        return;
                    }
                    return;
                }
                var res = (activeProv == "115" && _net115 != null)
                    ? await _net115.PollQrLoginAsync(_session115)
                    : await _quark.PollQrLoginAsync(_session.Token);
                if (_disposed || _provider != activeProv) return;
                if (res.Status == "success")
                {
                    _pollTimer.Stop();
                    _secTimer.Stop();
                    _statusDot.Fill = CinemaTheme.GreenBrush;
                    _statusText.Text = "登录成功，正在进入影院…";
                    _countdownText.Text = "";
                    _qrOverlay.Visibility = Visibility.Visible;
                    _qrOverlay.Background = new SolidColorBrush(Color.FromArgb(230, 10, 28, 22));
                    _qrOverlayText.Foreground = CinemaTheme.GreenBrush;
                    _qrOverlayText.Text = "✓ 登录成功";
                    _qrRefreshBtn.Visibility = Visibility.Collapsed;
                    await Task.Delay(500);
                    if (!_disposed && _onLoginSuccess != null) _onLoginSuccess();
                }
                else if (res.Status == "expired" || res.Status == "failed")
                {
                    _pollTimer.Stop();
                    _secTimer.Stop();
                    ShowExpired(res.Message);
                }
            }
            catch { }
            finally
            {
                _polling = false;
            }
        }
    }
}
