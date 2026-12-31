using System; using System.Collections.Generic; using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media; using System.Windows.Threading;
using System.Windows.Media.Imaging;
using global::Windows.Graphics.DirectX;
using global::Windows.UI.Composition;
using global::Windows.UI.Composition.Desktop;
using ContainerVisual = global::Windows.UI.Composition.ContainerVisual;

namespace TaskbarPlayer
{
    /// <summary>What all discs share: Windows' own compositor and a small graphics device that only fills pictures. Everything runs on the UI thread.</summary>
    public static class Gpu
    {
        [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int Size, ThreadType, Apartment; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Front, Right, Bottom, Back; }
        [StructLayout(LayoutKind.Sequential)] public struct Spot { public int X, Y; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct AdapterDesc { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; public int Vendor, Device, SubSys, Revision; public IntPtr Video, System, Shared; public long Luid; public int Flags; }

        [DllImport("CoreMessaging.dll", PreserveSig = false)] static extern void CreateDispatcherQueueController(QueueOptions o, out IntPtr controller);
        [DllImport("dxgi.dll", PreserveSig = false)] static extern void CreateDXGIFactory1([MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IntPtr factory);
        [DllImport("d3d11.dll", PreserveSig = false)] static extern void D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, uint flags, int[] levels, uint count, uint sdk, out IntPtr device, IntPtr level, out IntPtr context);

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorDesktopInterop { void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target); }

