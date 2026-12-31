using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle("TASKBAR PLAYER")]
[assembly: AssemblyProduct("TASKBAR PLAYER")]
[assembly: AssemblyCompany("Nadav Elmakias")]
[assembly: AssemblyVersion(TaskbarPlayer.App.Version + ".0")]
[assembly: AssemblyFileVersion(TaskbarPlayer.App.Version + ".0")]

namespace TaskbarPlayer
{
    public sealed class App : Application
    {
        public const string Version = "1.3.1";

        public Settings Settings { get; private set; }
        public MediaService Media { get; private set; }
        public SpotifyService Spotify { get; private set; }

        readonly Dictionary<IntPtr, BarWindow> bars = new Dictionary<IntPtr, BarWindow>();
        List<TaskbarState> states = new List<TaskbarState>();
        TaskbarWatcher watcher;
        FlyoutWindow flyout;
        GuideWindow guide;
        readonly DispatcherTimer spotifyDelay = new DispatcherTimer();
        DispatcherTimer upkeep;
        string lastKey;
        bool wasPlaying;
        int looks, retries;                 // looks: counts the times the looking started over
        bool welcomeStarted, pendingRenew;

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--selftest") return SelfTest(args[1]);
            bool first;
            using (var mutex = new Mutex(true, @"Local\TaskbarPlayer.Single", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TaskbarPlayer.Show"))
            {
                if (!first) { if (!AutoStart.LaunchedByWindows) { Native.AllowSetForegroundWindow(-1); show.Set(); } return 0; }      // the running one opens its panel
                AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { var x = e.ExceptionObject as Exception; if (x != null) Log.Write("fatal", x); };
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e) { Log.Write("ui", e.Exception); e.Handled = true; };
                var wait = ThreadPool.RegisterWaitForSingleObject(show, delegate { app.Dispatcher.BeginInvoke(new Action(app.ShowPanel)); }, null, -1, false);
                app.Startup += delegate { app.Begin(!AutoStart.LaunchedByWindows); };
                int code = app.Run();
                Settings.Flush();
                wait.Unregister(null);
                return code;
            }
        }

