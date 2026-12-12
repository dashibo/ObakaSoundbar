namespace ObakaSoundbar.Core.Media;

/// <summary>
/// Picks an accent colour from album art: the most prominent colourful hue, brightened for dark
/// mode or darkened for light mode so it stays readable as slider fill and text.
/// </summary>
public static class CoverColor
{
    const int Bins = 24;

    /// <param name="bgra">Pixels in BGRA32 order (a small thumbnail is enough).</param>
    /// <returns>null for grey or near-black/white covers; then the Windows accent is kept.</returns>
    public static (byte R, byte G, byte B)? Pick(ReadOnlySpan<byte> bgra, bool lightTheme)
    {
        var weight = new double[Bins];
        var sumR = new double[Bins];
        var sumG = new double[Bins];
        var sumB = new double[Bins];
        double total = 0;

        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 128) continue;
            double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
            var (h, s, v) = ToHsv(r, g, b);
            total++;
            if (s < 0.28 || v < 0.22) continue;   // grey, dark
            double w = s * v;
            int bin = (int)(h / 360.0 * Bins) % Bins;
            weight[bin] += w;
            sumR[bin] += r * w; sumG[bin] += g * w; sumB[bin] += b * w;
        }
        if (total == 0) return null;

        // Merge each bin with its neighbours so a gradient's hue is not split in two.
        int best = -1;
        double bestWeight = 0;
        for (int i = 0; i < Bins; i++)
        {
            double w = weight[i] + 0.5 * (weight[(i + 1) % Bins] + weight[(i + Bins - 1) % Bins]);
            if (w > bestWeight) { bestWeight = w; best = i; }
        }
        // At least ~6 % of the picture must be colourful.
        if (best < 0 || weight[best] / total < 0.06 * 0.35) return null;

        double ar = sumR[best] / weight[best], ag = sumG[best] / weight[best], ab = sumB[best] / weight[best];
        var (hue, sat, _) = ToHsl(ar, ag, ab);
        sat = Math.Clamp(sat, 0.55, 0.9);
        double light = lightTheme ? 0.36 : 0.70;
        var (rr, gg, bb) = FromHsl(hue, sat, light);
        return ((byte)Math.Round(rr * 255), (byte)Math.Round(gg * 255), (byte)Math.Round(bb * 255));
    }

    static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        return (Hue(r, g, b, max, d), max == 0 ? 0 : d / max, max);
    }

    static (double H, double S, double L) ToHsl(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double l = (max + min) / 2;
        double s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1));
        return (Hue(r, g, b, max, d), s, l);
    }

    static double Hue(double r, double g, double b, double max, double d)
    {
        if (d == 0) return 0;
        double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    static (double R, double G, double B) FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return (r + m, g + m, b + m);
    }
}