        [ComImport, Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorInterop
        {
            void CreateCompositionSurfaceForHandle(IntPtr swapChain, out IntPtr surface);
            void CreateCompositionSurfaceForSwapChain(IntPtr swapChain, out IntPtr surface);
            void CreateGraphicsDevice(IntPtr device, out IntPtr graphics);
        }

        [ComImport, Guid("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDrawingSurfaceInterop
        {
            void BeginDraw(IntPtr rect, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IntPtr texture, out Spot offset);
            void EndDraw();
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumByPreference(IntPtr self, uint index, int preference, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1(IntPtr self, out AdapterDesc desc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int RemovedReason(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UpdateSubresource(IntPtr self, IntPtr texture, uint sub, ref Box box, byte[] data, uint row, uint depth);

        static readonly Guid Factory6 = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17"), Adapter1 = new Guid("29038f61-3839-4626-91fd-086879011a05"), Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        static object queue;                    // lives as long as the thread
        static Compositor compositor; static CompositionGraphicsDevice graphics;
        static IntPtr device, context; static UpdateSubresource fill; static RemovedReason removed;
        static int failures; static DateTime again, started;

        /// <summary>The adapter the pictures are filled on, for the tests.</summary>
        public static string AdapterName { get; private set; }
        public static Compositor Compositor { get { return compositor; } }

        static T Method<T>(IntPtr o, int slot) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T));
        }

        static T Take<T>(IntPtr p) where T : class { try { return (T)Marshal.GetObjectForIUnknown(p); } finally { Marshal.Release(p); } }

        /// <summary>For the tests: only this adapter (as Windows lists them, least power first), also one made of software, only up to these feature levels, a card that is gone, a remote desktop. BadAdapters: that many fail first.</summary>
        public static int? OnlyAdapter; public static int BadAdapters; public static bool AllowSoftware, PretendLost; public static bool? PretendRemote; public static int[] Levels;

        /// <summary>False over a remote desktop or where WPF has no graphics card either. Can change while the program runs.</summary>
        public static bool Fits { get { return !(PretendRemote ?? SystemParameters.IsRemoteSession) && RenderCapability.Tier >> 16 > 0; } }

        /// <summary>False where there is no graphics card that can do it: the disc is then drawn by WPF as before. After a failure it is tried again later, less and less often.</summary>
        public static bool Start()
        {
            if (!Fits) return false;
            if (graphics != null) return true;
            if (failures > 0 && DateTime.UtcNow < again) return false;
            try
            {
                if (queue == null && global::Windows.System.DispatcherQueue.GetForCurrentThread() == null)
                {
                    IntPtr q; CreateDispatcherQueueController(new QueueOptions { Size = 12, ThreadType = 2, Apartment = 0 }, out q); queue = Take<object>(q);
                }
                if (compositor == null) compositor = new Compositor();
                Open(); started = DateTime.UtcNow; return true;
            }
            catch (Exception e) { Log.Write("gpu start", e); Failed(); return false; }
        }

        /// <summary>Something went wrong on the card: let go of it and leave it alone for a while.</summary>
        public static void Failed()
        {
            if (graphics != null && (DateTime.UtcNow - started).TotalMinutes > 10) failures = 0;      // it had worked well
            failures++; again = DateTime.UtcNow.AddSeconds(Pause(failures)); Reset();
        }

        /// <summary>Seconds until the next try: 10, 20, 40 and so on, up to 10 minutes.</summary>
        public static int Pause(int failures) { return Math.Min(600, 5 << Math.Min(failures, 8)); }

        /// <summary>Takes the first adapter that really fills a picture. The one that uses the least power comes first, so a laptop's big card is not woken for this.</summary>
        static void Open()
        {
            IntPtr factory; CreateDXGIFactory1(Factory6, out factory); Exception why = null;
            try
            {
                for (int i = OnlyAdapter ?? 0; i < 16; i++)
                {
                    IntPtr adapter; if (Method<EnumByPreference>(factory, 29)(factory, (uint)i, 1, Adapter1, out adapter) < 0) break;
                    try
                    {
                        AdapterDesc d; Marshal.ThrowExceptionForHR(Method<GetDesc1>(adapter, 10)(adapter, out d));
                        if ((d.Flags & 2) != 0 && !AllowSoftware) continue;
                        if (i < BadAdapters) throw new InvalidOperationException("a test");
                        IntPtr g; D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20, Levels, Levels == null ? 0 : (uint)Levels.Length, 7, out device, IntPtr.Zero, out context);
                        fill = Method<UpdateSubresource>(context, 48); removed = Method<RemovedReason>(device, 39);
                        ((ICompositorInterop)(object)compositor).CreateGraphicsDevice(device, out g); graphics = Take<CompositionGraphicsDevice>(g);
                        using (var trial = Surface(16)) Paint(trial, 16, delegate(DrawingContext dc) { dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 16, 16)); });
                        Marshal.ThrowExceptionForHR(removed(device)); AdapterName = d.Name; return;
                    }
                    catch (Exception e) { why = e; Log.Write("gpu adapter " + i, e); Stop(); }
                    finally { Marshal.Release(adapter); }
                    if (OnlyAdapter != null) break;
                }
            }
            finally { Marshal.Release(factory); }
            throw new NotSupportedException("no graphics card for the disc", why);
        }

        /// <summary>Everything new at the next start, also the connection to Windows' own compositor.</summary>
        public static void Reset()
        {
            Stop(); if (compositor != null) { try { compositor.Dispose(); } catch (Exception) { } compositor = null; }
        }

        static void Stop()
        {
            if (graphics != null) { try { graphics.Dispose(); } catch (Exception) { } graphics = null; }
            fill = null; removed = null;
            if (context != IntPtr.Zero) { Marshal.Release(context); context = IntPtr.Zero; }
            if (device != IntPtr.Zero) { Marshal.Release(device); device = IntPtr.Zero; }
        }

        /// <summary>After a driver update or a reset of the card the pictures are gone. True when that happened; the discs then start again.</summary>
        public static bool Lost()
        {
            if (device == IntPtr.Zero || !PretendLost && removed(device) >= 0) return false;
            PretendLost = false; Reset(); return true;
        }

        public static DesktopWindowTarget Target(IntPtr window)
        {
            IntPtr t; ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(window, true, out t); return Take<DesktopWindowTarget>(t);
        }

        public static CompositionDrawingSurface Surface(int size)
        {
            return graphics.CreateDrawingSurface(new global::Windows.Foundation.Size(size, size), DirectXPixelFormat.B8G8R8A8UIntNormalized, DirectXAlphaMode.Premultiplied);
        }

        /// <summary>Draws with WPF and copies the picture into the surface, once. After that it stays on the card.</summary>
        public static void Paint(CompositionDrawingSurface to, int size, Action<DrawingContext> draw)
        {
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (DrawingContext dc = v.RenderOpen()) draw(dc);
            var bits = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); bits.Render(v);
            var px = new byte[size * size * 4]; bits.CopyPixels(px, size * 4, 0);
            var surface = (IDrawingSurfaceInterop)(object)to; IntPtr texture; Spot at;
            surface.BeginDraw(IntPtr.Zero, Texture2D, out texture, out at);
            try { var box = new Box { Left = at.X, Top = at.Y, Right = at.X + size, Bottom = at.Y + size, Back = 1 }; fill(context, texture, 0, ref box, px, (uint)size * 4, 0); }
            finally { Marshal.Release(texture); surface.EndDraw(); }
        }
    }

