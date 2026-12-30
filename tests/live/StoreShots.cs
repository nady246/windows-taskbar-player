// The Store pictures, from the real windows with made-up songs. Usage: StoreShots.exe <dir> <picture with the old covers and Start: store/screenshots of 1.0>
using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Http; using System.Reflection; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Automation; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class StoreShots
{
    const BindingFlags P = BindingFlags.Instance | BindingFlags.NonPublic; static App app; static string dir; static BitmapSource old;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    static object Field(object o, string n) { return o.GetType().GetField(n, P).GetValue(o); }
    static BitmapSource Crop(int x, int y, int w, int h) { var c = new CroppedBitmap(old, new Int32Rect(x, y, w, h)); c.Freeze(); return c; }
    static BitmapImage Png(BitmapSource s) { var m = new MemoryStream(); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(s)); e.Save(m); m.Position = 0; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = m; b.EndInit(); b.Freeze(); return b; }
    sealed class Store : ITokenStore
    {
        public string Load() { return "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-read-playback-state user-library-read user-library-modify user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}"; }
        public void Save(string j) { } public void Clear() { }
    }

    /// <summary>A pretend Spotify with a queue of made-up songs.</summary>
    sealed class Web : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            Func<string, string, string, string> item = delegate(string t, string a, string id) { return "{\"name\":\"" + t + "\",\"uri\":\"spotify:track:" + id + "\",\"album\":{\"images\":[{\"url\":\"https://x.invalid/" + id + "\",\"height\":64,\"width\":64}]},\"artists\":[{\"name\":\"" + a + "\"}]}"; };
            string body = m.RequestUri.AbsoluteUri.Contains("/contains") ? "[true]" : "{\"currently_playing\":" + item(Title, Artist, "now") + ",\"queue\":[" + item("Blue Hour", "North Window", "moon") + "," + item("Paper Lanterns", "The Slow Tide", "lamps") + "]}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }
    const string Title = "ערב על החוף", Artist = "מיכל והגלים";

    [STAThread] static int Main(string[] a)
    {
        dir = a[0]; Directory.CreateDirectory(dir); var f = new PngBitmapDecoder(new MemoryStream(File.ReadAllBytes(a[1])), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]; old = f;
        Settings.FolderForTests = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "settings"); int code = 1;
        app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        typeof(App).Assembly.GetType("TaskbarPlayer.AppBadge").GetField("Spin").SetValue(null, true);
        app.Startup += async delegate { try { foreach (string l in new[] { "en", "he" }) { await One(l, false); await One(l, true); } code = 0; Console.WriteLine("ALL OK"); } catch (Exception e) { Console.WriteLine("FAIL " + e); } app.Shutdown(); };
        app.Run(); return code;
    }

    static BitmapSource Draw(Visual e, double w, double h, Brush back)
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { Vector at = VisualTreeHelper.GetOffset(e); d.DrawRectangle(back, null, new Rect(0, 0, w + 1, h + 1)); d.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(at.X, at.Y, w, h) }, null, new Rect(0, 0, w, h)); }
        var t = new RenderTargetBitmap((int)Math.Round(w * 1.75), (int)Math.Round(h * 1.75), 168, 168, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
    }

    static async Task One(string lang, bool settings)
    {
        S.Use(lang); bool he = lang == "he"; Set(app, "Settings", new Settings { AllMonitors = true, Language = lang }); Set(app, "Media", new MediaService(app.Dispatcher));
        var sp = new SpotifyService(new SpotifyClient(settings ? (ITokenStore)new None() : new Store(), new Web(), delegate { return DateTime.UtcNow; })); Set(app, "Spotify", sp);
        Set(app.Media, "Current", new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = Title, Artist = Artist, Art = Crop(47, 464, 133, 133), Playing = true, CanToggle = true, CanNext = true, CanPrevious = true, CanSeek = true, Position = TimeSpan.FromSeconds(74), Duration = TimeSpan.FromSeconds(200), PositionAt = DateTime.UtcNow });
        var panel = new FlyoutWindow(app) { ShowActivated = false }; typeof(App).GetField("flyout", P).SetValue(app, panel);
        var covers = (Dictionary<string, BitmapImage>)Field(panel, "covers"); covers["https://x.invalid/moon"] = Png(Crop(47, 808, 63, 63)); covers["https://x.invalid/lamps"] = Png(Crop(47, 881, 63, 63));
        panel.Show(); panel.Left = -9000; if (settings) typeof(FlyoutWindow).GetMethod("ShowPage", P | BindingFlags.Public).Invoke(panel, new object[] { true });
        var bar = new BarWindow(app); double k = GetDpiForWindow(bar.Handle) / 96.0; bar.Apply(new TaskbarState { Primary = true, Scale = k, Placement = new Placement { Mode = BarMode.Full, Rect = new RectI(-20000, -20000, -20000 + (int)Math.Round(300 * k), -20000 + (int)Math.Round(48 * k)) } }, true);
        if (!settings) await sp.RefreshAsync(); await Task.Delay(400); ((Control)Field(panel, "startup")).IsEnabled = true;      // as in the installed app
        bar.Update(); panel.Update(); await Task.Delay(500); panel.UpdateLayout(); bar.UpdateLayout();
        double h = panel.ActualHeight; var pp = Draw(panel, panel.ActualWidth, h, (Brush)app.Resources["Bg"]); var strip = new SolidColorBrush(Color.FromRgb(73, 79, 86)); var bb = Draw((Visual)bar.Content, 300, 48, strip);
        var v = new DrawingVisual(); using (var d = v.RenderOpen())
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.7) }; g.GradientStops.Add(new GradientStop(Color.FromRgb(42, 32, 92), 0)); g.GradientStops.Add(new GradientStop(Color.FromRgb(31, 57, 112), 0.55)); g.GradientStops.Add(new GradientStop(Color.FromRgb(23, 66, 104), 1)); d.DrawRectangle(g, null, new Rect(0, 0, 1920, 1080));
            var text = new FormattedText(settings ? (he ? "הגדרות פשוטות" : "Simple settings") : (he ? "מה מתנגן, ישר בשורת המשימות" : "What is playing, on your taskbar"), System.Globalization.CultureInfo.InvariantCulture, he ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 64, Brushes.White, 1.0); d.DrawText(text, new Point(he ? 1840 : 780, 304));
            d.DrawRectangle(strip, null, new Rect(0, 996, 1920, 84)); d.DrawRectangle(new SolidColorBrush(Color.FromRgb(98, 103, 110)), null, new Rect(0, 996, 1920, 1)); d.DrawImage(Crop(600, 997, 400, 83), new Rect(600, 997, 400, 83)); d.DrawImage(bb, new Rect(70, 996, bb.PixelWidth, bb.PixelHeight));
            var r = new Rect(21, 975 - pp.PixelHeight, pp.PixelWidth, pp.PixelHeight); for (int i = 24; i > 0; i -= 2) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(9, 0, 0, 0)), null, new Rect(r.X - i, r.Y - i + 6, r.Width + 2 * i, r.Height + 2 * i), 14 + i, 14 + i);
            d.PushClip(new RectangleGeometry(r, 14, 14)); d.DrawImage(pp, r); d.Pop();
        }
        var t = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32); t.Render(v); var o = new FormatConvertedBitmap(t, PixelFormats.Bgr24, null, 0);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(o)); using (var s = File.Create(Path.Combine(dir, (settings ? "2_settings_" : "1_panel_") + lang + ".png"))) enc.Save(s); Console.WriteLine((settings ? "settings " : "panel ") + lang + " " + h); bar.Close(); panel.CloseForGood();
    }
    sealed class None : ITokenStore { public string Load() { return null; } public void Save(string j) { } public void Clear() { } }
}
