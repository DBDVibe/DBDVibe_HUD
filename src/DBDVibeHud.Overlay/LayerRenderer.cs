using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DBDVibeHud.Overlay;

/// <summary>Данные одной строки панели: портрет + перки (+ опционально ники, предмет, аддоны, подношение).</summary>
public sealed record PanelRow(
    byte[]? PortraitBgra,
    int PortraitW,
    int PortraitH,
    IReadOnlyList<byte[]?> PerkIcons,
    int PerkSize,
    string? Nickname = null,
    string? CharacterName = null,
    byte[]? ItemIcon = null,
    IReadOnlyList<byte[]?>? AddonIcons = null,
    byte[]? OfferingIcon = null);

/// <summary>Результат рендера панели: пиксели BGRA + позиция на экране.</summary>
public sealed record OverlayFrame(byte[] Bgra, int Width, int Height, int X, int Y);

/// <summary>
/// Собирает из снимка панель и рисует её в 32bpp PARGB (премультиплицированная альфа),
/// затем отдаёт BGRA-пиксели для UpdateLayeredWindow. Работает в потоке оверлея/вызова.
/// </summary>
public static class LayerRenderer
{
    public const int DefaultRowHeight = 64;
    public const int DefaultPortraitSize = 44;
    public const int DefaultPerkSize = 30;
    public const int DefaultPadding = 8;

    public sealed record PanelStyle(
        float Opacity = 1f,
        float Scale = 1f,
        int Padding = DefaultPadding,
        int RowGap = 4,
        bool ShowPortraits = true,
        Color Background = default)
    {
        public Color BackgroundColor = Background == default ? Color.FromArgb(150, 12, 9, 10) : Background;
    }

