using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

/// <summary>Чекбокс Neon: квадрат со скруглением, заливка акцентом и галочка.</summary>
public sealed class NeonCheckBox : CheckBox
{
    private bool _hover;

    public NeonCheckBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var s = base.GetPreferredSize(proposedSize);
        s.Width += 12; // текст начинается правее стандартной галочки
        return s;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);

        const int box = 16;
        int y = Math.Max(0, (Height - box) / 2);
        var r = new Rectangle(0, y, box, box);

        Color fill = Checked ? Color.FromArgb(226, 59, 59) : Color.FromArgb(26, 26, 36);
        Color border = Checked ? Color.FromArgb(255, 107, 107) : Color.FromArgb(70, 70, 90);
        using var path = NeonButton.RoundPath(box, box, 4);
        using var ring = NeonButton.RingPath(box, box, 4);
        var saved = g.Save();
        g.TranslateTransform(r.X, r.Y);
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        using (var p = new SolidBrush(border)) g.FillPath(p, ring);
        if (Checked)
        {
            using var pen = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(pen, new[]
            {
                new PointF(4f, 8.5f),
                new PointF(6.8f, 11.3f),
                new PointF(12f, 5.6f),
            });
        }
        g.Restore(saved);

        const int textX = box + 9;
        TextRenderer.DrawText(g, Text, Font,
            new Rectangle(textX, 0, Math.Max(0, Width - textX), Height),
            Enabled ? ForeColor : Color.FromArgb(120, 120, 135),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