        void Begin(bool byUser)
        {
            Ui.LoadStyles(this);
            Settings = Settings.Load(); S.Use(Settings.Language); AppBadge.Spin = Settings.SpinDisc;
            Media = new MediaService(Dispatcher); Spotify = new SpotifyService();
            flyout = new FlyoutWindow(this);
            watcher = new TaskbarWatcher();
            watcher.Changed += delegate(List<TaskbarState> s)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    ApplyStates(s);
                    if (byUser && !Settings.Welcomed && !welcomeStarted)
                    {
                        TaskbarState p = Primary();
                        if (p != null) { welcomeStarted = true; var t = WelcomeAsync(p); }
                    }
                }));
            };
            watcher.ForegroundChanged += delegate { flyout.ForegroundMoved(); };
            watcher.EnsureHooks(); watcher.Start();

            spotifyDelay.Tick += delegate { LookNow(); };
            upkeep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            upkeep.Tick += delegate { watcher.EnsureHooks(); AppBadge.Upkeep(); };                             // explorer may have restarted
            upkeep.Start();
            Media.Changed += MediaChanged; Media.Skipped += Spotify.Moved;
            Spotify.Changed += Refresh;
            Spotify.ConnectionLost += OnConnectionLost;
            SystemEvents.UserPreferenceChanged += OnPreference;
            SystemEvents.DisplaySettingsChanged += OnDisplay;
            var ignored = Media.StartAsync(); WarmPanel();
        }

        void WarmPanel()
        {
            FlyoutWindow f = flyout; var wait = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(2) };
            wait.Tick += delegate { wait.Stop(); f.Warm(); }; wait.Start();
        }

        async System.Threading.Tasks.Task WelcomeAsync(TaskbarState primary)
        {
            var s = await AutoStart.GetAsync();
            if (Settings.Welcomed || guide != null) return;
            bool ask = s == global::Windows.ApplicationModel.StartupTaskState.Disabled;
            var g = new GuideWindow(this);
            guide = g;
            g.Closed += delegate { if (guide == g) guide = null; };
            g.OpenWelcome(Primary() ?? primary, ask, delegate { Settings.Welcomed = true; Settings.Save(); });
        }

        TaskbarState Primary()
        {
            foreach (TaskbarState s in states) if (s.Primary) return s;
            return null;
        }

        TaskbarState StateFor(TaskbarState current)
        {
            if (current != null)
                foreach (TaskbarState s in states) if (s.Taskbar == current.Taskbar) return s;
            return Primary();
        }

        void OnPreference(object o, UserPreferenceChangedEventArgs e) { Dispatcher.BeginInvoke(new Action(delegate { Ui.ApplyTheme(this); watcher.Refresh(); })); }
        void OnDisplay(object o, EventArgs e) { Dispatcher.BeginInvoke(new Action(delegate { flyout.CloseIt(); watcher.Refresh(); })); }

        void MediaChanged()
        {
            NowPlaying n = Media.Current;
            string key = n == null ? null : n.Key; bool cameOrWent = (key == null) != (lastKey == null);
            bool playing = n != null && n.Playing, resumed = playing && !wasPlaying;
            wasPlaying = playing;
            if (key != lastKey)
            {
                lastKey = key; Spotify.TrackChanged();
                if (Spotify.IsConnected && n != null && n.IsSpotify) LookSoon();
            }
            else if (resumed && n.IsSpotify && Spotify.IsConnected && (!Spotify.Settled(n) || !VolumeSettled(n))) LookSoon();      // paused, Spotify may have answered nothing
            if (cameOrWent && Settings.HideWhenIdle) { Arrange(); if (flyout.IsVisible) flyout.Update(); } else Refresh();      // Arrange has updated the players
        }

        /// <summary>False while the open panel has no volume to show although a song plays. Only the panel shows it, so nobody asks without it.</summary>
        bool VolumeSettled(NowPlaying n) { return !flyout.IsVisible || !n.Playing || Spotify.VolumeAccess == VolumeAccess.Ok || Spotify.VolumeAccess == VolumeAccess.Unsupported; }

        /// <summary>Spotify's server lags behind the player.</summary>
        void LookSoon()
        {
            looks++; retries = 0;
            spotifyDelay.Stop(); spotifyDelay.Interval = TimeSpan.FromSeconds(1.5); spotifyDelay.Start();
        }

        /// <summary>Asks at once: just connected, or the panel was opened.</summary>
        public void LookAgain() { looks++; retries = 0; LookNow(); }

        /// <summary>Asks about the song on screen, and again later while the heart still has no answer.</summary>
        async void LookNow()
        {
            spotifyDelay.Stop();
            int mine = looks;
            try
            {
                var volume = flyout.IsVisible && Media.Current != null && Media.Current.IsSpotify ? Spotify.RefreshVolumeAsync() : null;
                await Spotify.RefreshAsync();
                if (volume != null) await System.Threading.Tasks.Task.WhenAny(volume, System.Threading.Tasks.Task.Delay(500));      // usually here already; a slow one doesn't hold back the queue and the heart
                NowPlaying n = Media.Current;
                if (mine != looks || n == null || !n.IsSpotify) return;
                int seconds = SpotifyService.RetryAfter(retries, Spotify.IsConnected, Spotify.Settled(n) && VolumeSettled(n), Spotify.Error ?? Spotify.CheckError);
                if (seconds == 0) return;
                retries++;
                spotifyDelay.Interval = TimeSpan.FromSeconds(seconds); spotifyDelay.Start();
            }
            catch (Exception e) { Log.Write("spotify look", e); }
        }

        void Refresh()
        {
            foreach (BarWindow b in bars.Values) if (b.IsVisible) b.Update();
            if (flyout.IsVisible) flyout.Update();
            if (guide != null && guide.Page == GuidePage.Renew && !Spotify.NeedsRepair) guide.Close();       // it works again by itself
        }

        /// <summary>One player per taskbar that should have one; removes those whose taskbar is gone.</summary>
        void Arrange()
        {
            var alive = new HashSet<IntPtr>(); bool changed = false;
            bool show = Media.Current != null || !Settings.HideWhenIdle;
            foreach (TaskbarState s in states)
            {
                if (!s.Primary && !Settings.AllMonitors) continue;
                alive.Add(s.Taskbar);
                BarWindow b;
                if (!bars.TryGetValue(s.Taskbar, out b)) { b = new BarWindow(this); bars[s.Taskbar] = b; changed = true; }
                b.Apply(s, show);
            }
            foreach (IntPtr k in new List<IntPtr>(bars.Keys))
                if (!alive.Contains(k)) { bars[k].Close(); bars.Remove(k); changed = true; }
            if (changed && watcher != null)
            {
                var map = new Dictionary<IntPtr, IntPtr>();
                foreach (var p in bars) map[p.Key] = p.Value.Handle;
                watcher.SetBars(map);
            }
        }

        void ApplyStates(List<TaskbarState> s)
        {
            states = s; Arrange();
            if (guide != null)
            {
                TaskbarState target = StateFor(guide.Anchor);
                if (target != null) guide.Reanchor(target);
            }
            TryOpenRenew();
        }

        void OnConnectionLost()
        {
            if (Settings.SpotifyLater) { Settings.SpotifyLater = false; Settings.Save(); }      // "Not now" was about the first connection
            pendingRenew = true;
            TryOpenRenew();
        }

        void TryOpenRenew()
        {
            if (!pendingRenew) return;
            if (!Spotify.NeedsRepair || guide != null) { pendingRenew = false; return; }
            TaskbarState target = Primary();
            if (target == null || !target.Visible) return;
            pendingRenew = false;
            var g = new GuideWindow(this);
            guide = g;
            g.Closed += delegate { if (guide == g) guide = null; };
            g.OpenRenew(target);
            Spotify.Told();
        }

        void ToggleLanguage()
        {
            Settings.Language = S.He ? "en" : "he"; Settings.Save(); S.Use(Settings.Language);
            if (flyout != null) { flyout.CloseIt(); flyout.CloseForGood(); }
            flyout = new FlyoutWindow(this); WarmPanel();
            foreach (BarWindow b in bars.Values) b.Close();
            bars.Clear(); Arrange();
        }

        public void SwitchLanguage()
        {
            SwitchGuideLanguage();
            ShowPanel();
        }

        public void SwitchGuideLanguage()
        {
            ToggleLanguage();
            if (guide != null) guide.LanguageChanged();
        }

        public void SettingsChanged() { Settings.Save(); AppBadge.Spin = Settings.SpinDisc; Arrange(); }

        public void ToggleFlyout(BarWindow from, bool settings)
        {
            if (flyout.IsVisible && flyout.ShowsSettings == settings) { flyout.CloseIt(); return; }
            OpenFlyout(from.State, settings);
        }

        void OpenFlyout(TaskbarState state, bool settings)
        {
            if (state == null) return;
            flyout.OpenAt(state, settings);
            if (Media.Current != null && Media.Current.IsSpotify) { if (spotifyDelay.IsEnabled) { var t = Spotify.RefreshAsync(); var v = Spotify.RefreshVolumeAsync(); } else LookAgain(); }      // a look that is due anyway keeps its time
        }

        /// <summary>The app was started again while running.</summary>
        void ShowPanel()
        {
            TaskbarState p = Primary();
            if (p != null) OpenFlyout(p, true);
        }

        public void OpenQueue(TaskbarState from)
        {
            TaskbarState target = from ?? Primary();
            if (target != null) OpenFlyout(target, false);
        }

        public void ConnectSpotify(TaskbarState from) { ConnectSpotify(from, false); }

        public void ConnectSpotify(TaskbarState from, bool startOver)
        {
            pendingRenew = false;
            if (guide != null)
            {
                if (!guide.IsWelcome && guide.Page != GuidePage.Extra && guide.Page != GuidePage.Done && !startOver)
                {
                    if (guide.WindowState == WindowState.Minimized) guide.WindowState = WindowState.Normal;
                    guide.Activate(); Native.SetForegroundWindow(guide.Handle);
                    return;
                }
                guide.Close();
            }
            flyout.CloseIt();
            TaskbarState target = from ?? Primary();
            string existing = SpotifyClient.ClientIdIn(Settings.SpotifyClientId);
            string saved = startOver ? null : existing;
            var g = new GuideWindow(this);
            guide = g;
            g.Closed += delegate { if (guide == g) guide = null; };
            g.OpenSpotify(target, saved, SpotifyClient.ClientIdIn(Settings.SpotifyPreviousId) ?? existing);
        }

        public void OpenExtra(TaskbarState from)
        {
            if (guide != null)
            {
                if (guide.Page == GuidePage.Extra)
                {
                    if (guide.WindowState == WindowState.Minimized) guide.WindowState = WindowState.Normal;
                    guide.Activate(); Native.SetForegroundWindow(guide.Handle);
                    return;
                }
                guide.Close();
            }
            flyout.CloseIt();
            TaskbarState target = from ?? Primary();
            var g = new GuideWindow(this);
            guide = g;
            g.Closed += delegate { if (guide == g) guide = null; };
            g.OpenExtra(target);
        }

        public async void Like(BarWindow from)
        {
            if (Media.Current == null || !Media.Current.IsSpotify || Spotify.IsLiked(Media.Current)) return;
            if (!Spotify.IsConnected)
            {
                ConnectSpotify(from != null ? from.State : (flyout.Anchor ?? Primary()));
                return;
            }
            await Spotify.LikeAsync(delegate { return Media.Current; });
            if (Spotify.Notice != null && from != null && !flyout.IsVisible && Media.Current != null && Media.Current.IsSpotify) OpenFlyout(from.State, false);        // say why it failed
        }

        public void Quit()
        {
            if (guide != null) guide.Close();
            SystemEvents.UserPreferenceChanged -= OnPreference; SystemEvents.DisplaySettingsChanged -= OnDisplay;
            watcher.Dispose(); Settings.Flush(); Shutdown();
        }

        public static Action<string> Opener;               // tests put their own browser here

        public static void OpenUrl(string url)
        {
            if (Opener != null) { Opener(url); return; }
            try { using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { } }
            catch (Exception e) { Log.Write("open url", e); }
        }

        /// <summary>Run by the build: proves that the packaged program can load all its parts.</summary>
        static int SelfTest(string file)
        {
            string result;
            try
            {
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Ui.LoadStyles(app);
                app.Settings = new Settings(); app.Media = new MediaService(app.Dispatcher); app.Spotify = new SpotifyService();
                app.flyout = new FlyoutWindow(app); app.flyout.Warm();
                app.flyout.Close();                              // what Alt+F4 does
                if (new System.Windows.Interop.WindowInteropHelper(app.flyout).Handle == IntPtr.Zero) throw new InvalidOperationException("Alt+F4 destroys the panel");
                var bar = new BarWindow(app); bar.Update(); bar.Close(); app.flyout.CloseForGood();
                var guide = new GuideWindow(app);
                guide.ShowWelcome(true); guide.ShowWelcome(false);
                foreach (GuidePage p in Enum.GetValues(typeof(GuidePage))) guide.ShowPage(p);
                guide.Close();
                var m = global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
                if (!m.Wait(10000)) throw new TimeoutException("media");
                result = "OK " + Version;
            }
            catch (Exception e) { result = "FAIL " + e; }
            File.WriteAllText(file, result);
            return result.StartsWith("OK", StringComparison.Ordinal) ? 0 : 1;
        }
    }
}
