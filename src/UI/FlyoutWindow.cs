using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.ApplicationModel;

namespace TaskbarPlayer
{
    /// <summary>The panel that opens from the player: controls, queue, recent tracks and settings.</summary>
    public sealed class FlyoutWindow : Window
    {
        const double PanelWidth = 360;

        readonly App app;
        readonly IntPtr handle;
        readonly DispatcherTimer clock, keySeek;
        readonly Dictionary<string, BitmapImage> covers = new Dictionary<string, BitmapImage>();
        readonly DockPanel main = new DockPanel();
        readonly StackPanel settings = new StackPanel(), lists = new StackPanel(), players = new StackPanel(), spotifyBox = new StackPanel();
        readonly Border art; readonly Canvas artHost; readonly AppBadge badge; readonly StackPanel texts;
        readonly TextBlock title, artist, source, elapsed, total, startupNote;
        readonly Button add, prev, toggle, next; readonly Slider seek; readonly Grid seekRow; readonly CheckBox startup;
        readonly ScrollViewer scroll, settingsScroll;
        readonly Button volume; readonly FrameworkElement volumeIcon; readonly TextBlock volumeNumber, volumePercent; readonly Border volumeCard; readonly Slider volumeSlide; readonly Grid pages;
        readonly Func<MouseEventArgs, double> mouseY;      // a field so that the tests can do without the real mouse
        System.Threading.Tasks.Task pullWait; double pullY;                       // a drag waits a moment for the real volume, to begin there
        VolumeDrag pull; bool pullable, sliding; int volumeSet = -1;      // pull: the button is held down. volumeSet: the last value asked for while the mouse is down
        readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        IntPtr previous; int openedAt;
        TaskbarState anchor; RectI work; bool seeking, dragging, filling; string listsKey, playersKey, spotifyKey;

        public bool ShowsSettings { get { return settingsScroll.Visibility == Visibility.Visible; } }
        public TaskbarState Anchor { get { return anchor; } }

