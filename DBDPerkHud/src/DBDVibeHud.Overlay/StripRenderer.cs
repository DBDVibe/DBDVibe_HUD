using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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
        float opacity = 1f, float scale = 1f, bool withBackdrop = true)
    {
        if (rows.Count == 0)
            return null;

        int gap = Math.Max(1, (int)(DefaultGap * scale));
        int pad = (int)(6 * scale);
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

            if (withBackdrop)
            {
                using var bg = new SolidBrush(Color.FromArgb(150, 8, 6, 10));
                using var path = RoundedRect(new Rectangle(0, 0, w, h), (int)(6 * scale));
                g.FillPath(bg, path);
            }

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
        float scale = 1f, bool withBackdrop = true)
    {
        if (row == null || row.W <= 0 || row.H <= 0)
            return null;

        int w = (int)Math.Max(1, row.W * scale);
        int h = (int)Math.Max(1, row.H * scale);
        int pad = Math.Max(1, (int)(6 * scale));
        w += pad * 2;
        h += pad * 2;

        using var canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(canvas))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            if (withBackdrop)
            {
                using var bg = new SolidBrush(Color.FromArgb(150, 8, 6, 10));
                using var path = RoundedRect(new Rectangle(0, 0, w, h), (int)(6 * scale));
                g.FillPath(bg, path);
            }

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
}