    /// <summary>
    /// One disc, shown and turned by Windows itself on the graphics card, at the pace of the screen. This program only says when to start and stop,
    /// so a busy moment here never makes a turn over stutter; the slow spin is moved from here in small steps. It lies over what WPF draws in the window, so the icon in its middle is here too.
    /// </summary>
    public sealed class GpuDisc : IDisposable
    {
        public const double FlipSeconds = 0.7, TurnSeconds = 6;
        public static int Steps = 60;                         // of the spin, in a second
        const float Eye = 2.5f, Soft = 0.35f;                // as FlipLayer has them

        sealed class Ring { public CompositionDrawingSurface Surface; public CompositionSurfaceBrush Brush; public object Key; }

        readonly DesktopWindowTarget target; readonly ContainerVisual root, plate; readonly SpriteVisual now, next, icon;
        readonly CompositionPropertySet state; readonly CompositionMaskBrush melt; readonly CompositionSurfaceBrush iconBrush;
        Ring front = new Ring(), back = new Ring(); CompositionDrawingSurface iconSurface;
        float size; int ringBits, iconBits; bool spinning;

        /// <summary>start: the angle the disc has now, so it goes on from there.</summary>
        public GpuDisc(IntPtr window, double start = 0)
        {
            Compositor c = Gpu.Compositor; target = Gpu.Target(window);
            try
            {
                root = c.CreateContainerVisual(); plate = c.CreateContainerVisual(); now = c.CreateSpriteVisual(); next = c.CreateSpriteVisual(); icon = c.CreateSpriteVisual();
                root.IsVisible = false; next.IsVisible = false;
                root.Children.InsertAtTop(plate); root.Children.InsertAtTop(icon); plate.Children.InsertAtTop(now); plate.Children.InsertAtTop(next);
                front.Brush = c.CreateSurfaceBrush(); back.Brush = c.CreateSurfaceBrush(); front.Brush.Stretch = back.Brush.Stretch = CompositionStretch.Fill;
                iconBrush = c.CreateSurfaceBrush(); iconBrush.Stretch = CompositionStretch.None; icon.Brush = iconBrush;
                state = c.CreatePropertySet(); angle = start; state.InsertScalar("Angle", (float)start); state.InsertScalar("Phase", 0); state.InsertScalar("Reach", 1);

                // the same view of a turning disc as FlipLayer.Seen: the left edge comes forward; past the middle the back is seen, with the light as it will rest
                const string turn = "s.Phase * 3.14159265", small = "(1 - 0.085 * Sin(" + turn + "))", wide = "Abs(Cos(" + turn + ")) * " + small;
                Bind(plate, "TransformMatrix", "Matrix4x4(" + wide + ", 0, 0, (s.Phase < 0.5 ? 1 : -1) * Sin(" + turn + ") / s.Reach, 0, " + small + ", 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)", false);
                Bind(now, "RotationAngleInDegrees", "s.Angle", true); Bind(next, "RotationAngleInDegrees", "s.Angle", false);

                // the new colour comes in from left to right as seen on the screen, so its edge is turned back by the disc's own angle
                var edge = c.CreateLinearGradientBrush();
                edge.ColorStops.Add(c.CreateColorGradientStop(0, global::Windows.UI.Color.FromArgb(255, 255, 255, 255))); edge.ColorStops.Add(c.CreateColorGradientStop(1, global::Windows.UI.Color.FromArgb(0, 255, 255, 255)));
                const string p = "(-0.35 + 1.7 * s.Phase", from = "(" + p + " - 0.35) - 0.5) / Max(" + wide + ", 0.02)", to = "(" + p + " + 0.35) - 0.5) / Max(" + wide + ", 0.02)", a = "ToRadians(s.Angle)";
                Bind(edge, "StartPoint", "Vector2(0.5 + " + from + " * Cos(" + a + "), 0.5 - " + from + " * Sin(" + a + "))", false);
                Bind(edge, "EndPoint", "Vector2(0.5 + " + to + " * Cos(" + a + "), 0.5 - " + to + " * Sin(" + a + "))", false);
                melt = c.CreateMaskBrush(); melt.Mask = edge; melt.Source = back.Brush; next.Brush = melt; now.Brush = front.Brush;
                target.Root = root;
            }
            catch (Exception) { Dispose(); throw; }
        }

