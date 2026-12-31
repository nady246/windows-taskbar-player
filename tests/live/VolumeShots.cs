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
        public string Device = "{\"supports_volume\":true,\"volume_percent\":57}"; public List<int> Puts = new List<int>(); public HttpStatusCode PutStatus = HttpStatusCode.NoContent;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            string u = m.RequestUri.AbsoluteUri; await Task.Delay(15);
            if (m.Method == HttpMethod.Put) { Puts.Add(int.Parse(u.Substring(u.IndexOf("volume_percent=") + 15))); return new HttpResponseMessage(PutStatus) { Content = new StringContent("") }; }
            string q = ""; for (int i = 0; i < 4; i++) q += (i > 0 ? "," : "") + "{\"name\":\"Song " + (i + 1) + "\",\"uri\":\"spotify:track:" + i + "\",\"artists\":[{\"name\":\"Artist\"}]}";
            string body = u.Contains("/contains") ? "[true]" : u.EndsWith("/me/player") ? "{\"device\":" + Device + "}" : "{\"currently_playing\":{\"name\":\"" + app.Media.Current.Title + "\",\"uri\":\"spotify:track:x\",\"artists\":[{\"name\":\"" + app.Media.Current.Artist + "\"}]},\"queue\":[" + q + "]}";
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
            try { foreach (bool he in new[] { true, false }) { S.Use(he ? "he" : "en"); await Rules(he); foreach (bool light in new[] { false, true }) await Pictures(he, light); } } catch (Exception e) { Ok(false, e.ToString()); }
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
        panel = new FlyoutWindow(app) { ShowActivated = false }; typeof(App).GetField("flyout", P).SetValue(app, panel); panel.Show(); panel.Update();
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
