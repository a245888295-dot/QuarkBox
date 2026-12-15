using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QuarkBoxNative
{
    public class MainWindow : Window
    {
        private readonly AppStore _store;
        private readonly QuarkClient _quark;
        private readonly Netdisk115Client _net115;
        private readonly MetadataService _meta;
        private readonly LibraryScanner _scanner;

        private readonly Grid _root;
        private readonly Grid _appLayer;
        private readonly ScrollViewer _pageScroll;
        private readonly ContentControl _pageHost;
        private readonly TranslateTransform _pageTx;
        private readonly ScaleTransform _pageScale;
        private readonly Border _topBar;
        private readonly StackPanel _navPanel;
        private readonly TextBox _searchBox;
        private readonly Button _syncBtn;
        private readonly Button _avatarBtn;
        private readonly Border _avatarMenu;
        private readonly TranslateTransform _avatarMenuTx;
        private readonly TranslateTransform _toastBannerTx;
        private readonly CubicEase _easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        private readonly QuinticEase _quintOut = new QuinticEase { EasingMode = EasingMode.EaseOut };

        private readonly Grid _loginLayer;
        private LoginView _loginView;

        private readonly Grid _playerLayer;
        private MpvVideoHost _mpvHost;
        private PlayerOverlayWindow _playerOverlay;
        private bool _playerOpen;
        private bool _isFullscreen;
        private WindowState _prevWindowState;
        private WindowStyle _prevWindowStyle;
        private ResizeMode _prevResizeMode;

        private readonly Border _scanToast;
        private readonly TextBlock _scanToastTitle;
        private readonly TextBlock _scanToastDesc;
        private readonly Border _scanProgressFg;
        private readonly Border _scanProgressBg;
        private readonly Button _scanCancelBtn;

        private readonly Border _toastBanner;
        private readonly TextBlock _toastText;
        private readonly DispatcherTimer _toastTimer;

        private string _route = "home"; // home | movies | tv | search | detail | collection | settings
        private string _searchQuery = "";
        private string _detailItemId = "";
        private MovieCollection _activeCollection;
        private string _collectionPrevRoute = "movies";
        private string _prevRoute = "home";
        private bool _authed;
        private bool _checkingUpdate;
        private UpdateInfo _availableUpdate;
        private DateTime _lastAutoUpdateCheckUtc = DateTime.MinValue;
        private string _autoPromptedVersion = "";
        private readonly Button _updateBadgeBtn;
        private readonly DispatcherTimer _updateTimer;

        // Smooth inertial vertical scroll for main page
        private double _scrollTargetY;
        private bool _smoothScrollActive;
        private bool _updatingScrollInternally;

        public MainWindow(AppStore store)
        {
            _store = store;
            _quark = new QuarkClient(_store);
            _net115 = new Netdisk115Client(_store);
            _meta = new MetadataService(_store);
            _scanner = new LibraryScanner(_store, _quark, _meta, _net115);

            Title = "QuarkBox · 私人影院";
            Width = 1400;
            Height = 880;
            MinWidth = 1020;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = CinemaTheme.BgBrush;
            Foreground = CinemaTheme.TextBrush;
            FontFamily = CinemaTheme.UiFont;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            SourceInitialized += delegate { CinemaTheme.ApplyDarkTitleBar(this); };

            _root = new Grid { Background = CinemaTheme.BgBrush };
            Content = _root;

            /* ==================== MAIN APP LAYER ==================== */
            _appLayer = new Grid { Visibility = Visibility.Collapsed };

            _pageScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false
            };
            _pageTx = new TranslateTransform(0, 0);
            _pageScale = new ScaleTransform(1.0, 1.0);
            var pageTransform = new TransformGroup();
            pageTransform.Children.Add(_pageScale);
            pageTransform.Children.Add(_pageTx);
            _pageHost = new ContentControl
            {
                RenderTransformOrigin = new Point(0.5, 0.08),
                RenderTransform = pageTransform
            };
            _pageScroll.Content = _pageHost;
            _appLayer.Children.Add(_pageScroll);

            // Capture mouse wheel everywhere on the main shell for silky smooth vertical scrolling
            // (unless Shift is held over a horizontal shelf).
            _appLayer.PreviewMouseWheel += OnAppLayerPreviewMouseWheel;

            // Floating Glass TopBar
            _topBar = new Border
            {
                Height = 68,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new LinearGradientBrush(
                    Color.FromArgb(225, 9, 10, 15),
                    Color.FromArgb(0, 9, 10, 15),
                    90),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            _pageScroll.ScrollChanged += delegate
            {
                if (!_updatingScrollInternally && !_smoothScrollActive)
                    _scrollTargetY = _pageScroll.VerticalOffset;
                bool scrolled = _pageScroll.VerticalOffset > 20;
                _topBar.Background = scrolled
                    ? (Brush)new SolidColorBrush(Color.FromArgb(232, 9, 10, 15))
                    : (Brush)new LinearGradientBrush(Color.FromArgb(225, 9, 10, 15), Color.FromArgb(0, 9, 10, 15), 90);
                _topBar.BorderBrush = scrolled ? CinemaTheme.LineBrush : Brushes.Transparent;
            };

            var tbInner = new Grid { MaxWidth = 1420, Margin = new Thickness(44, 0, 44, 0) };
            tbInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tbInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tbInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Brand
            var brandBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(8)
            };
            var brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brandRow.Children.Add(CinemaTheme.CreateLogo(32));
            var brandTxt = new TextBlock { FontSize = 18, FontWeight = FontWeights.ExtraBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brandTxt.Inlines.Add(new System.Windows.Documents.Run("Quark") { Foreground = CinemaTheme.TextBrush });
            brandTxt.Inlines.Add(new System.Windows.Documents.Run("Box") { Foreground = CinemaTheme.AccentBrush });
            brandRow.Children.Add(brandTxt);
            brandBtn.Content = brandRow;
            brandBtn.Click += delegate { Navigate("home"); };
            Grid.SetColumn(brandBtn, 0);
            tbInner.Children.Add(brandBtn);

            // Center: Pill nav
            var navBorder = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(145, 19, 22, 34)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4)
            };
            _navPanel = new StackPanel { Orientation = Orientation.Horizontal };
            navBorder.Child = _navPanel;
            Grid.SetColumn(navBorder, 1);
            tbInner.Children.Add(navBorder);

            // Right: Search + Sync + Avatar
            var rightBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

            var searchBorder = new Border
            {
                Height = 36,
                Width = 220,
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(160, 19, 22, 34)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 10, 0),
                Margin = new Thickness(0, 0, 10, 0)
            };
            var sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var sic = CinemaTheme.MakeIcon("search", 15, CinemaTheme.Muted2Brush);
            sic.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(sic, 0);
            sg.Children.Add(sic);
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = CinemaTheme.TextBrush,
                CaretBrush = CinemaTheme.AccentBrush,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "搜索片名、演员 (Ctrl+K)"
            };
            var placeholder = new TextBlock
            {
                Text = "搜索电影、剧集…",
                FontSize = 12.5,
                Foreground = CinemaTheme.Muted2Brush,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _searchBox.TextChanged += delegate { placeholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed; };
            _searchBox.GotFocus += delegate { searchBorder.BorderBrush = CinemaTheme.AccentBorderBrush; };
            _searchBox.LostFocus += delegate { searchBorder.BorderBrush = CinemaTheme.LineBrush; };
            _searchBox.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                Key k = (e.Key == Key.ImeProcessed) ? e.ImeProcessedKey : e.Key;
                if (k == Key.Enter)
                {
                    e.Handled = true;
                    string q = _searchBox.Text.Trim();
                    Keyboard.ClearFocus();
                    FocusManager.SetFocusedElement(this, null);
                    if (q.Length > 0) { _searchQuery = q; Navigate("search"); }
                    else if (_route == "search") Navigate("home");
                }
                else if (k == Key.Escape)
                {
                    e.Handled = true;
                    _searchBox.Text = "";
                    Keyboard.ClearFocus();
                    FocusManager.SetFocusedElement(this, null);
                    if (_route == "search") Navigate("home");
                }
            };
            var sInputWrap = new Grid();
            sInputWrap.Children.Add(placeholder);
            sInputWrap.Children.Add(_searchBox);
            Grid.SetColumn(sInputWrap, 1);
            sg.Children.Add(sInputWrap);
            searchBorder.Child = sg;
            rightBar.Children.Add(searchBorder);

            _updateBadgeBtn = CinemaTheme.CreateIvoryButton("发现新版本", "refresh", 34, 12.5);
            _updateBadgeBtn.Margin = new Thickness(0, 0, 10, 0);
            _updateBadgeBtn.Visibility = Visibility.Collapsed;
            _updateBadgeBtn.Click += delegate
            {
                if (_availableUpdate != null && _availableUpdate.HasUpdate)
                {
                    ApplyDetectedUpdate(_availableUpdate, true);
                }
                else
                {
                    DoCheckUpdateAsync();
                }
            };
            rightBar.Children.Add(_updateBadgeBtn);

            _syncBtn = CinemaTheme.CreateGlassButton("同步", "refresh", 36, 13);
            _syncBtn.Margin = new Thickness(0, 0, 10, 0);
            _syncBtn.Click += delegate { TriggerScanSmart(); };
            rightBar.Children.Add(_syncBtn);

            _avatarBtn = new Button
            {
                Width = 36,
                Height = 36,
                Background = CinemaTheme.AccentBrush,
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(18),
                Content = new TextBlock { Text = "Q", FontSize = 14, FontWeight = FontWeights.ExtraBold, Foreground = CinemaTheme.DarkTextBrush }
            };
            _avatarBtn.Click += delegate
            {
                ToggleAvatarMenu(_avatarMenu.Visibility != Visibility.Visible);
            };
            rightBar.Children.Add(_avatarBtn);

            Grid.SetColumn(rightBar, 2);
            tbInner.Children.Add(rightBar);
            _topBar.Child = tbInner;
            _appLayer.Children.Add(_topBar);

            // Avatar dropdown menu with smooth spring fade-slide (no DropShadowEffect on text container so text stays crisp)
            _avatarMenuTx = new TranslateTransform(0, -8);
            _avatarMenu = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 72, 44, 0),
                Width = 210,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(248, 16, 19, 30)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                RenderTransform = _avatarMenuTx,
                Opacity = 0,
                Visibility = Visibility.Collapsed
            };
            _appLayer.Children.Add(_avatarMenu);

            _appLayer.PreviewMouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_avatarMenu.Visibility == Visibility.Visible && !_avatarMenu.IsMouseOver && !_avatarBtn.IsMouseOver)
                    ToggleAvatarMenu(false);

                var focusedTb = Keyboard.FocusedElement as TextBox;
                if (focusedTb != null)
                {
                    bool inside = false;
                    DependencyObject cur = e.OriginalSource as DependencyObject;
                    while (cur != null)
                    {
                        if (cur == focusedTb) { inside = true; break; }
                        cur = VisualTreeHelper.GetParent(cur);
                    }
                    if (!inside)
                    {
                        Keyboard.ClearFocus();
                        FocusManager.SetFocusedElement(this, null);
                    }
                }
            };

            // Floating Scan Status Card
            _scanToast = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 24),
                Width = 320,
                CornerRadius = new CornerRadius(15),
                Background = new SolidColorBrush(Color.FromArgb(242, 16, 19, 30)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 14, 16, 14),
                Visibility = Visibility.Collapsed
            };
            var stStack = new StackPanel();
            var stHead = new Grid();
            _scanToastTitle = new TextBlock { Text = "正在同步网盘", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush };
            _scanCancelBtn = new Button
            {
                Content = new TextBlock { Text = "取消", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.DangerBrush },
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(6)
            };
            _scanCancelBtn.Click += delegate { _scanner.Cancel(); };
            stHead.Children.Add(_scanToastTitle);
            stHead.Children.Add(_scanCancelBtn);
            stStack.Children.Add(stHead);

            _scanToastDesc = new TextBlock { Text = "", FontSize = 12, Foreground = CinemaTheme.MutedBrush, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 10) };
            stStack.Children.Add(_scanToastDesc);

            _scanProgressBg = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), ClipToBounds = true };
            _scanProgressFg = new Border { Height = 4, Width = 60, CornerRadius = new CornerRadius(2), Background = CinemaTheme.AccentBrush, HorizontalAlignment = HorizontalAlignment.Left };
            _scanProgressBg.Child = _scanProgressFg;
            stStack.Children.Add(_scanProgressBg);
            _scanToast.Child = stStack;
            _appLayer.Children.Add(_scanToast);

            _root.Children.Add(_appLayer);

            /* ==================== LOGIN LAYER ==================== */
            _loginLayer = new Grid { Visibility = Visibility.Collapsed };
            _root.Children.Add(_loginLayer);

            /* ==================== NATIVE MPV PLAYER LAYER ==================== */
            _playerLayer = new Grid { Background = Brushes.Black, Visibility = Visibility.Collapsed };
            _root.Children.Add(_playerLayer);

            /* ==================== GLOBAL TOAST ==================== */
            _toastBannerTx = new TranslateTransform(0, -14);
            _toastBanner = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 78, 0, 0),
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(246, 18, 22, 34)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 9, 18, 9),
                RenderTransform = _toastBannerTx,
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _toastText = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.TextBrush };
            _toastBanner.Child = _toastText;
            _root.Children.Add(_toastBanner);

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _easeOut };
                fadeOut.Completed += delegate { if (!_toastTimer.IsEnabled) _toastBanner.Visibility = Visibility.Collapsed; };
                _toastBanner.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                _toastBannerTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-12.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _easeOut });
            };

            /* ==================== EVENTS ==================== */
            _scanner.ProgressChanged += OnScanProgress;
            _scanner.LibraryUpdated += delegate { Dispatcher.BeginInvoke(new Action(RefreshCurrentView)); };

            PreviewKeyDown += OnGlobalKeyDown;
            LocationChanged += delegate { SyncOverlay(); };
            SizeChanged += delegate { SyncOverlay(); };
            StateChanged += OnWindowStateChanged;
            Activated += delegate { CheckUpdateSilentlyAsync(false); };
            Closing += OnWindowClosing;
            Loaded += OnWindowLoaded;

            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            _updateTimer.Tick += delegate { CheckUpdateSilentlyAsync(true); };
            _updateTimer.Start();
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_quark.HasCookie() || _net115.HasCookie())
            {
                // Optimistically show library immediately if cached, then validate active cloud sessions in background
                _authed = true;
                ShowAppShell();
                bool anyValid = false;
                string lastAuthErr = "";
                if (_quark.HasCookie())
                {
                    try
                    {
                        await _quark.ValidateAndSaveAsync();
                        anyValid = true;
                    }
                    catch (QuarkAuthException ex) { lastAuthErr = ex.Message; }
                    catch { anyValid = true; }
                }
                if (_net115.HasCookie())
                {
                    try
                    {
                        await _net115.ValidateAndSaveAsync();
                        anyValid = true;
                    }
                    catch (Netdisk115AuthException ex) { if (string.IsNullOrEmpty(lastAuthErr)) lastAuthErr = ex.Message; }
                    catch { anyValid = true; }
                }
                if (!anyValid && !string.IsNullOrEmpty(lastAuthErr))
                {
                    _authed = false;
                    ShowLoginScreen(lastAuthErr);
                    return;
                }
                UpdateAvatarDisplay();
                if (_route == "settings") RenderCurrentView();
                if (_quark.HasCookie() && _store.Config.AutoCloudSync)
                {
                    var cloudPull = await LibrarySyncService.PullFromQuarkCloudAsync(_store, _quark);
                    if (cloudPull.Item1)
                    {
                        BuildNavBar();
                        RenderCurrentView(false);
                        ShowToast("已自动同步夸克云端片库（同步 " + cloudPull.Item2 + " 部影视 / " + cloudPull.Item3 + " 条进度）");
                    }
                }
            }
            else
            {
                ShowLoginScreen("");
            }

            await Task.Delay(2500);
            await CheckUpdateSilentlyAsync(true);
        }

        private void ShowLoginScreen(string err)
        {
            _appLayer.Visibility = Visibility.Collapsed;
            _loginLayer.Visibility = Visibility.Visible;
            if (_loginView != null) _loginView.StopTimers();
            _loginLayer.Children.Clear();

            _loginView = new LoginView(
                _quark,
                err,
                async delegate
                {
                    _authed = true;
                    ShowAppShell();
                    ShowToast("登录成功，欢迎进入私人影院");
                    if (_store.Config.AutoCloudSync && _quark.HasCookie())
                    {
                        var pull = await LibrarySyncService.PullFromQuarkCloudAsync(_store, _quark);
                        if (pull.Item1)
                        {
                            BuildNavBar();
                            RenderCurrentView(false);
                            ShowToast("已从夸克账号恢复 " + pull.Item2 + " 部影视与 " + pull.Item3 + " 条进度");
                        }
                    }
                    if (_store.Library.Count == 0) TriggerScanSmart();
                },
                async delegate(string provider)
                {
                    string cookie = Dialogs.ShowCookieDialog(this, provider);
                    if (string.IsNullOrEmpty(cookie)) return;
                    if (provider == "115")
                    {
                        _net115.SetCookie(cookie, true);
                        try
                        {
                            await _net115.ValidateAndSaveAsync();
                            _authed = true;
                            ShowAppShell();
                            ShowToast("115 网盘登录成功");
                            if (_store.Library.Count == 0) TriggerScanSmart();
                        }
                        catch (Exception ex)
                        {
                            _net115.ClearAuth();
                            ShowToast("115 Cookie 校验失败：" + ex.Message, true);
                        }
                    }
                    else
                    {
                        _quark.SetCookie(cookie, true);
                        try
                        {
                            await _quark.ValidateAndSaveAsync();
                            _authed = true;
                            ShowAppShell();
                            ShowToast("夸克登录成功");
                            if (_store.Config.AutoCloudSync)
                            {
                                var pull = await LibrarySyncService.PullFromQuarkCloudAsync(_store, _quark);
                                if (pull.Item1)
                                {
                                    BuildNavBar();
                                    RenderCurrentView(false);
                                    ShowToast("已从夸克账号恢复 " + pull.Item2 + " 部影视与 " + pull.Item3 + " 条进度");
                                }
                            }
                            if (_store.Library.Count == 0) TriggerScanSmart();
                        }
                        catch (Exception ex)
                        {
                            _quark.ClearAuth();
                            ShowToast("Cookie 校验失败：" + ex.Message, true);
                        }
                    }
                },
                _net115);
            _loginLayer.Children.Add(_loginView);
        }

        private void ShowAppShell()
        {
            if (_loginView != null) { _loginView.StopTimers(); _loginView = null; }
            _loginLayer.Children.Clear();
            _loginLayer.Visibility = Visibility.Collapsed;
            _appLayer.Visibility = Visibility.Visible;
            UpdateAvatarDisplay();
            BuildNavBar();
            RenderCurrentView();

            // Automatically heal missing posters in background on launch if autoMatch is enabled
            if (_store.Config.AutoMatch && !_scanner.IsRunning && _store.Library.Count > 0)
            {
                bool hasMissing = _store.Library.Any(delegate(MediaItem x)
                {
                    return x.Meta == null || string.IsNullOrEmpty(_store.ResolveCoverLocalPath(x));
                });
                if (hasMissing)
                {
                    _scanner.EnrichMissingAsync();
                }
            }
        }

        private void OnAppLayerPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_playerOpen || !_authed) return;
            // Let Shift+Wheel reach horizontal shelves
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;

            e.Handled = true;
            if (!_smoothScrollActive)
                _scrollTargetY = _pageScroll.VerticalOffset;

            double step = -e.Delta * 1.15;
            _scrollTargetY = Math.Max(0, Math.Min(_pageScroll.ScrollableHeight, _scrollTargetY + step));

            if (!_smoothScrollActive)
            {
                _smoothScrollActive = true;
                CompositionTarget.Rendering += OnSmoothScrollTick;
            }
        }

        private void OnSmoothScrollTick(object sender, EventArgs e)
        {
            double cur = _pageScroll.VerticalOffset;
            double diff = _scrollTargetY - cur;
            if (Math.Abs(diff) < 0.75)
            {
                _updatingScrollInternally = true;
                _pageScroll.ScrollToVerticalOffset(_scrollTargetY);
                _updatingScrollInternally = false;
                _smoothScrollActive = false;
                CompositionTarget.Rendering -= OnSmoothScrollTick;
                return;
            }
            _updatingScrollInternally = true;
            _pageScroll.ScrollToVerticalOffset(cur + diff * 0.24);
            _updatingScrollInternally = false;
        }

        private void ResetPageScroll()
        {
            if (_smoothScrollActive)
            {
                _smoothScrollActive = false;
                CompositionTarget.Rendering -= OnSmoothScrollTick;
            }
            _scrollTargetY = 0;
            _pageScroll.ScrollToTop();
        }

        private void UpdateAvatarDisplay()
        {
            string nick = _quark.HasCookie() && _store.Config.User != null && !string.IsNullOrEmpty(_store.Config.User.Nickname)
                ? _store.Config.User.Nickname
                : (_net115.HasCookie() && _store.Config.User115 != null && !string.IsNullOrEmpty(_store.Config.User115.Nickname)
                    ? _store.Config.User115.Nickname : "影院用户");
            _avatarBtn.Content = new TextBlock { Text = nick.Substring(0, 1), FontSize = 14, FontWeight = FontWeights.ExtraBold, Foreground = CinemaTheme.DarkTextBrush };

            var menuStack = new StackPanel();
            var head = new StackPanel { Margin = new Thickness(10, 6, 10, 10) };
            head.Children.Add(new TextBlock { Text = nick, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            string mem = (_quark.HasCookie() && _net115.HasCookie()) ? "夸克 + 115 双网盘已连接"
                : (_net115.HasCookie() ? "115 网盘已连接"
                : (_store.Config.Member != null && !string.IsNullOrEmpty(_store.Config.Member.MemberType) ? _store.Config.Member.MemberType : "夸克网盘已连接"));
            head.Children.Add(new TextBlock { Text = mem, FontSize = 11.5, Foreground = CinemaTheme.AccentBrush, Margin = new Thickness(0, 2, 0, 0) });
            menuStack.Children.Add(head);
            menuStack.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 0, 4, 6) });

            menuStack.Children.Add(MakeMenuItem("settings", "片库与账号设置", false, delegate { _avatarMenu.Visibility = Visibility.Collapsed; Navigate("settings"); }));
            menuStack.Children.Add(MakeMenuItem("scan", "立即同步网盘", false, delegate { _avatarMenu.Visibility = Visibility.Collapsed; TriggerScanSmart(); }));
            string updateLabel = (_availableUpdate != null && _availableUpdate.HasUpdate)
                ? ("发现新版本 v" + _availableUpdate.LatestVersion + "（立即更新）")
                : ("检查更新 (v" + UpdateService.CurrentVersion + ")");
            menuStack.Children.Add(MakeMenuItem("refresh", updateLabel, false, delegate
            {
                _avatarMenu.Visibility = Visibility.Collapsed;
                if (_availableUpdate != null && _availableUpdate.HasUpdate) ApplyDetectedUpdate(_availableUpdate, true);
                else DoCheckUpdateAsync();
            }));
            menuStack.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 6, 4, 6) });
            menuStack.Children.Add(MakeMenuItem("logout", "退出登录", true, delegate { _avatarMenu.Visibility = Visibility.Collapsed; DoLogout(); }));
            _avatarMenu.Child = menuStack;
        }

        private static Button MakeMenuItem(string icon, string label, bool danger, Action onClick)
        {
            var fg = danger ? CinemaTheme.DangerBrush : CinemaTheme.TextBrush;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = CinemaTheme.MakeIcon(icon, 15, fg);
            ic.Margin = new Thickness(0, 0, 10, 0);
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });

            var btn = new Button
            {
                Content = sp,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 9, 10, 9),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(9)
            };
            btn.MouseEnter += delegate { btn.Background = danger ? CinemaTheme.DangerSoftBrush : CinemaTheme.GlassLightBrush; };
            btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private void BuildNavBar()
        {
            _navPanel.Children.Clear();
            int mc = _store.Library.Count(delegate(MediaItem x) { return x.Kind == "movie"; });
            int tc = _store.Library.Count(delegate(MediaItem x) { return x.Kind == "tv"; });

            AddNavTab("home", "首页", 0);
            AddNavTab("movies", "电影", mc);
            AddNavTab("tv", "剧集", tc);
        }

        private void AddNavTab(string id, string label, int count)
        {
            bool active = _route == id;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = active ? CinemaTheme.TextBrush : CinemaTheme.MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (count > 0)
            {
                sp.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(999),
                    Background = active ? CinemaTheme.AccentSoftBrush : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    Child = new TextBlock { Text = count.ToString(), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = active ? CinemaTheme.Accent2Brush : CinemaTheme.Muted2Brush }
                });
            }
            var btn = new Button
            {
                Content = sp,
                Height = 32,
                Padding = new Thickness(16, 0, 16, 0),
                Background = active ? new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)) : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(16)
            };
            btn.Click += delegate { Navigate(id); };
            _navPanel.Children.Add(btn);
        }

        public void Navigate(string route)
        {
            if (route != "detail") _prevRoute = _route;
            _route = route;
            BuildNavBar();
            RenderCurrentView(true);
            ResetPageScroll();
        }

        private void OpenCollection(MovieCollection col)
        {
            if (col == null) return;
            _collectionPrevRoute = (_route == "detail" || _route == "collection") ? _collectionPrevRoute : _route;
            _activeCollection = col;
            _prevRoute = _route;
            _route = "collection";
            BuildNavBar();
            RenderCurrentView(true);
            ResetPageScroll();
        }

        private void OpenDetail(MediaItem item)
        {
            if (item == null) return;
            _prevRoute = _route;
            _detailItemId = item.Id;
            _route = "detail";
            BuildNavBar();
            RenderCurrentView(true);
            ResetPageScroll();
        }

        private void RefreshCurrentView()
        {
            if (!_authed || _playerOpen) return;
            BuildNavBar();
            RenderCurrentView(false);
        }

        private void ToggleAvatarMenu(bool open)
        {
            if (open)
            {
                _avatarMenu.Visibility = Visibility.Visible;
                _avatarMenu.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = _easeOut });
                _avatarMenuTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8.0, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = _easeOut });
            }
            else if (_avatarMenu.Visibility == Visibility.Visible)
            {
                var fo = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = _easeOut };
                fo.Completed += delegate { _avatarMenu.Visibility = Visibility.Collapsed; };
                _avatarMenu.BeginAnimation(UIElement.OpacityProperty, fo);
                _avatarMenuTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = _easeOut });
            }
        }

        private void AnimatePageEntrance(bool isDetail)
        {
            double startY = isDetail ? 22.0 : 14.0;
            double startScale = isDetail ? 0.985 : 0.992;
            var dur = TimeSpan.FromMilliseconds(isDetail ? 300 : 230);
            _pageHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = _quintOut });
            _pageTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(startY, 0.0, dur) { EasingFunction = _quintOut });
            _pageScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(startScale, 1.0, dur) { EasingFunction = _quintOut });
            _pageScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(startScale, 1.0, dur) { EasingFunction = _quintOut });
        }

        private void RenderCurrentView(bool animate = false)
        {
            if (!_authed) return;
            if (_route == "home")
            {
                _pageHost.Content = MainViews.BuildHomeView(
                    _store, _meta, _scanner.IsRunning,
                    OpenDetail, OpenPlayer, Navigate, PickFolderAndScan, ScanEntireDrive, OpenCollection,
                    DoRematch, DoDeleteItem);
            }
            else if (_route == "movies" || _route == "tv" || _route == "search")
            {
                string kind = _route == "movies" ? "movie" : (_route == "tv" ? "tv" : "all");
                _pageHost.Content = MainViews.BuildLibraryView(
                    kind, _route == "search" ? _searchQuery : "",
                    _store, _meta, _scanner.IsRunning,
                    OpenDetail, OpenPlayer,
                    delegate { _searchBox.Text = ""; _searchQuery = ""; Navigate("home"); },
                    PickFolderAndScan, ScanEntireDrive, OpenCollection,
                    DoRematch, DoDeleteItem);
            }
            else if (_route == "collection")
            {
                _pageHost.Content = MainViews.BuildCollectionView(
                    _activeCollection, _store, _meta,
                    delegate { Navigate(string.IsNullOrEmpty(_collectionPrevRoute) ? "movies" : _collectionPrevRoute); },
                    OpenDetail, OpenPlayer, DoRematch, DoDeleteItem);
            }
            else if (_route == "detail")
            {
                MediaItem item;
                lock (_store.LibraryLock)
                {
                    item = _store.Library.Find(delegate(MediaItem x) { return x.Id == _detailItemId; });
                }
                _pageHost.Content = MainViews.BuildDetailView(
                    item, _store, _meta,
                    delegate { Navigate(string.IsNullOrEmpty(_prevRoute) || _prevRoute == "detail" ? "home" : _prevRoute); },
                    OpenPlayer, DoRematch, DoRefreshItemMeta,
                    DoPlayExternal, DoDeleteItem, DoInspectFile);
            }
            else if (_route == "settings")
            {
                _pageHost.Content = MainViews.BuildSettingsView(
                    _store, _meta, _scanner.IsRunning,
                    DoRefreshAccount, DoLogout, AddScanRoot, RemoveScanRoot, ToggleAutoMatch,
                    TriggerScanSmart, ScanEntireDrive, delegate { _scanner.Cancel(); },
                    DoEnrichMissing, DoClearLibrary, delegate { DoCheckUpdateAsync(); },
                    DoConnect115, DoDisconnect115, AddScanRoot115, TogglePreferOriginalStream, DoConnectQuark,
                    _availableUpdate,
                    DoSaveTmdbConfig, DoTestTmdbConnectionAsync, DoSaveExternalPlayerPath, DoPickExternalPlayerPath,
                    DoShowLanSync, DoExportSyncJson, DoImportSyncJson, ToggleAutoCloudSync, DoCloudSyncNow);
            }
            if (animate) AnimatePageEntrance(_route == "detail");
        }

        /* ==================== ACTIONS ==================== */

        private void ApplyDetectedUpdate(UpdateInfo info, bool userInitiated)
        {
            if (info == null) return;
            if (info.HasUpdate)
            {
                _availableUpdate = info;
                if (_updateBadgeBtn != null)
                {
                    var sp = _updateBadgeBtn.Content as StackPanel;
                    if (sp != null)
                    {
                        foreach (var child in sp.Children)
                        {
                            var tb = child as TextBlock;
                            if (tb != null) { tb.Text = "新版本 v" + info.LatestVersion; break; }
                        }
                    }
                    _updateBadgeBtn.Visibility = Visibility.Visible;
                }
                if (_authed) UpdateAvatarDisplay();
                if (_route == "settings") RenderCurrentView();

                if (userInitiated || (!_playerOpen && !string.Equals(_autoPromptedVersion, info.LatestVersion, StringComparison.OrdinalIgnoreCase)))
                {
                    _autoPromptedVersion = info.LatestVersion;
                    bool restartForUpdate = Dialogs.ShowUpdateDialog(this, info, _store);
                    if (restartForUpdate)
                    {
                        try { _scanner.Cancel(); } catch { }
                        Application.Current.Shutdown();
                    }
                }
            }
            else
            {
                _availableUpdate = null;
                if (_updateBadgeBtn != null) _updateBadgeBtn.Visibility = Visibility.Collapsed;
                if (_authed) UpdateAvatarDisplay();
                if (_route == "settings") RenderCurrentView();
                if (userInitiated) ShowToast("当前已是最新版本 (v" + UpdateService.CurrentVersion + ")");
            }
        }

        private async Task CheckUpdateSilentlyAsync(bool force)
        {
            if (_checkingUpdate) return;
            if (!force && (DateTime.UtcNow - _lastAutoUpdateCheckUtc).TotalHours < 6.0) return;
            _checkingUpdate = true;
            try
            {
                var info = await UpdateService.CheckForUpdateAsync();
                _lastAutoUpdateCheckUtc = DateTime.UtcNow;
                _store.Log("AutoCheckUpdate (" + info.Source + "): cur=" + info.CurrentVersion + ", latest=" + info.LatestVersion + ", hasUpdate=" + info.HasUpdate);
                ApplyDetectedUpdate(info, false);
            }
            catch (Exception ex)
            {
                _store.Log("AutoCheckUpdate silent error: " + ex.Message);
            }
            finally
            {
                _checkingUpdate = false;
            }
        }

        private async void DoCheckUpdateAsync()
        {
            if (_checkingUpdate) { ShowToast("正在检查更新，请稍候…"); return; }
            _checkingUpdate = true;
            ShowToast("正在检查 GitHub 最新版本…");
            try
            {
                var info = await UpdateService.CheckForUpdateAsync();
                _lastAutoUpdateCheckUtc = DateTime.UtcNow;
                _store.Log("ManualCheckUpdate (" + info.Source + "): cur=" + info.CurrentVersion + ", latest=" + info.LatestVersion + ", hasUpdate=" + info.HasUpdate);
                ApplyDetectedUpdate(info, true);
            }
            catch (Exception ex)
            {
                _store.Log("CheckUpdate error: " + ex.Message);
                ShowToast("检查更新失败：" + ex.Message, true);
            }
            finally
            {
                _checkingUpdate = false;
            }
        }

        private void TriggerScanSmart()
        {
            if (_scanner.IsRunning) { ShowToast("正在同步片库，请稍候"); return; }
            if (_store.Config.ScanRoots.Count > 0) _scanner.StartScanAsync();
            else PickFolderAndScan();
        }

        private void PickFolderAndScan()
        {
            string prov = (!_quark.HasCookie() && _net115.HasCookie()) ? "115" : "quark";
            var root = Dialogs.ShowFolderPicker(this, _quark, _net115, prov);
            if (root == null) return;
            _scanner.StartAppendScanAsync(new List<ScanRoot> { root });
        }

        private void AddScanRoot()
        {
            if (!_quark.HasCookie()) { ShowToast("请先连接夸克网盘账号", true); return; }
            var root = Dialogs.ShowFolderPicker(this, _quark, _net115, "quark");
            if (root == null) return;
            _store.Config.ScanRoots.RemoveAll(delegate(ScanRoot r) { return (r.Provider ?? "quark") == "quark" && r.Fid == root.Fid; });
            _store.Config.ScanRoots.Add(root);
            _store.SaveConfig();
            ShowToast("已添加夸克目录：" + root.Name);
            RenderCurrentView();
        }

        private void AddScanRoot115()
        {
            if (!_net115.HasCookie()) { DoConnect115(); return; }
            var root = Dialogs.ShowFolderPicker(this, _quark, _net115, "115");
            if (root == null) return;
            _store.Config.ScanRoots.RemoveAll(delegate(ScanRoot r) { return r.Provider == "115" && r.Fid == root.Fid; });
            _store.Config.ScanRoots.Add(root);
            _store.SaveConfig();
            ShowToast("已添加 115 目录：" + root.Name);
            RenderCurrentView();
        }

        private void RemoveScanRoot(string provAndFid)
        {
            string prov = "quark";
            string fid = provAndFid ?? "";
            int idx = fid.IndexOf(':');
            if (idx > 0)
            {
                prov = fid.Substring(0, idx);
                fid = fid.Substring(idx + 1);
            }
            _store.Config.ScanRoots.RemoveAll(delegate(ScanRoot r) { return (r.Provider ?? "quark") == prov && r.Fid == fid; });
            _store.SaveConfig();
            ShowToast("已移除扫描目录");
            RenderCurrentView();
        }

        private void ToggleAutoMatch(bool val)
        {
            _store.Config.AutoMatch = val;
            _store.SaveConfig();
        }

        private void TogglePreferOriginalStream(bool val)
        {
            _store.Config.PreferOriginalStream = val;
            _store.SaveConfig();
            ShowToast(val ? "已设为默认优先「原画直链」播放" : "已恢复默认自动选择最佳清晰度");
        }

        private void DoConnect115()
        {
            if (Dialogs.Show115QrLoginDialog(this, _net115))
            {
                UpdateAvatarDisplay();
                RenderCurrentView();
                ShowToast("115 网盘已连接，可添加 115 目录同步片库");
            }
        }

        private void DoDisconnect115()
        {
            if (!Dialogs.ShowConfirm(this, "断开 115 网盘连接？", "将清除本机 115 登录凭据；若尚未连接夸克网盘则返回登录页。", "确认断开", true))
                return;
            _net115.ClearAuth();
            _store.Config.ScanRoots.RemoveAll(delegate(ScanRoot r) { return r.Provider == "115"; });
            _store.SaveConfig();
            if (!_quark.HasCookie())
            {
                _authed = false;
                ShowLoginScreen("");
            }
            else
            {
                UpdateAvatarDisplay();
                RenderCurrentView();
                ShowToast("已断开 115 网盘");
            }
        }

        private async void DoConnectQuark()
        {
            string cookie = Dialogs.ShowCookieDialog(this, "quark");
            if (string.IsNullOrWhiteSpace(cookie)) return;
            _quark.SetCookie(cookie, true);
            try
            {
                await _quark.ValidateAndSaveAsync();
                UpdateAvatarDisplay();
                RenderCurrentView();
                ShowToast("夸克网盘已连接");
                if (_store.Config.AutoCloudSync)
                {
                    var pull = await LibrarySyncService.PullFromQuarkCloudAsync(_store, _quark);
                    if (pull.Item1)
                    {
                        BuildNavBar();
                        RenderCurrentView(false);
                        ShowToast("已从夸克账号恢复 " + pull.Item2 + " 部影视与 " + pull.Item3 + " 条进度");
                    }
                }
            }
            catch (Exception ex)
            {
                _quark.ClearAuth();
                ShowToast("夸克 Cookie 校验失败：" + ex.Message, true);
            }
        }

        private void ScanEntireDrive()
        {
            var all = new List<ScanRoot>();
            if (_quark.HasCookie()) all.Add(new ScanRoot { Provider = "quark", Fid = "0", Name = "夸克全部文件", Path = "/" });
            if (_net115.HasCookie()) all.Add(new ScanRoot { Provider = "115", Fid = "0", Name = "115 全部文件", Path = "/" });
            if (all.Count == 0) all.Add(new ScanRoot { Provider = "quark", Fid = "0", Name = "全部文件", Path = "/" });
            _store.Config.ScanRoots = all;
            _store.SaveConfig();
            _scanner.StartScanAsync(all);
        }

        private async void DoRefreshAccount()
        {
            try
            {
                if (_quark.HasCookie()) await _quark.ValidateAndSaveAsync();
                if (_net115.HasCookie()) await _net115.ValidateAndSaveAsync();
                UpdateAvatarDisplay();
                RenderCurrentView();
                ShowToast("账号状态已刷新");
            }
            catch (Exception ex)
            {
                ShowToast(ex.Message, true);
            }
        }

        private void DoLogout()
        {
            if (!Dialogs.ShowConfirm(this, "退出当前夸克账号？", "本机片库和观看记录会保留，下次扫码登录即可恢复。", "退出登录", true))
                return;
            _quark.ClearAuth();
            if (!_net115.HasCookie())
            {
                _authed = false;
                ShowLoginScreen("");
            }
            else
            {
                UpdateAvatarDisplay();
                RenderCurrentView();
                ShowToast("已退出夸克账号（115 仍保持连接）");
            }
        }

        private string ApplyCustomCoverFile(MediaItem item, string srcPath)
        {
            if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return "";
            try
            {
                byte[] bytes = File.ReadAllBytes(srcPath);
                if (bytes.Length < 500 || !MetadataService.IsValidImageHeader(bytes)) return "";
                Directory.CreateDirectory(_store.CoverDir);
                string fileName = "custom_" + AppStore.Sha1Short(item.Id, 12) + ".jpg";
                string dest = System.IO.Path.Combine(_store.CoverDir, fileName);
                File.WriteAllBytes(dest, bytes);
                return "/covers/" + fileName;
            }
            catch
            {
                return "";
            }
        }

        private async void DoRematch(MediaItem item)
        {
            var res = Dialogs.ShowManualEditDialog(this, item, _store, _meta);
            if (res == null) return;
            if (res.Action == "save_title")
            {
                item.Title = res.Title;
                if (res.Year.HasValue) item.Year = res.Year;
                if (!string.IsNullOrEmpty(res.Kind)) item.Kind = res.Kind;
                if (!string.IsNullOrEmpty(res.Category)) item.Category = res.Category;
                if (item.Meta == null && !string.IsNullOrEmpty(res.Intro))
                    item.Meta = new MediaMeta { DoubanId = "custom_" + AppStore.Sha1Short(item.Id, 10), Title = res.Title, IsTv = item.Kind == "tv", Source = "manual" };
                if (item.Meta != null)
                {
                    item.Meta.Title = res.Title;
                    if (!string.IsNullOrEmpty(res.Intro)) item.Meta.Intro = res.Intro;
                }
                string customRel = ApplyCustomCoverFile(item, res.CustomCoverPath);
                if (!string.IsNullOrEmpty(customRel))
                {
                    item.Cover = customRel;
                    if (item.Meta != null) item.Meta.Cover = customRel;
                }
                item.ManualLocked = true;
                item.UpdatedAt = JsonHelper.NowMs();
                lock (_store.LibraryLock) { _store.SaveLibrary(); }
                BuildNavBar();
                RenderCurrentView();
                ShowToast("已保存本地设置并锁定（不改网盘原文件）");
                var unusedPush1 = LibrarySyncService.PushToQuarkCloudAsync(_store, _quark, false);
            }
            else if (res.Action == "apply_meta" && res.PickedMeta != null)
            {
                ShowToast("正在更新海报与详情并锁定…");
                if (!string.IsNullOrEmpty(res.Kind)) item.Kind = res.Kind;
                if (!string.IsNullOrEmpty(res.Category)) item.Category = res.Category;
                await _meta.ApplySearchResultAsync(item, res.PickedMeta);
                if (res.Year.HasValue) item.Year = res.Year;
                if (!string.IsNullOrEmpty(res.Intro) && item.Meta != null) item.Meta.Intro = res.Intro;
                string customRel = ApplyCustomCoverFile(item, res.CustomCoverPath);
                if (!string.IsNullOrEmpty(customRel))
                {
                    item.Cover = customRel;
                    if (item.Meta != null) item.Meta.Cover = customRel;
                }
                item.ManualLocked = true;
                item.UpdatedAt = JsonHelper.NowMs();
                lock (_store.LibraryLock) { _store.SaveLibrary(); }
                BuildNavBar();
                RenderCurrentView();
                ShowToast("已绑定海报并锁定，下次同步不会被覆盖");
                var unusedPush2 = LibrarySyncService.PushToQuarkCloudAsync(_store, _quark, false);
            }
            else if (res.Action == "unlock")
            {
                item.ManualLocked = false;
                lock (_store.LibraryLock) { _store.SaveLibrary(); }
                DoRefreshItemMeta(item);
            }
        }

        private void DoDeleteItem(MediaItem item)
        {
            if (item == null) return;
            if (!Dialogs.ShowConfirm(this, "从本地片库移除？", "将从本机片库移除《" + item.DisplayTitle + "》及播放记录，绝不会删除网盘原文件。", "确认移除", true))
                return;
            lock (_store.LibraryLock) { _store.RemoveMediaItem(item.Id); }
            BuildNavBar();
            if (_route == "detail" && _detailItemId == item.Id)
            {
                string back = string.IsNullOrEmpty(_prevRoute) || _prevRoute == "detail" ? "home" : _prevRoute;
                Navigate(back);
            }
            else
            {
                RenderCurrentView();
            }
            ShowToast("已从本地片库移除");
        }

        private void DoInspectFile(MediaItem item, MediaFile file)
        {
            Dialogs.ShowFileInfoDialog(
                this, item, file,
                delegate { OpenPlayer(item, file.Fid); },
                delegate { DoPlayExternal(item, file.Fid); });
        }

        private async void DoPlayExternal(MediaItem item, string fid)
        {
            if (item == null || item.Files.Count == 0) return;
            var file = (!string.IsNullOrEmpty(fid) ? item.Files.Find(delegate(MediaFile f) { return f.Fid == fid; }) : null) ?? item.Files[0];
            ShowToast("正在解析原画加速链并启动外部播放器…");
            var res = await ExternalPlayerService.LaunchExternalAsync(_store, _quark, _net115, item, file);
            ShowToast(res.Item2, !res.Item1);
        }

        private void DoSaveTmdbConfig(bool prefer, string apiKey, string apiBase, string imgBase)
        {
            _store.Config.PreferTmdbScraper = prefer;
            _store.Config.TmdbApiKey = apiKey ?? "";
            _store.Config.TmdbApiBase = string.IsNullOrEmpty(apiBase) ? "https://api.tmdb.org/3" : apiBase;
            _store.Config.TmdbImageBase = string.IsNullOrEmpty(imgBase) ? "https://image.tmdb.org/t/p/w500" : imgBase;
            _store.SaveConfig();
            ShowToast("已保存 TMDB CN 优化配置");
        }

        private async void DoTestTmdbConnectionAsync(string apiKey, string apiBase, Action<bool, string> callback)
        {
            var res = await _meta.TestTmdbConnectionAsync(apiKey, apiBase);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (callback != null) callback(res.Item1, res.Item2);
            }));
        }

        private void DoSaveExternalPlayerPath(string exePath)
        {
            _store.Config.ExternalPlayerPath = exePath ?? "";
            _store.SaveConfig();
            RenderCurrentView();
            ShowToast(string.IsNullOrEmpty(exePath) ? "已恢复自动检测 PotPlayer / VLC / mpv" : ("已设置外部播放器：" + System.IO.Path.GetFileName(exePath)));
        }

        private void DoPickExternalPlayerPath()
        {
            var ofd = new OpenFileDialog
            {
                Title = "选择外部播放器可执行文件 (PotPlayer / VLC / mpv)",
                Filter = "播放器程序 (*.exe)|*.exe"
            };
            if (ofd.ShowDialog(this) == true && File.Exists(ofd.FileName))
                DoSaveExternalPlayerPath(ofd.FileName);
        }

        private void ToggleAutoCloudSync(bool enabled)
        {
            _store.Config.AutoCloudSync = enabled;
            _store.SaveConfig();
            ShowToast(enabled ? "已开启夸克账号多端自动互通" : "已关闭账号云端自动互通");
        }

        private async void DoCloudSyncNow()
        {
            if (!_quark.HasCookie())
            {
                ShowToast("请先登录夸克网盘账号", true);
                return;
            }
            ShowToast("正在双向同步夸克云端片库与进度…");
            var pull = await LibrarySyncService.PullFromQuarkCloudAsync(_store, _quark);
            bool pushed = await LibrarySyncService.PushToQuarkCloudAsync(_store, _quark, false, true);
            BuildNavBar();
            RenderCurrentView(false);
            if (pushed)
                ShowToast("云端同步完成：合并 " + pull.Item2 + " 部影视 / " + pull.Item3 + " 条进度并已更新云端快照");
            else
                ShowToast("云端同步完成（合并 " + pull.Item2 + " 部影视）", !pull.Item1);
        }

        private void DoShowLanSync()
        {
            Dialogs.ShowLanSyncDialog(this, _store);
        }

        private void DoExportSyncJson()
        {
            var sfd = new SaveFileDialog
            {
                Title = "导出跨端片库 JSON（不含任何 Cookie/Key）",
                Filter = "JSON 文件 (*.json)|*.json",
                FileName = "quarkbox-library-sync.json"
            };
            if (sfd.ShowDialog(this) == true)
            {
                try
                {
                    LibrarySyncService.ExportToFile(_store, sfd.FileName);
                    ShowToast("已导出片库 JSON：" + System.IO.Path.GetFileName(sfd.FileName));
                }
                catch (Exception ex) { ShowToast("导出失败：" + ex.Message, true); }
            }
        }

        private void DoImportSyncJson()
        {
            var ofd = new OpenFileDialog
            {
                Title = "导入跨端片库 JSON",
                Filter = "JSON 文件 (*.json)|*.json"
            };
            if (ofd.ShowDialog(this) == true)
            {
                try
                {
                    var res = LibrarySyncService.ImportFromFile(_store, ofd.FileName);
                    BuildNavBar();
                    RenderCurrentView();
                    ShowToast("导入完成：合并 " + res.Item1 + " 部影视，" + res.Item2 + " 条进度");
                }
                catch (Exception ex) { ShowToast("导入失败：" + ex.Message, true); }
            }
        }

        private async void DoRefreshItemMeta(MediaItem item)
        {
            ShowToast("正在重新匹配影片信息…");
            bool ok = await _meta.MatchAndApplyAsync(item);
            if (ok)
            {
                _store.SaveLibrary();
                RenderCurrentView();
                ShowToast("已更新海报与评分");
                var unusedPush3 = LibrarySyncService.PushToQuarkCloudAsync(_store, _quark, false);
            }
            else
            {
                ShowToast("未找到匹配，可点击「重新匹配」手动搜索", true);
            }
        }

        private async void DoEnrichMissing()
        {
            ShowToast("正在后台补全缺失海报…");
            var r = await _scanner.EnrichMissingAsync();
            RenderCurrentView();
            ShowToast("已补全 " + r.Item1 + " / " + r.Item2 + " 部影片信息");
        }

        private void DoClearLibrary()
        {
            if (!Dialogs.ShowConfirm(this, "清空当前片库？", "只会清除本机索引，不会删除夸克网盘里的任何视频文件。", "确认清空", true))
                return;
            lock (_store.LibraryLock)
            {
                _store.Library.Clear();
                _store.SaveLibrary();
            }
            BuildNavBar();
            Navigate("home");
            ShowToast("片库已清空");
        }

        private void OnScanProgress(ScanProgressState st)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (st.Running)
                {
                    _scanToast.Visibility = Visibility.Visible;
                    _scanCancelBtn.Visibility = Visibility.Visible;
                    _scanToastTitle.Text = st.Phase == "metadata"
                        ? ("匹配海报 (" + st.MetadataDone + "/" + st.MetadataTotal + ")")
                        : ("同步片库 · 已发现 " + st.FilesFound + " 个视频");
                    _scanToastDesc.Text = st.Message;
                    double pct = (st.Phase == "metadata" && st.MetadataTotal > 0)
                        ? ((double)st.MetadataDone / st.MetadataTotal)
                        : 0.45;
                    _scanProgressFg.Width = Math.Max(24, _scanProgressBg.ActualWidth * pct);
                }
                else
                {
                    _scanToast.Visibility = Visibility.Collapsed;
                    if (st.Phase == "done")
                    {
                        ShowToast(st.Message);
                        var unusedPush4 = LibrarySyncService.PushToQuarkCloudAsync(_store, _quark, false);
                    }
                    else if (st.Phase == "error") ShowToast(st.Message, true);
                    RefreshCurrentView();
                }
            }));
        }

        /* ==================== NATIVE MPV PLAYER HOSTING ==================== */

        private void EnsurePlayerInitialized()
        {
            if (_mpvHost == null)
            {
                _mpvHost = new MpvVideoHost(_store);
                _playerLayer.Children.Add(_mpvHost);
            }
            if (_playerOverlay == null)
            {
                _playerOverlay = new PlayerOverlayWindow(
                    this, _store, _quark, _mpvHost,
                    ClosePlayer, ToggleFullscreen, delegate { return _isFullscreen; }, _net115,
                    delegate(MediaItem it, MediaFile f) { DoPlayExternal(it, f != null ? f.Fid : null); });
            }
        }

        private void OpenPlayer(MediaItem item, string fid)
        {
            if (item == null || item.Files.Count == 0)
            {
                ShowToast("没有可播放的视频文件", true);
                return;
            }
            var file = (!string.IsNullOrEmpty(fid) ? item.Files.Find(delegate(MediaFile f) { return f.Fid == fid; }) : null) ?? item.Files[0];
            if (MediaParser.IsBlurayIso(file.Name))
            {
                DoPlayExternal(item, file.Fid);
                return;
            }

            Keyboard.ClearFocus();
            FocusManager.SetFocusedElement(this, null);
            EnsurePlayerInitialized();
            _playerOpen = true;
            _appLayer.Visibility = Visibility.Collapsed;
            _playerLayer.Visibility = Visibility.Visible;

            // Ensure HWND is created before calling OpenMedia
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                if (!string.IsNullOrEmpty(_mpvHost.InitError))
                {
                    ShowToast(_mpvHost.InitError, true);
                    ClosePlayer();
                    return;
                }
                _playerOverlay.Show();
                SyncOverlay();
                _playerOverlay.OpenMedia(item, file);
                _playerOverlay.Activate();
            }));
        }

        private void ClosePlayer()
        {
            if (_isFullscreen) ExitFullscreen();
            _playerOpen = false;
            _playerLayer.Visibility = Visibility.Collapsed;
            _appLayer.Opacity = 0;
            _appLayer.Visibility = Visibility.Visible;
            _appLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _easeOut });
            Activate();
            RenderCurrentView(false); // Refresh continue watching & episode progress bars!
            var unusedProgPush = LibrarySyncService.PushToQuarkCloudAsync(_store, _quark, true);
        }

        private void SyncOverlay()
        {
            if (_playerOpen && _playerOverlay != null && _playerOverlay.IsVisible)
            {
                _playerOverlay.SyncBoundsTo(_playerLayer);
            }
        }

        private void ToggleFullscreen()
        {
            if (_isFullscreen) ExitFullscreen();
            else EnterFullscreen();
        }

        private void EnterFullscreen()
        {
            if (_isFullscreen) return;
            _prevWindowStyle = WindowStyle;
            _prevWindowState = WindowState;
            _prevResizeMode = ResizeMode;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            _isFullscreen = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SyncOverlay));
        }

        private void ExitFullscreen()
        {
            if (!_isFullscreen) return;
            WindowStyle = _prevWindowStyle;
            ResizeMode = _prevResizeMode;
            WindowState = _prevWindowState;
            _isFullscreen = false;
            CinemaTheme.ApplyDarkTitleBar(this);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SyncOverlay));
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (!_playerOpen || _playerOverlay == null) return;
            if (WindowState == WindowState.Minimized) _playerOverlay.Hide();
            else
            {
                _playerOverlay.Show();
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SyncOverlay));
            }
        }

        private void OnGlobalKeyDown(object sender, KeyEventArgs e)
        {
            if (_playerOpen) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.K)
            {
                e.Handled = true;
                _searchBox.Focus();
                _searchBox.SelectAll();
            }
        }

        private void ShowToast(string msg, bool error = false)
        {
            _toastText.Text = msg;
            _toastText.Foreground = error ? CinemaTheme.DangerBrush : CinemaTheme.TextBrush;
            _toastBanner.BorderBrush = error ? CinemaTheme.DangerBrush : CinemaTheme.AccentBorderBrush;
            _toastBanner.Visibility = Visibility.Visible;
            _toastBanner.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = _easeOut });
            _toastBannerTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-14.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _quintOut });
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                if (_updateTimer != null) _updateTimer.Stop();
                if (_loginView != null) _loginView.StopTimers();
                if (_playerOverlay != null)
                {
                    _playerOverlay.SaveProgressNow();
                    _playerOverlay.Close();
                }
                if (_mpvHost != null) _mpvHost.Shutdown();
            }
            catch { }
        }
    }
}
