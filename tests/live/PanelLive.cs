// Opens the real panel on every connected screen and checks that it never leaves that screen. Built against TaskbarPlayer.exe; doesn't touch the
// running app, its settings or Spotify (made-up queue). Usage: PanelLive.exe [screenshot dir]
using System; using System.Collections.Generic; using System.Net; using System.Net.Http; using System.Reflection; using System.Runtime.InteropServices; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Interop;
using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class PanelLive
{
    [StructLayout(LayoutKind.Sequential)] struct MI { public int cb; public RectI Mon, Work; public uint F; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RectI r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MI i);

    sealed class Store : ITokenStore
    {
        public string Load() { return "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}"; }
        public void Save(string j) { } public void Clear() { }
    }
    sealed class Web : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            await Task.Delay(300); string q = "";
            for (int i = 0; i < 20; i++) q += (i == 0 ? "" : ",") + "{\"name\":\"Queue song " + i + "\",\"uri\":\"spotify:track:" + i + "\",\"artists\":[{\"name\":\"Artist\"}]}";
            string body = m.RequestUri.AbsoluteUri.Contains("/contains") ? "[false]" : "{\"currently_playing\":{\"name\":\"Song\",\"uri\":\"spotify:track:x\"},\"queue\":[" + q + "]}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }
    static void Set(object o, string name, object v) { o.GetType().GetProperty(name).SetValue(o, v, null); }

    static int fail; static string shots;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }

    [STAThread] static int Main(string[] a)
    {
        shots = a.Length > 0 ? a[0] : null;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        app.Startup += async delegate { try { await Run(app); } catch (Exception e) { Ok(false, e.ToString()); } app.Shutdown(); };
        app.Run();
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }

    static async Task Run(App app)
    {
        S.Use("he"); Set(app, "Settings", new Settings { Language = "he" }); Set(app, "Media", new MediaService(app.Dispatcher));
        Set(app.Media, "Current", new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = "Song", Artist = "Artist", Playing = true, CanToggle = true, CanNext = true, Duration = TimeSpan.FromMinutes(3), PositionAt = DateTime.UtcNow });
        for (int i = 0; i < 6; i++) app.Media.History.Add(new PlayedItem { Title = "Old song " + i, Artist = "Artist" });

        var bars = new List<IntPtr> { FindWindow("Shell_TrayWnd", null) }; IntPtr h = IntPtr.Zero;
        while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) bars.Add(h);
        Console.WriteLine(bars.Count + " taskbar(s)");
        foreach (IntPtr first in bars) foreach (IntPtr second in bars)
        {
            foreach (bool settings in new[] { false, true })
            {
                // a new panel each time: opened on one screen, closed, opened on another
                Set(app, "Spotify", new SpotifyService(new SpotifyClient(new Store(), new Web(), delegate { return DateTime.UtcNow; })));
                var panel = new FlyoutWindow(app); app.Spotify.Changed += delegate { if (panel.IsVisible) panel.Update(); };
                await Open(app, panel, first, settings, bars.IndexOf(first) + " first" + (settings ? ", settings" : ""));
                if (first != second) await Open(app, panel, second, settings, bars.IndexOf(second) + " after " + bars.IndexOf(first) + (settings ? ", settings" : ""));
                panel.CloseForGood();
            }
            if (first != second)
            {
                Set(app, "Spotify", new SpotifyService(new SpotifyClient(new Store(), new Web(), delegate { return DateTime.UtcNow; })));
                var panel = new FlyoutWindow(app); app.Spotify.Changed += delegate { if (panel.IsVisible) panel.Update(); };
                await Open(app, panel, first, false, bars.IndexOf(first) + " open", true);
                await Open(app, panel, second, true, bars.IndexOf(second) + " while open on " + bars.IndexOf(first) + ", settings", false, first);
                panel.CloseForGood();
            }
        }
        foreach (IntPtr bar in bars) await Low(app, bar, bars.IndexOf(bar) + ", low screen");
    }

    // As if the screen were only 400 units high, with two players: the queue has to scroll inside the panel. Also goes from the settings to the queue while open.
    static async Task Low(App app, IntPtr bar, string name)
    {
        app.Media.Players.Add(new KeyValuePair<string, string>("Spotify.exe", "Spotify")); app.Media.Players.Add(new KeyValuePair<string, string>("Other", "Other"));
        Set(app, "Spotify", new SpotifyService(new SpotifyClient(new Store(), new Web(), delegate { return DateTime.UtcNow; })));
        var panel = new FlyoutWindow(app); app.Spotify.Changed += delegate { if (panel.IsVisible) panel.Update(); };
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic; double scale = GetDpiForWindow(bar) / 96.0;
        RectI b; GetWindowRect(bar, out b); int left = b.Left + (int)(8 * scale); RectI low = new RectI(b.Left, b.Top - (int)(400 * scale), b.Right, b.Top), r;
        panel.OpenAt(new TaskbarState { Taskbar = bar, Scale = scale, Placement = new Placement { Mode = BarMode.Full, Rect = new RectI(left, b.Top, left + (int)(295 * scale), b.Bottom) } }, true);
        typeof(FlyoutWindow).GetField("work", Hidden).SetValue(panel, low); panel.MaxHeight = 400 - 24;
        await Task.Delay(200); panel.ShowPage(false); await app.Spotify.RefreshAsync(); await Task.Delay(500);
        IntPtr h = new WindowInteropHelper(panel).Handle; GetWindowRect(h, out r);
        var list = (System.Windows.Controls.ScrollViewer)typeof(FlyoutWindow).GetField("scroll", Hidden).GetValue(panel);
        double end = list.TranslatePoint(new Point(0, list.ActualHeight), panel).Y;
        Ok(r.Top >= low.Top && r.Bottom <= low.Bottom, name + ": inside " + low + ": " + r);
        Ok(list.ScrollableHeight > 0 && list.ViewportHeight > 30 && end <= panel.ActualHeight, name + ": the queue scrolls inside the panel (shows " + (int)list.ViewportHeight + " of " + (int)list.ExtentHeight + ", ends at " + (int)end + " of " + (int)panel.ActualHeight + ")");
        if (shots != null) using (var bmp = new System.Drawing.Bitmap(r.Width, r.Height)) { using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size); bmp.Save(System.IO.Path.Combine(shots, "low-" + name[0] + ".png")); }
        panel.CloseIt(); panel.CloseForGood(); app.Media.Players.Clear(); await Task.Delay(100);
    }

    static bool Inside(RectI r, RectI w) { return r.Left >= w.Left && r.Top >= w.Top && r.Right <= w.Right && r.Bottom <= w.Bottom; }

    static async Task Open(App app, FlyoutWindow panel, IntPtr bar, bool settings, string name, bool leaveOpen = false, IntPtr fromBar = default(IntPtr))
    {
        RectI b; GetWindowRect(bar, out b); double scale = GetDpiForWindow(bar) / 96.0; var mi = new MI { cb = 40 }; GetMonitorInfo(MonitorFromWindow(bar, 2), ref mi);
        var from = new MI { cb = 40 }; bool hasFrom = fromBar != IntPtr.Zero && GetMonitorInfo(MonitorFromWindow(fromBar, 2), ref from);
        int left = b.Left + (int)(8 * scale); var state = new TaskbarState { Taskbar = bar, Scale = scale, Placement = new Placement { Mode = BarMode.Full, OpensUp = b.Top + b.Bottom >= mi.Mon.Top + mi.Mon.Bottom, Rect = new RectI(left, b.Top, left + (int)(295 * scale), b.Bottom) } };
        IntPtr h = new WindowInteropHelper(panel).Handle; string seen = "", lastRect = ""; int outside = 0; bool stop = false, returned = false; var clock = System.Diagnostics.Stopwatch.StartNew();
        var watch = new Thread(delegate()
        {
            while (!Volatile.Read(ref stop))
            {
                RectI r; if (IsWindowVisible(h) && GetWindowRect(h, out r))
                {
                    bool bad = !Inside(r, mi.Work) && !(hasFrom && !Volatile.Read(ref returned) && Inside(r, from.Work)); if (bad) outside++;
                    string s = r + " dpi " + GetDpiForWindow(h); if (s != lastRect) { lastRect = s; seen += "\n       " + clock.ElapsedMilliseconds + " ms: " + s + (bad ? "  OUTSIDE" : ""); }
                }
                Thread.Sleep(2);
            }
        }) { IsBackground = true }; watch.Start();
        panel.OpenAt(state, settings); Volatile.Write(ref returned, true); var t = app.Spotify.RefreshAsync(); await Task.Delay(1100);
        RectI e; GetWindowRect(h, out e); bool shown = IsWindowVisible(h); Volatile.Write(ref stop, true); watch.Join();
        Console.WriteLine("screen " + name + ", work " + mi.Work + ", scale " + scale + seen);
        Ok(shown, name + ": stays open"); Ok(e.Left >= mi.Work.Left && e.Top >= mi.Work.Top && e.Right <= mi.Work.Right && e.Bottom <= mi.Work.Bottom, name + ": ends inside its screen: " + e);
        Ok(outside == 0, name + ": never seen outside its screen (" + outside + " samples)");
        if (shots != null) using (var bmp = new System.Drawing.Bitmap(mi.Mon.Width / 2, mi.Mon.Height)) { using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(mi.Mon.Left, mi.Mon.Top, 0, 0, bmp.Size); bmp.Save(System.IO.Path.Combine(shots, "panel-" + name.Replace(", ", "-").Replace(' ', '-') + ".png")); }
        if (!leaveOpen) { panel.CloseIt(); await Task.Delay(100); }
    }
}
