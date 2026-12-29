// Walks the whole Spotify guide on every connected screen, with the real clipboard (text is put back) and a made-up Spotify and browser.
// Doesn't touch the running app. Usage: GuideFlow.exe
using System; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Http; using System.Reflection; using System.Runtime.InteropServices; using System.Threading; using System.Threading.Tasks; using System.Windows; using System.Windows.Automation; using System.Windows.Controls; using System.Windows.Controls.Primitives; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class GuideFlow
{
    [StructLayout(LayoutKind.Sequential)] struct MI { public int cb; public RectI Mon, Work; public uint F; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RectI r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MI i);
    const string Good = "0123456789abcdef0123456789abcdef", Secret = "ffffffffffffffffffffffffffffffff", Secret2 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
    sealed class Store : ITokenStore { public string J; public string Load() { return J; } public void Save(string j) { J = j; } public void Clear() { J = null; } }
    sealed class Web : HttpMessageHandler
    {
        public bool Down, WeirdCheck, CheckHeld; public int Checks, Queues; public string HoldId; public TaskCompletionSource<bool> HoldCheck, HoldQueue;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
        {
            await Task.Delay(60); if (Down) throw new HttpRequestException("down");
            if (!m.RequestUri.AbsoluteUri.Contains("/api/token"))
            {
                Queues++;
                if (HoldQueue != null) await HoldQueue.Task;
                return R(200, "{\"queue\":[]}");
            }
            string b = await m.Content.ReadAsStringAsync();
            if (b.Contains("code=x&"))
            {
                Checks++;
                if (HoldId != null && b.Contains(HoldId) && HoldCheck != null) { CheckHeld = true; await HoldCheck.Task; }
                if (WeirdCheck) return R(400, "{\"error\":\"invalid_request\"}");
            }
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
    static object Field(object o, string n) { return o.GetType().GetField(n, P).GetValue(o); }
    static void SetField(object o, string n, object v) { o.GetType().GetField(n, P).SetValue(o, v); }
    static void Find<T>(DependencyObject root, List<T> list) where T : class
    {
        var t = root as T; if (t != null) list.Add(t);
        foreach (object c in LogicalTreeHelper.GetChildren(root)) { var d = c as DependencyObject; if (d != null) Find(d, list); }
    }
    static Button FindBtn(GuideWindow g, string name)
    {
        var list = new List<Button>(); Find((DependencyObject)Field(g, "body"), list);
        foreach (Button b in list) if (AutomationProperties.GetName(b) == name) return b;
        return null;
    }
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
        string clip = Text();
        if (string.IsNullOrEmpty(clip) && Clipboard.GetDataObject() != null && Clipboard.GetDataObject().GetFormats().Length > 0) { Console.WriteLine("the clipboard holds something that is not text: not touched, nothing tested"); return 9; }
        string tmp = Path.Combine(Path.GetTempPath(), "TaskbarPlayer-guide-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp); Settings.FolderForTests = tmp;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; App.Opener = delegate(string u) { opened.Add(u); };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        app.Startup += async delegate { try { await Run(app); } catch (Exception e) { Ok(false, e.ToString()); } app.Shutdown(); };
        try { app.Run(); } finally { Settings.FolderForTests = null; try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (Exception) { } try { if (!string.IsNullOrEmpty(clip)) Clipboard.SetText(clip); else Clipboard.Clear(); } catch (Exception) { } }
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

            // Reanchor: unchanged, shifted taskbar rect, userMoved on screen, userMoved off screen
            RectI r0, r1, r2, r3; GetWindowRect(g.Handle, out r0);
            g.Reanchor(at); GetWindowRect(g.Handle, out r1); Ok(r1.Same(r0), "reanchor: unchanged keeps position");
            int shift = (mi.Work.Left + mi.Work.Right) / 2 - (at.Placement.Rect.Left + at.Placement.Rect.Right) / 2;
            var shifted = new TaskbarState { Taskbar = at.Taskbar, Primary = at.Primary, Scale = at.Scale, Placement = new Placement { Mode = at.Placement.Mode, OpensUp = at.Placement.OpensUp, Rect = new RectI(at.Placement.Rect.Left + shift, at.Placement.Rect.Top, at.Placement.Rect.Right + shift, at.Placement.Rect.Bottom) } };
            g.Reanchor(shifted); GetWindowRect(g.Handle, out r2); Ok((shift == 0 || !r2.Same(r0)) && inside("reanchor shifted"), "reanchor: moves when taskbar rect changes");
            SetField(g, "userMoved", true); g.Reanchor(at); GetWindowRect(g.Handle, out r3); Ok(r3.Same(r2), "reanchor: keeps userMoved window on screen");
            SetWindowPos(g.Handle, IntPtr.Zero, -25000, -25000, 0, 0, 1 | 4 | 0x10);
            g.Reanchor(at); Ok(inside("reanchor off-screen") && !(bool)Field(g, "userMoved"), "reanchor: brings off-screen userMoved window back");

            // Step 1: ignores clipboard
            Call(g, "GoFromStart"); await Task.Delay(100); Ok(g.Page == GuidePage.Step1 && opened[0] == "https://developer.spotify.com/dashboard/create" && Text() == "My taskbar player", "step 1: opens the form and copies the name"); inside("step 1");
            await Copy(Good); await Task.Delay(250); Ok(g.Page == GuidePage.Step1 && web.Checks == 0, "step 1: ignores clipboard");

            // Step 2: Back copies app name without opening browser
            Call(g, "GoStep2"); await Task.Delay(100); Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri, "step 2: copies the address"); inside("step 2");
            Call(g, "GoStep1"); await Task.Delay(100); Ok(g.Page == GuidePage.Step1 && Text() == "My taskbar player" && opened.Count == 1, "step 2 back: copies app name without opening browser");
            Call(g, "GoStep2"); await Task.Delay(100); Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri, "step 2 again: copies the address");

            // Step 2: non-ID ignored, wrong ID and network failure stay on Step 2
            await Copy("just some text"); await Task.Delay(250); Ok(g.Page == GuidePage.Step2 && web.Checks == 0, "other text is ignored and not sent");
            await Copy(Secret); Ok(await Until(delegate { return web.Checks == 1 && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Step2 && opened.Count == 1 && Field(g, "statusMsg") == null, "step 2: wrong number stays on step 2 without message");
            web.Down = true; await Copy(Good); await Task.Delay(350); Ok(g.Page == GuidePage.Step2 && Field(g, "statusMsg") == null && string.IsNullOrEmpty(app.Settings.SpotifyClientId), "step 2: no network stays on step 2");
            await Copy(Secret2); await Task.Delay(250); await Until(delegate { return !(bool)Field(g, "checking"); }); web.Down = false;

            // Step 2 -> Step 3 button reads clipboard once; Step 3 links order and behaviour
            int c0 = web.Checks; Call(g, "GoStep3");
            Ok(await Until(delegate { return web.Checks == c0 + 1 && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Step3 && (string)Field(g, "statusMsg") == S.WrongId, "step 2 -> step 3 button reads clipboard once"); inside("step 3");
            var step3Btns = new List<Button>(); Find((DependencyObject)Field(g, "body"), step3Btns);
            var linkNames = new List<string>();
            foreach (Button btn in step3Btns) { string nm = AutomationProperties.GetName(btn); if (nm == S.OpenAgain || nm == S.Back || nm == S.PasteLink) linkNames.Add(nm); }
            Ok(linkNames.Count == 3 && linkNames[0] == S.OpenAgain && linkNames[1] == S.Back && linkNames[2] == S.PasteLink, "step 3 links order: OpenAgain, Back, PasteLink");
            int beforeDash = opened.Count; FindBtn(g, S.OpenAgain).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(opened.Count == beforeDash + 1 && opened[beforeDash] == "https://developer.spotify.com/dashboard/", "step 3 OpenAgain opens dashboard");
            FindBtn(g, S.Back).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri && Field(g, "statusMsg") == null && Field(g, "retryCheckId") == null, "step 3 Back goes to step 2 and clears status");

            // Step 3: network error, 3s wrong-ID repeat block, paste box keeps text & always checks, newer ID replaces running check
            Call(g, "GoStep3"); await Task.Delay(100);
            web.Down = true; await Copy(Good); Ok(await Until(delegate { return (string)Field(g, "retryCheckId") == Good && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Step3 && string.IsNullOrEmpty(app.Settings.SpotifyClientId), "step 3: no network waits, saves nothing"); web.Down = false;
            SetField(g, "lastWrongHash", null); int c1 = web.Checks; await Copy(Secret);
            Ok(await Until(delegate { return web.Checks == c1 + 1 && !(bool)Field(g, "checking"); }) && (string)Field(g, "statusMsg") == S.WrongId, "step 3: wrong number shows message");
            await Copy("x"); await Task.Delay(100); await Copy(Secret); await Task.Delay(250);
            Ok(web.Checks == c1 + 1, "repeat wrong ID blocked within 3s");
            FindBtn(g, S.PasteLink).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(FindBtn(g, S.OpenAgain) != null && FindBtn(g, S.Back) != null, "step 3 links stay shown with paste box open");
            var boxes = new List<TextBox>(); Find((DependencyObject)Field(g, "body"), boxes); TextBox paste = boxes[0];
            paste.Text = Secret;
            Ok(await Until(delegate { return web.Checks == c1 + 2 && !(bool)Field(g, "checking"); }) && paste.Text == Secret, "paste box always checks and keeps text");
            SetField(g, "lastWrongAt", Environment.TickCount - 4000); await Copy("x"); await Task.Delay(100); await Copy(Secret);
            Ok(await Until(delegate { return web.Checks == c1 + 3 && !(bool)Field(g, "checking"); }), "wrong ID allowed again after 3s");

            web.HoldId = Secret; web.HoldCheck = new TaskCompletionSource<bool>(); web.CheckHeld = false;
            paste.Text = "x"; paste.Text = Secret;
            Ok(await Until(delegate { return web.CheckHeld; }) && (bool)Field(g, "checking") && paste.Text == Secret, "paste box keeps text while checking");
            int beforeApprove = opened.Count; await Copy("https://developer.spotify.com/dashboard/" + Good);
            Ok(await Until(delegate { return opened.Count == beforeApprove + 1; }) && g.Page == GuidePage.Approve && opened[beforeApprove].Contains("client_id=" + Good), "newer ID replaces running check and asks for approval");
            web.HoldCheck.SetResult(true); web.HoldId = null; await Task.Delay(150);
            Ok(g.Page == GuidePage.Approve, "late result from replaced check is ignored"); inside("approval");

            // Fix, refusal, and approval (moves to Done without waiting for RefreshAsync)
            int oFix = opened.Count; Call(g, "GoFix"); await Task.Delay(300); Ok(g.Page == GuidePage.Fix && opened[oFix] == "https://developer.spotify.com/dashboard/" + Good && Text() == SpotifyClient.RedirectUri && !app.Spotify.Connecting, "forgot Add: opens the app's page and copies the address"); inside("fix");
            int oTry = opened.Count; var t = (Task)Call(g, "StartConnectAsync", Good); Ok(await Until(delegate { return opened.Count == oTry + 1; }), "tries again"); await Answer("error=access_denied"); await t; Ok(g.Page == GuidePage.Approve && !app.Spotify.IsConnected, "refused in the browser: offers to try again");
            web.HoldQueue = new TaskCompletionSource<bool>();
            int oOk = opened.Count; t = (Task)Call(g, "StartConnectAsync", Good); await Until(delegate { return opened.Count == oOk + 1; }); string page = await Answer("code=real"); await t;
            Ok(app.Spotify.IsConnected && g.Page == GuidePage.Done && page.Contains("Approved") && !app.Settings.SpotifyLater, "approved: connected without waiting for queue refresh"); inside("done");
            web.HoldQueue.SetResult(true); web.HoldQueue = null; Ok(await Until(delegate { return web.Queues > 0; }), "Done started queue refresh in background");
            int checks = web.Checks; await Copy(Secret); await Task.Delay(400); Ok(web.Checks == checks, "stops looking at the clipboard once connected (" + checks + " -> " + web.Checks + " checks)"); g.Close(); await Copy(Secret); await Task.Delay(200); Ok(web.Checks == checks && guide() == null, "closed: nothing is read");

            // half a year later: one click, and the queue opens by itself
            store.J = null; app.Spotify.Disconnect(); opened.Clear(); app.Media.GetType().GetProperty("Current").SetValue(app.Media, new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = "Song", Artist = "A" }, null);
            app.ConnectSpotify(at); g = guide(); Ok(await Until(delegate { return opened.Count == 1; }) && g.Page == GuidePage.Approve, "reconnect: straight to the approval"); await Answer("code=real"); Ok(await Until(delegate { return guide() == null && fly.IsVisible; }), "the queue opens by itself"); Ok(!fly.ShowsSettings, "on the queue page"); fly.CloseIt();
            // unexpected check answer on saved ID still proceeds to sign-in
            app.Spotify.Disconnect(); opened.Clear(); web.WeirdCheck = true; app.ConnectSpotify(at); Ok(await Until(delegate { return opened.Count == 1; }) && guide().Page == GuidePage.Approve, "saved ID with unexpected check answer still signs in"); web.WeirdCheck = false; guide().Close(); await Until(delegate { return !app.Spotify.Connecting; });
            // startOver = true while a guide is open closes it and opens a fresh one
            app.Spotify.Disconnect(); app.ConnectSpotify(at); var gOld = guide(); await Until(delegate { return app.Spotify.Connecting; });
            app.ConnectSpotify(at, true); var gNew = guide();
            Ok(gNew != null && gNew != gOld && gNew.Page == GuidePage.Start && !gOld.IsVisible, "startOver closes open guide and opens a fresh one");
            Ok(await Until(delegate { return !app.Spotify.Connecting; }), "startOver cancelled previous sign-in"); gNew.Close();
            // closing half way
            app.Spotify.Disconnect(); app.ConnectSpotify(at); await Until(delegate { return app.Spotify.Connecting; }); guide().Close(); Ok(await Until(delegate { return !app.Spotify.Connecting; }) && guide() == null, "closing half way cancels");
            app.Settings.SpotifyClientId = Secret; app.ConnectSpotify(at); Ok(await Until(delegate { return guide().Page == GuidePage.Start; }) && app.Settings.SpotifyClientId == null, "a saved number Spotify no longer knows: starts over"); guide().Close(); fly.CloseForGood();
        }
    }
}