        /// <summary>Everything that only a turn over needs is worked out by Windows only while there is one: at rest it would cost on every picture of the screen.</summary>
        readonly List<Action<bool>> bound = new List<Action<bool>>();
        void Bind(CompositionObject o, string property, string expression, bool always)
        {
            var e = Gpu.Compositor.CreateExpressionAnimation(expression); e.SetReferenceParameter("s", state);
            if (always) o.StartAnimation(property, e); else bound.Add(delegate(bool on) { if (on) o.StartAnimation(property, e); else o.StopAnimation(property); });
        }

        /// <summary>Where the disc is in the window and how big, in pixels of the screen.</summary>
        public void Place(double x, double y, double outer)
        {
            float o = (float)outer; root.Offset = new Vector3((float)Math.Round(x), (float)Math.Round(y), 0);
            if (o == size) return;
            size = o; state.InsertScalar("Reach", Eye * o / 2); plate.Offset = new Vector3(o / 2, o / 2, 0);
            foreach (SpriteVisual v in new[] { now, next }) { v.Size = new Vector2(o + 2, o + 2); v.Offset = new Vector3(-o / 2 - 1, -o / 2 - 1, 0); v.CenterPoint = new Vector3(o / 2 + 1, o / 2 + 1, 0); }
            ringBits = (int)Math.Ceiling((o + 2) * 2); iconBits = (int)Math.Ceiling(o); icon.Size = new Vector2(iconBits, iconBits);      // twice as fine as the screen, so it stays clean while it turns
            foreach (Ring r in new[] { front, back }) { r.Surface = null; r.Key = null; }
            iconSurface = null;
        }

        /// <summary>key: everything the picture depends on. draw: draws it in WPF units, scale pixels each.</summary>
        void Fill(Ring r, object key, double scale, Action<DrawingContext> draw)
        {
            if (key.Equals(r.Key)) return;
            if (r.Surface == null) { r.Surface = Gpu.Surface(ringBits); r.Brush.Surface = r.Surface; }
            double k = ringBits / (size + 2.0);
            Gpu.Paint(r.Surface, ringBits, delegate(DrawingContext dc) { dc.PushTransform(new MatrixTransform(k * scale, 0, 0, k * scale, k, k)); draw(dc); dc.Pop(); });
            r.Key = key;
        }

        /// <summary>The disc as it rests. When it has just turned over to this very picture, the two only change places.</summary>
        public void Rest(object key, double scale, Action<DrawingContext> draw)
        {
            if (key.Equals(back.Key) && !key.Equals(front.Key)) { Ring r = front; front = back; back = r; now.Brush = front.Brush; melt.Source = back.Brush; }
            Fill(front, key, scale, draw);
        }

