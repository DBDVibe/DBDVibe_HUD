using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using DBDVibeHud.Core.Template;

namespace DBDVibeHud.Overlay;

/// <summary>Результат сборки панели: пиксели BGRA + позиция на экране.</summary>
public sealed record StripFrame(byte[] Bgra, int Width, int Height, int X, int Y);

/// <summary>
/// Собирает из вырезанных строк scoreboard панель: строки склеиваются вертикально
/// одна под другой без отрисовки с нуля (используем сырые кропы), с полупрозрачным
/// фоном-подложкой и тонкой рамкой. Пиксели — PARGB (премультиплицированные) для UpdateLayeredWindow.
/// </summary>
public static class StripRenderer
{
    public const int DefaultGap = 4;

    /// <summary>Собирает панель из строк. Возвращает кадр для оверлея или null.</summary>
    public static StripFrame? Compose(
        IReadOnlyList<TabStripCut.RowCut> rows,
        int screenX, int screenY,
        float opacity = 1f, float scale = 1f, bool withBackdrop = true,
        FrameSpec? frame = null)
    {
        if (rows.Count == 0)
            return null;

        var spec = frame ?? FrameSpec.Default;
        int gap = Math.Max(1, (int)(DefaultGap * scale));
        int pad = Math.Max(1, (int)(spec.Padding * scale));
        int w = rows.Max(r => r.W);
        int h = pad * 2 + rows.Sum(r => r.H) + gap * (rows.Count - 1);
        if (w <= 0 || h <= 0)
            return null;

        using var canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(canvas))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            DrawFrame(g, w, h, spec, scale);

