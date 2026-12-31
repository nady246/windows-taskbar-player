// The disc on the graphics card, in windows that are never shown. Built against TaskbarPlayer.exe. What it looks like is checked in tests\live.
using System; using System.Diagnostics; using System.Windows; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Threading;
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

        [STAThread] static int Main()
        {
            bool card = Gpu.Start(); Console.WriteLine("card: " + (card ? Gpu.AdapterName : "none, WPF draws") + ", WPF tier " + (RenderCapability.Tier >> 16));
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
            Console.WriteLine("gpu: passed " + T.Passed + ", failed " + T.Failed); return T.Failed == 0 ? 0 : 1;
        }
    }
}
