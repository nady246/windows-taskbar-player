// The volume button and its slider on a real panel (off screen) against a pretend Spotify, then pictures in both languages and themes (volume-*.png).
// Moves no mouse, takes no focus, touches no running player, settings or account. Usage: VolumeShots.exe <dir>
using System; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Http; using System.Reflection; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Automation; using System.Windows.Automation.Peers; using System.Windows.Automation.Provider; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Input; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class VolumeShots
{
    const BindingFlags P = BindingFlags.Instance | BindingFlags.NonPublic;
    static int fail; static App app; static string dir; static Web web; static FlyoutWindow panel;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    static T F<T>(string n) { return (T)typeof(FlyoutWindow).GetField(n, P).GetValue(panel); }
    static void Put(string n, object v) { typeof(FlyoutWindow).GetField(n, P).SetValue(panel, v); }
    static void Call(string n, params object[] a) { typeof(FlyoutWindow).GetMethod(n, P).Invoke(panel, a); }

    sealed class Store : ITokenStore
    {
        public string Scope = "user-modify-playback-state";
        public string Load() { return "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"" + Scope + "\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}"; }
        public void Save(string j) { } public void Clear() { }
    }
    sealed class Web : HttpMessageHandler
    {
        public string Device = "{\"supports_volume\":true,\"volume_percent\":57}"; public int Slow = 15; public bool QueueDown; public List<int> Puts = new List<int>(); public HttpStatusCode PutStatus = HttpStatusCode.NoContent;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            string u = m.RequestUri.AbsoluteUri, device = Device; await Task.Delay(u.EndsWith("/me/player") ? Slow : 15);
            if (QueueDown && u.Contains("/queue")) return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("") };
            if (m.Method == HttpMethod.Put) { Puts.Add(int.Parse(u.Substring(u.IndexOf("volume_percent=") + 15))); return new HttpResponseMessage(PutStatus) { Content = new StringContent("") }; }
            string q = ""; for (int i = 0; i < 4; i++) q += (i > 0 ? "," : "") + "{\"name\":\"Song " + (i + 1) + "\",\"uri\":\"spotify:track:" + i + "\",\"artists\":[{\"name\":\"Artist\"}]}";
            string body = u.Contains("/contains") ? "[true]" : u.EndsWith("/me/player") ? "{\"device\":" + device + "}" : "{\"currently_playing\":{\"name\":\"" + app.Media.Current.Title + "\",\"uri\":\"spotify:track:x\",\"artists\":[{\"name\":\"" + app.Media.Current.Artist + "\"}]},\"queue\":[" + q + "]}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }

    [STAThread] static int Main(string[] a)
    {
        dir = a[0]; Directory.CreateDirectory(dir);
        Settings.FolderForTests = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "settings");
        app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        app.DispatcherUnhandledException += delegate(object o, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) { Ok(false, "unhandled: " + e.Exception); e.Handled = true; };
        Set(app, "Settings", new Settings()); Set(app, "Media", new MediaService(app.Dispatcher));
        app.Startup += async delegate
        {
            var guard = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(50) }; guard.Tick += delegate { Console.WriteLine("FAIL timed out"); Environment.Exit(99); }; guard.Start();
            try { await Quietly(); foreach (bool he in new[] { true, false }) { S.Use(he ? "he" : "en"); await Rules(he); foreach (bool light in new[] { false, true }) await Pictures(he, light); } } catch (Exception e) { Ok(false, e.ToString()); }
            app.Shutdown();
        };
        app.Run(); Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }

    static async Task Open(bool he, string scope = "user-modify-playback-state")
    {
        if (panel != null) panel.CloseForGood();
        web = new Web(); Set(app, "Spotify", new SpotifyService(new SpotifyClient(new Store { Scope = scope }, web, delegate { return DateTime.UtcNow; })) { VolumePause = 40, VolumeSettle = 0 });
        app.Spotify.Changed += (Action)Delegate.CreateDelegate(typeof(Action), app, typeof(App).GetMethod("Refresh", P));
        Set(app.Media, "Current", new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = he ? "שיר עם שם ארוך למדי" : "A song with quite a long name", Artist = he ? "זמר, זמרת אחרת" : "An Artist, Another Artist", Playing = true, CanToggle = true, CanNext = true, CanPrevious = true, CanSeek = true, Duration = TimeSpan.FromMinutes(3), PositionAt = DateTime.UtcNow });
        panel = new FlyoutWindow(app) { ShowActivated = false }; Put("mouseY", (Func<MouseEventArgs, double>)delegate { return y; }); typeof(App).GetField("flyout", P).SetValue(app, panel); panel.Show(); panel.Update();
        await app.Spotify.RefreshVolumeAsync(); await app.Spotify.RefreshAsync(); await Task.Delay(60); panel.UpdateLayout();
    }

    static Rect On(FrameworkElement e) { return e.TransformToVisual(panel).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight)); }
    static double Px(FrameworkElement e, double x) { return e.PointToScreen(new Point(x, 0)).X; }
    static void Click() { F<Button>("volume").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    static void Esc() { panel.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(panel), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); }

    static async Task Rules(bool he)
    {
        string l = he ? "he: " : "en: "; await Open(he);
        var b = F<Button>("volume"); var heart = F<Button>("add"); var card = F<Border>("volumeCard"); var slide = F<Slider>("volumeSlide");
        Ok(b.IsVisible && b.IsEnabled && (b.ToolTip as string) == S.VolumeHint(57) && AutomationProperties.GetName(b) == S.VolumeHint(57), l + "button shows 57%: " + b.ToolTip);
        double heartRight = Math.Max(Px(heart, 0), Px(heart, heart.ActualWidth)), volumeLeft = Math.Min(Px(b, 0), Px(b, b.ActualWidth));
        Ok(Math.Abs(heartRight - volumeLeft) <= 1 && Math.Abs(On(heart).Top - On(b).Top) < 0.6 && b.ActualWidth == heart.ActualWidth && b.ActualHeight == heart.ActualHeight, l + "right of the heart on the screen, same row, same size");

        double w0 = panel.ActualWidth, h0 = panel.ActualHeight; Click(); await Task.Delay(60); panel.UpdateLayout();
        Ok(card.IsVisible && slide.Value == 57 && F<TextBlock>("volumePercent").Text == "57%", l + "a click opens the slider at 57%");
        Rect c = On(card), r = On(b); Ok(Math.Abs(c.Left - r.Left) < 0.6 && c.Top > r.Bottom && c.Top < r.Bottom + 4 && c.Bottom <= panel.ActualHeight - 15 && slide.ActualHeight > 60, l + "slider under the button, inside the panel: " + c);
        Ok(panel.ActualWidth == w0 && panel.ActualHeight == h0, l + "the panel keeps its size");
        var range = (IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(slide).GetPattern(PatternInterface.RangeValue); range.SetValue(30); await Task.Delay(150);
        Ok(web.Puts.Count == 1 && web.Puts[0] == 30 && app.Spotify.Volume == 30 && (b.ToolTip as string) == S.VolumeHint(30), l + "keyboard or screen reader on the slider: sent once");
        Slider.IncreaseSmall.Execute(null, slide); await Task.Delay(120); Ok(app.Spotify.Volume == 32, l + "arrow up: 2 percent louder (" + app.Spotify.Volume + ")");
        Esc(); Ok(!card.IsVisible && panel.IsVisible, l + "Esc closes only the slider"); Click(); Ok(card.IsVisible, l + "opens again"); Click(); Ok(!card.IsVisible, l + "a second click closes it");
        Click(); panel.ShowPage(true); Ok(!card.IsVisible, l + "the settings close it"); panel.ShowPage(false); panel.UpdateLayout();
        Click(); web.Device = "null"; await app.Spotify.RefreshVolumeAsync(); await app.Spotify.RefreshVolumeAsync(); Ok(!card.IsVisible && !b.IsEnabled && (b.ToolTip as string) == S.VolumeNoDevice, l + "no device: slider closed, button says why");
        web.Device = "{\"supports_volume\":false,\"volume_percent\":100}"; await app.Spotify.RefreshVolumeAsync(); Ok(!b.IsEnabled && (b.ToolTip as string) == S.VolumeUnsupported && ToolTipService.GetShowOnDisabled(b), l + "a phone: button says why");
        web.Device = "{\"supports_volume\":true,\"volume_percent\":50}"; await app.Spotify.RefreshVolumeAsync(); Ok(b.IsEnabled, l + "back");

        // a drag, without the mouse
        web.Puts.Clear(); Put("pullable", true); Put("volumeSet", -1); Put("pull", new VolumeDrag(500, 50));
        Call("PullTo", 502.0); Ok(b.Content == F<FrameworkElement>("volumeIcon"), l + "drag: 2 units, still the drawing");
        for (int y = 496; y >= 476; y--) { Call("PullTo", (double)y); if (y == 486) panel.Update(); await Task.Delay(4); }
        Ok(b.Content == F<TextBlock>("volumeNumber") && F<TextBlock>("volumeNumber").Text == "70" && app.Spotify.Volume == 70, l + "drag: the number follows, also when the panel is redrawn on the way");
        Call("StopVolume"); await Task.Delay(200); Ok(b.Content == F<FrameworkElement>("volumeIcon") && web.Puts[web.Puts.Count - 1] == 70 && web.Puts.Count < 12, l + "drag over: the drawing is back, 70 arrived, " + web.Puts.Count + " requests");
        web.PutStatus = HttpStatusCode.Forbidden; Put("pull", new VolumeDrag(500, 70)); Call("PullTo", 480.0); await Task.Delay(150);
        Ok(F<VolumeDrag>("pull") == null && app.Spotify.Volume == 70 && (b.ToolTip as string) == S.VolumeHint(70) && b.Content == F<FrameworkElement>("volumeIcon"), l + "drag refused: lets go, back to 70");

        await Open(he, "x"); b = F<Button>("volume"); Ok(b.IsEnabled, l + "older connection: enabled"); Click(); Ok(app.Spotify.Notice != null && app.Spotify.Notice.Error == SpotifyError.NeedsReconnect && !F<Border>("volumeCard").IsVisible, l + "older connection: a click asks for approval");
    }

    // ---- the real handlers, with mouse events made up for this window only: the real mouse and keyboard are not touched ----

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] k);
    static void Btn(bool down) { var k = new byte[256]; if (down) k[1] = 0x80; SetKeyboardState(k); }   // this thread's own table only
    static void Ev(UIElement e, RoutedEvent r, bool btn) { MouseEventArgs a = btn ? new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) : new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount); a.RoutedEvent = r; e.RaiseEvent(a); last = a; }
    static MouseEventArgs last; static double cx = 100, cy = 100;
    // a raw mouse report as Windows would hand it to WPF, for this window only
    static void Raw(int actions)
    {
        var asm = typeof(InputManager).Assembly; var act = asm.GetType("System.Windows.Input.RawMouseActions"); var src = PresentationSource.FromVisual(panel); double k = VisualTreeHelper.GetDpi(panel).DpiScaleX;
        var rep = Activator.CreateInstance(asm.GetType("System.Windows.Input.RawMouseInputReport"), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { InputMode.Foreground, Environment.TickCount, src, Enum.ToObject(act, actions), (int)Math.Round(cx * k), (int)Math.Round(cy * k), 0, IntPtr.Zero }, null);
        var ea = (InputEventArgs)Activator.CreateInstance(asm.GetType("System.Windows.Input.InputReportEventArgs"), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { Mouse.PrimaryDevice, rep }, null);
        ea.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);
        InputManager.Current.ProcessInput(ea);
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct PT { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
    static void At() { PT p; GetCursorPos(out p); var o = panel.PointFromScreen(new Point(p.X, p.Y)); cx = o.X; cy = o.Y; }
    static void Down(UIElement e) { At(); Btn(false); Raw(2 | 16); Btn(true); Ev(e, Mouse.PreviewMouseDownEvent, true); if (!last.Handled) Ev(e, Mouse.MouseDownEvent, true); }
    static void Over(UIElement e) { At(); Btn(false); Raw(2 | 16); Btn(true); Ev(e, UIElement.PreviewMouseLeftButtonDownEvent, true); if (!last.Handled) Ev(e, Mouse.MouseDownEvent, true); }
    static void Move(UIElement e) { Ev(e, Mouse.PreviewMouseMoveEvent, false); }   // over the button: stays pressed
    static void Up(UIElement e) { Btn(false); Ev(e, Mouse.PreviewMouseUpEvent, true); if (!last.Handled) Ev(e, Mouse.MouseUpEvent, true); }
    static double y = 500; static void Shift(double up) { y -= up; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct LII { public int Size, Time; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII i);
    static int Touched() { var i = new LII { Size = 8 }; GetLastInputInfo(ref i); return i.Time; }

    /// <summary>WPF still looks at the real pointer to decide what is pressed: when somebody used the computer meanwhile, a failure is tried again.</summary>
    static async Task Quietly()
    {
        for (int i = 1; ; i++)
        {
            int f = fail, t = Touched(); try { await Events(); } catch (Exception e) { Ok(false, e.ToString()); }
            if (fail == f || i == 4 || t == Touched()) return;
            fail = f; Console.WriteLine("(somebody used the computer during this, again)");
        }
    }

    static async Task Events()
    {
        await Open(false); var b = F<Button>("volume"); var card = F<Border>("volumeCard"); var icon = F<FrameworkElement>("volumeIcon"); int clicks = 0; b.Click += delegate { clicks++; };
        Down(b); Ok(b.IsMouseCaptured && F<VolumeDrag>("pull") != null, "mouse: the button is held"); Up(b); Ok(clicks == 1 && card.IsVisible && !b.IsPressed && !b.IsMouseCaptured, "mouse: a plain click is one click");
        Over(b); Up(b); Ok(clicks == 2 && !card.IsVisible, "mouse: the second one closes"); await Task.Delay(80);
        Down(b); Move(b); Shift(24); Move(b); Ok(app.Spotify.Volume == 77 && b.Content == F<TextBlock>("volumeNumber"), "mouse: 20 up after the slack is 20 percent (" + app.Spotify.Volume + ")");
        Up(b); Ok(clicks == 2 && !card.IsVisible && !b.IsPressed && !b.IsMouseCaptured && b.Content == icon, "mouse: a drag is not a click"); await Task.Delay(200);
        Down(b); Up(b); Ok(clicks == 3 && card.IsVisible, "mouse: a click after a drag works"); Over(b); Up(b); await Task.Delay(100);
        web.PutStatus = HttpStatusCode.Forbidden; Down(b); Shift(24); Move(b); await Task.Delay(200); int before = clicks; Up(b); Ok(clicks == before && !card.IsVisible && app.Spotify.Volume == 57 && b.Content == icon, "mouse: refused while held, letting go is not a click (" + (clicks - before) + " " + card.IsVisible + " " + app.Spotify.Volume + " " + (b.Content == icon) + ")");

        await Open(false, "x"); b = F<Button>("volume"); clicks = 0; b.Click += delegate { clicks++; }; Down(b); Shift(24); Move(b); Up(b); Ok(clicks == 0 && app.Spotify.Notice == null && !b.IsPressed, "mouse: older connection, a drag does nothing"); Down(b); Up(b); Ok(clicks == 1 && app.Spotify.Notice != null, "mouse: older connection, a click asks");

        await Open(false); b = F<Button>("volume"); web.Device = "{\"supports_volume\":true,\"volume_percent\":10}"; Task look = app.Spotify.RefreshVolumeAsync(); Down(b); await look; Shift(4); Move(b); await Task.Delay(120); Ok(web.Puts.Count == 0 && app.Spotify.Volume == 10, "mouse: made quieter in Spotify meanwhile, the drag begins there and sends nothing yet"); Shift(3); Move(b); Up(b); await Task.Delay(150); Ok(web.Puts.Count == 1 && web.Puts[0] == 13, "mouse: and goes on from there (" + string.Join(",", web.Puts) + ")");

        const string ten = "{\"supports_volume\":true,\"volume_percent\":10}";
        await Open(false); b = F<Button>("volume"); web.Device = ten; web.Slow = 150; look = app.Spotify.RefreshVolumeAsync(); Down(b); Shift(8); Move(b); Shift(6); Move(b); Ok(web.Puts.Count == 0, "mouse: the drag waits for the real volume"); await look; await Task.Delay(150); Ok(app.Spotify.Volume == 20 && b.Content == F<TextBlock>("volumeNumber"), "mouse: then begins there, with the way moved so far (" + app.Spotify.Volume + ")"); Up(b); await Task.Delay(120); Ok(web.Puts.Count > 0 && web.Puts.TrueForAll(delegate(int v) { return v < 25; }), "mouse: and nothing loud was sent (" + string.Join(",", web.Puts) + ")");
        await Open(false); b = F<Button>("volume"); web.Slow = 1500; look = app.Spotify.RefreshVolumeAsync(); Down(b); Shift(14); Move(b); await Task.Delay(550); Ok(app.Spotify.Volume == 67, "mouse: no answer, begins anyway after a moment (" + app.Spotify.Volume + ")"); Up(b);
        await Open(false); b = F<Button>("volume"); clicks = 0; b.Click += delegate { clicks++; }; web.Slow = 300; look = app.Spotify.RefreshVolumeAsync(); Down(b); Shift(14); Move(b); Up(b); Ok(clicks == 0 && app.Spotify.Volume == 67, "mouse: a drag shorter than the wait counts, and is not a click (" + clicks + ", " + app.Spotify.Volume + ")"); await look;

        await Open(false); web.Slow = 3000; web.QueueDown = true; app.Media.Current.Title = "Another"; typeof(App).GetMethod("LookNow", P).Invoke(app, null); await Task.Delay(900); var again = (System.Windows.Threading.DispatcherTimer)typeof(App).GetField("spotifyDelay", P).GetValue(app); Ok(again.IsEnabled, "a slow volume doesn't hold back asking for the queue again"); again.Stop();

        await Open(false); b = F<Button>("volume"); card = F<Border>("volumeCard"); var s = F<Slider>("volumeSlide"); Down(b); Up(b); await Task.Delay(60); Over(s); Ok(s.IsMouseCaptured, "mouse: the slider is held"); Move(s); Up(s); Ok(!s.IsMouseCaptured && !F<bool>("sliding") && card.IsVisible, "mouse: the slider lets go and stays"); Ev(F<Button>("toggle"), Mouse.PreviewMouseDownEvent, true); Ok(!card.IsVisible, "mouse: a press elsewhere closes it"); await Task.Delay(200);      // the slider may have sent something
        Down(b); web.Device = "null"; await app.Spotify.RefreshVolumeAsync(); await Task.Delay(50); Ok(!b.IsEnabled && !b.IsMouseCaptured && F<VolumeDrag>("pull") == null, "mouse: switched off while held, lets go (" + b.IsEnabled + " " + b.IsMouseCaptured + " " + (F<VolumeDrag>("pull") == null) + ")"); Up(b);
        web.Device = "{\"supports_volume\":true,\"volume_percent\":20}"; ((UIElement)VisualTreeHelper.GetParent(b)).RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent }); await Task.Delay(120); Ok(b.IsEnabled && app.Spotify.Volume == 20, "mouse: pointing at it while it is off asks again");

        var settled = typeof(App).GetMethod("VolumeSettled", P); web.Device = "null"; await app.Spotify.RefreshVolumeAsync(); var n = app.Media.Current;
        Ok(!(bool)settled.Invoke(app, new object[] { n }), "asks again while the panel is open, a song plays and there is no volume"); n.Playing = false; Ok((bool)settled.Invoke(app, new object[] { n }), "not while paused"); n.Playing = true; panel.Hide(); Ok((bool)settled.Invoke(app, new object[] { n }), "not with the panel closed");
    }

    static SolidColorBrush B(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }
    static void Save(string name, double scale)
    {
        double w = panel.ActualWidth, h = Math.Min(330, panel.ActualHeight); var root = (Visual)VisualTreeHelper.GetChild(panel, 0);
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle((Brush)app.Resources["Bg"], null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h)); }
        var t = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); t.Render(v);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(t)); using (var f = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(f);
    }

    static async Task Pictures(bool he, bool light)
    {
        var r = app.Resources;
        r["Fg"] = light ? B(26, 26, 26) : B(255, 255, 255); r["Fg2"] = light ? B(92, 92, 92) : B(200, 200, 200); r["Bg"] = light ? B(243, 243, 243) : B(36, 36, 36); r["Card"] = light ? B(251, 251, 251) : B(45, 45, 45); r["Line"] = light ? B(205, 205, 205) : B(84, 84, 84);
        r["Heart"] = light ? B(200, 24, 66) : B(255, 92, 122);
        await Open(he); string n = "volume-" + (he ? "he" : "en") + (light ? "-light" : "-dark");
        foreach (double s in new[] { 1.0, 1.75 }) Save(n + "-closed-" + s, s);
        Click(); await Task.Delay(80); panel.UpdateLayout(); foreach (double s in new[] { 1.0, 1.75 }) Save(n + "-open-" + s, s);
    }
}
