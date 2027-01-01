// The disc on the graphics card, in windows that are never shown. Built against TaskbarPlayer.exe. What it looks like is checked in tests\live.
using System; using System.Diagnostics; using System.Linq; using System.Windows; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Threading;
namespace TaskbarPlayer.Tests
{
    static class GpuTests
    {
        static HwndSource Window(bool layered)
        {
            return new HwndSource(new HwndSourceParameters("gpu test") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, PositionX = 0, PositionY = 0, Width = 200, Height = 60, UsesPerPixelOpacity = layered });
        }
        static void Pump(int ms)
        {
            var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
        }

        static object Field(object o, string n) { return o.GetType().GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(o); }
        /// <summary>The angle Windows was really given for the disc.</summary>
        static double Shown(AppBadge b) { object g = Field(b, "gpu"); if (g == null) return double.NaN; float v; ((global::Windows.UI.Composition.CompositionPropertySet)Field(g, "state")).TryGetScalar("Angle", out v); return v; }
        static bool Near(double a, double b) { double d = Math.Abs(a - b) % 360; return Math.Min(d, 360 - d) < 6; }
        /// <summary>A step may come a little late just after a window opened, so it gets half a second. A disc that is frozen or off by an angle never agrees.</summary>
        static bool Agrees(AppBadge b) { for (int i = 0; i < 10; i++) { if (Near(Shown(b), b.AngleNow)) return true; Pump(50); } return false; }
        static bool Ticking() { var t = (DispatcherTimer)typeof(GpuDisc).GetField("steps", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null); return t != null && t.IsEnabled; }
        /// <summary>Real cards in this computer, told by Windows and not by the program. A card that was taken out may still be counted.</summary>
        static int Cards() { int n = 0; using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")) foreach (string s in k.GetSubKeyNames()) try { using (var c = k.OpenSubKey(s)) if (((c.GetValue("MatchingDeviceId") as string) ?? "").StartsWith("pci", StringComparison.OrdinalIgnoreCase)) n++; } catch (System.Security.SecurityException) { } return n; }

        static void Again() { typeof(Gpu).GetField("again", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, DateTime.MinValue); }

        /// <summary>What can happen while the program runs. The badge has to go on turning, whoever draws it.</summary>
        static void Changes()
        {
            T.Case("changes", delegate
            {
                AppBadge.UseGpu = true; AppBadge.Spin = true; var b = new AppBadge(); var b2 = new AppBadge();
                using (HwndSource w = Window(true)) using (HwndSource w2 = Window(false))
                {
                    w.RootVisual = b; w2.RootVisual = b2; b.Set(null, true, true, "one", Colors.Red); b2.Set(null, true, true, "one", Colors.Red); Pump(150);
                    Action<string, bool> turns = delegate(string what, bool on) { double a = b.AngleNow, a2 = b2.AngleNow, s1 = Shown(b), s2 = Shown(b2); Pump(200); if (on) T.Ok(Shown(b) != s1 && Shown(b2) != s2, what + ": both turn on the card itself"); if (on) T.Ok(Agrees(b) && Agrees(b2), what + ": the card shows the angle the program thinks (" + Shown(b) + ", " + b.AngleNow + ")"); T.Ok(b.AngleNow != a && b2.AngleNow != a2, what + ": both turn"); T.Ok(b.OnCard == on && b2.OnCard == on, what + (on ? ": on the card" : ": drawn by WPF")); };
                    turns("start", true);
                    Gpu.PretendLost = true; AppBadge.Upkeep(); turns("the card was reset", true);
                    Pump(1500); b.Set(null, true, true, "two", Colors.Blue); for (int i = 0; i < 100 && b.PhaseNow < 0.2; i++) Pump(10);
                    double half = b.PhaseNow; T.Ok(half >= 0.2 && half < 1, "in the middle of a turn over: " + half); Gpu.PretendLost = true; AppBadge.Upkeep(); T.Eq(0.0, b.PhaseNow, "a reset there ends it"); turns("reset in the middle of a turn", true); T.Eq(0.0, b.PhaseNow, "and it doesn't start again");
                    Gpu.PretendRemote = true; AppBadge.Upkeep(); turns("remote desktop", false); AppBadge.Upkeep(); turns("still remote", false);
                    Gpu.PretendRemote = false; AppBadge.Upkeep(); turns("back at the computer", true); Gpu.PretendRemote = null;
                    string best = Gpu.AdapterName; Gpu.BadAdapters = 1; Gpu.PretendLost = true; AppBadge.Upkeep(); int cards = Cards(); turns("the first card is broken", cards > 1); Console.WriteLine("first card broken: " + (b.OnCard ? "goes on with " + Gpu.AdapterName : "WPF draws")); if (b.OnCard) T.Ok(Gpu.AdapterName != best, "another card took over");
                    Gpu.BadAdapters = 99; Gpu.PretendLost = true; AppBadge.Upkeep(); turns("no card works", false); Gpu.BadAdapters = 0; Again(); AppBadge.Upkeep(); turns("a card is back", true);
                    SendMessage(w.Handle, 0x31E, IntPtr.Zero, IntPtr.Zero); Pump(50); turns("Windows' compositor restarted", true);
                    typeof(AppBadge).GetMethod("Broken", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null); turns("the card failed", false); AppBadge.Upkeep(); turns("not again at once", false);
                    Again(); AppBadge.Upkeep(); turns("and later it is tried again", true);
                }
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("d3d11.dll", PreserveSig = false)] static extern void CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr device);

        /// <summary>What Windows makes of the disc, taken from its compositor. No window is shown.</summary>
        static byte[] Seen(global::Windows.UI.Composition.Visual v, int size)
        {
            IntPtr dev = (IntPtr)typeof(Gpu).GetField("device", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null), dxgi, p; var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(System.Runtime.InteropServices.Marshal.QueryInterface(dev, ref iid, out dxgi)); CreateDirect3D11DeviceFromDXGIDevice(dxgi, out p);
            var d = (global::Windows.Graphics.DirectX.Direct3D11.IDirect3DDevice)System.Runtime.InteropServices.Marshal.GetObjectForIUnknown(p); System.Runtime.InteropServices.Marshal.Release(p); System.Runtime.InteropServices.Marshal.Release(dxgi);
            var item = global::Windows.Graphics.Capture.GraphicsCaptureItem.CreateFromVisual(v);
            using (var pool = global::Windows.Graphics.Capture.Direct3D11CaptureFramePool.CreateFreeThreaded(d, global::Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size)) using (var s = pool.CreateCaptureSession(item))
            {
                s.StartCapture(); global::Windows.Graphics.Capture.Direct3D11CaptureFrame f = null; for (int i = 0; i < 60 && f == null; i++) { Pump(25); f = pool.TryGetNextFrame(); }
                if (f == null) return null;
                using (f) { var t = global::Windows.Graphics.Imaging.SoftwareBitmap.CreateCopyFromSurfaceAsync(f.Surface).AsTask(); while (!t.IsCompleted) Pump(5); var buf = new global::Windows.Storage.Streams.Buffer((uint)(t.Result.PixelWidth * t.Result.PixelHeight * 4)); t.Result.CopyToBuffer(buf); return System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(buf); }
            }
        }

        /// <summary>Every adapter of this computer, Microsoft's own software one, and old feature levels.</summary>
        static void Adapters()
        {
            for (int i = 0; i < 8; i++) foreach (int[] levels in new[] { null, new[] { 0xa000 }, new[] { 0x9100 } })
            {
                Gpu.Reset(); typeof(Gpu).GetField("failures", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, 0);
                Gpu.OnlyAdapter = i; Gpu.AllowSoftware = true; Gpu.Levels = levels; if (!Gpu.Start()) { if (levels == null) { i = 8; break; } Console.WriteLine("  adapter " + i + " level " + levels[0].ToString("x") + ": not offered, WPF would draw"); continue; }
                string on = Gpu.AdapterName + (levels == null ? "" : ", level " + levels[0].ToString("x")) + ": ";
                T.Case(on, delegate
                {
                    using (HwndSource w = Window(true)) using (var d = new GpuDisc(w.Handle))
                    {
                        Action<Color, DrawingContext> ring = delegate(Color c, DrawingContext dc) { dc.DrawRectangle(new SolidColorBrush(c), null, new Rect(0, 0, 40, 40)); };
                        d.Place(0, 0, 40); d.Rest("red", 1, delegate(DrawingContext dc) { ring(Colors.Red, dc); }); d.Next("blue", 1, delegate(DrawingContext dc) { ring(Colors.Blue, dc); }); d.Visible = true;
                        var root = (global::Windows.UI.Composition.ContainerVisual)typeof(GpuDisc).GetField("root", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(d); root.Size = new System.Numerics.Vector2(40, 40);
                        byte[] px = Seen(root, 40); int m = (20 * 40 + 20) * 4;
                        string got = px == null ? "nothing" : px[m + 2] + "," + px[m + 1] + "," + px[m]; T.Ok(px != null && px[m + 2] > 240 && px[m] < 15, on + "the disc is seen, red (" + got + ")");
                        d.Rest("half", 1, delegate(DrawingContext dc) { ring(Colors.Red, dc); dc.DrawRectangle(Brushes.Lime, null, new Rect(0, 0, 40, 20)); }); Pump(100); byte[] still = Seen(root, 40), again = Seen(root, 40); T.Ok(still != null && again != null && still.SequenceEqual(again), on + "at rest nothing moves");
                        d.Spin(true); Pump(1500); byte[] moved = Seen(root, 40); T.Ok(Ticking(), on + "the steps run"); d.Spin(false); T.Ok(!Ticking(), on + "paused: no timer is left running"); Pump(100); byte[] stop1 = Seen(root, 40), stop2 = Seen(root, 40); T.Ok(moved != null && !moved.SequenceEqual(still), on + "the picture turns"); T.Ok(stop1.SequenceEqual(stop2), on + "and stops");
                        d.Flip(); Pump(800); px = Seen(root, 40); string then = px == null ? "nothing" : px[m + 2] + "," + px[m + 1] + "," + px[m]; T.Ok(px != null && px[m] > 240 && px[m + 2] < 15, on + "after a turn over, blue (" + then + ")");
                        Console.WriteLine("  " + on + "red " + got + " -> blue " + then);
                    }
                });
            }
            Gpu.Reset(); Gpu.OnlyAdapter = null; Gpu.AllowSoftware = false; Gpu.Levels = null;
        }

        [STAThread] static int Main()
        {
            Settings.FolderForTests = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gpu-tests");      // the failures made here don't belong in the user's log
            bool card = Gpu.Start(); Console.WriteLine("card: " + (card ? Gpu.AdapterName : "none, WPF draws") + ", WPF tier " + (RenderCapability.Tier >> 16));
            T.Ok(card || Cards() == 0 || SystemParameters.IsRemoteSession, "a card is here but the disc is not drawn on it");
            foreach (bool layered in new[] { true, false })
            {
                if (!card) break;
                string on = layered ? "layered: " : "plain: ";
                T.Case(on + "disc", delegate
                {
                    using (HwndSource w = Window(layered)) using (var d = new GpuDisc(w.Handle))
                    {
                        int drawn = 0; Action<DrawingContext> draw = delegate(DrawingContext dc) { drawn++; dc.DrawEllipse(Brushes.Red, null, new Point(10, 10), 10, 10); };
                        d.Place(5, 5, 35); d.Rest("a", 1.75, draw); d.Rest("a", 1.75, draw); T.Eq(1, drawn, on + "the same picture is drawn once");
                        d.Icon(1.75, draw); d.Visible = true; d.Spin(true); d.Next("b", 1.75, draw); T.Eq(3, drawn, on + "icon and next picture"); d.Flip(); Pump(50);
                        d.Land(); d.Rest("b", 1.75, draw); T.Eq(3, drawn, on + "after a turn over nothing is drawn again");
                        d.Place(5, 5, 20); d.Rest("b", 1, draw); T.Eq(4, drawn, on + "another size is drawn again"); d.Spin(false); T.Ok(!Gpu.Lost(), on + "the card is there");
                    }
                });
                T.Case(on + "badge", delegate
                {
                    AppBadge.Spin = true; var b = new AppBadge();
                    using (HwndSource w = Window(layered))
                    {
                        w.RootVisual = b; b.Set(null, true, true, "one", Colors.Red); Pump(200);
                        Console.WriteLine(on + "loaded " + b.IsLoaded + ", visible " + b.IsVisible + ", size " + b.ActualWidth + "x" + b.ActualHeight);
                        T.Ok(b.OnCard, on + "the badge is on the card");
                        double a = b.AngleNow; Pump(300); double moved = (b.AngleNow - a + 360) % 360; T.Ok(moved > 10 && moved < 60, on + "it turns 60 degrees a second, moved " + moved);
                        b.Set(null, true, true, "two", Colors.Blue); double top = 0; var s = Stopwatch.StartNew(); while (s.ElapsedMilliseconds < 1500) { Pump(20); top = Math.Max(top, b.PhaseNow); }
                        T.Ok(top > 0.5, on + "a song change turns it over, came to " + top); T.Eq(0.0, b.PhaseNow, on + "and it lands");
                        b.Set(null, true, false, "two", Colors.Blue); a = b.AngleNow; Pump(100); T.Eq(a, b.AngleNow, on + "paused it stands still");
                        T.Ok(b.OnCard, on + "still on the card"); b.Release(); T.Ok(!b.OnCard, on + "it lets go"); T.Ok(Math.Abs(b.AngleNow - a) < 0.01, on + "WPF goes on from the same angle");
                    }
                });
            }
            T.Case("without the card", delegate
            {
                AppBadge.UseGpu = false; AppBadge.Spin = true; var b = new AppBadge();
                using (HwndSource w = Window(true)) { w.RootVisual = b; b.Set(null, true, true, "one", Colors.Red); Pump(200); T.Ok(!b.OnCard, "off means WPF"); double a = b.AngleNow; Pump(300); T.Ok(b.AngleNow != a, "WPF turns it"); }
            });
            if (card) { Changes(); Adapters(); }
            T.Eq(10, Gpu.Pause(1), "first pause"); T.Eq(600, Gpu.Pause(50), "longest pause");
            Console.WriteLine("gpu: passed " + T.Passed + ", failed " + T.Failed); return T.Failed == 0 ? 0 : 1;
        }
    }
}