        public void Icon(double scale, Action<DrawingContext> draw)
        {
            if (iconSurface == null) { iconSurface = Gpu.Surface(iconBits); iconBrush.Surface = iconSurface; }
            Gpu.Paint(iconSurface, iconBits, delegate(DrawingContext dc) { dc.PushTransform(new ScaleTransform(scale, scale)); draw(dc); dc.Pop(); });
        }

        public bool Visible { get { return root.IsVisible; } set { if (root.IsVisible != value) root.IsVisible = value; } }

        // An animation of Windows' own makes it work on every picture of the screen, 180 times a second on a fast one, also where nothing has moved.
        // So the plain spin, which is slow, is moved from here in small steps, and only a turn over is left to Windows. At a higher priority than Background they held up every other timer here, by up to a second.
        static readonly List<GpuDisc> spins = new List<GpuDisc>(); static DispatcherTimer steps; public static Action Failed;
        readonly Stopwatch clock = new Stopwatch(); double angle; bool turningOver;
        float Angle { get { return (float)((angle + clock.Elapsed.TotalSeconds * 360 / TurnSeconds) % 360); } }

        public void Spin(bool on)
        {
            if (on == spinning) return;
            spinning = on;
            if (on)
            {
                clock.Restart(); spins.Add(this);
                if (steps == null) { steps = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1000 / Steps - 1) }; steps.Tick += delegate { Step(); }; }
                steps.Start(); if (turningOver) Glide(); return;
            }
            angle = Angle; clock.Reset(); Still(); if (turningOver) state.StopAnimation("Angle");
            state.InsertScalar("Angle", (float)angle);
        }

        void Still() { spins.Remove(this); if (spins.Count == 0 && steps != null) steps.Stop(); }

        static void Step()
        {
            try { foreach (GpuDisc d in spins) if (!d.turningOver) d.state.InsertScalar("Angle", d.Angle); }
            catch (Exception e) { steps.Stop(); Log.Write("gpu spin", e); if (Failed != null) Failed(); }
        }

        /// <summary>While it turns over, the spin goes at the pace of the screen too.</summary>
        void Glide()
        {
            var a = Gpu.Compositor.CreateScalarKeyFrameAnimation(); float now = Angle;
            a.InsertKeyFrame(0, now); a.InsertKeyFrame(1, now + 360, Gpu.Compositor.CreateLinearEasingFunction()); a.Duration = TimeSpan.FromSeconds(TurnSeconds); state.StartAnimation("Angle", a);
        }

        public void Next(object key, double scale, Action<DrawingContext> draw) { Fill(back, key, scale, draw); }

        public void Flip()
        {
            Compositor c = Gpu.Compositor; state.InsertScalar("Phase", 0); foreach (var b in bound) b(true); next.IsVisible = true; turningOver = true; if (spinning) Glide();
            var a = c.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(0, 0);
            a.InsertKeyFrame(1, 1, c.CreateCubicBezierEasingFunction(new Vector2(0.3642f, 0), new Vector2(0.6358f, 1)));      // a sine, slow at both ends
            a.Duration = TimeSpan.FromSeconds(FlipSeconds); state.StartAnimation("Phase", a);
        }

        /// <summary>Before Rest, in the same breath: what is on the screen doesn't change.</summary>
        public void Land() { next.IsVisible = false; state.StopAnimation("Phase"); state.InsertScalar("Phase", 0); if (turningOver && spinning) { state.StopAnimation("Angle"); state.InsertScalar("Angle", Angle); } turningOver = false; foreach (var b in bound) b(false); plate.TransformMatrix = Matrix4x4.Identity; }

        public void Dispose()
        {
            Still();
            try { if (target != null) { target.Root = null; target.Dispose(); } if (root != null) root.Dispose(); } catch (Exception) { }       // the card may be gone
        }
    }
}
