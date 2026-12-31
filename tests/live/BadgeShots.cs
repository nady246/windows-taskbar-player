// The logo and its disc: draws the player and the panel to PNG files, then checks on a real window that the disc turns and stops, and what it costs.
// Shows small players at the top of the first screen for a few seconds. Usage: BadgeShots.exe <dir> <app id of another player>
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Reflection; using System.Threading.Tasks; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class BadgeShots
{
    const BindingFlags P = BindingFlags.Instance | BindingFlags.NonPublic;
    static int fail; static App app; static string dir, other;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    static object Get(object o, string n) { return o.GetType().GetField(n, P).GetValue(o); }
    static SolidColorBrush B(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }
    static BitmapSource Icon(string id) { return (BitmapSource)typeof(App).Assembly.GetType("TaskbarPlayer.Native").GetMethod("AppIcon").Invoke(null, new object[] { id }); }

    [STAThread] static int Main(string[] a)
    {
        dir = a[0]; other = a[1]; app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        Set(app, "Settings", new Settings { SpotifyLater = true }); Set(app, "Media", new MediaService(app.Dispatcher)); Set(app, "Spotify", new SpotifyService());
        app.Startup += async delegate { try { await Run(); } catch (Exception e) { Ok(false, e.ToString()); } app.Shutdown(); };
        app.Run(); Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }

    static void Theme(bool light)
    {
        var r = app.Resources;
        r["Fg"] = light ? B(26, 26, 26) : B(255, 255, 255); r["Fg2"] = light ? B(92, 92, 92) : B(200, 200, 200); r["Bg"] = light ? B(243, 243, 243) : B(36, 36, 36); r["Card"] = light ? B(251, 251, 251) : B(45, 45, 45); r["Line"] = light ? B(205, 205, 205) : B(84, 84, 84);
    }

    static BitmapSource Plain(Color c) { var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(new SolidColorBrush(c), null, new Rect(0, 0, 60, 60)); var t = new RenderTargetBitmap(60, 60, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t; }
    static Color? Shown(BarWindow b) { return (Color?)Get(Get(b, "badge"), "shown"); }
    static BitmapSource Cover()
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle(new LinearGradientBrush(Colors.OrangeRed, Colors.RoyalBlue, 45), null, new Rect(0, 0, 200, 200)); d.DrawEllipse(Brushes.Gold, null, new Point(120, 120), 50, 50); }
        var t = new RenderTargetBitmap(200, 200, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
    }

    static NowPlaying Song(string id, bool playing)
    {
        bool he = S.He; bool sp = id == "Spotify.exe";
        return new NowPlaying { AppId = id, AppName = sp ? "Spotify" : "Player", Title = he ? "שיר עם שם ארוך מאוד שלא נכנס" : "A song with a very long name that does not fit", Artist = he ? "אמן" : "Artist", Art = Cover(), Icon = sp ? null : Icon(id), Playing = playing, CanToggle = true, CanNext = true, CanPrevious = true, Duration = TimeSpan.FromMinutes(3), PositionAt = DateTime.UtcNow };
    }

    static BitmapSource Draw(FrameworkElement e, double w, double h)
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle((Brush)app.Resources["Bg"], null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h)); }
        var t = new RenderTargetBitmap((int)(w * 3), (int)(h * 3), 288, 288, PixelFormats.Pbgra32); t.Render(v); return t;
    }

    static TaskbarState At(BarMode m, int x, int y, int w, int h) { return new TaskbarState { Primary = true, Scale = K, Placement = new Placement { Mode = m, Rect = new RectI(x, y, x + (int)Math.Round(w * K), y + (int)Math.Round(h * K)) } }; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForSystem(); static readonly double K = GetDpiForSystem() / 96.0;          // the scale of this screen, or the pictures come out cut
    static AppBadge Badge(BarWindow b) { return (AppBadge)Get(b, "badge"); } static double Angle(BarWindow b) { return Badge(b).AngleNow; }
    static DependencyObject Flip(BarWindow b) { return (DependencyObject)Get(Get(b, "badge"), "flip"); }
    static double Phase(BarWindow b) { return Badge(b).PhaseNow; }
    static int Turns(BarWindow b) { return (int)Get(Get(b, "badge"), "flipNo"); }
    static async Task Strip(string other)          // the disc turning over, frame by frame
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen())
        {
            int row = 0; foreach (string id in new[] { "Spotify.exe", other })
            {
                Set(app.Media, "Current", Song(id, false)); var b = new BarWindow(app); b.Apply(At(BarMode.Full, 40, 40, 295, 48), true); await Task.Delay(150);
                var badge = Get(b, "badge"); badge.GetType().GetField("target", P).SetValue(badge, (Color?)Colors.DodgerBlue); badge.GetType().GetField("shown", P).SetValue(badge, (Color?)Colors.Crimson); badge.GetType().GetMethod("PaintFlip", P).Invoke(badge, null); ((UIElement)Get(badge, "disc")).Visibility = Visibility.Hidden; var f = (UIElement)Flip(b); f.Visibility = Visibility.Visible; var p = (DependencyProperty)f.GetType().GetField("PhaseProperty").GetValue(null);
                for (int i = 0; i <= 8; i++) { f.SetValue(p, i / 8.0); await Task.Delay(60); d.DrawImage(Draw((FrameworkElement)b.Content, 100, 48), new Rect(i % 5 * 310, (row + i / 5) * 154, 300, 144)); }
                row += 2; b.Close();
            }
        }
        var t = new RenderTargetBitmap(1550, 616, 96, 96, PixelFormats.Pbgra32); t.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); using (var o = File.Create(Path.Combine(dir, "badge-flip.png"))) e.Save(o);
    }
    static async Task<double> Cpu(int s) { var p = Process.GetCurrentProcess(); p.Refresh(); var c = p.TotalProcessorTime; var w = Stopwatch.StartNew(); await Task.Delay(s * 1000); p.Refresh(); return (p.TotalProcessorTime - c).TotalMilliseconds * 100 / w.ElapsedMilliseconds; }

    static async Task Run()
    {
        AppBadge.UseGpu = false;          // the pictures are of what WPF draws; run-disc-bench.ps1 takes them from the screen
        foreach (string lang in new[] { "he", "en" }) foreach (bool light in new[] { false, true })
        {
            S.Use(lang); Theme(light); var shots = new List<BitmapSource>();
            foreach (string id in new[] { "Spotify.exe", other, "no-such-app" })
            {
                Set(app.Media, "Current", Song(id, true));
                foreach (int[] k in new[] { new[] { 0, 295, 48 }, new[] { 0, 273, 48 }, new[] { 0, 295, 40 }, new[] { 1, 116, 48 }, new[] { 2, 40, 48 } })
                {
                    var b = new BarWindow(app); b.Apply(At(k[0] == 0 ? BarMode.Full : k[0] == 1 ? BarMode.Compact : BarMode.Mini, 40, 40, k[1], k[2]), true); ((UIElement)b.Content).IsHitTestVisible = false; await Task.Delay(120);
                    shots.Add(Draw((FrameworkElement)b.Content, k[1], k[2])); b.Close();
                }
                var f = new FlyoutWindow(app); f.Update(); var c = (FrameworkElement)f.Content; f.Content = null; var box = new Border { Child = c, FlowDirection = f.FlowDirection, Width = 360, Background = (Brush)app.Resources["Bg"] };
                System.Windows.Documents.TextElement.SetFontFamily(box, f.FontFamily); box.Measure(new Size(360, 900)); box.Arrange(new Rect(box.DesiredSize)); box.UpdateLayout(); shots.Add(Draw(box, 360, Math.Min(200, box.ActualHeight))); f.CloseForGood();
            }
            var v = new DrawingVisual(); double x = 0, y = 0, maxX = 0; var place = new List<Rect>();
            for (int i = 0; i < shots.Count; i++) { if (i % 6 == 0 && i > 0) { x = 0; y += 640; } place.Add(new Rect(x, y + (i % 6 == 5 ? 0 : i % 6 * 0), shots[i].PixelWidth, shots[i].PixelHeight)); if (i % 6 < 2) { place[i] = new Rect(0, y + i % 6 * 160, shots[i].PixelWidth, shots[i].PixelHeight); } else if (i % 6 == 2) place[i] = new Rect(0, y + 320, shots[i].PixelWidth, shots[i].PixelHeight); else if (i % 6 == 3) place[i] = new Rect(0, y + 460, shots[i].PixelWidth, shots[i].PixelHeight); else if (i % 6 == 4) place[i] = new Rect(380, y + 460, shots[i].PixelWidth, shots[i].PixelHeight); else place[i] = new Rect(920, y, shots[i].PixelWidth, shots[i].PixelHeight); maxX = Math.Max(maxX, place[i].Right); }
            using (var d = v.RenderOpen()) { d.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, maxX, y + 640)); for (int i = 0; i < shots.Count; i++) d.DrawImage(shots[i], place[i]); }
            var all = new RenderTargetBitmap((int)maxX, (int)y + 640, 96, 96, PixelFormats.Pbgra32); all.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(all)); using (var o = File.Create(Path.Combine(dir, "badge-" + lang + (light ? "-light" : "-dark") + ".png"))) e.Save(o);
        }

        S.Use("en"); Theme(false); await Strip(other);
        var spin = typeof(App).Assembly.GetType("TaskbarPlayer.AppBadge").GetField("Spin");
        spin.SetValue(null, false); Set(app.Media, "Current", Song(other, true)); var still = new BarWindow(app); still.Apply(At(BarMode.Full, 40, 40, 295, 48), true); ((UIElement)still.Content).IsHitTestVisible = false; await Task.Delay(300); double s0 = Angle(still); await Task.Delay(300); Ok(s0 == Angle(still), "turned off in settings: stands still"); still.Close();
        spin.SetValue(null, true);     // whatever Windows says
        foreach (bool card in new[] { true, false }) foreach (string app1 in new[] { "Spotify.exe", other })
        {
            AppBadge.UseGpu = card; string id = app1;
            Set(app.Media, "Current", Song(id, true)); var b = new BarWindow(app); b.Apply(At(BarMode.Full, 40, 40, 295, 48), true); ((UIElement)b.Content).IsHitTestVisible = false; await Task.Delay(500); Console.WriteLine("-- " + id + (Badge(b).OnCard ? " on the graphics card" : " drawn by WPF")); Ok(Badge(b).OnCard == card, id + ": drawn where it should be");
            double a0 = Angle(b); await Task.Delay(1000); double a1 = Angle(b), turn = (a1 - a0 + 360) % 360; Ok(turn > 45 && turn < 80, id + ": turns, " + turn.ToString("0") + " degrees in a second");
            app.Media.Current.Playing = false; b.Update(); double p0 = Angle(b); await Task.Delay(500); Ok(p0 == Angle(b) && ((p0 - a1 + 360) % 360) < 15, id + ": stands still when paused, where it was");
            app.Media.Current.Playing = true; b.Update(); double r0 = Angle(b); await Task.Delay(300); double r1 = Angle(b); Ok(((r0 - p0 + 360) % 360) < 5 && ((r1 - r0 + 360) % 360) > 5, id + ": goes on from there");
            double f0 = Phase(b); Set(app.Media, "Current", Song(id, true)); app.Media.Current.Title += " 2"; b.Update(); await Task.Delay(1200); double f1 = Phase(b);
            Ok(f0 == 0 && f1 > 0.05 && f1 < 0.95, id + ": turns over when the song changes"); await Task.Delay(700); Ok(Phase(b) == 0, id + ": and rests again");
            b.Update(); await Task.Delay(100); Ok(Phase(b) == 0, id + ": the same song does not turn it over"); await Task.Delay(1000);
            app.Media.Current.Art = Plain(Colors.Crimson); b.Update(); await Task.Delay(250); double c1 = Phase(b); await Task.Delay(800); Ok(c1 > 0.02 && c1 < 0.95 && Phase(b) == 0 && Tint.Same(Shown(b), Colors.Crimson), id + ": a new cover turns it over at once and colours it");
            app.Media.Current.Title += " 4"; b.Update(); await Task.Delay(200); bool waits = Phase(b) == 0; app.Media.Current.Art = Plain(Colors.DodgerBlue); b.Update(); await Task.Delay(450); c1 = Phase(b); await Task.Delay(800); Ok(waits && c1 > 0.02 && Tint.Same(Shown(b), Colors.DodgerBlue), id + ": the name first and the cover after: one turn, with the new colour");
            await Task.Delay(700); Ok(Phase(b) == 0, id + ": and no second turn");
            app.Media.Current.Title += " 4b"; app.Media.Current.Art = null; b.Update(); await Task.Delay(1500); waits = Phase(b) == 0; app.Media.Current.Art = Plain(Colors.DarkOrange); b.Update(); await Task.Delay(1000); c1 = Phase(b); await Task.Delay(1500); Ok(waits && c1 == 0 && Phase(b) == 0 && Tint.Same(Shown(b), Colors.DarkOrange), id + ": a slow cover still gives one turn");
            app.Media.Current.Title += " 4c"; app.Media.Current.Art = null; b.Update(); await Task.Delay(3000); Ok(Phase(b) == 0 && Shown(b) == null, id + ": no cover: back to the plain colours");
            app.Media.Current.Art = Plain(Colors.Gold); b.Update(); await Task.Delay(200); b.Hide(); b.Show(); app.Media.Current.Art = Plain(Colors.DodgerBlue); b.Update(); await Task.Delay(560); c1 = Phase(b); await Task.Delay(500); Ok(c1 > 0.3 && Phase(b) == 0 && Tint.Same(Shown(b), Colors.DodgerBlue), id + ": hidden in the middle of a turn: the next turn is whole");
            foreach (int skip in new[] { 200, 450 })          // skipped in the middle of a turn, and the next cover is slow
            {
                Color? before = Shown(b); app.Media.Current.Art = Plain(Colors.Crimson); app.Media.Current.Title += " s"; b.Update(); await Task.Delay(skip); app.Media.Current.Art = null; app.Media.Current.Title += " t"; b.Update();
                await Task.Delay(1400 - skip); Ok(Phase(b) == 0 && Tint.Same(Shown(b), skip < 400 ? before : Colors.Crimson), id + ": skipped after " + skip + " ms: keeps the colour until the next cover comes");
                app.Media.Current.Art = Plain(Colors.Gold); if (skip > 400) app.Media.Current.Art = Plain(Colors.DodgerBlue); b.Update(); await Task.Delay(300); c1 = Phase(b); await Task.Delay(700); Ok(c1 > 0.02 && Phase(b) == 0 && Tint.Same(Shown(b), skip > 400 ? Colors.DodgerBlue : Colors.Gold), id + ": and then one turn");
            }
            app.Media.Current.Art = Plain(Colors.DodgerBlue); b.Update(); await Task.Delay(200); Ok(Phase(b) == 0, id + ": the same cover again changes nothing");
            app.Media.Current.Art = Plain(Colors.Gold); b.Update(); await Task.Delay(550); app.Media.Current.Art = Plain(Colors.LimeGreen); app.Media.Current.Title += " 5"; b.Update(); await Task.Delay(1800); Ok(Phase(b) == 0 && Tint.Same(Shown(b), Colors.LimeGreen), id + ": skipping fast ends on the last cover");
            await Task.Delay(1000); int turns = Turns(b); double was = Angle(b), most = 0, prev = was; var clock = Stopwatch.StartNew();
            foreach (Color c in new[] { Colors.Crimson, Colors.Gold, Colors.DodgerBlue, Colors.DarkOrange, Colors.Purple }) { app.Media.Current.Title += " q"; app.Media.Current.Art = Plain(c); b.Update(); for (int i = 0; i < 5; i++) { await Task.Delay(50); double at = Angle(b); most = Math.Max(most, (at - prev + 360) % 360); prev = at; } }
            double spun = (prev - was + 360) % 360, due = clock.Elapsed.TotalSeconds * 60 % 360; await Task.Delay(2000); Ok(Turns(b) == turns + 1 && Tint.Same(Shown(b), Colors.Purple), id + ": five songs in a row: one turn, for the last (" + (Turns(b) - turns) + ")");
            Ok(Math.Abs(spun - due) < 12 && most < 40, id + ": the disc goes on turning through song changes, never starts over (" + spun.ToString("0") + " of " + due.ToString("0") + " degrees)");
            spin.SetValue(null, false); app.Media.Current.Art = Plain(Colors.Crimson); b.Update(); Ok(Tint.Same(Shown(b), Colors.Crimson), id + ": turned off in settings, the colour still changes");
            spin.SetValue(null, false); app.Media.Current.Title += " 3"; b.Update(); await Task.Delay(800); Ok(Phase(b) == 0, id + ": no turning over when turned off in settings"); spin.SetValue(null, true); app.Media.Current.Playing = true; b.Update();
            b.Hide(); double h0 = Angle(b); await Task.Delay(300); Ok(h0 == Angle(b), id + ": stands still while hidden"); b.Close();
        }
        AppBadge.UseGpu = true; var bars = new List<BarWindow>(); Set(app.Media, "Current", Song("Spotify.exe", true));
        for (int i = 0; i < 2; i++) { var b = new BarWindow(app); b.Apply(At(BarMode.Full, 40, 40 + i * 60, 295, 48), true); ((UIElement)b.Content).IsHitTestVisible = false; bars.Add(b); }
        await Task.Delay(1500); var runs = new List<double>(); for (int i = 0; i < 5; i++) runs.Add(await Cpu(8)); Console.WriteLine("samples: " + string.Join(", ", runs.ConvertAll(delegate(double d) { return d.ToString("0.0"); }))); runs.Sort(); double on = runs[1];          // the second lowest: other programs only add. Limits are for two players at 175%, three times the pixels of 100%
            app.Media.Current.Playing = false; foreach (var b in bars) b.Update(); await Task.Delay(800); var rest = new List<double>(); for (int i = 0; i < 5; i++) rest.Add(await Cpu(4)); Console.WriteLine("paused samples: " + string.Join(", ", rest.ConvertAll(delegate(double d) { return d.ToString("0.0"); }))); rest.Sort(); double off = rest[1];
        Console.WriteLine("processor, two players, percent of one core: turning " + on.ToString("0.0") + ", paused " + off.ToString("0.0")); Ok(on < 5 && off < 0.5, "cheap enough"); foreach (var b in bars) b.Close();
    }
}
