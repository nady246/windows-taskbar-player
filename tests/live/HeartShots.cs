// The heart button: its rules on real player and panel windows (off screen) against a pretend Spotify, then its pixels in both themes and at every
// display scale, and one contact sheet (heart.png). Built against TaskbarPlayer.exe; touches no running player, settings or account. Usage: HeartShots.exe <dir>
using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Http; using System.Reflection; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Automation; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class HeartShots
{
    const BindingFlags P = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Empty = "\uEB51", Full = "\uEB52";
    static readonly double[] Scales = { 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.5 };
    static int fail; static App app; static string dir; static Web web; static FlyoutWindow panel; static BarWindow bar;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    static object Field(object o, string n) { return o.GetType().GetField(n, P).GetValue(o); }
    static SolidColorBrush B(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }

    sealed class Store : ITokenStore
    {
        public string Load() { return "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-read-playback-state user-library-read user-library-modify user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}"; }
        public void Save(string j) { } public void Clear() { }
    }

    /// <summary>A pretend Spotify: one song playing, a Liked Songs list, and a slow (600 ms) save that can be refused.</summary>
    sealed class Web : HttpMessageHandler
    {
        public string Title, Uri_; public HashSet<string> Liked = new HashSet<string>(); public List<string> Puts = new List<string>(); public int PutsDone; public HttpStatusCode PutStatus = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            string u = m.RequestUri.AbsoluteUri, asked = u.Contains("uris=") ? System.Uri.UnescapeDataString(u.Substring(u.IndexOf("uris=") + 5)) : "";
            if (m.Method == HttpMethod.Put)
            {
                Puts.Add(u.Contains("me/library?") ? asked : "unexpected " + u);
                await Task.Delay(600); PutsDone++;
                if (PutStatus == HttpStatusCode.OK) Liked.Add(asked);
                return new HttpResponseMessage(PutStatus) { Content = new StringContent("") };
            }
            await Task.Delay(20);
            string body = u.Contains("/contains") ? (Liked.Contains(asked) ? "[true]" : "[false]")
                : "{\"currently_playing\":{\"name\":\"" + Title + "\",\"uri\":\"" + Uri_ + "\",\"artists\":[{\"name\":\"Artist\"}]},\"queue\":[]}";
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
        S.Use("en"); Set(app, "Settings", new Settings { SpotifyLater = true }); Set(app, "Media", new MediaService(app.Dispatcher));
        app.Startup += async delegate
        {
            var guard = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(55) }; guard.Tick += delegate { Console.WriteLine("FAIL timed out"); Environment.Exit(99); }; guard.Start();
            try { await Run(); } catch (Exception e) { Ok(false, e.ToString()); }
            app.Shutdown();
        };
        app.Run(); Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }

    // ---- the windows ----

    static BitmapSource Cover()
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(new LinearGradientBrush(Colors.DarkSlateBlue, Colors.Teal, 45), null, new Rect(0, 0, 100, 100));
        var t = new RenderTargetBitmap(100, 100, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
    }

    static void Play(string title, string uri, string appId)
    {
        web.Title = title; web.Uri_ = uri;
        Set(app.Media, "Current", new NowPlaying { AppId = appId, AppName = appId == "Spotify.exe" ? "Spotify" : "Player", Title = title, Artist = "Artist", Art = Cover(), Playing = false, CanToggle = true, CanNext = true, CanPrevious = true, Duration = TimeSpan.FromMinutes(3), PositionAt = DateTime.UtcNow });
    }

    /// <summary>What the app does when Windows reports another song.</summary>
    static async Task Change(string title, string uri, string appId = "Spotify.exe")
    {
        Play(title, uri, appId); app.Spotify.TrackChanged(); Redraw();
        if (appId == "Spotify.exe") await app.Spotify.RefreshAsync();
        Redraw(); await Task.Delay(30);
    }

    static void Redraw() { bar.Update(); panel.Update(); }

    static void Open(int width)
    {
        web = new Web();
        Set(app, "Spotify", new SpotifyService(new SpotifyClient(new Store(), web, delegate { return DateTime.UtcNow; })));
        // the app's own handler for news from Spotify, as in App.Begin
        app.Spotify.Changed += (Action)Delegate.CreateDelegate(typeof(Action), app, typeof(App).GetMethod("Refresh", P));
        Play("Start", "spotify:track:start", "Spotify.exe");
        panel = new FlyoutWindow(app) { ShowActivated = false }; typeof(App).GetField("flyout", P).SetValue(app, panel); panel.Show();
        bar = new BarWindow(app);
        double dpi = GetDpiForWindow(bar.Handle) / 96.0;       // the placement is in screen pixels; "width" is what the user sees
        bar.Apply(new TaskbarState { Primary = true, Scale = dpi, Placement = new Placement { Mode = BarMode.Full, Rect = new RectI(-20000, -20000, -20000 + (int)Math.Round(width * dpi), -20000 + (int)Math.Round(48 * dpi)) } }, true);
        var bars = (IDictionary)typeof(App).GetField("bars", P).GetValue(app); bars.Clear(); bars[bar.Handle] = bar;
    }

    static void Close() { ((IDictionary)typeof(App).GetField("bars", P).GetValue(app)).Clear(); bar.Close(); panel.CloseForGood(); }

    static Button Heart(Window w) { return (Button)Field(w, "add"); }
    static void Click(Window w) { Heart(w).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    static string Glyph(Button b) { var t = b.Content as TextBlock; return t != null ? t.Text : b.Content as string; }
    static string Say(Button b) { return (b.Visibility != Visibility.Visible ? "hidden" : Glyph(b) == Full ? "filled" : Glyph(b) == Empty ? "empty" : "glyph U+" + (string.IsNullOrEmpty(Glyph(b)) ? "?" : ((int)Glyph(b)[0]).ToString("X4"))) + " '" + (b.ToolTip as string) + "' / '" + AutomationProperties.GetName(b) + "'"; }

    /// <summary>Bar and panel both show this state, with the words that go with it.</summary>
    static void Both(bool filled, string what)
    {
        string name = filled ? S.InLiked : S.AddLiked; bool good = true; string got = "";
        foreach (Window w in new Window[] { bar, panel })
        {
            Button b = Heart(w); got += (w == bar ? " bar " : ", panel ") + Say(b);
            good &= b.Visibility == Visibility.Visible && Glyph(b) == (filled ? Full : Empty) && (b.ToolTip as string) == name && AutomationProperties.GetName(b) == name;
        }
        Ok(good, what + (good ? "" : ":" + got));
    }

    // ---- the rules ----

    static async Task Rules(int width, bool fromPanel)
    {
        string w = width + (fromPanel ? " panel" : " bar") + ": ";
        Open(width); await Task.Delay(120);
        Ok(Math.Abs(bar.ActualWidth - width) < 2 && Math.Abs(bar.ActualHeight - 48) < 2, w + "the player is " + bar.ActualWidth.ToString("0") + " x " + bar.ActualHeight.ToString("0"));
        await Change("Plain", "spotify:track:plain");
        Both(false, w + "not in Liked: empty, '" + S.AddLiked + "'");
        Ok(web.Puts.Count == 0 && !app.Spotify.IsLiked(app.Media.Current), w + "nothing is sent without a click");
        { Point at = Heart(bar).TranslatePoint(new Point(), (UIElement)bar.Content); Ok(Heart(bar).ActualWidth >= 20 && at.X >= 0 && at.X + Heart(bar).ActualWidth <= width + 0.5, w + "the button is inside the player (" + at.X.ToString("0") + " + " + Heart(bar).ActualWidth.ToString("0") + " of " + width + ")"); }

        Window from = fromPanel ? (Window)panel : bar;
        Click(from);
        Both(true, w + "click: filled at once");
        Ok(web.PutsDone == 0 && app.Spotify.IsLiked(app.Media.Current), w + "while the save is still on its way");
        await Task.Delay(250);
        Both(true, w + "still filled with the save pending"); Click(from); Click(fromPanel ? (Window)bar : panel);
        Redraw(); Both(true, w + "stays filled through a redraw");
        await Task.Delay(700);
        Both(true, w + "filled after Spotify agreed");
        Click(from); await Task.Delay(100);
        Ok(web.Puts.Count == 1 && web.Puts[0] == "spotify:track:plain", w + "exactly one save, of this song, however often clicked: " + string.Join(" ", web.Puts));
        Ok(app.Spotify.IsSaved(app.Media.Current), w + "and it counts as saved");

        await Change("Next", "spotify:track:next");
        Both(false, w + "next song after a liked one: empty");

        web.Liked.Add("spotify:track:old"); int puts = web.Puts.Count;
        await Change("Old favourite", "spotify:track:old");
        Both(true, w + "already in Liked: filled after the refresh, no click");
        Click(from); await Task.Delay(100);
        Ok(web.Puts.Count == puts, w + "and no save is ever sent for it");

        await Change("Refused", "spotify:track:refused"); web.PutStatus = HttpStatusCode.Forbidden; int done = web.PutsDone;
        Click(from);
        Both(true, w + "refused song: filled at first");
        await Task.Delay(900);
        Ok(web.PutsDone == done + 1, w + "Spotify answered 403");
        Both(false, w + "403: back to empty");
        Ok(!app.Spotify.IsLiked(app.Media.Current) && !app.Spotify.IsSaved(app.Media.Current), w + "and not counted as liked");

        await Change("Video", "spotify:track:video", "chrome.exe");
        Ok(Heart(bar).Visibility != Visibility.Visible && Heart(panel).Visibility != Visibility.Visible, w + "not Spotify: hidden on both (bar " + Heart(bar).Visibility + ", panel " + Heart(panel).Visibility + ")");
        Close();
    }

    // ---- the pixels ----

    static void Theme(bool light)
    {
        var r = app.Resources;
        r["Fg"] = light ? B(26, 26, 26) : B(255, 255, 255); r["Fg2"] = light ? B(92, 92, 92) : B(200, 200, 200); r["Bg"] = light ? B(243, 243, 243) : B(36, 36, 36); r["Card"] = light ? B(251, 251, 251) : B(45, 45, 45); r["Line"] = light ? B(205, 205, 205) : B(84, 84, 84);
        r["Heart"] = light ? LightHeart : DarkHeart;
    }

    static readonly Brush DarkHeart = B(255, 92, 122), LightHeart = B(200, 24, 66);      // as in Ui.ApplyTheme

    static BitmapSource Draw(Visual e, double w, double h, double scale)
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { var all = new Rect(0, 0, w, h); Vector at = VisualTreeHelper.GetOffset(e);      // a brush sees an element where its parent put it
        d.DrawRectangle((Brush)app.Resources["Bg"], null, new Rect(0, 0, w + 1, h + 1)); d.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(at.X, at.Y, w, h) }, null, all); }
        var t = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
    }

    static byte[] Pixels(BitmapSource b) { var p = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(p, b.PixelWidth * 4, 0); return p; }

    /// <summary>The box of everything that isn't background, and how many pixels that is.</summary>
    static Int32Rect Ink(BitmapSource b, out int count)
    {
        var p = Pixels(b); int w = b.PixelWidth, h = b.PixelHeight, l = w, t = h, r = -1, m = -1; count = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4;
            if (Math.Abs(p[i] - p[0]) + Math.Abs(p[i + 1] - p[1]) + Math.Abs(p[i + 2] - p[2]) < 40) continue;
            count++; l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); m = Math.Max(m, y);
        }
        return r < 0 ? new Int32Rect() : new Int32Rect(l, t, r - l + 1, m - t + 1);
    }

    static double Lum(Color c) { Func<byte, double> f = delegate(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B); }
    static double Contrast(Brush a, Brush b) { double x = Lum(((SolidColorBrush)a).Color), y = Lum(((SolidColorBrush)b).Color); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

    static void Fonts_()
    {
        int found = 0;
        foreach (string name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            foreach (FontFamily f in Fonts.SystemFontFamilies)
            {
                if (f.Source != name) continue;
                GlyphTypeface g; var face = new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                if (!face.TryGetGlyphTypeface(out g)) continue;
                found++; Ok(g.CharacterToGlyphMap.ContainsKey(0xEB51) && g.CharacterToGlyphMap.ContainsKey(0xEB52), name + " has both hearts (EB51, EB52)");
            }
        Ok(found > 0, "an icon font is installed (" + found + " of 2)");
    }

    static async Task Pictures()
    {
        Fonts_();
        var rows = new List<List<BitmapSource>>(); var labels = new List<string>();
        foreach (bool light in new[] { false, true })
        {
            string theme = light ? "light" : "dark"; Theme(light);
            var big = new List<BitmapSource>(); var tall = new List<BitmapSource>(); var crops = new List<BitmapSource>[] { new List<BitmapSource>(), new List<BitmapSource>() }; BitmapSource huge = null;
            var measured = new List<object[]>();
            foreach (int width in new[] { 300, 242 })
            {
                Open(width); await Task.Delay(120);
                foreach (bool filled in new[] { false, true })
                {
                    string uri = "spotify:track:" + (filled ? "p" : "q") + width; if (filled) web.Liked.Add(uri);
                    await Change("A song with a very long name that does not fit " + (filled ? "f" : "e"), uri);
                    Both(filled, theme + " " + width + ": drawing the " + (filled ? "filled" : "empty") + " heart");
                    await Task.Delay(80); bar.UpdateLayout(); panel.UpdateLayout();
                    big.Add(Draw((Visual)bar.Content, width, 48, 1.5)); tall.Add(Draw(panel, 360, 140, 1.5));
                    if (filled && width == 300) huge = Draw((Visual)bar.Content, width, 48, 3.5);
                    foreach (Window win in new Window[] { bar, panel })
                    {
                        if (win == panel && width != 300) continue;
                        Button b = Heart(win);
                        foreach (double s in Scales)
                        {
                            var shot = Draw(b, b.ActualWidth, b.ActualHeight, s); if (width == 300) crops[win == bar ? 0 : 1].Add(shot);
                            // the same glyph with all the room it wants
                            var free = new TextBlock { Text = filled ? Full : Empty, FontFamily = b.FontFamily, FontSize = b.FontSize, Foreground = b.Foreground, Margin = new Thickness(10) };
                            var box = new Border { Child = free }; box.Measure(new Size(200, 200)); box.Arrange(new Rect(box.DesiredSize));
                            measured.Add(new object[] { (win == bar ? "bar " + width : "panel"), filled, s, shot, Draw(box, box.ActualWidth, box.ActualHeight, s) });
                        }
                    }
                }
                Close();
            }
            var bad = new List<string>(); var same = new List<string>(); var ink = new Dictionary<string, object[]>(); double least = 1e9;
            foreach (object[] m in measured)
            {
                int n, fn; var shot = (BitmapSource)m[3]; Int32Rect got = Ink(shot, out n), want = Ink((BitmapSource)m[4], out fn); string key = m[0] + " x" + m[2];
                if (n == 0 || got.X < 1 || got.Y < 1 || got.X + got.Width > shot.PixelWidth - 1 || got.Y + got.Height > shot.PixelHeight - 1 || got.Width < want.Width - 1 || got.Height < want.Height - 1) bad.Add(key + ((bool)m[1] ? " filled" : " empty") + " shows " + got.Width + "x" + got.Height + " of " + want.Width + "x" + want.Height);
                if (!(bool)m[1]) { ink[key] = new object[] { n, shot }; continue; }
                if (!ink.ContainsKey(key)) continue;
                byte[] a = Pixels((BitmapSource)ink[key][1]), c = Pixels(shot); int differ = 0; for (int i = 0; i < a.Length; i += 4) if (Math.Abs(a[i] - c[i]) + Math.Abs(a[i + 1] - c[i + 1]) + Math.Abs(a[i + 2] - c[i + 2]) > 60) differ++;
                double ratio = n / (double)Math.Max(1, (int)ink[key][0]); least = Math.Min(least, ratio);
                if (ratio < 1.3 || differ < n * 0.3) same.Add(key + " ink " + (int)ink[key][0] + " -> " + n + ", " + differ + " differ");
            }
            Ok(bad.Count == 0, theme + ": the heart is whole in all " + measured.Count + " renders" + (bad.Count == 0 ? "" : ": " + string.Join("; ", bad)));
            Ok(same.Count == 0, theme + ": filled differs clearly from empty at every scale (at least " + least.ToString("0.0") + " times the ink)" + (same.Count == 0 ? "" : ": " + string.Join("; ", same)));
            var bg = (Brush)app.Resources["Bg"]; double cf = Contrast((Brush)app.Resources["Heart"], bg);
            Ok(cf >= 3, theme + ": the Heart colour " + ((SolidColorBrush)app.Resources["Heart"]).Color + " stands out from the background, " + cf.ToString("0.0") + ":1");
            rows.Add(big.GetRange(0, 2)); labels.Add(theme + " theme: player 300 wide, empty / filled (x1.5)");
            rows.Add(big.GetRange(2, 2)); labels.Add(theme + ": player 242 wide, empty / filled (x1.5)");
            rows.Add(new List<BitmapSource> { tall[0], tall[1] }); labels.Add(theme + ": panel, empty / filled (x1.5)");
            for (int k = 0; k < 2; k++) rows.Add(crops[k]); labels.Add(theme + ": player button, scales 1 1.25 1.5 1.75 2 2.5 3.5: empty, then filled"); labels.Add(theme + ": panel button, same order");
            rows.Add(new List<BitmapSource> { huge }); labels.Add(theme + ": player at x3.5, filled");
        }
        Sheet(rows, labels);
    }

    static void Sheet(List<List<BitmapSource>> rows, List<string> labels)
    {
        double wide = 0, high = 0; foreach (var row in rows) { double x = 8, h = 0; foreach (var s in row) { x += s.PixelWidth + 8; h = Math.Max(h, s.PixelHeight); } wide = Math.Max(wide, x); high += h + 28; }
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(B(128, 128, 128), null, new Rect(0, 0, wide, high)); double y = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                d.DrawText(new FormattedText(labels[i], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13, Brushes.Black, 1.0), new Point(8, y + 3));
                double x = 8, h = 0; foreach (var s in rows[i]) { d.DrawImage(s, new Rect(x, y + 22, s.PixelWidth, s.PixelHeight)); x += s.PixelWidth + 8; h = Math.Max(h, s.PixelHeight); }
                y += h + 28;
            }
        }
        var t = new RenderTargetBitmap((int)wide, (int)high, 96, 96, PixelFormats.Pbgra32); t.Render(v);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); string file = Path.Combine(dir, "heart.png"); using (var o = File.Create(file)) e.Save(o);
        Ok(wide < 2000, "contact sheet " + (int)wide + "x" + (int)high + ": " + file);
    }

    static async Task Run()
    {
        // the app's theme follows Windows, so only the current one can be read from it
        var own = app.TryFindResource("Heart") as SolidColorBrush;
        Ok(own != null && (own.Color == ((SolidColorBrush)DarkHeart).Color || own.Color == ((SolidColorBrush)LightHeart).Color || SystemParameters.HighContrast), "the app's \"Heart\" brush is " + (own == null ? "missing" : own.Color.ToString()));
        Theme(false);
        await Rules(300, false); await Rules(242, false); await Rules(300, true);
        await Pictures();
    }
}
