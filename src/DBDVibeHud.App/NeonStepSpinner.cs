using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>Компактный спиннер ▲/▼ для числовых полей: треугольники рисуются Graphics,
/// а не шрифтом (глифы ▲/▼ в мелком кегле выглядят как артефакты).</summary>
internal sealed class NeonStepSpinner : Control
{
    private int _hot; // 0 — ничего, 1 — верх, 2 — низ

    public event EventHandler? Up;
    public event EventHandler? Down;

    public NeonStepSpinner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Width = 16;
        Cursor = Cursors.Hand;
        TabStop = false;
        BackColor = Color.FromArgb(26, 26, 36);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);

        int half = Height / 2;
        DrawCell(g, new Rectangle(0, 0, Width, half), up: true, hot: _hot == 1);
        DrawCell(g, new Rectangle(0, half, Width, Height - half), up: false, hot: _hot == 2);

        using var sep = new Pen(Color.FromArgb(58, 58, 74));
        g.DrawLine(sep, 0, half, Width, half);
    }

    private void DrawCell(Graphics g, Rectangle r, bool up, bool hot)
    {
        if (hot)
        {
            using var hover = new SolidBrush(Color.FromArgb(38, 38, 52));
            g.FillRectangle(hover, r);
        }

        int cx = r.X + r.Width / 2;
        int cy = r.Y + r.Height / 2;
        // Треугольник с зазором до разделителя, чтобы ▲ и ▼ не сливались в ромб.
        int s = Math.Max(2, Math.Min(3, r.Width / 2 - 2));
        int v = Math.Max(2, Math.Min(3, r.Height / 2 - 2));
        Point[] pts = up
            ? new[] { new Point(cx - s, cy + v), new Point(cx + s, cy + v), new Point(cx, cy - v) }
            : new[] { new Point(cx - s, cy - v), new Point(cx + s, cy - v), new Point(cx, cy + v) };

        using var fill = new SolidBrush(hot ? Color.White : Color.FromArgb(190, 190, 205));
        g.FillPolygon(fill, pts);
    }

    private int Zone(int y) => y < Height / 2 ? 1 : 2;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int z = Zone(e.Y);
        if (z != _hot)
        {
            _hot = z;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hot = 0;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _hot = Zone(e.Y);
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (Zone(e.Y) == 1) Up?.Invoke(this, EventArgs.Empty);
            else Down?.Invoke(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }
}