            int y = pad;
            foreach (var row in rows)
            {
                if (row.W <= 0 || row.H <= 0)
                    continue;
                using var bmp = ByteArrayToBitmap(row.Bgra, row.W, row.H);
                if (bmp != null)
                {
                    using (bmp)
                    using (var imgAttr = new ImageAttributes())
                    {
                        imgAttr.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(bmp,
                            new Rectangle(0, y, row.W, row.H),
                            0, 0, row.W, row.H, GraphicsUnit.Pixel, imgAttr);
                    }
                }
                y += row.H + gap;
            }
        }

        return ToPArgbFrame(canvas, w, h, screenX, screenY);
    }

    /// <summary>
    /// Собирает одну панель из одной строки (игрок 2..4) с заданным масштабом.
    /// Возвращает кадр с позицией (0,0) — позиционирование выполняет вызывающий код.
    /// </summary>
    public static StripFrame? ComposeAt(
        TabStripCut.RowCut row,
        float scale = 1f, bool withBackdrop = true,
        FrameSpec? frame = null)
    {
        if (row == null || row.W <= 0 || row.H <= 0)
            return null;

        var spec = frame ?? FrameSpec.Default;
        int w = (int)Math.Max(1, row.W * scale);
        int h = (int)Math.Max(1, row.H * scale);
        // Padding=0 (фигурный вывод) должен давать канвас ровно по размеру фигуры:
        // при Math.Max(1,…) рамка рисовалась на кадре +1px и чуть «плавала» относительно маски.
        int pad = Math.Max(0, (int)(spec.Padding * scale));
        w += pad * 2;
        h += pad * 2;

        using var canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(canvas))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            // Для прямоугольной рамки (обычные панели) — рисуем подложку/тень ПОД кропом.
            if (spec.Shape == 0)
                DrawFrame(g, w, h, spec, scale);

            using var bmp = ByteArrayToBitmap(row.Bgra, row.W, row.H);
            if (bmp != null)
            {
                using (bmp)
                using (var imgAttr = new ImageAttributes())
                {
                    imgAttr.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(bmp,
                        new Rectangle(pad, pad, (int)(row.W * scale), (int)(row.H * scale)),
                        0, 0, row.W, row.H, GraphicsUnit.Pixel, imgAttr);
                }
            }

            // Для фигурной рамки (ромб/круг/гекс/квадрат) — рисуем ПОВЕРХ кропа, иначе
            // непрозрачный кроп перекрывает обводку по контуру фигуры.
            if (spec.Shape != 0)
                DrawFrame(g, w, h, spec, scale);
        }

        return ToPArgbFrame(canvas, w, h, 0, 0);
    }

    /// <summary>Масштабирует готовую панель до явного размера в пикселях (0 — без изменений).</summary>
    public static StripFrame? Resize(StripFrame frame, int width, int height)
    {
        if (frame == null || width <= 0 || height <= 0)
            return frame;
        if (width == frame.Width && height == frame.Height)
            return frame;

        using var src = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb);
        var data = src.LockBits(new Rectangle(0, 0, frame.Width, frame.Height),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(
                frame.Bgra, 0, data.Scan0, frame.Width * frame.Height * 4);
        }
        finally
        {
            src.UnlockBits(data);
        }

        using var dst = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(src, new Rectangle(0, 0, width, height),
                0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel);
        }

        return ToPArgbFrame(dst, width, height, frame.X, frame.Y);
    }

    /// <summary>Lanczos-ресемплинг (a=2): разделимый, веса считаются заранее, строки — параллельно.
    /// Вызывается один раз на захват (не на кадр), поэтому нагрузка минимальна.</summary>
    public static StripFrame? ResizeLanczos(StripFrame frame, int width, int height)
    {
        if (frame == null || width <= 0 || height <= 0)
            return frame;
        if (width == frame.Width && height == frame.Height)
            return frame;

        int sw = frame.Width, sh = frame.Height, dw = width, dh = height;
        var wx = BuildWeights(sw, dw, out int tapsX);
        var wy = BuildWeights(sh, dh, out int tapsY);
        var tmp = new float[dw * sh * 4];
        var src = frame.Bgra;

        Parallel.For(0, sh, y =>
        {
            for (int x = 0; x < dw; x++)
            {
                var (start, wts, sum) = wx[x];
                float b = 0, g = 0, r = 0, a = 0;
                for (int k = 0; k < tapsX; k++)
                {
                    int sx = Math.Clamp(start + k, 0, sw - 1);
                    int si = (y * sw + sx) * 4;
                    float w = wts[k];
                    b += src[si] * w;
                    g += src[si + 1] * w;
                    r += src[si + 2] * w;
                    a += src[si + 3] * w;
                }
                float inv = sum != 0 ? 1f / sum : 0f;
                int di = (y * dw + x) * 4;
                tmp[di] = b * inv;
                tmp[di + 1] = g * inv;
                tmp[di + 2] = r * inv;
                tmp[di + 3] = a * inv;
            }
        });

        var dst = new byte[dw * dh * 4];
        Parallel.For(0, dh, y =>
        {
            var (start, wts, sum) = wy[y];
            float inv = sum != 0 ? 1f / sum : 0f;
            for (int x = 0; x < dw; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int k = 0; k < tapsY; k++)
                {
                    int sy = Math.Clamp(start + k, 0, sh - 1);
                    int si = (sy * dw + x) * 4;
                    float w = wts[k];
                    b += tmp[si] * w;
                    g += tmp[si + 1] * w;
                    r += tmp[si + 2] * w;
                    a += tmp[si + 3] * w;
                }
                int di = (y * dw + x) * 4;
                dst[di] = (byte)Math.Clamp((int)Math.Round(b * inv), 0, 255);
                dst[di + 1] = (byte)Math.Clamp((int)Math.Round(g * inv), 0, 255);
                dst[di + 2] = (byte)Math.Clamp((int)Math.Round(r * inv), 0, 255);
                dst[di + 3] = (byte)Math.Clamp((int)Math.Round(a * inv), 0, 255);
            }
        });

        return new StripFrame(dst, dw, dh, frame.X, frame.Y);
    }

    private static (int Start, float[] W, float Sum)[] BuildWeights(int srcSize, int dstSize, out int taps)
    {
        double scale = (double)srcSize / dstSize;
        double support = 2.0 * Math.Max(1.0, scale);
        taps = (int)Math.Ceiling(support * 2.0) + 1;
        var res = new (int, float[], float)[dstSize];
        for (int i = 0; i < dstSize; i++)
        {
            double center = (i + 0.5) * scale - 0.5;
            int start = (int)Math.Floor(center - support);
            var w = new float[taps];
            float sum = 0;
            for (int k = 0; k < taps; k++)
            {
                double d = (start + k - center) / Math.Max(1.0, scale);
                double v = Math.Abs(d) < 2.0 ? LanczosKernel(d) : 0;
                w[k] = (float)v;
                sum += w[k];
            }
            res[i] = (start, w, sum);
        }
        return res;
    }

    private static double LanczosKernel(double x)
    {
        if (Math.Abs(x) < 1e-9) return 1.0;
        double px = Math.PI * x;
        return Math.Sin(px) * Math.Sin(px / 2.0) / (px * px / 2.0);
    }

    /// <summary>
    /// Рисует рамку панели: тень (если включена), подложку со скруглением, обводку со стилем.
    /// Учитывает способ наложения (Blend). Размеры — итогового канваса w×h, отступы/padding из стиля.
    /// </summary>
    private static void DrawFrame(Graphics g, int w, int h, FrameSpec spec, float scale)
    {
        if (spec.Blend == 2) // Multiply — рисовать подложку с умножением нельзя через обычные кисти,
            return;          // поэтому Multiply обрабатывается вызывающим кодом; здесь оставляем SourceOver.

        int radius = Math.Max(0, (int)(spec.CornerRadius * scale));
        var rect = new Rectangle(0, 0, w, h);

        // Рамка по форме фигуры (ромб/круг/шестиугольник/квадрат) — подложка, обводка и тень
        // рисуются контуром фигуры, а не прямоугольником (иначе у фигурного вывода был бы квадрат).
        bool shaped = spec.Shape != 0;
        System.Drawing.Drawing2D.GraphicsPath? path = null;
        if (shaped)
        {
            path = ShapePath(spec.Shape, rect);
            // Тень для фигур рисуем со смещением и размытием — упрощённо: со смещением, без blur.
            if (spec.ShadowEnabled)
            {
                var shRect = new Rectangle(
                    rect.X + (int)(spec.ShadowOffsetX * scale),
                    rect.Y + (int)(spec.ShadowOffsetY * scale),
                    rect.Width, rect.Height);
                using var shPath = ShapePath(spec.Shape, shRect);
                using var shBrush = new SolidBrush(spec.ShadowColor);
                g.FillPath(shBrush, shPath);
            }
        }
        else
        {
            // Тень рисуем до подложки (под ней).
            if (spec.ShadowEnabled)
            {
                var shRect = new Rectangle(
                    rect.X + (int)(spec.ShadowOffsetX * scale),
                    rect.Y + (int)(spec.ShadowOffsetY * scale),
                    rect.Width, rect.Height);
                using var shPath = RoundedRect(shRect, radius);
                using var shBrush = new SolidBrush(spec.ShadowColor);
                g.FillPath(shBrush, shPath);
            }
        }

        // Подложка.
        if (spec.BackdropEnabled)
        {
            using var bgPath = path ?? RoundedRect(rect, radius);
            using var bgBrush = new SolidBrush(spec.BackdropColor);
            g.FillPath(bgBrush, bgPath);
        }

        // Обводка.
        if (spec.BorderEnabled)
        {
            float bw = Math.Max(1f, spec.BorderWidth * scale);
            int outset = (int)(spec.BorderOutset * scale);
            // GDI+ PenAlignment.Inset на GraphicsPath даёт перекос: обводка уезжала
            // вправо/вниз и обрезалась слева/сверху (замер: L=0 R=5 T=0 B=5).
            // Рисуем обычным пером по пути, сжатому внутрь на полтолщины —
            // обводка равномерная и целиком остаётся в кадре.
            float inset = Math.Max(0f, bw / 2f - outset);
            var bRect = InsetRect(rect, inset);
            int rInner = Math.Max(0, radius - (int)Math.Ceiling(inset));
            using var pen = new Pen(spec.BorderColor, bw);
            switch (spec.BorderStyle)
            {
                case 2: pen.DashStyle = DashStyle.Dash; break;
                case 3: pen.DashStyle = DashStyle.Dot; break;
                case 4:
                {
                    // Двойная линия — внешняя обводка + внутренняя тонкая.
                    g.DrawPath(pen, shaped ? ShapePath(spec.Shape, bRect) : RoundedRect(bRect, rInner));
                    using var innerPen = new Pen(spec.BorderColor, Math.Max(1f, bw * 0.5f));
                    var inner = InsetRect(bRect, bw);
                    g.DrawPath(innerPen, shaped ? ShapePath(spec.Shape, inner) : RoundedRect(inner, Math.Max(0, rInner - (int)bw - 2)));
                    return;
                }
                default:
                    break;
            }
            g.DrawPath(pen, shaped ? ShapePath(spec.Shape, bRect) : RoundedRect(bRect, rInner));
        }

        path?.Dispose();
    }

    /// <summary>GraphicsPath формы (ромб/круг/шестиугольник/квадрат) внутри прямоугольника.
    /// Все формы следуют за прямоугольником (круг — эллипс bbox, ромб — по серединам сторон,
    /// гекс — по ширине и высоте bbox). Та же геометрия, что ShapePoints в редакторе.</summary>
    private static System.Drawing.Drawing2D.GraphicsPath ShapePath(int shape, Rectangle r)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        RectangleF fr = r;
        float cx = fr.X + fr.Width / 2f;
        float cy = fr.Y + fr.Height / 2f;
        float hh = fr.Height / 2f;
        switch (shape)
        {
            case 1: // Rhombus — вершины в серединах сторон bbox
                p.AddPolygon(new[]
                {
                    new PointF(fr.X, cy), new PointF(cx, fr.Y),
                    new PointF(fr.Right, cy), new PointF(cx, fr.Bottom),
                });
                break;
            case 2: // Circle — эллипс bbox
                p.AddEllipse(fr);
                break;
            case 3: // Hexagon (vertical)
                {
                    float nrx = fr.Width / 2f;
                    p.AddPolygon(new[]
                    {
                        new PointF(cx, fr.Y),
                        new PointF(fr.Right, fr.Y + hh * 0.5f),
                        new PointF(fr.Right, fr.Bottom - hh * 0.5f),
                        new PointF(cx, fr.Bottom),
                        new PointF(fr.X, fr.Bottom - hh * 0.5f),
                        new PointF(fr.X, fr.Y + hh * 0.5f),
                    });
                }
                break;
            default: // Square / Rectangle — весь bbox
                p.AddRectangle(fr);
                break;
        }
        return p;
    }

    private static StripFrame? ToPArgbFrame(Bitmap canvas, int w, int h, int screenX, int screenY)
    {
        // PARGB: GDI+ сам премультиплицирует альфу.
        using var outBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(canvas, 0, 0);
        }
        var data = outBmp.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] pixels = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return new StripFrame(pixels, stride / 4, h, screenX, screenY);
        }
        finally
        {
            outBmp.UnlockBits(data);
        }
    }

    private static Bitmap? ByteArrayToBitmap(byte[] bgra, int w, int h)
    {
        if (bgra.Length < w * h * 4 || w <= 0 || h <= 0)
            return null;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, data.Scan0, w * h * 4);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        return bmp;
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Сжимает прямоугольник внутрь на d px (минимум 1×1) — для равномерной обводки,
    /// которая целиком остаётся внутри канваса (без перекоса и обрезки по краям).</summary>
    private static Rectangle InsetRect(Rectangle r, float d)
    {
        int di = (int)Math.Ceiling(d);
        return new Rectangle(
            r.X + di, r.Y + di,
            Math.Max(1, r.Width - di * 2),
            Math.Max(1, r.Height - di * 2));
    }
}