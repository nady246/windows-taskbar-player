using System;
using System.Collections.Generic;

namespace TaskbarPlayer
{
    public struct RectI
    {
        public int Left, Top, Right, Bottom;
        public RectI(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public bool IsEmpty { get { return Right <= Left || Bottom <= Top; } }
        public bool Same(RectI o) { return Left == o.Left && Top == o.Top && Right == o.Right && Bottom == o.Bottom; }
        public override string ToString() { return Left + "," + Top + "," + Right + "," + Bottom; }
    }

    public enum BarMode { Hidden, Mini, Compact, Full }

    /// <summary>What the taskbar looks like now, in physical pixels.</summary>
    public sealed class TaskbarSnapshot
    {
        public RectI Bar;
        public RectI Monitor;
        public double Scale = 1.0;
        public RectI Start;
        public RectI Tray;
        public List<RectI> Obstacles = new List<RectI>();
    }

    public sealed class Placement
    {
        public BarMode Mode;
        public RectI Rect;
        public bool OpensUp = true;
    }

    /// <summary>App badge size and position relative to the cover's physical top-left (0, 0).</summary>
    public struct BadgeLayout
    {
        public bool Show;
        public double Size, Inner, Icon, X, Y, Cover, CoverX, TotalWidth, TotalHeight;
    }

    /// <summary>Changing the volume by dragging its button. y grows downwards, in device independent units on the screen; one unit is one percent.</summary>
    public sealed class VolumeDrag
    {
        const double Slack = 4;                                  // less than this is a click
        int start, way; double from;
        public bool Moved { get; private set; }
        public VolumeDrag(double y, int volume) { from = y; start = volume; }

        /// <summary>The real volume became known after the press: a drag that has not begun counts from it.</summary>
        public void Restart(int volume) { if (!Moved) start = volume; }

        /// <summary>The volume for a drag that ended before the real volume was known.</summary>
        public int Late(int volume) { return Math.Max(0, Math.Min(100, volume + way)); }

        /// <summary>The volume for the mouse at y.</summary>
        public int Move(double y)
        {
            if (!Moved)
            {
                if (Math.Abs(y - from) < Slack) return start;
                Moved = true; from += y > from ? Slack : -Slack; way = (int)Math.Round(from - y);      // counts from here, so the first step is not a jump
            }
            double v = start + from - y, inside = Math.Max(0, Math.Min(100, v));
            from += inside - v;                                  // past an end: turning back works at once
            return (int)Math.Round(inside);
        }
    }

    /// <summary>Decides where the player goes. Pure arithmetic, see docs/SPEC.md for the rules.</summary>
    public static class Layout
    {
        const double Margin = 8, FullMin = 200, FullMax = 300, CompactWidth = 116, MiniWidth = 40, WidgetsWidth = 160;

        public static Placement Compute(TaskbarSnapshot s)
        {
            var hidden = new Placement { Mode = BarMode.Hidden };
            hidden.OpensUp = (s.Bar.Top + s.Bar.Bottom) >= (s.Monitor.Top + s.Monitor.Bottom);
            if (s.Bar.IsEmpty || s.Start.IsEmpty || s.Bar.Height > s.Bar.Width) return hidden;
            int visible = Math.Min(s.Bar.Bottom, s.Monitor.Bottom) - Math.Max(s.Bar.Top, s.Monitor.Top);
            if (visible * 2 < s.Bar.Height) return hidden;

            double scale = s.Scale > 0 ? s.Scale : 1.0;
            bool hasTray = !s.Tray.IsEmpty;
            bool trayIsLeft = hasTray && Center(s.Tray) < Center(s.Start);

            // Beside Start, on the side away from the notification area.
            Placement p = Beside(s, s.Start, !trayIsLeft, scale, hidden.OpensUp);
            if (p == null && hasTray) p = Beside(s, s.Tray, !trayIsLeft, scale, hidden.OpensUp);
            return p ?? hidden;
        }

