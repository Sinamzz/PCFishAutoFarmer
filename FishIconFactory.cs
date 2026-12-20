using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PCFishAutoFarmer;

public static class FishIconFactory
{
    private static readonly Dictionary<string, Bitmap> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static readonly double[] Hues = { 6, 20, 34, 48, 86, 142, 168, 188, 202, 220, 240, 265, 286, 318, 338 };

    public static Bitmap Get(string? type, int stars, int size, bool dimmed)
    {
        size = Math.Clamp(size, 16, 96);
        string key = $"{(type ?? "").Trim()}|{stars}|{size}|{(dimmed ? 1 : 0)}";
        lock (Sync)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var bmp = Render(type ?? "", stars, size, dimmed);
            Cache[key] = bmp;
            return bmp;
        }
    }

    private static Bitmap Render(string type, int stars, int size, bool dimmed)
    {
        float S = size;
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        var sp = Catalog.Find(type);
        int tier = sp?.Tier ?? 1;
        int seed = StableHash(type);
        double hue = Hues[Math.Abs(seed) % Hues.Length];
        double sat = dimmed ? 0.05 : 0.58 + (Math.Abs(seed >> 4) % 7) * 0.035;
        double lig = (dimmed ? 0.70 : 0.53) + Math.Clamp(stars - 1, 0, 4) * 0.025;
        Color body = Hsl(hue, sat, lig);
        Color bodyLight = Hsl(hue, sat * 0.9, dimmed ? 0.80 : Math.Min(0.82, lig + 0.22));
        Color bodyDark = Hsl(hue, sat, dimmed ? 0.52 : Math.Max(0.22, lig - 0.20));
        Color fin = Hsl(hue + 14, sat * 0.85, dimmed ? 0.60 : Math.Max(0.25, lig - 0.10));
        Color ring = dimmed ? Color.FromArgb(231, 235, 241) : TierRing(tier);
        Color ringBorder = dimmed ? Color.FromArgb(212, 219, 228) : TierRingBorder(tier);

        float pad = S * 0.03f;
        using (var bg = new SolidBrush(ring)) g.FillEllipse(bg, pad, pad, S - 2 * pad, S - 2 * pad);
        using (var rp = new Pen(ringBorder, Math.Max(1f, S * 0.028f))) g.DrawEllipse(rp, pad, pad, S - 2 * pad, S - 2 * pad);

        float X(double f) => (float)(S * f);
        float Y(double f) => (float)(S * f);

        using (var tail = new GraphicsPath())
        {
            tail.AddPolygon(new[]
            {
                new PointF(X(0.32), Y(0.50)), new PointF(X(0.13), Y(0.33)),
                new PointF(X(0.18), Y(0.50)), new PointF(X(0.13), Y(0.67))
            });
            using var tb = new SolidBrush(fin);
            g.FillPath(tb, tail);
        }

        using (var dorsal = new GraphicsPath())
        {
            dorsal.AddBezier(X(0.42), Y(0.34), X(0.47), Y(0.19), X(0.62), Y(0.18), X(0.67), Y(0.30));
            dorsal.CloseFigure();
            using var db = new SolidBrush(fin);
            g.FillPath(db, dorsal);
        }

        using var bodyPath = new GraphicsPath();
        bodyPath.AddBezier(X(0.28), Y(0.50), X(0.34), Y(0.30), X(0.64), Y(0.25), X(0.84), Y(0.50));
        bodyPath.AddBezier(X(0.84), Y(0.50), X(0.64), Y(0.75), X(0.34), Y(0.70), X(0.28), Y(0.50));
        bodyPath.CloseFigure();
        using (var bb = new LinearGradientBrush(new PointF(0, Y(0.26)), new PointF(0, Y(0.76)), bodyLight, body))
            g.FillPath(bb, bodyPath);

        var oldClip = g.Clip;
        g.SetClip(bodyPath, CombineMode.Intersect);
        int pattern = Math.Abs(seed >> 8) % 3;
        if (pattern == 0)
        {
            using var mark = new SolidBrush(Color.FromArgb(dimmed ? 26 : 56, bodyDark));
            g.FillEllipse(mark, X(0.44), Y(0.18), X(0.09), Y(0.68));
            g.FillEllipse(mark, X(0.56), Y(0.18), X(0.08), Y(0.68));
        }
        else if (pattern == 1)
        {
            using var mark = new SolidBrush(Color.FromArgb(dimmed ? 26 : 60, bodyDark));
            g.FillEllipse(mark, X(0.40), Y(0.34), X(0.09), X(0.09));
            g.FillEllipse(mark, X(0.52), Y(0.42), X(0.07), X(0.07));
            g.FillEllipse(mark, X(0.46), Y(0.56), X(0.08), X(0.08));
        }
        else
        {
            using var belly = new SolidBrush(Color.FromArgb(dimmed ? 40 : 80, Color.White));
            g.FillEllipse(belly, X(0.38), Y(0.53), X(0.40), Y(0.24));
        }
        g.Clip = oldClip;

        using (var outline = new Pen(Color.FromArgb(dimmed ? 110 : 185, bodyDark), Math.Max(1f, S * 0.024f)))
            g.DrawPath(outline, bodyPath);

        using (var pect = new GraphicsPath())
        {
            pect.AddBezier(X(0.55), Y(0.53), X(0.58), Y(0.66), X(0.69), Y(0.67), X(0.72), Y(0.58));
            pect.AddBezier(X(0.72), Y(0.58), X(0.66), Y(0.56), X(0.61), Y(0.54), X(0.55), Y(0.53));
            pect.CloseFigure();
            using var pb = new SolidBrush(Color.FromArgb(dimmed ? 90 : 180, bodyLight));
            g.FillPath(pb, pect);
        }

        using (var gill = new Pen(Color.FromArgb(dimmed ? 55 : 105, bodyDark), Math.Max(1f, S * 0.022f)))
            g.DrawBezier(gill, X(0.64), Y(0.40), X(0.60), Y(0.47), X(0.60), Y(0.54), X(0.65), Y(0.60));

        using (var white = new SolidBrush(dimmed ? Color.FromArgb(236, 240, 245) : Color.White))
            g.FillEllipse(white, X(0.69), Y(0.385), S * 0.115f, S * 0.115f);
        using (var pupil = new SolidBrush(dimmed ? Color.FromArgb(128, 138, 152) : Color.FromArgb(18, 36, 54)))
            g.FillEllipse(pupil, X(0.722), Y(0.412), S * 0.064f, S * 0.064f);
        using (var glint = new SolidBrush(dimmed ? Color.FromArgb(205, 213, 223) : Color.White))
            g.FillEllipse(glint, X(0.738), Y(0.42), S * 0.024f, S * 0.024f);

        return bmp;
    }

    private static Color TierRing(int tier) => tier switch
    {
        0 => Color.FromArgb(236, 239, 242),
        1 => Color.FromArgb(233, 243, 249),
        2 => Color.FromArgb(227, 241, 252),
        3 => Color.FromArgb(236, 233, 252),
        4 => Color.FromArgb(251, 241, 218),
        5 => Color.FromArgb(251, 229, 240),
        _ => Color.FromArgb(233, 243, 249)
    };

    private static Color TierRingBorder(int tier) => tier switch
    {
        0 => Color.FromArgb(203, 211, 220),
        1 => Color.FromArgb(188, 215, 230),
        2 => Color.FromArgb(166, 208, 240),
        3 => Color.FromArgb(183, 174, 240),
        4 => Color.FromArgb(235, 199, 122),
        5 => Color.FromArgb(237, 166, 198),
        _ => Color.FromArgb(188, 215, 230)
    };

    private static int StableHash(string? s)
    {
        unchecked
        {
            int h = (int)2166136261;
            foreach (char c in s ?? "") { h ^= c; h *= 16777619; }
            return h & 0x7fffffff;
        }
    }

    private static Color Hsl(double h, double s, double l)
    {
        h = (((h % 360) + 360) % 360) / 360.0;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double p = 2 * l - q;
        double r = Hue2Rgb(p, q, h + 1.0 / 3);
        double g = Hue2Rgb(p, q, h);
        double b = Hue2Rgb(p, q, h - 1.0 / 3);
        return Color.FromArgb(255, (int)Math.Round(r * 255), (int)Math.Round(g * 255), (int)Math.Round(b * 255));
    }

    private static double Hue2Rgb(double p, double q, double t)
    {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1.0 / 6) return p + (q - p) * 6 * t;
        if (t < 0.5) return q;
        if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
        return p;
    }
}
