using System;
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
        readonly TextBlock title, artist;
        readonly StackPanel texts;
        readonly Button open, add, toggle, next, close;
        readonly Grid root;
        double height;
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
            art = Ui.Art(32, 4); art.Margin = new Thickness(4, 0, 4, 0);
            title = Ui.Text(12, true, false); artist = Ui.Text(11, false, true);
            texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
            texts.Children.Add(title); texts.Children.Add(artist);

            var face = new Grid();
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); face.ColumnDefinitions.Add(new ColumnDefinition());
            face.Children.Add(art); Grid.SetColumn(texts, 1); face.Children.Add(texts);
            open = new Button { Style = Ui.Style("Btn"), Content = face, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            open.Click += delegate { app.ToggleFlyout(this, false); };

            add = Ui.Icon(Ui.Add, S.AddLiked, 28, 32, delegate { app.Like(this); });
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
        }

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
            double h = r.Height / s.Scale;
            if (h != height)
            {
                height = h;
                double a = Math.Max(16, Math.Min(40, h - 16)), b = Math.Max(20, Math.Min(36, h - 14));
                art.Width = art.Height = a; ((TextBlock)art.Child).FontSize = a * 0.45;
                add.Height = toggle.Height = next.Height = close.Height = open.Height = b + 6;
                artist.Visibility = h < 36 ? Visibility.Collapsed : Visibility.Visible;     // one line on a small taskbar
            }
            BarMode m = s.Placement.Mode;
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
            bool full = State != null && State.Placement.Mode == BarMode.Full;
            Ui.SetArt(art, n == null ? null : n.Art);
            Ui.SetText(title, n == null ? S.Nothing : n.Title, true);
            Ui.SetText(artist, n == null ? "" : (n.Artist.Length > 0 ? n.Artist : n.AppName), true);
            artist.Visibility = height >= 36 && artist.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Ui.Name(open, n == null ? S.Open : n.Title + (n.Artist.Length > 0 ? " – " + n.Artist : ""));
            bool playing = n != null && n.Playing;
            toggle.Content = playing ? Ui.Pause : Ui.Play; Ui.Name(toggle, playing ? S.Pause : S.Play);
            toggle.IsEnabled = n != null && n.CanToggle; next.IsEnabled = n != null && n.CanNext;
            add.Visibility = full && n != null && n.IsSpotify ? Visibility.Visible : Visibility.Collapsed;
            bool liked = app.Spotify.IsSaved(n);
            add.Content = liked ? Ui.Check : Ui.Add; Ui.Name(add, liked ? S.InLiked : S.AddLiked);
        }
    }
}
