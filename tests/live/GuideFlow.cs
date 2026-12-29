// Walks the whole Spotify guide on every connected screen, with the real clipboard (text is put back) and a made-up Spotify and browser.
// Doesn't touch the running app. Usage: GuideFlow.exe
using System; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Http; using System.Reflection; using System.Runtime.InteropServices; using System.Threading; using System.Threading.Tasks; using System.Windows; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class GuideFlow
{
    [StructLayout(LayoutKind.Sequential)] struct MI { public int cb; public RectI Mon, Work; public uint F; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RectI r);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MI i);
    const string Good = "0123456789abcdef0123456789abcdef", Secret = "ffffffffffffffffffffffffffffffff";
    sealed class Store : ITokenStore { public string J; public string Load() { return J; } public void Save(string j) { J = j; } public void Clear() { J = null; } }
    sealed class Web : HttpMessageHandler
    {
        public bool Down; public int Checks;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            await Task.Delay(60); if (Down) throw new HttpRequestException("down");
            if (!m.RequestUri.AbsoluteUri.Contains("/api/token")) return R(200, "{\"queue\":[]}");
            string b = await m.Content.ReadAsStringAsync(); if (b.Contains("code=x&")) Checks++;
            if (!b.Contains(Good)) return R(400, "{\"error\":\"invalid_client\"}");
            return b.Contains("code=x&") ? R(400, "{\"error\":\"invalid_grant\"}") : R(200, "{\"access_token\":\"a\",\"refresh_token\":\"r\",\"scope\":\"user-modify-playback-state\",\"expires_in\":3600}");
        }
        static HttpResponseMessage R(int s, string b) { return new HttpResponseMessage((HttpStatusCode)s) { Content = new StringContent(b) }; }
    }
    static int fail; static readonly List<string> opened = new List<string>();
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static void Set(object o, string n, object v) { o.GetType().GetProperty(n).SetValue(o, v, null); }
    const BindingFlags P = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Call(object o, string n, params object[] a) { return o.GetType().GetMethod(n, P).Invoke(o, a); }
    static async Task<bool> Until(Func<bool> f) { for (int i = 0; i < 100; i++) { if (f()) return true; await Task.Delay(30); } return false; }
    static async Task Copy(string s) { for (int i = 0; i < 10; i++) { try { Clipboard.SetText(s); return; } catch (Exception) { } await Task.Delay(50); } throw new Exception("clipboard busy"); }
    static string Text() { try { return Clipboard.GetText(); } catch (Exception) { return null; } }
    static async Task<string> Answer(string tail)
    {
        string u = opened[opened.Count - 1], st = u.Substring(u.IndexOf("&state=") + 7); st = st.Substring(0, st.IndexOf('&'));
        using (var c = new HttpClient()) return await c.GetStringAsync("http://127.0.0.1:43821/callback?" + tail + "&state=" + st);
    }

    [STAThread] static int Main()
    {
        string file = Path.Combine(Settings.Folder, "settings.json"), old = File.Exists(file) ? File.ReadAllText(file) : null, clip = Text();
        if (string.IsNullOrEmpty(clip) && Clipboard.GetDataObject() != null && Clipboard.GetDataObject().GetFormats().Length > 0) { Console.WriteLine("the clipboard holds something that is not text: not touched, nothing tested"); return 9; }
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; App.Opener = delegate(string u) { opened.Add(u); };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        app.Startup += async delegate { try { await Run(app); } catch (Exception e) { Ok(false, e.ToString()); } app.Shutdown(); };
        try { app.Run(); } finally { if (old != null) File.WriteAllText(file, old); else if (File.Exists(file)) File.Delete(file); try { if (!string.IsNullOrEmpty(clip)) Clipboard.SetText(clip); else Clipboard.Clear(); } catch (Exception) { } }
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }

    static async Task Run(App app)
    {
        S.Use("he"); Set(app, "Media", new MediaService(app.Dispatcher));
        var bars = new List<IntPtr> { FindWindow("Shell_TrayWnd", null) }; IntPtr h = IntPtr.Zero; while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) bars.Add(h);
        foreach (IntPtr bar in bars)
        {
            opened.Clear(); var web = new Web(); var store = new Store(); Set(app, "Settings", new Settings { SpotifyLater = true }); Set(app, "Spotify", new SpotifyService(new SpotifyClient(store, web, delegate { return DateTime.UtcNow; })));
            app.Media.GetType().GetProperty("Current").SetValue(app.Media, null, null); var fly = new FlyoutWindow(app); typeof(App).GetField("flyout", P).SetValue(app, fly);
            RectI b; GetWindowRect(bar, out b); double k = GetDpiForWindow(bar) / 96.0; var mi = new MI { cb = 40 }; GetMonitorInfo(MonitorFromWindow(bar, 2), ref mi); int left = b.Left + (int)(8 * k);
            var at = new TaskbarState { Taskbar = bar, Primary = bar == bars[0], Scale = k, Placement = new Placement { Mode = BarMode.Full, Rect = new RectI(left, b.Top, left + (int)(295 * k), b.Bottom) } };
            Func<GuideWindow> guide = delegate { return (GuideWindow)typeof(App).GetField("guide", P).GetValue(app); };
            Func<string, bool> inside = delegate(string n) { RectI r; GetWindowRect(guide().Handle, out r); bool ok = r.Left >= mi.Work.Left && r.Top >= mi.Work.Top && r.Right <= mi.Work.Right && r.Bottom <= mi.Work.Bottom; Ok(ok, n + ": inside its screen " + r); return ok; };
            Console.WriteLine("screen " + mi.Work + " scale " + k);

            app.ConnectSpotify(at); var g = guide(); await Task.Delay(150); Ok(g.IsVisible && g.Page == GuidePage.Start, "opens on the first page"); inside("first page");
            app.ConnectSpotify(at); Ok(guide() == g, "asking again keeps the same window");
            Call(g, "GoFromStart"); await Task.Delay(100); Ok(g.Page == GuidePage.Step1 && opened[0] == "https://developer.spotify.com/dashboard/create" && Text() == "My taskbar player", "step 1: opens the form and copies the name"); inside("step 1");
            Call(g, "GoStep2"); await Task.Delay(100); Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri, "step 2: copies the address"); inside("step 2");
            await Copy("just some text"); await Task.Delay(250); Ok(g.Page == GuidePage.Step2 && web.Checks == 0, "other text is ignored and not sent");
            await Copy(Secret); Ok(await Until(delegate { return g.Page == GuidePage.Step3; }) && web.Checks == 1 && opened.Count == 1, "a wrong number is refused, no browser"); inside("step 3");
            web.Down = true; await Copy(Good); await Task.Delay(500); Ok(g.Page == GuidePage.Step3 && string.IsNullOrEmpty(app.Settings.SpotifyClientId), "no network: waits, saves nothing"); web.Down = false;
            await Copy("https://developer.spotify.com/dashboard/" + Good); Ok(await Until(delegate { return opened.Count == 2; }) && g.Page == GuidePage.Approve && opened[1].Contains("client_id=" + Good), "the page address works as well: asks for approval"); inside("approval");
            Call(g, "GoFix"); await Task.Delay(300); Ok(g.Page == GuidePage.Fix && opened[2] == "https://developer.spotify.com/dashboard/" + Good && Text() == SpotifyClient.RedirectUri && !app.Spotify.Connecting, "forgot Add: opens the app's page and copies the address"); inside("fix");
            var t = (Task)Call(g, "StartConnectAsync", Good); Ok(await Until(delegate { return opened.Count == 4; }), "tries again"); await Answer("error=access_denied"); await t; Ok(g.Page == GuidePage.Approve && !app.Spotify.IsConnected, "refused in the browser: offers to try again");
            t = (Task)Call(g, "StartConnectAsync", Good); await Until(delegate { return opened.Count == 5; }); string page = await Answer("code=real"); await t; Ok(app.Spotify.IsConnected && g.Page == GuidePage.Done && page.Contains("Approved") && !app.Settings.SpotifyLater, "approved: connected"); inside("done");
            int checks = web.Checks; await Copy(Secret); await Task.Delay(400); Ok(web.Checks == checks, "stops looking at the clipboard once connected (" + checks + " -> " + web.Checks + " checks)"); g.Close(); await Copy(Secret); await Task.Delay(200); Ok(web.Checks == checks && guide() == null, "closed: nothing is read");

            // half a year later: one click, and the queue opens by itself
            store.J = null; app.Spotify.Disconnect(); opened.Clear(); app.Media.GetType().GetProperty("Current").SetValue(app.Media, new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = "Song", Artist = "A" }, null);
            app.ConnectSpotify(at); g = guide(); Ok(await Until(delegate { return opened.Count == 1; }) && g.Page == GuidePage.Approve, "reconnect: straight to the approval"); await Answer("code=real"); Ok(await Until(delegate { return guide() == null && fly.IsVisible; }), "the queue opens by itself"); Ok(!fly.ShowsSettings, "on the queue page"); fly.CloseIt();
            // closing half way
            app.Spotify.Disconnect(); app.ConnectSpotify(at); await Until(delegate { return app.Spotify.Connecting; }); guide().Close(); Ok(await Until(delegate { return !app.Spotify.Connecting; }) && guide() == null, "closing half way cancels");
            app.Settings.SpotifyClientId = Secret; app.ConnectSpotify(at); Ok(await Until(delegate { return guide().Page == GuidePage.Start; }) && app.Settings.SpotifyClientId == null, "a saved number Spotify no longer knows: starts over"); guide().Close(); fly.CloseForGood();
        }
    }
}
