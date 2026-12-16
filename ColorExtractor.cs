using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotIsland;

/// Tira a cor mais "viva" da capa do álbum, ajustada para ficar legível sobre preto.
public static class ColorExtractor
{
    public static Color? Accent(BitmapSource src)
    {
        try
        {
            var small = new TransformedBitmap(src, new ScaleTransform(24.0 / src.PixelWidth, 24.0 / src.PixelHeight));
            var conv = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);

            double r = 0, g = 0, b = 0, total = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double B = px[i], G = px[i + 1], R = px[i + 2];
                double max = Math.Max(R, Math.Max(G, B)), min = Math.Min(R, Math.Min(G, B));
                if (max < 30) continue;
                double sat = (max - min) / max, val = max / 255.0;
                double weight = sat * sat * val + 0.002;
                r += R * weight; g += G * weight; b += B * weight; total += weight;
            }
            if (total <= 0) return null;

            var (hue, s, l) = ToHsl(r / total, g / total, b / total);
            if (s < 0.08) return Color.FromRgb(235, 235, 235); // capa monocromática → branco suave
            s = Math.Max(s, 0.55);
            l = Math.Clamp(l, 0.55, 0.68);

            // Garante pelo menos 4,5:1 contra o fundo preto (accessibility.md › Vision):
            // azuis e roxos ficam escuros demais com a mesma luminosidade dos amarelos.
            var c = FromHsl(hue, s, l);
            while (ContrastOnBlack(c) < 4.5 && l < 0.9)
            {
                l += 0.02;
                c = FromHsl(hue, s, l);
            }
            return c;
        }
        catch { return null; }
    }

    public static double ContrastOnBlack(Color c)
    {
        static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        double lum = 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        return (lum + 0.05) / 0.05;
    }

    private static (double h, double s, double l) ToHsl(double r, double g, double b)
    {
        r /= 255; g /= 255; b /= 255;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double h = 0, s = 0, l = (max + min) / 2, d = max - min;
        if (d > 0)
        {
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }
        return (h, s, l);
    }

    private static Color FromHsl(double h, double s, double l)
    {
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double Hue(double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
        return Color.FromRgb((byte)(Hue(h + 1.0 / 3) * 255), (byte)(Hue(h) * 255), (byte)(Hue(h - 1.0 / 3) * 255));
    }
}
