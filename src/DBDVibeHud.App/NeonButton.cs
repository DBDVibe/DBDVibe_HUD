using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

/// <summary>Кнопка Neon: скруглённые углы, тонкая обводка и мягкое свечение при наведении.
/// Контрол обрезан по скруглённому контуру (Region), поэтому фон не выступает за углы.</summary>
public sealed class NeonButton : Button
{
    private bool _hover;
    private bool _down;

    /// <summary>Кнопка рисует себя сама через Paint (иконки форм в редакторе) —
    /// тогда стандартная и наша отрисовка не выполняются.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public bool CustomPaint { get; set; }

    /// <summary>Цвет тонкой рамки кнопки; null — обычная рамка темы (яркая заливка — рамка по заливке).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public Color? BorderColor { get; set; }

    /// <summary>Дополнительная отрисовка поверх кнопки (иконки) внутри скруглённого контура.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public Action<Graphics>? PaintOverlay { get; set; }
    private const int Radius = 6;

    public NeonButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        // NeonButton наследует системный Button: Click генерирует сам Button по StandardClick,
        // ручного OnClick здесь нет — отключать StandardClick нельзя (клик пропадёт совсем).
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
    }



    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }



    // Фон рисуем сами: иначе стандартная заливка Controls заполняет квадрат до скругления.
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (CustomPaint)
        {
            base.OnPaint(e);
            return;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Сначала закрываем площадь родительским фоном — углы остаются прозрачными.
        Theme.FillRectExact(g, Parent?.BackColor ?? Color.FromArgb(20, 20, 28), ClientRectangle);

        int rad = Math.Min(Radius, Math.Min(Width, Height) / 2);
        // Путь строим на 1 px меньше размеров: правый и нижний край вне клипа GDI+,
        // из-за чего дуга нижнего правого угла срезалась (как было у полей и чекбоксов).
        using var path = Rounded(new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), rad);

        Color fill = Enabled ? BackColor : Color.FromArgb(24, 24, 32);
        if (Enabled && _down) fill = ControlPaint.Dark(fill, 0.10f);
        else if (Enabled && _hover) fill = ControlPaint.Light(fill, 0.12f);

        using (var b = new SolidBrush(fill)) g.FillPath(b, path);

        bool bright = BackColor.GetBrightness() > 0.25f;
        // У ярких (красных) кнопок рамку не подсвечиваем — иначе она читается как отдельный контур.
        // Явный BorderColor (кнопки зон) задаёт рамку своего цвета независимо от заливки.
        Color border = BorderColor ?? (bright ? fill : (Enabled ? Color.FromArgb(38, 38, 51) : Color.FromArgb(52, 52, 66)));
        using (var ring = RingPath(Width, Height, rad)) using (var bp = new SolidBrush(border)) g.FillPath(bp, ring);

        // Everything below (glow, text, icon) is clipped to the rounded shape:
        // otherwise the glow pen (2-4 px) painted outside the button silhouette
        // and left accent-red pixels near neighbouring elements.
        var saved = g.Clip;
        g.SetClip(path, CombineMode.Intersect);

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
        TextRenderer.DrawText(g, Text, Font, rect,
            Enabled ? ForeColor : Color.FromArgb(150, 150, 168), flags);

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

        PaintOverlay?.Invoke(g);

        g.Clip = saved;
    }

    public static GraphicsPath RoundPath(int width, int height, int radius) => Rounded(new Rectangle(0, 0, width, height), radius);

    /// <summary>Кольцо толщиной 1 px по контуру: заливается цветом рамки. В отличие от пера
    /// не выходит за контрол и не даёт шва между заливкой и обводкой.</summary>
    public static GraphicsPath RingPath(int width, int height, int radius)
    {
        var outer = Rounded(new Rectangle(0, 0, Math.Max(1, width - 1), Math.Max(1, height - 1)), radius);
        var inner = Rounded(new Rectangle(1, 1, Math.Max(1, width - 3), Math.Max(1, height - 3)),
            Math.Max(1, radius - 1));
        var ring = new GraphicsPath(FillMode.Alternate);
        ring.AddPath(outer, false);
        ring.AddPath(inner, false);
        outer.Dispose();
        inner.Dispose();
        return ring;
    }

    private static GraphicsPath RoundedF(RectangleF r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0) { p.AddRectangle(r); return p; }
        float d = radius * 2f;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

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
