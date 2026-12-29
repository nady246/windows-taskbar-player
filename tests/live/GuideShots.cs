// Draws every page of the guide in both languages and themes to PNG files, without showing a window. Usage: GuideShots.exe <dir>
using System; using System.IO; using System.Reflection; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class GuideShots
{
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    static SolidColorBrush B(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }
    [STAThread] static int Main(string[] a)
    {
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int bad = 0;
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        Set(app, "Settings", new Settings { SpotifyClientId = "0123456789abcdef0123456789abcdef" }); Set(app, "Media", new MediaService(app.Dispatcher)); Set(app, "Spotify", new SpotifyService());
        foreach (string lang in new[] { "he", "en" }) foreach (bool light in new[] { false, true })
        {
            S.Use(lang); var r = app.Resources;
            r["Fg"] = light ? B(26, 26, 26) : B(255, 255, 255); r["Fg2"] = light ? B(92, 92, 92) : B(200, 200, 200); r["Bg"] = light ? B(243, 243, 243) : B(36, 36, 36);
            r["Card"] = light ? B(251, 251, 251) : B(45, 45, 45); r["Line"] = light ? B(205, 205, 205) : B(84, 84, 84); r["PurpleBg"] = light ? B(237, 230, 252) : B(62, 46, 94); r["PurpleLine"] = light ? B(134, 98, 214) : B(166, 138, 232);
            r["Hover"] = light ? new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            var sheet = new System.Collections.Generic.List<BitmapSource>(); int h = 0;
            foreach (GuidePage p in Enum.GetValues(typeof(GuidePage)))
            {
                var g = new GuideWindow(app); if (p == GuidePage.Welcome) g.ShowWelcome(true); else g.ShowPage(p);
                var c = (FrameworkElement)g.Content; g.Content = null; var box = new System.Windows.Controls.Border { Child = c, Background = (Brush)r["Bg"], FlowDirection = g.FlowDirection, Width = 420 };
                System.Windows.Documents.TextElement.SetFontFamily(box, g.FontFamily); System.Windows.Documents.TextElement.SetFontSize(box, 16);
                box.Measure(new Size(420, 2000)); box.Arrange(new Rect(box.DesiredSize)); box.UpdateLayout();
                var t = new RenderTargetBitmap((int)(420 * 1.5), (int)(box.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32); t.Render(box); sheet.Add(t); h = Math.Max(h, t.PixelHeight);
                Console.WriteLine(lang + (light ? " light " : " dark ") + p + " height " + (int)box.ActualHeight); if (box.ActualHeight > 680) bad++; g.Close();
            }
            int parts = (sheet.Count + 3) / 4;
            for (int part = 0; part < parts; part++)
            {
                int count = Math.Min(4, sheet.Count - part * 4);
                var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, count * 650, h)); for (int i = 0; i < count; i++) { var b = sheet[part * 4 + i]; d.DrawImage(b, new Rect(i * 650, 0, b.PixelWidth, b.PixelHeight)); } }
                var all = new RenderTargetBitmap(count * 650, h, 96, 96, PixelFormats.Pbgra32); all.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(all));
                using (var f = File.Create(Path.Combine(a[0], "guide-" + lang + (light ? "-light" : "-dark") + part + ".png"))) e.Save(f);
            }
        }
        return bad;
    }
}
