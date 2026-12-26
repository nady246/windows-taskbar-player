// Drives the running app through UI Automation while FakeSpotify plays. Usage: Live.exe <fake dir> <TaskbarPlayer.exe or alias> <screenshot dir>
using System;using System.Collections.Generic;using System.Diagnostics;using System.Drawing;using System.IO;using System.Linq;using System.Runtime.InteropServices;using System.Threading;using System.Windows.Automation;using System.Windows.Forms;
class Live
{
    [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Rt, B; }
    [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; }
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);   // F24, so Windows lets the test come to the front
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int c, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);

    static int fail; static string dir, shots; static uint pid;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static bool Until(Func<bool> f, int ms) { var s = Stopwatch.StartNew(); do { try { if (f()) return true; } catch (ElementNotAvailableException) { } Thread.Sleep(40); } while (s.ElapsedMilliseconds < ms); return false; }
    static List<IntPtr> Windows()
    {
        var l = new List<IntPtr>(); EnumWindows(delegate(IntPtr h, IntPtr x) { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) l.Add(h); return true; }, IntPtr.Zero); return l;
    }
    static bool IsBar(IntPtr h) { return (GetWindowLongPtrW(h, -20).ToInt64() & 0x08000000) != 0; }
    static string TitleOf(IntPtr h) { var e = AutomationElement.FromHandle(h); return e.Current.Name; }
    static IntPtr Bar() { return Windows().FirstOrDefault(delegate(IntPtr h) { return IsBar(h) && TitleOf(h) == "TASKBAR PLAYER"; }); }
    static IntPtr Panel() { return Windows().FirstOrDefault(delegate(IntPtr h) { return !IsBar(h) && TitleOf(h) == "TASKBAR PLAYER"; }); }
    static AutomationElement Find(IntPtr w, params string[] names)
    {
        foreach (AutomationElement e in AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition)) if (names.Any(delegate(string n) { return e.Current.Name.StartsWith(n); }) && !e.Current.IsOffscreen) return e;
        return null;
    }
    static void Click(IntPtr w, params string[] names)
    {
        var e = Find(w, names); if (e == null) { Ok(false, "button " + names[0] + " exists"); return; }
        ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    // UI Automation clicks are not real input, so Windows would not let the panel take the focus as it does for a real click
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    static void Front() { keybd_event(0x87, 0, 0, IntPtr.Zero); keybd_event(0x87, 0, 2, IntPtr.Zero); AllowSetForegroundWindow((int)pid); }
    static string Who() { uint p; IntPtr h = GetForegroundWindow(); GetWindowThreadProcessId(h, out p); return h + " " + (p == 0 ? "none" : Process.GetProcessById((int)p).ProcessName); }
    // UI Automation itself moves the focus when it presses a button, so focus is checked with the real mouse (put back afterwards)
    [DllImport("user32.dll")] static extern bool GetCursorPos(out P p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
    static void Mouse(IntPtr w, params string[] names)
    {
        var other = FindWindow("Shell_TrayWnd", null); Front(); SetForegroundWindow(other); Thread.Sleep(150);
        var r = Find(w, names).Current.BoundingRectangle; P o; GetCursorPos(out o); SetCursorPos((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2)); Thread.Sleep(60); mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(30); mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60); SetCursorPos(o.X, o.Y);
    }
    static string LogText() { using (var f = new StreamReader(new FileStream(Path.Combine(dir, "player.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) return f.ReadToEnd(); }
    static void Shot(string name, int x, int y, int w, int h) { using (var b = new Bitmap(w, h)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size); b.Save(Path.Combine(shots, name)); } }
    static void ShotWindow(string name, IntPtr h) { R r; GetWindowRect(h, out r); Shot(name, r.L, r.T, r.Rt - r.L, r.B - r.T); }

    [STAThread] static int Main(string[] a)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4)); dir = a[0]; shots = a[2];
        pid = (uint)Process.GetProcessesByName("TaskbarPlayer").First().Id;
        Until(delegate { return Bar() != IntPtr.Zero; }, 5000);
        IntPtr bar = Bar(), tray = FindWindow("Shell_TrayWnd", null); Ok(bar != IntPtr.Zero, "player is on screen"); if (bar == IntPtr.Zero) return 1;
        R b, t, s = new R(); GetWindowRect(bar, out b); GetWindowRect(tray, out t);
        var start = AutomationElement.FromHandle(tray).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton")).Current.BoundingRectangle;
        Ok(b.T == t.T && b.B == t.B, "exactly as tall as the taskbar"); Ok(b.Rt <= start.Left && start.Left - b.Rt < 20 && b.L >= t.L, "touches Start on its left: " + b.L + ".." + b.Rt + " Start " + start.Left);
        if (a.Length > 3) Ok(Until(delegate { return Panel() != IntPtr.Zero; }, 5000), "first start opens the welcome page");
        if (Panel() != IntPtr.Zero) { PostMessage(Panel(), 0x100, new IntPtr(0x1B), IntPtr.Zero); Thread.Sleep(200); PostMessage(Panel(), 0x100, new IntPtr(0x1B), IntPtr.Zero); }
        foreach (string n in new[] { "First Song", "Play|Pause|הפעלה|השהיה", "Next|הבא" }) { var e = Find(bar, n.Split('|')); if (e == null) { Ok(false, "finds " + n); continue; } var r = e.Current.BoundingRectangle; Ok(GetAncestor(WindowFromPoint(new P { X = (int)(r.Left + r.Width / 2), Y = (int)(r.Top + r.Height / 2) }), 2) == bar, "mouse reaches " + n); }
        Ok(GetAncestor(WindowFromPoint(new P { X = b.L + 4, Y = (b.T + b.B) / 2 }), 2) == bar, "mouse reaches the empty edge");

        IntPtr before = GetForegroundWindow();
        Click(bar, "Pause", "השהיה"); Ok(Until(delegate { return LogText().TrimEnd().EndsWith("Paused"); }, 3000), "pause reaches the player"); Ok(Until(delegate { return Find(bar, "Play", "הפעלה") != null; }, 3000), "button turns into play");
        Click(bar, "Play", "הפעלה"); Ok(Until(delegate { return Find(bar, "Pause", "השהיה") != null; }, 3000), "play again");
        Click(bar, "Next", "הבא"); Ok(Until(delegate { return LogText().Contains("item 1"); }, 3000), "next reaches the player"); Ok(Until(delegate { return Find(bar, "שיר שני") != null; }, 4000), "Hebrew title shown");
        Mouse(bar, "Pause", "השהיה"); Ok(Until(delegate { return Find(bar, "Play", "הפעלה") != null; }, 3000), "a real mouse click works"); Mouse(bar, "Play", "הפעלה"); Until(delegate { return Find(bar, "Pause", "השהיה") != null; }, 3000); { uint fp; GetWindowThreadProcessId(GetForegroundWindow(), out fp); Ok(fp != pid, "a real mouse click doesn't take focus (now in front: " + Who() + ")"); }; Thread.Sleep(400); ShotWindow("bar_hebrew.png", bar);

        Front(); Click(bar, "שיר שני"); Ok(Until(delegate { return Panel() != IntPtr.Zero; }, 3000), "panel opens"); Thread.Sleep(600);
        IntPtr panel = Panel(); if (panel != IntPtr.Zero)
        {
            GetWindowRect(panel, out s); Ok(s.B <= t.T && s.T >= 0 && s.L >= 0, "panel is above the taskbar and on screen: " + s.L + "," + s.T + "," + s.Rt + "," + s.B); Ok(Find(panel, "First Song") != null, "recently played lists the first song"); ShotWindow("panel.png", panel);
            var sl = AutomationElement.FromHandle(panel).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Slider)); Ok(sl != null, "position slider");
            Click(panel, "Next", "הבא"); Ok(Until(delegate { return LogText().Contains("item 2"); }, 3000), "next from the panel"); if (Panel() == IntPtr.Zero) Console.WriteLine("panel was closed, in front: " + Who()); Click(panel, "Previous", "הקודם"); Ok(Until(delegate { return LogText().TrimEnd().Split('\n').Count(delegate(string x) { return x == "item 1"; }) >= 2 || LogText().Contains("seek 0"); }, 3000), "previous from the panel");
            Click(panel, "Settings", "הגדרות"); Ok(Until(delegate { return Find(panel, "Start with Windows", "הפעלה עם Windows") != null; }, 2000), "settings page"); Thread.Sleep(400); ShotWindow("settings.png", panel);
            string other = Find(panel, "Start with Windows") != null ? "הפעלה עם Windows" : "Start with Windows"; Click(panel, "עברית", "English"); Thread.Sleep(900); panel = Panel(); Ok(panel != IntPtr.Zero && Until(delegate { return Find(panel, other) != null; }, 2000), "language switch"); if (panel != IntPtr.Zero) { ShotWindow("settings_he.png", panel); Click(panel, "חזרה", "Back"); Thread.Sleep(500); ShotWindow("panel_he.png", panel); Click(panel, "הגדרות", "Settings"); Thread.Sleep(300); Click(panel, "English", "עברית"); Thread.Sleep(900); }
            panel = Panel(); if (panel != IntPtr.Zero) for (int i = 0; i < 2; i++) { PostMessage(panel, 0x100, new IntPtr(0x1B), IntPtr.Zero); Thread.Sleep(250); }
            Ok(Until(delegate { return Panel() == IntPtr.Zero; }, 2000), "Esc closes the panel");
        }
        Until(delegate { return Bar() != IntPtr.Zero; }, 3000); bar = Bar();

        SetWindowPos(tray, new IntPtr(-1), 0, 0, 0, 0, 0x13); R c; GetWindowRect(bar, out c);
        Ok(Until(delegate { return GetAncestor(WindowFromPoint(new P { X = (c.L + c.Rt) / 2, Y = (c.T + c.B) / 2 }), 2) == bar; }, 1500), "comes back when the taskbar is raised over it");

        SetWindowPos(bar, IntPtr.Zero, c.L - 40, c.T - 60, 100, 50, 0x14); Ok(Until(delegate { R q; GetWindowRect(bar, out q); return q.L == c.L && q.T == c.T && q.Rt == c.Rt && q.B == c.B; }, 2000), "goes back to its place when something moves it");

        keybd_event(0x5B, 0, 0, IntPtr.Zero); keybd_event(0x5B, 0, 2, IntPtr.Zero); Thread.Sleep(1200); bool seen = Bar() != IntPtr.Zero; Shot("start_open.png", 0, t.T - 200, 1300, t.B - t.T + 200); keybd_event(0x5B, 0, 0, IntPtr.Zero); keybd_event(0x5B, 0, 2, IntPtr.Zero); Thread.Sleep(500);
        Ok(seen, "stays while the Start menu is open");

        using (var f = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = Color.Black, StartPosition = FormStartPosition.Manual, Bounds = Screen.PrimaryScreen.Bounds, Text = "full screen test" })
        {
            f.Show(); keybd_event(0x87, 0, 0, IntPtr.Zero); keybd_event(0x87, 0, 2, IntPtr.Zero); SetForegroundWindow(f.Handle); bool there = Until(delegate { Application.DoEvents(); return GetForegroundWindow() == f.Handle; }, 1000); Console.WriteLine("full-screen window is in front: " + there + ", " + Who()); var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < 2500 && Bar() != IntPtr.Zero) { Application.DoEvents(); Thread.Sleep(30); }
            Ok(Bar() == IntPtr.Zero, "hides under a full-screen window (" + w.ElapsedMilliseconds + " ms)"); f.Close();
        }
        Ok(Until(delegate { return Bar() != IntPtr.Zero; }, 3000), "returns after full screen");
        Process.Start(a[1]); Ok(Until(delegate { return Panel() != IntPtr.Zero; }, 5000), "starting it again opens the panel"); Thread.Sleep(500);
        Ok(Process.GetProcessesByName("TaskbarPlayer").Length == 1, "only one copy runs");
        using (var o = new Form { Text = "other window", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(1200, 300, 300, 200) }) { o.Show(); keybd_event(0x87, 0, 0, IntPtr.Zero); keybd_event(0x87, 0, 2, IntPtr.Zero); SetForegroundWindow(o.Handle); Application.DoEvents(); Ok(Until(delegate { Application.DoEvents(); return Panel() == IntPtr.Zero; }, 2000), "panel closes when another window is chosen"); }
        var esc = Panel(); if (esc != IntPtr.Zero) for (int i = 0; i < 2; i++) { PostMessage(esc, 0x100, new IntPtr(0x1B), IntPtr.Zero); Thread.Sleep(250); }
        var pr = Process.GetProcessById((int)pid); var c0 = pr.TotalProcessorTime; Thread.Sleep(10000); pr.Refresh(); double cpu = (pr.TotalProcessorTime - c0).TotalMilliseconds / 100; Console.WriteLine("cpu " + cpu.ToString("0.00") + "% of one core, memory " + pr.PrivateMemorySize64 / 1048576 + " MB private, handles " + pr.HandleCount); Ok(cpu < 3, "light on the processor");
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }
}
