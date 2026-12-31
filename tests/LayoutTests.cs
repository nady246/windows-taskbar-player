using System;
using System.Collections.Generic;
using TaskbarPlayer;

namespace TaskbarPlayer.Tests
{
    public static class LayoutTests
    {
        public static void Run()
        {
            RunRule1HiddenTests();
            RunThresholdAndScaleTests();
            RunFallbackBesideTrayTests();
            RunWidgetsAndObstacleTests();
            RunRtlTests();
            RunBarPositionAndMonitorOriginTests();
            RunEmptyEdgeCaseTests();
            RunRealSampleTest();
            RunRandomisedPropertyTest();
            RunPanelTests();
            RunBadgeTests();
            RunBlindTests();
            RunVolumeDragTests();
        }

        private static void RunVolumeDragTests()
        {
            var d = new VolumeDrag(500, 50);
            T.Eq(50, d.Move(503), "drag: 3 units is still a click"); T.Eq(50, d.Move(496.5), "drag: the other way too"); T.Ok(!d.Moved, "drag: not moved yet");
            T.Eq(50, d.Move(496), "drag: starts without a jump"); T.Ok(d.Moved, "drag: moved");
            T.Eq(60, d.Move(486), "drag: up is louder, one unit is one percent"); T.Eq(40, d.Move(506), "drag: down is quieter");
            T.Eq(50, d.Move(496), "drag: back at the start"); T.Ok(d.Moved, "drag: back at the start is still a drag");
            T.Eq(100, d.Move(300), "drag: stops at 100"); T.Eq(99, d.Move(301), "drag: turning back at the top works at once");
            T.Eq(0, d.Move(900), "drag: stops at 0"); T.Eq(5, d.Move(895), "drag: turning back at the bottom works at once");
            d = new VolumeDrag(500, 57); d.Restart(10); T.Eq(10, d.Move(496), "drag: starts from the volume that became known after the press"); d.Restart(90); T.Eq(11, d.Move(495), "drag: once it began, nothing moves its start");
            d = new VolumeDrag(-700, 20); T.Eq(20, d.Move(-696), "drag: down, on a screen above the main one"); T.Eq(14, d.Move(-690), "drag: goes on from there");
            d = new VolumeDrag(10, 100); T.Eq(100, d.Move(-90), "drag: up from 100"); T.Eq(98, d.Move(-88), "drag: and down again");
        }

        // Explorer's accessibility tree can go blank: only the native Start window and the notification area are known then.
        private static void RunBlindTests()
        {
            var bar = new RectI(0, 1516, 2560, 1600); var tray = new RectI(1949, 1516, 2560, 1600); var widgets = new RectI(0, 1516, 60, 1600);
            var full = new TaskbarSnapshot { Bar = bar, Monitor = new RectI(0, 0, 2560, 1600), Scale = 1.75, Start = new RectI(143, 1516, 222, 1600), Tray = tray };
            full.Obstacles.AddRange(new[] { full.Start, tray, new RectI(222, 1516, 1846, 1600) });
            T.Ok(Layout.Compute(full).Mode == BarMode.Mini, "blind: a full taskbar starts with the small player");
            TaskbarSnapshot now = Layout.Blind(full, bar, 1.75, new RectI(450, 1516, 529, 1600), tray);
            Placement p = Layout.Compute(now);
            T.Ok(p.Mode == BarMode.Full && p.Rect.Right <= 450 && p.Rect.Left >= 0, "blind: Start moved away, the player follows it: " + p.Mode + " " + p.Rect);
            T.Ok(ReferenceEquals(Layout.Blind(full, bar, 1.75, new RectI(142, 1516, 221, 1600), tray), full), "blind: Start did not move, everything known is kept");
            T.Ok(ReferenceEquals(Layout.Blind(now, bar, 1.75, new RectI(450, 1516, 529, 1600), tray), now), "blind: the second blind look changes nothing");
            T.Ok(ReferenceEquals(Layout.Blind(full, bar, 1.75, new RectI(), tray), full), "blind: without a native Start nothing is guessed");
            T.Ok(ReferenceEquals(Layout.Blind(full, bar, 1.75, new RectI(5000, 1516, 5080, 1600), tray), full), "blind: a Start outside the taskbar is not believed");

            full.Obstacles.Add(widgets);
            p = Layout.Compute(Layout.Blind(full, bar, 1.75, new RectI(450, 1516, 529, 1600), tray));
            T.Ok(p.Mode != BarMode.Hidden && p.Rect.Left >= widgets.Right, "blind: stays clear of the widgets button: " + p.Rect);
            p = Layout.Compute(Layout.Blind(full, bar, 1.75, new RectI(66, 1516, 145, 1600), tray));
            T.Ok(p.Mode == BarMode.Hidden, "blind: no room left of Start, and the app buttons are unknown: hidden, not on top of them: " + p.Rect);

            var small = new RectI(0, 1032, 1920, 1080); var smallTray = new RectI(1600, 1032, 1920, 1080);        // the other monitor went away, scaling changed
            now = Layout.Blind(full, small, 1.0, new RectI(700, 1032, 745, 1080), smallTray); now.Monitor = new RectI(0, 0, 1920, 1080);
            p = Layout.Compute(now);
            T.Ok(p.Mode == BarMode.Full && p.Rect.Right <= 700 && p.Rect.Top == 1032 && p.Rect.Bottom == 1080, "blind: new size and scaling, nothing from the old taskbar is used: " + p.Rect);

            var rtl = new TaskbarSnapshot { Bar = bar, Monitor = full.Monitor, Scale = 1.75, Start = new RectI(2338, 1516, 2417, 1600), Tray = new RectI(0, 1516, 611, 1600) };
            rtl.Obstacles.AddRange(new[] { rtl.Start, rtl.Tray, new RectI(714, 1516, 2338, 1600) });
            p = Layout.Compute(Layout.Blind(rtl, bar, 1.75, new RectI(2031, 1516, 2110, 1600), rtl.Tray));
            T.Ok(p.Mode == BarMode.Full && p.Rect.Left >= 2110 && p.Rect.Right <= 2560, "blind: right to left taskbar: " + p.Rect);

            // A second taskbar has no native notification area: which side the apps are on is known from before.
            var bar2 = new RectI(0, 1032, 1366, 1080); var mon2 = new RectI(0, 0, 1366, 1080);
            var rtl2 = new TaskbarSnapshot { Bar = bar2, Monitor = mon2, Start = new RectI(1100, 1032, 1145, 1080), Tray = new RectI(0, 1032, 120, 1080) };
            rtl2.Obstacles.AddRange(new[] { rtl2.Start, rtl2.Tray, new RectI(820, 1032, 1100, 1080) });
            foreach (int x in new[] { 1122, 1144, 1166, 1210, 1254, 1040, 900 })
            {
                p = Layout.Compute(Layout.Blind(rtl2, bar2, 1.0, new RectI(x, 1032, x + 45, 1080), new RectI()));
                T.Ok(p.Mode == BarMode.Hidden || p.Rect.Left >= x + 45, "blind: right to left second taskbar, Start at " + x + ": never on the app side: " + p.Mode + " " + p.Rect);
            }
            var left = new TaskbarSnapshot { Bar = small, Monitor = new RectI(0, 0, 1920, 1080), Start = new RectI(0, 1032, 45, 1080), Tray = smallTray };
            left.Obstacles.AddRange(new[] { left.Start, left.Tray, new RectI(45, 1032, 1250, 1080) });
            T.Ok(ReferenceEquals(Layout.Blind(left, small, 1.0, left.Start, new RectI(1601, 1032, 1920, 1080)), left), "blind: Start on the left, nothing moved: kept");
            p = Layout.Compute(Layout.Blind(left, small, 1.0, left.Start, new RectI(1540, 1032, 1920, 1080)));
            T.Ok(p.Mode == BarMode.Hidden || p.Rect.Right <= 1540, "blind: the notification area grew: not on top of it: " + p.Mode + " " + p.Rect);
            // On a left aligned taskbar the apps lie between Start and the notification area: a changed clock or a new tray icon must not hide the player.
            foreach (int x in new[] { 1590, 1610, 1540 })
            {
                var grown = Layout.Blind(left, small, 1.0, left.Start, new RectI(x, 1032, 1920, 1080)); p = Layout.Compute(grown);
                T.Ok(p.Mode == BarMode.Full && p.Rect.Right <= x && p.Rect.Left >= 1250, "blind, Start on the left, notification area now at " + x + ": between the apps and it: " + p.Mode + " " + p.Rect);
                p = Layout.Compute(Layout.Blind(grown, small, 1.0, left.Start, smallTray));
                T.Ok(p.Mode == BarMode.Full && p.Rect.Same(Layout.Compute(left).Rect), "blind, Start on the left, and back again: " + p.Mode + " " + p.Rect);
            }
            // A second taskbar that was never seen: its side is the one of the main taskbar, and without one nothing is guessed.
            var start2 = new RectI(1100, 1032, 1145, 1080);
            T.Ok(Layout.Blind(null, bar2, 1.0, start2, new RectI()) == null, "blind second taskbar from the start, side not known: nothing");
            now = Layout.Blind(null, bar2, 1.0, start2, new RectI(), true); now.Monitor = mon2; p = Layout.Compute(now);
            T.Ok(p.Mode == BarMode.Hidden || p.Rect.Left >= 1145, "blind second taskbar from the start, right to left: not on the apps: " + p.Mode + " " + p.Rect);
            p = Layout.Compute(Layout.Blind(now, bar2, 1.0, new RectI(1050, 1032, 1095, 1080), new RectI(), true));
            T.Ok(p.Mode == BarMode.Hidden || p.Rect.Left >= 1095, "blind second taskbar, right to left, Start moved: not on the apps: " + p.Mode + " " + p.Rect);
            now = Layout.Blind(null, bar2, 1.0, new RectI(500, 1032, 545, 1080), new RectI(), false); now.Monitor = mon2; p = Layout.Compute(now);
            T.Ok(p.Mode == BarMode.Full && p.Rect.Right <= 500 && p.Rect.Left >= 160, "blind second taskbar from the start, left to right: " + p.Mode + " " + p.Rect);
            var noClock = new TaskbarSnapshot { Bar = bar2, Monitor = mon2, Start = new RectI(700, 1032, 745, 1080) }; noClock.Obstacles.AddRange(new[] { noClock.Start, new RectI(745, 1032, 1100, 1080) });
            T.Ok(ReferenceEquals(Layout.Blind(noClock, bar2, 1.0, noClock.Start, new RectI()), noClock), "blind second taskbar without a clock, nothing moved: kept");
            T.Ok(Layout.Blind(noClock, bar2, 1.0, new RectI(500, 1032, 545, 1080), new RectI()) == null, "blind second taskbar without a clock, Start moved, side not known: nothing, not the old place");
            // Nothing known from before, or from another size: room is kept for a widgets button that can't be seen.
            now = Layout.Blind(null, small, 1.0, new RectI(700, 1032, 745, 1080), smallTray); now.Monitor = new RectI(0, 0, 1920, 1080); p = Layout.Compute(now);
            T.Ok(p.Mode == BarMode.Full && p.Rect.Right <= 700 && p.Rect.Left >= 160, "blind from the start: beside Start, clear of a widgets button: " + p.Rect);
            now = Layout.Blind(full, small, 1.0, new RectI(257, 1032, 302, 1080), smallTray); now.Monitor = new RectI(0, 0, 1920, 1080); p = Layout.Compute(now);
            T.Ok(p.Mode == BarMode.Hidden || p.Rect.Left >= 160, "blind, new scaling, widgets button before: room is kept for it: " + p.Mode + " " + p.Rect);
            T.Ok(Layout.Blind(null, small, 1.0, new RectI(), smallTray) == null, "blind from the start without a native Start: nothing");
        }

