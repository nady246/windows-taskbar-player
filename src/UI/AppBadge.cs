using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TaskbarPlayer
{
    /// <summary>Spinning disc ring with a stationary app icon in the middle. Never focusable or hit-testable.</summary>
    public sealed class AppBadge : Grid
    {
        const string SpotifyPath = "M12 0C5.4 0 0 5.4 0 12s5.4 12 12 12 12-5.4 12-12S18.66 0 12 0zm5.521 17.34c-.24.359-.66.48-1.021.24-2.82-1.74-6.36-2.101-10.561-1.141-.418.122-.779-.179-.899-.539-.12-.421.18-.78.54-.9 4.56-1.021 8.52-.6 11.64 1.32.42.18.479.659.301 1.02zm1.44-3.3c-.301.42-.841.6-1.262.3-3.239-1.98-8.159-2.58-11.939-1.38-.479.12-1.02-.12-1.14-.6-.12-.48.12-1.021.6-1.141C9.6 9.9 15 10.561 18.72 12.84c.361.181.54.78.241 1.2zm.12-3.36C15.24 8.4 8.82 8.16 5.16 9.301c-.6.179-1.2-.181-1.38-.721-.18-.601.18-1.2.72-1.381 4.26-1.26 11.28-1.02 15.721 1.621.539.3.719 1.02.419 1.56-.299.421-1.02.599-1.559.3z";
        static readonly Geometry SpotifyGeo = FrozenGeometry(SpotifyPath);
        static readonly Typeface NoteTypeface = new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        static readonly DependencyProperty BgBrushProperty = DependencyProperty.Register("BgBrush", typeof(Brush), typeof(AppBadge), new PropertyMetadata(null, OnThemeChanged));
        static readonly DependencyProperty FgBrushProperty = DependencyProperty.Register("FgBrush", typeof(Brush), typeof(AppBadge), new PropertyMetadata(null, OnThemeChanged));
        static readonly DependencyProperty Fg2BrushProperty = DependencyProperty.Register("Fg2Brush", typeof(Brush), typeof(AppBadge), new PropertyMetadata(null, OnThemeChanged));
        static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register("LineBrush", typeof(Brush), typeof(AppBadge), new PropertyMetadata(null, OnThemeChanged));

        /// <summary>Whether discs turn while music plays; null follows the animation setting in Windows.</summary>
        public static bool? Spin;
        public static bool Spins { get { return Spin ?? SystemParameters.ClientAreaAnimation; } }

        readonly DiscLayer disc;
        readonly IconLayer iconLayer;
        readonly FlipLayer flip;
        readonly RotateTransform spin = new RotateTransform();
        double outer = 34, inner = 20, iconSize = 18;
        ImageSource icon;
        bool spotify, playing, animating, hooked, flipping;
        string track;
        Color? tint, shown, target;                  // of the cover now, on the disc, and where a flip is heading
        readonly DispatcherTimer late = new DispatcherTimer();
        readonly DispatcherTimer landing = new DispatcherTimer(DispatcherPriority.Normal);
        readonly Stopwatch turning = new Stopwatch(), flipped = new Stopwatch();        // what Windows shows on the graphics card can't be asked, only worked out
        GpuDisc gpu; double turned, scale = 1; string iconKey;
        int flippedAt, flipNo, changedAt = Environment.TickCount - 60000, settle;

        public AppBadge()
        {
            Focusable = false; IsHitTestVisible = false; FlowDirection = FlowDirection.LeftToRight;
            Width = outer; Height = outer;
            disc = new DiscLayer { Width = outer, Height = outer, RenderTransform = spin, RenderTransformOrigin = new Point(0.5, 0.5), Focusable = false, IsHitTestVisible = false };
            iconLayer = new IconLayer { Width = outer, Height = outer, Focusable = false, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(iconLayer, BitmapScalingMode.HighQuality);
            flip = new FlipLayer { Width = outer, Height = outer, Focusable = false, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            Children.Add(disc); Children.Add(flip); Children.Add(iconLayer);

            SetResourceReference(BgBrushProperty, "Bg");
            SetResourceReference(FgBrushProperty, "Fg");
            SetResourceReference(Fg2BrushProperty, "Fg2");
            SetResourceReference(LineBrushProperty, "Line");

            IsVisibleChanged += delegate { if (IsVisible) Redraw(); else if (gpu != null) gpu.Visible = false; SyncAnimation(); };
            Loaded += delegate { HookSystem(true); if (!all.Contains(this)) all.Add(this); Attach(); Redraw(); SyncAnimation(); };
            Unloaded += delegate { HookSystem(false); all.Remove(this); late.Stop(); StopSpin(); Release(); };
            LayoutUpdated += delegate { if (gpu != null && IsVisible && Moved()) Redraw(); };
            late.Tick += OnLate; landing.Tick += delegate { landing.Stop(); if (flipping) Landed(); };
            Redraw();
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return null; }

        public void Configure(double size, double innerDiameter, double iconDiameter)
        {
            if (size == outer && innerDiameter == inner && iconDiameter == iconSize) return;
            outer = size; inner = innerDiameter; iconSize = iconDiameter;
            Width = Height = disc.Width = disc.Height = iconLayer.Width = iconLayer.Height = flip.Width = flip.Height = outer;
            Redraw();
        }

        /// <summary>track: what is playing; tint: the colour of its cover. When either changes the disc turns over once and takes the new colour.</summary>
        public void Set(ImageSource icon, bool spotify, bool playing, string track, Color? tint)
        {
            bool first = this.track == null || track == null;
            bool changed = track != this.track, recolor = !Tint.Same(tint, shown);
            bool visualChanged = !ReferenceEquals(this.icon, icon) || this.spotify != spotify;
            this.track = track;
            this.tint = tint;
            this.icon = icon;
            this.spotify = spotify;
            this.playing = playing;
            if (first || !IsVisible || !Spins) { late.Stop(); if (recolor) shown = tint; if (recolor || visualChanged) Redraw(); SyncAnimation(); return; }
            if (visualChanged) Redraw();
            SyncAnimation();
            if (!changed && !recolor) return;
            if (changed)                                                     // several songs one after the other: turn over once, for the last
            {
                int now = Environment.TickCount;
                settle = unchecked(now - changedAt) < 1500 ? 700 : 400; changedAt = now;
            }
            if (flipping) { if (tint != null && PhaseNow < 0.5) { target = tint; PaintFlip(); } }                  // what comes later is picked up when it lands
            else if (recolor && tint != null) Settle();
            else if (changed || !late.IsEnabled) Wait();
        }

        /// <summary>Turns over as soon as the song has stayed for a moment.</summary>
        void Settle()
        {
            int left = settle - unchecked(Environment.TickCount - changedAt);
            if (left <= 0 || left > settle) { StartFlip(); return; }
            late.Stop(); late.Interval = TimeSpan.FromMilliseconds(left); late.Start();
        }

        /// <summary>The cover often arrives after the name.</summary>
        void Wait() { late.Stop(); late.Interval = TimeSpan.FromMilliseconds(tint == null ? 2000 : 900); late.Start(); }

        void OnLate(object sender, EventArgs e)
        {
            late.Stop();
            bool recent = flippedAt != 0 && unchecked(Environment.TickCount - flippedAt) < 1800;      // title and artist may arrive one after the other
            if (!recent || !Tint.Same(tint, shown)) StartFlip();
        }

        void HookSystem(bool on)
        {
            if (on == hooked) return;
            hooked = on;
            if (on) SystemParameters.StaticPropertyChanged += OnSystemChanged;
            else SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        }

        void OnSystemChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "ClientAreaAnimation") SyncAnimation();
            else if (e.PropertyName == "HighContrast") Redraw();
        }

        static void OnThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) { ((AppBadge)d).Redraw(); }

        void SyncAnimation()
        {
            bool want = playing && IsVisible && Spins;
            if (want) StartSpin(); else StopSpin();
            if (IsVisible && Spins) return;
            late.Stop();
            if (flipping) EndFlip();
            if (!Tint.Same(tint, shown)) { shown = tint; Redraw(); }
        }

        void StartFlip()
        {
            late.Stop();
            if (flipping || !IsVisible || !Spins) return;
            flippedAt = Environment.TickCount; flipping = true; target = tint;
            PaintFlip(); int no = ++flipNo;
            if (OnGpu(delegate { gpu.Flip(); })) { flipped.Restart(); landing.Interval = TimeSpan.FromSeconds(GpuDisc.FlipSeconds + 0.03); landing.Start(); return; }
            if (!flipping) return;                               // the card failed just now: the colour is there already
            flip.Angle = delegate { return spin.Angle; };
            Layers();
            // a flip cut short still reports its end, later: "no" tells them apart
            var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(anim, Frames);
            anim.Completed += delegate { if (flipping && no == flipNo) Landed(); };
            flip.BeginAnimation(FlipLayer.PhaseProperty, anim);
        }

        void Landed() { EndFlip(); if (!Tint.Same(tint, shown)) { if (tint == null) Wait(); else Settle(); } }

        void EndFlip()
        {
            flipping = false; shown = target; landing.Stop();
            OnGpu(delegate { gpu.Land(); }); Redraw();
            flip.BeginAnimation(FlipLayer.PhaseProperty, null); Layers();
        }

        // ---- on the graphics card ----

        /// <summary>Off: WPF draws the disc, as it does by itself where there is no graphics card.</summary>
        public static bool UseGpu = true;
        static readonly List<AppBadge> all = new List<AppBadge>();      // in a window now
        public bool OnCard { get { return gpu != null; } }

        /// <summary>Degrees the disc has turned, and how far a turn over has come (0 to 1).</summary>
        public double AngleNow { get { return gpu == null ? spin.Angle : Norm(turned + turning.Elapsed.TotalSeconds * 360 / GpuDisc.TurnSeconds); } }
        public double PhaseNow { get { return gpu == null ? flip.Phase : !flipping ? 0 : (1 - Math.Cos(Math.PI * Math.Min(1, flipped.Elapsed.TotalSeconds / GpuDisc.FlipSeconds))) / 2; } }

        void Attach()
        {
            if (gpu != null || !UseGpu || !IsLoaded) return;
            var window = PresentationSource.FromVisual(this) as HwndSource;
            if (window == null || !Gpu.Start()) return;
            StopWpfSpin(); double from = Norm(spin.Angle);
            try { gpu = new GpuDisc(window.Handle, from); }
            catch (Exception e) { Log.Write("gpu disc", e); Broken(); SyncAnimation(); return; }
            window.AddHook(Hook); listening = window;
            turned = from; turning.Reset(); iconKey = null; Layers();
        }

        /// <summary>Lets go of the window. Call before it is destroyed.</summary>
        public void Release()
        {
            if (gpu == null) return;
            if (flipping) { flipping = false; shown = target; landing.Stop(); }
            spin.Angle = AngleNow; gpu.Dispose(); gpu = null; animating = false; turning.Reset(); Layers();
            if (listening != null) { listening.RemoveHook(Hook); listening = null; }
        }

        HwndSource listening;
        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x31E) Dispatcher.BeginInvoke(new Action(delegate { Restart(true); }));      // WM_DWMCOMPOSITIONCHANGED: the part of Windows that shows the disc has started again
            return IntPtr.Zero;
        }

        /// <summary>From time to time: after a driver update or a card that was unplugged the discs start again on a card that is there; over a remote desktop WPF draws them.</summary>
        public static void Upkeep()
        {
            if (Gpu.Lost() || !Gpu.Fits) { Restart(false); return; }
            foreach (AppBadge b in all.ToArray()) if (b.gpu == null && UseGpu) { b.Attach(); if (b.gpu != null) { b.Redraw(); b.SyncAnimation(); } }
        }

        static AppBadge() { GpuDisc.Failed = Broken; }

        static void Restart(bool anew)
        {
            var was = new List<AppBadge>(); foreach (AppBadge b in all) if (b.gpu != null) was.Add(b);
            foreach (AppBadge b in was) b.Release();
            if (anew && was.Count > 0) Gpu.Reset();
            foreach (AppBadge b in was) { b.Attach(); b.Redraw(); b.SyncAnimation(); }
        }

        /// <summary>The card failed: every disc goes over to WPF, and Upkeep tries again later.</summary>
        static void Broken()
        {
            foreach (AppBadge b in all.ToArray()) if (b.gpu != null) { b.Release(); b.Redraw(); b.SyncAnimation(); }
            Gpu.Failed();
        }

        /// <summary>False when WPF has to draw, also when the card failed just now.</summary>
        bool OnGpu(Action act)
        {
            if (gpu == null) return false;
            try { act(); return true; }
            catch (Exception e) { Log.Write("gpu disc", e); Broken(); return false; }
        }

        /// <summary>Who draws: the card draws everything, or WPF the disc (or the one turning over) and the icon.</summary>
        void Layers()
        {
            disc.Visibility = gpu != null || flipping ? Visibility.Hidden : Visibility.Visible; flip.Visibility = gpu == null && flipping ? Visibility.Visible : Visibility.Collapsed;
            iconLayer.Visibility = gpu != null ? Visibility.Hidden : Visibility.Visible;
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale now) { base.OnDpiChanged(before, now); if (gpu != null) Redraw(); }

        Point placed; double placedSize;
        /// <summary>Tells the card where the disc is, in pixels of the screen. Asks Windows, since in a Hebrew window everything is mirrored.</summary>
        bool Moved()
        {
            var window = PresentationSource.FromVisual(this) as HwndSource; RectI at;
            if (window == null || !Native.GetWindowRect(window.Handle, out at)) return false;
            Point a = PointToScreen(new Point(0, 0)), b = PointToScreen(new Point(outer, outer));
            var p = new Point(Math.Min(a.X, b.X) - at.Left, Math.Min(a.Y, b.Y) - at.Top); double size = Math.Abs(b.X - a.X);
            if (p == placed && size == placedSize || size < 1) return false;
            placed = p; placedSize = size; return true;
        }

        void Card(bool hc)
        {
            Moved(); if (placedSize < 1) return;
            if (scale != placedSize / outer) { scale = placedSize / outer; iconKey = null; }
            gpu.Place(placed.X, placed.Y, placedSize);
            Paint p = PaintOf(shown); gpu.Rest(KeyOf(p, hc), scale, delegate(DrawingContext dc) { dc.DrawDrawing(BuildDisc(outer, inner, hc, p)); });
            if (flipping) PaintFlip();
        }

        string KeyOf(Paint p, bool hc) { return p.Ring + "|" + p.Arc + "|" + hc + "|" + outer + "|" + inner + "|" + scale; }

        public static int Frames = 60;             // a second; the angle follows the clock, so a late frame never slows the disc

        void StartSpin()
        {
            if (animating) return;
            if (OnGpu(delegate { gpu.Spin(true); })) { turning.Start(); animating = true; return; }
            if (animating) return;
            double from = Norm(spin.Angle);
            var anim = new DoubleAnimation(from, from + 360.0, TimeSpan.FromSeconds(6)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(anim, Frames);
            spin.BeginAnimation(RotateTransform.AngleProperty, anim);
            animating = true;
        }

        void StopSpin()
        {
            if (!animating) return;
            if (gpu != null) { turned = AngleNow; turning.Reset(); animating = false; OnGpu(delegate { gpu.Spin(false); }); return; }
            StopWpfSpin();
        }

        void StopWpfSpin()
        {
            double angle = Norm(spin.Angle);
            spin.BeginAnimation(RotateTransform.AngleProperty, null);       // detach clock so paused/hidden uses zero CPU
            spin.Angle = angle;
            animating = false;
        }

        static double Norm(double deg) { deg %= 360.0; return deg < 0 ? deg + 360.0 : deg; }

        Color ColorOf(DependencyProperty p, Color fallback)
        {
            var b = GetValue(p) as SolidColorBrush;
            return b != null ? b.Color : fallback;
        }

        /// <summary>The two colours of a disc.</summary>
        struct Paint { public Color Ring, Arc; }

        Paint PaintOf(Color? tint)
        {
            Color bg = ColorOf(BgBrushProperty, Color.FromRgb(36, 36, 36)), fg = ColorOf(FgBrushProperty, Colors.White);
            if (SystemParameters.HighContrast) { Color t = SystemColors.WindowTextColor; return new Paint { Ring = t, Arc = t }; }
            bool light = (bg.R + bg.G + bg.B) > 384;
            if (tint == null)
                { Color line = Tint.Fit(ColorOf(LineBrushProperty, Color.FromRgb(84, 84, 84)), light); return new Paint { Ring = line, Arc = Tint.Mix(line, fg, Sheen) }; }
            Color c = Tint.Fit(tint.Value, light);
            return new Paint { Ring = c, Arc = Tint.Mix(c, fg, light ? Sheen * 0.7 : Sheen) };
        }

        const double Sheen = 0.55;

        /// <summary>How much of the light band is seen at a height on the disc: 0 its middle, 1 its edge. Two soft bands, so the turning shows.</summary>
        static double Shine(double y) { y = Math.Abs(y); return y < Mid ? 1 - (1 - MidShine) * y / Mid : y < End ? MidShine * (End - y) / (End - Mid) : 0; }
        const double Mid = 0.28, MidShine = 0.5, End = 0.7;

        static Brush RingBrush(double outer, Paint p)
        {
            if (p.Ring == p.Arc) return BrushOf(p.Ring);
            var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, outer) };
            foreach (double y in new[] { -End, -Mid, 0, Mid, End }) g.GradientStops.Add(new GradientStop(Tint.Mix(p.Ring, p.Arc, Shine(y)), (y + 1) / 2));
            g.Freeze(); return g;
        }

        void PaintFlip()
        {
            Paint p = PaintOf(target); bool hc = SystemParameters.HighContrast;
            if (gpu == null) flip.Update(outer, inner, PaintOf(shown), p);
            else if (flipping) OnGpu(delegate { gpu.Next(KeyOf(p, hc), scale, delegate(DrawingContext dc) { dc.DrawDrawing(BuildDisc(outer, inner, hc, p)); }); });
        }

        void Redraw()
        {
            Color bg = ColorOf(BgBrushProperty, Color.FromRgb(36, 36, 36));
            bool hc = SystemParameters.HighContrast;
            bool light = !hc && (bg.R + bg.G + bg.B) > 384;

            Brush iconBrush;
            if (spotify) iconBrush = hc ? SystemColors.WindowTextBrush : (light ? Brushes.Black : Brushes.White);
            else iconBrush = (GetValue(Fg2BrushProperty) as Brush) ?? Brushes.Gray;

            if (gpu != null)
            {
                if (!IsVisible) return;                          // drawn when it is shown
                OnGpu(delegate
                {
                    Card(hc); if (placedSize < 1) return;
                    string key = spotify + "|" + (icon == null ? 0 : icon.GetHashCode()) + "|" + iconBrush + "|" + iconSize + "|" + outer;
                    if (key != iconKey) { iconLayer.Update(outer, iconSize, spotify, icon, iconBrush); gpu.Icon(scale, iconLayer.Draw); iconKey = key; }
                    gpu.Visible = true;
                }); return;                                      // if it failed, WPF has drawn meanwhile
            }
            disc.Drawing = BuildDisc(outer, inner, hc, PaintOf(shown));
            disc.InvalidateVisual();
            PaintFlip();
            iconLayer.Update(outer, iconSize, spotify, icon, iconBrush);
        }

        static DrawingGroup BuildDisc(double outer, double inner, bool hc, Paint paint)
        {
            var dg = new DrawingGroup();
            double c = outer * 0.5, rOut = outer * 0.5, rIn = Math.Max(0, inner * 0.5);
            double ringW = Math.Max(1.0, rOut - rIn), rMid = (rIn + rOut) * 0.5;
            var center = new Point(c, c);

            using (DrawingContext dc = dg.Open())
            {
                if (hc)
                {
                    Brush wt = SystemColors.WindowTextBrush;
                    if (ringW >= 2.5)
                    {
                        dc.DrawEllipse(null, PenOf(wt, 0.75, false), center, rIn + 0.4, rIn + 0.4);
                        dc.DrawEllipse(null, PenOf(wt, 0.75, false), center, rOut - 0.4, rOut - 0.4);
                    }
                    else
                    {
                        dc.DrawEllipse(null, PenOf(wt, 0.65, false), center, rMid, rMid);
                    }
                    Pen arcPen = PenOf(wt, Math.Max(1.2, Math.Min(2.4, ringW * 0.7)), true);
                    dc.DrawGeometry(null, arcPen, Arc(c, c, rMid, 20, 62));
                    dc.DrawGeometry(null, arcPen, Arc(c, c, rMid, 200, 56));
                }
                else
                {
                    dc.DrawEllipse(null, PenOf(RingBrush(outer, paint), ringW, false), center, rMid, rMid);
                }
            }
            dg.Freeze();
            return dg;
        }

        static SolidColorBrush BrushOf(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        static Pen PenOf(Brush b, double thickness, bool roundCaps)
        {
            var p = new Pen(b, thickness);
            if (roundCaps) { p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round; }
            p.Freeze();
            return p;
        }

        static StreamGeometry Arc(double cx, double cy, double r, double startDeg, double sweepDeg)
        {
            double a0 = startDeg * Math.PI / 180.0, a1 = (startDeg + sweepDeg) * Math.PI / 180.0;
            var p0 = new Point(cx + r * Math.Cos(a0), cy + r * Math.Sin(a0));
            var p1 = new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1));
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        static Geometry FrozenGeometry(string data)
        {
            Geometry g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }

        sealed class DiscLayer : FrameworkElement
        {
            public DrawingGroup Drawing;
            protected override void OnRender(DrawingContext dc)
            {
                if (Drawing != null) dc.DrawDrawing(Drawing);
            }
        }

        /// <summary>The disc turning over once, in perspective: its left edge comes forward and swings to the right, and the new colour follows it.</summary>
        sealed class FlipLayer : FrameworkElement
        {
            public static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double), typeof(FlipLayer), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
            public Func<double> Angle;
            double outer, inner;
            Paint from, to;
            public double Phase { get { return (double)GetValue(PhaseProperty); } }

            public void Update(double outer, double inner, Paint from, Paint to)
            {
                this.outer = outer; this.inner = inner; this.from = from; this.to = to;
                InvalidateVisual();
            }

            /// <summary>The old colour melting into the new one from left to right.</summary>
            Color Melt(Color a, Color b, double x)
            {
                const double soft = 0.35; double p = -soft + Phase * (1 + 2 * soft);
                return Tint.Mix(a, b, Math.Max(0, Math.Min(1, (p + soft - x / outer) / (2 * soft))));
            }

            /// <summary>Where a point of the disc is seen. Never outside the circle the resting disc fills.</summary>
            static Point Seen(double center, double r, double rOut, double deg, double turn)
            {
                const double eye = 2.5;                              // distance of the eye, in disc radii
                double a = deg * Math.PI / 180.0, side = r * Math.Cos(a), depth = -side * Math.Sin(turn) / (eye * rOut);
                double k = (1 - 0.085 * Math.Sin(turn)) / (1 - depth);
                return new Point(center + side * Math.Cos(turn) * k, center + r * Math.Sin(a) * k);
            }

            protected override void OnRender(DrawingContext dc)
            {
                double turn = Phase * Math.PI, rOut = outer * 0.5, rIn = inner * 0.5, spun = Angle != null ? Angle() : 0;
                bool behind = turn > Math.PI / 2;                    // the back carries the light mirrored, so the disc lands exactly as it rests
                const int parts = 60; const double step = 360.0 / parts;
                for (int i = 0; i < parts; i++)
                {
                    double a = i * step, b = a + step * 1.3, mid = a + step / 2;       // a little over the next part, or the gaps show
                    double shine = Shine(Math.Sin((behind ? 180 - mid - spun : mid - spun) * Math.PI / 180) * (rIn + rOut) / 2 / rOut);      // as RingBrush has it in the middle of the ring
                    double x = Seen(rOut, (rIn + rOut) / 2, rOut, mid, turn).X;
                    Color c = Melt(Tint.Mix(from.Ring, from.Arc, shine), Tint.Mix(to.Ring, to.Arc, shine), x);
                    var g = new StreamGeometry();
                    using (var t = g.Open())
                    {
                        t.BeginFigure(Seen(rOut, rOut, rOut, a, turn), true, true);
                        t.LineTo(Seen(rOut, rOut, rOut, b, turn), true, true); t.LineTo(Seen(rOut, rIn, rOut, b, turn), true, true); t.LineTo(Seen(rOut, rIn, rOut, a, turn), true, true);
                    }
                    g.Freeze(); dc.DrawGeometry(BrushOf(c), null, g);
                }
            }
        }

        sealed class IconLayer : FrameworkElement
        {
            double outer, iconSize;
            bool spotify;
            ImageSource icon;
            Brush brush;
            ImageSource measured; double reach = 1;

            /// <summary>How far the picture reaches from its middle, in halves of its width: 1 for a round logo, 1.41 for a full square.</summary>
            static double Reach(BitmapSource b)
            {
                try
                {
                    var f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; if (w < 2 || h < 2 || w > 1024 || h > 1024) return Math.Sqrt(2);
                    var px = new byte[w * h * 4]; f.CopyPixels(px, w * 4, 0); double far = 0, half = Math.Max(w, h) * 0.5;
                    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] > 96) { double dx = x + 0.5 - w * 0.5, dy = y + 0.5 - h * 0.5; far = Math.Max(far, dx * dx + dy * dy); }
                    return far == 0 ? 1 : Math.Max(0.8, Math.Sqrt(far) / half);
                }
                catch (Exception) { return Math.Sqrt(2); }
            }

            public void Update(double outer, double iconSize, bool spotify, ImageSource icon, Brush brush)
            {
                this.outer = outer; this.iconSize = iconSize; this.spotify = spotify; this.icon = icon; this.brush = brush;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc) { Draw(dc); }

            public void Draw(DrawingContext dc)
            {
                double c = outer * 0.5;
                if (spotify)
                {
                    double s = iconSize / 24.0;
                    var m = new Matrix(s, 0, 0, s, c - iconSize * 0.5, c - iconSize * 0.5);
                    var mt = new MatrixTransform(m); mt.Freeze();
                    dc.PushTransform(mt);
                    dc.DrawGeometry(brush, null, SpotifyGeo);
                    dc.Pop();
                    return;
                }
                if (icon != null)
                {
                    if (!ReferenceEquals(measured, icon)) { measured = icon; var bits = icon as BitmapSource; reach = bits == null ? Math.Sqrt(2) : Reach(bits); }
                    double full = iconSize / reach, w = full, h = full;      // every logo fills the same circle, whatever its shape
                    if (icon.Width > 0 && icon.Height > 0 && Math.Abs(icon.Width - icon.Height) > 0.5)
                    {
                        double k = Math.Min(full / icon.Width, full / icon.Height);
                        w = icon.Width * k; h = icon.Height * k;
                    }
                    dc.DrawImage(icon, new Rect(c - w * 0.5, c - h * 0.5, w, h));
                    return;
                }
                double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var ft = new FormattedText(Ui.Note, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NoteTypeface, Math.Max(7.0, iconSize * 0.72), brush, ppd);
                dc.DrawText(ft, new Point(c - ft.Width * 0.5, c - ft.Height * 0.5));
            }
        }
    }
}
