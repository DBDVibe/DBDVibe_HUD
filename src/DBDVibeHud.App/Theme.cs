using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DBDVibeHud.App;

/// <summary>
/// Единая палитра, типографика и геометрия интерфейса.
/// Одна точка правды: и главное окно, и редактор, и все контролы берут цвета и шрифты отсюда.
/// </summary>
public static class Theme
{
    // ----- палитра ----------------------------------------------------
    public static readonly Color Bg = Color.FromArgb(0x0A, 0x0A, 0x0F);
    public static readonly Color Card = Color.FromArgb(0x13, 0x13, 0x1B);
    public static readonly Color CardHi = Color.FromArgb(0x18, 0x18, 0x22);
    public static readonly Color InputBg = Color.FromArgb(0x1C, 0x1C, 0x26);
    public static readonly Color Line = Color.FromArgb(0x25, 0x25, 0x31);
    public static readonly Color LineHi = Color.FromArgb(0x36, 0x36, 0x46);
    public static readonly Color Text = Color.FromArgb(0xF2, 0xF2, 0xF7);
    public static readonly Color Dim = Color.FromArgb(0x8E, 0x8E, 0xA4);
    public static readonly Color Faint = Color.FromArgb(0x5E, 0x5E, 0x74);
    public static readonly Color Accent = Color.FromArgb(0xE0, 0x3A, 0x3A);
    public static readonly Color Accent2 = Color.FromArgb(0xFF, 0x5C, 0x58);
    public static readonly Color AccentBg = Color.FromArgb(0x2A, 0x15, 0x18);
    public static readonly Color Ok = Color.FromArgb(0x46, 0xC9, 0x8A);
    public static readonly Color Warn = Color.FromArgb(0xE0, 0xA2, 0x3B);
    public static readonly Color Danger = Color.FromArgb(0xE0, 0x57, 0x4F);
    public static readonly Color Killer = Color.FromArgb(0xD0, 0x8C, 0xFF);
    public static readonly Color Map = Color.FromArgb(0x4B, 0xE1, 0xFF);

    // ----- геометрия --------------------------------------------------
    public const int RadiusCard = 16;
    public const int RadiusControl = 10;
    public const int RadiusSmall = 8;
    public const int Gap = 8;

    /// <summary>Единая шкала отступов: 4 / 8 / 12 / 16 / 24.
    /// Всё в интерфейсе (и главное окно, и редактор) использует только эти шаги.</summary>
    public const int Sp1 = 4;
    public const int Sp2 = 8;
    public const int Sp3 = 12;
    public const int Sp4 = 16;
    public const int Sp5 = 24;

    // ----- типографика ------------------------------------------------
    private static readonly Dictionary<(float Size, FontStyle Style), Font> FontCache = new();
    private static string? _family;

    /// <summary>Семейство шрифта: Segoe UI Variable (Win11), иначе Segoe UI.</summary>
    public static string Family => _family ??= ResolveFamily();

    private static string ResolveFamily()
    {
        try
        {
            using var installed = new InstalledFontCollection();
            foreach (var f in installed.Families)
            {
                if (string.Equals(f.Name, "Segoe UI Variable Text", StringComparison.OrdinalIgnoreCase))
                    return f.Name;
            }
        }
        catch
        {
            // нет доступа к списку шрифтов — уходим на запасной
        }
        return "Segoe UI";
    }

    public static Font F(float size, FontStyle style = FontStyle.Regular)
    {
        var key = (size, style);
        if (FontCache.TryGetValue(key, out var cached))
            return cached;
        var font = new Font(Family, size, style, GraphicsUnit.Point);
        FontCache[key] = font;
        return font;
    }

    public static Font Font => F(9.75f);
    public static Font FontBold => F(9.75f, FontStyle.Bold);
    public static Font Small => F(8.5f);
    public static Font SmallBold => F(8.5f, FontStyle.Bold);
    public static Font Section => F(8f, FontStyle.Bold);
    public static Font H2 => F(11f, FontStyle.Bold);
    public static Font Brand => F(16f, FontStyle.Bold);

    // ----- рисование --------------------------------------------------
    /// <summary>Скруглённый прямоугольник. Вызывать с r=(0,0,W-1,H-1) — тогда края не срезаются.</summary>
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (r.Width <= 0 || r.Height <= 0)
            return path;
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 1f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Кольцо толщиной inset px по контуру: заливка не «вылезает» за форму.</summary>
    public static GraphicsPath Ring(RectangleF r, float radius, float thickness = 1f)
    {
        var ring = new GraphicsPath(FillMode.Alternate);
        using (var outer = Round(r, radius))
            ring.AddPath(outer, false);
        var innerRect = RectangleF.Inflate(r, -thickness, -thickness);
        if (innerRect.Width > 1 && innerRect.Height > 1)
        {
            using var inner = Round(innerRect, Math.Max(1f, radius - thickness));
            ring.AddPath(inner, false);
        }
        return ring;
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    /// <summary>Скруглённая область-регион (для Control.Region). Через Win32
    /// CreateRoundRectRgn — в разы быстрее, чем Region(GraphicsPath) с дугами: этот вызов
    /// идёт на каждом шаге ресайза окна (UiCard.ApplyRegion) и GDI+-путь заметно тормозил.</summary>
    public static Region RoundRegion(Size size, float radius)
    {
        int w = Math.Max(1, size.Width);
        int h = Math.Max(1, size.Height);
        int d = (int)Math.Round(radius * 2f);
        d = Math.Max(1, Math.Min(d, Math.Min(w, h)));
        IntPtr hrgn = CreateRoundRectRgn(0, 0, w + 1, h + 1, d, d);
        try
        {
            return Region.FromHrgn(hrgn);
        }
        finally
        {
            DeleteObject(hrgn);
        }
    }

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0d, 1d);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Color Alpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c);

    /// <summary>Лёгкая примесь белого для hover / чёрного для нажатия.</summary>
    public static Color Hover(Color c) => Mix(c, Color.White, 0.10);
    public static Color Press(Color c) => Mix(c, Color.Black, 0.12);

    /// <summary>Полная заливка прямоугольника без антиалиасинга: GDI+ при SmoothingMode.AntiAlias
    /// недозаливает крайние строку/столбец (граница прямоугольника сглаживается) — остаётся
    /// полупрозрачная кромка со старым содержимым буфера/экрана (цветные линии по краям).</summary>
    public static void FillRectExact(Graphics g, Color color, Rectangle rect)
    {
        var oldMode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        try
        {
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, rect);
        }
        finally
        {
            g.SmoothingMode = oldMode;
        }
    }

    /// <summary>Заливка фона родителя — чтобы скруглённые углы были прозрачными.</summary>
    public static void ClearToParentBg(Graphics g, Control control) =>
        FillRectExact(g, ParentBg(control), control.ClientRectangle);

    public static Color ParentBg(Control control)
    {
        var parent = control.Parent;
        while (parent != null)
        {
            if (parent.BackColor.A == 255 && parent.BackColor != Color.Transparent)
                return parent.BackColor;
            parent = parent.Parent;
        }
        return Bg;
    }
}
