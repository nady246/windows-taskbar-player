// Flips the switches in the real settings page and checks that each one is applied and that the panel stays open. Built against TaskbarPlayer.exe;
// doesn't touch the running app, its settings or Spotify. Usage: SwitchLive.exe
using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Runtime.InteropServices; using System.Threading.Tasks; using System.Windows; using System.Windows.Automation; using System.Windows.Automation.Peers; using System.Windows.Automation.Provider; using System.Windows.Controls; using System.Windows.Media;
using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class SwitchLive
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RectI r);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    sealed class Store : ITokenStore { public string Load() { return null; } public void Save(string j) { } public void Clear() { } }
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Set(object o, string name, object v) { o.GetType().GetProperty(name).SetValue(o, v, null); }
    static FieldInfo F(string n) { return typeof(App).GetField(n, Hidden); }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out System.Drawing.Point p);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    static int fail; static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }

    [STAThread] static int Main(string[] a)
    {
        if (a.Length > 0) { new Application().Run(new Window { Title = "another program", Width = 500, Height = 300, Content = new TextBox() }); return 0; }      // the user's program in the focus test
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        typeof(App).Assembly.GetType("TaskbarPlayer.Ui").GetMethod("LoadStyles").Invoke(null, new object[] { app });
        app.Startup += async delegate { try { await Run(app); } catch (Exception e) { Ok(false, e.ToString()); } app.Shutdown(); };
        app.Run();
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }

    static uint Front() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; }
    static CheckBox Find(DependencyObject o, string text)
    {
        var c = o as CheckBox; if (c != null && (string)c.Content == text) return c;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { c = Find(VisualTreeHelper.GetChild(o, i), text); if (c != null) return c; }
        return null;
    }

    static async Task Run(App app)
    {
        S.Use("he"); Settings.FolderForTests = Path.Combine(Path.GetTempPath(), "taskbar-switch-test");      // never the real settings
        var settings = new Settings { Language = "he", AllMonitors = true, SpinDisc = true };
        Set(app, "Settings", settings); Set(app, "Media", new MediaService(app.Dispatcher));
        Set(app, "Spotify", new SpotifyService(new SpotifyClient(new Store(), new System.Net.Http.HttpClientHandler(), delegate { return DateTime.UtcNow; })));
        IntPtr tray = FindWindow("Shell_TrayWnd", null); RectI b; GetWindowRect(tray, out b); double scale = GetDpiForWindow(tray) / 96.0;
        int left = b.Left + (int)(8 * scale), w = (int)(295 * scale);
        Func<IntPtr, int, bool, TaskbarState> at = (h, x, primary) => new TaskbarState { Taskbar = h, Primary = primary, Scale = scale, Placement = new Placement { Mode = BarMode.Full, OpensUp = true, Rect = new RectI(x, b.Top, x + w, b.Bottom) } };
        var one = at(tray, left, true); var two = at(new IntPtr(1), left + w + 20, false);      // made up, unless there is a real second taskbar
        IntPtr other = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null);
        if (other != IntPtr.Zero)
        {
            RectI o; GetWindowRect(other, out o); double z = GetDpiForWindow(other) / 96.0; int x = o.Left + (int)(8 * z);
            two = new TaskbarState { Taskbar = other, Scale = z, Placement = new Placement { Mode = BarMode.Full, OpensUp = true, Rect = new RectI(x, o.Top, x + (int)(295 * z), o.Bottom) } };
        }
        Console.WriteLine(other != IntPtr.Zero ? "two real taskbars" : "one real taskbar");
        typeof(App).Assembly.GetType("TaskbarPlayer.AppBadge").GetField("Spin", BindingFlags.Static | BindingFlags.Public).SetValue(null, (bool?)true);
        F("states").SetValue(app, new List<TaskbarState> { one, two });
        MethodInfo arrange = typeof(App).GetMethod("Arrange", Hidden); arrange.Invoke(app, null);
        var bars = (Dictionary<IntPtr, BarWindow>)F("bars").GetValue(app);
        var panel = new FlyoutWindow(app); F("flyout").SetValue(app, panel);
        panel.IsVisibleChanged += delegate { if (!panel.IsVisible) Console.WriteLine("  closed, foreground pid " + Front() + ":\n" + string.Join("\n", Array.FindAll(Environment.StackTrace.Split((char)10), l => l.Contains("TaskbarPlayer.") || l.Contains("WndProc") || l.Contains("NativeMethods"))) ); };
        Ok(bars.Count == 2, "two players");
        panel.OpenAt(one, true); await Task.Delay(700);
        foreach (string name in new[] { S.HideIdle, S.SpinDisc, S.AllMonitors })
            foreach (int turn in new[] { 1, 2, 3, 4 })
            {
                if (!panel.IsVisible) { panel.OpenAt(one, true); await Task.Delay(700); }
                CheckBox c = Find(panel, name); bool before = c.IsChecked == true;
                Func<bool> value = () => name == S.HideIdle ? settings.HideWhenIdle : name == S.SpinDisc ? settings.SpinDisc == true : settings.AllMonitors;
                if (turn > 2)
                {
                    Point p = c.PointToScreen(new Point(c.ActualWidth - 20, c.ActualHeight / 2)); System.Drawing.Point was; GetCursorPos(out was);
                    SetCursorPos((int)p.X, (int)p.Y); await Task.Delay(80); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); await Task.Delay(400); SetCursorPos(was.X, was.Y);
                    Ok(value() != before, name + " " + turn + ": applied by a mouse click"); Ok(panel.IsVisible, name + " " + turn + ": the panel stays open");
                    continue;
                }
                ((IToggleProvider)new CheckBoxAutomationPeer(c)).Toggle();                       // what a screen reader does
                if (value() == before) { Ok(false, name + " " + turn + ": applied when a screen reader flips it"); typeof(CheckBox).GetMethod("OnClick", Hidden).Invoke(c, null); if (value() == before) typeof(CheckBox).GetMethod("OnClick", Hidden).Invoke(c, null); }
                else Ok(true, name + " " + turn + ": applied when a screen reader flips it");
                await Task.Delay(500);
                Ok(panel.IsVisible, name + " " + turn + ": the panel stays open");
                if (name == S.AllMonitors) Ok(bars.Count == (settings.AllMonitors ? 2 : 1), name + " " + turn + ": " + bars.Count + " player(s)");
            }

        // the keyboard goes back to the user's program when the guide or the panel closes, not to a player
        var p2 = System.Diagnostics.Process.Start(Assembly.GetExecutingAssembly().Location, "other");
        try
        {
            for (int i = 0; i < 50 && p2.MainWindowHandle == IntPtr.Zero; i++) { await Task.Delay(100); p2.Refresh(); }
            bool there = p2.MainWindowHandle != IntPtr.Zero; Ok(there, "the other program opened");
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            foreach (string what in there ? new[] { "guide", "panel" } : new string[0])
            {
                panel.CloseIt(); SetForegroundWindow(p2.MainWindowHandle); await Task.Delay(400);
                if (Front() != (uint)p2.Id) { RectI q; GetWindowRect(p2.MainWindowHandle, out q); SetCursorPos(q.Left + 200, q.Top + 12); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); await Task.Delay(400); }
                Ok(Front() == (uint)p2.Id, what + ": another program has the keyboard first");
                if (what == "guide") { var g = new GuideWindow(app); g.OpenExtra(one); await Task.Delay(700); Ok(Front() == me, "guide: takes the keyboard"); g.Close(); }
                else { panel.OpenAt(one, true); await Task.Delay(700); Ok(Front() == me, "panel: takes the keyboard"); panel.CloseIt(); }
                await Task.Delay(500); Ok(Front() == (uint)p2.Id, what + ": closing it gives the keyboard back");
            }
        }
        finally { p2.Kill(); }
        panel.CloseIt(); panel.CloseForGood(); foreach (BarWindow x in bars.Values) x.Close();
    }
}