        private static bool IsEmptyRect(RectI r)
        {
            return r.Right <= r.Left || r.Bottom <= r.Top;
        }

        private static bool Overlaps(RectI a, RectI b)
        {
            if (IsEmptyRect(a) || IsEmptyRect(b)) return false;
            return a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
        }

        private static bool IsInside(RectI inner, RectI outer)
        {
            return inner.Left >= outer.Left && inner.Right <= outer.Right
                && inner.Top >= outer.Top && inner.Bottom <= outer.Bottom;
        }

        private static void EdgeNear(int expected, int actual, string name)
        {
            int diff = Math.Abs(expected - actual);
            T.Ok(diff <= 1, name + " (expected " + expected + " +-1, got " + actual + ")");
        }

        private static void ExpectVisible(
            Placement p,
            TaskbarSnapshot s,
            BarMode expectedMode,
            int expectedLeft,
            int expectedTop,
            int expectedRight,
            int expectedBottom,
            bool expectedOpensUp,
            string prefix)
        {
            T.Ok(p != null, prefix + ": placement non-null");
            if (p == null) return;
            T.Eq(expectedMode, p.Mode, prefix + ": Mode");
            EdgeNear(expectedLeft, p.Rect.Left, prefix + ": Left");
            T.Eq(expectedTop, p.Rect.Top, prefix + ": Top");
            EdgeNear(expectedRight, p.Rect.Right, prefix + ": Right");
            T.Eq(expectedBottom, p.Rect.Bottom, prefix + ": Bottom");
            T.Eq(expectedOpensUp, p.OpensUp, prefix + ": OpensUp");
            AssertInvariants(p, s, prefix);
        }

        private static void ExpectHidden(Placement p, string prefix)
        {
            T.Ok(p != null, prefix + ": placement non-null");
            if (p == null) return;
            T.Eq(BarMode.Hidden, p.Mode, prefix + ": Mode");
        }

        private static void AssertInvariants(Placement p, TaskbarSnapshot s, string prefix)
        {
            if (p.Mode == BarMode.Hidden) return;
            T.Ok(!IsEmptyRect(p.Rect), prefix + ": rect non-empty");
            T.Ok(IsInside(p.Rect, s.Bar), prefix + ": rect inside bar");
            if (s.Obstacles != null)
            {
                for (int i = 0; i < s.Obstacles.Count; i++)
                {
                    T.Ok(!Overlaps(p.Rect, s.Obstacles[i]), prefix + ": no overlap obstacle[" + i + "]");
                }
            }
        }

        private static TaskbarSnapshot MakeLtrSnapshot(
            RectI monitor,
            RectI bar,
            double scale,
            RectI start,
            RectI tray,
            params RectI[] extraObstacles)
        {
            List<RectI> obs = new List<RectI>();
            if (!IsEmptyRect(start)) obs.Add(start);
            if (!IsEmptyRect(tray)) obs.Add(tray);
            if (extraObstacles != null)
            {
                for (int i = 0; i < extraObstacles.Length; i++)
                {
                    obs.Add(extraObstacles[i]);
                }
            }
            return new TaskbarSnapshot
            {
                Monitor = monitor,
                Bar = bar,
                Scale = scale,
                Start = start,
                Tray = tray,
                Obstacles = obs
            };
        }

        private static void RunRule1HiddenTests()
        {
            RectI mon = new RectI(0, 0, 1920, 1080);
            RectI bottomBar = new RectI(0, 1032, 1920, 1080);
            RectI empty = new RectI(0, 0, 0, 0);

            T.Case("Rule1_EmptyStart_Hidden", () =>
            {
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bottomBar, 1.0,
                    empty,
                    new RectI(1600, 1032, 1920, 1080));
                ExpectHidden(Layout.Compute(s), "EmptyStart");
            });

            T.Case("Rule1_VerticalBar_Left_Hidden", () =>
            {
                RectI bar = new RectI(0, 0, 60, 1080);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(0, 400, 60, 448),
                    new RectI(0, 900, 60, 1080));
                ExpectHidden(Layout.Compute(s), "VerticalBarLeft");
            });

