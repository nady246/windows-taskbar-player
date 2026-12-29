// Fills the real taskbar with buttons, one by one, and watches the player: it may never touch a taskbar button, leave the taskbar or jump back and forth.
// Every window is minimised, belongs to this process and is closed at the end. Usage: FillBar.exe <dir> <max windows>
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Automation; using System.Windows.Forms;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
static class FillBar
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Key { public Guid F; public uint P; }
    [StructLayout(LayoutKind.Sequential)] struct Var { public ushort T, a, b, c; public IntPtr S; public IntPtr x; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { void Count(out uint n); void At(uint i, out Key k); void Get(ref Key k, out Var v); void Set(ref Key k, ref Var v); void Commit(); }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid g, out IStore s);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Rt, B; public override string ToString() { return L + "-" + Rt; } }

    static List<KeyValuePair<string, R>> Buttons(IntPtr bar)
    {
        var o = new List<KeyValuePair<string, R>>();
        foreach (AutomationElement e in AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
            try { var r = e.Current.BoundingRectangle; if (!r.IsEmpty) o.Add(new KeyValuePair<string, R>(e.Current.AutomationId, new R { L = (int)r.Left, T = (int)r.Top, Rt = (int)r.Right, B = (int)r.Bottom })); } catch (ElementNotAvailableException) { }
        return o;
    }

    [STAThread] static int Main(string[] a)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4)); string dir = a[0]; int max = int.Parse(a[1]), fail = 0; var forms = new List<Form>(); IntPtr bar = FindWindow("Shell_TrayWnd", null); double s = GetDpiForWindow(bar) / 96.0;
        IntPtr me = IntPtr.Zero, h = IntPtr.Zero; R br; GetWindowRect(bar, out br);
        while ((h = FindWindowEx(IntPtr.Zero, h, null, "TASKBAR PLAYER")) != IntPtr.Zero) { R r; if (GetWindowRect(h, out r) && r.T == br.T && r.B == br.B) me = h; }
        if (me == IntPtr.Zero) { Console.WriteLine("FAIL no player on the main taskbar"); return 1; }
        try
        {
            for (int step = 0; step <= 2 * max; step++)
            {
                if (step > 0 && step <= max)
                {
                    var f = new Form { Text = "Taskbar test " + step, ShowInTaskbar = true, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(200, 100) }; IntPtr fh = f.Handle; forms.Add(f);
                    Guid g = typeof(IStore).GUID; IStore st; SHGetPropertyStoreForWindow(fh, ref g, out st); var k = new Key { F = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), P = 5 }; var v = new Var { T = 31, S = Marshal.StringToCoTaskMemUni("Test.TaskbarFill." + step) }; st.Set(ref k, ref v); st.Commit();
                    ShowWindow(fh, 7);        // minimised, not activated
                }
                else if (step > max) { forms[forms.Count - 1].Close(); forms.RemoveAt(forms.Count - 1); }
                var seen = new List<string>(); var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < 1800) { Application.DoEvents(); R p; GetWindowRect(me, out p); string n = IsWindowVisible(me) ? p.ToString() : "hidden"; if (seen.Count == 0 || seen[seen.Count - 1] != n) seen.Add(n); Thread.Sleep(15); }
                R q; GetWindowRect(me, out q); bool vis = IsWindowVisible(me); List<KeyValuePair<string, R>> all = null; var look = new Thread(delegate() { all = Buttons(bar); }); look.SetApartmentState(ApartmentState.MTA); look.Start(); while (!look.Join(15)) Application.DoEvents(); string bad = "";
                if (vis) { foreach (var b in all) if (b.Value.L < q.Rt && b.Value.Rt > q.L) bad += " over " + b.Key + " " + b.Value; if (q.L < br.L || q.Rt > br.Rt) bad += " outside"; }
                if (seen.Count > 1 && seen.Distinct().Count() < seen.Count) bad += " went back and forth";
                var start = all.FirstOrDefault(delegate(KeyValuePair<string, R> b) { return b.Key == "StartButton"; }).Value; var apps = all.Where(delegate(KeyValuePair<string, R> b) { return b.Key.StartsWith("Appid:"); }).ToList();
                if (start.Rt == 0 || apps.Count == 0) bad += " the check cannot see the taskbar buttons";
                if (bad != "") fail++;
                Console.WriteLine((bad == "" ? "ok   " : "FAIL ") + (step <= max ? step : 2 * max - step) + " extra: start " + start + ", apps " + apps.Count + " to " + (apps.Count > 0 ? apps.Max(delegate(KeyValuePair<string, R> b) { return b.Value.Rt; }) : 0) + ", player " + (vis ? q + " (" + ((q.Rt - q.L) / s).ToString("0") + " wide)" : "hidden") + ", moves " + string.Join(" > ", seen) + bad);
                if (step <= max) using (var b = new Bitmap(br.Rt - br.L, br.B - br.T)) { using (var gr = Graphics.FromImage(b)) gr.CopyFromScreen(br.L, br.T, 0, 0, b.Size); b.Save(Path.Combine(dir, "fill-" + step.ToString("00") + ".png"), ImageFormat.Png); }
            }
        }
        finally { foreach (var f in forms) f.Close(); }
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }
}
