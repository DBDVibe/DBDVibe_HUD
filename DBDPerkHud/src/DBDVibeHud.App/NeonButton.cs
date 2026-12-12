using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

/// <summary>Кнопка Neon: скруглённые углы, тонкая обводка и мягкое свечение при наведении.</summary>
public sealed class NeonButton : Button
{
    private bool _hover;
    private bool _down;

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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        int rad = Math.Min(7, Math.Min(Width, Height) / 2);
        using var path = Rounded(r, rad);

        Color fill = Enabled ? BackColor : Color.FromArgb(30, 30, 38);
        if (Enabled && _down) fill = ControlPaint.Dark(fill, 0.10f);
        else if (Enabled && _hover) fill = ControlPaint.Light(fill, 0.12f);

        using (var b = new SolidBrush(fill)) g.FillPath(b, path);

        Color border = Enabled && BackColor.GetBrightness() > 0.25f
            ? ControlPaint.Light(BackColor, 0.35f)
            : Color.FromArgb(58, 58, 74);
        using (var p = new Pen(border, 1f)) g.DrawPath(p, path);

        if (Enabled && _hover && BackColor.GetBrightness() > 0.3f)
        {
            using var glow = new Pen(Color.FromArgb(70, BackColor), 3f);
            g.DrawPath(glow, path);
        }

        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        flags |= TextAlign == ContentAlignment.MiddleLeft
            ? TextFormatFlags.Left
            : TextFormatFlags.HorizontalCenter;
        var rect = ClientRectangle;
        if (TextAlign == ContentAlignment.MiddleLeft)
            rect = new Rectangle(10, 0, Math.Max(0, Width - 12), Height);

        TextRenderer.DrawText(g, Text, Font, rect,
            Enabled ? ForeColor : Color.FromArgb(120, 120, 135), flags);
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