            T.Case("Rule1_VerticalBar_Right_Hidden", () =>
            {
                RectI bar = new RectI(1860, 0, 1920, 1080);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(1860, 400, 1920, 448),
                    new RectI(1860, 900, 1920, 1080));
                ExpectHidden(Layout.Compute(s), "VerticalBarRight");
            });

            T.Case("Rule1_AutoHidden_Bottom2pxVisible_Hidden", () =>
            {
                // Bar height 48; only 2 px (1078..1080) inside monitor (< 24).
                RectI bar = new RectI(0, 1078, 1920, 1126);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(600, 1078, 648, 1126),
                    new RectI(1600, 1078, 1920, 1126));
                ExpectHidden(Layout.Compute(s), "AutoHiddenBottom2px");
            });

            T.Case("Rule1_AutoHidden_JustBelowHalf_Hidden", () =>
            {
                // Bar height 48; 23 px (1057..1080) inside monitor (< 24).
                RectI bar = new RectI(0, 1057, 1920, 1105);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(600, 1057, 648, 1105),
                    new RectI(1600, 1057, 1920, 1105));
                ExpectHidden(Layout.Compute(s), "AutoHidden23of48");
            });

            T.Case("Rule1_AutoHidden_ExactlyHalf_Visible", () =>
            {
                // Bar height 48; 24 px (1056..1080) inside monitor (not less than half).
                RectI bar = new RectI(0, 1056, 1920, 1104);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(600, 1056, 648, 1104),
                    new RectI(1600, 1056, 1920, 1104));
                // gap = 600, usable = 584 -> Full, width = 300, Right = 592, Left = 292.
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 292, 1056, 592, 1104, true, "HalfVisible24of48");
            });

            T.Case("Rule1_AutoHidden_CompletelyOffscreen_Hidden", () =>
            {
                RectI bar = new RectI(0, 1080, 1920, 1128);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(600, 1080, 648, 1128),
                    new RectI(1600, 1080, 1920, 1128));
                ExpectHidden(Layout.Compute(s), "AutoHiddenOffscreen");
            });

            T.Case("Rule1_AutoHidden_Top2pxVisible_Hidden", () =>
            {
                // Top bar height 48; only 2 px (0..2) inside monitor (< 24).
                RectI bar = new RectI(0, -46, 1920, 2);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(600, -46, 648, 2),
                    new RectI(1600, -46, 1920, 2));
                ExpectHidden(Layout.Compute(s), "AutoHiddenTop2px");
            });
        }

        private static void RunThresholdAndScaleTests()
        {
            // Every threshold (40, 116, 200, 300 DIP) and margin (8 DIP) is an exact integer
            // number of pixels at scales 1.0, 1.25, 1.5, 1.75, and 2.0.
            // A blocker sits right against Tray so below-Mini yields Hidden cleanly.
            RectI mon = new RectI(0, 0, 2560, 1600);
            RectI bar = new RectI(0, 1520, 2560, 1600);
            RectI tray = new RectI(2100, 1520, 2560, 1600);
            RectI trayBlocker = new RectI(2090, 1520, 2100, 1600);

            // --- Scale 1.0 (m=8, Full>=200 cap=300, Compact=116, Mini=40) ---
            T.Case("Scale100_Full_CappedAt300Dip", () =>
            {
                // gap = 500, usable = 484 > 300 -> Full, width = 300, Right = 492, Left = 192
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(500, 1520, 560, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 192, 1520, 492, 1600, true, "Scale100_FullCap");
            });

            T.Case("Scale100_Full_Exact300Dip", () =>
            {
                // gap = 316, usable = 300 -> Full, width = 300, Right = 308, Left = 8
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(316, 1520, 376, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 8, 1520, 308, 1600, true, "Scale100_Full300");
            });

            T.Case("Scale100_Full_Mid250Dip", () =>
            {
                // gap = 266, usable = 250 -> Full, width = 250, Right = 258, Left = 8
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(266, 1520, 326, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 8, 1520, 258, 1600, true, "Scale100_Full250");
            });

            T.Case("Scale100_Threshold200_At200Dip_Full", () =>
            {
                // gap = 216, usable = 200 -> Full, width = 200, Right = 208, Left = 8
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(216, 1520, 276, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 8, 1520, 208, 1600, true, "Scale100_At200");
            });

            T.Case("Scale100_Threshold200_Below199Dip_Compact", () =>
            {
                // gap = 215, usable = 199 -> Compact, width = 116, Right = 207, Left = 91
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(215, 1520, 275, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Compact, 91, 1520, 207, 1600, true, "Scale100_Below200");
            });

            T.Case("Scale100_Threshold116_At116Dip_Compact", () =>
            {
                // gap = 132, usable = 116 -> Compact, width = 116, Right = 124, Left = 8
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(132, 1520, 192, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Compact, 8, 1520, 124, 1600, true, "Scale100_At116");
            });

            T.Case("Scale100_Threshold116_Below115Dip_Mini", () =>
            {
                // gap = 131, usable = 115 -> Mini, width = 40, Right = 123, Left = 83
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(131, 1520, 191, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Mini, 83, 1520, 123, 1600, true, "Scale100_Below116");
            });

            T.Case("Scale100_Threshold40_At40Dip_Mini", () =>
            {
                // gap = 56, usable = 40 -> Mini, width = 40, Right = 48, Left = 8
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(56, 1520, 116, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(s), s, BarMode.Mini, 8, 1520, 48, 1600, true, "Scale100_At40");
            });

            T.Case("Scale100_Threshold40_Below39Dip_Hidden", () =>
            {
                // gap = 55, usable = 39 < 40, tray blocked -> Hidden
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, new RectI(55, 1520, 115, 1600), tray, trayBlocker);
                ExpectHidden(Layout.Compute(s), "Scale100_Below40");
            });

            // --- Scale 1.25 (m=10, Full>=250 cap=375, Compact=145, Mini=50) ---
            T.Case("Scale125_AllModesAndThresholds", () =>
            {
                TaskbarSnapshot sCap = MakeLtrSnapshot(mon, bar, 1.25, new RectI(500, 1520, 560, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCap), sCap, BarMode.Full, 115, 1520, 490, 1600, true, "Scale125_FullCap");

                TaskbarSnapshot sFull = MakeLtrSnapshot(mon, bar, 1.25, new RectI(270, 1520, 330, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sFull), sFull, BarMode.Full, 10, 1520, 260, 1600, true, "Scale125_At200Dip");

                TaskbarSnapshot sBelowFull = MakeLtrSnapshot(mon, bar, 1.25, new RectI(269, 1520, 329, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowFull), sBelowFull, BarMode.Compact, 114, 1520, 259, 1600, true, "Scale125_Below200Dip");

                TaskbarSnapshot sCompact = MakeLtrSnapshot(mon, bar, 1.25, new RectI(165, 1520, 225, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCompact), sCompact, BarMode.Compact, 10, 1520, 155, 1600, true, "Scale125_At116Dip");

                TaskbarSnapshot sBelowCompact = MakeLtrSnapshot(mon, bar, 1.25, new RectI(164, 1520, 224, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowCompact), sBelowCompact, BarMode.Mini, 104, 1520, 154, 1600, true, "Scale125_Below116Dip");

                TaskbarSnapshot sMini = MakeLtrSnapshot(mon, bar, 1.25, new RectI(70, 1520, 130, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sMini), sMini, BarMode.Mini, 10, 1520, 60, 1600, true, "Scale125_At40Dip");

                TaskbarSnapshot sHidden = MakeLtrSnapshot(mon, bar, 1.25, new RectI(69, 1520, 129, 1600), tray, trayBlocker);
                ExpectHidden(Layout.Compute(sHidden), "Scale125_Below40Dip");
            });

            // --- Scale 1.5 (m=12, Full>=300 cap=450, Compact=174, Mini=60) ---
            T.Case("Scale150_AllModesAndThresholds", () =>
            {
                TaskbarSnapshot sCap = MakeLtrSnapshot(mon, bar, 1.5, new RectI(600, 1520, 660, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCap), sCap, BarMode.Full, 138, 1520, 588, 1600, true, "Scale150_FullCap");

                TaskbarSnapshot sFull = MakeLtrSnapshot(mon, bar, 1.5, new RectI(324, 1520, 384, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sFull), sFull, BarMode.Full, 12, 1520, 312, 1600, true, "Scale150_At200Dip");

                TaskbarSnapshot sBelowFull = MakeLtrSnapshot(mon, bar, 1.5, new RectI(323, 1520, 383, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowFull), sBelowFull, BarMode.Compact, 137, 1520, 311, 1600, true, "Scale150_Below200Dip");

                TaskbarSnapshot sCompact = MakeLtrSnapshot(mon, bar, 1.5, new RectI(198, 1520, 258, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCompact), sCompact, BarMode.Compact, 12, 1520, 186, 1600, true, "Scale150_At116Dip");

                TaskbarSnapshot sBelowCompact = MakeLtrSnapshot(mon, bar, 1.5, new RectI(197, 1520, 257, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowCompact), sBelowCompact, BarMode.Mini, 125, 1520, 185, 1600, true, "Scale150_Below116Dip");

                TaskbarSnapshot sMini = MakeLtrSnapshot(mon, bar, 1.5, new RectI(84, 1520, 144, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sMini), sMini, BarMode.Mini, 12, 1520, 72, 1600, true, "Scale150_At40Dip");

                TaskbarSnapshot sHidden = MakeLtrSnapshot(mon, bar, 1.5, new RectI(83, 1520, 143, 1600), tray, trayBlocker);
                ExpectHidden(Layout.Compute(sHidden), "Scale150_Below40Dip");
            });

            // --- Scale 1.75 (m=14, Full>=350 cap=525, Compact=203, Mini=70) ---
            T.Case("Scale175_AllModesAndThresholds", () =>
            {
                TaskbarSnapshot sCap = MakeLtrSnapshot(mon, bar, 1.75, new RectI(700, 1520, 760, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCap), sCap, BarMode.Full, 161, 1520, 686, 1600, true, "Scale175_FullCap");

                TaskbarSnapshot sFull = MakeLtrSnapshot(mon, bar, 1.75, new RectI(378, 1520, 438, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sFull), sFull, BarMode.Full, 14, 1520, 364, 1600, true, "Scale175_At200Dip");

                TaskbarSnapshot sBelowFull = MakeLtrSnapshot(mon, bar, 1.75, new RectI(377, 1520, 437, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowFull), sBelowFull, BarMode.Compact, 160, 1520, 363, 1600, true, "Scale175_Below200Dip");

                TaskbarSnapshot sCompact = MakeLtrSnapshot(mon, bar, 1.75, new RectI(231, 1520, 291, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCompact), sCompact, BarMode.Compact, 14, 1520, 217, 1600, true, "Scale175_At116Dip");

                TaskbarSnapshot sBelowCompact = MakeLtrSnapshot(mon, bar, 1.75, new RectI(230, 1520, 290, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowCompact), sBelowCompact, BarMode.Mini, 146, 1520, 216, 1600, true, "Scale175_Below116Dip");

                TaskbarSnapshot sMini = MakeLtrSnapshot(mon, bar, 1.75, new RectI(98, 1520, 158, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sMini), sMini, BarMode.Mini, 14, 1520, 84, 1600, true, "Scale175_At40Dip");

                TaskbarSnapshot sHidden = MakeLtrSnapshot(mon, bar, 1.75, new RectI(97, 1520, 157, 1600), tray, trayBlocker);
                ExpectHidden(Layout.Compute(sHidden), "Scale175_Below40Dip");
            });

            // --- Scale 2.0 (m=16, Full>=400 cap=600, Compact=232, Mini=80) ---
            T.Case("Scale200_AllModesAndThresholds", () =>
            {
                TaskbarSnapshot sCap = MakeLtrSnapshot(mon, bar, 2.0, new RectI(900, 1520, 960, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCap), sCap, BarMode.Full, 284, 1520, 884, 1600, true, "Scale200_FullCap");

                TaskbarSnapshot sFull = MakeLtrSnapshot(mon, bar, 2.0, new RectI(432, 1520, 492, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sFull), sFull, BarMode.Full, 16, 1520, 416, 1600, true, "Scale200_At200Dip");

                TaskbarSnapshot sBelowFull = MakeLtrSnapshot(mon, bar, 2.0, new RectI(431, 1520, 491, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowFull), sBelowFull, BarMode.Compact, 183, 1520, 415, 1600, true, "Scale200_Below200Dip");

                TaskbarSnapshot sCompact = MakeLtrSnapshot(mon, bar, 2.0, new RectI(264, 1520, 324, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sCompact), sCompact, BarMode.Compact, 16, 1520, 248, 1600, true, "Scale200_At116Dip");

                TaskbarSnapshot sBelowCompact = MakeLtrSnapshot(mon, bar, 2.0, new RectI(263, 1520, 323, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sBelowCompact), sBelowCompact, BarMode.Mini, 167, 1520, 247, 1600, true, "Scale200_Below116Dip");

                TaskbarSnapshot sMini = MakeLtrSnapshot(mon, bar, 2.0, new RectI(112, 1520, 172, 1600), tray, trayBlocker);
                ExpectVisible(Layout.Compute(sMini), sMini, BarMode.Mini, 16, 1520, 96, 1600, true, "Scale200_At40Dip");

                TaskbarSnapshot sHidden = MakeLtrSnapshot(mon, bar, 2.0, new RectI(111, 1520, 171, 1600), tray, trayBlocker);
                ExpectHidden(Layout.Compute(sHidden), "Scale200_Below40Dip");
            });
        }

        private static void RunFallbackBesideTrayTests()
        {
            RectI mon = new RectI(0, 0, 1920, 1080);
            RectI bar = new RectI(0, 1032, 1920, 1080);
            RectI leftStart = new RectI(0, 1032, 48, 1080);
            RectI tray = new RectI(1600, 1032, 1920, 1080);

            T.Case("Rule4_LeftAlignedStart_FallbackFullCapped", () =>
            {
                // Preferred gap = 0. Tray inner gap = 1600 - 1200 = 400, usable = 384 -> Full cap 300.
                // Touches Tray leaving 8 DIP margin: Right = 1592, Left = 1292.
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1200, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 1292, 1032, 1592, 1080, true, "FallbackFullCap");
            });

            T.Case("Rule4_LeftAlignedStart_FallbackThresholds", () =>
            {
                // At 200 DIP usable (gap = 216, app ends at 1384): Full, width = 200, Left = 1392, Right = 1592
                TaskbarSnapshot s200 = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1384, 1080));
                ExpectVisible(Layout.Compute(s200), s200, BarMode.Full, 1392, 1032, 1592, 1080, true, "FallbackAt200");

                // Below 200 DIP (gap = 215, app ends at 1385): Compact, width = 116, Left = 1476, Right = 1592
                TaskbarSnapshot s199 = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1385, 1080));
                ExpectVisible(Layout.Compute(s199), s199, BarMode.Compact, 1476, 1032, 1592, 1080, true, "FallbackBelow200");

                // At 116 DIP (gap = 132, app ends at 1468): Compact, width = 116, Left = 1476, Right = 1592
                TaskbarSnapshot s116 = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1468, 1080));
                ExpectVisible(Layout.Compute(s116), s116, BarMode.Compact, 1476, 1032, 1592, 1080, true, "FallbackAt116");

                // Below 116 DIP (gap = 131, app ends at 1469): Mini, width = 40, Left = 1552, Right = 1592
                TaskbarSnapshot s115 = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1469, 1080));
                ExpectVisible(Layout.Compute(s115), s115, BarMode.Mini, 1552, 1032, 1592, 1080, true, "FallbackBelow116");

                // At 40 DIP (gap = 56, app ends at 1544): Mini, width = 40, Left = 1552, Right = 1592
                TaskbarSnapshot s40 = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1544, 1080));
                ExpectVisible(Layout.Compute(s40), s40, BarMode.Mini, 1552, 1032, 1592, 1080, true, "FallbackAt40");

                // Below 40 DIP (gap = 55, app ends at 1545): Hidden
                TaskbarSnapshot s39 = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(52, 1032, 1545, 1080));
                ExpectHidden(Layout.Compute(s39), "FallbackBelow40");
            });

            T.Case("Rule4_FullBarNoRoom_LeftAligned_Hidden", () =>
            {
                // Start at 0..48, apps packed 48..1560, Tray 1600..1920 -> both gaps unusable.
                TaskbarSnapshot s = MakeLtrSnapshot(mon, bar, 1.0, leftStart, tray, new RectI(48, 1032, 1560, 1080));
                ExpectHidden(Layout.Compute(s), "FullBarLeftAligned");
            });

            T.Case("Rule4_FullBarNoRoom_CenteredStart_Hidden", () =>
            {
                // Widgets crowds left of Start (gap 30 < 56), apps crowd tray (gap 40 < 56) -> Hidden.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(500, 1032, 548, 1080),
                    tray,
                    new RectI(0, 1032, 470, 1080),
                    new RectI(548, 1032, 1560, 1080));
                ExpectHidden(Layout.Compute(s), "FullBarCentered");
            });
        }

        private static void RunWidgetsAndObstacleTests()
        {
            RectI mon = new RectI(0, 0, 1920, 1080);
            RectI bar = new RectI(0, 1032, 1920, 1080);
            RectI start = new RectI(500, 1032, 548, 1080);
            RectI tray = new RectI(1600, 1032, 1920, 1080);

            T.Case("Rule2_WidgetsAtFarLeft_ShrinksFullWidth", () =>
            {
                // Widgets at 12..260; gap = 500 - 260 = 240, usable = 224 -> Full, width = 224, Right = 492, Left = 268.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(12, 1036, 260, 1076));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 268, 1032, 492, 1080, true, "WidgetsShrinksFull");
            });

            T.Case("Rule2_WidgetsAtFarLeft_ForcesCompact", () =>
            {
                // Widgets at 0..340; gap = 500 - 340 = 160, usable = 144 -> Compact, width = 116, Right = 492, Left = 376.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(0, 1032, 340, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Compact, 376, 1032, 492, 1080, true, "WidgetsForcesCompact");
            });

            T.Case("Rule2_WidgetsAtFarLeft_ForcesFallbackBesideTray", () =>
            {
                // Widgets at 0..460 leaves gap = 40 (usable = 24 < 40) -> falls back to tray gap 1200..1600.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(0, 1032, 460, 1080),
                    new RectI(560, 1032, 1200, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 1292, 1032, 1592, 1080, true, "WidgetsFallback");
            });

            T.Case("Rule7_ObstacleOverlappingStart_RightSide_UnobstructedLeft", () =>
            {
                // Obstacle overlaps right half of Start (520..620), does not intrude into left gap (0..500).
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(520, 1032, 620, 1080));
                // gap = 500, usable = 484 -> Full cap 300, Right = 492, Left = 192.
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 192, 1032, 492, 1080, true, "OverlapStartRight");
            });

            T.Case("Rule7_ObstacleOverlappingStart_LeftSide_SafeNoOverlap", () =>
            {
                // Obstacle (440..520) overlaps Start's left edge; must not throw, and if visible must stay in bar and overlap nothing.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(440, 1032, 520, 1080));
                Placement p = Layout.Compute(s);
                T.Ok(p != null, "OverlapStartLeft: non-null");
                if (p != null) AssertInvariants(p, s, "OverlapStartLeft");
            });

            T.Case("Rule7_ObstacleCoveringStartCompletely_SafeNoOverlap", () =>
            {
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(420, 1032, 620, 1080));
                Placement p = Layout.Compute(s);
                T.Ok(p != null, "CoverStart: non-null");
                if (p != null) AssertInvariants(p, s, "CoverStart");
            });

            T.Case("Rule7_ObstaclesOutsideBar_SafeAndIgnored", () =>
            {
                // Obstacles outside bar X range and far above bar outside the gap X range must not crash or shrink gap.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0, start, tray,
                    new RectI(-300, 1032, -50, 1080),
                    new RectI(2000, 1032, 2200, 1080),
                    new RectI(1000, 0, 1200, 80));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 192, 1032, 492, 1080, true, "ObstaclesOutsideBar");
            });

            T.Case("Rule7_ObstacleOverhangingBarLeft_DoesNotLeaveBar", () =>
            {
                // Obstacle (-40..60) overhangs Bar.Left = 0; Start at 280..328 -> gap = 220, usable = 204 -> Full width 204, Left = 68, Right = 272.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(280, 1032, 328, 1080),
                    tray,
                    new RectI(-40, 1032, 60, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 68, 1032, 272, 1080, true, "OverhangBarLeft");
            });
        }

        private static void RunRtlTests()
        {
            RectI mon = new RectI(0, 0, 1920, 1080);
            RectI bar = new RectI(0, 1032, 1920, 1080);
            RectI rtlTray = new RectI(0, 1032, 320, 1080);

            T.Case("Rule2_Rtl_PreferredGap_RightOfStart_Full", () =>
            {
                // Tray (0..320) is left of Start (1200..1248) => RTL => preferred gap is right of Start (1248..1920 = 672).
                // usable = 656 -> Full cap 300. Touches Start on right with 8 DIP margin: Left = 1256, Right = 1556.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(1200, 1032, 1248, 1080),
                    rtlTray);
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 1256, 1032, 1556, 1080, true, "RtlPreferredFull");
            });

            T.Case("Rule2_Rtl_WithWidgetsFarRight_Compact", () =>
            {
                // Start 1500..1548, Widgets 1720..1920 -> gap = 172, usable = 156 -> Compact 116, Left = 1556, Right = 1672.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(1500, 1032, 1548, 1080),
                    rtlTray,
                    new RectI(1720, 1032, 1920, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Compact, 1556, 1032, 1672, 1080, true, "RtlWidgetsCompact");
            });

            T.Case("Rule4_Rtl_RightAlignedStart_FallbackBesideTray_Full", () =>
            {
                // Start at 1872..1920 (preferred gap right of Start = 0).
                // Fallback gap on tray's inner (right) side: 320..1100 = 780, usable = 764 -> Full cap 300.
                // Touches Tray on right with 8 DIP margin: Left = 328, Right = 628.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(1872, 1032, 1920, 1080),
                    rtlTray,
                    new RectI(1100, 1032, 1860, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 328, 1032, 628, 1080, true, "RtlFallbackFull");
            });

            T.Case("Rule4_Rtl_Scale150_FallbackMini", () =>
            {
                // Scale 1.5 (m=12, Mini=60, Compact=174). Bar 0..1920, y 1008..1080.
                // Tray 0..300, apps 400..1840, Start 1848..1920.
                // Preferred gap = 0. Fallback gap = 100, usable = 76 -> Mini 60, Left = 312, Right = 372.
                RectI bar15 = new RectI(0, 1008, 1920, 1080);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar15, 1.5,
                    new RectI(1848, 1008, 1920, 1080),
                    new RectI(0, 1008, 300, 1080),
                    new RectI(400, 1008, 1840, 1080));
                ExpectVisible(Layout.Compute(s), s, BarMode.Mini, 312, 1008, 372, 1080, true, "RtlFallbackMini150");
            });
        }

        private static void RunBarPositionAndMonitorOriginTests()
        {
            T.Case("Rule6_BarAtTop_OpensDown", () =>
            {
                RectI mon = new RectI(0, 0, 1920, 1080);
                RectI topBar = new RectI(0, 0, 1920, 48);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, topBar, 1.0,
                    new RectI(600, 0, 648, 48),
                    new RectI(1600, 0, 1920, 48));
                // Bar centre Y = 24 < monitor centre Y = 540 => OpensUp = false.
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 292, 0, 592, 48, false, "BarAtTop");
            });

            T.Case("Monitor_NegativeOrigin_BottomBar", () =>
            {
                // Secondary monitor at (-1920, -200) to (0, 880); centre Y = 340.
                // Bottom bar (-1920, 832, 0, 880); centre Y = 856 > 340 => OpensUp = true.
                // Start (-1200..-1152), gap = 720, usable = 704 -> Full cap 300, Right = -1208, Left = -1508.
                RectI mon = new RectI(-1920, -200, 0, 880);
                RectI bar = new RectI(-1920, 832, 0, 880);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(-1200, 832, -1152, 880),
                    new RectI(-300, 832, 0, 880));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, -1508, 832, -1208, 880, true, "NegativeOrigin");
            });

            T.Case("Monitor_NonZeroPositiveOrigin_TopBar_Scale125", () =>
            {
                // Monitor (2560, 400, 4480, 1480); centre Y = 940.
                // Top bar (2560, 400, 4480, 448); centre Y = 424 < 940 => OpensUp = false.
                // Scale 1.25 (m=10, Full>=250 cap=375). Start 2900..2948 -> gap = 340, usable = 320 -> Full 320.
                // Right = 2890, Left = 2570.
                RectI mon = new RectI(2560, 400, 4480, 1480);
                RectI bar = new RectI(2560, 400, 4480, 448);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.25,
                    new RectI(2900, 400, 2948, 448),
                    new RectI(4180, 400, 4480, 448));
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 2570, 400, 2890, 448, false, "PositiveOriginTop");
            });

            T.Case("Monitor_NegativeOrigin_AutoHidden_Hidden", () =>
            {
                // Monitor (-1920, -1080, 0, 0); bar (-1920, -2, 0, 46) has only 2 px of 48 inside monitor.
                RectI mon = new RectI(-1920, -1080, 0, 0);
                RectI bar = new RectI(-1920, -2, 0, 46);
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(-1200, -2, -1152, 46),
                    new RectI(-300, -2, 0, 46));
                ExpectHidden(Layout.Compute(s), "NegativeOriginAutoHidden");
            });
        }

        private static void RunEmptyEdgeCaseTests()
        {
            RectI mon = new RectI(0, 0, 1920, 1080);
            RectI bar = new RectI(0, 1032, 1920, 1080);
            RectI empty = new RectI(0, 0, 0, 0);

            T.Case("Rule2_EmptyTray_UsesLeftOfStart", () =>
            {
                // Tray empty => preferred side is left of Start.
                // Start 600..648, gap = 600, usable = 584 -> Full cap 300, Right = 592, Left = 292.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(600, 1032, 648, 1080),
                    empty);
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 292, 1032, 592, 1080, true, "EmptyTrayLeft");
            });

            T.Case("Rule4_EmptyTray_NoLeftGap_Hidden", () =>
            {
                // Start at 0..48 (no left gap) and Tray is empty (no fallback) => Hidden.
                TaskbarSnapshot s = MakeLtrSnapshot(
                    mon, bar, 1.0,
                    new RectI(0, 1032, 48, 1080),
                    empty);
                ExpectHidden(Layout.Compute(s), "EmptyTrayNoGap");
            });

            T.Case("EmptyObstacleList_PlacesLeftOfStart", () =>
            {
                TaskbarSnapshot s = new TaskbarSnapshot
                {
                    Monitor = mon,
                    Bar = bar,
                    Scale = 1.0,
                    Start = new RectI(600, 1032, 648, 1080),
                    Tray = new RectI(1600, 1032, 1920, 1080),
                    Obstacles = new List<RectI>()
                };
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 292, 1032, 592, 1080, true, "EmptyObstaclesLeft");
            });

            T.Case("EmptyObstacleList_FallbackBesideTray", () =>
            {
                TaskbarSnapshot s = new TaskbarSnapshot
                {
                    Monitor = mon,
                    Bar = bar,
                    Scale = 1.0,
                    Start = new RectI(0, 1032, 48, 1080),
                    Tray = new RectI(1600, 1032, 1920, 1080),
                    Obstacles = new List<RectI>()
                };
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 1292, 1032, 1592, 1080, true, "EmptyObstaclesFallback");
            });
        }

        private static void RunRealSampleTest()
        {
            T.Case("RealSample_Scale175_2560x1600", () =>
            {
                RectI mon = new RectI(0, 0, 2560, 1600);
                RectI bar = new RectI(0, 1516, 2560, 1600);
                RectI start = new RectI(518, 1516, 597, 1600);
                RectI search = new RectI(601, 1530, 986, 1586);
                RectI tray = new RectI(2014, 1516, 2560, 1600);

                List<RectI> obstacles = new List<RectI>();
                obstacles.Add(start);
                obstacles.Add(search);
                for (int x = 989; x < 1912; x += 77)
                {
                    int right = Math.Min(x + 77, 1912);
                    obstacles.Add(new RectI(x, 1516, right, 1600));
                }
                obstacles.Add(tray);

                TaskbarSnapshot s = new TaskbarSnapshot
                {
                    Monitor = mon,
                    Bar = bar,
                    Scale = 1.75,
                    Start = start,
                    Tray = tray,
                    Obstacles = obstacles
                };

                // Scale 1.75 => 8 DIP = 14 px, both sides = 28 px.
                // Gap left of Start = 518 px. Usable = 518 - 28 = 490 px = 280 DIP >= 200 DIP => Full.
                // Width = min(490, 300 * 1.75 = 525) = 490 px.
                // Right = 518 - 14 = 504, Left = 504 - 490 = 14, Top = 1516, Bottom = 1600, OpensUp = true.
                ExpectVisible(Layout.Compute(s), s, BarMode.Full, 14, 1516, 504, 1600, true, "RealSample175");
            });
        }

        private static void RunRandomisedPropertyTest()
        {
            T.Case("PropertyTest_5000RandomSnapshots", () =>
            {
                Random rng = new Random(20261226);
                double[] scales = new double[] { 1.0, 1.25, 1.5, 1.75, 2.0, 2.5 };
                int failures = 0;
                string firstError = null;

                for (int i = 0; i < 5000; i++)
                {
                    int monLeft = rng.Next(-2560, 2561);
                    int monTop = rng.Next(-1440, 1441);
                    int monW = rng.Next(800, 3841);
                    int monH = rng.Next(600, 2161);
                    RectI mon = new RectI(monLeft, monTop, monLeft + monW, monTop + monH);
                    double scale = scales[rng.Next(scales.Length)];

                    RectI bar;
                    int barKind = rng.Next(100);
                    int barThickness = (int)Math.Round(48 * scale);
                    if (barKind < 5)
                    {
                        // Vertical bar
                        bool onLeft = rng.Next(2) == 0;
                        bar = onLeft
                            ? new RectI(mon.Left, mon.Top, mon.Left + barThickness, mon.Bottom)
                            : new RectI(mon.Right - barThickness, mon.Top, mon.Right, mon.Bottom);
                    }
                    else if (barKind < 13)
                    {
                        // Auto-hidden / partially off-monitor horizontal bar
                        bool onTop = rng.Next(2) == 0;
                        int visiblePx = rng.Next(-10, barThickness + 1);
                        bar = onTop
                            ? new RectI(mon.Left, mon.Top - barThickness + visiblePx, mon.Right, mon.Top + visiblePx)
                            : new RectI(mon.Left, mon.Bottom - visiblePx, mon.Right, mon.Bottom - visiblePx + barThickness);
                    }
                    else if (barKind < 33)
                    {
                        // Top horizontal bar
                        bar = new RectI(mon.Left, mon.Top, mon.Right, mon.Top + barThickness);
                    }
                    else
                    {
                        // Bottom horizontal bar
                        bar = new RectI(mon.Left, mon.Bottom - barThickness, mon.Right, mon.Bottom);
                    }

                    int barW = bar.Right - bar.Left;
                    int barH = bar.Bottom - bar.Top;

                    // Start button
                    RectI start;
                    if (rng.Next(100) < 5)
                    {
                        start = new RectI(0, 0, 0, 0);
                    }
                    else
                    {
                        int sw = Math.Min(Math.Max(20, (int)Math.Round(48 * scale)), Math.Max(20, barW));
                        int sx;
                        int startPosKind = rng.Next(4);
                        if (startPosKind == 0) sx = bar.Left;
                        else if (startPosKind == 1) sx = bar.Right - sw;
                        else sx = bar.Left + rng.Next(0, Math.Max(1, barW - sw + 1));
                        start = new RectI(sx, bar.Top, sx + sw, bar.Bottom);
                    }

                    // Tray
                    RectI tray;
                    if (rng.Next(100) < 10)
                    {
                        tray = new RectI(0, 0, 0, 0);
                    }
                    else
                    {
                        int tw = Math.Min(rng.Next(60, 420), Math.Max(60, barW / 2));
                        bool rtl = rng.Next(100) < 25;
                        int tx = rtl ? bar.Left : (bar.Right - tw);
                        tray = new RectI(tx, bar.Top, tx + tw, bar.Bottom);
                    }

                    // Obstacles
                    List<RectI> obstacles = new List<RectI>();
                    if (rng.Next(100) >= 5)
                    {
                        if (!IsEmptyRect(start)) obstacles.Add(start);
                        if (!IsEmptyRect(tray)) obstacles.Add(tray);

                        int count = rng.Next(0, 16);
                        for (int k = 0; k < count; k++)
                        {
                            int kind = rng.Next(100);
                            if (kind < 5)
                            {
                                // Empty obstacle
                                int ox = bar.Left + rng.Next(0, Math.Max(1, barW));
                                obstacles.Add(new RectI(ox, bar.Top, ox, bar.Bottom));
                            }
                            else if (kind < 15)
                            {
                                // Outside the bar (left, right, or vertically outside)
                                int side = rng.Next(3);
                                if (side == 0)
                                    obstacles.Add(new RectI(bar.Left - 200, bar.Top, bar.Left - 10, bar.Bottom));
                                else if (side == 1)
                                    obstacles.Add(new RectI(bar.Right + 10, bar.Top, bar.Right + 200, bar.Bottom));
                                else
                                {
                                    int ox = bar.Left + rng.Next(0, Math.Max(1, barW));
                                    obstacles.Add(new RectI(ox, bar.Top - 200, ox + 60, bar.Top - 50));
                                }
                            }
                            else if (kind < 25 && !IsEmptyRect(start))
                            {
                                // Overlapping Start
                                int ox = start.Left + rng.Next(-60, 61);
                                int ow = rng.Next(20, 120);
                                obstacles.Add(new RectI(ox, bar.Top, ox + ow, bar.Bottom));
                            }
                            else
                            {
                                // Normal taskbar obstacle inside bar
                                int ow = rng.Next(16, Math.Max(17, Math.Min(300, barW)));
                                int ox = bar.Left + rng.Next(0, Math.Max(1, barW - ow + 1));
                                int inset = rng.Next(0, Math.Max(1, barH / 4));
                                obstacles.Add(new RectI(ox, bar.Top + inset, ox + ow, bar.Bottom - inset));
                            }
                        }
                    }

                    TaskbarSnapshot s = new TaskbarSnapshot
                    {
                        Monitor = mon,
                        Bar = bar,
                        Scale = scale,
                        Start = start,
                        Tray = tray,
                        Obstacles = obstacles
                    };

                    Placement p;
                    try
                    {
                        p = Layout.Compute(s);
                    }
                    catch (Exception ex)
                    {
                        failures++;
                        if (firstError == null)
                            firstError = "iter " + i + " threw " + ex.GetType().Name + ": " + ex.Message;
                        continue;
                    }

                    if (p == null)
                    {
                        failures++;
                        if (firstError == null) firstError = "iter " + i + " returned null";
                        continue;
                    }

                    if (p.Mode != BarMode.Hidden)
                    {
                        if (IsEmptyRect(p.Rect))
                        {
                            failures++;
                            if (firstError == null) firstError = "iter " + i + " visible mode " + p.Mode + " has empty rect";
                            continue;
                        }
                        if (!IsInside(p.Rect, s.Bar))
                        {
                            failures++;
                            if (firstError == null) firstError = "iter " + i + " rect leaves bar";
                            continue;
                        }
                        for (int k = 0; k < s.Obstacles.Count; k++)
                        {
                            if (Overlaps(p.Rect, s.Obstacles[k]))
                            {
                                failures++;
                                if (firstError == null) firstError = "iter " + i + " rect overlaps obstacle[" + k + "]";
                                break;
                            }
                        }
                    }
                }

                T.Ok(failures == 0, "PropertyTest 5000 snapshots (failures=" + failures + (firstError != null ? ", first: " + firstError : "") + ")");
            });
        }

        private static void ExpectRect(RectI expected, RectI actual, string prefix)
        {
            T.Eq(expected.Left, actual.Left, prefix + ": Left");
            T.Eq(expected.Top, actual.Top, prefix + ": Top");
            T.Eq(expected.Right, actual.Right, prefix + ": Right");
            T.Eq(expected.Bottom, actual.Bottom, prefix + ": Bottom");
        }

        private static void RunPanelTests()
        {
            T.Case("Panel_MonitorAbove_Repro175", () =>
            {
                // Laptop above external (0,-1600,2560,0, 175%): taskbar at bottom (-84..0), gap=21.
                RectI work = new RectI(0, -1600, 2560, -84);
                RectI barLeft = new RectI(14, -84, 504, 0);
                RectI r1 = Layout.Panel(work, barLeft, false, true, 1.75, 630, 868);
                ExpectRect(new RectI(21, -973, 651, -105), r1, "AboveLeftClamped");
                T.Ok(IsInside(r1, work), "AboveLeftClamped: inside work");

                RectI barMid = new RectI(900, -84, 1390, 0);
                RectI r2 = Layout.Panel(work, barMid, false, true, 1.75, 630, 868);
                ExpectRect(new RectI(830, -973, 1460, -105), r2, "AboveCentred");
                T.Ok(IsInside(r2, work), "AboveCentred: inside work");
            });

            T.Case("Panel_MonitorBelow_Left_Right", () =>
            {
                // Below another monitor (positive Y offset)
                RectI workBelow = new RectI(0, 1080, 1920, 2112);
                RectI rBelow = Layout.Panel(workBelow, new RectI(700, 2112, 1000, 2160), false, true, 1.0, 360, 500);
                ExpectRect(new RectI(670, 1600, 1030, 2100), rBelow, "Below");
                T.Ok(IsInside(rBelow, workBelow), "Below: inside work");

                // Left of another monitor (negative X)
                RectI workLeft = new RectI(-1920, 0, 0, 1032);
                RectI rLeft = Layout.Panel(workLeft, new RectI(-1200, 1032, -900, 1080), false, true, 1.0, 360, 480);
                ExpectRect(new RectI(-1230, 540, -870, 1020), rLeft, "Left");
                T.Ok(IsInside(rLeft, workLeft), "Left: inside work");

                // Right of another monitor (positive X offset)
                RectI workRight = new RectI(2560, 0, 4480, 1032);
                RectI rRight = Layout.Panel(workRight, new RectI(3200, 1032, 3500, 1080), false, true, 1.25, 450, 600);
                ExpectRect(new RectI(3125, 417, 3575, 1017), rRight, "Right");
                T.Ok(IsInside(rRight, workRight), "Right: inside work");
            });

            T.Case("Panel_AllScales", () =>
            {
                RectI work = new RectI(0, 0, 2560, 1520);
                RectI bar = new RectI(1000, 1520, 1300, 1600);
                double[] scales = new double[] { 1.0, 1.25, 1.5, 1.75, 2.0 };
                int[] gaps = new int[] { 12, 15, 18, 21, 24 };
                for (int i = 0; i < scales.Length; i++)
                {
                    int g = gaps[i];
                    string tag = "Scale" + scales[i];
                    RectI r = Layout.Panel(work, bar, false, true, scales[i], 360, 400);
                    ExpectRect(new RectI(970, 1520 - g - 400, 1330, 1520 - g), r, tag);
                    RectI rh = Layout.Panel(work, bar, true, true, scales[i], 360, 400);
                    ExpectRect(new RectI(g, 1520 - g - 400, g + 360, 1520 - g), rh, tag + "_Hidden");
                }
            });

            T.Case("Panel_BottomAndTopTaskbar", () =>
            {
                RectI workBottom = new RectI(0, 0, 1920, 1032);
                RectI rb = Layout.Panel(workBottom, new RectI(800, 1032, 1100, 1080), false, true, 1.0, 360, 400);
                ExpectRect(new RectI(770, 620, 1130, 1020), rb, "BottomBar");

                RectI workTop = new RectI(0, 48, 1920, 1080);
                RectI rt = Layout.Panel(workTop, new RectI(800, 0, 1100, 48), false, false, 1.0, 360, 400);
                ExpectRect(new RectI(770, 60, 1130, 460), rt, "TopBar");

                // Top taskbar on a monitor above another (negative Y)
                RectI workTopNeg = new RectI(0, -1516, 2560, 0);
                RectI rtn = Layout.Panel(workTopNeg, new RectI(500, -1600, 900, -1516), false, false, 1.75, 630, 700);
                ExpectRect(new RectI(385, -1495, 1015, -795), rtn, "TopBarNegY");
                T.Ok(IsInside(rtn, workTopNeg), "TopBarNegY: inside work");
            });

            T.Case("Panel_NearLeftAndRightEdges", () =>
            {
                RectI work = new RectI(0, 0, 1920, 1032);
                RectI rl = Layout.Panel(work, new RectI(8, 1032, 48, 1080), false, true, 1.0, 360, 400);
                ExpectRect(new RectI(12, 620, 372, 1020), rl, "NearLeft");

                RectI rr = Layout.Panel(work, new RectI(1860, 1032, 1912, 1080), false, true, 1.0, 360, 400);
                ExpectRect(new RectI(1548, 620, 1908, 1020), rr, "NearRight");

                RectI negWork = new RectI(-1920, 0, 0, 1032);
                RectI nrl = Layout.Panel(negWork, new RectI(-1912, 1032, -1872, 1080), false, true, 1.0, 360, 400);
                ExpectRect(new RectI(-1908, 620, -1548, 1020), nrl, "NegNearLeft");

                RectI nrr = Layout.Panel(negWork, new RectI(-52, 1032, -8, 1080), false, true, 1.0, 360, 400);
                ExpectRect(new RectI(-372, 620, -12, 1020), nrr, "NegNearRight");
            });

            T.Case("Panel_Hidden", () =>
            {
                RectI work = new RectI(0, 0, 1920, 1080);
                RectI up = Layout.Panel(work, new RectI(900, 900, 1200, 950), true, true, 1.0, 360, 400);
                ExpectRect(new RectI(12, 668, 372, 1068), up, "HiddenUp");

                RectI down = Layout.Panel(work, new RectI(900, 900, 1200, 950), true, false, 1.5, 540, 600);
                ExpectRect(new RectI(18, 18, 558, 618), down, "HiddenDown");
            });

            T.Case("Panel_ExactHeightAndTooTall", () =>
            {
                RectI work = new RectI(0, 0, 1920, 1032);
                // Space is 1032 - 24 = 1008
                RectI exactUp = Layout.Panel(work, new RectI(800, 1032, 1100, 1080), false, true, 1.0, 360, 1008);
                ExpectRect(new RectI(770, 12, 1130, 1020), exactUp, "ExactHeightUp");
                T.Ok(IsInside(exactUp, work), "ExactHeightUp: inside work");

                RectI exactDown = Layout.Panel(work, new RectI(800, -48, 1100, 0), false, false, 1.0, 360, 1008);
                ExpectRect(new RectI(770, 12, 1130, 1020), exactDown, "ExactHeightDown");
                T.Ok(IsInside(exactDown, work), "ExactHeightDown: inside work");

                // Too tall: keep top edge inside work minus gap and preserve height
                RectI negWork = new RectI(0, -800, 1280, -48);
                RectI tallUp = Layout.Panel(negWork, new RectI(400, -48, 700, 0), false, true, 1.0, 360, 900);
                ExpectRect(new RectI(370, -788, 730, 112), tallUp, "TooTallUp");

                RectI tallDown = Layout.Panel(negWork, new RectI(400, -848, 700, -800), false, false, 1.0, 360, 900);
                ExpectRect(new RectI(370, -788, 730, 112), tallDown, "TooTallDown");

                // Too wide: keep left edge inside work minus gap and preserve width
                RectI narrowWork = new RectI(-500, 0, -200, 800);
                RectI wide = Layout.Panel(narrowWork, new RectI(-300, 800, -210, 848), false, true, 1.0, 360, 200);
                ExpectRect(new RectI(-488, 588, -128, 788), wide, "TooWide");
            });

            T.Case("Panel_PropertyTest_5000Random", () =>
            {
                Random rng = new Random(20261229);
                double[] scales = new double[] { 1.0, 1.25, 1.5, 1.75, 2.0, 2.5 };
                int failures = 0;
                string firstError = null;

                for (int i = 0; i < 5000; i++)
                {
                    int wl = rng.Next(-3840, 3841);
                    int wt = rng.Next(-2160, 2161);
                    int ww = rng.Next(200, 3841);
                    int wh = rng.Next(200, 2161);
                    RectI work = new RectI(wl, wt, wl + ww, wt + wh);

                    double scale = scales[rng.Next(scales.Length)];
                    int gap = (int)Math.Round(12 * scale);
                    bool hidden = rng.Next(100) < 20;
                    bool opensUp = rng.Next(2) == 0;

                    int barW = rng.Next(0, Math.Max(1, ww));
                    int barH = (int)Math.Round(48 * scale);
                    int barL = wl + rng.Next(-200, ww + 201);
                    int barT;
                    int barKind = rng.Next(4);
                    if (barKind == 0) barT = work.Bottom;
                    else if (barKind == 1) barT = work.Top - barH;
                    else if (barKind == 2) barT = work.Bottom - rng.Next(-40, barH + 40);
                    else barT = work.Top + rng.Next(-40, wh + 40);
                    RectI bar = new RectI(barL, barT, barL + barW, barT + barH);

                    int availW = ww - 2 * gap;
                    int availH = wh - 2 * gap;
                    int width, height;
                    int sizeKind = rng.Next(100);
                    if (sizeKind < 75 && availW > 1 && availH > 1)
                    {
                        width = rng.Next(1, availW + 1);
                        height = rng.Next(1, availH + 1);
                    }
                    else if (sizeKind < 85 && availW > 1 && availH > 1)
                    {
                        width = availW;
                        height = availH;
                    }
                    else
                    {
                        width = rng.Next(1, ww + 400);
                        height = rng.Next(1, wh + 400);
                    }

                    RectI r = Layout.Panel(work, bar, hidden, opensUp, scale, width, height);

                    if (r.Width != width || r.Height != height)
                    {
                        failures++;
                        if (firstError == null) firstError = "iter " + i + " size changed";
                        continue;
                    }

                    bool fitsX = width <= availW;
                    bool fitsY = height <= availH;
                    if (fitsX && fitsY)
                    {
                        if (!IsInside(r, work) || r.Left < work.Left + gap || r.Right > work.Right - gap || r.Top < work.Top + gap || r.Bottom > work.Bottom - gap)
                        {
                            failures++;
                            if (firstError == null) firstError = "iter " + i + " rect " + r + " left work " + work + " (gap=" + gap + ")";
                            continue;
                        }
                    }
                    else
                    {
                        if (!fitsX && r.Left != work.Left + gap)
                        {
                            failures++;
                            if (firstError == null) firstError = "iter " + i + " wide panel left=" + r.Left + " != " + (work.Left + gap);
                            continue;
                        }
                        if (!fitsY && r.Top != work.Top + gap)
                        {
                            failures++;
                            if (firstError == null) firstError = "iter " + i + " tall panel top=" + r.Top + " != " + (work.Top + gap);
                            continue;
                        }
                    }
                }

                T.Ok(failures == 0, "Panel PropertyTest 5000 cases (failures=" + failures + (firstError != null ? ", first: " + firstError : "") + ")");
            });
        }

        /// <summary>Left of the cover, centered on it, never larger than it, with a thick ring close around the logo.</summary>
        private static void Beside(string n, BadgeLayout b)
        {
            T.Ok(b.X >= 0 && b.X + b.Size < b.CoverX, n + ": left of the cover, not touching");
            T.Ok(Math.Abs((b.Y + b.Size * 0.5) - b.Cover * 0.5) < 1e-6, n + ": centered on the cover");
            T.Ok(b.Size <= b.Cover, n + ": never larger than the cover");
            double free = (b.Inner - b.Icon) * 0.5, ring = (b.Size - b.Inner) * 0.5;
            T.Ok(free >= 1.5 && free <= 3, n + ": the ring almost touches the logo, all around");
            T.Ok(ring >= 6 && ring <= b.Icon * 0.5, n + ": a thick ring, thinner than the logo");
            T.Ok(b.TotalWidth >= b.CoverX + b.Cover && b.TotalHeight >= b.Cover, n + ": fits bounds");
        }

        private static void RunBadgeTests()
        {
            T.Case("Badge_Panel", () =>
            {
                BadgeLayout b = Layout.Badge(false, BarMode.Full, 0, 0, 76);
                T.Ok(b.Show, "PanelBadge: shown");
                T.Ok(b.Icon >= 21.0, "PanelBadge: icon >= 21");


                T.Ok(b.Size > b.Inner, "PanelBadge: ring outside inner");
                Beside("PanelBadge", b);
                T.Eq(76.0, b.Cover, "PanelBadge: cover keeps its size");
                T.Ok(!Layout.Badge(false, BarMode.Full, 0, 0, 53).Show, "PanelBadge: hidden beside a cover smaller than it");
            });

            T.Case("Badge_Taskbar", () =>
            {
                // Thresholds: Full mode, width >= 260, height >= 44
                T.Ok(!Layout.Badge(true, BarMode.Full, 259, 44, 28).Show, "BarBadge: width 259 hidden");
                T.Ok(!Layout.Badge(true, BarMode.Full, 260, 43, 27).Show, "BarBadge: height 43 hidden");
                T.Ok(!Layout.Badge(true, BarMode.Compact, 300, 48, 32).Show, "BarBadge: Compact hidden");
                T.Ok(!Layout.Badge(true, BarMode.Mini, 300, 48, 32).Show, "BarBadge: Mini hidden");
                T.Ok(!Layout.Badge(true, BarMode.Hidden, 300, 48, 32).Show, "BarBadge: Hidden mode hidden");

                foreach (double h in new double[] { 44, 46, 48, 52, 60 })
                {
                    double cover = Math.Max(16, Math.Min(40, h - 16));
                    BadgeLayout b = Layout.Badge(true, BarMode.Full, 260, h, cover);
                    T.Ok(b.Show, "BarBadge h=" + h + ": shown at 260");
                    T.Ok(b.Icon >= 21.0, "BarBadge h=" + h + ": icon >= 21");


                    Beside("BarBadge h=" + h, b);
                    T.Ok(b.Cover >= cover && b.Cover <= h + 1e-6, "BarBadge h=" + h + ": within bar height");
                }
            });
        }
    }
}
