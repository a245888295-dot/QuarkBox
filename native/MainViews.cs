using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace QuarkBoxNative
{
    public class ResumeSummary
    {
        public string Fid = "";
        public double Time;
        public double Duration;
        public long At;
        public double Pct;
        public string EpLabel = "";
        public int Mins;
        public int RemainMins;
    }

    public class LibraryFilterState
    {
        public string Filter = "all";
        public string Genre = "all";
        public string Sort = "recent";
        public bool GroupCollections = true;
    }

    public static class MainViews
    {
        public static ResumeSummary GetResume(MediaItem item, AppStore store)
        {
            if (item == null || store == null) return null;
            ItemProgress ip;
            if (!store.Progress.TryGetValue(item.Id, out ip) || ip == null) return null;
            FileProgress fp = null;
            string fid = ip.LastFid;
            if (!string.IsNullOrEmpty(fid)) ip.Files.TryGetValue(fid, out fp);
            if (fp == null)
            {
                foreach (var kv in ip.Files)
                {
                    if (kv.Value.Time > 20 && (kv.Value.Duration <= 0 || kv.Value.Time < kv.Value.Duration - 20))
                    {
                        fid = kv.Key;
                        fp = kv.Value;
                        break;
                    }
                }
            }
            if (fp == null || fp.Time <= 20) return null;
            if (fp.Duration > 0 && fp.Time >= fp.Duration - 20) return null;

            var f = item.Files.Find(delegate(MediaFile x) { return x.Fid == fid; });
            return new ResumeSummary
            {
                Fid = fid,
                Time = fp.Time,
                Duration = fp.Duration,
                At = fp.At,
                Pct = fp.Duration > 0 ? Math.Max(3, Math.Min(100, (fp.Time / fp.Duration) * 100.0)) : 8,
                EpLabel = (item.Kind == "tv" && f != null && f.Episode.HasValue) ? ("第 " + f.Episode.Value + " 集") : "",
                Mins = Math.Max(1, (int)Math.Floor(fp.Time / 60.0)),
                RemainMins = fp.Duration > fp.Time ? Math.Max(1, (int)Math.Ceiling((fp.Duration - fp.Time) / 60.0)) : 0
            };
        }

        /* =================================================================
           PosterCard — 2:3 Cinema Poster
           ================================================================= */
        public static FrameworkElement CreatePosterCard(
            MediaItem item,
            AppStore store,
            MetadataService meta,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay,
            double width = 176,
            Action<MediaItem> onRematch = null,
            Action<MediaItem> onDelete = null,
            bool cinemaDesignMode = false,
            Action<string, string> onMoveItemToFolder = null,
            Action<string> onNewFolderWithItem = null,
            Action<string> onRemoveFromCurrentFolder = null,
            string excludeFolderId = null,
            List<MovieCollection> availableCollections = null,
            Action<string, MovieCollection> onAdoptCollectionWithItem = null)
        {
            double height = Math.Round(width * 1.5);
            var resume = GetResume(item, store);

            var root = new StackPanel
            {
                Width = width,
                Margin = new Thickness(0, 0, 18, 22),
                Cursor = Cursors.Hand
            };

            var artBorder = new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(13),
                Background = ImageCache.FallbackPosterBrush(item.DisplayTitle),
                BorderBrush = cinemaDesignMode ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };

            var artGrid = new Grid
            {
                Clip = new RectangleGeometry(new Rect(0, 0, width, height), 12, 12)
            };

            // Fallback title text behind image
            var fbStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(14)
            };
            fbStack.Children.Add(new TextBlock
            {
                Text = item.DisplayTitle.Length > 0 ? item.DisplayTitle.Substring(0, 1) : "?",
                FontSize = 42,
                FontWeight = FontWeights.ExtraBold,
                Foreground = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            fbStack.Children.Add(new TextBlock
            {
                Text = item.DisplayTitle,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 56,
                Margin = new Thickness(0, 6, 0, 0)
            });
            artGrid.Children.Add(fbStack);

            var imgScale = new ScaleTransform(1.0, 1.0);
            var img = new Image
            {
                Stretch = Stretch.UniformToFill,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = imgScale
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ImageCache.LoadCoverInto(img, item, store, meta, 340);
            artGrid.Children.Add(img);

            // Subtle cinema bottom vignette for hover preview & dual-cloud badges
            artGrid.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 68,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(Color.FromArgb(0, 9, 10, 15), Color.FromArgb(205, 9, 10, 15), 90)
            });

            // Diagonal glass specular sweep sheen across poster on hover
            var sheenTx = new TranslateTransform(-width * 1.45, 0);
            var sheenGroup = new TransformGroup();
            sheenGroup.Children.Add(new RotateTransform(22));
            sheenGroup.Children.Add(sheenTx);
            var sheenBand = new Border
            {
                Width = width * 0.42,
                Height = height * 1.6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = sheenGroup,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                        new GradientStop(Color.FromArgb(52, 255, 238, 196), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
                    }, 0)
            };
            artGrid.Children.Add(sheenBand);

            // Top badges
            var topGrid = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
            string res = item.ResolutionBadge;
            if (!string.IsNullOrEmpty(res))
            {
                var qb = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(180, 9, 10, 15)),
                    BorderBrush = CinemaTheme.LineStrongBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 2, 6, 2),
                    Child = new TextBlock { Text = res, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush }
                };
                topGrid.Children.Add(qb);
            }
            if (item.RatingValue > 0)
            {
                var rRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                rRow.Children.Add(CinemaTheme.MakeIcon("star", 10, CinemaTheme.AccentBrush));
                rRow.Children.Add(new TextBlock
                {
                    Text = item.RatingValue.ToString("0.0"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = CinemaTheme.Accent2Brush,
                    Margin = new Thickness(3, 0, 0, 0)
                });
                var rb = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(185, 9, 10, 15)),
                    BorderBrush = CinemaTheme.AccentBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 2, 6, 2),
                    Child = rRow
                };
                topGrid.Children.Add(rb);
            }
            if (cinemaDesignMode)
            {
                artGrid.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(8, 0, 0, resume != null ? 10 : 8),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(228, 36, 28, 12)),
                    BorderBrush = CinemaTheme.AccentBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 2, 7, 2),
                    Child = new TextBlock { Text = "拖动/右键归类", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.Accent2Brush }
                });
            }
            artGrid.Children.Add(topGrid);

            // Dual-cloud / 115 source pill badge (bottom-right)
            string provBadge = item.ProviderBadgeLabel;
            if (!string.IsNullOrEmpty(provBadge))
            {
                var pbBadge = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 8, resume != null ? 10 : 8),
                    CornerRadius = new CornerRadius(6),
                    Background = item.HasMultipleProviders
                        ? new SolidColorBrush(Color.FromArgb(205, 36, 28, 12))
                        : new SolidColorBrush(Color.FromArgb(195, 16, 28, 52)),
                    BorderBrush = item.HasMultipleProviders
                        ? CinemaTheme.AccentBorderBrush
                        : new SolidColorBrush(Color.FromArgb(125, 99, 130, 246)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 2, 6, 2),
                    Child = new TextBlock
                    {
                        Text = provBadge,
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = item.HasMultipleProviders ? CinemaTheme.Accent2Brush : new SolidColorBrush(Color.FromRgb(147, 197, 253))
                    }
                };
                artGrid.Children.Add(pbBadge);
            }

            // Hover scrim + Spring Play FAB + Slide-up quick-info capsule
            var scrim = new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(122, 9, 10, 15)),
                Opacity = 0
            };
            var fabScale = new ScaleTransform(0.72, 0.72);
            var playFab = new Button
            {
                Width = 50,
                Height = 50,
                Background = CinemaTheme.IvoryBrush,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = fabScale,
                Template = CinemaTheme.RoundedButtonTemplate(25),
                Content = CinemaTheme.MakeIcon("play", 20, CinemaTheme.DarkTextBrush),
                Padding = new Thickness(2, 0, 0, 0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Opacity = 0.6 }
            };
            playFab.MouseEnter += delegate
            {
                playFab.Background = CinemaTheme.AccentBrush;
                fabScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.10, TimeSpan.FromMilliseconds(140)));
                fabScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.10, TimeSpan.FromMilliseconds(140)));
            };
            playFab.MouseLeave += delegate
            {
                playFab.Background = CinemaTheme.IvoryBrush;
                fabScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
                fabScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
            };
            playFab.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (cinemaDesignMode) return;
                if (onPlay != null) onPlay(item, resume != null ? resume.Fid : null);
            };
            scrim.Children.Add(playFab);

            // Hover quick preview strip sliding up at bottom
            var quickTx = new TranslateTransform(0, 14);
            string quickHint = resume != null
                ? ("继续 " + (resume.EpLabel.Length > 0 ? resume.EpLabel : (resume.Mins + "分钟")))
                : (item.HasMultipleProviders ? (item.ProviderBadgeLabel + " 多源可选") : (item.Kind == "tv" ? ("全 " + item.EpisodeTotal + " 集 · 查看选集") : "点击查看详情"));
            var quickBar = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(8, 0, 8, resume != null ? 10 : 8),
                Padding = new Thickness(8, 5, 8, 5),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(205, 13, 16, 26)),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                RenderTransform = quickTx,
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = quickHint,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = CinemaTheme.Accent2Brush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            scrim.Children.Add(quickBar);
            if (cinemaDesignMode) scrim.Visibility = Visibility.Collapsed;
            artGrid.Children.Add(scrim);

            // Progress bar
            if (resume != null)
            {
                var pb = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Height = 3.5, Background = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)) };
                pb.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = width * (resume.Pct / 100.0),
                    Background = CinemaTheme.AccentBrush
                });
                artGrid.Children.Add(pb);
            }

            var cardShadow = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 4, Opacity = 0.32 };
            var shadowLayer = new Border
            {
                Width = width,
                Height = height,
                CornerRadius = artBorder.CornerRadius,
                Background = CinemaTheme.SurfaceBrush,
                IsHitTestVisible = false,
                Effect = cardShadow
            };
            artBorder.Child = artGrid;
            var cardFrame = new Grid { Width = width, Height = height };
            cardFrame.Children.Add(shadowLayer);
            cardFrame.Children.Add(artBorder);
            root.Children.Add(cardFrame);

            // Title & metadata subtitle
            var titleTb = new TextBlock
            {
                Text = item.DisplayTitle,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 9, 2, 0),
                ToolTip = item.DisplayTitle
            };
            root.Children.Add(titleTb);

            string subLine = (item.Year.HasValue ? item.Year.Value.ToString() : "—") + " · " +
                (item.Kind == "tv" ? (item.EpisodeTotal > 0 ? ("全 " + item.EpisodeTotal + " 集") : "剧集") : "电影");
            if (item.HasMultipleProviders)
            {
                string pbTxt = item.ProviderBadgeLabel;
                subLine += " · " + (!string.IsNullOrEmpty(pbTxt) ? pbTxt : "多源");
            }
            root.Children.Add(new TextBlock
            {
                Text = subLine,
                FontSize = 11.5,
                Foreground = CinemaTheme.Muted2Brush,
                Margin = new Thickness(2, 3, 2, 0)
            });

            var liftTx = new TranslateTransform(0, 0);
            var cardScale = new ScaleTransform(1.0, 1.0);
            var cardTransform = new TransformGroup();
            cardTransform.Children.Add(cardScale);
            cardTransform.Children.Add(liftTx);
            cardFrame.RenderTransformOrigin = new Point(0.5, 0.5);
            cardFrame.RenderTransform = cardTransform;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var springBack = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

            root.MouseEnter += delegate
            {
                scrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                liftTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.032, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.032, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.08, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.08, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
                fabScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.72, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = springBack });
                fabScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.72, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = springBack });
                quickTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                sheenBand.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.85, 0.0, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
                sheenTx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-width * 1.45, width * 1.45, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
                cardShadow.Color = Color.FromRgb(245, 181, 71);
                cardShadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(26.0, TimeSpan.FromMilliseconds(220)));
                cardShadow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.36, TimeSpan.FromMilliseconds(220)));
                artBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
                titleTb.Foreground = CinemaTheme.Accent2Brush;
            };
            root.MouseLeave += delegate
            {
                scrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                liftTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
                quickTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                cardShadow.Color = Colors.Black;
                cardShadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(12.0, TimeSpan.FromMilliseconds(240)));
                cardShadow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.32, TimeSpan.FromMilliseconds(240)));
                artBorder.BorderBrush = cinemaDesignMode ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush;
                titleTb.Foreground = CinemaTheme.TextBrush;
            };
            Point dragStart = new Point(0, 0);
            bool dragArmed = false;
            bool dragMoved = false;
            root.MouseLeftButtonUp += delegate
            {
                if (dragMoved) { dragMoved = false; return; }
                if (cinemaDesignMode) return;
                if (onOpen != null) onOpen(item);
            };

            if (cinemaDesignMode)
            {
                root.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    dragStart = e.GetPosition(root);
                    dragArmed = true;
                    dragMoved = false;
                };
                root.PreviewMouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (!dragArmed) return;
                    if (e.LeftButton != MouseButtonState.Pressed) { dragArmed = false; return; }
                    Point p = e.GetPosition(root);
                    if (Math.Abs(p.X - dragStart.X) <= 6 && Math.Abs(p.Y - dragStart.Y) <= 6) return;
                    dragArmed = false;
                    dragMoved = true;
                    try
                    {
                        DragDrop.DoDragDrop(root, new DataObject("QuarkBoxMediaId", item.Id), DragDropEffects.Move);
                    }
                    catch { }
                };
                root.PreviewMouseLeftButtonUp += delegate { dragArmed = false; };

                var dctx = new ContextMenu();
                var mPut = new MenuItem { Header = "放入自定义文件夹" };
                var folders = new List<CustomFolder>();
                if (store != null)
                {
                    lock (store.ConfigLock)
                    {
                        if (store.Config != null && store.Config.CustomFolders != null)
                            folders.AddRange(store.Config.CustomFolders);
                    }
                }
                foreach (var cf in folders)
                {
                    if (cf == null) continue;
                    if (!string.IsNullOrEmpty(excludeFolderId) && string.Equals(cf.Id, excludeFolderId, StringComparison.OrdinalIgnoreCase)) continue;
                    var lcf = cf;
                    var mi = new MenuItem { Header = lcf.Name };
                    mi.Click += delegate { if (onMoveItemToFolder != null) onMoveItemToFolder(item.Id, lcf.Id); };
                    mPut.Items.Add(mi);
                }
                if (mPut.Items.Count == 0) mPut.Items.Add(new MenuItem { Header = "（暂无其他文件夹）", IsEnabled = false });
                dctx.Items.Add(mPut);
                if (availableCollections != null && availableCollections.Count > 0 && onAdoptCollectionWithItem != null)
                {
                    var mCols = new MenuItem { Header = "并入现有系列合集" };
                    foreach (var colOpt in availableCollections)
                    {
                        if (colOpt == null) continue;
                        bool alreadyInCol = colOpt.Items != null && colOpt.Items.Exists(delegate(MediaItem m) { return m != null && string.Equals(m.Id, item.Id, StringComparison.OrdinalIgnoreCase); });
                        if (alreadyInCol) continue;
                        var lcol = colOpt;
                        var mc = new MenuItem { Header = lcol.Title + " (" + lcol.Items.Count + " 部)" };
                        mc.Click += delegate { onAdoptCollectionWithItem(item.Id, lcol); };
                        mCols.Items.Add(mc);
                    }
                    if (mCols.Items.Count > 0) dctx.Items.Add(mCols);
                }
                if (onNewFolderWithItem != null)
                {
                    var mNew = new MenuItem { Header = "新建文件夹并放入" };
                    mNew.Click += delegate { onNewFolderWithItem(item.Id); };
                    dctx.Items.Add(mNew);
                }
                if (onRemoveFromCurrentFolder != null)
                {
                    var mRm = new MenuItem { Header = "移出当前文件夹" };
                    mRm.Click += delegate { onRemoveFromCurrentFolder(item.Id); };
                    dctx.Items.Add(mRm);
                }
                root.ContextMenu = dctx;
            }
            else if (onRematch != null || onDelete != null)
            {
                var ctx = new ContextMenu();
                var mOpen = new MenuItem { Header = "查看详情" };
                mOpen.Click += delegate { if (onOpen != null) onOpen(item); };
                ctx.Items.Add(mOpen);

                var mPlay = new MenuItem { Header = "立即播放" };
                mPlay.Click += delegate { if (onPlay != null) onPlay(item, resume != null ? resume.Fid : null); };
                ctx.Items.Add(mPlay);

                if (onRematch != null)
                {
                    var mEdit = new MenuItem { Header = "编辑片名 / 海报 / 简介" };
                    mEdit.Click += delegate { onRematch(item); };
                    ctx.Items.Add(mEdit);
                }
                if (onDelete != null)
                {
                    var mDel = new MenuItem { Header = "从本地片库移除" };
                    mDel.Click += delegate { onDelete(item); };
                    ctx.Items.Add(mDel);
                }
                root.ContextMenu = ctx;
            }

            return root;
        }

        /* =================================================================
           ContinueCard — 16:9 Landscape Cinema Resume Card
           ================================================================= */
        private static FrameworkElement CreateContinueCard(
            MediaItem item,
            ResumeSummary resume,
            AppStore store,
            MetadataService meta,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay)
        {
            const double w = 290;
            const double h = 164;

            var card = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(14),
                Background = ImageCache.FallbackPosterBrush(item.DisplayTitle),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 16, 0),
                Cursor = Cursors.Hand,
                ClipToBounds = true
            };

            var g = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, w, h), 13, 13) };

            var cImgScale = new ScaleTransform(1.0, 1.0);
            var img = new Image
            {
                Stretch = Stretch.UniformToFill,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = cImgScale
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ImageCache.LoadCoverInto(img, item, store, meta, 480);
            g.Children.Add(img);

            g.Children.Add(new Border
            {
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(40, 9, 10, 15), 0),
                        new GradientStop(Color.FromArgb(115, 9, 10, 15), 0.5),
                        new GradientStop(Color.FromArgb(242, 9, 10, 15), 1)
                    }, 90)
            });

            var playScale = new ScaleTransform(1.0, 1.0);
            var playCircle = new Border
            {
                Width = 46,
                Height = 46,
                CornerRadius = new CornerRadius(23),
                Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 22),
                Padding = new Thickness(2, 0, 0, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = playScale,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 2, Opacity = 0.5 },
                Child = CinemaTheme.MakeIcon("play", 19, CinemaTheme.DarkTextBrush)
            };
            g.Children.Add(playCircle);

            var infoBtn = CinemaTheme.CreateIconButton("info", 30, 15);
            infoBtn.HorizontalAlignment = HorizontalAlignment.Right;
            infoBtn.VerticalAlignment = VerticalAlignment.Top;
            infoBtn.Margin = new Thickness(0, 8, 8, 0);
            infoBtn.Background = new SolidColorBrush(Color.FromArgb(165, 9, 10, 15));
            infoBtn.Opacity = 0;
            infoBtn.ToolTip = "影片详情";
            infoBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (onOpen != null) onOpen(item);
            };
            g.Children.Add(infoBtn);

            var metaStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(14, 0, 14, 12)
            };
            metaStack.Children.Add(new TextBlock
            {
                Text = item.DisplayTitle,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            string sub = (resume.EpLabel.Length > 0 ? resume.EpLabel + " · " : "") +
                (resume.RemainMins > 0 ? ("剩余 " + resume.RemainMins + " 分钟") : ("已看 " + resume.Mins + " 分钟"));
            metaStack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 12,
                Foreground = CinemaTheme.MutedBrush,
                Margin = new Thickness(0, 2, 0, 0)
            });
            g.Children.Add(metaStack);

            var pb = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Height = 3.5, Background = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)) };
            pb.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = w * (resume.Pct / 100.0), Background = CinemaTheme.AccentBrush });
            g.Children.Add(pb);

            var cLift = new TranslateTransform(0, 0);
            var cShadow = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 4, Opacity = 0.32 };
            var cShadowLayer = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = card.CornerRadius,
                Background = CinemaTheme.SurfaceBrush,
                IsHitTestVisible = false,
                Effect = cShadow
            };
            card.Child = g;
            card.Margin = new Thickness(0);
            var cHost = new Grid { Width = w, Height = h, Margin = new Thickness(0, 0, 16, 0), Cursor = Cursors.Hand, RenderTransform = cLift };
            cHost.Children.Add(cShadowLayer);
            cHost.Children.Add(card);
            var cEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            cHost.MouseEnter += delegate
            {
                card.BorderBrush = CinemaTheme.AccentBorderBrush;
                playCircle.Background = CinemaTheme.AccentBrush;
                cLift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-5.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = cEase });
                cImgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.07, TimeSpan.FromMilliseconds(300)) { EasingFunction = cEase });
                cImgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.07, TimeSpan.FromMilliseconds(300)) { EasingFunction = cEase });
                playScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(200)) { EasingFunction = cEase });
                playScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(200)) { EasingFunction = cEase });
                infoBtn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = cEase });
                cShadow.Color = Color.FromRgb(245, 181, 71);
                cShadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(22.0, TimeSpan.FromMilliseconds(200)));
            };
            cHost.MouseLeave += delegate
            {
                card.BorderBrush = CinemaTheme.LineBrush;
                playCircle.Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255));
                cLift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = cEase });
                cImgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = cEase });
                cImgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = cEase });
                playScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = cEase });
                playScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = cEase });
                infoBtn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = cEase });
                cShadow.Color = Colors.Black;
                cShadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(12.0, TimeSpan.FromMilliseconds(220)));
            };
            cHost.MouseLeftButtonUp += delegate { if (onPlay != null) onPlay(item, resume.Fid); };
            return cHost;
        }

        private static FrameworkElement CreateHorizontalShelf(
            string title,
            string subtitle,
            List<FrameworkElement> cards,
            Action onMore = null)
        {
            if (cards == null || cards.Count == 0) return null;
            var section = new StackPanel { Margin = new Thickness(0, 0, 0, 34) };

            var head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush });
            if (!string.IsNullOrEmpty(subtitle))
                left.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Foreground = CinemaTheme.Muted2Brush, Margin = new Thickness(0, 2, 0, 0) });
            head.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var sv = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.HorizontalOnly
            };
            var rowPanel = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var c in cards) rowPanel.Children.Add(c);
            sv.Content = rowPanel;

            // Smooth horizontal scroll helper for < / > buttons & Shift+Wheel
            double hTarget = 0;
            bool hAnimating = false;
            EventHandler hTick = null;
            hTick = delegate
            {
                double cur = sv.HorizontalOffset;
                double diff = hTarget - cur;
                if (Math.Abs(diff) < 0.8)
                {
                    sv.ScrollToHorizontalOffset(hTarget);
                    hAnimating = false;
                    CompositionTarget.Rendering -= hTick;
                }
                else
                {
                    sv.ScrollToHorizontalOffset(cur + diff * 0.24);
                }
            };
            Action<double> smoothScrollH = delegate(double delta)
            {
                if (!hAnimating) hTarget = sv.HorizontalOffset;
                hTarget = Math.Max(0, Math.Min(sv.ScrollableWidth, hTarget + delta));
                if (!hAnimating)
                {
                    hAnimating = true;
                    CompositionTarget.Rendering += hTick;
                }
            };
            sv.Unloaded += delegate
            {
                if (hAnimating)
                {
                    hAnimating = false;
                    CompositionTarget.Rendering -= hTick;
                }
            };

            // CRITICAL FIX: Nested WPF ScrollViewer swallows vertical MouseWheel even when VerticalScrollBarVisibility=Disabled!
            // Shift+Wheel scrolls shelf horizontally; normal Wheel bubbles up to outer vertical page ScrollViewer.
            sv.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    e.Handled = true;
                    smoothScrollH(-e.Delta * 1.4);
                    return;
                }
                e.Handled = true;
                var parent = sv.Parent as UIElement;
                if (parent != null)
                {
                    var bubble = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    {
                        RoutedEvent = UIElement.MouseWheelEvent,
                        Source = sender
                    };
                    parent.RaiseEvent(bubble);
                }
            };

            var btnL = CinemaTheme.CreateIconButton("back", 32, 15, CinemaTheme.MutedBrush);
            var btnR = CinemaTheme.CreateIconButton("chevronRight", 32, 15, CinemaTheme.MutedBrush);
            btnL.Click += delegate { smoothScrollH(-560); };
            btnR.Click += delegate { smoothScrollH(560); };
            right.Children.Add(btnL);
            right.Children.Add(btnR);

            if (onMore != null)
            {
                var more = new Button
                {
                    Content = new TextBlock { Text = "全部 ›", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.MutedBrush },
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(10, 4, 4, 4),
                    Cursor = Cursors.Hand,
                    Template = CinemaTheme.RoundedButtonTemplate(6)
                };
                more.MouseEnter += delegate { ((TextBlock)more.Content).Foreground = CinemaTheme.Accent2Brush; };
                more.MouseLeave += delegate { ((TextBlock)more.Content).Foreground = CinemaTheme.MutedBrush; };
                more.Click += delegate { onMore(); };
                right.Children.Add(more);
            }
            head.Children.Add(right);
            section.Children.Add(head);
            section.Children.Add(sv);
            return section;
        }

        /* =================================================================
           HomeView
           ================================================================= */
        public static FrameworkElement BuildHomeView(
            AppStore store,
            MetadataService meta,
            bool scanning,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay,
            Action<string> onNavigate,
            Action onPickFolder,
            Action onScanAll,
            Action<MovieCollection> onOpenCollection = null,
            Action<MediaItem> onRematch = null,
            Action<MediaItem> onDelete = null)
        {
            var items = store.Library;
            if (items.Count == 0)
            {
                return BuildEmptyLibrary(scanning, onPickFolder, onScanAll);
            }

            var root = new StackPanel { Margin = new Thickness(0, 0, 0, 48) };

            // 1. Full-bleed Hero showcase
            var heroList = items
                .OrderByDescending(delegate(MediaItem x) { return (string.IsNullOrEmpty(x.Cover) && string.IsNullOrEmpty(x.CoverRemote)) ? -1.0 : x.RatingValue; })
                .Take(5)
                .ToList();
            root.Children.Add(BuildHeroBanner(heroList, store, meta, onOpen, onPlay));

            var body = new StackPanel { MaxWidth = 1420, Margin = new Thickness(44, 10, 44, 0) };

            // 2. Continue watching (16:9 wide cards)
            var contPairs = new List<Tuple<MediaItem, ResumeSummary>>();
            foreach (var it in items)
            {
                var r = GetResume(it, store);
                if (r != null) contPairs.Add(Tuple.Create(it, r));
            }
            contPairs.Sort(delegate(Tuple<MediaItem, ResumeSummary> a, Tuple<MediaItem, ResumeSummary> b) { return b.Item2.At.CompareTo(a.Item2.At); });
            if (contPairs.Count > 0)
            {
                var cCards = new List<FrameworkElement>();
                foreach (var pair in contPairs.Take(10))
                    cCards.Add(CreateContinueCard(pair.Item1, pair.Item2, store, meta, onOpen, onPlay));
                body.Children.Add(CreateHorizontalShelf("继续观看", "从上次离开的瞬间接着看", cCards));
            }

            // 3. Recently added
            var recent = items.OrderByDescending(delegate(MediaItem x) { return x.AddedAt; }).Take(14).ToList();
            var rCards = new List<FrameworkElement>();
            foreach (var it in recent) rCards.Add(CreatePosterCard(it, store, meta, onOpen, onPlay, 176, onRematch, onDelete));
            body.Children.Add(CreateHorizontalShelf("最近入库", "最新整理进入片库的影视", rCards, delegate { onNavigate("movies"); }));

            // 4. Top movies (auto-grouping movie series into sleek stacked Collection cards!)
            var moviesAll = items.Where(delegate(MediaItem x) { return x.Kind == "movie"; })
                .OrderByDescending(delegate(MediaItem x) { return x.RatingValue; }).ToList();
            if (moviesAll.Count > 0)
            {
                var movieEntries = MediaParser.BuildLibraryDisplayEntries(moviesAll, onOpenCollection != null, "rating").Take(14).ToList();
                var mCards = new List<FrameworkElement>();
                foreach (var ent in movieEntries)
                {
                    if (ent.IsCollection && onOpenCollection != null)
                        mCards.Add(CreateCollectionCard(ent.Collection, store, meta, onOpenCollection));
                    else if (ent.Item != null)
                        mCards.Add(CreatePosterCard(ent.Item, store, meta, onOpen, onPlay, 176, onRematch, onDelete));
                }
                body.Children.Add(CreateHorizontalShelf("高分电影", "精选高口碑电影 · 同系列自动归集", mCards, delegate { onNavigate("movies"); }));
            }

            // 5. Top TV
            var tvs = items.Where(delegate(MediaItem x) { return x.Kind == "tv"; })
                .OrderByDescending(delegate(MediaItem x) { return x.RatingValue; }).Take(14).ToList();
            if (tvs.Count > 0)
            {
                var tCards = new List<FrameworkElement>();
                foreach (var it in tvs) tCards.Add(CreatePosterCard(it, store, meta, onOpen, onPlay, 176, onRematch, onDelete));
                body.Children.Add(CreateHorizontalShelf("精选剧集", "沉浸追剧，自动记忆每集进度", tCards, delegate { onNavigate("tv"); }));
            }

            // Minimal footer
            var foot = new Border
            {
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 20, 0, 0),
                Margin = new Thickness(0, 10, 0, 0)
            };
            var fg = new Grid();
            fg.Children.Add(new TextBlock
            {
                Text = "私人片库 · 已收录 " + items.Count + " 部作品",
                FontSize = 12.5,
                Foreground = CinemaTheme.Muted2Brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            var syncBtn = CinemaTheme.CreateGlassButton(scanning ? "正在同步…" : "同步片库", "refresh", 34, 12.5);
            syncBtn.IsEnabled = !scanning;
            syncBtn.HorizontalAlignment = HorizontalAlignment.Right;
            syncBtn.Click += delegate { onScanAll(); };
            fg.Children.Add(syncBtn);
            foot.Child = fg;
            body.Children.Add(foot);

            root.Children.Add(body);
            return root;
        }

        private static FrameworkElement BuildHeroBanner(
            List<MediaItem> heroList,
            AppStore store,
            MetadataService meta,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay)
        {
            int idx = 0;
            var host = new Grid { Height = 490, ClipToBounds = true, Background = CinemaTheme.BgElevBrush };

            var bgScale = new ScaleTransform(1.06, 1.06);
            var bgImg = new Image
            {
                Stretch = Stretch.UniformToFill,
                Opacity = 0.55,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = bgScale,
                Effect = new BlurEffect { Radius = 36, KernelType = KernelType.Gaussian }
            };
            host.Children.Add(bgImg);

            // Multi-layer cinema vignette
            host.Children.Add(new Border
            {
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(240, 9, 10, 15), 0),
                        new GradientStop(Color.FromArgb(165, 9, 10, 15), 0.48),
                        new GradientStop(Color.FromArgb(75, 9, 10, 15), 1)
                    }, 0)
            });
            host.Children.Add(new Border
            {
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(90, 9, 10, 15), 0),
                        new GradientStop(Color.FromArgb(25, 9, 10, 15), 0.45),
                        new GradientStop(Color.FromArgb(255, 9, 10, 15), 1)
                    }, 90)
            });

            var contentWrap = new Grid
            {
                MaxWidth = 1420,
                Margin = new Thickness(44, 78, 44, 42),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            contentWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            contentWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            contentWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });

            var leftTx = new TranslateTransform(0, 0);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = leftTx };
            var eyebrow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var titleTb = new TextBlock { FontSize = 40, FontWeight = FontWeights.ExtraBold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 10) };
            var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var introTb = new TextBlock { FontSize = 14, LineHeight = 23, Foreground = new SolidColorBrush(Color.FromArgb(204, 245, 246, 250)), TextWrapping = TextWrapping.Wrap, MaxWidth = 600, Margin = new Thickness(0, 0, 0, 22) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal };

            left.Children.Add(eyebrow);
            left.Children.Add(titleTb);
            left.Children.Add(metaRow);
            left.Children.Add(introTb);
            left.Children.Add(actions);
            Grid.SetColumn(left, 0);
            contentWrap.Children.Add(left);

            var heroPosterScale = new ScaleTransform(1.0, 1.0);
            var heroPosterTx = new TranslateTransform(0, 0);
            var heroPosterTf = new TransformGroup();
            heroPosterTf.Children.Add(heroPosterScale);
            heroPosterTf.Children.Add(heroPosterTx);
            var posterBorder = new Border
            {
                Width = 216,
                Height = 324,
                CornerRadius = new CornerRadius(15),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Background = CinemaTheme.SurfaceBrush,
                Cursor = Cursors.Hand,
                ClipToBounds = true,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = heroPosterTf,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 8, Opacity = 0.65 }
            };
            var posterImg = new Image { Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 216, 324), 14, 14) };
            RenderOptions.SetBitmapScalingMode(posterImg, BitmapScalingMode.HighQuality);
            posterBorder.Child = posterImg;
            Grid.SetColumn(posterBorder, 2);
            contentWrap.Children.Add(posterBorder);

            MediaItem currentHeroItem = null;
            var heroEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            posterBorder.MouseEnter += delegate
            {
                heroPosterScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.04, TimeSpan.FromMilliseconds(220)) { EasingFunction = heroEase });
                heroPosterScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.04, TimeSpan.FromMilliseconds(220)) { EasingFunction = heroEase });
                heroPosterTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = heroEase });
                posterBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
            };
            posterBorder.MouseLeave += delegate
            {
                heroPosterScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = heroEase });
                heroPosterScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = heroEase });
                heroPosterTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = heroEase });
                posterBorder.BorderBrush = CinemaTheme.LineStrongBrush;
            };
            posterBorder.MouseLeftButtonUp += delegate { if (currentHeroItem != null && onOpen != null) onOpen(currentHeroItem); };

            host.Children.Add(contentWrap);

            var dotsBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 44, 16)
            };
            host.Children.Add(dotsBar);

            var heroQuint = new QuinticEase { EasingMode = EasingMode.EaseOut };
            Action renderSlide = null;
            renderSlide = delegate
            {
                if (heroList.Count == 0) return;
                var it = heroList[idx % heroList.Count];
                currentHeroItem = it;
                var res = GetResume(it, store);

                bgImg.Source = null;
                posterImg.Source = null;
                ImageCache.LoadCoverInto(bgImg, it, store, meta, 320);
                ImageCache.LoadCoverInto(posterImg, it, store, meta, 420);

                // Silky Hero cross-fade + gentle Ken Burns zoom + staggered rise
                bgImg.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.12, 0.56, TimeSpan.FromMilliseconds(560)) { EasingFunction = heroEase });
                bgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.10, 1.02, TimeSpan.FromMilliseconds(950)) { EasingFunction = heroEase });
                bgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.10, 1.02, TimeSpan.FromMilliseconds(950)) { EasingFunction = heroEase });
                left.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(360)) { EasingFunction = heroQuint });
                leftTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18.0, 0.0, TimeSpan.FromMilliseconds(380)) { EasingFunction = heroQuint });
                posterBorder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(380)) { EasingFunction = heroQuint });
                heroPosterTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14.0, 0.0, TimeSpan.FromMilliseconds(400)) { EasingFunction = heroQuint });

                eyebrow.Children.Clear();
                eyebrow.Children.Add(MakePill("精选 · " + (it.Kind == "tv" ? "剧集" : "电影"), CinemaTheme.AccentSoftBrush, CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));
                if (it.HasMultipleProviders)
                {
                    string hProv = it.ProviderBadgeLabel;
                    eyebrow.Children.Add(MakePill((!string.IsNullOrEmpty(hProv) ? hProv : "多网盘") + " 多源", CinemaTheme.AccentSoftBrush, CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));
                }
                if (!string.IsNullOrEmpty(it.ResolutionBadge))
                    eyebrow.Children.Add(MakePill(it.ResolutionBadge, CinemaTheme.GlassLightBrush, CinemaTheme.LineStrongBrush, CinemaTheme.TextBrush));
                if (it.RatingValue > 0)
                    eyebrow.Children.Add(MakePill("★ " + it.RatingValue.ToString("0.0"), new SolidColorBrush(Color.FromArgb(140, 9, 10, 15)), CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));

                titleTb.Text = it.DisplayTitle;

                metaRow.Children.Clear();
                if (it.Year.HasValue) metaRow.Children.Add(new TextBlock { Text = it.Year.Value.ToString(), FontSize = 13.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
                if (it.Meta != null && it.Meta.Durations.Count > 0) metaRow.Children.Add(new TextBlock { Text = it.Meta.Durations[0], FontSize = 13.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
                if (it.Kind == "tv" && it.EpisodeTotal > 0) metaRow.Children.Add(new TextBlock { Text = "全 " + it.EpisodeTotal + " 集", FontSize = 13.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
                if (it.Meta != null)
                {
                    foreach (var g in it.Meta.Genres.Take(3))
                        metaRow.Children.Add(MakePill(g, CinemaTheme.GlassLightBrush, Brushes.Transparent, CinemaTheme.TextBrush));
                }

                string rawIntro = (it.Meta != null && !string.IsNullOrEmpty(it.Meta.Intro))
                    ? it.Meta.Intro
                    : "已收录至你的私人影院，点击立即开始高清流畅播放。";
                introTb.Text = rawIntro.Length > 110 ? (rawIntro.Substring(0, 110).TrimEnd() + "…") : rawIntro;

                actions.Children.Clear();
                string playText = res != null ? ("继续观看" + (res.EpLabel.Length > 0 ? " · " + res.EpLabel : "")) : "立即播放";
                var playBtn = CinemaTheme.CreateIvoryButton(playText, "play", 46, 15);
                playBtn.Click += delegate { if (onPlay != null) onPlay(it, res != null ? res.Fid : null); };
                var detailBtn = CinemaTheme.CreateGlassButton("影片详情", "info", 46, 14.5);
                detailBtn.Margin = new Thickness(12, 0, 0, 0);
                detailBtn.Click += delegate { if (onOpen != null) onOpen(it); };
                actions.Children.Add(playBtn);
                actions.Children.Add(detailBtn);

                dotsBar.Children.Clear();
                if (heroList.Count > 1)
                {
                    for (int i = 0; i < heroList.Count; i++)
                    {
                        int li = i;
                        bool active = li == idx;
                        var bar = new Border
                        {
                            Width = active ? 36 : 18,
                            Height = 4,
                            CornerRadius = new CornerRadius(2),
                            Background = active ? CinemaTheme.AccentBrush : new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)),
                            Margin = new Thickness(6, 0, 0, 0),
                            Cursor = Cursors.Hand
                        };
                        bar.MouseLeftButtonUp += delegate { idx = li; renderSlide(); };
                        dotsBar.Children.Add(bar);
                    }
                }
            };

            renderSlide();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8.5) };
            timer.Tick += delegate
            {
                if (heroList.Count > 1 && !host.IsMouseOver)
                {
                    idx = (idx + 1) % heroList.Count;
                    renderSlide();
                }
            };
            timer.Start();
            host.Unloaded += delegate { timer.Stop(); };

            return host;
        }

        private static Border MakePill(string text, Brush bg, Brush border, Brush fg)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(999),
                Background = bg,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 8, 6),
                Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = fg }
            };
        }

        private static FrameworkElement BuildEmptyLibrary(bool scanning, Action onPickFolder, Action onScanAll)
        {
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 130, 0, 80),
                MaxWidth = 480
            };
            var iconBox = new Border
            {
                Width = 82,
                Height = 82,
                CornerRadius = new CornerRadius(22),
                Background = CinemaTheme.AccentSoftBrush,
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 22),
                Child = CinemaTheme.MakeIcon(scanning ? "scan" : "film", 36, CinemaTheme.AccentBrush)
            };
            stack.Children.Add(iconBox);
            stack.Children.Add(new TextBlock
            {
                Text = scanning ? "正在构建你的片库…" : "导入你的第一批影片",
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });
            stack.Children.Add(new TextBlock
            {
                Text = scanning
                    ? "正在扫描网盘里的电影与剧集，稍候会自动呈现海报墙。"
                    : "选择已连接网盘中存放影视资源的文件夹，QuarkBox 会自动整理剧集并匹配精美海报墙。",
                FontSize = 14,
                LineHeight = 23,
                Foreground = CinemaTheme.MutedBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 26)
            });
            if (!scanning)
            {
                var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                var pickBtn = CinemaTheme.CreateIvoryButton("选择文件夹导入", "folder", 44, 14.5);
                pickBtn.Click += delegate { if (onPickFolder != null) onPickFolder(); };
                var allBtn = CinemaTheme.CreateGlassButton("扫描整个网盘", "scan", 44, 14.5);
                allBtn.Margin = new Thickness(12, 0, 0, 0);
                allBtn.Click += delegate { if (onScanAll != null) onScanAll(); };
                btns.Children.Add(pickBtn);
                btns.Children.Add(allBtn);
                stack.Children.Add(btns);
            }
            return stack;
        }

        public static FrameworkElement CreateCollectionCard(
            MovieCollection col,
            AppStore store,
            MetadataService meta,
            Action<MovieCollection> onOpenCollection,
            double width = 176,
            bool cinemaDesignMode = false,
            Action<string, MovieCollection> onDropItemToCollection = null)
        {
            double height = Math.Round(width * 1.5);
            var cover = col.CoverItem;

            var root = new StackPanel
            {
                Width = width,
                Margin = new Thickness(0, 0, 18, 22),
                Cursor = Cursors.Hand
            };

            // Stacked physical box-set deck container locked to exact card height for uniform grid alignment
            var deckHost = new Grid
            {
                Width = width,
                Height = height
            };

            // Back stacked card #2
            deckHost.Children.Add(new Border
            {
                Width = width - 22,
                Height = 10,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 0),
                CornerRadius = new CornerRadius(10, 10, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(140, 42, 48, 66)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 245, 181, 71)),
                BorderThickness = new Thickness(1, 1, 1, 0)
            });

            // Back stacked card #1
            deckHost.Children.Add(new Border
            {
                Width = width - 10,
                Height = 10,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
                CornerRadius = new CornerRadius(11, 11, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(195, 29, 34, 51)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 245, 181, 71)),
                BorderThickness = new Thickness(1, 1, 1, 0)
            });

            double artH = height - 6;
            var artBorder = new Border
            {
                Width = width,
                Height = artH,
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(13),
                Background = ImageCache.FallbackPosterBrush(col.Title),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1.2),
                ClipToBounds = true
            };

            var artGrid = new Grid
            {
                Clip = new RectangleGeometry(new Rect(0, 0, width, artH), 12, 12)
            };

            var imgScale = new ScaleTransform(1.0, 1.0);
            var img = new Image
            {
                Stretch = Stretch.UniformToFill,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = imgScale
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (cover != null) ImageCache.LoadCoverInto(img, cover, store, meta, 340);
            artGrid.Children.Add(img);

            artGrid.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 76,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(Color.FromArgb(0, 9, 10, 15), Color.FromArgb(220, 9, 10, 15), 90)
            });

            // Top-left glowing Amber Collection Badge
            artGrid.Children.Add(new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8),
                CornerRadius = new CornerRadius(6),
                Background = CinemaTheme.AccentBrush,
                Padding = new Thickness(7, 2.5, 7, 2.5),
                Child = new TextBlock
                {
                    Text = "合集 · " + col.Items.Count + " 部",
                    FontSize = 10.5,
                    FontWeight = FontWeights.ExtraBold,
                    Foreground = CinemaTheme.DarkTextBrush
                }
            });

            if (col.BestRating > 0.1)
            {
                artGrid.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(8),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(196, 9, 10, 15)),
                    BorderBrush = CinemaTheme.AccentBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 2, 6, 2),
                    Child = new TextBlock
                    {
                        Text = "★ " + col.BestRating.ToString("0.0"),
                        FontSize = 10.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = CinemaTheme.Accent2Brush
                    }
                });
            }

            artBorder.Child = artGrid;
            deckHost.Children.Add(artBorder);

            var cardTx = new TranslateTransform(0, 0);
            var cardScale = new ScaleTransform(1.0, 1.0);
            var tg = new TransformGroup();
            tg.Children.Add(cardScale);
            tg.Children.Add(cardTx);
            root.RenderTransformOrigin = new Point(0.5, 0.5);
            root.RenderTransform = tg;

            var titleTb = new TextBlock
            {
                Text = col.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 9, 2, 0),
                ToolTip = col.Title
            };
            var subTb = new TextBlock
            {
                Text = string.IsNullOrEmpty(col.YearSpan) ? "电影系列" : col.YearSpan,
                FontSize = 11.5,
                Foreground = CinemaTheme.Accent2Brush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 3, 2, 0)
            };

            root.Children.Add(deckHost);
            root.Children.Add(titleTb);
            root.Children.Add(subTb);

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            root.MouseEnter += delegate
            {
                artBorder.BorderBrush = CinemaTheme.Accent2Brush;
                cardTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.025, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.025, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
            };
            root.MouseLeave += delegate
            {
                artBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
                cardTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
                imgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            };
            root.MouseLeftButtonUp += delegate
            {
                if (onOpenCollection != null) onOpenCollection(col);
            };
            if (cinemaDesignMode && onDropItemToCollection != null)
            {
                root.AllowDrop = true;
                artBorder.AllowDrop = true;
                root.DragEnter += delegate(object s, DragEventArgs e)
                {
                    if (e.Data != null && e.Data.GetDataPresent("QuarkBoxMediaId"))
                    {
                        e.Effects = DragDropEffects.Move;
                        artBorder.BorderBrush = CinemaTheme.Accent2Brush;
                        artBorder.BorderThickness = new Thickness(2.5);
                    }
                    else e.Effects = DragDropEffects.None;
                    e.Handled = true;
                };
                root.DragOver += delegate(object s, DragEventArgs e)
                {
                    e.Effects = (e.Data != null && e.Data.GetDataPresent("QuarkBoxMediaId")) ? DragDropEffects.Move : DragDropEffects.None;
                    e.Handled = true;
                };
                root.DragLeave += delegate
                {
                    artBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
                    artBorder.BorderThickness = new Thickness(1.2);
                };
                root.Drop += delegate(object s, DragEventArgs e)
                {
                    artBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
                    artBorder.BorderThickness = new Thickness(1.2);
                    if (e.Data != null && e.Data.GetDataPresent("QuarkBoxMediaId"))
                    {
                        string mid = Convert.ToString(e.Data.GetData("QuarkBoxMediaId"));
                        if (!string.IsNullOrEmpty(mid)) onDropItemToCollection(mid, col);
                        e.Effects = DragDropEffects.Move;
                    }
                    e.Handled = true;
                };
            }
            return root;
        }

        public static FrameworkElement BuildCollectionView(
            MovieCollection col,
            AppStore store,
            MetadataService meta,
            Action onBack,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay,
            Action<MediaItem> onRematch = null,
            Action<MediaItem> onDelete = null,
            bool cinemaDesignMode = false,
            Action<string, string> onMoveItemToFolder = null,
            Action<string> onNewFolderWithItem = null,
            Action<string, MovieCollection> onAdoptCollectionWithItem = null)
        {
            if (col == null) return new Grid();
            var root = new Grid();

            var bgImg = new Image
            {
                Height = 420,
                VerticalAlignment = VerticalAlignment.Top,
                Stretch = Stretch.UniformToFill,
                Opacity = 0.36,
                Effect = new BlurEffect { Radius = 42, KernelType = KernelType.Gaussian }
            };
            if (col.CoverItem != null) ImageCache.LoadCoverInto(bgImg, col.CoverItem, store, meta, 500);
            root.Children.Add(bgImg);
            root.Children.Add(new Border
            {
                Height = 440,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(80, 9, 10, 15), 0),
                        new GradientStop(Color.FromArgb(255, 9, 10, 15), 1)
                    }, 90)
            });

            var content = new StackPanel { MaxWidth = 1420, Margin = new Thickness(44, 92, 44, 60) };

            var topRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 22) };
            var backBtn = CinemaTheme.CreateGlassButton("返回片库", "back", 36, 13.5);
            backBtn.Click += delegate { if (onBack != null) onBack(); };
            topRow.Children.Add(backBtn);
            content.Children.Add(topRow);

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 26) };
            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            pillRow.Children.Add(MakePill("电影系列合集", CinemaTheme.AccentSoftBrush, CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));
            pillRow.Children.Add(MakePill(col.YearSpan, CinemaTheme.GlassLightBrush, CinemaTheme.LineBrush, CinemaTheme.TextBrush));
            if (col.BestRating > 0.1)
                pillRow.Children.Add(MakePill("最高 ★ " + col.BestRating.ToString("0.0"), CinemaTheme.GlassLightBrush, CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));
            header.Children.Add(pillRow);

            header.Children.Add(new TextBlock
            {
                Text = col.Title,
                FontSize = 34,
                FontWeight = FontWeights.ExtraBold,
                Foreground = CinemaTheme.TextBrush
            });

            if (col.Items.Count > 0)
            {
                var firstMovie = col.Items[0];
                var playFirst = CinemaTheme.CreateIvoryButton("从第 1 部开始播放：" + firstMovie.DisplayTitle, "play", 42, 14);
                playFirst.HorizontalAlignment = HorizontalAlignment.Left;
                playFirst.Margin = new Thickness(0, 16, 0, 0);
                playFirst.Click += delegate { if (onPlay != null) onPlay(firstMovie, null); };
                header.Children.Add(playFirst);
            }
            content.Children.Add(header);

            var grid = new WrapPanel();
            foreach (var it in col.Items)
                grid.Children.Add(CreatePosterCard(it, store, meta, onOpen, onPlay, 176, onRematch, onDelete,
                    cinemaDesignMode, onMoveItemToFolder, onNewFolderWithItem, null, null, null, onAdoptCollectionWithItem));
            content.Children.Add(grid);

            root.Children.Add(content);
            return root;
        }

        /* =================================================================
           LibraryView — Movies / TV / Search with Dynamic Genre Filter
           ================================================================= */
        public static FrameworkElement BuildLibraryView(
            string kind,
            string searchQuery,
            AppStore store,
            MetadataService meta,
            bool scanning,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay,
            Action onClearSearch,
            Action onPickFolder,
            Action onScanAll,
            Action<MovieCollection> onOpenCollection = null,
            Action<MediaItem> onRematch = null,
            Action<MediaItem> onDelete = null,
            bool cinemaDesignMode = false,
            Action onToggleDesignMode = null,
            Action onNewCustomFolder = null,
            Action<CustomFolder> onOpenCustomFolder = null,
            Action<CustomFolder> onRenameCustomFolder = null,
            Action<CustomFolder> onDeleteCustomFolder = null,
            Action<string, string> onMoveItemToFolder = null,
            Action<string> onNewFolderWithItem = null,
            Action<string, MovieCollection> onAdoptCollectionWithItem = null,
            LibraryFilterState viewState = null)
        {
            if (store.Library.Count == 0 &&
                (store.Config == null || store.Config.CustomFolders == null || store.Config.CustomFolders.Count == 0) &&
                !cinemaDesignMode)
                return BuildEmptyLibrary(scanning, onPickFolder, onScanAll);

            var state = viewState ?? new LibraryFilterState { Filter = string.IsNullOrEmpty(kind) ? "all" : kind };
            if (!string.IsNullOrEmpty(searchQuery)) state.GroupCollections = false;

            var root = new StackPanel { MaxWidth = 1420, Margin = new Thickness(44, 96, 44, 60) };

            var head = new Grid { Margin = new Thickness(0, 0, 0, 20) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var headLeft = new StackPanel();
            var hTitle = new TextBlock
            {
                Text = !string.IsNullOrEmpty(searchQuery) ? ("搜索 “" + searchQuery + "”") : (kind == "tv" ? "剧集" : (kind == "movie" ? "电影" : "全部片库")),
                FontSize = 30,
                FontWeight = FontWeights.ExtraBold,
                Foreground = CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var hSub = new TextBlock { FontSize = 13.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 4, 0, 0) };
            headLeft.Children.Add(hTitle);
            headLeft.Children.Add(hSub);
            Grid.SetColumn(headLeft, 0);
            head.Children.Add(headLeft);

            if (!string.IsNullOrEmpty(searchQuery))
            {
                var clr = CinemaTheme.CreateGlassButton("清除搜索", "close", 34, 13);
                clr.HorizontalAlignment = HorizontalAlignment.Right;
                clr.VerticalAlignment = VerticalAlignment.Center;
                clr.Margin = new Thickness(12, 0, 0, 0);
                clr.Click += delegate { if (onClearSearch != null) onClearSearch(); };
                Grid.SetColumn(clr, 1);
                head.Children.Add(clr);
            }
            root.Children.Add(head);

            var toolbar = new Grid { Margin = new Thickness(0, 0, 0, 24) };
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var leftBar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var sortBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(leftBar, 0);
            Grid.SetColumn(sortBar, 1);
            toolbar.Children.Add(leftBar);
            toolbar.Children.Add(sortBar);
            root.Children.Add(toolbar);

            var gridPanel = new WrapPanel();
            var emptyAfterFoldersNote = new TextBlock
            {
                Text = "片库暂无更多未归类影片，可切换筛选条件、在设置中同步更多目录，或拖动上方海报进出自定义文件夹。",
                FontSize = 13.5,
                Foreground = CinemaTheme.Muted2Brush,
                Margin = new Thickness(0, 16, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };

            if (cinemaDesignMode)
            {
                var banner = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = CinemaTheme.AccentSoftBrush,
                    BorderBrush = CinemaTheme.AccentBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(16, 12, 16, 12),
                    Margin = new Thickness(0, 0, 0, 18)
                };
                var bg = new Grid();
                bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var bLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                bLeft.Children.Add(new TextBlock { Text = "自设计私人影院模式", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.Accent2Brush });
                bLeft.Children.Add(new TextBlock { Text = "拖动任意海报到顶部吸顶停靠栏、文件夹或系列合集卡片即可归类（边缘自动滚动）；右键海报也可快速归类。", FontSize = 12, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 3, 12, 0), TextWrapping = TextWrapping.Wrap });
                Grid.SetColumn(bLeft, 0);
                bg.Children.Add(bLeft);
                var bBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (onNewCustomFolder != null)
                {
                    var nb = CinemaTheme.CreateIvoryButton("新建文件夹", "folder", 34, 12.5);
                    nb.Click += delegate { onNewCustomFolder(); };
                    bBtns.Children.Add(nb);
                }
                if (onToggleDesignMode != null)
                {
                    var fb = CinemaTheme.CreateGlassButton("完成设计", "check", 34, 12.5);
                    fb.Margin = new Thickness(8, 0, 0, 0);
                    fb.Click += delegate { onToggleDesignMode(); };
                    bBtns.Children.Add(fb);
                }
                Grid.SetColumn(bBtns, 1);
                bg.Children.Add(bBtns);
                banner.Child = bg;
                root.Children.Add(banner);
            }
            root.Children.Add(gridPanel);
            root.Children.Add(emptyAfterFoldersNote);

            Action rebuild = null;
            rebuild = delegate
            {
                List<MediaItem> libSnap;
                lock (store.LibraryLock)
                {
                    libSnap = new List<MediaItem>(store.Library);
                }
                var cfSnap = new List<CustomFolder>();
                lock (store.ConfigLock)
                {
                    if (store.Config != null && store.Config.CustomFolders != null)
                        cfSnap.AddRange(store.Config.CustomFolders);
                }

                // Extract top genres for current type filter
                var genreCounts = new Dictionary<string, int>();
                foreach (var it in libSnap)
                {
                    if (state.Filter != "all" && it.Kind != state.Filter) continue;
                    if (it.Meta == null) continue;
                    foreach (var g in it.Meta.Genres)
                    {
                        int c;
                        genreCounts.TryGetValue(g, out c);
                        genreCounts[g] = c + 1;
                    }
                }
                var topGenres = genreCounts.OrderByDescending(delegate(KeyValuePair<string, int> kv) { return kv.Value; })
                    .Take(8).Select(delegate(KeyValuePair<string, int> kv) { return kv.Key; }).ToList();

                // Toolbar type & genre chips
                leftBar.Children.Clear();
                string[][] types = { new[] { "all", "全部" }, new[] { "movie", "电影" }, new[] { "tv", "剧集" } };
                var typePill = new Border
                {
                    CornerRadius = new CornerRadius(999),
                    Background = CinemaTheme.SurfaceBrush,
                    BorderBrush = CinemaTheme.LineBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(3),
                    Margin = new Thickness(0, 0, 12, 6)
                };
                var typeRow = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var tp in types)
                {
                    string tid = tp[0], tlabel = tp[1];
                    bool act = state.Filter == tid;
                    var b = new Button
                    {
                        Content = new TextBlock { Text = tlabel, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = act ? CinemaTheme.DarkTextBrush : CinemaTheme.MutedBrush },
                        Height = 30,
                        Padding = new Thickness(14, 0, 14, 0),
                        Background = act ? CinemaTheme.IvoryBrush : Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Cursor = Cursors.Hand,
                        Template = CinemaTheme.RoundedButtonTemplate(15)
                    };
                    b.Click += delegate { state.Filter = tid; state.Genre = "all"; rebuild(); };
                    typeRow.Children.Add(b);
                }
                typePill.Child = typeRow;
                leftBar.Children.Add(typePill);

                if (topGenres.Count > 1)
                {
                    var allG = new List<string> { "all" };
                    allG.AddRange(topGenres);
                    foreach (var g in allG)
                    {
                        string lg = g;
                        bool act = state.Genre == lg;
                        var gb = new Button
                        {
                            Content = new TextBlock { Text = lg == "all" ? "全部类型" : lg, FontSize = 12.5, FontWeight = act ? FontWeights.SemiBold : FontWeights.Normal, Foreground = act ? CinemaTheme.Accent2Brush : CinemaTheme.MutedBrush },
                            Height = 32,
                            Padding = new Thickness(12, 0, 12, 0),
                            Margin = new Thickness(0, 0, 6, 6),
                            Background = act ? CinemaTheme.AccentSoftBrush : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
                            BorderBrush = act ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush,
                            BorderThickness = new Thickness(1),
                            Cursor = Cursors.Hand,
                            Template = CinemaTheme.RoundedButtonTemplate(16)
                        };
                        gb.Click += delegate { state.Genre = (state.Genre == lg && lg != "all") ? "all" : lg; rebuild(); };
                        leftBar.Children.Add(gb);
                    }
                }

                // Sort buttons + Series Collection toggle
                sortBar.Children.Clear();
                if (onOpenCollection != null && state.Filter != "tv" && string.IsNullOrWhiteSpace(searchQuery))
                {
                    var colToggle = new Button
                    {
                        Content = new TextBlock
                        {
                            Text = state.GroupCollections ? "合集视图：开" : "合集视图：关",
                            FontSize = 12.5,
                            FontWeight = state.GroupCollections ? FontWeights.Bold : FontWeights.Normal,
                            Foreground = state.GroupCollections ? CinemaTheme.Accent2Brush : CinemaTheme.MutedBrush
                        },
                        Background = state.GroupCollections ? CinemaTheme.AccentSoftBrush : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
                        BorderBrush = state.GroupCollections ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(12, 5, 12, 5),
                        Margin = new Thickness(0, 0, 10, 0),
                        Cursor = Cursors.Hand,
                        Template = CinemaTheme.RoundedButtonTemplate(14)
                    };
                    colToggle.Click += delegate { state.GroupCollections = !state.GroupCollections; rebuild(); };
                    sortBar.Children.Add(colToggle);
                }
                string[][] sorts = { new[] { "recent", "最近入库" }, new[] { "rating", "高分" }, new[] { "year", "年份" }, new[] { "title", "片名" } };
                foreach (var sp in sorts)
                {
                    string sid = sp[0], slabel = sp[1];
                    bool act = state.Sort == sid;
                    var sb = new Button
                    {
                        Content = new TextBlock { Text = slabel, FontSize = 12.5, FontWeight = act ? FontWeights.Bold : FontWeights.Normal, Foreground = act ? CinemaTheme.Accent2Brush : CinemaTheme.Muted2Brush },
                        Background = act ? CinemaTheme.AccentSoftBrush : Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(10, 5, 10, 5),
                        Margin = new Thickness(4, 0, 0, 0),
                        Cursor = Cursors.Hand,
                        Template = CinemaTheme.RoundedButtonTemplate(8)
                    };
                    sb.Click += delegate { state.Sort = sid; rebuild(); };
                    sortBar.Children.Add(sb);
                }

                // Filter & sort items
                IEnumerable<MediaItem> seq = libSnap;
                if (state.Filter != "all") seq = seq.Where(delegate(MediaItem x) { return x.Kind == state.Filter; });
                if (state.Genre != "all") seq = seq.Where(delegate(MediaItem x) { return x.Meta != null && x.Meta.Genres.Contains(state.Genre); });
                if (!string.IsNullOrWhiteSpace(searchQuery))
                {
                    string q = searchQuery.Trim().ToLowerInvariant();
                    seq = seq.Where(delegate(MediaItem x)
                    {
                        string hay = (x.Title + " " + x.DisplayTitle + " " +
                            (x.Meta != null ? (x.Meta.OriginalTitle + " " + string.Join(" ", x.Meta.Directors.ToArray()) + " " + string.Join(" ", x.Meta.Actors.ToArray()) + " " + string.Join(" ", x.Meta.Genres.ToArray())) : "")).ToLowerInvariant();
                        return hay.Contains(q);
                    });
                }

                List<MediaItem> filtered;
                if (state.Sort == "rating") filtered = seq.OrderByDescending(delegate(MediaItem x) { return x.RatingValue; }).ToList();
                else if (state.Sort == "year") filtered = seq.OrderByDescending(delegate(MediaItem x) { return x.Year ?? 0; }).ToList();
                else if (state.Sort == "title") filtered = seq.OrderBy(delegate(MediaItem x) { return x.DisplayTitle; }, StringComparer.CurrentCultureIgnoreCase).ToList();
                else filtered = seq.OrderByDescending(delegate(MediaItem x) { return x.AddedAt; }).ToList();

                if (string.IsNullOrEmpty(searchQuery))
                    hTitle.Text = state.Filter == "tv" ? "剧集" : (state.Filter == "movie" ? "电影" : "全部片库");

                // Hide items already assigned to a custom folder from the top-level grid
                var foldered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (cfSnap.Count > 0)
                {
                    foreach (var cf in cfSnap)
                    {
                        if (cf == null || cf.ItemIds == null) continue;
                        foreach (var id in cf.ItemIds) { if (!string.IsNullOrEmpty(id)) foldered.Add(id); }
                    }
                    if (string.IsNullOrWhiteSpace(searchQuery) && foldered.Count > 0)
                        filtered = filtered.FindAll(delegate(MediaItem x) { return x != null && !foldered.Contains(x.Id ?? ""); });
                }

                var unfolderedPool = libSnap.FindAll(delegate(MediaItem x) { return x != null && !foldered.Contains(x.Id ?? ""); });
                var availableCollections = MediaParser.BuildLibraryDisplayEntries(unfolderedPool, true, state.Sort)
                    .Where(delegate(LibraryDisplayEntry e) { return e.IsCollection && e.Collection != null; })
                    .Select(delegate(LibraryDisplayEntry e) { return e.Collection; }).ToList();

                var displayEntries = MediaParser.BuildLibraryDisplayEntries(filtered, state.GroupCollections && state.Filter != "tv" && string.IsNullOrWhiteSpace(searchQuery), state.Sort);
                int colCount = displayEntries.Count(delegate(LibraryDisplayEntry e) { return e.IsCollection; });
                int folderCount = string.IsNullOrWhiteSpace(searchQuery) ? cfSnap.Count : 0;
                if (colCount > 0)
                    hSub.Text = "共 " + filtered.Count + " 部作品 · 已归集 " + colCount + " 个系列合集";
                else if (folderCount > 0 && filtered.Count == 0)
                    hSub.Text = "共 " + folderCount + " 个自定义文件夹 · 片库共 " + libSnap.Count + " 部";
                else
                    hSub.Text = "共 " + filtered.Count + " 部作品";

                gridPanel.Children.Clear();
                emptyAfterFoldersNote.Visibility = Visibility.Collapsed;
                int folderCardCount = 0;
                if (string.IsNullOrWhiteSpace(searchQuery) && state.Genre == "all" && state.Filter == "all" && store.Config != null && store.Config.CustomFolders != null)
                {
                    foreach (var cf in store.Config.CustomFolders)
                    {
                        if (cf == null) continue;
                        gridPanel.Children.Add(CreateCustomFolderCard(cf, store, meta, cinemaDesignMode,
                            onOpenCustomFolder, onRenameCustomFolder, onDeleteCustomFolder, onMoveItemToFolder));
                        folderCardCount++;
                    }
                }
                else if (string.IsNullOrWhiteSpace(searchQuery) && store.Config != null && store.Config.CustomFolders != null && store.Config.CustomFolders.Count > 0 && state.Genre == "all")
                {
                    foreach (var cf in store.Config.CustomFolders)
                    {
                        if (cf == null) continue;
                        gridPanel.Children.Add(CreateCustomFolderCard(cf, store, meta, cinemaDesignMode,
                            onOpenCustomFolder, onRenameCustomFolder, onDeleteCustomFolder, onMoveItemToFolder));
                        folderCardCount++;
                    }
                }
                if (displayEntries.Count == 0)
                {
                    if (folderCardCount > 0)
                    {
                        emptyAfterFoldersNote.Visibility = Visibility.Visible;
                        return;
                    }
                    gridPanel.Children.Add(new TextBlock
                    {
                        Text = "没有找到符合条件的影片，可切换筛选条件或在设置中同步更多文件夹。",
                        FontSize = 14,
                        Foreground = CinemaTheme.Muted2Brush,
                        Margin = new Thickness(0, 60, 0, 0)
                    });
                    return;
                }
                foreach (var ent in displayEntries)
                {
                    if (ent.IsCollection && onOpenCollection != null)
                        gridPanel.Children.Add(CreateCollectionCard(ent.Collection, store, meta, onOpenCollection, 176, cinemaDesignMode, onAdoptCollectionWithItem));
                    else if (ent.Item != null)
                        gridPanel.Children.Add(CreatePosterCard(ent.Item, store, meta, onOpen, onPlay, 176, onRematch, onDelete,
                            cinemaDesignMode, onMoveItemToFolder, onNewFolderWithItem, null, null, availableCollections, onAdoptCollectionWithItem));
                }
            };

            rebuild();
            return root;
        }

        /* =================================================================
           DetailView — Cinema Detail & Episodes
           ================================================================= */
        public static FrameworkElement CreateCustomFolderCard(
            CustomFolder folder,
            AppStore store,
            MetadataService meta,
            bool cinemaDesignMode,
            Action<CustomFolder> onOpen,
            Action<CustomFolder> onRename,
            Action<CustomFolder> onDelete,
            Action<string, string> onMoveItemToFolder)
        {
            const double width = 176;
            double height = Math.Round(width * 1.5);
            var cover = CustomFolderHelper.GetCoverItem(folder, store.Library);
            int count = 0;
            if (folder != null && folder.ItemIds != null && store != null && store.Library != null)
            {
                var liveIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var it in store.Library)
                {
                    if (it != null && !string.IsNullOrEmpty(it.Id)) liveIds.Add(it.Id);
                }
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in folder.ItemIds)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!liveIds.Contains(id)) continue;
                    if (seen.Add(id)) count++;
                }
            }

            var root = new StackPanel
            {
                Width = width,
                Margin = new Thickness(0, 0, 18, 22),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent
            };

            var artBorder = new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(13),
                Background = cover != null ? ImageCache.FallbackPosterBrush(cover.DisplayTitle) : CinemaTheme.Surface2Brush,
                BorderBrush = cinemaDesignMode ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(cinemaDesignMode ? 1.5 : 1),
                ClipToBounds = true
            };
            var artGrid = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, width, height), 12, 12) };
            if (cover != null)
            {
                var img = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                ImageCache.LoadCoverInto(img, cover, store, meta, 340);
                artGrid.Children.Add(img);
            }
            else
            {
                var ph = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                ph.Children.Add(CinemaTheme.MakeIcon("folder", 40, CinemaTheme.AccentBrush));
                ph.Children.Add(new TextBlock { Text = "空文件夹", FontSize = 12, Foreground = CinemaTheme.Muted2Brush, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
                artGrid.Children.Add(ph);
            }

            artGrid.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 74,
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(Color.FromArgb(0, 9, 10, 15), Color.FromArgb(215, 9, 10, 15), 90)
            });

            var badge = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(8, 0, 0, 8),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(215, 36, 28, 12)),
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 7, 2),
                Child = new TextBlock { Text = "自定义 · " + count + " 部", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.Accent2Brush }
            };
            artGrid.Children.Add(badge);

            if (cinemaDesignMode)
            {
                var acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0) };
                var rnBtn = new Button
                {
                    Content = new TextBlock { Text = "改名", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush },
                    Padding = new Thickness(7, 3, 7, 3),
                    Background = new SolidColorBrush(Color.FromArgb(215, 16, 19, 30)),
                    BorderBrush = CinemaTheme.LineStrongBrush,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Template = CinemaTheme.RoundedButtonTemplate(6)
                };
                rnBtn.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (onRename != null) onRename(folder); };
                acts.Children.Add(rnBtn);
                var dlBtn = new Button
                {
                    Content = new TextBlock { Text = "删除", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.DangerBrush },
                    Margin = new Thickness(5, 0, 0, 0),
                    Padding = new Thickness(7, 3, 7, 3),
                    Background = new SolidColorBrush(Color.FromArgb(215, 16, 19, 30)),
                    BorderBrush = CinemaTheme.DangerBrush,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Template = CinemaTheme.RoundedButtonTemplate(6)
                };
                dlBtn.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (onDelete != null) onDelete(folder); };
                acts.Children.Add(dlBtn);
                artGrid.Children.Add(acts);
            }

            artBorder.Child = artGrid;
            root.Children.Add(artBorder);
            root.Children.Add(new TextBlock
            {
                Text = folder != null ? folder.Name : "",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = CinemaTheme.TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 9, 2, 0),
                ToolTip = folder != null ? folder.Name : ""
            });
            root.Children.Add(new TextBlock
            {
                Text = "自定义片单 · 点击查看",
                FontSize = 11.5,
                Foreground = CinemaTheme.Muted2Brush,
                Margin = new Thickness(2, 3, 2, 0)
            });

            root.MouseLeftButtonUp += delegate { if (onOpen != null) onOpen(folder); };

            if (cinemaDesignMode && onMoveItemToFolder != null)
            {
                root.AllowDrop = true;
                artBorder.AllowDrop = true;
                root.DragEnter += delegate(object s, DragEventArgs e)
                {
                    if (e.Data != null && e.Data.GetDataPresent("QuarkBoxMediaId"))
                    {
                        e.Effects = DragDropEffects.Move;
                        artBorder.BorderBrush = CinemaTheme.AccentBrush;
                        artBorder.BorderThickness = new Thickness(2.5);
                    }
                    else e.Effects = DragDropEffects.None;
                    e.Handled = true;
                };
                root.DragOver += delegate(object s, DragEventArgs e)
                {
                    if (e.Data != null && e.Data.GetDataPresent("QuarkBoxMediaId"))
                    {
                        e.Effects = DragDropEffects.Move;
                        artBorder.BorderBrush = CinemaTheme.AccentBrush;
                    }
                    else e.Effects = DragDropEffects.None;
                    e.Handled = true;
                };
                root.DragLeave += delegate
                {
                    artBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
                    artBorder.BorderThickness = new Thickness(1.5);
                };
                root.Drop += delegate(object s, DragEventArgs e)
                {
                    artBorder.BorderBrush = CinemaTheme.AccentBorderBrush;
                    artBorder.BorderThickness = new Thickness(1.5);
                    if (e.Data != null && e.Data.GetDataPresent("QuarkBoxMediaId"))
                    {
                        string itemId = Convert.ToString(e.Data.GetData("QuarkBoxMediaId"));
                        if (!string.IsNullOrEmpty(itemId) && folder != null)
                        {
                            onMoveItemToFolder(itemId, folder.Id);
                            e.Effects = DragDropEffects.Move;
                        }
                    }
                    e.Handled = true;
                };
            }

            return root;
        }

        public static FrameworkElement BuildCustomFolderView(
            CustomFolder folder,
            AppStore store,
            MetadataService meta,
            bool cinemaDesignMode,
            Action onBack,
            Action onToggleDesignMode,
            Action<CustomFolder> onRename,
            Action<CustomFolder> onDelete,
            Action<string, string> onRemoveItemFromFolder,
            Action<MediaItem> onOpen,
            Action<MediaItem, string> onPlay,
            Action<MediaItem> onRematch = null,
            Action<MediaItem> onDeleteItem = null,
            Action<string, string> onMoveItemToFolder = null,
            Action<string> onNewFolderWithItem = null,
            List<MovieCollection> availableCollections = null,
            Action<string, MovieCollection> onAdoptCollectionWithItem = null)
        {
            var root = new StackPanel { MaxWidth = 1420, Margin = new Thickness(44, 96, 44, 60) };
            if (folder == null) return root;

            List<MediaItem> libSnap;
            lock (store.LibraryLock)
            {
                libSnap = new List<MediaItem>(store.Library);
            }

            var ordered = new List<MediaItem>();
            if (folder.ItemIds != null)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in folder.ItemIds)
                {
                    if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                    MediaItem found = null;
                    foreach (var it in libSnap)
                    {
                        if (it != null && string.Equals(it.Id, id, StringComparison.OrdinalIgnoreCase)) { found = it; break; }
                    }
                    if (found != null) ordered.Add(found);
                }
            }

            var cover = CustomFolderHelper.GetCoverItem(folder, libSnap);
            var header = new Grid { Margin = new Thickness(0, 0, 0, 20) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var hero = new Border
            {
                Width = 92,
                Height = 128,
                CornerRadius = new CornerRadius(12),
                Background = cover != null ? ImageCache.FallbackPosterBrush(cover.DisplayTitle) : CinemaTheme.Surface2Brush,
                BorderBrush = CinemaTheme.AccentBorderBrush,
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 16, 0)
            };
            if (cover != null)
            {
                var hi = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(hi, BitmapScalingMode.HighQuality);
                ImageCache.LoadCoverInto(hi, cover, store, meta, 240);
                hero.Child = hi;
            }
            else
            {
                hero.Child = new Border { Child = CinemaTheme.MakeIcon("folder", 30, CinemaTheme.AccentBrush), Padding = new Thickness(28) };
            }
            Grid.SetColumn(hero, 0);
            header.Children.Add(hero);

            int count = ordered.Count;
            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock { Text = folder.Name, FontSize = 28, FontWeight = FontWeights.ExtraBold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            titleStack.Children.Add(new TextBlock { Text = "自定义片单 · 共 " + count + " 部影片" + (cinemaDesignMode ? " · 拖到顶部停靠栏可移出，或右键迁移到其他文件夹" : ""), FontSize = 13.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(titleStack, 1);
            header.Children.Add(titleStack);

            var headBtns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var backBtn = CinemaTheme.CreateGlassButton("返回", "back", 36, 13);
            backBtn.Margin = new Thickness(0, 0, 8, 6);
            backBtn.Click += delegate { if (onBack != null) onBack(); };
            headBtns.Children.Add(backBtn);
            if (onRename != null)
            {
                var rn = CinemaTheme.CreateGlassButton("重命名", null, 36, 13);
                rn.Margin = new Thickness(0, 0, 8, 6);
                rn.Click += delegate { onRename(folder); };
                headBtns.Children.Add(rn);
            }
            if (onDelete != null)
            {
                var dl = CinemaTheme.CreateGlassButton("删除文件夹", "trash", 36, 13, true);
                dl.Margin = new Thickness(0, 0, 0, 6);
                dl.Click += delegate { onDelete(folder); };
                headBtns.Children.Add(dl);
            }
            Grid.SetColumn(headBtns, 2);
            header.Children.Add(headBtns);
            root.Children.Add(header);

            var grid = new WrapPanel();
            root.Children.Add(grid);

            if (ordered.Count == 0)
            {
                var emptyBox = new StackPanel { Margin = new Thickness(0, 36, 0, 0) };
                emptyBox.Children.Add(new TextBlock
                {
                    Text = cinemaDesignMode
                        ? "这个文件夹还没有影片：返回片库将海报拖入顶部停靠栏或文件夹卡片即可加入。"
                        : "这个自定义文件夹里还没有影片，点击右上角「自设计私人影院」即可从片库拖入影片。",
                    FontSize = 14,
                    Foreground = CinemaTheme.Muted2Brush,
                    TextWrapping = TextWrapping.Wrap
                });
                var goBackBtn = CinemaTheme.CreateGlassButton("返回片库挑选影片", "back", 36, 13);
                goBackBtn.HorizontalAlignment = HorizontalAlignment.Left;
                goBackBtn.Margin = new Thickness(0, 14, 0, 0);
                goBackBtn.Click += delegate { if (onBack != null) onBack(); };
                emptyBox.Children.Add(goBackBtn);
                root.Children.Add(emptyBox);
                return root;
            }

            Action<string> removeCur = delegate(string mid)
            {
                if (onRemoveItemFromFolder != null) onRemoveItemFromFolder(mid, folder.Id);
            };
            foreach (var it in ordered)
            {
                var card = CreatePosterCard(
                    it, store, meta, onOpen, onPlay, 176,
                    onRematch, onDeleteItem, cinemaDesignMode,
                    onMoveItemToFolder, onNewFolderWithItem,
                    removeCur, folder.Id,
                    availableCollections, onAdoptCollectionWithItem);
                if (cinemaDesignMode)
                {
                    var itemId = it.Id;
                    var wrap = new StackPanel { Width = 176, Margin = new Thickness(0, 0, 18, 22) };
                    card.Margin = new Thickness(0);
                    wrap.Children.Add(card);
                    var rmBtn = CinemaTheme.CreateGlassButton("移出此文件夹", "close", 30, 11.5, true);
                    rmBtn.Margin = new Thickness(0, 6, 0, 0);
                    rmBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                    rmBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        if (onRemoveItemFromFolder != null) onRemoveItemFromFolder(itemId, folder.Id);
                    };
                    wrap.Children.Add(rmBtn);
                    grid.Children.Add(wrap);
                }
                else
                {
                    grid.Children.Add(card);
                }
            }
            return root;
        }

        public static FrameworkElement BuildDetailView(
            MediaItem item,
            AppStore store,
            MetadataService meta,
            Action onBack,
            Action<MediaItem, string> onPlay,
            Action<MediaItem> onRematch,
            Action<MediaItem> onRefreshMeta,
            Action<MediaItem, string> onPlayExternal = null,
            Action<MediaItem> onDelete = null,
            Action<MediaItem, MediaFile> onInspectFile = null)
        {
            if (item == null) return new Grid();
            var resume = GetResume(item, store);

            var root = new Grid();

            // Blurred backdrop
            var bgImg = new Image
            {
                Height = 520,
                VerticalAlignment = VerticalAlignment.Top,
                Stretch = Stretch.UniformToFill,
                Opacity = 0.42,
                Effect = new BlurEffect { Radius = 42, KernelType = KernelType.Gaussian }
            };
            ImageCache.LoadCoverInto(bgImg, item, store, meta, 320);
            root.Children.Add(bgImg);

            root.Children.Add(new Border
            {
                Height = 540,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(95, 9, 10, 15), 0),
                        new GradientStop(Color.FromArgb(205, 9, 10, 15), 0.65),
                        new GradientStop(Color.FromArgb(255, 9, 10, 15), 1)
                    }, 90)
            });

            var container = new StackPanel { MaxWidth = 1220, Margin = new Thickness(44, 92, 44, 64) };

            var backBtn = CinemaTheme.CreateGlassButton("返回", "back", 34, 13);
            backBtn.HorizontalAlignment = HorizontalAlignment.Left;
            backBtn.Margin = new Thickness(0, 0, 0, 24);
            backBtn.Click += delegate { if (onBack != null) onBack(); };
            container.Children.Add(backBtn);

            var heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(252) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var posterBorder = new Border
            {
                Width = 252,
                Height = 378,
                CornerRadius = new CornerRadius(16),
                Background = ImageCache.FallbackPosterBrush(item.DisplayTitle),
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top,
                ClipToBounds = true
            };
            var pImg = new Image { Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 252, 378), 15, 15) };
            RenderOptions.SetBitmapScalingMode(pImg, BitmapScalingMode.HighQuality);
            ImageCache.LoadCoverInto(pImg, item, store, meta, 480);
            posterBorder.Child = pImg;
            Grid.SetColumn(posterBorder, 0);
            heroGrid.Children.Add(posterBorder);

            var info = new StackPanel();
            var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            pills.Children.Add(MakePill(item.Kind == "tv" ? "剧集" : "电影", CinemaTheme.AccentSoftBrush, CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));
            string cloudBadge = item.ProviderBadgeLabel;
            if (!string.IsNullOrEmpty(cloudBadge))
                pills.Children.Add(MakePill(cloudBadge + " 网盘", new SolidColorBrush(Color.FromArgb(42, 99, 130, 246)), new SolidColorBrush(Color.FromArgb(110, 99, 130, 246)), new SolidColorBrush(Color.FromRgb(147, 197, 253))));
            if (!string.IsNullOrEmpty(item.ResolutionBadge))
                pills.Children.Add(MakePill(item.ResolutionBadge, CinemaTheme.GlassLightBrush, CinemaTheme.LineStrongBrush, CinemaTheme.TextBrush));
            if (item.Subtitles != null && item.Subtitles.Count > 0)
                pills.Children.Add(MakePill("含外挂字幕 (" + item.Subtitles.Count + ")", CinemaTheme.GreenSoftBrush, Brushes.Transparent, CinemaTheme.GreenBrush));
            if (item.ManualLocked)
                pills.Children.Add(MakePill("已手动锁定", CinemaTheme.AccentSoftBrush, CinemaTheme.AccentBorderBrush, CinemaTheme.Accent2Brush));
            info.Children.Add(pills);

            info.Children.Add(new TextBlock
            {
                Text = item.DisplayTitle,
                FontSize = 36,
                FontWeight = FontWeights.ExtraBold,
                Foreground = CinemaTheme.TextBrush,
                TextWrapping = TextWrapping.Wrap
            });

            if (item.Meta != null && !string.IsNullOrEmpty(item.Meta.OriginalTitle) && item.Meta.OriginalTitle != item.DisplayTitle)
            {
                info.Children.Add(new TextBlock
                {
                    Text = item.Meta.OriginalTitle,
                    FontSize = 14,
                    Foreground = CinemaTheme.Muted2Brush,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }

            var metaLine = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            if (item.RatingValue > 0)
            {
                metaLine.Children.Add(new TextBlock
                {
                    Text = "★ " + item.RatingValue.ToString("0.0") + (item.Meta != null && item.Meta.RatingCount > 0 ? ("  (" + (item.Meta.RatingCount / 10000.0).ToString("0.0") + "万人评)") : ""),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = CinemaTheme.Accent2Brush,
                    Margin = new Thickness(0, 0, 16, 4)
                });
            }
            if (item.Year.HasValue) metaLine.Children.Add(new TextBlock { Text = item.Year.Value.ToString(), FontSize = 14, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 0, 14, 4) });
            if (item.Meta != null && item.Meta.Durations.Count > 0) metaLine.Children.Add(new TextBlock { Text = item.Meta.Durations[0], FontSize = 14, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 0, 14, 4) });
            if (item.Meta != null && item.Meta.Countries.Count > 0) metaLine.Children.Add(new TextBlock { Text = string.Join(" / ", item.Meta.Countries.ToArray()), FontSize = 14, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 0, 14, 4) });
            info.Children.Add(metaLine);

            if (item.Meta != null && item.Meta.Genres.Count > 0)
            {
                var gWrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                foreach (var g in item.Meta.Genres) gWrap.Children.Add(MakePill(g, CinemaTheme.GlassLightBrush, CinemaTheme.LineBrush, CinemaTheme.TextBrush));
                info.Children.Add(gWrap);
            }

            if (item.Meta != null)
            {
                if (item.Meta.Directors.Count > 0)
                    info.Children.Add(MakePeopleLine("导演", string.Join(" / ", item.Meta.Directors.ToArray())));
                if (item.Meta.Actors.Count > 0)
                    info.Children.Add(MakePeopleLine("主演", string.Join(" / ", item.Meta.Actors.Take(8).ToArray())));
            }

            if (item.Meta != null && !string.IsNullOrEmpty(item.Meta.Intro))
            {
                info.Children.Add(new TextBlock
                {
                    Text = item.Meta.Intro,
                    FontSize = 14,
                    LineHeight = 24,
                    Foreground = new SolidColorBrush(Color.FromArgb(215, 245, 246, 250)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 16, 0, 0),
                    MaxWidth = 720
                });
            }

            var actions = new WrapPanel { Margin = new Thickness(0, 24, 0, 0) };
            string playLbl = resume != null
                ? ("继续观看 " + (resume.EpLabel.Length > 0 ? resume.EpLabel + " · " : "") + resume.Mins + " 分钟")
                : "立即播放";
            var playBtn = CinemaTheme.CreateIvoryButton(playLbl, "play", 46, 15);
            playBtn.Margin = new Thickness(0, 0, 12, 10);
            playBtn.Click += delegate { if (onPlay != null) onPlay(item, resume != null ? resume.Fid : null); };
            actions.Children.Add(playBtn);

            var rematchBtn = CinemaTheme.CreateGlassButton("编辑片名 / 手动匹配", "search", 46, 14);
            rematchBtn.Margin = new Thickness(0, 0, 10, 10);
            rematchBtn.Click += delegate { if (onRematch != null) onRematch(item); };
            actions.Children.Add(rematchBtn);

            var refreshBtn = CinemaTheme.CreateGlassButton("刷新信息", "refresh", 46, 14);
            refreshBtn.Margin = new Thickness(0, 0, 10, 10);
            refreshBtn.Click += delegate { if (onRefreshMeta != null) onRefreshMeta(item); };
            actions.Children.Add(refreshBtn);

            if (onPlayExternal != null)
            {
                var extBtn = CinemaTheme.CreateGlassButton("外部播放器 (PotPlayer)", "play", 46, 13.5);
                extBtn.Margin = new Thickness(0, 0, 10, 10);
                extBtn.Click += delegate { onPlayExternal(item, resume != null ? resume.Fid : null); };
                actions.Children.Add(extBtn);
            }

            if (onDelete != null)
            {
                var delBtn = CinemaTheme.CreateGlassButton("从片库移除", "close", 46, 13.5, true);
                delBtn.Margin = new Thickness(0, 0, 0, 10);
                delBtn.Click += delegate { onDelete(item); };
                actions.Children.Add(delBtn);
            }

            info.Children.Add(actions);
            Grid.SetColumn(info, 2);
            heroGrid.Children.Add(info);
            container.Children.Add(heroGrid);

            // Episodes or file variants
            if (item.Kind == "tv")
            {
                container.Children.Add(BuildEpisodeSection(item, store, onPlay, onPlayExternal, onInspectFile));
            }
            else if (item.Files.Count >= 1)
            {
                container.Children.Add(BuildVariantsSection(item, onPlay, onPlayExternal, onInspectFile));
            }

            root.Children.Add(container);
            return root;
        }

        private static FrameworkElement MakePeopleLine(string label, string text)
        {
            var g = new Grid { Margin = new Thickness(0, 8, 0, 0), MaxWidth = 720 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.Muted2Brush });
            var tb = new TextBlock { Text = text, FontSize = 13, Foreground = CinemaTheme.MutedBrush, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);
            return g;
        }

        private static FrameworkElement BuildEpisodeSection(
            MediaItem item,
            AppStore store,
            Action<MediaItem, string> onPlay,
            Action<MediaItem, string> onPlayExternal = null,
            Action<MediaItem, MediaFile> onInspectFile = null)
        {
            var seasons = item.Files.Select(delegate(MediaFile f) { return f.Season ?? item.Season ?? 1; }).Distinct().OrderBy(delegate(int s) { return s; }).ToList();
            int curSeason = seasons.Count > 0 ? seasons[0] : 1;
            string curProvider = "all"; // all | quark | 115

            var card = new Border
            {
                Margin = new Thickness(0, 40, 0, 0),
                Padding = new Thickness(24),
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(Color.FromArgb(185, 19, 22, 34)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var headTitle = new TextBlock { Text = "选集播放", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            Grid.SetColumn(headTitle, 0);
            head.Children.Add(headTitle);
            var seasonPanel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(seasonPanel, 1);
            head.Children.Add(seasonPanel);
            stack.Children.Add(head);

            var provPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            if (item.HasMultipleProviders) stack.Children.Add(provPanel);

            var grid = new WrapPanel();
            stack.Children.Add(grid);

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Action renderSeason = null;
            renderSeason = delegate
            {
                var displayPool = item.GetDisplayFiles(curProvider);
                if (item.HasMultipleProviders)
                {
                    provPanel.Children.Clear();
                    provPanel.Children.Add(new TextBlock
                    {
                        Text = "片源切换：",
                        FontSize = 12.5,
                        Foreground = CinemaTheme.MutedBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 8, 0)
                    });
                    var tabList = new List<Tuple<string, string>>();
                    tabList.Add(Tuple.Create("all", "自动最优 (" + item.EpisodeTotal + "集)"));
                    if (item.HasQuark) tabList.Add(Tuple.Create("quark", "夸克网盘"));
                    if (item.Has115) tabList.Add(Tuple.Create("115", "115 网盘"));
                    if (item.HasBaidu) tabList.Add(Tuple.Create("baidu", "百度网盘"));
                    if (tabList.Count == 1)
                    {
                        tabList.Add(Tuple.Create("quark", "夸克网盘"));
                        tabList.Add(Tuple.Create("115", "115 网盘"));
                        tabList.Add(Tuple.Create("baidu", "百度网盘"));
                    }
                    var tabs = tabList.ToArray();
                    foreach (var t in tabs)
                    {
                        var lt = t;
                        bool act = curProvider == lt.Item1;
                        var pb = act
                            ? CinemaTheme.CreateIvoryButton(lt.Item2, null, 28, 12)
                            : CinemaTheme.CreateGlassButton(lt.Item2, null, 28, 12);
                        pb.Margin = new Thickness(0, 0, 8, 6);
                        pb.Click += delegate { curProvider = lt.Item1; renderSeason(); };
                        provPanel.Children.Add(pb);
                    }
                }

                seasonPanel.Children.Clear();
                if (seasons.Count > 1)
                {
                    foreach (var s in seasons)
                    {
                        int ls = s;
                        bool act = ls == curSeason;
                        var sb = act
                            ? CinemaTheme.CreateIvoryButton("第 " + ls + " 季", null, 32, 13)
                            : CinemaTheme.CreateGlassButton("第 " + ls + " 季", null, 32, 13);
                        sb.Margin = new Thickness(8, 0, 0, 6);
                        sb.Click += delegate { curSeason = ls; renderSeason(); };
                        seasonPanel.Children.Add(sb);
                    }
                }
                else
                {
                    seasonPanel.Children.Add(new TextBlock
                    {
                        Text = "第 " + curSeason + " 季 · 共 " + displayPool.Count + " 集",
                        FontSize = 13,
                        Foreground = CinemaTheme.Muted2Brush,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }

                grid.Children.Clear();
                var eps = displayPool.Where(delegate(MediaFile f) { return (f.Season ?? item.Season ?? 1) == curSeason; })
                    .OrderBy(delegate(MediaFile f) { return f.Episode ?? 0; }).ToList();

                foreach (var ep in eps)
                {
                    var lep = ep;
                    var pf = store.GetFileProgress(item.Id, lep.Fid);
                    bool watched = pf != null && pf.Time > 20;
                    bool watching = watched && (pf.Duration <= 0 || pf.Time < pf.Duration - 20);
                    bool finished = watched && !watching;
                    double pct = (watching && pf.Duration > 0) ? Math.Max(5, Math.Min(100, (pf.Time / pf.Duration) * 100.0)) : 0;

                    var cell = new Grid { Width = 128, Height = 70 };
                    var inner = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
                    var top = new Grid();
                    top.Children.Add(new TextBlock
                    {
                        Text = lep.Episode.HasValue ? lep.Episode.Value.ToString("00") : "—",
                        FontSize = 18,
                        FontWeight = FontWeights.ExtraBold,
                        Foreground = CinemaTheme.TextBrush
                    });
                    if (watching)
                    {
                        top.Children.Add(new TextBlock
                        {
                            Text = "观看中",
                            FontSize = 10.5,
                            FontWeight = FontWeights.Bold,
                            Foreground = CinemaTheme.Accent2Brush,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                    }
                    else if (finished)
                    {
                        var ck = CinemaTheme.MakeIcon("check", 13, CinemaTheme.GreenBrush);
                        ck.HorizontalAlignment = HorizontalAlignment.Right;
                        ck.VerticalAlignment = VerticalAlignment.Center;
                        top.Children.Add(ck);
                    }
                    else if (item.HasMultipleProviders)
                    {
                        bool is115Ep = string.Equals(lep.Provider, "115", StringComparison.OrdinalIgnoreCase);
                        bool isBaiduEp = string.Equals(lep.Provider, "baidu", StringComparison.OrdinalIgnoreCase);
                        top.Children.Add(new TextBlock
                        {
                            Text = is115Ep ? "115" : (isBaiduEp ? "百度" : "夸克"),
                            FontSize = 10,
                            FontWeight = FontWeights.Bold,
                            Foreground = is115Ep ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : (isBaiduEp ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : CinemaTheme.Accent2Brush),
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                    }
                    inner.Children.Add(top);

                    var bot = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    bot.Children.Add(new TextBlock
                    {
                        Text = (lep.Quality != null && !string.IsNullOrEmpty(lep.Quality.Resolution)) ? lep.Quality.Resolution : lep.Ext.ToUpperInvariant(),
                        FontSize = 11,
                        Foreground = CinemaTheme.MutedBrush
                    });
                    bot.Children.Add(new TextBlock
                    {
                        Text = JsonHelper.FormatBytes(lep.Size),
                        FontSize = 11,
                        Foreground = CinemaTheme.Muted2Brush,
                        HorizontalAlignment = HorizontalAlignment.Right
                    });
                    inner.Children.Add(bot);
                    cell.Children.Add(inner);

                    if (pct > 0)
                    {
                        var bar = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Height = 3, Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) };
                        bar.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = 128 * (pct / 100.0), Background = CinemaTheme.AccentBrush });
                        cell.Children.Add(bar);
                    }

                    var epTx = new TranslateTransform(0, 0);
                    var btn = new Button
                    {
                        Content = cell,
                        Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 10, 10),
                        Background = watching ? CinemaTheme.AccentSoftBrush : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
                        BorderBrush = watching ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush,
                        BorderThickness = new Thickness(1),
                        Opacity = finished ? 0.72 : 1.0,
                        ToolTip = (string.Equals(lep.Provider, "115", StringComparison.OrdinalIgnoreCase) ? "[115] " : (string.Equals(lep.Provider, "baidu", StringComparison.OrdinalIgnoreCase) ? "[百度] " : "[夸克] ")) + lep.Name,
                        Cursor = Cursors.Hand,
                        RenderTransform = epTx,
                        Template = CinemaTheme.RoundedButtonTemplate(12)
                    };
                    btn.MouseEnter += delegate
                    {
                        btn.BorderBrush = CinemaTheme.AccentBorderBrush;
                        btn.Background = CinemaTheme.Surface2Brush;
                        epTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                    };
                    btn.MouseLeave += delegate
                    {
                        btn.BorderBrush = watching ? CinemaTheme.AccentBorderBrush : CinemaTheme.LineBrush;
                        btn.Background = watching ? CinemaTheme.AccentSoftBrush : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255));
                        epTx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                    };
                    btn.Click += delegate { if (onPlay != null) onPlay(item, lep.Fid); };
                    var epCtx = new ContextMenu();
                    var mEpInfo = new MenuItem { Header = "查看完整文件名与路径" };
                    mEpInfo.Click += delegate { if (onInspectFile != null) onInspectFile(item, lep); };
                    epCtx.Items.Add(mEpInfo);
                    var mEpCopy = new MenuItem { Header = "复制文件名" };
                    mEpCopy.Click += delegate { try { Clipboard.SetText(lep.Name ?? ""); } catch { } };
                    epCtx.Items.Add(mEpCopy);
                    if (onPlayExternal != null)
                    {
                        var mEpExt = new MenuItem { Header = "外部播放器播放" };
                        mEpExt.Click += delegate { onPlayExternal(item, lep.Fid); };
                        epCtx.Items.Add(mEpExt);
                    }
                    btn.ContextMenu = epCtx;
                    grid.Children.Add(btn);
                }
            };

            renderSeason();
            card.Child = stack;
            return card;
        }

        private static FrameworkElement BuildVariantsSection(
            MediaItem item,
            Action<MediaItem, string> onPlay,
            Action<MediaItem, string> onPlayExternal = null,
            Action<MediaItem, MediaFile> onInspectFile = null)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 40, 0, 0),
                Padding = new Thickness(24),
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(Color.FromArgb(185, 19, 22, 34)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = item.HasMultipleProviders ? ("多网盘片源版本 (" + item.Files.Count + ")") : ("片源版本 (" + item.Files.Count + ")"),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            foreach (var f in item.Files)
            {
                var lf = f;
                bool is115File = string.Equals(lf.Provider, "115", StringComparison.OrdinalIgnoreCase);
                bool isBaiduFile = string.Equals(lf.Provider, "baidu", StringComparison.OrdinalIgnoreCase);
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var ic = new Border
                {
                    Width = 38,
                    Height = 38,
                    CornerRadius = new CornerRadius(10),
                    Background = is115File ? new SolidColorBrush(Color.FromArgb(42, 99, 130, 246)) : (isBaiduFile ? new SolidColorBrush(Color.FromArgb(42, 52, 168, 255)) : CinemaTheme.AccentSoftBrush),
                    Margin = new Thickness(0, 0, 14, 0),
                    Child = CinemaTheme.MakeIcon("film", 18, is115File ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : (isBaiduFile ? new SolidColorBrush(Color.FromRgb(125, 211, 252)) : CinemaTheme.AccentBrush))
                };
                Grid.SetColumn(ic, 0);
                row.Children.Add(ic);

                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameRow = new Grid { VerticalAlignment = VerticalAlignment.Center };
                nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var provBadge = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Background = is115File ? new SolidColorBrush(Color.FromArgb(45, 99, 130, 246)) : (isBaiduFile ? new SolidColorBrush(Color.FromArgb(45, 52, 168, 255)) : CinemaTheme.AccentSoftBrush),
                    BorderBrush = is115File ? new SolidColorBrush(Color.FromArgb(115, 99, 130, 246)) : (isBaiduFile ? new SolidColorBrush(Color.FromArgb(115, 52, 168, 255)) : CinemaTheme.AccentBorderBrush),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = is115File ? "115" : (isBaiduFile ? "百度" : "夸克"),
                        FontSize = 10.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = is115File ? new SolidColorBrush(Color.FromRgb(147, 197, 253)) : (isBaiduFile ? new SolidColorBrush(Color.FromRgb(125, 211, 253)) : CinemaTheme.Accent2Brush)
                    }
                };
                Grid.SetColumn(provBadge, 0);
                nameRow.Children.Add(provBadge);
                var nameTb = new TextBlock { Text = lf.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = lf.Name, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(nameTb, 1);
                nameRow.Children.Add(nameTb);
                tx.Children.Add(nameRow);

                string meta = string.Join(" · ", new[]
                {
                    lf.Quality != null ? lf.Quality.Resolution : "",
                    lf.Quality != null ? lf.Quality.Source : "",
                    lf.Ext.ToUpperInvariant(),
                    JsonHelper.FormatBytes(lf.Size)
                }.Where(delegate(string x) { return !string.IsNullOrEmpty(x); }).ToArray());
                tx.Children.Add(new TextBlock { Text = meta, FontSize = 12, Foreground = CinemaTheme.Muted2Brush, Margin = new Thickness(0, 3, 0, 0) });
                Grid.SetColumn(tx, 1);
                row.Children.Add(tx);

                var rowRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (onInspectFile != null)
                {
                    var infoBtn = CinemaTheme.CreateIconButton("info", 30, 15, CinemaTheme.MutedBrush);
                    infoBtn.ToolTip = "查看完整文件名与云端路径";
                    infoBtn.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        onInspectFile(item, lf);
                    };
                    rowRight.Children.Add(infoBtn);
                }
                var playIc = CinemaTheme.MakeIcon("play", 16, CinemaTheme.AccentBrush);
                playIc.Margin = new Thickness(10, 0, 4, 0);
                playIc.VerticalAlignment = VerticalAlignment.Center;
                rowRight.Children.Add(playIc);
                Grid.SetColumn(rowRight, 2);
                row.Children.Add(rowRight);

                var varTx = new TranslateTransform(0, 0);
                var btn = new Button
                {
                    Content = row,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = new Thickness(0, 0, 0, 10),
                    Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                    BorderBrush = CinemaTheme.LineBrush,
                    BorderThickness = new Thickness(1),
                    ToolTip = lf.Name,
                    Cursor = Cursors.Hand,
                    RenderTransform = varTx,
                    Template = CinemaTheme.RoundedButtonTemplate(12)
                };
                btn.MouseEnter += delegate
                {
                    btn.BorderBrush = CinemaTheme.AccentBorderBrush;
                    btn.Background = CinemaTheme.Surface2Brush;
                    varTx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(4.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                };
                btn.MouseLeave += delegate
                {
                    btn.BorderBrush = CinemaTheme.LineBrush;
                    btn.Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255));
                    varTx.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                };
                btn.Click += delegate { if (onPlay != null) onPlay(item, lf.Fid); };
                var varCtx = new ContextMenu();
                var mVInfo = new MenuItem { Header = "查看完整文件名与路径" };
                mVInfo.Click += delegate { if (onInspectFile != null) onInspectFile(item, lf); };
                varCtx.Items.Add(mVInfo);
                var mVCopy = new MenuItem { Header = "复制文件名" };
                mVCopy.Click += delegate { try { Clipboard.SetText(lf.Name ?? ""); } catch { } };
                varCtx.Items.Add(mVCopy);
                if (onPlayExternal != null)
                {
                    var mVExt = new MenuItem { Header = "外部播放器播放" };
                    mVExt.Click += delegate { onPlayExternal(item, lf.Fid); };
                    varCtx.Items.Add(mVExt);
                }
                btn.ContextMenu = varCtx;
                stack.Children.Add(btn);
            }
            card.Child = stack;
            return card;
        }

        /* =================================================================
           SettingsView — Clean Commercial Control Center
           ================================================================= */
        public static FrameworkElement BuildSettingsView(
            AppStore store,
            MetadataService meta,
            bool scanning,
            Action onRefreshAccount,
            Action onLogout,
            Action onAddRoot,
            Action<string> onRemoveRoot,
            Action<bool> onToggleAutoMatch,
            Action onStartScan,
            Action onScanAll,
            Action onCancelScan,
            Action onEnrich,
            Action onClearLibrary,
            Action onCheckUpdate,
            Action onConnect115 = null,
            Action onDisconnect115 = null,
            Action onAddRoot115 = null,
            Action<bool> onTogglePreferOrig = null,
            Action onConnectQuark = null,
            UpdateInfo pendingUpdate = null,
            Action<bool, string, string, string> onSaveTmdb = null,
            Action<string, string, Action<bool, string>> onTestTmdb = null,
            Action<string> onSaveExternalPlayer = null,
            Action onPickExternalPlayer = null,
            Action onShowLanSync = null,
            Action onExportSyncJson = null,
            Action onImportSyncJson = null,
            Action<bool> onToggleAutoCloudSync = null,
            Action onCloudSyncNow = null,
            Action onConnectBaidu = null,
            Action onDisconnectBaidu = null,
            Action onAddRootBaidu = null,
            Action onClearDuplicateChoices = null)
        {
            var root = new StackPanel { MaxWidth = 980, Margin = new Thickness(44, 96, 44, 60) };
            root.Children.Add(new TextBlock { Text = "设置", FontSize = 30, FontWeight = FontWeights.ExtraBold, Foreground = CinemaTheme.TextBrush });
            root.Children.Add(new TextBlock { Text = "管理夸克 / 115 / 百度网盘账号、片库扫描范围与原画播放偏好", FontSize = 13.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 4, 0, 24) });

            var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            /* ---- Card 1: Account ---- */
            var accCard = MakeSettingsCard("user", "夸克账号", "刷新状态", onRefreshAccount);
            var accStack = (StackPanel)accCard.Child;

            var u = store.Config.User;
            var m = store.Config.Member;
            var accRow = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14)
            };
            var ag = new Grid();
            ag.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ag.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ag.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var avBorder = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = CinemaTheme.AccentBrush,
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 14, 0)
            };
            string nick = u != null && !string.IsNullOrEmpty(u.Nickname) ? u.Nickname : "夸克用户";
            var avGrid = new Grid { Clip = new EllipseGeometry(new Point(22, 22), 22, 22) };
            avGrid.Children.Add(new TextBlock { Text = nick.Substring(0, 1), FontSize = 18, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.DarkTextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            if (u != null && !string.IsNullOrEmpty(u.Avatar))
            {
                var avImg = new Image { Stretch = Stretch.UniformToFill };
                ImageCache.LoadRemoteUrlInto(avImg, u.Avatar, store, meta, 96);
                avGrid.Children.Add(avImg);
            }
            avBorder.Child = avGrid;
            Grid.SetColumn(avBorder, 0);
            ag.Children.Add(avBorder);

            bool hasQuark = !string.IsNullOrEmpty(store.Config.Cookies);
            var accInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            accInfo.Children.Add(new TextBlock { Text = hasQuark ? nick : "未连接夸克网盘", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush });
            accInfo.Children.Add(new TextBlock { Text = hasQuark ? (((m != null && !string.IsNullOrEmpty(m.MemberType)) ? m.MemberType : "夸克网盘") + " · 已连接") : "点击下方按钮登录夸克网盘", FontSize = 12, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(accInfo, 1);
            ag.Children.Add(accInfo);

            var dot = new Ellipse { Width = 9, Height = 9, Fill = hasQuark ? CinemaTheme.GreenBrush : CinemaTheme.Muted2Brush, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dot, 2);
            ag.Children.Add(dot);
            accRow.Child = ag;
            accStack.Children.Add(accRow);

            if (hasQuark && m != null && m.TotalCapacity > 0)
            {
                double pct = Math.Min(1.0, (double)m.UseCapacity / m.TotalCapacity);
                var capStack = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
                var capLbl = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                capLbl.Children.Add(new TextBlock { Text = "网盘空间", FontSize = 12, Foreground = CinemaTheme.MutedBrush });
                capLbl.Children.Add(new TextBlock { Text = JsonHelper.FormatBytes(m.UseCapacity) + " / " + JsonHelper.FormatBytes(m.TotalCapacity), FontSize = 12, Foreground = CinemaTheme.MutedBrush, HorizontalAlignment = HorizontalAlignment.Right });
                capStack.Children.Add(capLbl);
                var barBg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), ClipToBounds = true };
                var barFg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = CinemaTheme.AccentBrush, HorizontalAlignment = HorizontalAlignment.Left };
                barBg.SizeChanged += delegate { barFg.Width = barBg.ActualWidth * pct; };
                barBg.Child = barFg;
                capStack.Children.Add(barBg);
                accStack.Children.Add(capStack);
            }

            if (hasQuark)
            {
                var logoutBtn = CinemaTheme.CreateGlassButton("退出夸克", "logout", 36, 13, true);
                logoutBtn.HorizontalAlignment = HorizontalAlignment.Left;
                logoutBtn.Margin = new Thickness(0, 18, 0, 0);
                logoutBtn.Click += delegate { if (onLogout != null) onLogout(); };
                accStack.Children.Add(logoutBtn);
            }
            else if (onConnectQuark != null)
            {
                var connQBtn = CinemaTheme.CreateIvoryButton("连接夸克网盘", "cloud", 36, 13);
                connQBtn.HorizontalAlignment = HorizontalAlignment.Left;
                connQBtn.Margin = new Thickness(0, 18, 0, 0);
                connQBtn.Click += delegate { onConnectQuark(); };
                accStack.Children.Add(connQBtn);
            }

            Grid.SetColumn(accCard, 0);
            topGrid.Children.Add(accCard);

            /* ---- Card 2: Stats ---- */
            int movies = 0, tvs = 0, files = 0, unmatched = 0;
            long totalBytes = 0;
            foreach (var it in store.Library)
            {
                if (it.Kind == "tv") tvs++; else movies++;
                files += it.Files.Count;
                foreach (var f in it.Files) totalBytes += f.Size;
                if (it.Meta == null) unmatched++;
            }

            var statCard = MakeSettingsCard("film", "片库概览", null, null);
            var statStack = (StackPanel)statCard.Child;

            var sGrid = new Grid();
            for (int i = 0; i < 4; i++) sGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            AddStatTile(sGrid, 0, movies.ToString(), "电影");
            AddStatTile(sGrid, 1, tvs.ToString(), "剧集");
            AddStatTile(sGrid, 2, files.ToString(), "视频文件");
            AddStatTile(sGrid, 3, JsonHelper.FormatBytes(totalBytes).Length > 0 ? JsonHelper.FormatBytes(totalBytes) : "0", "片源体积");
            statStack.Children.Add(sGrid);

            var note = new Border
            {
                Margin = new Thickness(0, 16, 0, 0),
                Padding = new Thickness(12, 9, 12, 9),
                CornerRadius = new CornerRadius(11),
                Background = unmatched == 0 ? CinemaTheme.GreenSoftBrush : new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                BorderBrush = unmatched == 0 ? Brushes.Transparent : CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1)
            };
            var ng = new Grid();
            ng.Children.Add(new TextBlock
            {
                Text = unmatched > 0 ? ("有 " + unmatched + " 部影片暂未匹配海报") : "✓ 全部影片均已匹配海报与评分",
                FontSize = 12.5,
                Foreground = unmatched == 0 ? CinemaTheme.GreenBrush : CinemaTheme.MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (unmatched > 0)
            {
                var enrBtn = new Button
                {
                    Content = new TextBlock { Text = "一键补全", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.AccentBrush },
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Template = CinemaTheme.RoundedButtonTemplate(6)
                };
                enrBtn.Click += delegate { if (onEnrich != null) onEnrich(); };
                ng.Children.Add(enrBtn);
            }
            note.Child = ng;
            statStack.Children.Add(note);

            var clrBtn = CinemaTheme.CreateGlassButton("清空片库", "trash", 36, 13, true);
            clrBtn.HorizontalAlignment = HorizontalAlignment.Left;
            clrBtn.Margin = new Thickness(0, 18, 0, 0);
            clrBtn.Click += delegate { if (onClearLibrary != null) onClearLibrary(); };
            statStack.Children.Add(clrBtn);

            Grid.SetColumn(statCard, 2);
            topGrid.Children.Add(statCard);
            root.Children.Add(topGrid);

            /* ---- Card 2.5: 115 Cloud Account ---- */
            bool has115 = !string.IsNullOrEmpty(store.Config.Cookies115);
            var card115 = MakeSettingsCard("cloud", "115 网盘账号（支持与夸克 / 百度三网盘共建海报墙）", has115 ? "+ 添加 115 目录" : null, onAddRoot115);
            card115.Margin = new Thickness(0, 0, 0, 18);
            var s115 = (StackPanel)card115.Child;
            var g115 = new Grid();
            g115.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g115.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info115 = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string nick115 = (store.Config.User115 != null && !string.IsNullOrEmpty(store.Config.User115.Nickname)) ? store.Config.User115.Nickname : "115 网盘用户";
            string sub115 = has115
                ? ((store.Config.Member115 != null && !string.IsNullOrEmpty(store.Config.Member115.MemberType) ? store.Config.Member115.MemberType : "115 网盘") + " · 已连接" +
                   (store.Config.Member115 != null && store.Config.Member115.TotalCapacity > 0
                    ? (" · " + JsonHelper.FormatBytes(store.Config.Member115.UseCapacity) + " / " + JsonHelper.FormatBytes(store.Config.Member115.TotalCapacity)) : ""))
                : "扫码或导入 Cookie 接入 115 网盘，直连原画流与多清晰度播放，无缝共享同一套智能刮削海报墙。";
            info115.Children.Add(new TextBlock { Text = has115 ? nick115 : "尚未连接 115 网盘", FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            info115.Children.Add(new TextBlock { Text = sub115, FontSize = 12.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 4, 16, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(info115, 0);
            g115.Children.Add(info115);

            var btns115 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (has115)
            {
                var relog115 = CinemaTheme.CreateGlassButton("重新登录", "refresh", 36, 12.5);
                relog115.Click += delegate { if (onConnect115 != null) onConnect115(); };
                var out115 = CinemaTheme.CreateGlassButton("断开 115", "logout", 36, 12.5, true);
                out115.Margin = new Thickness(8, 0, 0, 0);
                out115.Click += delegate { if (onDisconnect115 != null) onDisconnect115(); };
                btns115.Children.Add(relog115);
                btns115.Children.Add(out115);
            }
            else
            {
                var conn115 = CinemaTheme.CreateIvoryButton("连接 115 网盘", "cloud", 38, 13.5);
                conn115.Click += delegate { if (onConnect115 != null) onConnect115(); };
                btns115.Children.Add(conn115);
            }
            Grid.SetColumn(btns115, 1);
            g115.Children.Add(btns115);
            s115.Children.Add(g115);
            root.Children.Add(card115);

            /* ---- Card 2.6: Baidu Cloud Account ---- */
            bool hasBaidu = !string.IsNullOrEmpty(store.Config.CookiesBaidu);
            var cardBaidu = MakeSettingsCard("cloud", "百度网盘账号（支持与夸克 / 115 三网盘共建海报墙）", hasBaidu ? "+ 添加百度目录" : null, onAddRootBaidu);
            cardBaidu.Margin = new Thickness(0, 0, 0, 18);
            var sBaidu = (StackPanel)cardBaidu.Child;
            var gBaidu = new Grid();
            gBaidu.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            gBaidu.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var infoBaidu = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string nickBaidu = (store.Config.UserBaidu != null && !string.IsNullOrEmpty(store.Config.UserBaidu.Nickname)) ? store.Config.UserBaidu.Nickname : "百度网盘用户";
            string vipBaidu = (store.Config.MemberBaidu != null && !string.IsNullOrEmpty(store.Config.MemberBaidu.MemberType)) ? store.Config.MemberBaidu.MemberType : "百度网盘";
            string subBaidu = hasBaidu
                ? (vipBaidu + " · 已连接")
                : "扫码或粘贴 Cookie 接入百度网盘，与夸克 / 115 三网盘共建同一套海报墙，支持原画直连与多清晰度播放。";
            infoBaidu.Children.Add(new TextBlock { Text = hasBaidu ? nickBaidu : "尚未连接百度网盘", FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            infoBaidu.Children.Add(new TextBlock { Text = subBaidu, FontSize = 12.5, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(0, 4, 16, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(infoBaidu, 0);
            gBaidu.Children.Add(infoBaidu);
            var btnsBaidu = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (hasBaidu)
            {
                var relogBaidu = CinemaTheme.CreateGlassButton("重新登录", "refresh", 36, 12.5);
                relogBaidu.Click += delegate { if (onConnectBaidu != null) onConnectBaidu(); };
                var outBaidu = CinemaTheme.CreateGlassButton("断开百度", "logout", 36, 12.5, true);
                outBaidu.Margin = new Thickness(8, 0, 0, 0);
                outBaidu.Click += delegate { if (onDisconnectBaidu != null) onDisconnectBaidu(); };
                btnsBaidu.Children.Add(relogBaidu);
                btnsBaidu.Children.Add(outBaidu);
            }
            else
            {
                var connBaidu = CinemaTheme.CreateIvoryButton("连接百度网盘", "cloud", 38, 13.5);
                connBaidu.Click += delegate { if (onConnectBaidu != null) onConnectBaidu(); };
                btnsBaidu.Children.Add(connBaidu);
            }
            Grid.SetColumn(btnsBaidu, 1);
            gBaidu.Children.Add(btnsBaidu);
            sBaidu.Children.Add(gBaidu);
            if (hasBaidu && store.Config.MemberBaidu != null && store.Config.MemberBaidu.TotalCapacity > 0)
            {
                double bpct = Math.Min(1.0, (double)store.Config.MemberBaidu.UseCapacity / store.Config.MemberBaidu.TotalCapacity);
                var bCapStack = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                bCapStack.Children.Add(new TextBlock
                {
                    Text = "百度网盘空间 · " + JsonHelper.FormatBytes(store.Config.MemberBaidu.UseCapacity) + " / " + JsonHelper.FormatBytes(store.Config.MemberBaidu.TotalCapacity),
                    FontSize = 12,
                    Foreground = CinemaTheme.MutedBrush,
                    Margin = new Thickness(0, 0, 0, 6)
                });
                var bBarBg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), ClipToBounds = true };
                var bBarFg = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = CinemaTheme.AccentBrush, HorizontalAlignment = HorizontalAlignment.Left };
                bBarBg.SizeChanged += delegate { bBarFg.Width = bBarBg.ActualWidth * bpct; };
                bBarBg.Child = bBarFg;
                bCapStack.Children.Add(bBarBg);
                sBaidu.Children.Add(bCapStack);
            }
            root.Children.Add(cardBaidu);

            /* ---- Card 3: Scan Folders ---- */
            var scanCard = MakeSettingsCard("folder", "扫描文件夹", "+ 添加夸克目录", onAddRoot);
            var scanStack = (StackPanel)scanCard.Child;

            if (store.Config.ScanRoots.Count == 0)
            {
                scanStack.Children.Add(new Border
                {
                    Padding = new Thickness(14),
                    CornerRadius = new CornerRadius(11),
                    BorderBrush = CinemaTheme.LineStrongBrush,
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = "尚未指定扫描文件夹，默认同步已登录网盘中的视频文件。", FontSize = 13, Foreground = CinemaTheme.Muted2Brush, TextWrapping = TextWrapping.Wrap }
                });
            }
            else
            {
                foreach (var r in store.Config.ScanRoots)
                {
                    var lr = r;
                    var row = new Border
                    {
                        Padding = new Thickness(12, 10, 12, 10),
                        Margin = new Thickness(0, 0, 0, 8),
                        CornerRadius = new CornerRadius(11),
                        Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                        BorderBrush = CinemaTheme.LineBrush,
                        BorderThickness = new Thickness(1)
                    };
                    var rg = new Grid();
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var ric = new Border
                    {
                        Width = 34,
                        Height = 34,
                        CornerRadius = new CornerRadius(9),
                        Background = CinemaTheme.AccentSoftBrush,
                        Margin = new Thickness(0, 0, 12, 0),
                        Child = CinemaTheme.MakeIcon("folder", 16, CinemaTheme.AccentBrush)
                    };
                    Grid.SetColumn(ric, 0);
                    rg.Children.Add(ric);

                    var rm = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    string provTag = "[夸克] ";
                    if (string.Equals(lr.Provider, "115", StringComparison.OrdinalIgnoreCase)) provTag = "[115] ";
                    else if (string.Equals(lr.Provider, "baidu", StringComparison.OrdinalIgnoreCase)) provTag = "[百度] ";
                    rm.Children.Add(new TextBlock { Text = provTag + lr.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = provTag + lr.Name });
                    rm.Children.Add(new TextBlock { Text = lr.Path, FontSize = 12, Foreground = CinemaTheme.Muted2Brush, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = lr.Path });
                    Grid.SetColumn(rm, 1);
                    rg.Children.Add(rm);

                    var del = CinemaTheme.CreateIconButton("close", 28, 13, CinemaTheme.Muted2Brush);
                    del.Click += delegate { if (onRemoveRoot != null) onRemoveRoot((lr.Provider ?? "quark") + ":" + lr.Fid); };
                    Grid.SetColumn(del, 2);
                    rg.Children.Add(del);

                    row.Child = rg;
                    scanStack.Children.Add(row);
                }
            }

            if (store.Config.DuplicatePlatformChoices != null && store.Config.DuplicatePlatformChoices.Count > 0 && onClearDuplicateChoices != null)
            {
                var clrDupBtn = CinemaTheme.CreateGlassButton("清除跨网盘重复平台记忆 (" + store.Config.DuplicatePlatformChoices.Count + " 条)", null, 34, 12.5);
                clrDupBtn.HorizontalAlignment = HorizontalAlignment.Left;
                clrDupBtn.Margin = new Thickness(0, 6, 0, 6);
                clrDupBtn.Click += delegate { onClearDuplicateChoices(); };
                scanStack.Children.Add(clrDupBtn);
            }

            var autoChk = new CheckBox
            {
                Content = new TextBlock { Text = "同步时自动匹配海报、简介与评分（手动改名/匹配的作品自动锁定不覆盖）", FontSize = 13.5, Foreground = CinemaTheme.TextBrush, Margin = new Thickness(4, 0, 0, 0), TextWrapping = TextWrapping.Wrap },
                IsChecked = store.Config.AutoMatch,
                Margin = new Thickness(0, 12, 0, 8)
            };
            autoChk.Checked += delegate { if (onToggleAutoMatch != null) onToggleAutoMatch(true); };
            autoChk.Unchecked += delegate { if (onToggleAutoMatch != null) onToggleAutoMatch(false); };
            scanStack.Children.Add(autoChk);

            var origChk = new CheckBox
            {
                Content = new TextBlock { Text = "默认优先「原画直链」播放（保留 MKV/MP4 内嵌字幕、多音轨与杜比视界；非会员若限速可在播放中切回 4K/超清）", FontSize = 13, Foreground = CinemaTheme.MutedBrush, Margin = new Thickness(4, 0, 0, 0), TextWrapping = TextWrapping.Wrap },
                IsChecked = store.Config.PreferOriginalStream,
                Margin = new Thickness(0, 0, 0, 16)
            };
            origChk.Checked += delegate { if (onTogglePreferOrig != null) onTogglePreferOrig(true); };
            origChk.Unchecked += delegate { if (onTogglePreferOrig != null) onTogglePreferOrig(false); };
            scanStack.Children.Add(origChk);

            var scanBtns = new WrapPanel();
            var goBtn = CinemaTheme.CreateIvoryButton(scanning ? "正在同步…" : "立即同步片库", "scan", 40, 13.5);
            goBtn.IsEnabled = !scanning;
            goBtn.Margin = new Thickness(0, 0, 10, 6);
            goBtn.Click += delegate { if (onStartScan != null) onStartScan(); };
            scanBtns.Children.Add(goBtn);

            var allBtn = CinemaTheme.CreateGlassButton("扫描整个网盘", null, 40, 13);
            allBtn.IsEnabled = !scanning;
            allBtn.Margin = new Thickness(0, 0, 10, 6);
            allBtn.Click += delegate { if (onScanAll != null) onScanAll(); };
            scanBtns.Children.Add(allBtn);

            if (scanning)
            {
                var cancelBtn = CinemaTheme.CreateGlassButton("取消同步", "close", 40, 13, true);
                cancelBtn.Margin = new Thickness(0, 0, 0, 6);
                cancelBtn.Click += delegate { if (onCancelScan != null) onCancelScan(); };
                scanBtns.Children.Add(cancelBtn);
            }
            scanStack.Children.Add(scanBtns);

            if (store.Config.LastScanAt > 0)
            {
                var dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(store.Config.LastScanAt).ToLocalTime();
                scanStack.Children.Add(new TextBlock
                {
                    Text = "上次同步：" + dt.ToString("yyyy-MM-dd HH:mm:ss"),
                    FontSize = 12,
                    Foreground = CinemaTheme.Muted2Brush,
                    Margin = new Thickness(0, 12, 0, 0)
                });
            }

            root.Children.Add(scanCard);

            /* ---- Card 3.5: TMDB CN Optimizer ---- */
            var tmdbCard = MakeSettingsCard("search", "TMDB CN 优化刮削器（免 Host 国内直连）", null, null);
            tmdbCard.Margin = new Thickness(0, 18, 0, 0);
            var tmdbStack = (StackPanel)tmdbCard.Child;
            var tmdbChk = new CheckBox
            {
                Content = new TextBlock { Text = "优先使用 TMDB CN 中文刮削（支持 4x 并发与电影系列自动归集；留空 Key 自动回退豆瓣/猫眼）", FontSize = 13, Foreground = CinemaTheme.TextBrush, Margin = new Thickness(4, 0, 0, 0), TextWrapping = TextWrapping.Wrap },
                IsChecked = store.Config.PreferTmdbScraper,
                Margin = new Thickness(0, 0, 0, 10)
            };
            tmdbStack.Children.Add(tmdbChk);
            tmdbStack.Children.Add(new TextBlock { Text = "TMDB v3 API Key 或 v4 Read Access Token（留空则自动使用内置聚合刮削）", FontSize = 11.5, Foreground = CinemaTheme.Muted2Brush, Margin = new Thickness(0, 0, 0, 4) });
            var tmdbKeyBox = new TextBox
            {
                Text = store.Config.TmdbApiKey ?? "",
                Height = 36,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = CinemaTheme.BgBrush,
                Foreground = CinemaTheme.TextBrush,
                CaretBrush = CinemaTheme.AccentBrush,
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 13,
                ToolTip = "填写 TMDB v3 API Key 或 v4 Read Access Token",
                Margin = new Thickness(0, 0, 0, 8)
            };
            InputMethod.SetIsInputMethodEnabled(tmdbKeyBox, false);
            tmdbStack.Children.Add(tmdbKeyBox);
            var tmdbUrls = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            tmdbUrls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tmdbUrls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            tmdbUrls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var tmdbApiCol = new StackPanel();
            tmdbApiCol.Children.Add(new TextBlock { Text = "TMDB API Base", FontSize = 11.5, Foreground = CinemaTheme.Muted2Brush, Margin = new Thickness(0, 0, 0, 4) });
            var tmdbApiBox = new TextBox
            {
                Text = string.IsNullOrEmpty(store.Config.TmdbApiBase) ? "https://api.tmdb.org/3" : store.Config.TmdbApiBase,
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = CinemaTheme.BgBrush,
                Foreground = CinemaTheme.TextBrush,
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 12.5,
                ToolTip = "TMDB API Base（默认 https://api.tmdb.org/3）"
            };
            tmdbApiCol.Children.Add(tmdbApiBox);
            var tmdbImgCol = new StackPanel();
            tmdbImgCol.Children.Add(new TextBlock { Text = "TMDB 图片 CDN Base", FontSize = 11.5, Foreground = CinemaTheme.Muted2Brush, Margin = new Thickness(0, 0, 0, 4) });
            var tmdbImgBox = new TextBox
            {
                Text = string.IsNullOrEmpty(store.Config.TmdbImageBase) ? "https://image.tmdb.org/t/p/w500" : store.Config.TmdbImageBase,
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = CinemaTheme.BgBrush,
                Foreground = CinemaTheme.TextBrush,
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 12.5,
                ToolTip = "TMDB 图片 CDN（默认 https://image.tmdb.org/t/p/w500）"
            };
            tmdbImgCol.Children.Add(tmdbImgBox);
            InputMethod.SetIsInputMethodEnabled(tmdbApiBox, false);
            InputMethod.SetIsInputMethodEnabled(tmdbImgBox, false);
            Grid.SetColumn(tmdbApiCol, 0);
            Grid.SetColumn(tmdbImgCol, 2);
            tmdbUrls.Children.Add(tmdbApiCol);
            tmdbUrls.Children.Add(tmdbImgCol);
            tmdbStack.Children.Add(tmdbUrls);
            var tmdbMsgTb = new TextBlock { Text = "", FontSize = 12.5, Foreground = CinemaTheme.Accent2Brush, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            tmdbStack.Children.Add(tmdbMsgTb);
            var tmdbBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var tmdbSaveBtn = CinemaTheme.CreateIvoryButton("保存 TMDB 配置", "check", 36, 13);
            tmdbSaveBtn.Click += delegate
            {
                if (onSaveTmdb != null) onSaveTmdb(tmdbChk.IsChecked == true, tmdbKeyBox.Text.Trim(), tmdbApiBox.Text.Trim(), tmdbImgBox.Text.Trim());
                tmdbMsgTb.Text = "已保存 TMDB CN 配置";
                tmdbMsgTb.Foreground = CinemaTheme.GreenBrush;
                tmdbMsgTb.Visibility = Visibility.Visible;
            };
            tmdbBtns.Children.Add(tmdbSaveBtn);
            var tmdbTestBtn = CinemaTheme.CreateGlassButton("测试连通性", "refresh", 36, 13);
            tmdbTestBtn.Margin = new Thickness(10, 0, 0, 0);
            tmdbTestBtn.Click += delegate
            {
                tmdbMsgTb.Text = "正在测试 TMDB 连通性…";
                tmdbMsgTb.Foreground = CinemaTheme.Accent2Brush;
                tmdbMsgTb.Visibility = Visibility.Visible;
                if (onTestTmdb != null)
                {
                    onTestTmdb(tmdbKeyBox.Text.Trim(), tmdbApiBox.Text.Trim(), delegate(bool ok, string msg)
                    {
                        tmdbMsgTb.Text = msg;
                        tmdbMsgTb.Foreground = ok ? CinemaTheme.GreenBrush : CinemaTheme.DangerBrush;
                        tmdbMsgTb.Visibility = Visibility.Visible;
                    });
                }
            };
            tmdbBtns.Children.Add(tmdbTestBtn);
            tmdbStack.Children.Add(tmdbBtns);
            root.Children.Add(tmdbCard);

            /* ---- Card 3.6: External Player (PotPlayer / VLC / mpv) & Cross-Device LAN Sync ---- */
            var extraGrid = new Grid { Margin = new Thickness(0, 18, 0, 0) };
            extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var extCard = MakeSettingsCard("play", "外部播放器（PotPlayer / VLC / mpv）", null, null);
            var extStack = (StackPanel)extCard.Child;
            var detectedList = ExternalPlayerService.DetectInstalledPlayers();
            string detectedDesc = detectedList.Count > 0
                ? ("已自动检测到：" + string.Join("、", detectedList.Select(delegate(ExternalPlayerOption o) { return o.Name; }).ToArray()))
                : "未自动检测到 PotPlayer/VLC/mpv，可手动指定 EXE 路径";
            extStack.Children.Add(new TextBlock { Text = detectedDesc, FontSize = 12.5, Foreground = CinemaTheme.MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            var extPathBox = new TextBox
            {
                Text = store.Config.ExternalPlayerPath ?? "",
                IsReadOnly = true,
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = CinemaTheme.BgBrush,
                Foreground = CinemaTheme.TextBrush,
                BorderBrush = CinemaTheme.LineStrongBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 10)
            };
            InputMethod.SetIsInputMethodEnabled(extPathBox, false);
            extStack.Children.Add(extPathBox);
            var extBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var pickExtBtn = CinemaTheme.CreateIvoryButton("选择播放器 EXE", "folder", 34, 12.5);
            pickExtBtn.Click += delegate { if (onPickExternalPlayer != null) onPickExternalPlayer(); };
            var resetExtBtn = CinemaTheme.CreateGlassButton("自动检测", null, 34, 12.5);
            resetExtBtn.Margin = new Thickness(8, 0, 0, 0);
            resetExtBtn.Click += delegate { if (onSaveExternalPlayer != null) onSaveExternalPlayer(""); };
            extBtns.Children.Add(pickExtBtn);
            extBtns.Children.Add(resetExtBtn);
            extStack.Children.Add(extBtns);
            Grid.SetColumn(extCard, 0);
            extraGrid.Children.Add(extCard);

            var syncCard = MakeSettingsCard("cloud", "跨端账号互通与局域网同步", null, null);
            var syncStack = (StackPanel)syncCard.Child;
            syncStack.Children.Add(new TextBlock
            {
                Text = "登录同一夸克账号后自动跨端同步片库、手动海报匹配与观看进度（存入网盘 QuarkBox同步 目录，严格不含任何 Cookie / Key）。",
                FontSize = 12.5,
                Foreground = CinemaTheme.MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var autoCloudChk = new CheckBox
            {
                Content = new TextBlock { Text = "账号云端自动互通（启动/登录后拉取，刮削/修改后上传）", FontSize = 12.5, Foreground = CinemaTheme.TextBrush, Margin = new Thickness(4, 0, 0, 0), TextWrapping = TextWrapping.Wrap },
                IsChecked = store.Config.AutoCloudSync,
                Margin = new Thickness(0, 0, 0, 10)
            };
            autoCloudChk.Checked += delegate { if (onToggleAutoCloudSync != null) onToggleAutoCloudSync(true); };
            autoCloudChk.Unchecked += delegate { if (onToggleAutoCloudSync != null) onToggleAutoCloudSync(false); };
            syncStack.Children.Add(autoCloudChk);

            var syncBtns = new WrapPanel();
            var cloudNowBtn = CinemaTheme.CreateIvoryButton("立即云端同步", "cloud", 34, 12.5);
            cloudNowBtn.Margin = new Thickness(0, 0, 8, 8);
            cloudNowBtn.Click += delegate { if (onCloudSyncNow != null) onCloudSyncNow(); };
            var lanSyncBtn = CinemaTheme.CreateGlassButton("局域网扫码同步", "scan", 34, 12.5);
            lanSyncBtn.Margin = new Thickness(0, 0, 8, 8);
            lanSyncBtn.Click += delegate { if (onShowLanSync != null) onShowLanSync(); };
            var expSyncBtn = CinemaTheme.CreateGlassButton("导出 JSON", null, 34, 12.5);
            expSyncBtn.Margin = new Thickness(0, 0, 8, 8);
            expSyncBtn.Click += delegate { if (onExportSyncJson != null) onExportSyncJson(); };
            var impSyncBtn = CinemaTheme.CreateGlassButton("导入 JSON", null, 34, 12.5);
            impSyncBtn.Margin = new Thickness(0, 0, 0, 8);
            impSyncBtn.Click += delegate { if (onImportSyncJson != null) onImportSyncJson(); };
            syncBtns.Children.Add(cloudNowBtn);
            syncBtns.Children.Add(lanSyncBtn);
            syncBtns.Children.Add(expSyncBtn);
            syncBtns.Children.Add(impSyncBtn);
            syncStack.Children.Add(syncBtns);
            Grid.SetColumn(syncCard, 2);
            extraGrid.Children.Add(syncCard);

            root.Children.Add(extraGrid);

            /* ---- Card 4: Software Version & Auto Update ---- */
            var updCard = MakeSettingsCard("refresh", "软件版本与更新", null, null);
            updCard.Margin = new Thickness(0, 18, 0, 0);
            var updStack = (StackPanel)updCard.Child;

            var updRow = new Grid();
            updRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            updRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var updInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            bool hasPendingUpd = pendingUpdate != null && pendingUpdate.HasUpdate;
            updInfo.Children.Add(new TextBlock
            {
                Text = "QuarkBox Native v" + UpdateService.CurrentVersion + "（Windows x64 原生版）",
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = CinemaTheme.TextBrush
            });
            updInfo.Children.Add(new TextBlock
            {
                Text = hasPendingUpd
                    ? ("发现新版本 v" + pendingUpdate.LatestVersion + "（" + (string.IsNullOrEmpty(pendingUpdate.AssetName) ? "GitHub Release" : pendingUpdate.AssetName) + "），点击右侧按钮即可一键无损升级。")
                    : "从 GitHub Releases 自动检查最新版本，确认后一键下载校验并保留片库数据升级。",
                FontSize = 12.5,
                Foreground = hasPendingUpd ? CinemaTheme.Accent2Brush : CinemaTheme.MutedBrush,
                Margin = new Thickness(0, 4, 16, 0),
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(updInfo, 0);
            updRow.Children.Add(updInfo);

            var checkUpdBtn = CinemaTheme.CreateIvoryButton(hasPendingUpd ? ("立即更新 v" + pendingUpdate.LatestVersion) : "检查更新", "refresh", 38, 13.5);
            checkUpdBtn.VerticalAlignment = VerticalAlignment.Center;
            checkUpdBtn.Click += delegate { if (onCheckUpdate != null) onCheckUpdate(); };
            Grid.SetColumn(checkUpdBtn, 1);
            updRow.Children.Add(checkUpdBtn);

            updStack.Children.Add(updRow);
            root.Children.Add(updCard);

            root.Children.Add(new TextBlock
            {
                Text = "QuarkBox Native v" + UpdateService.CurrentVersion + " · 原生 Windows 桌面影院（WPF + libmpv 硬件解码）· 数据仅存本机",
                FontSize = 12,
                Foreground = CinemaTheme.Muted2Brush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 28, 0, 0)
            });

            return root;
        }

        private static Border MakeSettingsCard(string icon, string title, string actionText, Action onAction)
        {
            var stack = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new Grid { VerticalAlignment = VerticalAlignment.Center };
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var hIcon = CinemaTheme.MakeIcon(icon, 17, CinemaTheme.AccentBrush);
            hIcon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hIcon, 0);
            left.Children.Add(hIcon);
            var hTitle = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = CinemaTheme.TextBrush, Margin = new Thickness(9, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = title };
            Grid.SetColumn(hTitle, 1);
            left.Children.Add(hTitle);
            Grid.SetColumn(left, 0);
            head.Children.Add(left);

            if (!string.IsNullOrEmpty(actionText))
            {
                var btn = new Button
                {
                    Content = new TextBlock { Text = actionText, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = CinemaTheme.AccentBrush },
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 4, 8, 4),
                    Cursor = Cursors.Hand,
                    Template = CinemaTheme.RoundedButtonTemplate(7)
                };
                btn.MouseEnter += delegate { btn.Background = CinemaTheme.AccentSoftBrush; };
                btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
                btn.Click += delegate { if (onAction != null) onAction(); };
                Grid.SetColumn(btn, 1);
                head.Children.Add(btn);
            }
            stack.Children.Add(head);

            return new Border
            {
                Padding = new Thickness(22),
                CornerRadius = new CornerRadius(20),
                Background = CinemaTheme.SurfaceBrush,
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1),
                Child = stack
            };
        }

        private static void AddStatTile(Grid g, int col, string val, string label)
        {
            var b = new Border
            {
                Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 3 ? 0 : 4, 0),
                Padding = new Thickness(6, 12, 6, 12),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                BorderBrush = CinemaTheme.LineBrush,
                BorderThickness = new Thickness(1)
            };
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = val, FontSize = 17, FontWeight = FontWeights.ExtraBold, Foreground = CinemaTheme.TextBrush, HorizontalAlignment = HorizontalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = CinemaTheme.Muted2Brush, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
            b.Child = sp;
            Grid.SetColumn(b, col);
            g.Children.Add(b);
        }
    }
}
