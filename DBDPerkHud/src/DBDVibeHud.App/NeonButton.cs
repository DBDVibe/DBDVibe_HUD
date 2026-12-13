using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

/// <summary>Кнопка Neon: скруглённые углы, тонкая обводка и мягкое свечение при наведении.
/// Контрол обрезан по скруглённому контуру (Region), поэтому фон не выступает за углы.</summary>
public sealed class NeonButton : Button
{
    private bool _hover;
    private bool _down;
    private const int Radius = 4;

    public NeonButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateRegion();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateRegion();
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0)
            return;
        var old = Region;
        Region = new Region(Rounded(new Rectangle(0, 0, Width, Height), Math.Min(Radius, Math.Min(Width, Height) / 2)));
        old?.Dispose();
    }

    // Фон рисуем сами: иначе стандартная заливка Controls заполняет квадрат до скругления.
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Сначала закрываем площадь родительским фоном — углы остаются прозрачными.
        using (var back = new SolidBrush(Parent?.BackColor ?? Color.FromArgb(20, 20, 28)))
            g.FillRectangle(back, ClientRectangle);

        var r = new Rectangle(0, 0, Width, Height);
        using var path = Rounded(r, Math.Min(Radius, Math.Min(Width, Height) / 2));

        Color fill = Enabled ? BackColor : Color.FromArgb(30, 30, 38);
        if (Enabled && _down) fill = ControlPaint.Dark(fill, 0.10f);
        else if (Enabled && _hover) fill = ControlPaint.Light(fill, 0.12f);

        using (var b = new SolidBrush(fill)) g.FillPath(b, path);

        bool bright = BackColor.GetBrightness() > 0.25f;
        Color border = bright ? ControlPaint.Light(BackColor, 0.18f) : Color.FromArgb(38, 38, 51);
        using (var p = new Pen(border, 1f)) g.DrawPath(p, path);

        if (Enabled && _hover && bright)
        {
            // Мягкое свечение: несколько полупрозрачных контуров вокруг кнопки.
            for (int i = 1; i <= 3; i++)
            {
                using var glow = new Pen(Color.FromArgb(26 / i, BackColor), 1f + i);
                g.DrawPath(glow, path);
            }
        }

        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        flags |= TextAlign == ContentAlignment.MiddleLeft
            ? TextFormatFlags.Left
            : TextFormatFlags.HorizontalCenter;
        var rect = ClientRectangle;
        if (TextAlign == ContentAlignment.MiddleLeft)
            rect = new Rectangle(10, 0, Math.Max(0, Width - 12), Height);

        // Текст и внешние Paint-обработчики (иконки) рисуем внутри скругления.
        var saved = g.Clip;
        g.SetClip(path, CombineMode.Intersect);
        TextRenderer.DrawText(g, Text, Font, rect,
            Enabled ? ForeColor : Color.FromArgb(120, 120, 135), flags);

        // Цветная эмодзи-картинка кнопки (монохромные глифы в WinForms выглядят бледно).
        if (Image != null && string.IsNullOrEmpty(Text))
        {
            int side = Math.Min(Image.Width, Math.Min(Width, Height) - 8);
            side = Math.Max(8, side);
            var target = new Rectangle((Width - side) / 2, (Height - side) / 2, side, side);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(Image, target);
        }

        base.OnPaint(e);
        g.Clip = saved;
    }

    public static GraphicsPath RoundPath(int width, int height, int radius) => Rounded(new Rectangle(0, 0, width, height), radius);

    public static Region RoundRegion(int width, int height, int radius) => new(Rounded(new Rectangle(0, 0, width, height), radius));

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0) { p.AddRectangle(r); return p; }
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
