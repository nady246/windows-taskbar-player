using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TaskbarPlayer
{
    /// <summary>The colour a cover is remembered by, for the disc.</summary>
    public static class Tint
    {
        sealed class Answer { public Color? Colour; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, Answer> known = new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, Answer>();

        /// <summary>null when there is no cover. The answer is kept with the cover: it is found where the cover is loaded, off the UI thread, and every player asks again.</summary>
        public static Color? Of(BitmapSource art)
        {
            if (art == null) return null;
            return known.GetValue(art, delegate(BitmapSource a) { return new Answer { Colour = Find(a) }; }).Colour;
        }

        static Color? Find(BitmapSource art)
        {
            try
            {
                const int size = 32;
                var small = new TransformedBitmap(art, new ScaleTransform(size / (double)art.PixelWidth, size / (double)art.PixelHeight));
                var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth, h = bgra.PixelHeight; var px = new byte[w * h * 4]; bgra.CopyPixels(px, w * 4, 0);
                return Pick(px);
            }
            catch (Exception) { return null; }     // an odd picture only costs the colour
        }

        /// <summary>The strongest hue; a grey cover gives its grey.</summary>
        public static Color? Pick(byte[] bgra)
        {
            const int hues = 12;
            var weight = new double[hues]; var r = new double[hues]; var g = new double[hues]; var b = new double[hues];
            double all = 0, ar = 0, ag = 0, ab = 0;
            for (int i = 0; i + 3 < bgra.Length; i += 4)
            {
                if (bgra[i + 3] < 128) continue;
                double pb = bgra[i], pg = bgra[i + 1], pr = bgra[i + 2], max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb)), d = max - min;
                all++; ar += pr; ag += pg; ab += pb;
                if (d < 30) continue;
                double hue = max == pr ? (pg - pb) / d : max == pg ? 2 + (pb - pr) / d : 4 + (pr - pg) / d;
                int k = ((int)Math.Round((hue + 6) % 6 * hues / 6)) % hues;
                double v = d / 255;
                weight[k] += v; r[k] += pr * v; g[k] += pg * v; b[k] += pb * v;
            }
            if (all == 0) return null;
            int best = 0; for (int k = 1; k < hues; k++) if (weight[k] > weight[best]) best = k;
            if (weight[best] < all * 0.015) return Color.FromRgb((byte)(ar / all), (byte)(ag / all), (byte)(ab / all));
            return Color.FromRgb((byte)(r[best] / weight[best]), (byte)(g[best] / weight[best]), (byte)(b[best] / weight[best]));
        }

        /// <summary>The same cover in another size gives almost the same colour.</summary>
        public static bool Same(Color? a, Color? b)
        {
            if (a == null || b == null) return a == null && b == null;
            return Math.Abs(a.Value.R - b.Value.R) + Math.Abs(a.Value.G - b.Value.G) + Math.Abs(a.Value.B - b.Value.B) < 24;
        }

        public static Color Mix(Color a, Color b, double part)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));
        }

        static double Light(Color c) { return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B; }

        /// <summary>Lighter on a dark player, darker on a light one, so the disc is always seen.</summary>
        public static Color Fit(Color c, bool light)
        {
            for (int i = 0; i < 20 && (light ? Light(c) > 135 : Light(c) < 115); i++) c = Mix(c, light ? Colors.Black : Colors.White, 0.12);
            return c;
        }
    }
}
