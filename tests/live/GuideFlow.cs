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
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    const string Good = "0123456789abcdef0123456789abcdef", Good2 = "fedcba9876543210fedcba9876543210", Secret = "ffffffffffffffffffffffffffffffff", Secret2 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
    sealed class Store : ITokenStore { public string J; public string Load() { return J; } public void Save(string j) { J = j; } public void Clear() { J = null; } }
    sealed class Web : HttpMessageHandler
    {
        public bool Down, WeirdCheck, CheckHeld, RefreshInvalidGrant; public int Checks, Queues; public string HoldId, FailCheckFor; public TaskCompletionSource<bool> HoldCheck, HoldQueue;
        public HashSet<string> ValidIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Good };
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
            if (b.Contains("grant_type=refresh_token"))
            {
                if (RefreshInvalidGrant) return R(400, "{\"error\":\"invalid_grant\"}");
                return R(200, "{\"access_token\":\"a\",\"refresh_token\":\"r\",\"scope\":\"user-modify-playback-state\",\"expires_in\":3600}");
            }
            if (b.Contains("code=x&"))
            {
                Checks++;
                if (HoldId != null && b.Contains(HoldId) && HoldCheck != null) { CheckHeld = true; await HoldCheck.Task; }
                if (FailCheckFor != null && b.Contains(FailCheckFor)) return R(500, "");
                if (WeirdCheck) return R(400, "{\"error\":\"invalid_request\"}");
            }
            bool known = false;
            foreach (string id in ValidIds) if (b.Contains(id)) { known = true; break; }
            if (!known) return R(400, "{\"error\":\"invalid_client\"}");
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
    static Button FindAnyBtn(GuideWindow g, string name)
    {
        var list = new List<Button>(); Find((DependencyObject)g.Content, list);
        foreach (Button b in list) if (AutomationProperties.GetName(b) == name) return b;
        return null;
    }
    static string AllText(GuideWindow g)
    {
        var list = new List<TextBlock>(); Find((DependencyObject)g.Content, list);
        string s = ""; foreach (TextBlock t in list) s += t.Text + "\n"; return s;
    }
    static string Msg(GuideWindow g, string name)
    {
        var f = (Func<string>)Field(g, name);
        return f == null ? null : f();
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
            S.Use("he");
            opened.Clear(); var web = new Web(); var store = new Store(); Set(app, "Settings", new Settings { SpotifyLater = true, Language = "he" }); Set(app, "Spotify", new SpotifyService(new SpotifyClient(store, web, delegate { return DateTime.UtcNow; })));
            app.Spotify.ConnectionLost += delegate { Call(app, "OnConnectionLost"); };
            app.Media.GetType().GetProperty("Current").SetValue(app.Media, null, null); typeof(App).GetField("flyout", P).SetValue(app, new FlyoutWindow(app));
            RectI b; GetWindowRect(bar, out b); double k = GetDpiForWindow(bar) / 96.0; var mi = new MI { cb = 40 }; GetMonitorInfo(MonitorFromWindow(bar, 2), ref mi); int left = b.Left + (int)(8 * k);
            var at = new TaskbarState { Taskbar = bar, Primary = bar == bars[0], Scale = k, Placement = new Placement { Mode = BarMode.Full, Rect = new RectI(left, b.Top, left + (int)(295 * k), b.Bottom) } };
            Func<GuideWindow> guide = delegate { return (GuideWindow)typeof(App).GetField("guide", P).GetValue(app); };
            Func<FlyoutWindow> fly = delegate { return (FlyoutWindow)typeof(App).GetField("flyout", P).GetValue(app); };
            Func<string, bool> inside = delegate(string n) { RectI r; GetWindowRect(guide().Handle, out r); bool ok = r.Left >= mi.Work.Left && r.Top >= mi.Work.Top && r.Right <= mi.Work.Right && r.Bottom <= mi.Work.Bottom; Ok(ok, n + ": inside its screen " + r); return ok; };
            Console.WriteLine("screen " + mi.Work + " scale " + k);

            // Welcome: switch language keeps page, callback, does not open flyout or close guide
            bool welcomeDone = false;
            var gw = new GuideWindow(app); SetField(app, "guide", gw); gw.Closed += delegate { if (guide() == gw) SetField(app, "guide", null); };
            gw.OpenWelcome(at, true, delegate { welcomeDone = true; }); await Task.Delay(100);
            FindAnyBtn(gw, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(!S.He && gw.IsVisible && gw.Page == GuidePage.Welcome && gw.FlowDirection == FlowDirection.LeftToRight && AllText(gw).Contains(S.WelcomeTitle) && FindAnyBtn(gw, S.OtherLanguage) != null && FindAnyBtn(gw, S.Close) != null && !welcomeDone && !fly().IsVisible, "welcome: language switch to English keeps state and callback");
            FindAnyBtn(gw, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(S.He && gw.FlowDirection == FlowDirection.RightToLeft && AllText(gw).Contains(S.WelcomeTitle), "welcome: language switch back to Hebrew");
            app.SwitchLanguage(); await Task.Delay(100); Ok(!S.He && guide() == gw && gw.IsVisible && gw.Page == GuidePage.Welcome && !welcomeDone && AllText(gw).Contains(S.WelcomeTitle), "welcome: language changed in the settings keeps the window");
            app.SwitchLanguage(); await Task.Delay(100); fly().CloseIt();
            gw.Close(); Ok(welcomeDone && guide() == null, "welcome: callback still fires on close");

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

            // Step 2: Back copies app name without opening browser, language switch keeps listening & state
            Call(g, "GoStep2"); await Task.Delay(100); Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri, "step 2: copies the address"); inside("step 2");
            FindAnyBtn(g, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(!S.He && g.Page == GuidePage.Step2 && g.FlowDirection == FlowDirection.LeftToRight && (bool)Field(g, "listening") && AllText(g).Contains(S.Step2Title), "step 2: language switch keeps page and clipboard listening");
            FindAnyBtn(g, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(S.He && g.Page == GuidePage.Step2 && AllText(g).Contains(S.Step2Title), "step 2: language switch back to Hebrew");
            Call(g, "GoStep1"); await Task.Delay(100); Ok(g.Page == GuidePage.Step1 && Text() == "My taskbar player" && opened.Count == 1, "step 2 back: copies app name without opening browser");
            Call(g, "GoStep2"); await Task.Delay(100); Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri, "step 2 again: copies the address");

            // Step 2: non-ID ignored, wrong ID and network failure stay on Step 2
            await Copy("just some text"); await Task.Delay(250); Ok(g.Page == GuidePage.Step2 && web.Checks == 0, "other text is ignored and not sent");
            await Copy(Secret); Ok(await Until(delegate { return web.Checks == 1 && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Step2 && opened.Count == 1 && Field(g, "statusMsg") == null, "step 2: wrong number stays on step 2 without message");
            web.Down = true; await Copy(Good); await Task.Delay(350); Ok(g.Page == GuidePage.Step2 && Field(g, "statusMsg") == null && string.IsNullOrEmpty(app.Settings.SpotifyClientId), "step 2: no network stays on step 2");
            await Copy(Secret2); await Task.Delay(250); await Until(delegate { return !(bool)Field(g, "checking"); }); web.Down = false;

            // Step 2 -> Step 3 button reads clipboard once; Step 3 links order and behaviour
            int c0 = web.Checks; Call(g, "GoStep3");
            Ok(await Until(delegate { return web.Checks == c0 + 1 && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Step3 && Msg(g, "statusMsg") == S.WrongId, "step 2 -> step 3 button reads clipboard once"); inside("step 3");
            var step3Btns = new List<Button>(); Find((DependencyObject)Field(g, "body"), step3Btns);
            var linkNames = new List<string>();
            foreach (Button btn in step3Btns) { string nm = AutomationProperties.GetName(btn); if (nm == S.OpenAgain || nm == S.Back || nm == S.PasteLink) linkNames.Add(nm); }
            Ok(linkNames.Count == 3 && linkNames[0] == S.OpenAgain && linkNames[1] == S.Back && linkNames[2] == S.PasteLink, "step 3 links order: OpenAgain, Back, PasteLink");
            int beforeDash = opened.Count; FindBtn(g, S.OpenAgain).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(opened.Count == beforeDash + 1 && opened[beforeDash] == "https://developer.spotify.com/dashboard/", "step 3 OpenAgain opens dashboard");
            FindBtn(g, S.Back).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(g.Page == GuidePage.Step2 && Text() == SpotifyClient.RedirectUri && Field(g, "statusMsg") == null && Field(g, "retryCheckId") == null, "step 3 Back goes to step 2 and clears status");

            // Step 3: network error, 3s wrong-ID repeat block, paste box keeps text & always checks, language switch with error & paste box, newer ID replaces running check
            Call(g, "GoStep3"); await Task.Delay(100);
            web.Down = true; await Copy(Good); Ok(await Until(delegate { return (string)Field(g, "retryCheckId") == Good && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Step3 && string.IsNullOrEmpty(app.Settings.SpotifyClientId), "step 3: no network waits, saves nothing"); web.Down = false;
            SetField(g, "lastWrongHash", null); int c1 = web.Checks; await Copy(Secret);
            Ok(await Until(delegate { return web.Checks == c1 + 1 && !(bool)Field(g, "checking"); }) && Msg(g, "statusMsg") == S.WrongId, "step 3: wrong number shows message");
            await Copy("x"); await Task.Delay(100); await Copy(Secret); await Task.Delay(250);
            Ok(web.Checks == c1 + 1, "repeat wrong ID blocked within 3s");
            FindBtn(g, S.PasteLink).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(FindBtn(g, S.OpenAgain) != null && FindBtn(g, S.Back) != null, "step 3 links stay shown with paste box open");
            var boxes = new List<TextBox>(); Find((DependencyObject)Field(g, "body"), boxes); TextBox paste = boxes[0];
            paste.Text = Secret;
            Ok(await Until(delegate { return web.Checks == c1 + 2 && !(bool)Field(g, "checking"); }) && paste.Text == Secret, "paste box always checks and keeps text");
            FindAnyBtn(g, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(!S.He && g.Page == GuidePage.Step3 && Msg(g, "statusMsg") == S.WrongId && AllText(g).Contains(S.WrongId) && paste.Text == Secret, "step 3: language switch translates error and keeps paste box text");
            FindAnyBtn(g, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(S.He && g.Page == GuidePage.Step3 && Msg(g, "statusMsg") == S.WrongId && AllText(g).Contains(S.WrongId) && paste.Text == Secret, "step 3: language switch back to Hebrew");
            SetField(g, "lastWrongAt", Environment.TickCount - 4000); await Copy("x"); await Task.Delay(100); await Copy(Secret);
            Ok(await Until(delegate { return web.Checks == c1 + 3 && !(bool)Field(g, "checking"); }), "wrong ID allowed again after 3s");

            web.HoldId = Secret; web.HoldCheck = new TaskCompletionSource<bool>(); web.CheckHeld = false;
            paste.Text = "x"; paste.Text = Secret;
            Ok(await Until(delegate { return web.CheckHeld; }) && (bool)Field(g, "checking") && paste.Text == Secret, "paste box keeps text while checking");
            int beforeApprove = opened.Count; await Copy("https://developer.spotify.com/dashboard/" + Good);
            Ok(await Until(delegate { return opened.Count == beforeApprove + 1; }) && g.Page == GuidePage.Approve && opened[beforeApprove].Contains("client_id=" + Good), "newer ID replaces running check and asks for approval");
            web.HoldCheck.SetResult(true); web.HoldId = null; await Task.Delay(150);
            Ok(g.Page == GuidePage.Approve, "late result from replaced check is ignored"); inside("approval");

            // Approve: language switch during a running sign-in keeps sign-in running without restarting
            int beforeApproveLang = opened.Count; string authBefore = app.Spotify.AuthorizeUrl;
            FindAnyBtn(g, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(!S.He && g.Page == GuidePage.Approve && app.Spotify.Connecting && opened.Count == beforeApproveLang && app.Spotify.AuthorizeUrl == authBefore && AllText(g).Contains(S.ApproveTitle) && (string)Field(g, "activeClientId") == Good, "approve: language switch during sign-in keeps running sign-in");
            FindAnyBtn(g, S.OtherLanguage).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(S.He && g.Page == GuidePage.Approve && app.Spotify.Connecting && opened.Count == beforeApproveLang && AllText(g).Contains(S.ApproveTitle), "approve: language switch back to Hebrew");

            // Fix, refusal, and approval (moves to Done without waiting for RefreshAsync)
            int oFix = opened.Count; Call(g, "GoFix"); await Task.Delay(300); Ok(g.Page == GuidePage.Fix && opened[oFix] == "https://developer.spotify.com/dashboard/" + Good && Text() == SpotifyClient.RedirectUri && !app.Spotify.Connecting, "forgot Add: opens the app's page and copies the address"); inside("fix");
            int oTry = opened.Count; var t = (Task)Call(g, "StartConnectAsync", Good); Ok(await Until(delegate { return opened.Count == oTry + 1; }), "tries again"); await Answer("error=access_denied"); await t; Ok(g.Page == GuidePage.Approve && !app.Spotify.IsConnected, "refused in the browser: offers to try again");
            web.HoldQueue = new TaskCompletionSource<bool>();
            int oOk = opened.Count; t = (Task)Call(g, "StartConnectAsync", Good); await Until(delegate { return opened.Count == oOk + 1; }); string page = await Answer("code=real"); await t;
            Ok(app.Spotify.IsConnected && g.Page == GuidePage.Done && page.Contains("All done!") && !app.Settings.SpotifyLater, "approved: connected without waiting for queue refresh"); inside("done");
            web.HoldQueue.SetResult(true); web.HoldQueue = null; Ok(await Until(delegate { return web.Queues > 0; }), "Done started queue refresh in background");
            int checks = web.Checks; await Copy(Secret); await Task.Delay(400); Ok(web.Checks == checks, "stops looking at the clipboard once connected (" + checks + " -> " + web.Checks + " checks)"); g.Close(); await Copy(Secret); await Task.Delay(200); Ok(web.Checks == checks && guide() == null, "closed: nothing is read");

            // half a year later: one click, and the queue opens by itself
            store.J = null; app.Spotify.Disconnect(); opened.Clear(); app.Media.GetType().GetProperty("Current").SetValue(app.Media, new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = "Song", Artist = "A" }, null);
            app.ConnectSpotify(at); g = guide(); Ok(await Until(delegate { return opened.Count == 1; }) && g.Page == GuidePage.Approve, "reconnect: straight to the approval"); await Answer("code=real"); Ok(await Until(delegate { return guide() == null && fly().IsVisible; }), "the queue opens by itself"); Ok(!fly().ShowsSettings, "on the queue page"); fly().CloseIt();
            // unexpected check answer on saved ID still proceeds to sign-in
            app.Spotify.Disconnect(); opened.Clear(); web.WeirdCheck = true; app.ConnectSpotify(at); Ok(await Until(delegate { return opened.Count == 1; }) && guide().Page == GuidePage.Approve, "saved ID with unexpected check answer still signs in"); web.WeirdCheck = false; guide().Close(); await Until(delegate { return !app.Spotify.Connecting; });
            // startOver = true while a guide is open closes it and opens a fresh one
            app.Spotify.Disconnect(); app.ConnectSpotify(at); var gOld = guide(); await Until(delegate { return app.Spotify.Connecting; });
            app.ConnectSpotify(at, true); var gNew = guide();
            Ok(gNew != null && gNew != gOld && gNew.Page == GuidePage.Start && !gOld.IsVisible, "startOver closes open guide and opens a fresh one");
            Ok(await Until(delegate { return !app.Spotify.Connecting; }), "startOver cancelled previous sign-in"); gNew.Close();
            // the language changes in the panel's settings while the approval is open
            app.Spotify.Disconnect(); app.Settings.SpotifyClientId = Good; app.ConnectSpotify(at); g = guide(); await Until(delegate { return app.Spotify.Connecting; });
            app.SwitchLanguage(); await Task.Delay(100); Ok(guide() == g && g.IsVisible && g.Page == GuidePage.Approve && app.Spotify.Connecting && !S.He, "language in settings: same window, page and sign-in"); app.SwitchLanguage(); fly().CloseIt();
            g.Close(); await Until(delegate { return !app.Spotify.Connecting; });
            // closing half way
            app.Spotify.Disconnect(); app.ConnectSpotify(at); await Until(delegate { return app.Spotify.Connecting; }); guide().Close(); Ok(await Until(delegate { return !app.Spotify.Connecting; }) && guide() == null, "closing half way cancels");
            app.Settings.SpotifyClientId = Secret; app.ConnectSpotify(at); Ok(await Until(delegate { return guide().Page == GuidePage.Start; }) && app.Settings.SpotifyClientId == null && AllText(guide()).Contains(S.AppGone), "a saved number Spotify no longer knows: starts over with AppGone"); guide().Close();

            // Renew: waits while Covered, opens without stealing focus, continues to sign-in; deleted app leads to Start with S.AppGone
            app.Media.GetType().GetProperty("Current").SetValue(app.Media, null, null);
            app.Settings.HideWhenIdle = true; app.Settings.SpotifyClientId = Good; opened.Clear();
            var atPri = new TaskbarState { Taskbar = at.Taskbar, Primary = true, Scale = at.Scale, Placement = at.Placement, Covered = true };
            var atVis = new TaskbarState { Taskbar = at.Taskbar, Primary = true, Scale = at.Scale, Placement = at.Placement, Covered = false };
            store.J = "{\"clientId\":\"" + Good + "\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(-1).Ticks + "\"}";
            Set(app, "Spotify", new SpotifyService(new SpotifyClient(store, web, delegate { return DateTime.UtcNow; })));
            app.Spotify.ConnectionLost += delegate { Call(app, "OnConnectionLost"); };
            Call(app, "ApplyStates", new List<TaskbarState> { atPri });
            web.RefreshInvalidGrant = true; await app.Spotify.RefreshAsync(); web.RefreshInvalidGrant = false;
            Ok(app.Spotify.NeedsRepair && guide() == null, "renew: waits while taskbar is covered");
            Call(app, "ApplyStates", new List<TaskbarState> { atVis }); await Task.Delay(150);
            g = guide(); Ok(g != null && g.IsVisible && g.Page == GuidePage.Renew && GetForegroundWindow() != g.Handle, "renew: opens without taking focus once taskbar is visible"); inside("renew");
            FindBtn(g, S.RenewGo).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(await Until(delegate { return opened.Count == 1; }) && g.Page == GuidePage.Approve, "renew: Approve now continues to sign-in");
            await Answer("code=real"); Ok(await Until(delegate { return g.Page == GuidePage.Done; }) && app.Spotify.IsConnected && !app.Spotify.NeedsRepair, "renew: sign-in completes and clears NeedsRepair");
            g.Close(); Call(app, "ApplyStates", new List<TaskbarState>()); app.Settings.HideWhenIdle = false;

            // Renew with deleted app -> Start with AppGone
            app.Settings.SpotifyClientId = Secret; opened.Clear();
            var gDel = new GuideWindow(app); SetField(app, "guide", gDel); gDel.Closed += delegate { if (guide() == gDel) SetField(app, "guide", null); };
            gDel.OpenRenew(at); await Task.Delay(100);
            FindBtn(gDel, S.RenewGo).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(await Until(delegate { return gDel.Page == GuidePage.Start; }) && app.Settings.SpotifyClientId == null && AllText(gDel).Contains(S.AppGone), "renew: deleted app goes to Start with AppGone message");
            gDel.Close();

            // The app the keys belong to is gone: the keys go too, so nothing is told again
            store.J = "{\"clientId\":\"" + Secret + "\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}";
            Set(app, "Spotify", new SpotifyService(new SpotifyClient(store, web, delegate { return DateTime.UtcNow; }))); app.Settings.SpotifyClientId = Secret;
            Ok(app.Spotify.IsConnected, "gone: keys are there at first"); app.ConnectSpotify(at);
            Ok(await Until(delegate { return guide().Page == GuidePage.Start; }) && !app.Spotify.IsConnected && store.J == null, "gone: its keys are deleted"); guide().Close();

            // Existing app flow
            app.Spotify.Disconnect(); app.Settings.SpotifyClientId = null; opened.Clear();
            app.ConnectSpotify(at); g = guide(); await Task.Delay(100);
            FindBtn(g, S.HaveApp).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(g.Page == GuidePage.Existing && opened.Count == 1 && opened[0] == "https://developer.spotify.com/dashboard", "existing: opens dashboard and goes to Existing page"); inside("existing");
            int cEx = web.Checks; await Copy("x"); await Task.Delay(80); await Copy(Secret);
            Ok(await Until(delegate { return web.Checks == cEx + 1 && !(bool)Field(g, "checking"); }) && g.Page == GuidePage.Existing && Msg(g, "statusMsg") == S.WrongId, "existing: wrong ID stays on Existing with message");
            FindBtn(g, S.Back).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(g.Page == GuidePage.Start, "existing: Back returns to Start");
            FindBtn(g, S.HaveApp).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            int oEx = opened.Count; await Copy(Good);
            Ok(await Until(delegate { return opened.Count == oEx + 1; }) && g.Page == GuidePage.Approve, "existing: valid ID proceeds to Approve");
            g.Close(); await Until(delegate { return !app.Spotify.Connecting; });

            // Extra: shown when replacing an ID and old ID still exists (even if Spotify is playing); not shown when old ID gone or check fails
            web.ValidIds.Add(Good2);
            app.Spotify.Disconnect(); app.Settings.SpotifyClientId = Good; opened.Clear();
            app.Media.GetType().GetProperty("Current").SetValue(app.Media, new NowPlaying { AppId = "Spotify.exe", AppName = "Spotify", Title = "Song", Artist = "A" }, null);
            app.ConnectSpotify(at, true); g = guide(); await Task.Delay(100);
            FindBtn(g, S.HaveApp).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            int oRep = opened.Count; await Copy(Good2);
            Ok(await Until(delegate { return opened.Count == oRep + 1; }) && g.Page == GuidePage.Approve, "extra: new ID proceeds to Approve");
            await Answer("code=real");
            Ok(await Until(delegate { return g.Page == GuidePage.Extra; }) && AllText(g).Contains(S.ExtraTitle) && AllText(g).Contains(Good2.Substring(28)), "extra: shown instead of closing when old ID still exists"); inside("extra");
            int oOpen = opened.Count; FindBtn(g, S.ExtraOpen).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(opened.Count == oOpen + 1 && opened[oOpen] == "https://developer.spotify.com/dashboard/" + Good, "extra: Open Spotify opens replaced ID page");
            FindBtn(g, S.Finish).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            Ok(guide() == null, "extra: Finish closes guide");

            // Closed before the approval: the replaced app is still remembered, and a new start leaves an old "all set" page
            app.Media.GetType().GetProperty("Current").SetValue(app.Media, null, null);
            app.Spotify.Disconnect(); app.Settings.SpotifyClientId = Good; opened.Clear();
            app.ConnectSpotify(at, true); g = guide(); await Task.Delay(100);
            FindBtn(g, S.HaveApp).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            oRep = opened.Count; await Copy("x"); await Task.Delay(80); await Copy(Good2); await Until(delegate { return opened.Count == oRep + 1; });
            g.Close(); await Until(delegate { return !app.Spotify.Connecting; }); oRep = opened.Count;
            app.ConnectSpotify(at); g = guide(); await Until(delegate { return opened.Count == oRep + 1; }); await Answer("code=real");
            Ok(await Until(delegate { return g.Page == GuidePage.Extra; }) && app.Settings.SpotifyPreviousId == null, "extra: remembered after closing half way"); g.Close();
            app.Spotify.Disconnect(); oRep = opened.Count; app.ConnectSpotify(at); g = guide(); await Until(delegate { return opened.Count == oRep + 1; }); await Answer("code=real");
            await Until(delegate { return g.Page == GuidePage.Done; }); app.Spotify.Disconnect(); app.ConnectSpotify(at);
            Ok(guide() != g && await Until(delegate { return guide().Page == GuidePage.Approve; }), "done page left open: connecting again starts over"); guide().Close(); await Until(delegate { return !app.Spotify.Connecting; });

            // Extra not shown when old ID is gone
            app.Media.GetType().GetProperty("Current").SetValue(app.Media, null, null);
            web.ValidIds.Remove(Good);
            app.Spotify.Disconnect(); app.Settings.SpotifyClientId = Good; opened.Clear();
            app.ConnectSpotify(at, true); g = guide(); await Task.Delay(100);
            FindBtn(g, S.HaveApp).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            oRep = opened.Count; await Copy("x"); await Task.Delay(80); await Copy(Good2);
            Ok(await Until(delegate { return opened.Count == oRep + 1; }), "extra gone: approves new ID");
            await Answer("code=real");
            Ok(await Until(delegate { return g.Page == GuidePage.Done; }), "extra: not shown when old ID is gone");
            g.Close();

            // Extra not shown when check of old ID fails
            web.ValidIds.Add(Good); web.FailCheckFor = Good;
            app.Spotify.Disconnect(); app.Settings.SpotifyClientId = Good; opened.Clear();
            app.ConnectSpotify(at, true); g = guide(); await Task.Delay(100);
            FindBtn(g, S.HaveApp).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Task.Delay(100);
            oRep = opened.Count; await Copy("x"); await Task.Delay(80); await Copy(Good2);
            Ok(await Until(delegate { return opened.Count == oRep + 1; }), "extra fail: approves new ID");
            await Answer("code=real");
            Ok(await Until(delegate { return g.Page == GuidePage.Done; }), "extra: not shown when check fails");
            web.FailCheckFor = null; g.Close();

            // OpenExtra from settings opens dashboard list
            opened.Clear(); app.OpenExtra(at); g = guide(); await Task.Delay(100);
            Ok(g.Page == GuidePage.Extra, "OpenExtra opens Extra page");
            FindBtn(g, S.ExtraOpen).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(opened.Count == 1 && opened[0] == "https://developer.spotify.com/dashboard", "OpenExtra: Open Spotify opens dashboard list");
            g.Close(); fly().CloseForGood();
        }
    }
}
