using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DBDVibeHud.Overlay;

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
    /// t — фаза эффекта 0..1 (зациклена; частицы анимируются непрерывно, пока панель видна).
    /// intensity — базовая яркость эффекта 0..1 (растёт при появлении, гаснет при исчезании).
    /// </summary>
    public static OverlayWindow.PanelLayer? Build(
        byte[] panelBgra, int panelW, int panelH, int x, int y,
        int kind, float t, float intensity, int seed)
    {
        if (panelW <= 0 || panelH <= 0)
            return null;

        float k = t - (float)Math.Floor(t); // 0..1 зацикленно
        float inten = Math.Clamp(intensity, 0f, 1f);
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
                    DrawStars(g, w, h, k, inten, rnd);
                    break;
                case Sparks:
                    DrawSparks(g, w, h, k, inten, rnd);
                    break;
                case Smoke:
                    DrawSmoke(g, w, h, k, inten, rnd);
                    break;
                default:
                    return null;
            }
        }

        var bytes = ToPArgb(bmp, w, h);
        return new OverlayWindow.PanelLayer(bytes, w, h, x - Padding, y - Padding, 1f);
    }

    // Зацикленная обёртка: 0 на краях фазы, 1 в середине — эффект «вспыхивает» в такт.
    private static float LoopEnvelope(float k)
    {
        k = k - (float)Math.Floor(k);
        return Math.Clamp(2.2f * k * (1f - k), 0f, 1f); // максимум 0.55 в середине
    }

    private static void DrawStars(Graphics g, int w, int h, float k, float inten, Random rnd)
    {
        int count = 40;
        float env = LoopEnvelope(k);
        // Звёзды мерцают вразнобой: у каждой своя фаза и скорость мигания.
        for (int i = 0; i < count; i++)
        {
            float px = (float)(rnd.NextDouble() * w);
            float py = (float)(rnd.NextDouble() * h);
            float phase = (float)(rnd.NextDouble() * Math.PI * 2);
            float rate = 2.5f + (float)rnd.NextDouble() * 6.0f;
            float size = 0.8f + (float)rnd.NextDouble() * 2.6f;

            float twinkle = 0.55f + 0.45f * (float)Math.Sin(phase + k * Math.PI * rate);
            float alpha = Math.Clamp(inten * (0.2f + 0.8f * env) * twinkle, 0f, 1f);
            if (alpha <= 0.03f)
                continue;

            // Радиальное свечение (halo) + маленькое ядро.
            using var halo = new SolidBrush(Color.FromArgb((int)(alpha * 55), 255, 242, 200));
            g.FillEllipse(halo, px - size * 3, py - size * 3, size * 6, size * 6);
            using var core = new SolidBrush(Color.FromArgb((int)(alpha * 255), 255, 255, 245));
            g.FillEllipse(core, px - size * 0.55f, py - size * 0.55f, size * 1.1f, size * 1.1f);
            DrawStar(g, core, px, py, size);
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

    private static void DrawSparks(Graphics g, int w, int h, float k, float inten, Random rnd)
    {
        int count = 46;
        float env = LoopEnvelope(k);
        // Искры: маленькие яркие точки, летящие вверх с лёгким изгибом и затуханием.
        for (int i = 0; i < count; i++)
        {
            float startX = (float)(rnd.NextDouble() * w);
            float startY = (float)(rnd.NextDouble() * h * 0.55 + h * 0.45);
            float speed = 0.5f + (float)rnd.NextDouble() * 0.9f;
            float bend = (float)(rnd.NextDouble() - 0.5) * 90f;
            float size = 0.9f + (float)rnd.NextDouble() * 2.0f;

            float p = k * speed;
            if (p > 1f)
                continue;

            float py = startY - p * h * 0.95f;
            float px = startX + bend * p * p; // параболический изгиб — «дуга»
            float life = 1f - p;
            float alpha = Math.Clamp(inten * (0.35f + 0.65f * env) * life * 1.3f, 0f, 1f);
            if (alpha <= 0.02f)
                continue;

            int a = (int)(alpha * 255);
            // Горячее ядро + ореол.
            using var core = new SolidBrush(Color.FromArgb(a, 255, 244, 210));
            g.FillEllipse(core, px - size * 0.5f, py - size * 0.5f, size, size);
            using var glow = new SolidBrush(Color.FromArgb((int)(alpha * 70), 255, 170, 80));
            g.FillEllipse(glow, px - size * 1.8f, py - size * 1.8f, size * 3.6f, size * 3.6f);
            // Короткий трейл (хвостик) вверх.
            if (size > 1.4f)
            {
                using var trail = new Pen(Color.FromArgb((int)(alpha * 90), 255, 190, 120), Math.Max(1f, size * 0.5f));
                g.DrawLine(trail, px, py, px - bend * 0.06f, py + size * 5f);
            }
        }
    }

    private static void DrawSmoke(Graphics g, int w, int h, float k, float inten, Random rnd)
    {
        int count = 18;
        float env = LoopEnvelope(k);
        // Дым: мягкие клубы, растущие и поднимающиеся, полупрозрачные.
        for (int i = 0; i < count; i++)
        {
            float cx = (float)(rnd.NextDouble() * w);
            float cy = h - (float)(rnd.NextDouble() * h * 0.3f);
            float drift = (float)(rnd.NextDouble() - 0.5) * 90f;
            float baseR = 6f + (float)rnd.NextDouble() * 14f;
            float speed = 0.5f + (float)rnd.NextDouble() * 0.7f;

            float p = (k + i * 0.03f) % 1f;
            float radius = baseR * (0.4f + p * 2.0f);
            float px = cx + drift * p;
            float py = cy - p * h * 0.55f;
            float alpha = Math.Clamp(inten * (0.12f + 0.38f * env) * Math.Min(1f, p * 4f) * Math.Min(1f, (1f - p) * 3f), 0f, 0.5f);
            if (alpha <= 0.01f)
                continue;

            int a = (int)(alpha * 255);
            using var brush = new SolidBrush(Color.FromArgb(a, 200, 200, 214));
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