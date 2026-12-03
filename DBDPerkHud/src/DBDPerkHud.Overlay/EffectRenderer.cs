using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DBDPerkHud.Overlay;

/// <summary>
/// Процедурные эффекты вокруг панели: звёзды, искры, дым.
/// Каждый кадр рисуется маленький прозрачный слой, который оверлей кладёт поверх панели.
/// </summary>
public static class EffectRenderer
{
    public const int Stars = 6;
    public const int Sparks = 7;
    public const int Smoke = 8;

    private const int Padding = 48;

    /// <summary>
    /// Строит слой эффекта для панели размером panelW×panelH, стоящей в (x, y).
    /// t — прогресс фазы 0..1 (1 = панель полностью видна). alphaScale — базовая
    /// прозрачность слоя (для появления прогресс растёт, для исчезания убывает).
    /// </summary>
    public static OverlayWindow.PanelLayer? Build(
        byte[] panelBgra, int panelW, int panelH, int x, int y,
        int kind, float t, int seed)
    {
        if (panelW <= 0 || panelH <= 0)
            return null;

        float k = Math.Clamp(t, 0f, 1f);
        int w = panelW + Padding * 2;
        int h = panelH + Padding * 2;

        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rnd = new Random(seed);

            switch (kind)
            {
                case Stars:
                    DrawStars(g, w, h, k, rnd);
                    break;
                case Sparks:
                    DrawSparks(g, w, h, k, rnd);
                    break;
                case Smoke:
                    DrawSmoke(g, w, h, k, rnd);
                    break;
                default:
                    return null;
            }
        }

        var bytes = ToPArgb(bmp, w, h);
        return new OverlayWindow.PanelLayer(bytes, w, h, x - Padding, y - Padding, 1f);
    }

    // Эффект живёт и на появлении, и на исчезании: используем двухфазную кривую,
    // чтобы частиц было достаточно в середине фазы и они не «проваливались» в начале/конце.
    private static float PhaseEnvelope(float k)
    {
        // 0 на краях, 1 в середине: 4*k*(1-k). Плюс подъём в первые 30% фазы.
        return Math.Clamp(4f * k * (1f - k) + 0.35f * Math.Min(1f, k * 3.0f), 0f, 1f);
    }

    private static void DrawStars(Graphics g, int w, int h, float k, Random rnd)
    {
        int count = 26;
        float env = PhaseEnvelope(k);
        for (int i = 0; i < count; i++)
        {
            float px = (float)(rnd.NextDouble() * w);
            float py = (float)(rnd.NextDouble() * h);
            float phase = (float)(rnd.NextDouble() * Math.PI * 2);
            float size = 1.2f + (float)rnd.NextDouble() * 3.0f;

            // Мерцание; яркость завязана на обёртку фазы.
            float twinkle = 0.6f + 0.4f * (float)Math.Sin(phase + k * Math.PI * 5);
            float alpha = Math.Clamp(env * twinkle, 0f, 1f);
            if (alpha <= 0.02f)
                continue;

            int a = (int)(alpha * 255);
            using var brush = new SolidBrush(Color.FromArgb(a, 255, 255, 240));
            DrawStar(g, brush, px, py, size);
        }
    }

    private static void DrawStar(Graphics g, Brush brush, float cx, float cy, float r)
    {
        // Четырёхлучевая звёздочка.
        using var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(cx, cy - r * 2.4f),
            new PointF(cx + r * 0.5f, cy - r * 0.5f),
            new PointF(cx + r * 2.4f, cy),
            new PointF(cx + r * 0.5f, cy + r * 0.5f),
            new PointF(cx, cy + r * 2.4f),
            new PointF(cx - r * 0.5f, cy + r * 0.5f),
            new PointF(cx - r * 2.4f, cy),
            new PointF(cx - r * 0.5f, cy - r * 0.5f),
        });
        g.FillPath(brush, path);
    }

    private static void DrawSparks(Graphics g, int w, int h, float k, Random rnd)
    {
        int count = 34;
        float env = PhaseEnvelope(k);
        for (int i = 0; i < count; i++)
        {
            float startX = (float)(rnd.NextDouble() * w);
            float startY = (float)(rnd.NextDouble() * h * 0.6 + h * 0.4);
            float speed = 0.55f + (float)rnd.NextDouble() * 0.8f;
            float drift = (float)(rnd.NextDouble() - 0.5) * 46f;
            float size = 1.0f + (float)rnd.NextDouble() * 2.4f;

            float p = k * speed;
            if (p > 1f)
                continue;

            float py = startY - p * h * 0.95f;
            float px = startX + drift * p;
            float alpha = env * (1f - p) * 1.3f;
            if (alpha <= 0.02f)
                continue;

            int a = (int)(alpha * 255);
            using var brush = new SolidBrush(Color.FromArgb(a, 255, 196, 92));
            g.FillEllipse(brush, px - size, py - size, size * 2, size * 2);
        }
    }

    private static void DrawSmoke(Graphics g, int w, int h, float k, Random rnd)
    {
        int count = 14;
        float env = PhaseEnvelope(k);
        for (int i = 0; i < count; i++)
        {
            float cx = (float)(rnd.NextDouble() * w);
            float cy = h - (float)(rnd.NextDouble() * h * 0.25f);
            float drift = (float)(rnd.NextDouble() - 0.5) * 72f;
            float baseR = 8f + (float)rnd.NextDouble() * 18f;

            float p = k;
            float radius = baseR * (0.5f + p * 1.7f);
            float px = cx + drift * p;
            float py = cy - p * h * 0.55f;
            float alpha = env * 0.55f;
            alpha = Math.Clamp(alpha, 0f, 0.55f);
            if (alpha <= 0.01f)
                continue;

            int a = (int)(alpha * 255);
            using var brush = new SolidBrush(Color.FromArgb(a, 190, 190, 200));
            g.FillEllipse(brush, px - radius, py - radius, radius * 2, radius * 2);
        }
    }

    private static byte[] ToPArgb(Bitmap bmp, int w, int h)
    {
        using var outBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.DrawImage(bmp, 0, 0);
        }
        var data = outBmp.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] pixels = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            outBmp.UnlockBits(data);
        }
    }
}