    /// <summary>
    /// Собирает панель из строк. Возвращает BGRA-пиксели и координаты на экране
    /// (обрезка до bbox контента). Если строк нет — возвращает null.
    /// </summary>
    public static OverlayFrame? Render(IReadOnlyList<PanelRow> rows, int screenX, int screenY, PanelStyle style)
    {
        if (rows.Count == 0)
            return null;

        int pad = (int)(style.Padding * style.Scale);
        int rowGap = (int)(style.RowGap * style.Scale);
        bool withPortraits = style.ShowPortraits && rows.Any(r => r.PortraitBgra != null);
        int portraitSize = (int)(DefaultPortraitSize * style.Scale);
        int perkSize = (int)(DefaultPerkSize * style.Scale);
        int smallIcon = (int)(24 * style.Scale);      // предмет/аддоны/подношение
        int nameWidth = (int)(130 * style.Scale);     // место под ник/имя
        int fontPx = Math.Max(9, (int)(12 * style.Scale));

        // Ширина строки: портрет + имена + перки + предмет/аддоны/подношение.
        int contentW = 0, contentH = 0;
        foreach (var r in rows)
        {
            bool hasNames = !string.IsNullOrEmpty(r.Nickname) || !string.IsNullOrEmpty(r.CharacterName);
            int w = 0;
            if (withPortraits) w += portraitSize + 6;
            if (hasNames) w += nameWidth + 6;
            w += r.PerkIcons.Count * (perkSize + 4);
            // Строгий порядок: подношение → предмет → 2 аддона.
            if (r.OfferingIcon != null) w += smallIcon + 4;
            if (r.ItemIcon != null || (r.AddonIcons is { Count: > 0 })) w += (1 + (r.AddonIcons?.Count ?? 0)) * (smallIcon + 4) + 6;
            contentW = Math.Max(contentW, w);
            int rowH = Math.Max(withPortraits ? portraitSize : perkSize, portraitSize);
            if (hasNames) rowH = Math.Max(rowH, portraitSize);
            contentH += rowH + rowGap;
        }
        contentH -= rowGap;
        int wFull = contentW + pad * 2;
        int hFull = contentH + pad * 2;
        if (wFull <= 0 || hFull <= 0)
            return null;

        using var bmp = new Bitmap(wFull, hFull, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            using var bg = new SolidBrush(style.BackgroundColor);
            using var path = RoundedRect(new Rectangle(0, 0, wFull, hFull), (int)(8 * style.Scale));
            g.FillPath(bg, path);

            int y = pad;
            foreach (var r in rows)
            {
                int rowH = Math.Max(withPortraits ? portraitSize : perkSize, portraitSize);
                bool hasNames = !string.IsNullOrEmpty(r.Nickname) || !string.IsNullOrEmpty(r.CharacterName);
                if (hasNames) rowH = Math.Max(rowH, portraitSize);
                int x = pad;

                if (withPortraits && r.PortraitBgra != null)
                {
                    var bmpSrc = ByteArrayToBitmap(r.PortraitBgra, r.PortraitW, r.PortraitH);
                    if (bmpSrc != null)
                    {
                        using (bmpSrc)
                        using (var imgAttr = new ImageAttributes())
                        {
                            imgAttr.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(bmpSrc, new Rectangle(x, y, portraitSize, portraitSize),
                                0, 0, r.PortraitW, r.PortraitH, GraphicsUnit.Pixel, imgAttr);
                        }
                        x += portraitSize + 6;
                    }
                }

                // Ник поверх имени (по вертикали), курсор в одну строку.
                if (hasNames)
                {
                    int ty = y + 10;
                    using var nf = new Font("Segoe UI", fontPx, FontStyle.Bold);
                    using var cf = new Font("Segoe UI", Math.Max(8, fontPx - 2));
                    using var nbr = new SolidBrush(Color.FromArgb(230, 255, 255, 255));
                    using var cbr = new SolidBrush(Color.FromArgb(180, 200, 210, 220));
                    if (!string.IsNullOrEmpty(r.Nickname))
                        g.DrawString(r.Nickname, nf, nbr, x, ty, StringFormat.GenericDefault);
                    if (!string.IsNullOrEmpty(r.CharacterName))
                        g.DrawString(r.CharacterName, cf, cbr, x, ty + fontPx + 2, StringFormat.GenericDefault);
                    x += nameWidth + 6;
                }

                foreach (var icon in r.PerkIcons)
                {
                    if (icon != null)
                    {
                        var bmpSrc = ByteArrayToBitmap(icon, r.PerkSize, r.PerkSize);
                        if (bmpSrc != null)
                        {
                            using (bmpSrc)
                            using (var imgAttr = new ImageAttributes())
                            {
                                imgAttr.SetWrapMode(WrapMode.TileFlipXY);
                                g.DrawImage(bmpSrc, new Rectangle(x, y, perkSize, perkSize),
                                    0, 0, r.PerkSize, r.PerkSize, GraphicsUnit.Pixel, imgAttr);
                            }
                        }
                    }
                    x += perkSize + 4;
                }

                // Строгий порядок: подношение → предмет → 2 аддона.
                if (r.OfferingIcon != null)
                {
                    DrawCell(g, x, y, smallIcon, r.OfferingIcon);
                    x += smallIcon + 4;
                }

                if (r.ItemIcon != null || (r.AddonIcons is { Count: > 0 }))
                {
                    x += 6;
                    DrawCell(g, x, y, smallIcon, r.ItemIcon);
                    x += smallIcon + 4;
                    if (r.AddonIcons != null)
                    {
                        foreach (var a in r.AddonIcons)
                        {
                            DrawCell(g, x, y, smallIcon, a);
                            x += smallIcon + 4;
                        }
                    }
                }

                y += rowH + rowGap;
            }
        }

        // Конвертируем в BGRA-байты для UpdateLayeredWindow.
        var outBmp = new Bitmap(wFull, hFull, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(bmp, 0, 0);
        }
        var data = outBmp.LockBits(new Rectangle(0, 0, wFull, hFull),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] pixels = new byte[stride * hFull];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return new OverlayFrame(pixels, stride / 4, hFull, screenX, screenY);
        }
        finally
        {
            outBmp.UnlockBits(data);
        }
    }

    /// <summary>Рисует иконку либо пустой слот (тёмная рамка) для предмета/аддона/подношения.</summary>
    private static void DrawCell(Graphics g, int x, int y, int size, byte[]? icon)
    {
        if (icon != null)
        {
            var bmpSrc = ByteArrayToBitmap(icon, size, size);
            if (bmpSrc != null)
            {
                using (bmpSrc)
                using (var imgAttr = new ImageAttributes())
                {
                    imgAttr.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(bmpSrc, new Rectangle(x, y, size, size), 0, 0, size, size, GraphicsUnit.Pixel, imgAttr);
                }
                return;
            }
        }
        // Пустой слот: тёмный прямоугольник с тонкой рамкой.
        using var emptyBg = new SolidBrush(Color.FromArgb(90, 0, 0, 0));
        using var emptyBorder = new Pen(Color.FromArgb(120, 255, 255, 255), 1);
        g.FillRectangle(emptyBg, x, y, size, size);
        g.DrawRectangle(emptyBorder, x, y, size, size);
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