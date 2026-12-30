// Real taskbar, real watcher, but the list of taskbar buttons goes blank half way: the player must follow Start anyway, and be right again afterwards.
// Doesn't touch the running app. Opens four minimised windows and closes them. Usage: BlindBar.exe
using System; using System.Collections.Generic; using System.Drawing; using System.Linq; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Automation; using System.Windows.Forms; using TaskbarPlayer;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class BlindBar
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Key { public Guid F; public uint P; }
    [StructLayout(LayoutKind.Sequential)] struct Var { public ushort T, a, b, c; public IntPtr S; public IntPtr x; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { void Count(out uint n); void At(uint i, out Key k); void Get(ref Key k, out Var v); void Set(ref Key k, ref Var v); void Commit(); }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid g, out IStore s);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    static int fail, count; static TaskbarState last; static readonly object gate = new object();
    static void Wait(int ms) { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(15); } }
    static List<RectI> Buttons()
    {
        var o = new List<RectI>(); IntPtr bar = FindWindow("Shell_TrayWnd", null);
        var t = new Thread(delegate() { foreach (AutomationElement e in AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))) { var r = e.Current.BoundingRectangle; if (!r.IsEmpty) o.Add(new RectI((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom)); } });
        t.SetApartmentState(ApartmentState.MTA); t.Start(); while (!t.Join(15)) Application.DoEvents(); return o;
    }
    static RectI Check(string what)
    {
        Wait(1500); TaskbarState s; lock (gate) s = last; RectI p = s.Placement.Rect; bool on = s.Placement.Mode != BarMode.Hidden; var all = Buttons(); count = all.Count;
        bool ok = all.Count > 5 && (!on || !all.Any(delegate(RectI b) { return b.Left < p.Right - 1 && b.Right > p.Left + 1; })); if (!ok) fail++;
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what + ": " + s.Placement.Mode + " " + p + ", buttons " + all.Count); return p;
    }
    [STAThread] static int Main()
    {
        var w = new TaskbarWatcher(); w.Changed += delegate(List<TaskbarState> l) { foreach (var s in l) if (s.Primary) lock (gate) last = s; }; w.EnsureHooks(); w.Start(); var fs = new List<Form>();
        try
        {
            RectI first = Check("before"); int had = count; TaskbarWatcher.BlindForTests = true; Check("blind, nothing moved");
            for (int i = 1; i <= 4; i++)
            {
                var f = new Form { Text = "Taskbar test " + i, ShowInTaskbar = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) }; IntPtr h = f.Handle; fs.Add(f);
                Guid g = typeof(IStore).GUID; IStore st; SHGetPropertyStoreForWindow(h, ref g, out st); var k = new Key { F = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), P = 5 }; var v = new Var { T = 31, S = Marshal.StringToCoTaskMemUni("Test.TaskbarBlind." + i) }; st.Set(ref k, ref v); st.Commit(); ShowWindow(h, 7);
                Check("blind, " + i + " more");
            }
            foreach (var f in fs) f.Close(); fs.Clear();
            RectI back = Check("blind, windows closed again"); if (count != had) Console.WriteLine("SKIP other windows opened or closed meanwhile (" + had + " buttons before, " + count + " now): place not compared, run again"); else if (Math.Abs(back.Right - first.Right) > 3) { fail++; Console.WriteLine("FAIL the player did not come back: " + back + " instead of " + first); }
            TaskbarWatcher.BlindForTests = false; RectI end = Check("the list is back"); if (count != had) Console.WriteLine("SKIP place not compared"); else if (!end.Same(first)) { fail++; Console.WriteLine("FAIL not where it started"); }
        }
        finally { foreach (var f in fs) f.Close(); w.Dispose(); }
        Wait(500); long first2 = -1; var clock = System.Diagnostics.Stopwatch.StartNew();          // the first watcher has stopped
        lock (gate) last = null; TaskbarWatcher.BlindForTests = true; w = new TaskbarWatcher(); w.Changed += delegate(List<TaskbarState> l) { foreach (var s in l) if (s.Primary) lock (gate) { if (first2 < 0) first2 = clock.ElapsedMilliseconds; last = s; } }; w.Start();
        try
        {
            while (clock.ElapsedMilliseconds < 14000) { lock (gate) if (first2 >= 0) break; Wait(100); }
            bool right = first2 >= 9900 && first2 < 12000; if (!right) fail++; Console.WriteLine((right ? "ok   " : "FAIL ") + "blind from the start: waits 10 s for explorer, first place after " + first2 + " ms");
            if (first2 >= 0) Check("blind from the start, then");
        }
        finally { TaskbarWatcher.BlindForTests = false; w.Dispose(); }
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }
}
