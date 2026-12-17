using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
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
    /// <summary>
    /// Borderless transparent WPF overlay floating directly over the Win32 libmpv surface.
    /// Avoids WPF HwndHost airspace limitations while providing 60fps frosted glass controls.
    /// </summary>
    public class PlayerOverlayWindow : Window
    {
        private readonly AppStore _store;
        private readonly QuarkClient _quark;
        private readonly Netdisk115Client _net115;
        private readonly BaiduClient _baidu;
        private readonly MpvVideoHost _mpv;
        private readonly Action _onCloseRequested;
        private readonly Action _onToggleFullscreen;
        private readonly Func<bool> _isFullscreen;
        private readonly Action<MediaItem, MediaFile> _onPlayExternal;

        private MediaItem _item;
        private MediaFile _file;
        private PlayStreamInfo _streamInfo;
        private VideoVariant _currentVariant;
        private List<SubtitleTrack> _cloudSubs = new List<SubtitleTrack>();
        private List<OnlineSubtitleCandidate> _onlineSubs = new List<OnlineSubtitleCandidate>();
        private string _activeExternalSubPath = "";
        private string _activeCloudSubFid = "";
        private string _activeOnlineSubUrl = "";
        private bool _externalSubIsAutoOnline = false;
        private bool _userManualSubOverride = false;
        private bool _detectedHardsub = false;
        private bool _hardsubGuardRunning = false;
        private bool _onlineSubSearched = false;
        private bool _onlineSubSearching = false;
        private bool _subEnabled = true;
        private double _subScale = 1.0;
        private double _subDelay = 0.0;
        private double _subPos;
        private string _subAlignX;
        private bool _selectedSubIsExternal;
        private readonly Border _subDragZone;
        private readonly DispatcherTimer _subClickTimer;
        private Point _subDragStart;
        private double _subDragStartPos;
        private string _subDragStartAlign;
        private bool _subDragging;
        private bool _subDoubleClick;
        private double _speed = 1.0;
        private double _volume = 100.0;
        private bool _muted = false;
        private double _vidBrightness = 0.0;
        private double _vidContrast = 0.0;
        private double _vidSaturation = 0.0;
        private double _vidGamma = 0.0;
        private string _aspectMode = "auto";
        private bool _hwdecEnabled = true;
        private bool _statsVisible = false;
        private int _statsPollCounter = 0;
        private bool _reattachSubPending = false;
        private int _loadGeneration = 0;
        private int _subtitleRevision = 0;
        private string _activeProxyUrl = "";
        private string _pendingProxyUrl = "";

        // UI elements
        private readonly Grid _root;
        private readonly Border _topBar;
        private readonly TranslateTransform _topBarTx;
        private readonly Grid _bottomArea;
        private readonly Grid _bottomBar;
        private readonly TranslateTransform _bottomBarTx;
        private readonly TextBlock _titleText;
        private readonly TextBlock _epText;
        private readonly TextBlock _resBadge;
        private readonly TextBlock _clockText;
        private readonly Button _infoToggleBtn;
        private readonly Button _epToggleBtn;
        private readonly Grid _statsCard;
        private readonly TextBlock _statsBodyText;
        private readonly Border _toastPill;
        private readonly TranslateTransform _toastTx;
        private readonly TextBlock _toastText;
        private readonly Border _loadingOverlay;
        private readonly TextBlock _loadingText;
        private readonly Border _errorOverlay;
        private readonly TextBlock _errorText;

        // Center / side micro-interaction badges
        private readonly Border _centerBadge;
        private readonly ScaleTransform _centerBadgeScale;
        private readonly StackPanel _centerBadgeContent;
        private readonly Border _volHud;
        private readonly Border _volHudFill;
        private readonly TextBlock _volHudText;
        private readonly DispatcherTimer _volHudTimer;

        private readonly Grid _seekHitArea;
        private readonly Border _seekTrack;
        private readonly Border _seekBuffered;
        private readonly Border _seekPlayed;
        private readonly Ellipse _seekKnob;
        private readonly Border _seekTooltip;
        private readonly TextBlock _seekTooltipText;

        private readonly Button _playBtn;
        private readonly Button _prevBtn;
        private readonly Button _nextBtn;
        private readonly Button _muteBtn;
        private readonly Slider _volSlider;
        private readonly TextBlock _timeText;
        private readonly TextBlock _remainText;
        private readonly Button _speedBtn;
        private readonly Button _audioBtn;
        private readonly Button _subBtn;
        private readonly Button _qualityBtn;
        private readonly Button _settingsBtn;
        private readonly Button _fsBtn;

        private readonly Border _popupBackdrop;
        private readonly Grid _popupContainer;
        private readonly TranslateTransform _popupTx;
        private readonly ScaleTransform _popupScale;
        private readonly StackPanel _popupContent;
        private readonly Grid _episodeDrawer;
        private readonly TranslateTransform _drawerTx;
        private readonly StackPanel _seasonBar;
        private readonly WrapPanel _episodeGrid;

        private readonly CubicEase _easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        private readonly CubicEase _easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };

        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _hideTimer;
        private readonly DispatcherTimer _toastTimer;

        private bool _isDraggingSeek;
        private double _dragSeekTime;
        private double _lastDuration;
        private double _lastTimePos;
        private long _lastProgressSaveMs;
        private string _openPopup = ""; // quality | sub | speed | audio
        private bool _episodeDrawerOpen;
        private int _activeSeason = 1;
        private bool _uiVisible = true;
        private DateTime _lastClickAt = DateTime.MinValue;
        private bool _eofHandled;

        public PlayerOverlayWindow(
            Window owner,
            AppStore store,
            QuarkClient quark,
            MpvVideoHost mpv,
            Action onCloseRequested,
            Action onToggleFullscreen,
            Func<bool> isFullscreen,
            Netdisk115Client net115 = null,
            Action<MediaItem, MediaFile> onPlayExternal = null,
            BaiduClient baidu = null)
        {
            Owner = owner;
            _store = store;
            _quark = quark;
            _net115 = net115;
            _baidu = baidu;
            _mpv = mpv;
            _onCloseRequested = onCloseRequested;
            _onToggleFullscreen = onToggleFullscreen;
            _isFullscreen = isFullscreen;
            _onPlayExternal = onPlayExternal;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            AllowDrop = true;
            FontFamily = CinemaTheme.UiFont;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            InputMethod.SetIsInputMethodEnabled(this, false);
            InputMethod.SetPreferredImeState(this, InputMethodState.Off);
            Activated += delegate
            {
                Keyboard.ClearFocus();
                InputMethod.SetIsInputMethodEnabled(this, false);
            };

            _volume = _store.GetPrefDouble("volume", 100.0);
            _speed = _store.GetPrefDouble("speed", 1.0);
            _subScale = _store.GetPrefDouble("subScale", 1.0);
            _subPos = MpvVideoHost.ClampSubPos(_store.GetPrefDouble("subPos", 100.0));
            _subAlignX = MpvVideoHost.NormalizeSubAlignX(_store.GetPrefStr("subAlignX", "center"));
            _vidBrightness = _store.GetPrefDouble("videoBrightness", 0.0);
            _vidContrast = _store.GetPrefDouble("videoContrast", 0.0);
            _vidSaturation = _store.GetPrefDouble("videoSaturation", 0.0);
            _vidGamma = _store.GetPrefDouble("videoGamma", 0.0);
            _aspectMode = _store.GetPrefStr("aspectMode", "auto");
            _hwdecEnabled = _store.GetPrefDouble("hwdecEnabled", 1.0) >= 0.5;

            // Root with 1/255 alpha catches mouse movement, clicks, wheel, and drag-drop everywhere over the video!
            _root = new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                ClipToBounds = true
            };
            Content = _root;

            // Keep the video gesture surface behind the controls and modal layers.
            _subDragZone = new Border
            {
                Height = 54,
                IsEnabled = false,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Cursor = Cursors.SizeAll,
                Visibility = Visibility.Collapsed,
                Child = new TextBlock
                {
                    Text = "按住上下拖动外挂字幕 · 双击复位",
                    FontSize = 11,
                    Foreground = CinemaTheme.Accent2Brush,
                    Background = new SolidColorBrush(Color.FromArgb(175, 12, 12, 16)),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Hidden
                }
            };
            _root.Children.Add(_subDragZone);

            /* ---------------- TOP BAR ---------------- */
            _topBarTx = new TranslateTransform(0, 0);
            _topBar = new Border
            {
                VerticalAlignment = VerticalAlignment.Top,
                Padding = new Thickness(26, 20, 26, 44),
                RenderTransform = _topBarTx,
                Background = new LinearGradientBrush(
                    Color.FromArgb(220, 6, 7, 11),
                    Color.FromArgb(0, 6, 7, 11),
                    90)
            };
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var backBtn = CinemaTheme.CreateGlassButton("返回", "back", 36, 13);
            backBtn.ToolTip = "返回片库 (Esc)";
            backBtn.Click += delegate { ClosePlayer(); };
            Grid.SetColumn(backBtn, 0);
            topGrid.Children.Add(backBtn);

            var titleStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 16, 0)
            };
            _titleText = new TextBlock
            {
                FontSize = 17.5,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 560,
                VerticalAlignment = VerticalAlignment.Center
            };
            _epText = new TextBlock
            {
                FontSize = 14,
                Foreground = CinemaTheme.Accent2Brush,
                Margin = new Thickness(10, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleStack.Children.Add(_titleText);
            titleStack.Children.Add(_epText);
            Grid.SetColumn(titleStack, 1);
            topGrid.Children.Add(titleStack);

            var topRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var resBadgeBorder = new Border
            {
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(175, 14, 17, 27)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 5, 11, 5),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _resBadge = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.Accent2Brush,
                Text = "准备中"
            };
            resBadgeBorder.Child = _resBadge;
            resBadgeBorder.Cursor = Cursors.Hand;
            resBadgeBorder.ToolTip = "点击查看实时视频信息与码率 (快捷键 I)";
            resBadgeBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ToggleStatsOverlay();
            };
            topRight.Children.Add(resBadgeBorder);

            // Subtle cinema wall clock
            var clockBorder = new Border
            {
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(145, 14, 17, 27)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _clockText = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = CinemaTheme.MutedBrush,
                Text = DateTime.Now.ToString("HH:mm")
            };
            clockBorder.Child = _clockText;
            topRight.Children.Add(clockBorder);

            _infoToggleBtn = CinemaTheme.CreateGlassButton("信息", "info", 34, 12.5);
            _infoToggleBtn.Margin = new Thickness(0, 0, 8, 0);
            _infoToggleBtn.ToolTip = "视频信息与实时码率 (I)";
            _infoToggleBtn.Click += delegate { ToggleStatsOverlay(); };
            topRight.Children.Add(_infoToggleBtn);

            _epToggleBtn = CinemaTheme.CreateGlassButton("选集", "list", 34, 13);
            _epToggleBtn.Visibility = Visibility.Collapsed;
            _epToggleBtn.Click += delegate { ToggleEpisodeDrawer(); };
            topRight.Children.Add(_epToggleBtn);

            Grid.SetColumn(topRight, 2);
            topGrid.Children.Add(topRight);
            _topBar.Child = topGrid;
            _root.Children.Add(_topBar);

            /* ---------------- LIVE VIDEO STATS / BITRATE HUD ---------------- */
            var statsSurface = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(232, 10, 12, 20)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 12, 16, 12)
            };
            var statsStack = new StackPanel();
            var statsHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            statsHead.Children.Add(new TextBlock
            {
                Text = "视频参数与实时码率  (按 I 切换)",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.Accent2Brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            var statsClose = CinemaTheme.CreateIconButton("close", 24, 12);
            statsClose.HorizontalAlignment = HorizontalAlignment.Right;
            statsClose.Click += delegate { SetStatsVisible(false); };
            statsHead.Children.Add(statsClose);
            statsStack.Children.Add(statsHead);
            statsStack.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(0, 0, 0, 8) });
            _statsBodyText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = 12,
                LineHeight = 20,
                Foreground = CinemaTheme.TextBrush,
                TextWrapping = TextWrapping.Wrap,
                Text = "正在读取媒体流参数…"
            };
            statsStack.Children.Add(_statsBodyText);
            statsSurface.Child = statsStack;
            _statsCard = WrapCrispShadowCard(statsSurface, 22, 6, 0.62);
            _statsCard.HorizontalAlignment = HorizontalAlignment.Left;
            _statsCard.VerticalAlignment = VerticalAlignment.Top;
            _statsCard.Margin = new Thickness(26, 78, 0, 0);
            _statsCard.MinWidth = 330;
            _statsCard.MaxWidth = 450;
            _statsCard.Visibility = Visibility.Collapsed;
            _root.Children.Add(_statsCard);

            /* ---------------- LOADING & ERROR OVERLAYS ---------------- */
            _loadingOverlay = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(Color.FromArgb(236, 13, 16, 26)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24, 16, 26, 16),
                Visibility = Visibility.Collapsed
            };
            var loadStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // 3 pulsing amber wave dots
            var dotsWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            for (int di = 0; di < 3; di++)
            {
                var dot = new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = CinemaTheme.AccentBrush,
                    Margin = new Thickness(di == 0 ? 0 : 5, 0, 0, 0),
                    Opacity = 0.35
                };
                var pulse = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(520))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromMilliseconds(di * 160),
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                dot.BeginAnimation(UIElement.OpacityProperty, pulse);
                dotsWrap.Children.Add(dot);
            }
            _loadingText = new TextBlock { Text = "正在缓冲视频流…", FontSize = 14, Foreground = CinemaTheme.TextBrush, FontWeight = FontWeights.SemiBold };
            loadStack.Children.Add(dotsWrap);
            loadStack.Children.Add(_loadingText);
            _loadingOverlay.Child = loadStack;
            _root.Children.Add(_loadingOverlay);

            /* ---------------- CENTER INTERACTION FEEDBACK BADGE ---------------- */
            _centerBadgeScale = new ScaleTransform(0.85, 0.85);
            _centerBadge = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 86,
                Height = 86,
                CornerRadius = new CornerRadius(43),
                Background = new SolidColorBrush(Color.FromArgb(220, 13, 16, 26)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1.2),
                Padding = new Thickness(20, 0, 20, 0),
                Opacity = 0,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _centerBadgeScale
            };
            _centerBadgeContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _centerBadge.Child = _centerBadgeContent;
            _root.Children.Add(_centerBadge);

            /* ---------------- TOP-CENTER VOLUME HUD CAPSULE ---------------- */
            _volHud = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 76, 0, 0),
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(236, 13, 16, 26)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 9, 16, 9),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var volHudRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var volHudIcon = CinemaTheme.MakeIcon("volume", 16, CinemaTheme.AccentBrush);
            volHudIcon.Margin = new Thickness(0, 0, 10, 0);
            volHudRow.Children.Add(volHudIcon);
            var volHudTrack = new Border
            {
                Width = 110,
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            _volHudFill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 110,
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = CinemaTheme.AccentBrush
            };
            volHudTrack.Child = _volHudFill;
            volHudRow.Children.Add(volHudTrack);
            _volHudText = new TextBlock
            {
                Text = "100%",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                Margin = new Thickness(10, 0, 0, 0),
                MinWidth = 36
            };
            volHudRow.Children.Add(_volHudText);
            _volHud.Child = volHudRow;
            _root.Children.Add(_volHud);

            _errorOverlay = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(240, 16, 19, 30)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(28, 24, 28, 24),
                MaxWidth = 440,
                Visibility = Visibility.Collapsed
            };
            var errStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            errStack.Children.Add(new TextBlock
            {
                Text = "播放遇到问题",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            });
            _errorText = new TextBlock
            {
                Text = "",
                FontSize = 13.5,
                Foreground = CinemaTheme.MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 18)
            };
            errStack.Children.Add(_errorText);
            var errBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var retryBtn = CinemaTheme.CreateIvoryButton("重新加载", "refresh", 38, 13.5);
            retryBtn.Click += delegate { ReloadCurrentAsync(true); };
            errBtns.Children.Add(retryBtn);
            var switchResBtn = CinemaTheme.CreateGlassButton("切换清晰度", null, 38, 13.5);
            switchResBtn.Margin = new Thickness(10, 0, 0, 0);
            switchResBtn.Click += delegate
            {
                _errorOverlay.Visibility = Visibility.Collapsed;
                OpenPopup("quality");
            };
            errBtns.Children.Add(switchResBtn);
            errStack.Children.Add(errBtns);
            _errorOverlay.Child = errStack;
            _root.Children.Add(_errorOverlay);

            /* ---------------- CORNER STATUS TOAST ---------------- */
            _toastTx = new TranslateTransform(0, 10);
            _toastPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(34, 0, 0, 134),
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(240, 14, 17, 27)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(15, 8, 15, 8),
                Opacity = 0,
                RenderTransform = _toastTx,
                IsHitTestVisible = false
            };
            _toastText = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.Accent2Brush };
            _toastPill.Child = _toastText;
            _root.Children.Add(_toastPill);

            /* ---------------- SIGNATURE FLOATING CINEMA GLASS DOCK ---------------- */
            _bottomBarTx = new TranslateTransform(0, 0);
            _bottomArea = new Grid
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                RenderTransform = _bottomBarTx
            };
            // Soft bottom cinema vignette behind the floating capsule dock
            _bottomArea.Children.Add(new Border
            {
                Height = 165,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(
                    Color.FromArgb(0, 6, 7, 11),
                    Color.FromArgb(210, 6, 7, 11),
                    90)
            });

            var bottomBarSurface = new Border
            {
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(22, 12, 22, 14),
                Background = new SolidColorBrush(Color.FromArgb(228, 13, 16, 26)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            var botStack = new StackPanel();

            // Elastic Glowing Amber Timeline with hover tooltip
            _seekHitArea = new Grid { Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            _seekTrack = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(58, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            _seekBuffered = new Border
            {
                Height = 4,
                Width = 0,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(105, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            _seekPlayed = new Border
            {
                Height = 4,
                Width = 0,
                CornerRadius = new CornerRadius(3),
                Background = new LinearGradientBrush(Color.FromRgb(229, 154, 36), Color.FromRgb(255, 213, 128), 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            _seekKnob = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = CinemaTheme.Accent2Brush,
                Stroke = CinemaTheme.DarkTextBrush,
                StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0,
                Effect = new DropShadowEffect { Color = Color.FromRgb(245, 181, 71), BlurRadius = 10, ShadowDepth = 0, Opacity = 0.85 }
            };
            _seekTooltip = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(240, 14, 17, 27)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -32, 0, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _seekTooltipText = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.Accent2Brush };
            _seekTooltip.Child = _seekTooltipText;

            _seekHitArea.Children.Add(_seekTrack);
            _seekHitArea.Children.Add(_seekBuffered);
            _seekHitArea.Children.Add(_seekPlayed);
            _seekHitArea.Children.Add(_seekKnob);
            _seekHitArea.Children.Add(_seekTooltip);

            _seekHitArea.MouseEnter += delegate
            {
                var expand = new DoubleAnimation(7, TimeSpan.FromMilliseconds(160)) { EasingFunction = _easeOut };
                _seekTrack.BeginAnimation(FrameworkElement.HeightProperty, expand);
                _seekBuffered.BeginAnimation(FrameworkElement.HeightProperty, expand);
                _seekPlayed.BeginAnimation(FrameworkElement.HeightProperty, expand);
                _seekKnob.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)));
            };
            _seekHitArea.MouseLeave += delegate
            {
                if (!_isDraggingSeek)
                {
                    var shrink = new DoubleAnimation(4, TimeSpan.FromMilliseconds(180)) { EasingFunction = _easeOut };
                    _seekTrack.BeginAnimation(FrameworkElement.HeightProperty, shrink);
                    _seekBuffered.BeginAnimation(FrameworkElement.HeightProperty, shrink);
                    _seekPlayed.BeginAnimation(FrameworkElement.HeightProperty, shrink);
                    _seekKnob.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)));
                    _seekTooltip.Visibility = Visibility.Collapsed;
                }
            };
            _seekHitArea.MouseLeftButtonDown += OnSeekMouseDown;
            _seekHitArea.MouseMove += OnSeekMouseMove;
            _seekHitArea.MouseLeftButtonUp += OnSeekMouseUp;

            botStack.Children.Add(_seekHitArea);

            // Controls row
            var ctrlGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftCtrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _playBtn = CinemaTheme.CreateIconButton("pause", 42, 22);
            _playBtn.ToolTip = "播放 / 暂停 (空格)";
            _playBtn.Click += delegate { TogglePlayPauseWithFeedback(); };
            leftCtrl.Children.Add(_playBtn);

            var rw10Btn = MakeCompactSeekBtn("-10s", -10);
            var ff10Btn = MakeCompactSeekBtn("+10s", 10);
            leftCtrl.Children.Add(rw10Btn);
            leftCtrl.Children.Add(ff10Btn);

            _prevBtn = CinemaTheme.CreateIconButton("skipPrev", 36, 18);
            _prevBtn.ToolTip = "上一集";
            _prevBtn.Visibility = Visibility.Collapsed;
            _prevBtn.Click += delegate { PlayAdjacentEpisode(-1); };
            leftCtrl.Children.Add(_prevBtn);

            _nextBtn = CinemaTheme.CreateIconButton("skipNext", 36, 18);
            _nextBtn.ToolTip = "下一集";
            _nextBtn.Visibility = Visibility.Collapsed;
            _nextBtn.Click += delegate { PlayAdjacentEpisode(1); };
            leftCtrl.Children.Add(_nextBtn);

            _muteBtn = CinemaTheme.CreateIconButton("volume", 36, 18);
            _muteBtn.Margin = new Thickness(6, 0, 0, 0);
            _muteBtn.ToolTip = "静音 (M)";
            _muteBtn.Click += delegate
            {
                _muted = !_muted;
                _mpv.SetMute(_muted);
                UpdateVolumeIcon();
                ShowVolumeHud();
            };
            leftCtrl.Children.Add(_muteBtn);

            _volSlider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = _volume,
                Width = 82,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 12, 0),
                IsMoveToPointEnabled = true
            };
            _volSlider.ValueChanged += delegate
            {
                _volume = _volSlider.Value;
                if (_volume > 0 && _muted)
                {
                    _muted = false;
                    _mpv.SetMute(false);
                }
                _mpv.SetVolume(_volume);
                _store.SavePref("volume", Math.Round(_volume));
                UpdateVolumeIcon();
            };
            leftCtrl.Children.Add(_volSlider);

            _timeText = new TextBlock
            {
                Text = "00:00 / 00:00",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = CinemaTheme.TextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            leftCtrl.Children.Add(_timeText);

            _remainText = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Foreground = CinemaTheme.Muted2Brush,
                Margin = new Thickness(8, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            leftCtrl.Children.Add(_remainText);

            Grid.SetColumn(leftCtrl, 0);
            ctrlGrid.Children.Add(leftCtrl);

            var rightCtrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _speedBtn = MakePlayerPillBtn("1×");
            _speedBtn.ToolTip = "播放倍速";
            _speedBtn.Click += delegate { TogglePopup("speed"); };
            rightCtrl.Children.Add(_speedBtn);

            _audioBtn = MakePlayerPillBtn("音轨");
            _audioBtn.Visibility = Visibility.Collapsed;
            _audioBtn.Click += delegate { TogglePopup("audio"); };
            rightCtrl.Children.Add(_audioBtn);

            _subBtn = MakePlayerPillBtn("字幕", "subtitles");
            _subBtn.ToolTip = "字幕轨道与设置";
            _subBtn.Click += delegate { TogglePopup("sub"); };
            rightCtrl.Children.Add(_subBtn);

            _qualityBtn = MakePlayerPillBtn("清晰度");
            _qualityBtn.ToolTip = "切换视频清晰度";
            _qualityBtn.Click += delegate { TogglePopup("quality"); };
            rightCtrl.Children.Add(_qualityBtn);

            _settingsBtn = MakePlayerPillBtn("画面", "settings");
            _settingsBtn.ToolTip = "播放与画面调节（亮度 / 对比度 / 饱和度 / 比例 / 信息）";
            _settingsBtn.Click += delegate { TogglePopup("settings"); };
            rightCtrl.Children.Add(_settingsBtn);

            _fsBtn = CinemaTheme.CreateIconButton("maximize", 38, 18);
            _fsBtn.Margin = new Thickness(4, 0, 0, 0);
            _fsBtn.ToolTip = "全屏 (F)";
            _fsBtn.Click += delegate
            {
                if (_onToggleFullscreen != null) _onToggleFullscreen();
                UpdateFullscreenIcon();
            };
            rightCtrl.Children.Add(_fsBtn);

            Grid.SetColumn(rightCtrl, 1);
            ctrlGrid.Children.Add(rightCtrl);
            botStack.Children.Add(ctrlGrid);
            bottomBarSurface.Child = botStack;
            _bottomBar = WrapCrispShadowCard(bottomBarSurface, 28, 8, 0.62);
            _bottomBar.VerticalAlignment = VerticalAlignment.Bottom;
            _bottomBar.Margin = new Thickness(26, 0, 26, 20);
            _bottomArea.Children.Add(_bottomBar);
            _root.Children.Add(_bottomArea);

            /* ---------------- POPUP BACKDROP & ANIMATED CONTAINER ---------------- */
            _popupBackdrop = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Visibility = Visibility.Collapsed
            };
            _popupBackdrop.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ClosePopups();
            };
            _root.Children.Add(_popupBackdrop);

            _popupTx = new TranslateTransform(0, 12);
            _popupScale = new ScaleTransform(0.97, 0.97);
            var popGroup = new TransformGroup();
            popGroup.Children.Add(_popupScale);
            popGroup.Children.Add(_popupTx);

            var popupSurface = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(248, 15, 18, 29)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10)
            };
            var popScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _popupContent = new StackPanel();
            popScroll.Content = _popupContent;
            popupSurface.Child = popScroll;

            // Keep DropShadowEffect on a dedicated sibling backing border so WPF never rasterizes popup text blurry!
            _popupContainer = WrapCrispShadowCard(popupSurface, 26, 8, 0.64);
            _popupContainer.HorizontalAlignment = HorizontalAlignment.Right;
            _popupContainer.VerticalAlignment = VerticalAlignment.Bottom;
            _popupContainer.Margin = new Thickness(0, 0, 32, 118);
            _popupContainer.MinWidth = 250;
            _popupContainer.MaxWidth = 350;
            _popupContainer.MaxHeight = 460;
            _popupContainer.Opacity = 0;
            _popupContainer.RenderTransformOrigin = new Point(1.0, 1.0);
            _popupContainer.RenderTransform = popGroup;
            _popupContainer.Visibility = Visibility.Collapsed;
            _root.Children.Add(_popupContainer);

            /* ---------------- ANIMATED EPISODE DRAWER ---------------- */
            _drawerTx = new TranslateTransform(350, 0);
            var drawerSurface = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(248, 12, 14, 22)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(20)
            };
            var epDock = new DockPanel();
            var epHead = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            epHead.Children.Add(new TextBlock
            {
                Text = "选集播放",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            var epClose = CinemaTheme.CreateIconButton("close", 32, 15);
            epClose.HorizontalAlignment = HorizontalAlignment.Right;
            epClose.Click += delegate { ClosePopups(); };
            epHead.Children.Add(epClose);
            DockPanel.SetDock(epHead, Dock.Top);
            epDock.Children.Add(epHead);

            _seasonBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(_seasonBar, Dock.Top);
            epDock.Children.Add(_seasonBar);

            var epScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _episodeGrid = new WrapPanel();
            epScroll.Content = _episodeGrid;
            epDock.Children.Add(epScroll);
            drawerSurface.Child = epDock;
            _episodeDrawer = WrapCrispShadowCard(drawerSurface, 28, 0, 0.66);
            _episodeDrawer.HorizontalAlignment = HorizontalAlignment.Right;
            _episodeDrawer.VerticalAlignment = VerticalAlignment.Stretch;
            _episodeDrawer.Width = 346;
            _episodeDrawer.RenderTransform = _drawerTx;
            _episodeDrawer.Visibility = Visibility.Collapsed;
            _root.Children.Add(_episodeDrawer);

            /* ---------------- INTERACTIONS ---------------- */
            _subClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime()) };
            _subClickTimer.Tick += delegate
            {
                _subClickTimer.Stop();
                if (_subDragZone.IsVisible) TogglePlayPauseWithFeedback();
            };
            _subDragZone.MouseEnter += delegate { UpdateSubDragHint(); };
            _subDragZone.MouseLeave += delegate { UpdateSubDragHint(); };
            _subDragZone.MouseLeftButtonDown += OnSubMouseDown;
            _subDragZone.MouseMove += OnSubMouseMove;
            _subDragZone.MouseLeftButtonUp += OnSubMouseUp;
            _subDragZone.LostMouseCapture += delegate
            {
                if (_subDragging) SaveSubPosition();
                _subDragging = false;
                UpdateSubDragHint();
            };
            _root.SizeChanged += delegate { LayoutSubDragZone(); };
            _topBar.SizeChanged += delegate { LayoutSubDragZone(); };
            _bottomBar.SizeChanged += delegate { LayoutSubDragZone(); };
            _popupBackdrop.IsVisibleChanged += delegate { UpdateSubDragZone(); };
            _popupContainer.IsVisibleChanged += delegate { UpdateSubDragZone(); };
            _episodeDrawer.IsVisibleChanged += delegate { UpdateSubDragZone(); };
            _errorOverlay.IsVisibleChanged += delegate { UpdateSubDragZone(); };
            _root.IsVisibleChanged += delegate { UpdateSubDragZone(); };
            _root.MouseMove += delegate
            {
                WakeUi();
            };
            _root.MouseLeftButtonDown += OnRootMouseDown;
            _root.MouseWheel += OnRootMouseWheel;
            PreviewKeyDown += OnOverlayKeyDown;
            Drop += OnSubtitleDrop;

            /* ---------------- TIMERS ---------------- */
            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _pollTimer.Tick += OnPollTick;

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _hideTimer.Tick += delegate
            {
                _hideTimer.Stop();
                if (!string.IsNullOrEmpty(_openPopup) || _episodeDrawerOpen || _isDraggingSeek || _subDragZone.IsMouseCaptured) return;
                if (_mpv.IsReady && !_mpv.GetPaused()) SetUiVisible(false);
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                _toastPill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _easeIn });
                _toastTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _easeIn });
            };

            _volHudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _volHudTimer.Tick += delegate
            {
                _volHudTimer.Stop();
                _volHud.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = _easeIn });
            };
        }

        private static Grid WrapCrispShadowCard(Border contentSurface, double blurRadius, double shadowDepth, double opacity)
        {
            var host = new Grid { UseLayoutRounding = true, SnapsToDevicePixels = true };
            var shadow = new Border
            {
                CornerRadius = contentSurface.CornerRadius,
                Background = new SolidColorBrush(Color.FromArgb(220, 8, 10, 16)),
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = blurRadius,
                    ShadowDepth = shadowDepth,
                    Opacity = opacity
                }
            };
            contentSurface.Effect = null;
            host.Children.Add(shadow);
            host.Children.Add(contentSurface);
            return host;
        }

        private Button MakeCompactSeekBtn(string label, double deltaSec)
        {
            var btn = new Button
            {
                Content = new TextBlock
                {
                    Text = label,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = CinemaTheme.MutedBrush
                },
                Height = 30,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(2, 0, 2, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = deltaSec < 0 ? "快退 10 秒 (←)" : "快进 10 秒 (→)",
                Template = CinemaTheme.RoundedButtonTemplate(15)
            };
            btn.MouseEnter += delegate
            {
                btn.Background = CinemaTheme.GlassLightBrush;
                ((TextBlock)btn.Content).Foreground = CinemaTheme.Accent2Brush;
            };
            btn.MouseLeave += delegate
            {
                btn.Background = Brushes.Transparent;
                ((TextBlock)btn.Content).Foreground = CinemaTheme.MutedBrush;
            };
            btn.Click += delegate { SeekWithFeedback(deltaSec); };
            return btn;
        }

        private void TogglePlayPauseWithFeedback()
        {
            bool willPause = !_mpv.GetPaused();
            _mpv.TogglePause();
            ShowCenterFeedback(willPause ? "pause" : "play", willPause ? "已暂停" : "继续播放");
            WakeUi();
        }

        private void SeekWithFeedback(double deltaSec)
        {
            _mpv.SeekRelative(deltaSec);
            string txt = deltaSec > 0 ? ("+" + (int)deltaSec + "s") : ((int)deltaSec + "s");
            ShowCenterFeedback(deltaSec > 0 ? "skipNext" : "skipPrev", txt);
            WakeUi();
        }

        private void ShowCenterFeedback(string iconName, string label)
        {
            _centerBadgeContent.Children.Clear();
            var ic = CinemaTheme.MakeIcon(iconName, 26, CinemaTheme.Accent2Brush);
            _centerBadgeContent.Children.Add(ic);
            if (!string.IsNullOrEmpty(label))
            {
                _centerBadgeContent.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 15,
                    FontWeight = FontWeights.Bold,
                    Foreground = CinemaTheme.TextBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                });
            }

            var fade = new DoubleAnimationUsingKeyFrames();
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.96, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), _easeOut));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.96, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(620)), _easeIn));
            _centerBadge.BeginAnimation(UIElement.OpacityProperty, fade);

            var scaleX = new DoubleAnimationUsingKeyFrames();
            scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(0.76, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140)), _easeOut));
            scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(620)), _easeIn));
            _centerBadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
            _centerBadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleX.Clone());
        }

        private void ShowVolumeHud()
        {
            double pct = _muted ? 0 : Math.Max(0, Math.Min(100, _volume));
            _volHudFill.Width = 110.0 * (pct / 100.0);
            _volHudText.Text = _muted ? "静音" : (Math.Round(pct) + "%");
            _volHud.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = _easeOut });
            _volHudTimer.Stop();
            _volHudTimer.Start();
        }

        private Button MakePlayerPillBtn(string text, string iconName = null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconName))
            {
                var ic = CinemaTheme.MakeIcon(iconName, 16, CinemaTheme.TextBrush);
                ic.Margin = new Thickness(0, 0, 6, 0);
                sp.Children.Add(ic);
            }
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = CinemaTheme.TextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            var btn = new Button
            {
                Content = sp,
                Height = 34,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(4, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(17)
            };
            btn.MouseEnter += delegate { btn.Background = CinemaTheme.GlassHoverBrush; };
            btn.MouseLeave += delegate { btn.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
            return btn;
        }

        private static void SetPillBtnText(Button btn, string text, string iconName = null, bool active = false)
        {
            var fg = active ? CinemaTheme.Accent2Brush : CinemaTheme.TextBrush;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconName))
            {
                var ic = CinemaTheme.MakeIcon(iconName, 16, fg);
                ic.Margin = new Thickness(0, 0, 6, 0);
                sp.Children.Add(ic);
            }
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });
            btn.Content = sp;
            btn.BorderBrush = active ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush;
        }

        public void SyncBoundsTo(FrameworkElement hostElement)
        {
            if (hostElement == null || !IsVisible) return;
            try
            {
                if (PresentationSource.FromVisual(hostElement) == null) return;
                Point topLeft = hostElement.PointToScreen(new Point(0, 0));
                var source = PresentationSource.FromVisual(hostElement);
                double dpiX = source.CompositionTarget.TransformToDevice.M11;
                double dpiY = source.CompositionTarget.TransformToDevice.M22;
                Left = topLeft.X / dpiX;
                Top = topLeft.Y / dpiY;
                Width = Math.Max(100, hostElement.ActualWidth);
                Height = Math.Max(100, hostElement.ActualHeight);
            }
            catch { }
        }

        public void OpenMedia(MediaItem item, MediaFile file)
        {
            Keyboard.ClearFocus();
            InputMethod.SetIsInputMethodEnabled(this, false);
            _item = item;
            _file = file ?? (item.Files.Count > 0 ? item.Files[0] : null);
            if (_file == null) return;

            _cloudSubs = item.Subtitles != null ? new List<SubtitleTrack>(item.Subtitles) : new List<SubtitleTrack>();
            _onlineSubs = new List<OnlineSubtitleCandidate>();
            _activeExternalSubPath = "";
            _activeCloudSubFid = "";
            _activeOnlineSubUrl = "";
            _externalSubIsAutoOnline = false;
            _userManualSubOverride = false;
            _detectedHardsub = string.Equals(_store.GetPrefStr("hardsub:" + _file.Fid, ""), "1", StringComparison.Ordinal);
            _hardsubGuardRunning = false;
            _onlineSubSearched = false;
            _onlineSubSearching = false;
            _subDelay = 0.0;
            _subEnabled = true;
            _reattachSubPending = false;
            _selectedSubIsExternal = false;
            _subtitleRevision++;
            ApplySubPosition();
            _eofHandled = false;
            _lastDuration = 0;
            _lastTimePos = 0;

            _titleText.Text = item.DisplayTitle;
            _epText.Text = (item.Kind == "tv" && _file.Episode.HasValue)
                ? ("第 " + _file.Episode.Value + " 集")
                : "";

            bool isMultiEp = item.Kind == "tv" && item.Files.Count > 1;
            _epToggleBtn.Visibility = isMultiEp ? Visibility.Visible : Visibility.Collapsed;
            _prevBtn.Visibility = isMultiEp && GetAdjacentEpisode(-1) != null ? Visibility.Visible : Visibility.Collapsed;
            _nextBtn.Visibility = isMultiEp && GetAdjacentEpisode(1) != null ? Visibility.Visible : Visibility.Collapsed;
            if (isMultiEp) _activeSeason = _file.Season ?? item.Season ?? 1;

            ClosePopups();
            WakeUi();
            UpdateFullscreenIcon();
            _pollTimer.Start();

            ReloadCurrentAsync(false);
        }

        private bool Is115Current()
        {
            if (_file != null && !string.IsNullOrEmpty(_file.Provider))
                return string.Equals(_file.Provider, "115", StringComparison.OrdinalIgnoreCase);
            return _item != null && string.Equals(_item.Provider, "115", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsBaiduCurrent()
        {
            if (_file != null && !string.IsNullOrEmpty(_file.Provider))
                return string.Equals(_file.Provider, "baidu", StringComparison.OrdinalIgnoreCase);
            return _item != null && string.Equals(_item.Provider, "baidu", StringComparison.OrdinalIgnoreCase);
        }

        private string ResolvePlayableUrl(VideoVariant variant)
        {
            if (variant == null || string.IsNullOrEmpty(variant.Url)) return "";
            bool isRaw = string.Equals(variant.Resolution, "raw", StringComparison.OrdinalIgnoreCase)
                || string.Equals(variant.Resolution, "original", StringComparison.OrdinalIgnoreCase)
                || string.Equals(variant.Format, "direct", StringComparison.OrdinalIgnoreCase);
            if (!isRaw) return variant.Url;

            // Route raw cloud direct links through built-in multi-connection bounded-Range accelerator
            // (eliminates single-connection ~100 KB/s throttling on Quark non-SVIP & speeds up 4K HDR/Remux seeking!)
            string ck, ua, rf, orig;
            if (Is115Current())
            {
                ck = !string.IsNullOrEmpty(variant.Cookie) ? variant.Cookie : (_net115 != null ? _net115.Cookie : "");
                ua = !string.IsNullOrEmpty(variant.UserAgent) ? variant.UserAgent : Netdisk115Client.UA_115_BROWSER;
                rf = !string.IsNullOrEmpty(variant.Referer) ? variant.Referer : Netdisk115Client.REFERER_115;
                orig = Netdisk115Client.ORIGIN_115;
            }
            else if (IsBaiduCurrent())
            {
                ck = !string.IsNullOrEmpty(variant.Cookie) ? variant.Cookie : (_baidu != null ? _baidu.Cookie : "");
                ua = !string.IsNullOrEmpty(variant.UserAgent) ? variant.UserAgent : BaiduClient.UA_BAIDU_DOWNLOAD;
                rf = !string.IsNullOrEmpty(variant.Referer) ? variant.Referer : BaiduClient.REFERER_BAIDU;
                orig = BaiduClient.ORIGIN_BAIDU;
            }
            else
            {
                ck = _quark != null ? _quark.Cookie : "";
                ua = !string.IsNullOrEmpty(variant.UserAgent) ? variant.UserAgent : QuarkClient.PC_CLIENT_UA;
                rf = !string.IsNullOrEmpty(variant.Referer) ? variant.Referer : "https://pan.quark.cn/";
                orig = "https://pan.quark.cn";
            }
            long knownSize = variant.Size > 0 ? variant.Size : (_file != null ? _file.Size : 0);
            string ext = (_file != null && !string.IsNullOrEmpty(_file.Ext)) ? _file.Ext : "mkv";
            bool use115 = Is115Current();
            bool useBaidu = IsBaiduCurrent();
            string refreshFid = _file != null ? _file.Fid : "";
            Func<CancellationToken, Task<string>> refreshCb = null;
            Func<CancellationToken, Task<Tuple<string, string>>> refreshAuthCb = null;
            if (!string.IsNullOrEmpty(refreshFid))
            {
                if (use115 && _net115 != null)
                {
                    refreshCb = async delegate(CancellationToken ct)
                    {
                        var r = await _net115.GetDownloadUrlWithCookieAsync(refreshFid, true, ct).ConfigureAwait(false);
                        return r != null ? r.Item1 : null;
                    };
                    refreshAuthCb = async delegate(CancellationToken ct)
                    {
                        return await _net115.GetDownloadUrlWithCookieAsync(refreshFid, true, ct).ConfigureAwait(false);
                    };
                }
                else if (useBaidu && _baidu != null)
                {
                    string bdPath = _file != null ? (!string.IsNullOrEmpty(_file.Path) ? _file.Path : _file.PickCode) : "";
                    refreshCb = async delegate(CancellationToken ct)
                    {
                        try
                        {
                            var r = await _baidu.GetPlayStreamAsync(refreshFid, bdPath, "original", true, ct).ConfigureAwait(false);
                            if (r == null || r.All == null) return null;
                            var v = r.All.Find(delegate(VideoVariant x) { return x.IsOriginal || string.Equals(x.Resolution, "original", StringComparison.OrdinalIgnoreCase) || string.Equals(x.Resolution, "raw", StringComparison.OrdinalIgnoreCase); });
                            return v != null ? v.Url : null;
                        }
                        catch { return null; }
                    };
                    refreshAuthCb = async delegate(CancellationToken ct)
                    {
                        try
                        {
                            var r = await _baidu.GetPlayStreamAsync(refreshFid, bdPath, "original", true, ct).ConfigureAwait(false);
                            if (r == null || r.All == null) return null;
                            var v = r.All.Find(delegate(VideoVariant x) { return x.IsOriginal || string.Equals(x.Resolution, "original", StringComparison.OrdinalIgnoreCase) || string.Equals(x.Resolution, "raw", StringComparison.OrdinalIgnoreCase); });
                            if (v == null || string.IsNullOrEmpty(v.Url)) return null;
                            return Tuple.Create(v.Url, !string.IsNullOrEmpty(v.Cookie) ? v.Cookie : _baidu.Cookie);
                        }
                        catch { return null; }
                    };
                }
                else if (_quark != null)
                {
                    refreshCb = async delegate(CancellationToken ct)
                    {
                        return await _quark.GetDownloadUrlAsync(refreshFid, true, ct).ConfigureAwait(false);
                    };
                }
            }
            try
            {
                string proxyUrl = LocalStreamProxy.Instance.RegisterStream(variant.Url, ck, ua, rf, orig, knownSize, ext, refreshCb, refreshAuthCb);
                _pendingProxyUrl = proxyUrl;
                return proxyUrl;
            }
            catch
            {
                _pendingProxyUrl = "";
                return variant.Url;
            }
        }

        private void CommitActiveProxyUrl()
        {
            string next = _pendingProxyUrl ?? "";
            _pendingProxyUrl = "";
            string prev = _activeProxyUrl ?? "";
            _activeProxyUrl = next;
            if (!string.IsNullOrEmpty(prev) && !string.Equals(prev, next, StringComparison.Ordinal))
            {
                try { LocalStreamProxy.Instance.UnregisterStream(prev); } catch { }
            }
        }

        private void ApplyHeadersForCurrentVariant()
        {
            if (Is115Current())
            {
                string ck = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.Cookie))
                    ? _currentVariant.Cookie : (_net115 != null ? _net115.Cookie : "");
                string ua = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.UserAgent))
                    ? _currentVariant.UserAgent : Netdisk115Client.UA_115_BROWSER;
                string rf = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.Referer))
                    ? _currentVariant.Referer : Netdisk115Client.REFERER_115;
                _mpv.SetCookieHeaders(ck, rf, Netdisk115Client.ORIGIN_115, ua);
            }
            else if (IsBaiduCurrent())
            {
                string ck = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.Cookie))
                    ? _currentVariant.Cookie : (_baidu != null ? _baidu.Cookie : "");
                string ua = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.UserAgent))
                    ? _currentVariant.UserAgent : BaiduClient.UA_BAIDU_DOWNLOAD;
                string rf = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.Referer))
                    ? _currentVariant.Referer : BaiduClient.REFERER_BAIDU;
                _mpv.SetCookieHeaders(ck, rf, BaiduClient.ORIGIN_BAIDU, ua);
            }
            else
            {
                string ua = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.UserAgent))
                    ? _currentVariant.UserAgent : QuarkClient.WEB_UA;
                string rf = (_currentVariant != null && !string.IsNullOrEmpty(_currentVariant.Referer))
                    ? _currentVariant.Referer : "https://pan.quark.cn/";
                _mpv.SetCookieHeaders(_quark.Cookie, rf, "https://pan.quark.cn", ua);
            }
        }

        private static bool IsChineseSubTrack(MpvTrackInfo t)
        {
            string s = ((t.Lang ?? "") + " " + (t.Title ?? "")).ToLowerInvariant();
            return System.Text.RegularExpressions.Regex.IsMatch(s, @"(zh|chi|chs|cht|zho|cmn|\bsc\b|\btc\b|中文|简|繁|双语|中英|国语)");
        }

        private async Task EnsureBestEmbeddedSubtitleAsync(int gen)
        {
            for (int i = 0; i < 36; i++)
            {
                if (gen != _loadGeneration) return;
                if (_mpv.GetDuration() > 0 && _mpv.GetInt64("video-params/w", 0) > 0) break;
                await Task.Delay(250);
            }
            if (gen != _loadGeneration || !_subEnabled || !string.IsNullOrEmpty(_activeExternalSubPath)) return;
            if (_detectedHardsub || _userManualSubOverride) return;
            int rev = _subtitleRevision;

            var embSubs = _mpv.GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "sub" && !t.External; });
            // Wait up to 1.25s extra for demuxer soft tracks to populate before assuming none exist
            for (int w = 0; w < 5 && embSubs.Count == 0; w++)
            {
                await Task.Delay(250);
                if (gen != _loadGeneration || rev != _subtitleRevision || _detectedHardsub || _userManualSubOverride || !_subEnabled || !string.IsNullOrEmpty(_activeExternalSubPath)) return;
                embSubs = _mpv.GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "sub" && !t.External; });
            }
            if (gen != _loadGeneration || rev != _subtitleRevision || _detectedHardsub || _userManualSubOverride) return;

            if (embSubs.Count > 0)
            {
                var sel = embSubs.Find(delegate(MpvTrackInfo t) { return t.Selected; });
                var zhBest = embSubs.Find(IsChineseSubTrack);
                var pick = zhBest ?? sel ?? embSubs[0];
                if (pick != null)
                {
                    _mpv.RemoveExternalSubtitles();
                    _mpv.SetSubTrack(pick.Id);
                    _mpv.SetSubVisible(true);
                    _mpv.SetSubScale(_subScale);
                    _mpv.SetSubDelay(_subDelay);
                    UpdateSubBtnState();
                }
                return;
            }

            // Priority 2: Explicit cloud folder subtitle matching this file
            if (_cloudSubs.Count > 0)
            {
                bool isTv = _item != null && _item.Kind == "tv";
                var defSub = MediaParser.PickBestSubtitleForFile(_cloudSubs, _file, isTv);
                if (defSub != null)
                {
                    await AttachCloudSubtitleAsync(defSub, gen, true, false);
                    return;
                }
            }

            // Priority 3 & 4: Hardcoded check -> timeline-verified online fallback
            await EnsureOnlineSubtitleFallbackAsync(gen, true);
        }

        private async Task AttachOnlineSubtitleAsync(OnlineSubtitleCandidate sub, int gen, bool silent = false, bool isManual = true)
        {
            if (sub == null) return;
            int rev = _subtitleRevision;
            try
            {
                for (int i = 0; i < 40; i++)
                {
                    if (gen != _loadGeneration || rev != _subtitleRevision) return;
                    if (_mpv.GetDuration() > 0 && _mpv.GetInt64("video-params/w", 0) > 0) break;
                    await Task.Delay(250);
                }
                if (gen != _loadGeneration || rev != _subtitleRevision) return;

                double vidDur = _mpv.GetDuration();
                string localPath = await OnlineSubtitleService.DownloadToLocalAsync(_store, sub, vidDur, CancellationToken.None);
                if (gen != _loadGeneration || rev != _subtitleRevision || (!isManual && _userManualSubOverride) || string.IsNullOrEmpty(localPath))
                {
                    if (!silent && gen == _loadGeneration) ShowToast("在线字幕文件无效或时间轴不匹配");
                    return;
                }
                if (isManual)
                {
                    _userManualSubOverride = true;
                    _subtitleRevision++;
                    if (_file != null) _store.SavePref("hardsub:" + _file.Fid, "");
                }
                _externalSubIsAutoOnline = !isManual;
                _activeExternalSubPath = localPath;
                _activeOnlineSubUrl = sub.Url;
                _activeCloudSubFid = "";
                _subEnabled = true;

                _mpv.RemoveExternalSubtitles();
                _mpv.AddSubtitle(localPath, true);
                _mpv.SetSubVisible(true);
                _mpv.SetSubScale(_subScale);
                _mpv.SetSubDelay(_subDelay);
                UpdateSubBtnState();
                string shortTitle = System.IO.Path.GetFileNameWithoutExtension(sub.Name);
                if (shortTitle.Length > 24) shortTitle = shortTitle.Substring(0, 24) + "…";
                ShowToast(silent ? ("已自动匹配在线字幕：" + shortTitle) : ("已切换在线字幕：" + shortTitle));
            }
            catch (Exception ex)
            {
                if (!silent) ShowToast("在线字幕加载失败：" + ex.Message);
            }
        }

        private async Task<HardsubPairResult> CaptureAndAnalyzePairAsync(int gen, string tag)
        {
            if (gen != _loadGeneration || !_mpv.IsReady) return null;
            string tmpDir = System.IO.Path.Combine(_store.LogDir, "hs_probe");
            string p1 = System.IO.Path.Combine(tmpDir, tag + "_a.png");
            string p2 = System.IO.Path.Combine(tmpDir, tag + "_b.png");
            try
            {
                bool ok1 = _mpv.CaptureRawVideoFrame(p1);
                if (!ok1) return null;
                RawVideoFrame f1 = HardsubDetector.DecodeImageFile(p1);
                if (f1 == null) return null;
                await Task.Delay(360);
                if (gen != _loadGeneration || !_mpv.IsReady) return null;
                bool ok2 = _mpv.CaptureRawVideoFrame(p2);
                if (!ok2) return null;
                RawVideoFrame f2 = HardsubDetector.DecodeImageFile(p2);
                if (f2 == null) return null;
                return HardsubDetector.CompareFramePair(f1, f2);
            }
            catch
            {
                return null;
            }
            finally
            {
                try { if (File.Exists(p1)) File.Delete(p1); } catch { }
                try { if (File.Exists(p2)) File.Delete(p2); } catch { }
            }
        }

        private void ConfirmDetectedHardsub(int gen, string fid)
        {
            if (gen != _loadGeneration || _userManualSubOverride) return;
            _detectedHardsub = true;
            if (!string.IsNullOrEmpty(fid)) _store.SavePref("hardsub:" + fid, "1");
            if (_externalSubIsAutoOnline)
            {
                _activeExternalSubPath = "";
                _activeOnlineSubUrl = "";
                _activeCloudSubFid = "";
                _externalSubIsAutoOnline = false;
                _subEnabled = false;
                _mpv.SetSubTrack(0);
                _mpv.SetSubVisible(false);
                _mpv.RemoveExternalSubtitles();
                UpdateSubBtnState();
                ShowToast("检测到视频内嵌硬字幕，已自动关闭重叠的在线字幕");
            }
        }

        private void DetachAutoOnlineOnCaptureFailure(int gen)
        {
            if (gen != _loadGeneration || _userManualSubOverride) return;
            if (_externalSubIsAutoOnline)
            {
                _activeExternalSubPath = "";
                _activeOnlineSubUrl = "";
                _activeCloudSubFid = "";
                _externalSubIsAutoOnline = false;
                _subEnabled = false;
                _mpv.SetSubTrack(0);
                _mpv.SetSubVisible(false);
                _mpv.RemoveExternalSubtitles();
                UpdateSubBtnState();
                ShowToast("当前画面无法检测硬字幕，已取消自动在线字幕以避免重叠，可在字幕菜单手动选择");
            }
        }

        private async void RunHardsubGuardAsync(int gen, string fid, string attachedSubPath)
        {
            if (_hardsubGuardRunning || string.IsNullOrEmpty(fid)) return;
            _hardsubGuardRunning = true;
            try
            {
                var subProbeTimes = OnlineSubtitleService.ExtractDialogueProbeTimes(attachedSubPath);
                int samples = 0;
                int captureFailures = 0;
                HardsubPairResult firstFullFrameHit = null;
                double firstFullFrameHitSec = -1;

                while (gen == _loadGeneration && samples < 6 && !_userManualSubOverride && _externalSubIsAutoOnline)
                {
                    await Task.Delay(3500);
                    if (gen != _loadGeneration || _userManualSubOverride || !_externalSubIsAutoOnline) return;
                    if (!_mpv.IsReady || _mpv.GetPaused() || _mpv.GetDuration() <= 0) continue;

                    double pos = _mpv.GetTimePos();
                    if (pos < 8.0) continue;
                    // Align closer to dialogue timestamps when one falls shortly ahead
                    for (int pi = 0; pi < subProbeTimes.Count; pi++)
                    {
                        double delta = subProbeTimes[pi] - pos;
                        if (delta > 0.3 && delta <= 2.2)
                        {
                            await Task.Delay((int)(delta * 1000));
                            break;
                        }
                    }
                    if (gen != _loadGeneration || _userManualSubOverride || !_externalSubIsAutoOnline || _mpv.GetPaused()) continue;

                    samples++;
                    var pair = await CaptureAndAnalyzePairAsync(gen, "g_" + gen + "_" + samples);
                    if (pair == null)
                    {
                        if (gen != _loadGeneration || _userManualSubOverride || !_externalSubIsAutoOnline) return;
                        captureFailures++;
                        if (captureFailures >= 2)
                        {
                            DetachAutoOnlineOnCaptureFailure(gen);
                            return;
                        }
                        continue;
                    }
                    captureFailures = 0;

                    if (pair.ConfirmedLetterbox)
                    {
                        ConfirmDetectedHardsub(gen, fid);
                        return;
                    }
                    if (pair.HasFullFrameCandidate)
                    {
                        double nowPos = _mpv.GetTimePos();
                        if (firstFullFrameHit == null)
                        {
                            firstFullFrameHit = pair;
                            firstFullFrameHitSec = nowPos;
                        }
                        else if (Math.Abs(nowPos - firstFullFrameHitSec) >= 2.5 &&
                                 HardsubDetector.HasSubtitleChangedBetween(firstFullFrameHit, pair))
                        {
                            ConfirmDetectedHardsub(gen, fid);
                            return;
                        }
                    }
                }

                if (gen == _loadGeneration && samples >= 6 && !_detectedHardsub && !_userManualSubOverride)
                {
                    string curCache = _store.GetPrefStr("hardsub:" + fid, "");
                    if (string.IsNullOrEmpty(curCache)) _store.SavePref("hardsub:" + fid, "0");
                }
            }
            catch { }
            finally
            {
                _hardsubGuardRunning = false;
            }
        }

        private async Task EnsureOnlineSubtitleFallbackAsync(int gen, bool forceAutoAttach, bool forceRefresh = false)
        {
            if (_item == null || _file == null) return;

            for (int i = 0; i < 24; i++)
            {
                if (gen != _loadGeneration) return;
                if (_mpv.GetDuration() > 0 && _mpv.GetInt64("video-params/w", 0) > 0) break;
                await Task.Delay(250);
            }
            if (gen != _loadGeneration) return;

            double videoDur = _mpv.GetDuration();
            int rev = _subtitleRevision;
            string cachedHs = _store.GetPrefStr("hardsub:" + _file.Fid, "");
            if (forceAutoAttach && !_userManualSubOverride)
            {
                if (cachedHs == "1")
                {
                    _detectedHardsub = true;
                    _subEnabled = false;
                    UpdateSubBtnState();
                    return;
                }
                if (HardsubDetector.HasExplicitHardsubFilename(_file.Name) && cachedHs != "0")
                {
                    _detectedHardsub = true;
                    _store.SavePref("hardsub:" + _file.Fid, "1");
                    _subEnabled = false;
                    UpdateSubBtnState();
                    ShowToast("检测到内嵌硬字幕片源，已跳过在线字幕");
                    return;
                }
            }

            if ((!_onlineSubSearched || forceRefresh) && !_onlineSubSearching)
            {
                _onlineSubSearching = true;
                try
                {
                    var found = await OnlineSubtitleService.SearchAsync(_item, _file, _net115, CancellationToken.None, videoDur);
                    if (gen == _loadGeneration && rev == _subtitleRevision)
                    {
                        _onlineSubs = found ?? new List<OnlineSubtitleCandidate>();
                        _onlineSubSearched = true;
                    }
                }
                catch { }
                finally
                {
                    _onlineSubSearching = false;
                }
            }

            if (forceAutoAttach && gen == _loadGeneration && rev == _subtitleRevision && _subEnabled && !_userManualSubOverride && !_detectedHardsub &&
                string.IsNullOrEmpty(_activeExternalSubPath) && _onlineSubs.Count > 0)
            {
                // Quick 2-frame pre-check before attaching if past opening credits
                if (cachedHs != "0" && _mpv.GetTimePos() > 6.0 && !_mpv.GetPaused())
                {
                    var prePair = await CaptureAndAnalyzePairAsync(gen, "pre_" + gen);
                    if (gen != _loadGeneration || rev != _subtitleRevision || _userManualSubOverride || _detectedHardsub) return;
                    if (prePair == null)
                    {
                        _subEnabled = false;
                        UpdateSubBtnState();
                        ShowToast("当前画面无法检测硬字幕，已暂不自动挂载在线字幕，可在字幕菜单手动选择");
                        return;
                    }
                    if (prePair.ConfirmedLetterbox)
                    {
                        _detectedHardsub = true;
                        _store.SavePref("hardsub:" + _file.Fid, "1");
                        _subEnabled = false;
                        UpdateSubBtnState();
                        ShowToast("检测到视频内嵌硬字幕，已跳过在线字幕");
                        return;
                    }
                }

                for (int idx = 0; idx < Math.Min(3, _onlineSubs.Count); idx++)
                {
                    if (gen != _loadGeneration || rev != _subtitleRevision || !_subEnabled || _userManualSubOverride || !string.IsNullOrEmpty(_activeExternalSubPath)) break;
                    string dl = await OnlineSubtitleService.DownloadToLocalAsync(_store, _onlineSubs[idx], videoDur, CancellationToken.None);
                    if (!string.IsNullOrEmpty(dl) && gen == _loadGeneration && rev == _subtitleRevision && !_userManualSubOverride && !_detectedHardsub)
                    {
                        _activeExternalSubPath = dl;
                        _activeOnlineSubUrl = _onlineSubs[idx].Url;
                        _activeCloudSubFid = "";
                        _externalSubIsAutoOnline = true;
                        _mpv.RemoveExternalSubtitles();
                        _mpv.AddSubtitle(dl, true);
                        _mpv.SetSubVisible(true);
                        _mpv.SetSubScale(_subScale);
                        _mpv.SetSubDelay(_subDelay);
                        UpdateSubBtnState();
                        string shortTitle = System.IO.Path.GetFileNameWithoutExtension(_onlineSubs[idx].Name);
                        if (shortTitle.Length > 24) shortTitle = shortTitle.Substring(0, 24) + "…";
                        ShowToast("已自动匹配在线字幕：" + shortTitle);
                        if (cachedHs != "0")
                            RunHardsubGuardAsync(gen, _file.Fid, dl);
                        break;
                    }
                }
            }
        }

        private async void ReloadCurrentAsync(bool forceRefresh)
        {
            int gen = ++_loadGeneration;
            _errorOverlay.Visibility = Visibility.Collapsed;
            ShowLoading(Is115Current() ? "正在从 115 获取高清视频流…" : (IsBaiduCurrent() ? "正在从百度网盘获取高清视频流…" : "正在获取高清视频流…"));

            try
            {
                string prefRes = _store.GetPrefStr("quality", "auto");
                if (Is115Current() && _net115 != null)
                {
                    _streamInfo = await _net115.GetPlayStreamAsync(_file.Fid, prefRes, forceRefresh);
                    if (gen != _loadGeneration) return;
                }
                else if (IsBaiduCurrent() && _baidu != null)
                {
                    string bdPath = !string.IsNullOrEmpty(_file.Path) ? _file.Path : _file.PickCode;
                    _streamInfo = await _baidu.GetPlayStreamAsync(_file.Fid, bdPath, prefRes, forceRefresh);
                    if (gen != _loadGeneration) return;
                }
                else
                {
                    _streamInfo = await _quark.GetTranscodeStreamAsync(_file.Fid, prefRes, forceRefresh);
                    if (gen != _loadGeneration) return;

                    if (_streamInfo == null || _streamInfo.Selected == null)
                    {
                        string dlUrl = await _quark.GetDownloadUrlAsync(_file.Fid, forceRefresh);
                        if (gen != _loadGeneration) return;
                        var directVar = new VideoVariant
                        {
                            Resolution = "raw",
                            Url = dlUrl,
                            Format = "direct",
                            UserAgent = QuarkClient.PC_CLIENT_UA,
                            Referer = "https://pan.quark.cn/"
                        };
                        _streamInfo = new PlayStreamInfo
                        {
                            Fid = _file.Fid,
                            Selected = directVar,
                            All = new List<VideoVariant> { directVar }
                        };
                    }
                }

                _currentVariant = _streamInfo.Selected;
                UpdateQualityLabel();

                // Compute resume position
                double startSec = 0;
                var saved = _store.GetFileProgress(_item.Id, _file.Fid);
                if (saved != null && saved.Time > 20 && (saved.Duration <= 0 || saved.Time < saved.Duration - 20))
                {
                    startSec = saved.Time;
                    ShowToast("已从 " + FmtTime(startSec) + " 继续播放");
                }

                ApplyHeadersForCurrentVariant();
                _mpv.SetVolume(_volume);
                _mpv.SetMute(_muted);
                _mpv.SetSpeed(_speed);
                _mpv.SetSubScale(_subScale);
                _mpv.SetSubDelay(_subDelay);
                _mpv.SetBrightness(_vidBrightness);
                _mpv.SetContrast(_vidContrast);
                _mpv.SetSaturation(_vidSaturation);
                _mpv.SetGamma(_vidGamma);
                _mpv.SetAspectMode(_aspectMode);
                _mpv.SetAudioChannels(_store.GetPrefStr("audioChannels", "auto-safe"));
                _mpv.SetHwdec(_hwdecEnabled);
                SetPillBtnText(_speedBtn, _speed.ToString("0.##", CultureInfo.InvariantCulture) + "×");
                UpdateSettingsBtnState();
                UpdateVolumeIcon();

                PrepareSubtitleForStream();
                string playUrl = ResolvePlayableUrl(_currentVariant);
                CommitActiveProxyUrl();
                _mpv.LoadMedia(playUrl, startSec);

                // Priority (1) Embedded soft track -> (2) Explicit cloud folder sub -> (3) Hardsub check -> (4) Online fallback
                await EnsureBestEmbeddedSubtitleAsync(gen);
            }
            catch (Exception ex)
            {
                if (gen != _loadGeneration) return;
                HideLoading();
                ShowError(ex.Message);
            }
        }

        private static SubtitleTrack PickBestSubtitleForFile(List<SubtitleTrack> subs, MediaFile file)
        {
            return MediaParser.PickBestSubtitleForFile(subs, file, file != null && file.Episode.HasValue);
        }

        private async Task AttachCloudSubtitleAsync(SubtitleTrack sub, int gen, bool silent = false, bool isManual = true)
        {
            if (sub == null) return;
            int rev = _subtitleRevision;
            try
            {
                string localPath;
                if (string.Equals(sub.Provider, "baidu", StringComparison.OrdinalIgnoreCase) && _baidu != null)
                    localPath = await _baidu.DownloadSubtitleToLocalAsync(sub);
                else if (string.Equals(sub.Provider, "115", StringComparison.OrdinalIgnoreCase) && _net115 != null)
                    localPath = await _net115.DownloadSubtitleToLocalAsync(sub);
                else
                    localPath = await _quark.DownloadSubtitleToLocalAsync(sub);
                if (gen != _loadGeneration || rev != _subtitleRevision) return;
                if (!isManual && (_userManualSubOverride || !_subEnabled || _detectedHardsub)) return;
                if (string.IsNullOrEmpty(localPath)) return;
                if (isManual)
                {
                    _userManualSubOverride = true;
                    _subtitleRevision++;
                    if (_file != null) _store.SavePref("hardsub:" + _file.Fid, "");
                }
                _externalSubIsAutoOnline = false;
                _activeExternalSubPath = localPath;
                _activeCloudSubFid = sub.Fid;
                _activeOnlineSubUrl = "";
                _subEnabled = true;

                // Wait until mpv has opened the video stream before calling sub-add
                for (int i = 0; i < 40; i++)
                {
                    if (gen != _loadGeneration || rev != _subtitleRevision) return;
                    if (_mpv.GetDuration() > 0 && _mpv.GetInt64("video-params/w", 0) > 0) break;
                    await Task.Delay(250);
                }
                if (gen != _loadGeneration || rev != _subtitleRevision) return;
                _mpv.RemoveExternalSubtitles();
                _mpv.AddSubtitle(localPath, true);
                _mpv.SetSubScale(_subScale);
                _mpv.SetSubDelay(_subDelay);
                UpdateSubBtnState();
                ShowToast(silent ? ("已加载字幕：" + System.IO.Path.GetFileNameWithoutExtension(sub.Name)) : ("已切换字幕：" + System.IO.Path.GetFileNameWithoutExtension(sub.Name)));
            }
            catch (Exception ex)
            {
                if (!silent) ShowToast("字幕加载失败：" + ex.Message);
            }
        }

        private async void SwitchResolution(VideoVariant target)
        {
            if (target == null || _streamInfo == null) return;
            ClosePopups();

            double keepTime = _mpv.GetTimePos();
            if (keepTime <= 0) keepTime = _lastTimePos;
            bool wasPaused = _mpv.GetPaused();

            // Snapshot active audio & embedded subtitle selection before reloading stream
            var preTracks = _mpv.GetTracks();
            var activeAudio = preTracks.Find(delegate(MpvTrackInfo t) { return t.Type == "audio" && t.Selected; });
            var activeEmbSub = preTracks.Find(delegate(MpvTrackInfo t) { return t.Type == "sub" && t.Selected && !t.External; });
            string keepAudioKey = (activeAudio != null && (!string.IsNullOrEmpty(activeAudio.Lang) || !string.IsNullOrEmpty(activeAudio.Title)))
                ? (activeAudio.Lang + "|" + activeAudio.Title) : "";
            string keepEmbSubKey = (activeEmbSub != null && string.IsNullOrEmpty(_activeExternalSubPath))
                ? (activeEmbSub.Lang + "|" + activeEmbSub.Title) : "";
            bool wasAutoOnline = _externalSubIsAutoOnline && !_userManualSubOverride;

            _currentVariant = target;
            _store.SavePref("quality", target.Resolution);
            UpdateQualityLabel();
            ShowLoading("正在切换至 " + target.DisplayLabel + "…");

            int gen = ++_loadGeneration;
            try
            {
                // Refresh URL if close to expiry
                if (_streamInfo.ExpiresAt - JsonHelper.NowMs() < 60000)
                {
                    if (Is115Current() && _net115 != null)
                        _streamInfo = await _net115.GetPlayStreamAsync(_file.Fid, target.Resolution, true);
                    else if (IsBaiduCurrent() && _baidu != null)
                        _streamInfo = await _baidu.GetPlayStreamAsync(_file.Fid, !string.IsNullOrEmpty(_file.Path) ? _file.Path : _file.PickCode, target.Resolution, true);
                    else
                        _streamInfo = await _quark.GetTranscodeStreamAsync(_file.Fid, target.Resolution, true);
                    if (gen != _loadGeneration) return;
                    if (_streamInfo != null && _streamInfo.Selected != null)
                        _currentVariant = _streamInfo.Selected;
                }

                ApplyHeadersForCurrentVariant();
                _reattachSubPending = !string.IsNullOrEmpty(_activeExternalSubPath);
                string playUrl = ResolvePlayableUrl(_currentVariant);
                CommitActiveProxyUrl();
                PrepareSubtitleForStream();
                _mpv.LoadMedia(playUrl, keepTime);
                if (wasPaused) _mpv.SetPaused(true);

                // Wait for new stream URL to load, then enforce single-subtitle state, audio track & speed
                string targetUrl = playUrl;
                await Task.Delay(350);
                for (int i = 0; i < 64; i++)
                {
                    if (gen != _loadGeneration) return;
                    await Task.Delay(250);
                    string curPath = _mpv.GetString("path") ?? "";
                    if ((curPath == targetUrl || i >= 4) && _mpv.GetDuration() > 0 && _mpv.GetInt64("video-params/w", 0) > 0)
                    {
                        await Task.Delay(450);
                        if (gen != _loadGeneration) return;
                        _mpv.SetSpeed(_speed);

                        var postSubs = _mpv.GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "sub" && !t.External; });
                        if (!_subEnabled && (_userManualSubOverride || postSubs.Count == 0))
                        {
                            _mpv.SetSubTrack(0);
                            _mpv.SetSubVisible(false);
                        }
                        else if (postSubs.Count > 0 && !(_detectedHardsub && !_userManualSubOverride) &&
                                 (!_subEnabled || wasAutoOnline || string.IsNullOrEmpty(_activeExternalSubPath)))
                        {
                            // Target resolution has embedded soft subtitle: drop auto-online fallback and use embedded soft sub
                            _subEnabled = true;
                            _activeExternalSubPath = "";
                            _activeOnlineSubUrl = "";
                            _externalSubIsAutoOnline = false;
                            _mpv.RemoveExternalSubtitles();
                            var matchSub = !string.IsNullOrEmpty(keepEmbSubKey)
                                ? postSubs.Find(delegate(MpvTrackInfo t) { return (t.Lang + "|" + t.Title) == keepEmbSubKey; })
                                : null;
                            if (matchSub == null)
                                matchSub = postSubs.Find(IsChineseSubTrack) ?? postSubs[0];
                            if (matchSub != null)
                            {
                                _mpv.SetSubTrack(matchSub.Id);
                                _mpv.SetSubVisible(true);
                                _mpv.SetSubScale(_subScale);
                                _mpv.SetSubDelay(_subDelay);
                            }
                        }
                        else if (_reattachSubPending && !string.IsNullOrEmpty(_activeExternalSubPath))
                        {
                            _mpv.RemoveExternalSubtitles();
                            _mpv.AddSubtitle(_activeExternalSubPath, true);
                            _mpv.SetSubVisible(true);
                            _mpv.SetSubScale(_subScale);
                            _mpv.SetSubDelay(_subDelay);
                        }
                        else
                        {
                            bool attached = false;
                            if (_cloudSubs.Count > 0)
                            {
                                bool isTvSub = _item != null && _item.Kind == "tv";
                                var defSub = MediaParser.PickBestSubtitleForFile(_cloudSubs, _file, isTvSub);
                                if (defSub != null)
                                {
                                    await AttachCloudSubtitleAsync(defSub, gen, true, false);
                                    attached = true;
                                }
                            }
                            if (!attached && !_detectedHardsub)
                            {
                                await EnsureOnlineSubtitleFallbackAsync(gen, true);
                            }
                        }

                        var postAudios = _mpv.GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "audio"; });
                        if (!string.IsNullOrEmpty(keepAudioKey))
                        {
                            var matchAud = postAudios.Find(delegate(MpvTrackInfo t) { return (t.Lang + "|" + t.Title) == keepAudioKey; });
                            if (matchAud != null && !matchAud.Selected)
                                _mpv.SetAudioTrack(matchAud.Id);
                        }
                        else if (postAudios.Count > 0 && !postAudios.Exists(delegate(MpvTrackInfo t) { return t.Selected; }))
                        {
                            _mpv.SetAudioTrack(postAudios[0].Id);
                        }

                        UpdateSubBtnState();
                        HideLoading();
                        break;
                    }
                }
                ShowToast("已切换至 " + _currentVariant.DisplayLabel + (_currentVariant.Height > 0 ? " (" + _currentVariant.Height + "p)" : ""));
            }
            catch (Exception ex)
            {
                HideLoading();
                ShowError("切换清晰度失败：" + ex.Message);
            }
            finally
            {
                _reattachSubPending = false;
                UpdateSubDragZone();
            }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (!_mpv.IsReady) return;

            double dur = _mpv.GetDuration();
            double pos = _mpv.GetTimePos();
            double cache = _mpv.GetCacheEnd();
            bool paused = _mpv.GetPaused();
            bool buffering = _mpv.IsBuffering();

            if (dur > 0)
            {
                _lastDuration = dur;
                HideLoading();
            }
            if (pos > 0) _lastTimePos = pos;

            if (buffering && !paused && _errorOverlay.Visibility != Visibility.Visible)
                ShowLoading("正在缓冲…");
            else if (dur > 0)
                HideLoading();

            // Update Play/Pause icon
            _playBtn.Content = CinemaTheme.MakeIcon(paused ? "play" : "pause", 22, CinemaTheme.TextBrush);

            // Live resolution badge from mpv video-params
            long vw = _mpv.GetInt64("video-params/w", 0);
            long vh = _mpv.GetInt64("video-params/h", 0);
            if (vw > 0 && vh > 0)
            {
                string tag = _currentVariant != null ? _currentVariant.ShortLabel : "";
                _resBadge.Text = (tag.Length > 0 ? tag + " · " : "") + vw + "×" + vh;
            }

            if (_statsVisible)
            {
                _statsPollCounter++;
                if (_statsPollCounter >= 3)
                {
                    _statsPollCounter = 0;
                    RefreshStatsCard();
                }
            }

            // Show audio button whenever at least 1 audio track is available
            var tracks = _mpv.GetTracks();
            UpdateSubBtnState(tracks);
            int audioCount = tracks.Count(delegate(MpvTrackInfo t) { return t.Type == "audio"; });
            _audioBtn.Visibility = audioCount >= 1 ? Visibility.Visible : Visibility.Collapsed;

            // Update timeline visuals & live cinema clock
            double displayPos = _isDraggingSeek ? _dragSeekTime : pos;
            _timeText.Text = FmtTime(displayPos) + " / " + FmtTime(_lastDuration);
            _clockText.Text = DateTime.Now.ToString("HH:mm");
            if (_lastDuration > displayPos + 1)
                _remainText.Text = "剩余 " + FmtTime(_lastDuration - displayPos);
            else
                _remainText.Text = "";

            double trackW = _seekHitArea.ActualWidth;
            if (trackW > 0 && _lastDuration > 0)
            {
                double pct = Math.Max(0, Math.Min(1, displayPos / _lastDuration));
                double bufPct = Math.Max(0, Math.Min(1, cache / _lastDuration));
                _seekPlayed.Width = trackW * pct;
                _seekBuffered.Width = trackW * bufPct;
                _seekKnob.Margin = new Thickness(Math.Max(0, Math.Min(trackW - 14, trackW * pct - 7)), 0, 0, 0);
            }

            // Periodically save progress every 5s
            long now = JsonHelper.NowMs();
            if (_item != null && _file != null && _lastDuration > 30 && pos > 5 && now - _lastProgressSaveMs >= 5000)
            {
                _lastProgressSaveMs = now;
                _store.SaveProgress(_item.Id, _file.Fid, pos, _lastDuration);
            }

            // Auto advance next episode on EOF
            if (_mpv.IsEofReached() && !_eofHandled && _lastDuration > 10)
            {
                _eofHandled = true;
                SaveProgressNow();
                var next = GetAdjacentEpisode(1);
                if (next != null)
                {
                    ShowToast("即将播放下一集…");
                    OpenMedia(_item, next);
                }
                else
                {
                    WakeUi();
                }
            }
        }

        private void UpdateQualityLabel()
        {
            if (_currentVariant == null) return;
            SetPillBtnText(_qualityBtn, _currentVariant.ShortLabel);
            if (_currentVariant.Width > 0 && _currentVariant.Height > 0)
                _resBadge.Text = _currentVariant.ShortLabel + " · " + _currentVariant.Width + "×" + _currentVariant.Height;
            else
                _resBadge.Text = _currentVariant.DisplayLabel;
        }

        private void UpdateSubBtnState(List<MpvTrackInfo> tracks = null)
        {
            bool fromPoll = tracks != null;
            if (tracks == null) tracks = _mpv.GetTracks();
            bool external = tracks.Exists(delegate(MpvTrackInfo t) { return t.Type == "sub" && t.Selected && t.External; });
            if (fromPoll && external == _selectedSubIsExternal) return;
            _selectedSubIsExternal = external;
            bool active = _subEnabled && (!string.IsNullOrEmpty(_activeExternalSubPath) ||
                tracks.Exists(delegate(MpvTrackInfo t) { return t.Type == "sub" && t.Selected; }));
            SetPillBtnText(_subBtn, "字幕", "subtitles", active);
            ApplySubPosition();
            if (_openPopup == "sub") OpenPopup("sub");
        }

        private bool IsExternalSubtitleActive()
        {
            return _subEnabled && (!string.IsNullOrEmpty(_activeExternalSubPath) || _selectedSubIsExternal);
        }

        private void PrepareSubtitleForStream()
        {
            // A new stream can select an embedded track before the external file is reattached.
            _selectedSubIsExternal = false;
            _mpv.SetSubPos(100.0);
            _mpv.SetSubAlignX("center");
            UpdateSubDragZone();
        }

        private void ApplySubPosition()
        {
            bool external = IsExternalSubtitleActive() && (!_reattachSubPending || _selectedSubIsExternal);
            _mpv.SetSubPos(external ? _subPos : 100.0);
            _mpv.SetSubAlignX(external ? _subAlignX : "center");
            if (external && (Math.Abs(_subPos - 100.0) > 0.5 || _subAlignX != "center"))
                _mpv.SetSubAssOverride("force");
            else
                _mpv.SetSubAssOverride("no");
            UpdateSubDragZone();
        }

        private void SaveSubPosition()
        {
            _store.SavePref("subPos", _subPos);
            _store.SavePref("subAlignX", _subAlignX);
        }

        private void TuneSubPosition(double delta)
        {
            if (!IsExternalSubtitleActive()) return;
            _subPos = MpvVideoHost.ClampSubPos(_subPos + delta);
            ApplySubPosition();
            SaveSubPosition();
            OpenPopup("sub");
        }

        private void ResetSubPosition()
        {
            if (!IsExternalSubtitleActive()) return;
            _subPos = 100.0;
            _subAlignX = "center";
            ApplySubPosition();
            SaveSubPosition();
            if (_openPopup == "sub") OpenPopup("sub");
            ShowToast("已重置字幕位置");
        }

        private void UpdateSubDragZone()
        {
            bool visible = _root.IsVisible && IsExternalSubtitleActive() && (!_reattachSubPending || _selectedSubIsExternal) &&
                _popupBackdrop.Visibility != Visibility.Visible && _popupContainer.Visibility != Visibility.Visible &&
                _episodeDrawer.Visibility != Visibility.Visible && _errorOverlay.Visibility != Visibility.Visible;
            if (!visible)
            {
                _subClickTimer.Stop();
                if (_subDragZone.IsMouseCaptured) _subDragZone.ReleaseMouseCapture();
            }
            _subDragZone.IsEnabled = visible;
            _subDragZone.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible) LayoutSubDragZone();
        }

        private void LayoutSubDragZone()
        {
            if (_subDragZone.Visibility != Visibility.Visible) return;
            double h = _root.ActualHeight;
            double height = _subDragZone.Height;
            double bottom = Math.Max(0, h - height - (_uiVisible ? _bottomBar.ActualHeight + _bottomBar.Margin.Bottom : 0));
            double top = _uiVisible ? Math.Min(bottom, _topBar.ActualHeight) : 0;
            // Account for mpv's 48-unit lower margin and half a line on its 720-unit subtitle canvas.
            double y = h * (_subPos / 100.0 - 0.10) - height / 2;
            _subDragZone.Width = Math.Min(460, _root.ActualWidth * 0.40);
            _subDragZone.HorizontalAlignment = _subAlignX == "left" ? HorizontalAlignment.Left :
                _subAlignX == "right" ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            _subDragZone.Margin = new Thickness(0, Math.Max(top, Math.Min(bottom, y)), 0, 0);
        }

        private static readonly Brush SubDragOutline = new SolidColorBrush(Color.FromArgb(110, 255, 191, 79));

        private void UpdateSubDragHint()
        {
            bool show = _subDragZone.IsMouseOver || _subDragZone.IsMouseCaptured;
            _subDragZone.BorderBrush = show ? SubDragOutline : Brushes.Transparent;
            _subDragZone.Child.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        private void OnSubMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            _lastClickAt = DateTime.MinValue;
            _subDoubleClick = _subClickTimer.IsEnabled && e.ClickCount > 1;
            _subClickTimer.Stop();
            _subDragStart = e.GetPosition(_root);
            _subDragStartPos = _subPos;
            _subDragStartAlign = _subAlignX;
            _subDragging = false;
            _subDragZone.CaptureMouse();
        }

        private void OnSubMouseMove(object sender, MouseEventArgs e)
        {
            if (!_subDragZone.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            e.Handled = true;
            MoveSubtitle(e.GetPosition(_root));
        }

        private void MoveSubtitle(Point point)
        {
            Vector delta = point - _subDragStart;
            if (!_subDragging && delta.LengthSquared <= 36) return;
            _subDragging = true;
            _subPos = MpvVideoHost.ClampSubPos(_subDragStartPos + delta.Y * 100.0 / Math.Max(1, _root.ActualHeight));
            _mpv.SetSubPos(_subPos);

            // One deliberate sideways step moves to the adjacent alignment.
            double step = Math.Max(48, _root.ActualWidth * 0.12);
            int start = _subDragStartAlign == "left" ? -1 : _subDragStartAlign == "right" ? 1 : 0;
            int offset = start + (int)(delta.X / step);
            string align = offset < 0 ? "left" : offset > 0 ? "right" : "center";
            if (align != _subAlignX)
            {
                _subAlignX = align;
                _mpv.SetSubAlignX(align);
            }
            LayoutSubDragZone();
        }

        private void OnSubMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_subDragZone.IsMouseCaptured) return;
            e.Handled = true;
            MoveSubtitle(e.GetPosition(_root));
            bool dragged = _subDragging;
            // LostMouseCapture commits a drag once, including interrupted captures.
            _subDragZone.ReleaseMouseCapture();
            if (dragged)
            {
                if (_uiVisible) WakeUi();
            }
            else if (_subDoubleClick) ResetSubPosition();
            else _subClickTimer.Start();
        }

        private void UpdateVolumeIcon()
        {
            bool isOff = _muted || _volume <= 0.1;
            _muteBtn.Content = CinemaTheme.MakeIcon(isOff ? "volumeOff" : "volume", 18, CinemaTheme.TextBrush);
        }

        public void UpdateFullscreenIcon()
        {
            bool fs = _isFullscreen != null && _isFullscreen();
            _fsBtn.Content = CinemaTheme.MakeIcon(fs ? "minimize" : "maximize", 18, CinemaTheme.TextBrush);
        }

        /* ==================== POPUPS ==================== */

        private void TogglePopup(string kind)
        {
            if (_openPopup == kind) ClosePopups();
            else OpenPopup(kind);
        }

        private void OpenPopup(string kind)
        {
            bool alreadySameOpen = (_openPopup == kind && _popupContainer.Visibility == Visibility.Visible);
            if (_episodeDrawerOpen)
            {
                _episodeDrawerOpen = false;
                AnimateDrawer(false);
            }
            _openPopup = kind;
            _popupContent.Children.Clear();

            if (kind == "quality") BuildQualityPopup();
            else if (kind == "sub") BuildSubtitlePopup();
            else if (kind == "speed") BuildSpeedPopup();
            else if (kind == "audio") BuildAudioPopup();
            else if (kind == "settings") BuildSettingsPopup();

            _popupBackdrop.Visibility = Visibility.Visible;
            _popupContainer.Visibility = Visibility.Visible;
            if (!alreadySameOpen)
            {
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(190)) { EasingFunction = _easeOut };
                var slideUp = new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = _easeOut };
                var scaleIn = new DoubleAnimation(0.97, 1.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = _easeOut };
                scaleIn.Completed += delegate
                {
                    // Release animation clock so final matrix is exact 1:1 pixel-aligned (prevents WPF subpixel text blur)
                    if (_openPopup == kind)
                    {
                        _popupScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        _popupScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        _popupTx.BeginAnimation(TranslateTransform.YProperty, null);
                        _popupScale.ScaleX = 1.0;
                        _popupScale.ScaleY = 1.0;
                        _popupTx.Y = 0.0;
                    }
                };
                _popupContainer.BeginAnimation(UIElement.OpacityProperty, fadeIn);
                _popupTx.BeginAnimation(TranslateTransform.YProperty, slideUp);
                _popupScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleIn);
                _popupScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleIn.Clone());
            }
            else
            {
                _popupContainer.BeginAnimation(UIElement.OpacityProperty, null);
                _popupContainer.Opacity = 1.0;
                _popupScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _popupScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _popupTx.BeginAnimation(TranslateTransform.YProperty, null);
                _popupScale.ScaleX = 1.0;
                _popupScale.ScaleY = 1.0;
                _popupTx.Y = 0.0;
            }
            SetUiVisible(true);
            _hideTimer.Stop();
        }

        private void ToggleEpisodeDrawer()
        {
            if (_episodeDrawerOpen)
            {
                ClosePopups();
                return;
            }
            _openPopup = "";
            _popupContainer.Visibility = Visibility.Collapsed;
            _episodeDrawerOpen = true;
            BuildEpisodeDrawer();
            _popupBackdrop.Visibility = Visibility.Visible;
            AnimateDrawer(true);
            SetUiVisible(true);
            _hideTimer.Stop();
        }

        private void AnimateDrawer(bool open)
        {
            if (open)
            {
                _episodeDrawer.Visibility = Visibility.Visible;
                _drawerTx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(350.0, 0.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = _easeOut });
            }
            else
            {
                var slideOut = new DoubleAnimation(350.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = _easeIn };
                slideOut.Completed += delegate
                {
                    if (!_episodeDrawerOpen) _episodeDrawer.Visibility = Visibility.Collapsed;
                };
                _drawerTx.BeginAnimation(TranslateTransform.XProperty, slideOut);
            }
        }

        private void ClosePopups()
        {
            bool hadPopup = !string.IsNullOrEmpty(_openPopup);
            bool hadDrawer = _episodeDrawerOpen;
            _openPopup = "";
            _episodeDrawerOpen = false;
            _popupBackdrop.Visibility = Visibility.Collapsed;

            if (hadPopup)
            {
                var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = _easeIn };
                fadeOut.Completed += delegate
                {
                    if (string.IsNullOrEmpty(_openPopup)) _popupContainer.Visibility = Visibility.Collapsed;
                };
                _popupContainer.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                _popupTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = _easeIn });
            }
            else
            {
                _popupContainer.Visibility = Visibility.Collapsed;
            }

            if (hadDrawer) AnimateDrawer(false);
            else _episodeDrawer.Visibility = Visibility.Collapsed;

            WakeUi();
        }

        private void AddPopupHeader(string title)
        {
            _popupContent.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.Muted2Brush,
                Margin = new Thickness(10, 4, 10, 8)
            });
            _popupContent.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 0, 4, 6) });
        }

        private Button AddPopupItem(string label, string subLabel, bool active, Action onClick)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tb = new TextBlock
            {
                Text = label,
                FontSize = 13.5,
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                Foreground = active ? CinemaTheme.Accent2Brush : CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tb, 0);
            g.Children.Add(tb);

            if (!string.IsNullOrEmpty(subLabel))
            {
                var sb = new TextBlock
                {
                    Text = subLabel,
                    FontSize = 11.5,
                    Foreground = CinemaTheme.Muted2Brush,
                    Margin = new Thickness(10, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(sb, 1);
                g.Children.Add(sb);
            }

            if (active)
            {
                var ck = CinemaTheme.MakeIcon("check", 15, CinemaTheme.AccentBrush);
                ck.Margin = new Thickness(6, 0, 0, 0);
                Grid.SetColumn(ck, 2);
                g.Children.Add(ck);
            }

            var btn = new Button
            {
                Content = g,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 9, 10, 9),
                Background = active ? CinemaTheme.AccentSoftBrush : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Template = CinemaTheme.RoundedButtonTemplate(8)
            };
            btn.MouseEnter += delegate { if (!active) btn.Background = CinemaTheme.GlassLightBrush; };
            btn.MouseLeave += delegate { if (!active) btn.Background = Brushes.Transparent; };
            btn.Click += delegate { if (onClick != null) onClick(); };
            _popupContent.Children.Add(btn);
            return btn;
        }

        private void BuildQualityPopup()
        {
            AddPopupHeader("清晰度切换");
            if (_streamInfo == null || _streamInfo.All.Count == 0)
            {
                AddPopupItem("默认画质", "", true, delegate { ClosePopups(); });
                return;
            }
            foreach (var v in _streamInfo.All)
            {
                var localV = v;
                bool isCur = _currentVariant != null && string.Equals(_currentVariant.Resolution, localV.Resolution, StringComparison.OrdinalIgnoreCase);
                string dim;
                if (string.Equals(localV.Resolution, "raw", StringComparison.OrdinalIgnoreCase))
                {
                    dim = "原片真码率 / HDR / 内嵌字幕";
                }
                else
                {
                    dim = localV.Height > 0 ? (localV.Width + "×" + localV.Height) : "";
                    double normBr = NormalizeBitrateBps(localV.Bitrate);
                    if (normBr > 1000) dim += (dim.Length > 0 ? " · " : "") + FormatBitrate(normBr);
                    dim += (dim.Length > 0 ? " · " : "") + "云端转码";
                }
                AddPopupItem(localV.DisplayLabel, dim, isCur, delegate { SwitchResolution(localV); });
            }
        }

        private void BuildSpeedPopup()
        {
            AddPopupHeader("播放速度");
            double[] rates = { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 };
            foreach (var r in rates)
            {
                double lr = r;
                bool active = Math.Abs(_speed - lr) < 0.01;
                AddPopupItem(lr.ToString("0.##", CultureInfo.InvariantCulture) + "×", lr == 1.0 ? "正常" : "", active, delegate
                {
                    _speed = lr;
                    _mpv.SetSpeed(lr);
                    _store.SavePref("speed", lr);
                    SetPillBtnText(_speedBtn, lr.ToString("0.##", CultureInfo.InvariantCulture) + "×");
                    ShowToast("播放速度 " + lr.ToString("0.##", CultureInfo.InvariantCulture) + "×");
                    ClosePopups();
                });
            }
        }

        private void BuildAudioPopup()
        {
            AddPopupHeader("音轨与声道设置");
            var audios = _mpv.GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "audio"; });
            foreach (var a in audios)
            {
                var la = a;
                AddPopupItem(la.DisplayName, la.Codec.ToUpperInvariant(), la.Selected, delegate
                {
                    _mpv.SetAudioTrack(la.Id);
                    ShowToast("已切换音轨：" + la.DisplayName);
                    ClosePopups();
                });
            }
            bool stereoOn = string.Equals(_store.GetPrefStr("audioChannels", "auto-safe"), "stereo", StringComparison.OrdinalIgnoreCase);
            AddPopupItem("多声道转立体声 (修复无声)", stereoOn ? "已开启" : "关闭", stereoOn, delegate
            {
                string next = stereoOn ? "auto-safe" : "stereo";
                _mpv.SetAudioChannels(next);
                _store.SavePref("audioChannels", next);
                ShowToast(stereoOn ? "已恢复自动声道布局" : "已强制下混为 2.0 立体声");
                ClosePopups();
            });
        }

        private void ToggleStatsOverlay()
        {
            SetStatsVisible(!_statsVisible);
        }

        private void SetStatsVisible(bool visible)
        {
            _statsVisible = visible;
            _statsCard.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            _infoToggleBtn.BorderBrush = visible ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineStrongBrush;
            if (visible)
            {
                _statsPollCounter = 0;
                RefreshStatsCard();
            }
        }

        private void UpdateSettingsBtnState()
        {
            bool custom = Math.Abs(_vidBrightness) >= 0.5 || Math.Abs(_vidContrast) >= 0.5
                || Math.Abs(_vidSaturation) >= 0.5 || Math.Abs(_vidGamma) >= 0.5
                || _aspectMode != "auto" || !_hwdecEnabled;
            SetPillBtnText(_settingsBtn, "画面", "settings", custom);
        }

        private static string FormatCleanVideoCodec(string rawCodec, string rawFmt)
        {
            string s = (rawCodec ?? "").Trim();
            string lo = (s + " " + (rawFmt ?? "")).ToLowerInvariant();
            if (lo.Contains("hevc") || lo.Contains("h265") || lo.Contains("h.265")) return "H.265 (HEVC)";
            if (lo.Contains("h264") || lo.Contains("h.264") || lo.Contains("avc")) return "H.264 (AVC)";
            if (lo.Contains("av01") || lo.Contains("av1")) return "AV1";
            if (lo.Contains("vp9")) return "VP9";
            if (lo.Contains("mpeg2")) return "MPEG-2";
            if (lo.Contains("mpeg4")) return "MPEG-4";
            if (!string.IsNullOrEmpty(s)) return s.Length > 26 ? s.Substring(0, 26) + "…" : s;
            return !string.IsNullOrEmpty(rawFmt) ? rawFmt.ToUpperInvariant() : "读取中…";
        }

        private static string FormatBitDepthAndPixFmt(string pixFmt, string hwPixFmt)
        {
            string p = (pixFmt ?? "").Trim();
            string hw = (hwPixFmt ?? "").Trim();
            string eff = (!string.IsNullOrEmpty(hw) && (p.Equals("d3d11", StringComparison.OrdinalIgnoreCase)
                || p.Equals("dxva2_vld", StringComparison.OrdinalIgnoreCase)
                || p.Equals("cuda", StringComparison.OrdinalIgnoreCase)
                || p.Equals("vulkan", StringComparison.OrdinalIgnoreCase)
                || p.Equals("videotoolbox", StringComparison.OrdinalIgnoreCase))) ? hw : p;
            if (string.IsNullOrEmpty(eff)) return "";
            string lo = eff.ToLowerInvariant();
            if (lo.Contains("p010") || lo.Contains("10le") || lo.Contains("10be") || lo.Contains("p10")) return "10-bit (" + eff + ")";
            if (lo.Contains("p016") || lo.Contains("12le") || lo.Contains("12be")) return "12-bit (" + eff + ")";
            if (lo.Contains("nv12") || lo.Contains("yuv420p") || lo.Contains("yuvj420p")) return "8-bit (" + eff + ")";
            return eff;
        }

        private static double NormalizeBitrateBps(long rawBitrate)
        {
            if (rawBitrate <= 0) return 0;
            // Quark / 115 APIs occasionally report bitrate in kbps (e.g. 4500) instead of bps (4500000)
            return rawBitrate < 100000L ? rawBitrate * 1000.0 : (double)rawBitrate;
        }

        private void RefreshStatsCard()
        {
            if (!_mpv.IsReady) return;
            long vw = _mpv.GetInt64("video-params/w", 0);
            long vh = _mpv.GetInt64("video-params/h", 0);
            double fps = _mpv.GetDouble("container-fps", 0);
            double vfFps = _mpv.GetDouble("estimated-vf-fps", 0);
            string vCodec = FormatCleanVideoCodec(_mpv.GetString("video-codec"), _mpv.GetString("video-format"));
            string pixTag = FormatBitDepthAndPixFmt(_mpv.GetString("video-params/pixelformat"), _mpv.GetString("video-params/hw-pixelformat"));
            string prim = _mpv.GetString("video-params/primaries") ?? "";
            string gamma = _mpv.GetString("video-params/gamma") ?? "";
            double vBps = _mpv.GetDouble("video-bitrate", 0);
            double hlsBps = _mpv.GetDouble("hls-bitrate", 0);
            double aBps = _mpv.GetDouble("audio-bitrate", 0);
            long mpvFileBytes = _mpv.GetInt64("file-size", 0);
            long origFileBytes = (_file != null && _file.Size > 0) ? _file.Size : 0;
            long varBytes = (_currentVariant != null && _currentVariant.Size > 0) ? _currentVariant.Size : 0;
            bool isRaw = _currentVariant == null
                || string.Equals(_currentVariant.Resolution, "raw", StringComparison.OrdinalIgnoreCase)
                || string.Equals(_currentVariant.Format, "direct", StringComparison.OrdinalIgnoreCase);

            double dur = _mpv.GetDuration();
            if (dur <= 0) dur = _lastDuration;
            string aCodec = _mpv.GetString("audio-codec-name") ?? "";
            string aCh = _mpv.GetString("audio-params/channels") ?? "";
            long aRate = _mpv.GetInt64("audio-params/samplerate", 0);
            string hwdec = _mpv.GetString("hwdec-current") ?? "no";
            string curVo = _mpv.GetString("current-vo") ?? "";
            long drops = _mpv.GetInt64("frame-drop-count", 0) + _mpv.GetInt64("decoder-frame-drop-count", 0);
            double cacheSpeed = _mpv.GetDouble("cache-speed", 0);
            double cacheDur = _mpv.GetDouble("demuxer-cache-duration", 0);

            string provLabel = Is115Current() ? "115网盘" : (IsBaiduCurrent() ? "百度网盘" : "夸克网盘");
            string varLabel = _currentVariant != null ? _currentVariant.DisplayLabel : "默认流";
            string streamTag = isRaw ? (varLabel + "（多线程加速）") : (varLabel + "（云端转码）");
            string sizeStr = "";
            if (isRaw)
            {
                long sz = mpvFileBytes > 0 ? mpvFileBytes : origFileBytes;
                if (sz > 0) sizeStr = " · " + FormatBytes(sz);
            }
            else
            {
                if (varBytes > 0) sizeStr = " · 转码 " + FormatBytes(varBytes);
                if (origFileBytes > 0) sizeStr += " · 原片 " + FormatBytes(origFileBytes);
            }

            string colorTag = "SDR";
            if (gamma.Equals("pq", StringComparison.OrdinalIgnoreCase)) colorTag = "HDR10 / PQ";
            else if (gamma.Equals("hlg", StringComparison.OrdinalIgnoreCase)) colorTag = "HDR HLG";
            else if (gamma.IndexOf("dovi", StringComparison.OrdinalIgnoreCase) >= 0) colorTag = "Dolby Vision";
            if (!string.IsNullOrEmpty(prim)) colorTag += " · " + prim.ToUpperInvariant();

            double apiBps = _currentVariant != null ? NormalizeBitrateBps(_currentVariant.Bitrate) : 0;
            string vBitrateStr;
            if (vBps > 1000)
                vBitrateStr = FormatBitrate(vBps) + "（实时视频码率）";
            else if (hlsBps > 1000)
                vBitrateStr = FormatBitrate(hlsBps) + "（HLS 流码率）";
            else if (apiBps > 1000)
                vBitrateStr = FormatBitrate(apiBps) + (isRaw ? "（原片码率）" : "（转码档位码率）");
            else if (isRaw && (mpvFileBytes > 0 || origFileBytes > 0) && dur > 1)
                vBitrateStr = "~" + FormatBitrate(((mpvFileBytes > 0 ? mpvFileBytes : origFileBytes) * 8.0) / dur) + "（原片平均总码率）";
            else if (!isRaw && varBytes > 0 && dur > 1)
                vBitrateStr = "~" + FormatBitrate((varBytes * 8.0) / dur) + "（转码流平均码率）";
            else if (!isRaw && origFileBytes > 0 && dur > 1)
                vBitrateStr = "原片均码 ~" + FormatBitrate((origFileBytes * 8.0) / dur) + "（当前转码流受限）";
            else
                vBitrateStr = "读取中…";

            string fpsStr = fps > 0
                ? (fps.ToString("0.##", CultureInfo.InvariantCulture) + " fps" + (vfFps > 0 ? "（实测 " + vfFps.ToString("0.#", CultureInfo.InvariantCulture) + "）" : ""))
                : (vfFps > 0 ? vfFps.ToString("0.##", CultureInfo.InvariantCulture) + " fps" : "—");
            string audioLine = string.IsNullOrEmpty(aCodec)
                ? "无音轨"
                : (aCodec.ToUpperInvariant()
                    + (string.IsNullOrEmpty(aCh) ? "" : " · " + aCh)
                    + (aRate > 0 ? " · " + (aRate / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " kHz" : "")
                    + (aBps > 1000 ? " · " + FormatBitrate(aBps) : ""));
            string hwLine = (string.IsNullOrEmpty(hwdec) || hwdec == "no") ? "软件解码" : ("硬解 " + hwdec.ToUpperInvariant());
            if (!string.IsNullOrEmpty(curVo)) hwLine += " · " + curVo;
            double proxySpeed = isRaw ? LocalStreamProxy.Instance.CurrentSpeedBytesPerSec : 0;
            double effectiveSpeed = Math.Max(cacheSpeed, proxySpeed);
            string speedStr = effectiveSpeed > 1024 ? FormatBytes((long)effectiveSpeed) + "/s" : "空闲";

            string body =
                "片源通道：" + provLabel + " · " + streamTag + sizeStr + "\n" +
                "画面规格：" + (vw > 0 ? (vw + "×" + vh) : "—") + " · " + fpsStr + "\n" +
                "视频编码：" + vCodec + (string.IsNullOrEmpty(pixTag) ? "" : " · " + pixTag) + "\n" +
                "色彩动态：" + colorTag + "\n" +
                "视频码率：" + vBitrateStr + "\n" +
                "音频参数：" + audioLine + "\n" +
                "解码渲染：" + hwLine + " · 丢帧 " + drops + "\n" +
                "网络缓冲：" + cacheDur.ToString("0.0", CultureInfo.InvariantCulture) + "s · " + speedStr;
            if (!isRaw)
                body += "\n提示：云端转码会压低码率并转为 SDR/立体声，切换「清晰度 → 原画直链」可享原片高码率";
            _statsBodyText.Text = body;
        }

        private static string FormatBitrate(double bps)
        {
            if (bps >= 1000000.0) return (bps / 1000000.0).ToString("0.00", CultureInfo.InvariantCulture) + " Mbps";
            return Math.Round(bps / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " Kbps";
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1073741824L) return (bytes / 1073741824.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= 1048576L) return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
        }

        private void BuildSettingsPopup()
        {
            AddPopupHeader("播放与画面调节");

            _popupContent.Children.Add(BuildEqSliderRow("亮度", _vidBrightness, delegate(double v)
            {
                _vidBrightness = v;
                _mpv.SetBrightness(v);
                _store.SavePref("videoBrightness", v);
                UpdateSettingsBtnState();
            }));
            _popupContent.Children.Add(BuildEqSliderRow("对比度", _vidContrast, delegate(double v)
            {
                _vidContrast = v;
                _mpv.SetContrast(v);
                _store.SavePref("videoContrast", v);
                UpdateSettingsBtnState();
            }));
            _popupContent.Children.Add(BuildEqSliderRow("饱和度", _vidSaturation, delegate(double v)
            {
                _vidSaturation = v;
                _mpv.SetSaturation(v);
                _store.SavePref("videoSaturation", v);
                UpdateSettingsBtnState();
            }));
            _popupContent.Children.Add(BuildEqSliderRow("伽马", _vidGamma, delegate(double v)
            {
                _vidGamma = v;
                _mpv.SetGamma(v);
                _store.SavePref("videoGamma", v);
                UpdateSettingsBtnState();
            }));

            var resetBtn = CinemaTheme.CreateGlassButton("重置画面参数为默认 (0)", null, 30, 12);
            resetBtn.Margin = new Thickness(8, 6, 8, 6);
            resetBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            resetBtn.Click += delegate
            {
                _vidBrightness = 0; _vidContrast = 0; _vidSaturation = 0; _vidGamma = 0;
                _mpv.SetBrightness(0); _mpv.SetContrast(0); _mpv.SetSaturation(0); _mpv.SetGamma(0);
                _store.SavePref("videoBrightness", 0);
                _store.SavePref("videoContrast", 0);
                _store.SavePref("videoSaturation", 0);
                _store.SavePref("videoGamma", 0);
                UpdateSettingsBtnState();
                ShowToast("画面参数已恢复默认");
                OpenPopup("settings");
            };
            _popupContent.Children.Add(resetBtn);

            _popupContent.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 6, 4, 8) });
            _popupContent.Children.Add(new TextBlock
            {
                Text = "画面比例",
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.Muted2Brush,
                Margin = new Thickness(10, 0, 10, 6)
            });

            var aspectWrap = new WrapPanel { Margin = new Thickness(8, 0, 8, 6) };
            var aspects = new[]
            {
                Tuple.Create("auto", "自动"),
                Tuple.Create("fill", "铺满"),
                Tuple.Create("16:9", "16:9"),
                Tuple.Create("21:9", "21:9"),
                Tuple.Create("4:3", "4:3")
            };
            foreach (var a in aspects)
            {
                var la = a;
                bool active = string.Equals(_aspectMode, la.Item1, StringComparison.OrdinalIgnoreCase);
                var ab = active
                    ? CinemaTheme.CreateIvoryButton(la.Item2, null, 28, 11.5)
                    : CinemaTheme.CreateGlassButton(la.Item2, null, 28, 11.5);
                ab.Margin = new Thickness(0, 0, 6, 6);
                ab.Padding = new Thickness(10, 0, 10, 0);
                ab.Click += delegate
                {
                    _aspectMode = la.Item1;
                    _mpv.SetAspectMode(_aspectMode);
                    _store.SavePref("aspectMode", _aspectMode);
                    UpdateSettingsBtnState();
                    ShowToast("画面比例：" + la.Item2);
                    OpenPopup("settings");
                };
                aspectWrap.Children.Add(ab);
            }
            _popupContent.Children.Add(aspectWrap);

            _popupContent.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 4, 4, 6) });

            AddPopupItem("硬件解码加速", _hwdecEnabled ? "已开启" : "软件解码", _hwdecEnabled, delegate
            {
                _hwdecEnabled = !_hwdecEnabled;
                _mpv.SetHwdec(_hwdecEnabled);
                _store.SavePref("hwdecEnabled", _hwdecEnabled ? 1.0 : 0.0);
                UpdateSettingsBtnState();
                ShowToast(_hwdecEnabled ? "已开启 GPU 硬件解码" : "已切换为 CPU 软件解码");
                OpenPopup("settings");
            });

            AddPopupItem("显示视频信息与码率", _statsVisible ? "显示中 (I)" : "隐藏 (I)", _statsVisible, delegate
            {
                ToggleStatsOverlay();
                OpenPopup("settings");
            });
        }

        private UIElement BuildEqSliderRow(string label, double initialVal, Action<double> onChanged)
        {
            var g = new Grid { Margin = new Thickness(10, 4, 10, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

            var lbl = new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                Foreground = CinemaTheme.MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);

            var valTb = new TextBlock
            {
                Text = (initialVal > 0 ? "+" : "") + Math.Round(initialVal).ToString("0", CultureInfo.InvariantCulture),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Math.Abs(initialVal) >= 0.5 ? CinemaTheme.Accent2Brush : CinemaTheme.Muted2Brush,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(valTb, 2);
            g.Children.Add(valTb);

            var sl = new Slider
            {
                Minimum = -50,
                Maximum = 50,
                Value = Math.Max(-50, Math.Min(50, initialVal)),
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                Template = CinemaTheme.CinemaSliderTemplate()
            };
            sl.ValueChanged += delegate
            {
                double v = Math.Round(sl.Value);
                valTb.Text = (v > 0 ? "+" : "") + v.ToString("0", CultureInfo.InvariantCulture);
                valTb.Foreground = Math.Abs(v) >= 0.5 ? CinemaTheme.Accent2Brush : CinemaTheme.Muted2Brush;
                onChanged(v);
            };
            Grid.SetColumn(sl, 1);
            g.Children.Add(sl);
            return g;
        }

        private void BuildSubtitlePopup()
        {
            AddPopupHeader("字幕轨道");

            var mpvSubs = _mpv.GetTracks().FindAll(delegate(MpvTrackInfo t) { return t.Type == "sub"; });
            bool anyActive = _subEnabled && mpvSubs.Any(delegate(MpvTrackInfo t) { return t.Selected; });

            // If playing cloud transcode stream with 0 embedded subtitles, offer 1-click switch to Original direct link!
            if (_currentVariant != null && !string.Equals(_currentVariant.Resolution, "raw", StringComparison.OrdinalIgnoreCase) &&
                mpvSubs.FindAll(delegate(MpvTrackInfo t) { return !t.External; }).Count == 0 && _streamInfo != null)
            {
                var rawVar = _streamInfo.All.Find(delegate(VideoVariant v) { return string.Equals(v.Resolution, "raw", StringComparison.OrdinalIgnoreCase); });
                if (rawVar != null)
                {
                    var tipBtn = AddPopupItem("切换「原画直链」加载内嵌字幕", "转码流不含内封字幕", false, delegate
                    {
                        _subEnabled = true;
                        _activeCloudSubFid = "";
                        _activeOnlineSubUrl = "";
                        _activeExternalSubPath = "";
                        SwitchResolution(rawVar);
                    });
                    tipBtn.Background = CinemaTheme.AccentSoftBrush;
                }
            }

            AddPopupItem("关闭字幕", "", !anyActive, delegate
            {
                _subEnabled = false;
                _userManualSubOverride = true;
                _subtitleRevision++;
                _externalSubIsAutoOnline = false;
                _activeCloudSubFid = "";
                _activeOnlineSubUrl = "";
                _activeExternalSubPath = "";
                _mpv.SetSubTrack(0);
                _mpv.SetSubVisible(false);
                _mpv.RemoveExternalSubtitles();
                UpdateSubBtnState();
                ShowToast("已关闭字幕");
                ClosePopups();
            });

            if (_detectedHardsub)
            {
                _popupContent.Children.Add(new TextBlock
                {
                    Text = "已检测到画面内嵌硬字幕（已自动停用重叠外挂，仍可手动切换）",
                    FontSize = 11.5,
                    Foreground = CinemaTheme.Accent2Brush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(10, 4, 10, 6)
                });
            }

            // 1. Cloud external subtitles (sorted: exact episode matches first, ALL files selectable!)
            bool isTvItem = _item != null && _item.Kind == "tv";
            var orderedCloudSubs = MediaParser.SortSubtitlesForFile(_cloudSubs, _file, isTvItem);
            foreach (var cs in orderedCloudSubs)
            {
                var lcs = cs;
                bool active = _subEnabled && _activeCloudSubFid == lcs.Fid && anyActive;
                int sc = MediaParser.ScoreSubtitleForFile(lcs, _file, isTvItem);
                string shortName = System.IO.Path.GetFileNameWithoutExtension(lcs.Name);
                string tag = (isTvItem && sc >= 450 ? "本集 · " : "网盘 · ") + lcs.Ext.ToUpperInvariant();
                AddPopupItem(shortName, tag, active, async delegate
                {
                    ClosePopups();
                    ShowToast("正在加载网盘字幕…");
                    await AttachCloudSubtitleAsync(lcs, _loadGeneration, false, true);
                });
            }

            // 2. Embedded / locally added mpv tracks (avoid duplicate listing of the currently loaded cloud sub)
            foreach (var ms in mpvSubs)
            {
                if (ms.External && !string.IsNullOrEmpty(_activeExternalSubPath) &&
                    string.Equals(ms.ExternalFilename, _activeExternalSubPath, StringComparison.OrdinalIgnoreCase))
                    continue;
                var lms = ms;
                AddPopupItem(lms.DisplayName, lms.External ? "本地" : "内挂", _subEnabled && lms.Selected, delegate
                {
                    _subEnabled = true;
                    _userManualSubOverride = true;
                    _subtitleRevision++;
                    _externalSubIsAutoOnline = false;
                    if (_file != null) _store.SavePref("hardsub:" + _file.Fid, "");
                    _activeCloudSubFid = "";
                    _activeOnlineSubUrl = "";
                    _activeExternalSubPath = lms.External ? (lms.ExternalFilename ?? "") : "";
                    if (!lms.External) _mpv.RemoveExternalSubtitles();
                    _mpv.SetSubTrack(lms.Id);
                    _mpv.SetSubVisible(true);
                    UpdateSubBtnState();
                    ShowToast("已切换字幕：" + lms.DisplayName);
                    ClosePopups();
                });
            }

            // 2.5 Online matched subtitles (auto-fetched for 4K/2K/1080P/720P transcode or raw streams)
            if (_onlineSubs.Count > 0)
            {
                _popupContent.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 6, 4, 6) });
                int showMax = Math.Min(10, _onlineSubs.Count);
                for (int oi = 0; oi < showMax; oi++)
                {
                    var los = _onlineSubs[oi];
                    bool active = _subEnabled && _activeOnlineSubUrl == los.Url && anyActive;
                    string shortName = System.IO.Path.GetFileNameWithoutExtension(los.Name);
                    string tag = "在线 · " + los.Language + " · " + los.Ext.ToUpperInvariant();
                    AddPopupItem(shortName, tag, active, async delegate
                    {
                        ClosePopups();
                        ShowToast("正在下载在线字幕…");
                        await AttachOnlineSubtitleAsync(los, _loadGeneration, false, true);
                    });
                }
            }

            AddPopupItem(_onlineSubSearching ? "正在搜索在线字幕…" : "搜索 / 刷新在线字幕", "115 / 迅雷云端匹配", false, async delegate
            {
                int g = _loadGeneration;
                await EnsureOnlineSubtitleFallbackAsync(g, false, true);
                if (g == _loadGeneration)
                    OpenPopup("sub");
            });

            // 3. Load local subtitle file button
            AddPopupItem("+ 加载本地字幕文件…", "SRT / ASS / VTT", false, delegate
            {
                ClosePopups();
                PickLocalSubtitle();
            });

            // 4. Subtitle size & delay tuning
            _popupContent.Children.Add(new Border { Height = 1, Background = CinemaTheme.LineBrush, Margin = new Thickness(4, 8, 4, 8) });

            _popupContent.Children.Add(BuildTuneRow("字号", Math.Round(_subScale * 100) + "%",
                delegate
                {
                    _subScale = Math.Max(0.5, Math.Round(_subScale - 0.1, 2));
                    _mpv.SetSubScale(_subScale);
                    _store.SavePref("subScale", _subScale);
                    OpenPopup("sub");
                },
                delegate
                {
                    _subScale = Math.Min(2.2, Math.Round(_subScale + 0.1, 2));
                    _mpv.SetSubScale(_subScale);
                    _store.SavePref("subScale", _subScale);
                    OpenPopup("sub");
                }));

            _popupContent.Children.Add(BuildTuneRow("同步", (_subDelay >= 0 ? "+" : "") + _subDelay.ToString("0.0", CultureInfo.InvariantCulture) + "s",
                delegate
                {
                    _subDelay = Math.Round(_subDelay - 0.5, 1);
                    _mpv.SetSubDelay(_subDelay);
                    OpenPopup("sub");
                },
                delegate
                {
                    _subDelay = Math.Round(_subDelay + 0.5, 1);
                    _mpv.SetSubDelay(_subDelay);
                    OpenPopup("sub");
                }));

            bool external = IsExternalSubtitleActive();
            if (external)
            {
                _popupContent.Children.Add(BuildTuneRow("位置", Math.Round(_subPos) + "%",
                    delegate { TuneSubPosition(-5.0); }, delegate { TuneSubPosition(5.0); }));
                AddPopupItem("重置位置", "底部居中", false, ResetSubPosition);
            }

            _popupContent.Children.Add(new TextBlock
            {
                Text = external ? "也可直接按住画面中的外挂字幕拖动 · 双击复位" :
                    "提示：也可以直接把本地 .ass / .srt 字幕文件拖进播放画面",
                FontSize = 11,
                Foreground = CinemaTheme.Muted2Brush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(10, 6, 10, 2)
            });
        }

        private UIElement BuildTuneRow(string label, string valText, Action onMinus, Action onPlus)
        {
            var g = new Grid { Margin = new Thickness(10, 4, 10, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                Foreground = CinemaTheme.MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            var ctrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var minus = CinemaTheme.CreateGlassButton("−", null, 26, 13);
            minus.Width = 30;
            minus.Padding = new Thickness(0);
            minus.Click += delegate { onMinus(); };
            var val = new TextBlock
            {
                Text = valText,
                FontSize = 12,
                Foreground = CinemaTheme.Accent2Brush,
                Width = 48,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var plus = CinemaTheme.CreateGlassButton("+", null, 26, 13);
            plus.Width = 30;
            plus.Padding = new Thickness(0);
            plus.Click += delegate { onPlus(); };
            ctrl.Children.Add(minus);
            ctrl.Children.Add(val);
            ctrl.Children.Add(plus);
            Grid.SetColumn(ctrl, 1);
            g.Children.Add(ctrl);
            return g;
        }

        private void PickLocalSubtitle()
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择字幕文件",
                Filter = "字幕文件 (*.ass;*.ssa;*.srt;*.vtt)|*.ass;*.ssa;*.srt;*.vtt|所有文件 (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == true && File.Exists(dlg.FileName))
            {
                LoadLocalSubtitleFile(dlg.FileName);
            }
        }

        private void OnSubtitleDrop(object sender, DragEventArgs e)
        {
            try
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null) return;
                foreach (var f in files)
                {
                    if (MediaParser.IsSubtitle(f))
                    {
                        LoadLocalSubtitleFile(f);
                        break;
                    }
                }
            }
            catch { }
        }

        private void LoadLocalSubtitleFile(string filePath)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                string utf8Path = _store.SaveSubtitleUtf8("local:" + filePath, System.IO.Path.GetFileName(filePath), bytes);
                _userManualSubOverride = true;
                _subtitleRevision++;
                _externalSubIsAutoOnline = false;
                if (_file != null) _store.SavePref("hardsub:" + _file.Fid, "");
                _activeExternalSubPath = utf8Path;
                _activeCloudSubFid = "";
                _activeOnlineSubUrl = "";
                _subEnabled = true;
                _mpv.RemoveExternalSubtitles();
                _mpv.AddSubtitle(utf8Path, true);
                _mpv.SetSubScale(_subScale);
                _mpv.SetSubDelay(_subDelay);
                UpdateSubBtnState();
                ShowToast("已加载本地字幕：" + System.IO.Path.GetFileName(filePath));
            }
            catch (Exception ex)
            {
                ShowToast("加载字幕失败：" + ex.Message);
            }
        }

        private void BuildEpisodeDrawer()
        {
            _seasonBar.Children.Clear();
            _episodeGrid.Children.Clear();
            if (_item == null) return;

            var seasons = _item.Files.Select(delegate(MediaFile f) { return f.Season ?? _item.Season ?? 1; }).Distinct().OrderBy(delegate(int x) { return x; }).ToList();
            if (seasons.Count > 1)
            {
                foreach (var s in seasons)
                {
                    int ls = s;
                    bool active = ls == _activeSeason;
                    var btn = active
                        ? CinemaTheme.CreateIvoryButton("第 " + ls + " 季", null, 30, 12.5)
                        : CinemaTheme.CreateGlassButton("第 " + ls + " 季", null, 30, 12.5);
                    btn.Margin = new Thickness(0, 0, 8, 0);
                    btn.Click += delegate
                    {
                        _activeSeason = ls;
                        BuildEpisodeDrawer();
                    };
                    _seasonBar.Children.Add(btn);
                }
            }

            var eps = _item.GetDisplayFiles("all")
                .Where(delegate(MediaFile f) { return (f.Season ?? _item.Season ?? 1) == _activeSeason; })
                .OrderBy(delegate(MediaFile f) { return f.Episode ?? 0; })
                .ToList();

            foreach (var ep in eps)
            {
                var lep = ep;
                bool isCur = _file != null && (lep.Fid == _file.Fid ||
                    (lep.Episode.HasValue && _file.Episode.HasValue &&
                     (lep.Season ?? 1) == (_file.Season ?? 1) && lep.Episode.Value == _file.Episode.Value));
                string num = lep.Episode.HasValue ? lep.Episode.Value.ToString("00") : "—";
                var btn = new Button
                {
                    Content = new TextBlock
                    {
                        Text = num,
                        FontSize = 14,
                        FontWeight = FontWeights.Bold,
                        Foreground = isCur ? CinemaTheme.DarkTextBrush : CinemaTheme.TextBrush
                    },
                    Width = 54,
                    Height = 40,
                    Margin = new Thickness(0, 0, 8, 8),
                    Background = isCur ? CinemaTheme.AccentBrush : CinemaTheme.GlassLightBrush,
                    BorderBrush = isCur ? CinemaTheme.AccentBrush : CinemaTheme.LineBrush,
                    BorderThickness = new Thickness(1),
                    ToolTip = lep.Name,
                    Cursor = Cursors.Hand,
                    Template = CinemaTheme.RoundedButtonTemplate(9)
                };
                btn.Click += delegate
                {
                    SaveProgressNow();
                    OpenMedia(_item, lep);
                };
                _episodeGrid.Children.Add(btn);
            }
        }

        /* ==================== SEEK / INPUT / LIFECYCLE ==================== */

        private double TimeFromMouseX(MouseEventArgs e)
        {
            double w = _seekHitArea.ActualWidth;
            if (w <= 0 || _lastDuration <= 0) return 0;
            double x = Math.Max(0, Math.Min(w, e.GetPosition(_seekHitArea).X));
            return (x / w) * _lastDuration;
        }

        private void OnSeekMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            _isDraggingSeek = true;
            _seekHitArea.CaptureMouse();
            _dragSeekTime = TimeFromMouseX(e);
            UpdateSeekPreview(e);
        }

        private void OnSeekMouseMove(object sender, MouseEventArgs e)
        {
            if (_lastDuration <= 0) return;
            UpdateSeekPreview(e);
            if (_isDraggingSeek) _dragSeekTime = TimeFromMouseX(e);
        }

        private void UpdateSeekPreview(MouseEventArgs e)
        {
            double w = _seekHitArea.ActualWidth;
            if (w <= 0 || _lastDuration <= 0) return;
            double x = Math.Max(0, Math.Min(w, e.GetPosition(_seekHitArea).X));
            double t = (x / w) * _lastDuration;
            _seekTooltipText.Text = FmtTime(t);
            _seekTooltip.Margin = new Thickness(Math.Max(0, Math.Min(w - 58, x - 28)), -28, 0, 0);
            _seekTooltip.Visibility = Visibility.Visible;
        }

        private void OnSeekMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingSeek) return;
            e.Handled = true;
            _isDraggingSeek = false;
            _seekHitArea.ReleaseMouseCapture();
            double t = TimeFromMouseX(e);
            _mpv.SeekAbsolute(t);
            WakeUi();
        }

        private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || _subDragZone.IsMouseOver || _subDragZone.IsMouseCaptured) return;
            // Ignore clicks inside bars, stats card, or popups
            if (_topBar.IsMouseOver || _bottomBar.IsMouseOver || _popupContainer.IsMouseOver || _episodeDrawer.IsMouseOver || _errorOverlay.IsMouseOver || _statsCard.IsMouseOver)
                return;

            var now = DateTime.UtcNow;
            if ((now - _lastClickAt).TotalMilliseconds < 320)
            {
                _lastClickAt = DateTime.MinValue;
                if (_onToggleFullscreen != null) _onToggleFullscreen();
                UpdateFullscreenIcon();
                return;
            }
            _lastClickAt = now;
            TogglePlayPauseWithFeedback();
        }

        private void OnRootMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double delta = e.Delta > 0 ? 5 : -5;
            _volSlider.Value = Math.Max(0, Math.Min(100, _volSlider.Value + delta));
            ShowVolumeHud();
            WakeUi();
        }

        private void OnOverlayKeyDown(object sender, KeyEventArgs e)
        {
            Key key = (e.Key == Key.ImeProcessed) ? e.ImeProcessedKey : e.Key;
            switch (key)
            {
                case Key.Escape:
                    e.Handled = true;
                    if (!string.IsNullOrEmpty(_openPopup) || _episodeDrawerOpen) ClosePopups();
                    else if (_isFullscreen != null && _isFullscreen()) { _onToggleFullscreen(); UpdateFullscreenIcon(); }
                    else ClosePlayer();
                    break;
                case Key.Space:
                case Key.K:
                    e.Handled = true;
                    TogglePlayPauseWithFeedback();
                    break;
                case Key.Right:
                    e.Handled = true;
                    SeekWithFeedback(10);
                    break;
                case Key.Left:
                    e.Handled = true;
                    SeekWithFeedback(-10);
                    break;
                case Key.Up:
                    e.Handled = true;
                    _volSlider.Value = Math.Min(100, _volSlider.Value + 5);
                    ShowVolumeHud();
                    WakeUi();
                    break;
                case Key.Down:
                    e.Handled = true;
                    _volSlider.Value = Math.Max(0, _volSlider.Value - 5);
                    ShowVolumeHud();
                    WakeUi();
                    break;
                case Key.F:
                    e.Handled = true;
                    if (_onToggleFullscreen != null) _onToggleFullscreen();
                    UpdateFullscreenIcon();
                    break;
                case Key.M:
                    e.Handled = true;
                    _muted = !_muted;
                    _mpv.SetMute(_muted);
                    UpdateVolumeIcon();
                    ShowVolumeHud();
                    WakeUi();
                    break;
                case Key.I:
                case Key.Tab:
                    e.Handled = true;
                    ToggleStatsOverlay();
                    break;
            }
        }

        private MediaFile GetAdjacentEpisode(int delta)
        {
            if (_item == null || _file == null || _item.Kind != "tv") return null;
            string curProv = string.IsNullOrEmpty(_file.Provider) ? "quark" : _file.Provider.ToLowerInvariant();
            // Advance by distinct episodes (preferring current cloud provider if available, else best available cloud!)
            var ordered = _item.GetDisplayFiles("all");
            int idx = ordered.FindIndex(delegate(MediaFile f)
            {
                if (f.Fid == _file.Fid) return true;
                return f.Episode.HasValue && _file.Episode.HasValue &&
                       (f.Season ?? 1) == (_file.Season ?? 1) && f.Episode.Value == _file.Episode.Value;
            });
            if (idx < 0) return null;
            int nextIdx = idx + delta;
            if (nextIdx < 0 || nextIdx >= ordered.Count) return null;
            var target = ordered[nextIdx];
            if (target.Episode.HasValue)
            {
                var sameProv = _item.Files.Find(delegate(MediaFile f)
                {
                    string fp = string.IsNullOrEmpty(f.Provider) ? "quark" : f.Provider.ToLowerInvariant();
                    return fp == curProv && (f.Season ?? 1) == (target.Season ?? 1) && f.Episode == target.Episode;
                });
                if (sameProv != null) return sameProv;
            }
            return target;
        }

        private void PlayAdjacentEpisode(int delta)
        {
            var target = GetAdjacentEpisode(delta);
            if (target == null) return;
            SaveProgressNow();
            OpenMedia(_item, target);
        }

        public void SaveProgressNow()
        {
            if (_item == null || _file == null) return;
            double pos = _mpv.GetTimePos();
            double dur = _mpv.GetDuration();
            if (pos <= 0) pos = _lastTimePos;
            if (dur <= 0) dur = _lastDuration;
            if (dur > 20 && pos > 5)
            {
                _store.SaveProgress(_item.Id, _file.Fid, pos, dur);
            }
        }

        public void ClosePlayer()
        {
            _loadGeneration++;
            SaveProgressNow();
            _pollTimer.Stop();
            _hideTimer.Stop();
            _mpv.StopPlayback();
            string prevProxy = _activeProxyUrl ?? "";
            _activeProxyUrl = "";
            _pendingProxyUrl = "";
            if (!string.IsNullOrEmpty(prevProxy))
            {
                try { LocalStreamProxy.Instance.UnregisterStream(prevProxy); } catch { }
            }
            ClosePopups();
            Hide();
            if (_onCloseRequested != null) _onCloseRequested();
        }

        private void WakeUi()
        {
            SetUiVisible(true);
            _hideTimer.Stop();
            _hideTimer.Start();
        }

        private void SetUiVisible(bool visible)
        {
            if (_uiVisible == visible) return;
            _uiVisible = visible;
            LayoutSubDragZone();
            _topBar.IsHitTestVisible = visible;
            _bottomArea.IsHitTestVisible = visible;
            var dur = TimeSpan.FromMilliseconds(visible ? 240 : 320);
            var ease = visible ? _easeOut : _easeIn;

            _topBar.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(visible ? 1.0 : 0.0, dur) { EasingFunction = ease });
            _topBarTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(visible ? 0.0 : -18.0, dur) { EasingFunction = ease });

            _bottomArea.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(visible ? 1.0 : 0.0, dur) { EasingFunction = ease });
            _bottomBarTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(visible ? 0.0 : 22.0, dur) { EasingFunction = ease });

            Cursor = visible ? Cursors.Arrow : Cursors.None;
        }

        private void ShowLoading(string text)
        {
            _loadingText.Text = text;
            if (_loadingOverlay.Visibility != Visibility.Visible)
            {
                _loadingOverlay.Opacity = 0;
                _loadingOverlay.Visibility = Visibility.Visible;
                _loadingOverlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = _easeOut });
            }
        }

        private void HideLoading()
        {
            if (_loadingOverlay.Visibility == Visibility.Visible)
            {
                _loadingOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowError(string msg)
        {
            _errorText.Text = msg;
            _errorOverlay.Visibility = Visibility.Visible;
            WakeUi();
        }

        private void ShowToast(string msg)
        {
            _toastText.Text = msg;
            _toastPill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = _easeOut });
            _toastTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = _easeOut });
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private static string FmtTime(double seconds)
        {
            int total = Math.Max(0, (int)Math.Floor(seconds));
            int h = total / 3600;
            int m = (total % 3600) / 60;
            int s = total % 60;
            if (h > 0) return string.Format("{0}:{1:00}:{2:00}", h, m, s);
            return string.Format("{0:00}:{1:00}", m, s);
        }
    }
}
