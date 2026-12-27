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
        public const string Version = "1.0.0";

        public Settings Settings { get; private set; }
        public MediaService Media { get; private set; }
        public SpotifyService Spotify { get; private set; }

        readonly Dictionary<IntPtr, BarWindow> bars = new Dictionary<IntPtr, BarWindow>();
        List<TaskbarState> states = new List<TaskbarState>();
        TaskbarWatcher watcher;
        FlyoutWindow flyout;
        DispatcherTimer spotifyDelay, upkeep;
        string lastKey;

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
                wait.Unregister(null);
                return code;
            }
        }

        void Begin(bool byUser)
        {
            Ui.LoadStyles(this);
            Settings = Settings.Load(); S.Use(Settings.Language);
            Media = new MediaService(Dispatcher); Spotify = new SpotifyService();
            flyout = new FlyoutWindow(this);
            watcher = new TaskbarWatcher();
            watcher.Changed += delegate(List<TaskbarState> s) { Dispatcher.BeginInvoke(new Action(delegate { states = s; Arrange(); if (byUser && !Settings.Welcomed && states.Count > 0) Welcome(); })); };
            watcher.ForegroundChanged += delegate { flyout.ForegroundMoved(); };
            watcher.EnsureHooks(); watcher.Start();

            spotifyDelay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };     // Spotify's server lags behind the player
            spotifyDelay.Tick += delegate { spotifyDelay.Stop(); var t = Spotify.RefreshAsync(); };
            upkeep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            upkeep.Tick += delegate { watcher.EnsureHooks(); };                              // explorer may have restarted
            upkeep.Start();
            Media.Changed += MediaChanged;
            Spotify.Changed += Refresh;
            SystemEvents.UserPreferenceChanged += OnPreference;
            SystemEvents.DisplaySettingsChanged += OnDisplay;
            var ignored = Media.StartAsync();
        }

        void Welcome() { Settings.Welcomed = true; Settings.Save(); ShowPanel(); }

        void OnPreference(object o, UserPreferenceChangedEventArgs e) { Dispatcher.BeginInvoke(new Action(delegate { Ui.ApplyTheme(this); watcher.Refresh(); })); }
        void OnDisplay(object o, EventArgs e) { Dispatcher.BeginInvoke(new Action(delegate { flyout.CloseIt(); watcher.Refresh(); })); }

        void MediaChanged()
        {
            string key = Media.Current == null ? null : Media.Current.Key;
            if (key != lastKey)
            {
                lastKey = key; Spotify.TrackChanged();
                if (Spotify.IsConnected && Media.Current != null && Media.Current.IsSpotify) { spotifyDelay.Stop(); spotifyDelay.Start(); }
                if (Settings.HideWhenIdle) Arrange();
            }
            Refresh();
        }

        void Refresh()
        {
            foreach (BarWindow b in bars.Values) if (b.IsVisible) b.Update();
            if (flyout.IsVisible) flyout.Update();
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
            if (changed)
            {
                var map = new Dictionary<IntPtr, IntPtr>();
                foreach (var p in bars) map[p.Key] = p.Value.Handle;
                watcher.SetBars(map);
            }
        }

        public void SwitchLanguage()
        {
            Settings.Language = S.He ? "en" : "he"; Settings.Save(); S.Use(Settings.Language);
            flyout.CloseIt(); flyout.CloseForGood(); flyout = new FlyoutWindow(this);
            foreach (BarWindow b in bars.Values) b.Close();
            bars.Clear(); Arrange(); ShowPanel();
        }

        public void SettingsChanged() { Settings.Save(); Arrange(); }

        public void ToggleFlyout(BarWindow from, bool settings)
        {
            if (flyout.IsVisible && flyout.ShowsSettings == settings) { flyout.CloseIt(); return; }
            OpenFlyout(from.State, settings);
        }

        void OpenFlyout(TaskbarState state, bool settings)
        {
            if (state == null) return;
            flyout.OpenAt(state, settings);
            if (Media.Current != null && Media.Current.IsSpotify) { var t = Spotify.RefreshAsync(); }
        }

        /// <summary>First run, or the app was started again while running.</summary>
        void ShowPanel()
        {
            foreach (TaskbarState s in states) if (s.Primary) { OpenFlyout(s, true); return; }
        }

        public async void Like(BarWindow from)
        {
            if (Media.Current == null || !Media.Current.IsSpotify || Spotify.IsSaved(Media.Current)) return;
            if (!Spotify.IsConnected)
            {
                if (from != null) OpenFlyout(from.State, true); else flyout.ShowPage(true);
                return;
            }
            await Spotify.LikeAsync(delegate { return Media.Current; });
            if (Spotify.Notice != null && from != null && !flyout.IsVisible) OpenFlyout(from.State, false);        // say why it failed
        }

        public void Quit()
        {
            SystemEvents.UserPreferenceChanged -= OnPreference; SystemEvents.DisplaySettingsChanged -= OnDisplay;
            watcher.Dispose(); Shutdown();
        }

        public static void OpenUrl(string url)
        {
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
                app.flyout = new FlyoutWindow(app); app.flyout.Update();
                app.flyout.Close();                              // what Alt+F4 does
                if (new System.Windows.Interop.WindowInteropHelper(app.flyout).Handle == IntPtr.Zero) throw new InvalidOperationException("Alt+F4 destroys the panel");
                var bar = new BarWindow(app); bar.Update(); bar.Close(); app.flyout.CloseForGood();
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
