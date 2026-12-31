// What the disc really costs and how smooth it really is, for any version of the program and on every screen. Shows one player near the top of each screen in turn, about a minute in all.
// Smoothness is read from the screen itself, so both ways of drawing are measured with the same yardstick. Usage: DiscBench.exe <dir for pictures> <name> [wpf, or steps of the spin in a second]
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class DiscBench
{
    [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Rt, B; }
    delegate bool Each(IntPtr m, IntPtr dc, ref R r, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, Each e, IntPtr p);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int kind, out uint x, out uint y);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int op);
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Size, W, H; public short Planes, Bits; public int Comp, Image, X, Y, Used, Important; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Info i, int use, out IntPtr bits, IntPtr s, int o);

    const BindingFlags P = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static App app; static string dir, name; static int covers; static readonly Process me = Process.GetCurrentProcess();
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }

    [STAThread] static int Main(string[] a)
    {
        dir = a[0]; name = a[1]; Directory.CreateDirectory(dir); app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int code = 0;
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        Set(app, "Settings", new Settings { SpotifyLater = true }); Set(app, "Media", new MediaService(app.Dispatcher)); Set(app, "Spotify", new SpotifyService());
        typeof(AppBadge).GetField("Spin").SetValue(null, true); var use = typeof(AppBadge).GetField("UseGpu"); if (use != null) use.SetValue(null, a.Length < 3 || a[2] != "wpf");
        int steps; var st = typeof(App).Assembly.GetType("TaskbarPlayer.GpuDisc"); if (a.Length > 2 && int.TryParse(a[2], out steps)) st.GetField("Steps").SetValue(null, steps);
        app.Startup += async delegate { try { await Run(); } catch (Exception e) { Console.WriteLine("FAIL " + e); code = 1; } app.Shutdown(); };
        app.Run(); return code;
    }

    /// <summary>A cover as players send it: a picture file, loaded by the program's own code.</summary>
    static async Task<BitmapSource> Cover()
    {
        var all = new[] { Colors.Crimson, Colors.Gold, Colors.DodgerBlue, Colors.LimeGreen, Colors.Purple }; Color c = all[covers++ % all.Length];
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(new LinearGradientBrush(c, Tint.Mix(c, Colors.Black, 0.5), 45), null, new Rect(0, 0, 640, 640));
        var t = new RenderTargetBitmap(640, 640, 96, 96, PixelFormats.Pbgra32); t.Render(v); var e = new JpegBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); var m = new MemoryStream(); e.Save(m);
        var w = new global::Windows.Storage.Streams.InMemoryRandomAccessStream(); var o = w.AsStreamForWrite(); m.Position = 0; m.CopyTo(o); o.Flush(); w.Seek(0);
        return await (Task<BitmapSource>)typeof(MediaService).GetMethod("LoadArt", P).Invoke(null, new object[] { global::Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(w) });
    }
    static async Task Change(BarWindow b)
    {
        var old = app.Media.Current; Set(app.Media, "Current", new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = "Song " + covers, Artist = "Artist", Playing = true, CanToggle = true, CanNext = true, Duration = TimeSpan.FromMinutes(3), PositionAt = DateTime.UtcNow, Art = await Cover() }); b.Update();
    }

    // ---- cost ----
    sealed class Cost { public double Me, Dwm; public Dictionary<string, double> Gpu = new Dictionary<string, double>(); }
    static Dictionary<string, CounterSample> Engines(int dwm)
    {
        var r = new Dictionary<string, CounterSample>(); var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
        foreach (InstanceData i in data.Values) if (i.InstanceName.StartsWith("pid_" + me.Id + "_") || i.InstanceName.StartsWith("pid_" + dwm + "_")) r[i.InstanceName] = i.Sample;
        return r;
    }
    static async Task<Cost> Measure(int ms, Func<Task> act)
    {
        int dwm = Process.GetProcessesByName("dwm")[0].Id; var c = new Cost();
        using (var pc = new PerformanceCounter("Process", "% Processor Time", "dwm", true))
        {
            var g0 = await Task.Run(delegate { return Engines(dwm); }); CounterSample d0 = pc.NextSample(); me.Refresh(); var t0 = me.TotalProcessorTime; var w = Stopwatch.StartNew();
            if (act != null) await act(); int left = ms - (int)w.ElapsedMilliseconds; if (left > 0) await Task.Delay(left);
            me.Refresh(); c.Me = (me.TotalProcessorTime - t0).TotalMilliseconds * 100 / w.Elapsed.TotalMilliseconds; c.Dwm = CounterSample.Calculate(d0, pc.NextSample());
            var g1 = await Task.Run(delegate { return Engines(dwm); });
            foreach (var p in g1) if (g0.ContainsKey(p.Key)) { string k = (p.Key.StartsWith("pid_" + me.Id + "_") ? "me " : "dwm ") + p.Key.Substring(p.Key.IndexOf("luid_") + 16, 10); double v = CounterSample.Calculate(g0[p.Key], p.Value), had; c.Gpu.TryGetValue(k, out had); c.Gpu[k] = had + v; }
        }
        return c;
    }
    static void Say(string what, Cost c) { Console.WriteLine("{0,-22} me {1,5:0.0}%   dwm {2,5:0.0}%   gpu: {3}", what, c.Me, c.Dwm, string.Join("  ", c.Gpu.Where(delegate(KeyValuePair<string, double> p) { return p.Value > 0.02; }).OrderBy(delegate(KeyValuePair<string, double> p) { return p.Key; }).Select(delegate(KeyValuePair<string, double> p) { return p.Key + " " + p.Value.ToString("0.00") + "%"; }))); }

    // ---- what the screen shows ----
    sealed class Look { public double At; public int[] Px; }
    static List<Look> Watch(R r, int ms)
    {
        int w = r.Rt - r.L, h = r.B - r.T; var seen = new List<Look>(); IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bits; var i = new Info { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 };
        IntPtr bmp = CreateDIBSection(dc, ref i, 0, out bits, IntPtr.Zero, 0), old = SelectObject(dc, bmp); var clock = Stopwatch.StartNew(); int looks = 0; int[] last = null;
        while (clock.ElapsedMilliseconds < ms)
        {
            BitBlt(dc, 0, 0, w, h, screen, r.L, r.T, 0x00CC0020); double at = clock.Elapsed.TotalMilliseconds; looks++; var px = new int[w * h]; Marshal.Copy(bits, px, 0, px.Length);
            if (last == null || !px.SequenceEqual(last)) { seen.Add(new Look { At = at, Px = px }); last = px; } else Thread.Sleep(1);
        }
        SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); Console.Write("({0} looks a second) ", looks * 1000 / ms); return seen;
    }
    static void Frames(string what, List<Look> s, double from, double to)
    {
        var gaps = new List<double>(); for (int i = 1; i < s.Count; i++) if (s[i].At >= from && s[i].At <= to) gaps.Add(s[i].At - s[i - 1].At); gaps.Sort();
        if (gaps.Count == 0) { Console.WriteLine(what + ": nothing moved on the screen"); return; }
        Console.WriteLine("{0}: {1:0} pictures a second, gap median {2:0.0} ms, 95% {3:0.0}, longest {4:0.0}", what, gaps.Count * 1000 / (to - from), gaps[gaps.Count / 2], gaps[(int)(gaps.Count * 0.95)], gaps[gaps.Count - 1]);
    }
    static void Save(string file, List<Look> s, int w, int h, double from, double to, int count)
    {
        var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.NearestNeighbor); int z = Math.Max(2, 220 / h);
        using (var d = v.RenderOpen()) for (int i = 0; i < count; i++) { double at = from + (to - from) * i / Math.Max(1, count - 1); Look l = s.LastOrDefault(delegate(Look x) { return x.At <= at; }) ?? s[0]; d.DrawImage(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, l.Px, w * 4), new Rect(i % 5 * (w * z + 6), i / 5 * (h * z + 6), w * z, h * z)); }
        var t = new RenderTargetBitmap(5 * (w * z + 6), ((count + 4) / 5) * (h * z + 6), 96, 96, PixelFormats.Pbgra32); t.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); using (var o = File.Create(Path.Combine(dir, file))) e.Save(o);
    }

    static async Task Run()
    {
        var screens = new List<KeyValuePair<R, double>>(); EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref R r, IntPtr p) { uint x, y; GetDpiForMonitor(m, 0, out x, out y); screens.Add(new KeyValuePair<R, double>(r, x / 96.0)); return true; }, IntPtr.Zero);
        await Task.Delay(1500); Say(name + ": no player", await Measure(4000, null)); int n = 0;
        foreach (var s in screens)
        {
            n++; double k = s.Value; int x = s.Key.L + 60, y = s.Key.T + 60; string on = name + " screen " + n + " (" + (k * 100).ToString("0") + "%)"; Console.WriteLine("---- " + on);
            var b = new BarWindow(app); await Change(b);
            b.Apply(new TaskbarState { Primary = true, Scale = k, Placement = new Placement { Mode = BarMode.Full, Rect = new RectI(x, y, x + (int)Math.Round(295 * k), y + (int)Math.Round(48 * k)) } }, true); ((UIElement)b.Content).IsHitTestVisible = false; await Task.Delay(1500);
            Say("spin", await Measure(6000, null));
            Say("song change, 1 a sec", await Measure(8000, async delegate { for (int i = 0; i < 8; i++) { var w = Stopwatch.StartNew(); await Change(b); await Task.Delay(Math.Max(1, 1000 - (int)w.ElapsedMilliseconds)); } }));
            await Task.Delay(1500); var area = new R { L = x, T = y, Rt = x + (int)(90 * k), B = y + (int)(48 * k) }; int aw = area.Rt - area.L, ah = area.B - area.T;
            var look = await Task.Run(delegate { return Watch(area, 2000); }); Frames("spin on the screen", look, 200, 2000); Save("disc-" + name + "-" + n + "-spin.png", look, aw, ah, 200, 2000, 5);
            for (int i = 0; i < 3; i++) { var t = Task.Run(delegate { return Watch(area, 1300); }); await Task.Delay(200); await Change(b); look = await t; Frames("turn over on the screen", look, 750, 1250); await Task.Delay(700); }
            Save("disc-" + name + "-" + n + "-turn.png", look, aw, ah, 200, 1100, 15);
            app.Media.Current.Playing = false; b.Update(); await Task.Delay(500); Say("paused", await Measure(4000, null)); b.Close(); await Task.Delay(300);
        }
    }
}
