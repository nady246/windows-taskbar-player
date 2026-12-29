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

    /// <summary>Decides where the player goes. Pure arithmetic, see docs/SPEC.md for the rules.</summary>
    public static class Layout
    {
        const double Margin = 8, FullMin = 200, FullMax = 300, CompactWidth = 116, MiniWidth = 40;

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

        /// <summary>Computes app badge geometry relative to the cover's physical top-left; "right" is always physical right.</summary>
        public static BadgeLayout Badge(bool taskbar, BarMode mode, double barWidth, double barHeight, double cover, bool spotify)
        {
            var none = new BadgeLayout { Cover = cover, TotalWidth = cover, TotalHeight = cover };
            if (cover <= 0 || (taskbar && mode == BarMode.Hidden)) return none;
            if (spotify)      // left of the cover, centered on it, never larger than it; Spotify wants 21+ px with half its height kept clear
            {
                if (taskbar)
                {
                    if (mode != BarMode.Full || barWidth < 260 || barHeight < 44) return none;
                    const double size = 44.0;
                    double big = Math.Max(cover, size);                  // the cover grows to the size of the disc
                    return new BadgeLayout { Show = true, Size = size, Inner = 42.0, Icon = 21.0, Y = (big - size) * 0.5, Cover = big, CoverX = size + 4.0, TotalWidth = size + 4.0 + big, TotalHeight = big };
                }
                else
                {
                    const double size = 54.0;
                    if (cover < size) return none;
                    return new BadgeLayout { Show = true, Size = size, Inner = 44.0, Icon = 22.0, Y = (cover - size) * 0.5, Cover = cover, CoverX = size + 6.0, TotalWidth = size + 6.0 + cover, TotalHeight = cover };
                }
            }
            if (taskbar)
            {
                if (barHeight < 18.0) return none;
                double size = 18.0, icon = 10.0, inner = 11.0, inset = size / 16.0;
                double x = cover - inset - size * 0.5, y = cover - inset - size * 0.5;
                double coverTop = (barHeight - cover) * 0.5;
                if (coverTop + y + size > barHeight)
                {
                    double clamped = barHeight - coverTop - size;
                    x += Math.Min(inset, y - clamped);                   // keep overlap modest if a short bar pushes the badge up
                    y = clamped;
                }
                if (coverTop + y < 0) y = -coverTop;
                return new BadgeLayout { Show = true, Size = size, Inner = inner, Icon = icon, X = x, Y = y, Cover = cover, TotalWidth = Math.Max(cover, x + size), TotalHeight = Math.Max(cover, y + size) - Math.Min(0, y) };
            }
            else
            {
                double size = 34.0, icon = 18.0, inner = 20.0, inset = size / 16.0;
                double x = cover - inset - size * 0.5, y = cover - inset - size * 0.5;
                return new BadgeLayout { Show = true, Size = size, Inner = inner, Icon = icon, X = x, Y = y, Cover = cover, TotalWidth = Math.Max(cover, x + size), TotalHeight = Math.Max(cover, y + size) };
            }
        }
    }
}