        /// <summary>What to believe while Windows doesn't list the taskbar buttons: only the native Start and, on the main taskbar, the notification area are known.
        /// Returns the old snapshot when neither moved. Otherwise the side of the app buttons counts as taken. New app buttons that don't move Start can't be noticed.
        /// mainTrayIsLeft: the side of the main taskbar's notification area, for a second taskbar that was never seen whole.</summary>
        public static TaskbarSnapshot Blind(TaskbarSnapshot old, RectI bar, double scale, RectI start, RectI tray, bool? mainTrayIsLeft = null)
        {
            if (start.IsEmpty || start.Left < bar.Left || start.Right > bar.Right) return old;
            bool same = old != null && old.Bar.Same(bar) && old.Scale == scale;
            bool still = same && Near(start, old.Start);
            if (still && (tray.IsEmpty || Near(tray, old.Tray))) return old;
            if (tray.IsEmpty && (old == null || old.Tray.IsEmpty) && mainTrayIsLeft == null) return null;      // which side the apps are on is not known
            bool trayIsLeft = !tray.IsEmpty ? Center(tray) < Center(start) : old != null && !old.Tray.IsEmpty ? Center(old.Tray) < Center(old.Start) : mainTrayIsLeft.Value;
            if (tray.IsEmpty && same) tray = old.Tray;           // the clock of a second taskbar
            var s = new TaskbarSnapshot { Bar = bar, Scale = scale, Start = start, Tray = tray };
            if (old != null) s.Monitor = old.Monitor;
            if (still)                                           // only the notification area changed: the app buttons are where they were
            {
                foreach (RectI o in old.Obstacles) if (o.Left < old.Tray.Left || o.Right > old.Tray.Right) s.Obstacles.Add(o);
                s.Obstacles.Add(tray);
                return s;
            }
            bool widgets = old == null;                          // not known: may be there
            if (old != null)
                foreach (RectI o in old.Obstacles)               // the widgets button, on the free side of Start
                    if (trayIsLeft ? o.Left >= old.Start.Right : o.Right <= old.Start.Left) { if (same) s.Obstacles.Add(o); else widgets = true; }
            int room = (int)Math.Round(WidgetsWidth * (scale > 0 ? scale : 1.0));
            if (!same && widgets) s.Obstacles.Add(trayIsLeft ? new RectI(bar.Right - room, bar.Top, bar.Right, bar.Bottom) : new RectI(bar.Left, bar.Top, bar.Left + room, bar.Bottom));
            s.Obstacles.Add(start);
            if (!tray.IsEmpty) s.Obstacles.Add(tray);
            s.Obstacles.Add(trayIsLeft ? new RectI(bar.Left, bar.Top, start.Left, bar.Bottom) : new RectI(start.Right, bar.Top, bar.Right, bar.Bottom));
            return s;
        }

        /// <summary>The two sources round differently.</summary>
        static bool Near(RectI a, RectI b) { return Math.Abs(a.Left - b.Left) <= 2 && Math.Abs(a.Right - b.Right) <= 2; }

        static double Center(RectI r) { return (r.Left + (double)r.Right) / 2; }

        /// <summary>Places the flyout panel inside work minus gap; if larger than the space, keeps its top and left edges inside.</summary>
        public static RectI Panel(RectI work, RectI bar, bool hidden, bool opensUp, double scale, int width, int height)
        {
            int gap = (int)Math.Round(12 * (scale > 0 ? scale : 1.0));
            int x = hidden ? work.Left + gap : bar.Left + bar.Width / 2 - width / 2;
            x = Math.Max(work.Left + gap, Math.Min(x, work.Right - gap - width));
            int y = opensUp
                ? Math.Min(hidden ? work.Bottom : bar.Top, work.Bottom) - gap - height
                : Math.Max(hidden ? work.Top : bar.Bottom, work.Top) + gap;
            y = Math.Max(work.Top + gap, Math.Min(y, work.Bottom - gap - height));
            return new RectI(x, y, x + width, y + height);
        }

        static Placement Beside(TaskbarSnapshot s, RectI anchor, bool toLeft, double scale, bool opensUp)
        {
            int edge = toLeft ? anchor.Left : anchor.Right;
            if (edge < s.Bar.Left || edge > s.Bar.Right) return null;
            int far = toLeft ? s.Bar.Left : s.Bar.Right;
            foreach (RectI o in s.Obstacles)
            {
                if (o.IsEmpty || o.Bottom <= s.Bar.Top || o.Top >= s.Bar.Bottom) continue;
                if (toLeft && o.Left < edge) far = Math.Max(far, o.Right);
                if (!toLeft && o.Right > edge) far = Math.Min(far, o.Left);
            }
            int margin = (int)Math.Round(Margin * scale);
            int usablePx = (toLeft ? edge - far : far - edge) - 2 * margin;
            double usable = usablePx / scale + 1e-6;

            BarMode mode; double dip;
            if (usable >= FullMin) { mode = BarMode.Full; dip = Math.Min(usable, FullMax); }
            else if (usable >= CompactWidth) { mode = BarMode.Compact; dip = CompactWidth; }
            else if (usable >= MiniWidth) { mode = BarMode.Mini; dip = MiniWidth; }
            else return null;

            int width = Math.Min(usablePx, (int)Math.Round(dip * scale));
            int left = toLeft ? edge - margin - width : edge + margin;
            return new Placement { Mode = mode, OpensUp = opensUp, Rect = new RectI(left, s.Bar.Top, left + width, s.Bar.Bottom) };
        }

        /// <summary>The disc of the playing app: left of the cover, centered on it and never larger than it, the same for every app.
        /// A thick ring close around the logo (Nadav, 1.2.1). Spotify asks for a logo of 21+ px. Where the disc doesn't fit there is none.</summary>
        public static BadgeLayout Badge(bool taskbar, BarMode mode, double barWidth, double barHeight, double cover)
        {
            double size = taskbar ? 44 : 54, inner = taskbar ? 30 : 38, icon = taskbar ? 26 : 33, gap = taskbar ? 4 : 6;
            bool fits = taskbar ? cover > 0 && mode == BarMode.Full && barWidth >= 260 && barHeight >= size : cover >= size;
            if (!fits) return new BadgeLayout { Cover = cover, TotalWidth = cover, TotalHeight = cover };
            double big = Math.Max(cover, size);                          // on the taskbar the cover grows to the size of the disc
            return new BadgeLayout { Show = true, Size = size, Inner = inner, Icon = icon, Y = (big - size) / 2, Cover = big, CoverX = size + gap, TotalWidth = size + gap + big, TotalHeight = big };
        }
    }
}
