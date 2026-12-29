// The player at every display scale and width: checks that nothing overlaps or is cut, and draws it in real pixels to sizes.png.
// The content is laid out off screen with the scale forced, so the display settings are not touched. Usage: SizeShots.exe <dir> <app id of another player>
using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Threading.Tasks; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class SizeShots
{
    const BindingFlags P = BindingFlags.Instance | BindingFlags.NonPublic;
    static int fail, checks; static App app; static string dir, other;
    static void Ok(bool c, string n) { checks++; if (!c) { fail++; Console.WriteLine("FAIL " + n); } }
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    static FrameworkElement El(object o, string n) { return (FrameworkElement)o.GetType().GetField(n, P).GetValue(o); }
    static BitmapSource Icon(string id) { return (BitmapSource)typeof(App).Assembly.GetType("TaskbarPlayer.Native").GetMethod("AppIcon").Invoke(null, new object[] { id }); }

    [STAThread] static int Main(string[] a)
    {
        dir = a[0]; other = a[1]; app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        Set(app, "Settings", new Settings { SpotifyLater = true }); Set(app, "Media", new MediaService(app.Dispatcher)); Set(app, "Spotify", new SpotifyService());
        foreach (var c in new Dictionary<string, Color> { { "Fg", Colors.White }, { "Fg2", Color.FromRgb(200, 200, 200) }, { "Bg", Color.FromRgb(36, 36, 36) }, { "Card", Color.FromRgb(45, 45, 45) }, { "Line", Color.FromRgb(84, 84, 84) } }) app.Resources[c.Key] = new SolidColorBrush(c.Value);
        app.Startup += async delegate { try { await Run(); } catch (Exception e) { Ok(false, e.ToString()); } app.Shutdown(); };
        app.Run(); Console.WriteLine(checks + " checks, " + (fail == 0 ? "ALL OK" : fail + " FAILED")); return fail;
    }

    static BitmapSource Cover()
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(new LinearGradientBrush(Colors.OrangeRed, Colors.RoyalBlue, 45), null, new Rect(0, 0, 200, 200));
        var t = new RenderTargetBitmap(200, 200, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
    }

    static async Task Run()
    {
        S.Use("en"); var sheet = new List<KeyValuePair<Rect, BitmapSource>>(); double y = 0, maxX = 0; BitmapSource cover = Cover();
        foreach (double s in new[] { 1, 1.25, 1.5, 1.75, 2, 2.25, 2.5, 3, 3.5 })
        {
            double x = 0;
            foreach (string id in new[] { "Spotify.exe", other })
                foreach (int dip in new[] { 300, 280, 260, 259, 230, 200, 116, 40 })
                    foreach (int tall in new[] { 48, 40, 32 })
                    {
                        BarMode m = dip >= 200 ? BarMode.Full : dip == 116 ? BarMode.Compact : BarMode.Mini;
                        int w = (int)Math.Round(dip * s), h = (int)Math.Round(tall * s); string n = s * 100 + "% " + (id == other ? "other " : "Spotify ") + dip + "x" + tall + ": ";
                        Set(app.Media, "Current", new NowPlaying { AppId = id, AppName = "Player", Title = "A song with a very long name that does not fit", Artist = "Artist", Art = cover, Icon = id == other ? Icon(id) : null, CanToggle = true, CanNext = true, PositionAt = DateTime.UtcNow });
                        var b = new BarWindow(app); b.Apply(new TaskbarState { Primary = true, Scale = s, Placement = new Placement { Mode = m, Rect = new RectI(40, 40, 40 + w, 40 + h) } }, true); b.Hide();
                        var c = (FrameworkElement)b.Content; b.Content = null; c.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, b.FontFamily);
                        var box = new Border { Child = c, UseLayoutRounding = true, Background = (Brush)app.Resources["Bg"], Width = w / s, Height = h / s };
                        VisualTreeHelper.SetRootDpi(box, new DpiScale(s, s)); box.Measure(new Size(w / s, h / s)); box.Arrange(new Rect(0, 0, w / s, h / s)); box.UpdateLayout();
                        var r = new Dictionary<string, Rect>(); foreach (string k in new[] { "badge", "art", "texts", "add", "toggle", "next", "close" }) { var e = El(b, k); if (e.IsVisible || Shown(e, box)) r[k] = e.TransformToAncestor(box).TransformBounds(new Rect(e.RenderSize)); }
                        double px = 1 / s + 0.01; string last = null;
                        foreach (var k in r) { Ok(k.Value.Left >= -0.01 && k.Value.Top >= -px && k.Value.Right <= w / s + px && k.Value.Bottom <= h / s + px, n + k.Key + " is inside the player " + k.Value); if (last != null) Ok(r[last].Right <= k.Value.Left + 0.01, n + last + " does not touch " + k.Key + " " + r[last] + " " + k.Value); last = k.Key; }
                        Ok(r.ContainsKey("art"), n + "the cover is there"); Ok(r.ContainsKey("badge") == (dip >= 260 && tall >= 44), n + "disc only where it fits, the same for every app");
                        if (r.ContainsKey("badge")) { Rect d = r["badge"], a = r["art"]; Ok(Math.Abs(d.Top + d.Height / 2 - a.Top - a.Height / 2) <= px, n + "disc centered on the cover"); Ok(d.Height <= a.Height + px, n + "disc not larger than the cover"); }
                        if (m == BarMode.Full) Ok(r["texts"].Width >= 40, n + "room for the name: " + r["texts"].Width.ToString("0"));
                        if (tall == 48) { var t = new RenderTargetBitmap(w, h, 96 * s, 96 * s, PixelFormats.Pbgra32); t.Render(box); t.Freeze(); sheet.Add(new KeyValuePair<Rect, BitmapSource>(new Rect(x, y, w, h), t)); x += w + 10; maxX = Math.Max(maxX, x); }
                        b.Close();
                    }
            y += 48 * s + 10; await Task.Delay(1);
        }
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, maxX, y)); foreach (var i in sheet) d.DrawImage(i.Value, i.Key); }
        var all = new RenderTargetBitmap((int)maxX, (int)y, 96, 96, PixelFormats.Pbgra32); all.Render(v); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(all)); using (var o = File.Create(Path.Combine(dir, "sizes.png"))) enc.Save(o);
    }

    static bool Shown(FrameworkElement e, FrameworkElement top) { for (DependencyObject d = e; d != null && d != top; d = VisualTreeHelper.GetParent(d)) { var u = d as UIElement; if (u != null && u.Visibility != Visibility.Visible) return false; } return true; }
}
