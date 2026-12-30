using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace TaskbarPlayer
{
    public sealed class TaskbarState
    {
        public IntPtr Taskbar;
        public bool Primary;
        public double Scale;
        public Placement Placement;
        public bool Covered;                 // a full-screen window is over the taskbar

        public bool Visible { get { return !Covered && Placement.Mode != BarMode.Hidden; } }
        public bool Same(TaskbarState o)
        {
            return Taskbar == o.Taskbar && Primary == o.Primary && Scale == o.Scale && Covered == o.Covered
                && Placement.Mode == o.Placement.Mode && Placement.Rect.Same(o.Placement.Rect) && Placement.OpensUp == o.Placement.OpensUp;
        }
    }

    /// <summary>
    /// Follows every taskbar from a background thread: where Start is, how much room is free,
    /// and whether the taskbar is on screen. Only reads; explorer is never modified.
    /// </summary>
    public sealed class TaskbarWatcher : IDisposable
    {
        const int PollMs = 250, FullScanMs = 3000, StartingMs = 10000;

        /// <summary>Tests only: act as if Windows stopped listing the taskbar buttons.</summary>
        public static volatile bool BlindForTests;

        /// <summary>Raised on the watcher thread when something changed.</summary>
        public event Action<List<TaskbarState>> Changed;
        /// <summary>Another window came to the front. Raised on the UI thread.</summary>
        public event Action ForegroundChanged;

        sealed class Tracked
        {
            public IntPtr Hwnd; public AutomationElement Start; public RectI StartRect, BarRect; public uint Dpi;
            public TaskbarSnapshot Snapshot; public int ScannedAt, FoundAt; public bool Covered;
        }

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Dictionary<IntPtr, Tracked> tracked = new Dictionary<IntPtr, Tracked>();
        readonly Native.WinEventProc onEvent;            // kept alive for the native hook
        readonly List<IntPtr> hooks = new List<IntPtr>();
        readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        List<TaskbarState> lastSent = new List<TaskbarState>();
        volatile Dictionary<IntPtr, IntPtr> barOf = new Dictionary<IntPtr, IntPtr>();   // taskbar -> our window
        volatile bool stop, rescan;
        bool misplaced;                      // one of our windows is not where it should be
        uint hookedPid;
        Thread thread;

        public TaskbarWatcher() { onEvent = OnWinEvent; }

        public void Start()
        {
            thread = new Thread(Loop) { IsBackground = true, Name = "taskbar" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void SetBars(Dictionary<IntPtr, IntPtr> map) { barOf = map; wake.Set(); }

        public void Refresh() { rescan = true; wake.Set(); }

        /// <summary>Must run on a thread with a message loop. Safe to call often.</summary>
        public void EnsureHooks()
        {
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            uint pid = tray == IntPtr.Zero ? 0 : Native.PidOf(tray);
            if (pid == hookedPid) return;
            Unhook();
            hookedPid = pid;
            hooks.Add(Native.SetWinEventHook(3, 3, IntPtr.Zero, onEvent, 0, 0, 0));                    // foreground
            if (pid != 0) hooks.Add(Native.SetWinEventHook(0x8002, 0x800B, IntPtr.Zero, onEvent, pid, 0, 0)); // explorer: show..move
            Refresh();
        }

        void Unhook() { foreach (IntPtr h in hooks) if (h != IntPtr.Zero) Native.UnhookWinEvent(h); hooks.Clear(); }

        void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (ev == 3) { var f = ForegroundChanged; if (f != null) f(); }
            if (ev == 3 || (hwnd != IntPtr.Zero && barOf.ContainsKey(hwnd))) wake.Set();
        }

        void Loop()
        {
            while (!stop)
            {
                wake.WaitOne(PollMs);
                if (stop) return;
                try { Tick(); }
                catch (Exception e) { Log.Write("taskbar", e); Thread.Sleep(500); }
                Thread.Sleep(15);              // merge bursts of events
            }
        }

        void Tick()
        {
            bool force = rescan; rescan = false; misplaced = false;
            var now = new List<TaskbarState>();
            var alive = new HashSet<IntPtr>();
            IntPtr main = Native.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) { alive.Add(main); Add(now, main, true, force); }
            IntPtr h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                if (alive.Add(h)) Add(now, h, false, force); else break;
            foreach (IntPtr k in new List<IntPtr>(tracked.Keys)) if (!alive.Contains(k)) tracked.Remove(k);

            bool same = !misplaced && now.Count == lastSent.Count;
            for (int i = 0; same && i < now.Count; i++) same = now[i].Same(lastSent[i]);
            if (same) return;
            lastSent = now;
            var c = Changed; if (c != null) c(now);
        }

        void Add(List<TaskbarState> list, IntPtr hwnd, bool primary, bool force)
        {
            RectI bar; if (!Native.GetWindowRect(hwnd, out bar) || !Native.IsWindowVisible(hwnd)) return;
            var mi = new Native.MONITORINFO { cbSize = 40 };
            if (!Native.GetMonitorInfo(Native.MonitorFromWindow(hwnd, 2), ref mi)) return;
            uint dpi = Native.GetDpiForWindow(hwnd); if (dpi == 0) dpi = 96;

            Tracked t;
            if (!tracked.TryGetValue(hwnd, out t)) { t = new Tracked { Hwnd = hwnd, FoundAt = Environment.TickCount }; tracked[hwnd] = t; force = true; }
            bool scan = force || t.Snapshot == null || t.Dpi != dpi || !t.BarRect.Same(bar)
                || unchecked(Environment.TickCount - t.ScannedAt) > FullScanMs || !StartUnmoved(t);
            if (scan)
            {
                TaskbarSnapshot s = null;
                try { if (!BlindForTests) s = Scan(t, bar); else t.Start = null; }
                catch (Exception e) { Log.Write("taskbar scan", e); }     // one taskbar must not stop the others
                if (s != null) t.Snapshot = s;
                else
                {
                    if (t.Snapshot == null && unchecked(Environment.TickCount - t.FoundAt) < StartingMs) return;          // explorer still starting
                    t.Snapshot = Layout.Blind(t.Snapshot, bar, dpi / 96.0, ChildRect(hwnd, "Start"), ChildRect(hwnd, "TrayNotifyWnd"), primary ? null : MainTrayIsLeft());      // looked at again on every tick
                    if (t.Snapshot == null) return;
                }
                t.Dpi = dpi; t.BarRect = bar; t.ScannedAt = Environment.TickCount;
            }
            t.Snapshot.Bar = bar; t.Snapshot.Monitor = mi.rcMonitor; t.Snapshot.Scale = dpi / 96.0;

            bool raise;
            bool covered = t.Covered = IsCovered(hwnd, mi.rcMonitor, t.Covered, out raise);
            var state = new TaskbarState { Taskbar = hwnd, Primary = primary, Scale = dpi / 96.0, Covered = covered, Placement = Layout.Compute(t.Snapshot) };
            list.Add(state);
            IntPtr mine;
            if (!state.Visible || !barOf.TryGetValue(hwnd, out mine) || !Native.IsWindowVisible(mine)) return;
            RectI at;       // Windows itself may move or resize the player when monitors or scaling change
            if (Native.GetWindowRect(mine, out at) && !at.Same(state.Placement.Rect)) misplaced = true;
            if (raise)
                Native.SetWindowPos(mine, Native.TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER | Native.SWP_ASYNC);
        }

        static bool StartUnmoved(Tracked t)
        {
            if (t.Start == null) return false;
            try { return ToRect(t.Start.Current.BoundingRectangle).Same(t.StartRect); }
            catch (Exception) { t.Start = null; return false; }     // explorer rebuilt the taskbar
        }

        static readonly System.Windows.Automation.Condition Buttons = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);

        static TaskbarSnapshot Scan(Tracked t, RectI bar)
        {
            var snap = new TaskbarSnapshot { Bar = bar };
            var cache = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.Full };
            cache.Add(AutomationElement.AutomationIdProperty);
            cache.Add(AutomationElement.ClassNameProperty);
            cache.Add(AutomationElement.BoundingRectangleProperty);
            AutomationElementCollection all;
            using (cache.Activate()) all = AutomationElement.FromHandle(t.Hwnd).FindAll(TreeScope.Descendants, Buttons);

            t.Start = null;
            RectI tray = new RectI();
            foreach (AutomationElement e in all)
            {
                RectI r = ToRect(e.Cached.BoundingRectangle);
                if (r.IsEmpty) continue;
                snap.Obstacles.Add(r);
                if (e.Cached.AutomationId == "StartButton") { t.Start = e; snap.Start = r; }
                else if ((e.Cached.ClassName ?? "").StartsWith("SystemTray.", StringComparison.Ordinal)) tray = Union(tray, r);
            }
            RectI wnd = ChildRect(t.Hwnd, "TrayNotifyWnd");
            if (!wnd.IsEmpty) tray = Union(tray, wnd);
            snap.Tray = tray;
            if (!tray.IsEmpty) snap.Obstacles.Add(tray);
            t.StartRect = snap.Start;
            return t.Start == null ? null : snap;
        }

        /// <summary>A native part of the taskbar. The one of Start is never visible, but follows the button.</summary>
        static RectI ChildRect(IntPtr taskbar, string name)
        {
            RectI r; IntPtr h = Native.FindWindowEx(taskbar, IntPtr.Zero, name, null);
            if (h == IntPtr.Zero || (name != "Start" && !Native.IsWindowVisible(h)) || !Native.GetWindowRect(h, out r)) return new RectI();
            return r;
        }

        /// <summary>True on a right to left Windows. A second taskbar has no native notification area to tell.</summary>
        static bool? MainTrayIsLeft()
        {
            IntPtr main = Native.FindWindow("Shell_TrayWnd", null); if (main == IntPtr.Zero) return null;
            RectI s = ChildRect(main, "Start"), t = ChildRect(main, "TrayNotifyWnd");
            if (s.IsEmpty || t.IsEmpty) return null;
            return t.Left + t.Right < s.Left + s.Right;
        }

        static RectI Union(RectI a, RectI b)
        {
            if (a.IsEmpty) return b;
            return new RectI(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
        }

        static RectI ToRect(Rect r)
        {
            if (r.IsEmpty || double.IsInfinity(r.Width) || double.IsNaN(r.Width)) return new RectI();
            return new RectI((int)Math.Round(r.Left), (int)Math.Round(r.Top), (int)Math.Round(r.Right), (int)Math.Round(r.Bottom));
        }

        /// <summary>
        /// Walks the windows from the top down to the taskbar. Windows drops the taskbar behind a full-screen
        /// window, so one that fills the monitor and comes first means the taskbar can't be seen.
        /// </summary>
        bool IsCovered(IntPtr taskbar, RectI mon, bool before, out bool raise)
        {
            IntPtr mine; barOf.TryGetValue(taskbar, out mine);
            bool sawMine = false; raise = false;
            uint shell = Native.PidOf(taskbar);
            IntPtr h = Native.GetTopWindow(IntPtr.Zero);
            for (int i = 0; i < 2000 && h != IntPtr.Zero; i++, h = Native.GetWindow(h, 2))
            {
                if (h == taskbar) { raise = !sawMine; return false; }
                if (h == mine) { sawMine = true; continue; }
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) continue;
                RectI r; if (!Native.GetWindowRect(h, out r)) continue;
                if (r.Left > mon.Left || r.Top > mon.Top || r.Right < mon.Right || r.Bottom < mon.Bottom) continue;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                if ((ex & (Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE)) != 0) continue;   // overlays (GPU, screen filters)
                uint pid = Native.PidOf(h);
                if (pid == shell || pid == ownPid || Native.IsCloaked(h) || Native.ClassOf(h) == "Windows.UI.Core.CoreWindow") continue;   // Start, Search
                return true;
            }
            return before;           // a window closed under the walk: decide again on the next tick
        }

        public void Dispose() { stop = true; wake.Set(); Unhook(); }
    }
}
