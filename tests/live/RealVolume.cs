// The volume button of the installed player with the real mouse and the real Spotify, on every screen. Puts the volume back. Usage: RealVolume.exe <screenshot dir> <stop at HH:mm>
// Stops at once when somebody else moves the mouse.
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text.RegularExpressions; using System.Threading; using System.Windows.Automation;
static class RealVolume
{
    struct P { public int X, Y; } struct R { public int L, T, Rt, B; } delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out P p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
    static int fail; static uint pid; static string dir; static DateTime end; static P mine; static bool held;
    static void Ok(bool b, string s) { Console.WriteLine((b ? "ok   " : "FAIL ") + s); if (!b) fail++; }
    static void Check() { P p; GetCursorPos(out p); if (Math.Abs(p.X - mine.X) > 3 || Math.Abs(p.Y - mine.Y) > 3) throw new Exception("somebody moved the mouse, stopped"); if (DateTime.Now > end) throw new Exception("out of time, stopped"); }
    static void Go(int x, int y) { SetCursorPos(x, y); GetCursorPos(out mine); Thread.Sleep(25); }
    static void Btn(bool down) { mouse_event(down ? 2u : 4u, 0, 0, 0, IntPtr.Zero); held = down; Thread.Sleep(40); }
    static List<IntPtr> Windows() { var l = new List<IntPtr>(); EnumWindows(delegate(IntPtr h, IntPtr x) { uint q; GetWindowThreadProcessId(h, out q); R r; GetWindowRect(h, out r); if (q == pid && IsWindowVisible(h) && r.Rt - r.L > 20) l.Add(h); return true; }, IntPtr.Zero); return l; }
    static AutomationElement Vol(IntPtr w) { try { return AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Cast<AutomationElement>().FirstOrDefault(delegate(AutomationElement e) { string n = e.Current.Name; return n.StartsWith("Spotify volume") || n.StartsWith("ווליום Spotify") || n.Contains("change its volume") || n.Contains("לשנות את הווליום"); }); } catch (ElementNotAvailableException) { return null; } }
    static int Value(IntPtr w) { var e = Vol(w); if (e == null) return -1; var m = Regex.Match(e.Current.Name, @"(\d+)%"); return m.Success ? int.Parse(m.Groups[1].Value) : -1; }
    static int Sliders(IntPtr w) { return AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Slider)).Cast<AutomationElement>().Count(delegate(AutomationElement e) { return !e.Current.IsOffscreen; }); }
    static void Shot(string name, IntPtr h) { R r; GetWindowRect(h, out r); using (var b = new Bitmap(r.Rt - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, b.Size); b.Save(Path.Combine(dir, name)); } }
    static void Drag(int x, int y, double dips, double k) { Go(x, y); Check(); Btn(true); int n = 12; for (int i = 1; i <= n; i++) { Check(); Go(x, y - (int)Math.Round(dips * k * i / n)); } Btn(false); }
    [STAThread] static int Main(string[] a)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4)); dir = a[0]; end = DateTime.Today + TimeSpan.Parse(a[1]); P home; GetCursorPos(out home); mine = home;
        try
        {
            pid = (uint)Process.GetProcessesByName("TaskbarPlayer").First().Id; foreach (IntPtr h in Windows()) if (Vol(h) != null) { SendEsc(h); SendEsc(h); } var bars = Windows().Where(delegate(IntPtr h) { R q; GetWindowRect(h, out q); return (q.B - q.T) * 96.0 / GetDpiForWindow(h) < 70; }).ToList(); Console.WriteLine("bars: " + bars.Count); int no = 0;
            foreach (IntPtr bar in bars)
            {
                no++; R b; GetWindowRect(bar, out b); double k = GetDpiForWindow(bar) / 96.0; string id = "screen " + no + " (" + (k * 100) + "%): "; IntPtr panel = IntPtr.Zero;
                Console.WriteLine(id + b.L + "," + b.T + " " + (b.Rt - b.L) + "x" + (b.B - b.T) + " " + string.Join(" / ", AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Cast<AutomationElement>().Select(delegate(AutomationElement e) { return e.Current.Name; })));
                foreach (double at in new[] { 0.5, 0.35, 0.2 }) { Check(); Go(b.L + (int)((b.Rt - b.L) * at), (b.T + b.B) / 2); Btn(true); Btn(false); for (int i = 0; i < 15 && panel == IntPtr.Zero; i++) { Thread.Sleep(100); panel = Windows().FirstOrDefault(delegate(IntPtr h) { return !bars.Contains(h) && Vol(h) != null; }); } if (panel != IntPtr.Zero) break; }
                Ok(panel != IntPtr.Zero, id + "a click opens the panel"); if (panel == IntPtr.Zero) continue;
                Thread.Sleep(500); var r = Vol(panel).Current.BoundingRectangle; int x = (int)(r.Left + r.Width / 2), y = (int)(r.Top + r.Height / 2); Go(x, y); Thread.Sleep(1500); Shot("real-" + no + ".png", panel);
                int was = Value(panel); Console.WriteLine(id + "button says: " + Vol(panel).Current.Name + (Vol(panel).Current.IsEnabled ? "" : " (disabled)")); Ok(was >= 0, id + "Spotify's volume is known"); if (was < 0) { SendEsc(panel); continue; }
                int dir1 = was <= 70 ? 1 : -1, one = Sliders(panel);
                Drag(x, y, dir1 * 24, k); Thread.Sleep(300); int up = Value(panel); Ok(Math.Abs(up - was - dir1 * 20) <= 1, id + "a drag of 24 changes it by 20: " + was + " to " + up); Ok(Sliders(panel) == one, id + "and doesn't open the slider");
                Go(x, y); Thread.Sleep(3000); int held2 = Value(panel); Go(x, y + (int)(60 * k)); Go(x, y); Thread.Sleep(1200); Ok(Value(panel) == up && held2 == up, id + "Spotify itself answers the same afterwards: " + Value(panel));
                Drag(x, y, -dir1 * 24, k); Thread.Sleep(3000); Ok(Value(panel) == was, id + "back to " + was + ": " + Value(panel));
                Go(x, y); Check(); Btn(true); Btn(false); Thread.Sleep(500); Ok(Sliders(panel) == one + 1 && Value(panel) == was, id + "a click opens the slider and changes nothing: " + Value(panel)); Shot("real-" + no + "-slider.png", panel);
                Check(); Btn(true); Btn(false); Thread.Sleep(400); Ok(Sliders(panel) == one, id + "a second click closes it");
                SendEsc(panel);
            }
        }
        catch (Exception e) { Ok(false, e.Message); }
        finally { if (held) Btn(false); if (DateTime.Now <= end) SetCursorPos(home.X, home.Y); }
        Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail;
    }
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    static void SendEsc(IntPtr p) { PostMessage(p, 0x100, new IntPtr(0x1B), IntPtr.Zero); Thread.Sleep(600); }
}
