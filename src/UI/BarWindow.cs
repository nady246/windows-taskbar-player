using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace TaskbarPlayer
{
    /// <summary>The player on the taskbar. Transparent, never takes focus, can't be moved.</summary>
    public sealed class BarWindow : Window
    {
        public readonly IntPtr Handle;
        public TaskbarState State { get; private set; }

        readonly App app;
        readonly Border back, art;
        readonly Canvas artHost;
        readonly AppBadge badge;
        readonly TextBlock title, artist;
        readonly StackPanel texts;
        readonly Button open, add, toggle, next, close;
        readonly Grid root;
        double height, artSize = 32;
        int entered, pressed;

        public BarWindow(App app)
        {
            this.app = app;
            Title = "TASKBAR PLAYER"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000; Width = 40; Height = 40;
            FlowDirection = FlowDirection.LeftToRight; UseLayoutRounding = true; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            back = new Border { CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 4, 0, 4) };
            back.SetResourceReference(Border.BackgroundProperty, "Clear");
            art = Ui.Art(32, 4);
            badge = new AppBadge { Visibility = Visibility.Collapsed };
            artHost = new Canvas { Width = 32, Height = 32, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            artHost.Children.Add(art); artHost.Children.Add(badge);
            title = Ui.Text(12, true, false); artist = Ui.Text(11, false, true);
            texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
            texts.Children.Add(title); texts.Children.Add(artist);

            var face = new Grid();
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); face.ColumnDefinitions.Add(new ColumnDefinition());
            face.Children.Add(artHost); Grid.SetColumn(texts, 1); face.Children.Add(texts);
            open = new Button { Style = Ui.Style("Btn"), Content = face, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            open.Click += delegate { app.ToggleFlyout(this, false); };

            add = Ui.Icon(Ui.Heart, S.AddLiked, 28, 32, delegate { app.Like(this); });
            toggle = Ui.Icon(Ui.Pause, S.Pause, 30, 32, delegate { app.Media.Toggle(); });
            next = Ui.Icon(Ui.Next, S.Next, 30, 32, delegate { app.Media.Next(); });
            close = Ui.Icon(Ui.Close, S.CloseApp, 18, 32, delegate { if (pressed - entered > 250) app.Quit(); });     // a tap can't hit the X before it is seen
            close.FontSize = 8; close.Opacity = 0; close.IsHitTestVisible = false;
            close.PreviewMouseLeftButtonDown += delegate { pressed = Environment.TickCount; };
            open.Focusable = add.Focusable = toggle.Focusable = next.Focusable = close.Focusable = false;

            root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition());
            UIElement[] right = { add, toggle, next, close };
            for (int i = 0; i < right.Length; i++) { root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetColumn(right[i], i + 1); }
            Grid.SetColumnSpan(back, 5);
            root.Children.Add(back); root.Children.Add(open); foreach (UIElement e in right) root.Children.Add(e);
            Content = root;

            MouseEnter += delegate { back.SetResourceReference(Border.BackgroundProperty, "Hover"); close.Opacity = 1; close.IsHitTestVisible = true; entered = Environment.TickCount; };
            MouseLeave += delegate { back.SetResourceReference(Border.BackgroundProperty, "Clear"); close.Opacity = 0; close.IsHitTestVisible = false; };
            MouseRightButtonUp += delegate { app.ToggleFlyout(this, true); };

            var helper = new WindowInteropHelper(this);
            Handle = helper.EnsureHandle();
            long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
            HwndSource.FromHwnd(Handle).AddHook(Hook);
            players.Add(Handle); IntPtr mine = Handle; Closed += delegate { players.Remove(mine); }; Closing += delegate { badge.Release(); };
            if (guard == IntPtr.Zero) guard = Native.SetWindowsHookEx(Native.WH_CBT, Guard, IntPtr.Zero, Native.GetCurrentThreadId());
        }

        // On a move to a screen with another scale WPF activates the window whatever its style says, which would take the keyboard from
        // the user's program and close the panel. Windows asks this hook first.
        static readonly HashSet<IntPtr> players = new HashSet<IntPtr>();
        static readonly Native.HookProc Guard = delegate(int code, IntPtr w, IntPtr l)
        {
            return code == Native.HCBT_ACTIVATE && players.Contains(w) ? new IntPtr(1) : Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        static IntPtr guard;

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x21) { handled = true; return new IntPtr(3); }      // WM_MOUSEACTIVATE: MA_NOACTIVATE
            return IntPtr.Zero;
        }

        public void Apply(TaskbarState s, bool wanted)
        {
            State = s;
            if (!wanted || !s.Visible) { if (IsVisible) Hide(); return; }
            RectI r = s.Placement.Rect;
            double scale = s.Scale > 0 ? s.Scale : 1.0;
            double h = r.Height / scale;
            BarMode m = s.Placement.Mode;
            double a = Math.Max(16, Math.Min(m == BarMode.Mini ? 32 : 40, h - 16));
            if (h != height || a != artSize)
            {
                height = h; artSize = a;
                double b = Math.Max(20, Math.Min(36, h - 14));
                add.Height = toggle.Height = next.Height = close.Height = open.Height = b + 6;
                artist.Visibility = h < 36 ? Visibility.Collapsed : Visibility.Visible;     // one line on a small taskbar
            }
            texts.Visibility = close.Visibility = m == BarMode.Full ? Visibility.Visible : Visibility.Collapsed;
            toggle.Visibility = next.Visibility = m == BarMode.Mini ? Visibility.Collapsed : Visibility.Visible;
            Update();
            if (!IsVisible) Show();
            for (int i = 0; i < 2; i++)               // the first move may change the DPI, which resizes the window
            {
                RectI real; Native.GetWindowRect(Handle, out real);
                if (!real.Same(r)) Move(r);
            }
        }

        void Move(RectI r) { Native.SetWindowPos(Handle, Native.TOPMOST, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER); }

        public void Update()
        {
            NowPlaying n = app.Media.Current;
            BarMode mode = State != null ? State.Placement.Mode : (texts.Visibility == Visibility.Visible ? BarMode.Full : BarMode.Compact);
            double scale = State != null && State.Scale > 0 ? State.Scale : 1.0;
            double barW = State != null ? State.Placement.Rect.Width / scale : (ActualWidth > 0 ? ActualWidth : Width);
            double barH = height > 0 ? height : (ActualHeight > 0 ? ActualHeight : Height);
            bool full = mode == BarMode.Full;
            Ui.SetArt(art, n == null ? null : n.Art);
            BadgeLayout bl = n != null ? Layout.Badge(true, mode, barW, barH, artSize) : new BadgeLayout { Cover = artSize, TotalWidth = artSize, TotalHeight = artSize };
            artHost.Width = bl.TotalWidth; artHost.Height = artSize;
            double up = (artSize - bl.Cover) * 0.5;                  // a bigger cover may stick out of the button; a taller host would be clipped
            art.Width = art.Height = bl.Cover; ((TextBlock)art.Child).FontSize = bl.Cover * 0.45; Canvas.SetLeft(art, bl.CoverX); Canvas.SetTop(art, up);
            artHost.Margin = mode == BarMode.Mini
                ? new Thickness(Math.Max(0, (barW - bl.TotalWidth) * 0.5), 0, 0, 0)
                : new Thickness(4, 0, bl.Show ? 0 : 4, 0);
            if (bl.Show)
            {
                badge.Configure(bl.Size, bl.Inner, bl.Icon);
                Canvas.SetLeft(badge, bl.X); Canvas.SetTop(badge, up + bl.Y);
                badge.Visibility = Visibility.Visible;
                badge.Set(n.Icon, n.IsSpotify, n.Playing, n.Key, Tint.Of(n.Art));
            }
            else
            {
                badge.Visibility = Visibility.Collapsed;
                badge.Set(null, false, false, null, null);
            }
            Ui.SetText(title, n == null ? S.Nothing : n.Title, true);
            Ui.SetText(artist, n == null ? "" : (n.Artist.Length > 0 ? n.Artist : n.AppName), true);
            artist.Visibility = barH >= 36 && artist.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Ui.Name(open, n == null ? S.Open : n.Title + (n.Artist.Length > 0 ? " – " + n.Artist : ""));
            bool playing = n != null && n.Playing;
            toggle.Content = playing ? Ui.Pause : Ui.Play; Ui.Name(toggle, playing ? S.Pause : S.Play);
            toggle.IsEnabled = n != null && n.CanToggle; next.IsEnabled = n != null && n.CanNext;
            add.Visibility = full && n != null && n.IsSpotify ? Visibility.Visible : Visibility.Collapsed;
            Ui.Like(add, app.Spotify.IsLiked(n));
        }
    }
}