        public FlyoutWindow(App app)
        {
            this.app = app;
            Title = "TASKBAR PLAYER"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            Width = PanelWidth; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000;
            FlowDirection = S.He ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; UseLayoutRounding = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
            SetResourceReference(BackgroundProperty, "Bg");

            // header
            art = Ui.Art(76, 6);
            badge = new AppBadge { Visibility = Visibility.Collapsed };
            artHost = new Canvas { Width = 76, Height = 76, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Top };
            artHost.Children.Add(art); artHost.Children.Add(badge);
            title = Ui.Text(15, true, false); title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 42;
            artist = Ui.Text(13, false, true); source = Ui.Text(11, false, true); source.Margin = new Thickness(0, 3, 0, 0);
            texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) };
            texts.Children.Add(title); texts.Children.Add(artist); texts.Children.Add(source);
            add = Ui.Icon(Ui.Heart, S.AddLiked, 34, 34, delegate { app.Like(null); });
            var gear = Ui.Icon(Ui.Gear, S.SettingsTitle, 34, 34, delegate { ShowPage(true); });
            volume = new Button { Width = 34, Height = 34, Style = Ui.Style("Icon") }; ToolTipService.SetShowOnDisabled(volume, true);
            volumeIcon = Ui.VolumeIcon(); volume.Content = volumeIcon;
            volumeNumber = Ui.Text(12, false, false); volumeNumber.FontFamily = FontFamily;
            volume.Click += delegate { ClickVolume(); }; mouseY = ScreenY;
            var spot = new Border { Child = volume };      // hears the mouse also while the button is off, so the button can come back
            spot.MouseEnter += delegate { if (pull == null) { var t = app.Spotify.RefreshVolumeAsync(); } };      // it may have been changed in Spotify itself
            volume.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { pullable = CanPull; volumeSet = -1; pull = new VolumeDrag(mouseY(e), app.Spotify.Volume); var look = app.Spotify.VolumeOnItsWay; pullWait = look == null ? null : System.Threading.Tasks.Task.WhenAny(look, System.Threading.Tasks.Task.Delay(400)); };
            volume.PreviewMouseMove += delegate(object o, MouseEventArgs e) { PullVolume(e); };
            volume.PreviewMouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (pull != null && !pull.Moved) { var wait = pullWait; pullWait = null; if (wait != null && pullable) LatePull(pull, wait, mouseY(e)); else PullTo(mouseY(e)); } if (pull != null && pull.Moved) { e.Handled = true; StopVolume(); } pull = null; };      // a drag is not a click
            volume.LostMouseCapture += delegate { StopVolume(); };
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight }; row.Children.Add(add); row.Children.Add(spot);      // the volume is right of the heart in both languages
            gear.HorizontalAlignment = HorizontalAlignment.Right;
            var side = new StackPanel(); side.Children.Add(gear); side.Children.Add(row);
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(artHost); Grid.SetColumn(texts, 1); head.Children.Add(texts); Grid.SetColumn(side, 2); head.Children.Add(side);
            DockPanel.SetDock(head, Dock.Top); main.Children.Add(head);

            keySeek = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            keySeek.Tick += delegate { CommitSeek(); };

            // position (always left to right, like every player)
            seek = new Slider { Style = Ui.Style("Seek"), Margin = new Thickness(8, 0, 8, 0), SmallChange = 5, LargeChange = 15 };
            System.Windows.Automation.AutomationProperties.SetName(seek, S.Seek);
            elapsed = Ui.Text(11, false, true); total = Ui.Text(11, false, true);
            seekRow = new Grid { FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 12, 0, 0) };
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); seekRow.ColumnDefinitions.Add(new ColumnDefinition()); seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(seek, 1); Grid.SetColumn(total, 2); elapsed.VerticalAlignment = total.VerticalAlignment = VerticalAlignment.Center;
            seekRow.Children.Add(elapsed); seekRow.Children.Add(seek); seekRow.Children.Add(total);
            seek.PreviewMouseLeftButtonDown += delegate { seeking = dragging = true; keySeek.Stop(); };
            seek.PreviewMouseLeftButtonUp += delegate { CommitSeek(); };
            seek.LostMouseCapture += delegate { if (seeking && Mouse.LeftButton == MouseButtonState.Released) CommitSeek(); };
            seek.ValueChanged += delegate
            {
                if (filling) return;
                elapsed.Text = Clock(TimeSpan.FromSeconds(seek.Value));
                if (dragging) return;
                seeking = true; keySeek.Stop(); keySeek.Start();       // keyboard or screen reader: seek once, when it stops changing
            };
            DockPanel.SetDock(seekRow, Dock.Top); main.Children.Add(seekRow);

            prev = Ui.Icon(Ui.Previous, S.Previous, 40, 40, delegate { app.Media.Previous(); });
            next = Ui.Icon(Ui.Next, S.Next, 40, 40, delegate { app.Media.Next(); });
            toggle = Ui.Icon(Ui.Pause, S.Pause, 44, 44, delegate { app.Media.Toggle(); });
            toggle.Style = Ui.Style("Main"); toggle.Tag = new CornerRadius(22); toggle.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); toggle.FontSize = 17; toggle.Margin = new Thickness(14, 0, 14, 0);
            var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 8, 0, 4) };
            controls.Children.Add(prev); controls.Children.Add(toggle); controls.Children.Add(next);
            DockPanel.SetDock(controls, Dock.Top); main.Children.Add(controls);
            DockPanel.SetDock(players, Dock.Top); main.Children.Add(players);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 300, Content = lists, Focusable = false, Margin = new Thickness(0, 4, 0, 0) };
            main.Children.Add(scroll);

            // settings
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            bar.Children.Add(Ui.Icon(S.He ? Ui.Forward : Ui.Back, S.Back, 34, 34, delegate { ShowPage(false); }));     // in Hebrew "back" points right
            var head2 = Ui.Text(15, true, false); head2.Text = S.SettingsTitle; head2.VerticalAlignment = VerticalAlignment.Center; head2.Margin = new Thickness(6, 0, 0, 0);
            bar.Children.Add(head2); settings.Children.Add(bar);
            startup = Toggle(S.Startup, false, delegate(bool v) { if (!showing) SetStartup(v); });
            settings.Children.Add(startup);
            startupNote = Ui.Text(12, false, true); startupNote.Text = S.StartupBlocked; startupNote.TextWrapping = TextWrapping.Wrap; startupNote.Visibility = Visibility.Collapsed;
            settings.Children.Add(startupNote);
            settings.Children.Add(Toggle(S.HideIdle, app.Settings.HideWhenIdle, delegate(bool v) { app.Settings.HideWhenIdle = v; app.SettingsChanged(); }));
            settings.Children.Add(Toggle(S.AllMonitors, app.Settings.AllMonitors, delegate(bool v) { app.Settings.AllMonitors = v; app.SettingsChanged(); }));
            settings.Children.Add(Toggle(S.SpinDisc, AppBadge.Spins, delegate(bool v) { app.Settings.SpinDisc = v; app.SettingsChanged(); Update(); }));
            settings.Children.Add(Rule()); settings.Children.Add(spotifyBox); settings.Children.Add(Rule());
            var last = new WrapPanel(); settings.Children.Add(last);
            var quit = Wide(S.CloseApp, delegate { app.Quit(); }); quit.Margin = new Thickness(0, 0, 6, 0); last.Children.Add(quit);
            last.Children.Add(Wide(S.OtherLanguage, delegate { app.SwitchLanguage(); }));
            var about = Ui.Text(11, false, true); about.TextWrapping = TextWrapping.Wrap; about.Margin = new Thickness(0, 8, 0, 0);
            about.Text = "TASKBAR PLAYER " + App.Version + ". " + S.Unofficial; settings.Children.Add(about);
            settingsScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = settings, Focusable = false, Visibility = Visibility.Collapsed };

            // the full volume slider: lies over the panel, in a canvas, so that opening it never changes the panel's size
            volumeSlide = new Slider { Style = Ui.Style("SeekV"), Maximum = 100, SmallChange = 2, LargeChange = 10, HorizontalAlignment = HorizontalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(volumeSlide, S.Volume);
            volumePercent = Ui.Text(11, false, true); volumePercent.FlowDirection = FlowDirection.LeftToRight; volumePercent.HorizontalAlignment = HorizontalAlignment.Center; volumePercent.TextTrimming = TextTrimming.None; volumePercent.Margin = new Thickness(0, 4, 0, 0);
            var inside = new DockPanel(); DockPanel.SetDock(volumePercent, Dock.Bottom); inside.Children.Add(volumePercent); inside.Children.Add(volumeSlide);
            volumeCard = new Border { Width = 34, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(0, 8, 0, 6), Child = inside, Visibility = Visibility.Collapsed };
            volumeCard.SetResourceReference(Border.BackgroundProperty, "Card"); volumeCard.SetResourceReference(Border.BorderBrushProperty, "Line");
            volumeSlide.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; volumeSlide.Focus(); volumeSet = -1; sliding = volumeSlide.CaptureMouse(); SlideVolume(e); };
            volumeSlide.PreviewMouseMove += delegate(object o, MouseEventArgs e) { if (sliding) SlideVolume(e); };
            volumeSlide.PreviewMouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (sliding) { e.Handled = true; StopVolume(); } };
            volumeSlide.LostMouseCapture += delegate { StopVolume(); };
            volumeSlide.ValueChanged += delegate { if (!filling) AskVolume((int)Math.Round(volumeSlide.Value)); };
            var over = new Canvas(); over.Children.Add(volumeCard);

            pages = new Grid { Margin = new Thickness(16) }; pages.Children.Add(main); pages.Children.Add(settingsScroll); pages.Children.Add(over);
            pages.SizeChanged += delegate { PlaceVolume(); };
            PreviewMouseDown += delegate(object o, MouseButtonEventArgs e) { if (!volumeCard.IsMouseOver && !volume.IsMouseOver) CloseVolume(); };
            Content = pages;

            handle = new WindowInteropHelper(this).EnsureHandle();
            HwndSource src = HwndSource.FromHwnd(handle); if (src != null) src.AddHook(WndProc);
            int round = 2; Native.DwmSetWindowAttribute(handle, 33, ref round, 4);
            long ex = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW));

            clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            clock.Tick += delegate { Tick(); };
            Deactivated += delegate { CloseIt(); };
            PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; if (volumeCard.IsVisible) CloseVolume(); else if (ShowsSettings) ShowPage(false); else CloseIt(); } };
        }

        /// <summary>Builds and measures both pages once while nobody waits, so that the first click opens the panel as fast as the next ones.</summary>
        public void Warm()
        {
            if (IsVisible || last) return;
            Update();
            foreach (bool second in new[] { true, false })
            {
                main.Visibility = second ? Visibility.Collapsed : Visibility.Visible; settingsScroll.Visibility = second ? Visibility.Visible : Visibility.Collapsed;
                pages.Measure(new Size(PanelWidth, double.PositiveInfinity)); pages.Arrange(new Rect(pages.DesiredSize));
            }
        }

        public void OpenAt(TaskbarState state, bool showSettings)
        {
            if (IsVisible && anchor != null && anchor.Taskbar != state.Taskbar) CloseIt();   // hide while changing screens so it doesn't flash at the old size
            // read once here; an auto-hiding taskbar may later slide onto the neighbour monitor
            work = Work(state.Taskbar); anchor = state;
            IntPtr front = Native.GetForegroundWindow(); if (front != handle && Native.PidOf(front) != ownPid) previous = front;
            double scale = state.Scale > 0 ? state.Scale : 1.0; int gap = (int)Math.Round(12 * scale);
            MaxHeight = work.IsEmpty ? double.PositiveInfinity : Math.Max(1, (work.Height - 2 * gap) / scale);
            ShowPage(showSettings);
            Update();
            RectI r = state.Placement.Mode == BarMode.Hidden ? work : state.Placement.Rect;
            // onto the right monitor first, so that sizes are measured with its DPI
            Native.SetWindowPos(handle, Native.TOPMOST, r.Left, r.Top - 10, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            UpdateLayout(); Show(); UpdateLayout(); Activate(); Native.SetForegroundWindow(handle);
            clock.Start(); openedAt = Environment.TickCount;
        }

        /// <summary>Closes the panel when the user goes elsewhere, even if Windows never gave it the focus.</summary>
        public void ForegroundMoved()
        {
            if (IsVisible && unchecked(Environment.TickCount - openedAt) > 400 && Native.PidOf(Native.GetForegroundWindow()) != ownPid) CloseIt();
        }

        public void CloseIt()
        {
            if (!IsVisible) return;
            clock.Stop(); keySeek.Stop(); seeking = dragging = false; StopVolume(); CloseVolume();
            // give the keyboard back to the program that had it, or Windows hands it to the player on the taskbar
            IntPtr to = previous != IntPtr.Zero && Native.IsWindowVisible(previous) ? previous : Native.FindWindow("Shell_TrayWnd", null);
            if (Native.GetForegroundWindow() == handle) Native.SetForegroundWindow(to);
            if (IsVisible) Hide();
            if (Native.PidOf(Native.GetForegroundWindow()) == ownPid) Native.SetForegroundWindow(to);
        }

        bool last;
        /// <summary>Really closes the window. Alt+F4 only hides it, because a closed window can't be opened again.</summary>
        public void CloseForGood() { last = true; Close(); }
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!last) { e.Cancel = true; Dispatcher.BeginInvoke(new Action(CloseIt)); }      // a window can't be hidden while it is closing
            base.OnClosing(e);
        }

        static RectI Work(IntPtr taskbar)
        {
            var mi = new Native.MONITORINFO { cbSize = 40 };
            Native.GetMonitorInfo(Native.MonitorFromWindow(taskbar, 2), ref mi);
            return mi.rcWork;
        }

        // intercept every move, resize and DPI change so the panel never lands outside work
        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_WINDOWPOSCHANGING && anchor != null && !work.IsEmpty)
            {
                var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(Native.WINDOWPOS));
                int w = wp.cx, h = wp.cy;
                if ((wp.flags & Native.SWP_NOSIZE) != 0) { RectI me; Native.GetWindowRect(handle, out me); w = me.Width; h = me.Height; }
                RectI r = Layout.Panel(work, anchor.Placement.Rect, anchor.Placement.Mode == BarMode.Hidden, anchor.Placement.OpensUp, anchor.Scale, w, h);
                wp.x = r.Left; wp.y = r.Top; wp.flags &= ~Native.SWP_NOMOVE;
                Marshal.StructureToPtr(wp, lParam, false);
            }
            return IntPtr.Zero;
        }

        public async void ShowPage(bool toSettings)
        {
            CloseVolume();
            main.Visibility = toSettings ? Visibility.Collapsed : Visibility.Visible;
            settingsScroll.Visibility = toSettings ? Visibility.Visible : Visibility.Collapsed;
            if (toSettings) ShowStartup(await AutoStart.GetAsync());
        }

        bool showing;       // the switch is moving to what Windows says, not by the user
        void ShowStartup(StartupTaskState? s)
        {
            startup.IsEnabled = s != null && s != StartupTaskState.DisabledByUser && s != StartupTaskState.DisabledByPolicy;
            showing = true; startup.IsChecked = s == StartupTaskState.Enabled || s == StartupTaskState.EnabledByPolicy; showing = false;
            if (s == StartupTaskState.EnabledByPolicy) startup.IsEnabled = false;
            startupNote.Visibility = s == StartupTaskState.DisabledByUser ? Visibility.Visible : Visibility.Collapsed;
        }

        async void SetStartup(bool on)
        {
            startup.IsEnabled = false;
            var s = await AutoStart.SetAsync(on);
            ShowStartup(s ?? await AutoStart.GetAsync());
        }

        public void Update()
        {
            NowPlaying n = app.Media.Current;
            bool left = !S.He;
            Ui.SetArt(art, n == null ? null : n.Art);
            BadgeLayout bl = n != null ? Layout.Badge(false, BarMode.Full, 0, 0, 76) : new BadgeLayout { Cover = 76, TotalWidth = 76, TotalHeight = 76 };
            artHost.Width = bl.TotalWidth; artHost.Height = bl.TotalHeight; Canvas.SetLeft(art, bl.CoverX);
            texts.Margin = new Thickness(12, 0, 6, Math.Max(0, bl.TotalHeight - 76));
            if (bl.Show)
            {
                badge.Configure(bl.Size, bl.Inner, bl.Icon);
                Canvas.SetLeft(badge, bl.X); Canvas.SetTop(badge, bl.Y);
                badge.Visibility = Visibility.Visible;
                badge.Set(n.Icon, n.IsSpotify, n.Playing, n.Key, Tint.Of(n.Art));
            }
            else
            {
                badge.Visibility = Visibility.Collapsed;
                badge.Set(null, false, false, null, null);
            }
            Ui.SetText(title, n == null ? S.Nothing : n.Title, left);
            Ui.SetText(artist, n == null ? "" : n.Artist, left);
            Ui.SetText(source, n == null ? "" : n.AppName, left);
            add.Visibility = n != null && n.IsSpotify ? Visibility.Visible : Visibility.Collapsed;
            Ui.Like(add, app.Spotify.IsLiked(n)); UpdateVolume(n);
            bool playing = n != null && n.Playing;
            toggle.Content = playing ? Ui.Pause : Ui.Play; Ui.Name(toggle, playing ? S.Pause : S.Play);
            toggle.IsEnabled = n != null && n.CanToggle; prev.IsEnabled = n != null && n.CanPrevious; next.IsEnabled = n != null && n.CanNext;
            Tick(); FillPlayers(); FillLists(); FillSpotify();
        }

        // ---- volume ----

        bool CanPull { get { return app.Spotify.IsConnected && app.Spotify.CanControl && app.Spotify.VolumeAccess == VolumeAccess.Ok; } }

        /// <summary>The height of the mouse on the screen, not in the window: the panel can grow during a drag.</summary>
        double ScreenY(MouseEventArgs e) { return PointToScreen(e.GetPosition(this)).Y / VisualTreeHelper.GetDpi(this).DpiScaleY; }

        void UpdateVolume(NowPlaying n)
        {
            var sp = app.Spotify; bool can = CanPull, free = !sp.IsConnected || !sp.CanControl;      // free: a click leads to the approval
            volume.Visibility = add.Visibility; volume.IsEnabled = can || free;
            Ui.Name(volume, can ? S.VolumeHint(sp.Volume) : free ? S.Volume : sp.VolumeAccess == VolumeAccess.NoDevice ? S.VolumeNoDevice : sp.VolumeAccess == VolumeAccess.Unsupported ? S.VolumeUnsupported : S.Volume);
            if (volumeSet >= 0 && (!can || sp.Volume != volumeSet)) StopVolume();      // Spotify refused it: the mouse lets go
            if (!can || volume.Visibility != Visibility.Visible) CloseVolume();
            if (pull == null && !sliding) ShowVolume(sp.Volume);
        }

        void ShowVolume(int v)
        {
            filling = true; volumeSlide.Value = v; filling = false;
            volumePercent.Text = v + "%"; volumeNumber.Text = v.ToString();
        }

        void AskVolume(int v) { volumeSet = v; app.Spotify.SetVolume(v); ShowVolume(v); if (pull == null && !sliding) { volumeSet = -1; Ui.Name(volume, S.VolumeHint(v)); } }

        void PullVolume(MouseEventArgs e)
        {
            if (pull == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { StopVolume(); return; }
            PullTo(mouseY(e));
        }

        void PullTo(double y)
        {
            pullY = y; if (pullWait != null && pullable) { BeginPull(); return; }
            pull.Restart(app.Spotify.Volume);
            int before = volumeSet >= 0 ? volumeSet : app.Spotify.Volume, v = pull.Move(y);
            if (!pull.Moved || !pullable) return;
            if (volume.Content != volumeNumber) { ShowVolume(v); volume.Content = volumeNumber; }
            if (v != before) AskVolume(v);
        }

        /// <summary>The drag begins once the real volume is known, or after a moment without an answer. The way moved meanwhile counts.</summary>
        async void BeginPull()
        {
            VolumeDrag mine = pull; await pullWait;
            if (pull == mine && !mine.Moved) { pullWait = null; PullTo(pullY); }
        }

        /// <summary>Released before the real volume was known: the way moved is added to it once it comes. Less than a drag stays a click.</summary>
        async void LatePull(VolumeDrag mine, System.Threading.Tasks.Task wait, double y)
        {
            mine.Move(y); if (!mine.Moved) return;
            await wait; int now = app.Spotify.Volume;
            if (pull == null && !sliding && CanPull && now >= 0) AskVolume(mine.Late(now));
        }

        void SlideVolume(MouseEventArgs e)
        {
            double h = volumeSlide.ActualHeight - 12; if (h <= 0) return;      // 12: the round handle
            volumeSlide.Value = Math.Round(100 * Math.Max(0, Math.Min(1, 1 - (e.GetPosition(volumeSlide).Y - 6) / h)));
        }

        /// <summary>The mouse was released, or something took it away. The last value is already on its way.</summary>
        void StopVolume()
        {
            pull = null; sliding = false; volumeSet = -1;
            if (volume.Content != volumeIcon) volume.Content = volumeIcon;
            if (volume.IsMouseCaptured) volume.ReleaseMouseCapture();
            if (volumeSlide.IsMouseCaptured) volumeSlide.ReleaseMouseCapture();
            ShowVolume(app.Spotify.Volume);
            if (CanPull) Ui.Name(volume, S.VolumeHint(app.Spotify.Volume));
        }

        void ClickVolume()
        {
            var sp = app.Spotify;
            if (!sp.IsConnected) { app.ConnectSpotify(anchor); return; }
            if (!sp.CanControl) { sp.AskControl(); return; }
            if (volumeCard.IsVisible) { CloseVolume(); return; }
            if (!CanPull) return;
            volumeCard.Visibility = Visibility.Visible; PlaceVolume(); UpdateLayout(); volumeSlide.Focus();
            var t = sp.RefreshVolumeAsync();
        }

        void CloseVolume()
        {
            if (volumeCard.Visibility != Visibility.Visible) return;
            bool back = volumeCard.IsKeyboardFocusWithin;
            volumeCard.Visibility = Visibility.Collapsed;
            if (back) volume.Focus();
        }

        /// <summary>Right under its button; shorter when the panel is.</summary>
        void PlaceVolume()
        {
            if (volumeCard.Visibility != Visibility.Visible || !volume.IsVisible) return;
            Rect r = volume.TransformToVisual(pages).TransformBounds(new Rect(0, 0, volume.ActualWidth, volume.ActualHeight));
            Canvas.SetLeft(volumeCard, r.Left); Canvas.SetTop(volumeCard, r.Bottom + 2);
            volumeCard.Height = Math.Max(60, Math.Min(132, pages.ActualHeight - r.Bottom - 2));
        }

        void Tick()
        {
            NowPlaying n = app.Media.Current;
            bool has = n != null && n.Duration.TotalSeconds >= 1;
            seekRow.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (!has || seeking) return;
            filling = true;
            seek.Maximum = n.Duration.TotalSeconds; seek.IsEnabled = n.CanSeek; seek.Value = n.PositionNow().TotalSeconds;
            elapsed.Text = Clock(n.PositionNow()); total.Text = Clock(n.Duration);
            filling = false;
        }

        static string Clock(TimeSpan t) { return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); }

        void CommitSeek()
        {
            keySeek.Stop(); dragging = false;
            if (!seeking) return;
            seeking = false;
            NowPlaying n = app.Media.Current; if (n == null || !n.CanSeek) return;
            TimeSpan to = TimeSpan.FromSeconds(seek.Value);
            n.Position = to; n.PositionAt = DateTime.UtcNow;        // show it at once, the player confirms later
            app.Media.Seek(to);
        }

        void FillPlayers()
        {
            NowPlaying n = app.Media.Current;
            string key = n == null ? "" : n.AppId; foreach (var p in app.Media.Players) key += "|" + p.Key;
            if (key == playersKey) return; playersKey = key;
            players.Children.Clear();
            if (app.Media.Players.Count < 2) return;
            players.Children.Add(Heading(S.OtherPlayers));
            var wrap = new WrapPanel(); players.Children.Add(wrap);
            foreach (var p in app.Media.Players)
            {
                string id = p.Key; bool on = n != null && n.AppId == id;
                var b = new Button { Style = Ui.Style(on ? "Main" : "Btn"), Content = p.Value, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 6) };
                b.Click += delegate { app.Media.Pin(id); };
                wrap.Children.Add(b);
            }
        }

        void FillLists()
        {
            var sp = app.Spotify; NowPlaying n = app.Media.Current;
            bool spotify = n != null && n.IsSpotify;
            bool hasId = !string.IsNullOrEmpty(app.Settings.SpotifyClientId);
            string key = sp.JumpingTo + "|" + sp.Connecting + "|" + sp.NeedsRepair + "|" + (sp.Notice == null ? "" : sp.Notice.Error.ToString()) + "|" + spotify + "|" + sp.IsConnected + "|" + hasId + "|" + app.Settings.SpotifyLater + "|" + (sp.Queue == null && sp.Loading) + "|" + (sp.Error == null ? "" : sp.Error.Error.ToString());
            if (sp.Queue != null) foreach (var q in sp.Queue) key += "|" + q.Uri;
            foreach (var h in app.Media.History) key += "|" + h.Title + (h.Art == null);
            if (key == listsKey) return; listsKey = key;
            lists.Children.Clear();

            if (spotify)
            {
                if (sp.Notice != null) lists.Children.Add(Para(S.Error(sp.Notice)));
                if (sp.Notice != null && sp.Notice.Error == SpotifyError.NeedsReconnect)
                    lists.Children.Add(Wide(S.Reconnect, delegate { app.ConnectSpotify(anchor); }));
                if (sp.Connecting) { lists.Children.Add(Para(S.Connecting)); lists.Children.Add(Wide(S.Cancel, delegate { sp.CancelConnect(); })); }
                if (sp.JumpingTo != null) lists.Children.Add(Para(S.Jumping));
                bool hidePrompt = !sp.IsConnected && app.Settings.SpotifyLater;
                if (!hidePrompt)
                {
                    lists.Children.Add(Heading(S.UpNext));
                    if (!sp.IsConnected)
                    {
                        lists.Children.Add(Para(hasId ? S.ApproveAgain : S.QueueNeeds));
                        var row = new WrapPanel();
                        var b = Wide(hasId ? S.ReconnectAgain : S.Connect, delegate { app.ConnectSpotify(anchor); }); b.Margin = new Thickness(0, 0, 8, 0);
                        var later = Quiet(S.NotNow, delegate { app.Settings.SpotifyLater = true; app.Settings.Save(); Update(); });
                        row.Children.Add(b); row.Children.Add(later);
                        lists.Children.Add(row);
                    }
                    else if (sp.NeedsRepair)
                    {
                        var err = sp.Error ?? sp.Notice;
                        lists.Children.Add(Para(err != null ? S.Error(err) : S.ApproveAgain));
                        lists.Children.Add(Wide(S.ReconnectAgain, delegate { app.ConnectSpotify(anchor); }));
                    }
                    else if (sp.Error != null) lists.Children.Add(Para(S.Error(sp.Error)));
                    else if (sp.Queue == null) lists.Children.Add(Para(S.Loading));
                    else if (sp.Queue.Count == 0) lists.Children.Add(Para(S.QueueEmpty));
                    else
                    {
                        for (int i = 0; i < sp.Queue.Count; i++) lists.Children.Add(Link(Row(sp.Queue[i].Title, sp.Queue[i].Artist, Cover(sp.Queue[i].ImageUrl)), sp.Queue[i], i));
                        lists.Children.Add(Wide(S.OpenSpotify, delegate { App.OpenUrl("spotify:"); }));
                    }
                }
            }
            if (app.Media.History.Count > 0)
            {
                lists.Children.Add(Heading(S.Recent));
                foreach (var h in app.Media.History) lists.Children.Add(Row(h.Title, h.Artist, h.Art));
            }
        }

        /// <summary>A click on a song in the queue moves the player to it.</summary>
        UIElement Link(UIElement row, QueueItem q, int position)
        {
            if (q.Uri == null || !System.Text.RegularExpressions.Regex.IsMatch(q.Uri, "^spotify:(track|episode):[0-9A-Za-z]+$")) return row;
            var b = new Button { Style = Ui.Style("Btn"), Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            Ui.Name(b, S.JumpTo + q.Title + (string.IsNullOrEmpty(q.Artist) ? "" : " – " + q.Artist));
            b.IsEnabled = app.Spotify.JumpingTo == null;
            b.Click += delegate { var t = app.Spotify.JumpAsync(q, position); };
            return b;
        }

        BitmapImage Cover(string url)
        {
            Uri u; BitmapImage b;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return null;
            if (covers.TryGetValue(url, out b)) return b;
            if (covers.Count > 100) covers.Clear();
            try
            {
                b = new BitmapImage(); b.BeginInit(); b.UriSource = u; b.DecodePixelWidth = 96; b.EndInit();
                b.DownloadFailed += delegate { covers.Remove(url); };
                covers[url] = b; return b;
            }
            catch (Exception e) { Log.Write("cover", e); return null; }
        }

        void FillSpotify()
        {
            var sp = app.Spotify;
            bool hasId = !string.IsNullOrEmpty(app.Settings.SpotifyClientId);
            string key = sp.IsConnected + "|" + sp.Connecting + "|" + sp.NeedsRepair + "|" + hasId + "|" + (sp.Error == null ? "" : sp.Error.Error.ToString()) + "|" + (sp.Notice == null ? "" : sp.Notice.Error.ToString());
            if (key == spotifyKey) return; spotifyKey = key;
            spotifyBox.Children.Clear();
            var h = Ui.Text(13, true, false); h.Text = sp.IsConnected ? S.Connected : S.Connect; h.Margin = new Thickness(0, 0, 0, 6); spotifyBox.Children.Add(h);
            if (sp.IsConnected)
            {
                if (sp.NeedsRepair)
                {
                    var err = sp.Error ?? sp.Notice;
                    spotifyBox.Children.Add(Para(err != null ? S.Error(err) : S.ApproveAgain));
                    var re = new Button { Style = Ui.Style("Main"), Content = S.ReconnectAgain, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
                    System.Windows.Automation.AutomationProperties.SetName(re, S.ReconnectAgain);
                    re.Click += delegate { app.ConnectSpotify(anchor); };
                    spotifyBox.Children.Add(re);
                }
                else if (sp.Error != null) spotifyBox.Children.Add(Para(S.Error(sp.Error)));
                spotifyBox.Children.Add(Wide(S.Disconnect, delegate { sp.Disconnect(); }));
                spotifyBox.Children.Add(SmallLink(S.ExtraLink, delegate { app.OpenExtra(anchor); }));
                return;
            }
            if (sp.Connecting) { spotifyBox.Children.Add(Para(S.Connecting)); spotifyBox.Children.Add(Wide(S.Cancel, delegate { sp.CancelConnect(); })); return; }

            var go = new Button { Style = Ui.Style("Main"), Content = hasId ? S.ReconnectAgain : S.Connect, Padding = new Thickness(12, 7, 12, 7), HorizontalAlignment = HorizontalAlignment.Left };
            System.Windows.Automation.AutomationProperties.SetName(go, hasId ? S.ReconnectAgain : S.Connect);
            go.Click += delegate { app.ConnectSpotify(anchor); };
            spotifyBox.Children.Add(go);
            if (hasId) spotifyBox.Children.Add(SmallLink(S.StartOver, delegate { app.ConnectSpotify(anchor, true); }));
        }

        static Button SmallLink(string text, Action click)
        {
            var t = Ui.Text(12, false, true); t.Text = text; t.TextDecorations = TextDecorations.Underline;
            var b = new Button { Style = Ui.Style("Btn"), Content = t, Padding = new Thickness(4, 4, 4, 4), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(b, text);
            b.Click += delegate { click(); };
            return b;
        }

        static TextBlock Heading(string text) { var t = Ui.Text(12, true, true); t.Text = text; t.Margin = new Thickness(0, 10, 0, 4); return t; }
        static TextBlock Para(string text) { var t = Ui.Text(12.5, false, false); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 18; t.Margin = new Thickness(0, 0, 0, 8); return t; }
        static Border Rule() { var b = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 10) }; b.SetResourceReference(Border.BackgroundProperty, "Line"); return b; }

        static Button Wide(string text, Action click)
        {
            var b = new Button { Style = Ui.Style("Btn"), Content = text, Padding = new Thickness(12, 7, 12, 7), HorizontalAlignment = HorizontalAlignment.Left };
            b.SetResourceReference(Control.BackgroundProperty, "Hover"); b.Click += delegate { click(); }; return b;
        }

        static Button Quiet(string text, Action click)
        {
            var b = new Button { Style = Ui.Style("Btn"), Content = text, Padding = new Thickness(10, 7, 10, 7), HorizontalAlignment = HorizontalAlignment.Left };
            b.SetResourceReference(Control.ForegroundProperty, "Fg2");
            System.Windows.Automation.AutomationProperties.SetName(b, text);
            b.Click += delegate { click(); }; return b;
        }

        static CheckBox Toggle(string text, bool on, Action<bool> changed)
        {
            var c = new CheckBox { Style = Ui.Style("Toggle"), Content = text, IsChecked = on };
            RoutedEventHandler h = delegate { changed(c.IsChecked == true); };
            c.Checked += h; c.Unchecked += h;               // not Click: a screen reader flips the switch without one
            return c;
        }

        static UIElement Row(string t, string a, ImageSource image)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 6, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var pic = Ui.Art(36, 4); Ui.SetArt(pic, image); g.Children.Add(pic);
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var one = Ui.Text(13, false, false); Ui.SetText(one, t, !S.He); s.Children.Add(one);
            if (!string.IsNullOrEmpty(a)) { var two = Ui.Text(11.5, false, true); Ui.SetText(two, a, !S.He); s.Children.Add(two); }
            Grid.SetColumn(s, 1); g.Children.Add(s);
            return g;
        }
    }
}
