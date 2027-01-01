using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

/// <summary>Полностью нарисованный выпадающий список Neon (закрытое поле + тёмное меню).</summary>
public class NeonCombo : Control
{
    private int _selectedIndex = -1;
    private bool _hover;
    private bool _open;

    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public List<object> Items { get; } = new();
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ComboBoxStyle DropDownStyle { get; set; } = ComboBoxStyle.DropDownList;
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public FlatStyle FlatStyle { get; set; } = FlatStyle.Flat;
    public event EventHandler? SelectedIndexChanged;

    public NeonCombo()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        BackColor = Color.FromArgb(26, 26, 36);
        ForeColor = Color.FromArgb(243, 243, 247);
        Font = new Font("Segoe UI", 9f);
        Height = 28;
    }

    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int v = Items.Count == 0 ? -1 : Math.Clamp(value, -1, Items.Count - 1);
            if (v == _selectedIndex) return;
            _selectedIndex = v;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem
    {
        get => _selectedIndex >= 0 && _selectedIndex < Items.Count ? Items[_selectedIndex] : null;
        set
        {
            int idx = value == null ? -1 : Items.IndexOf(value);
            SelectedIndex = idx;
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        ShowMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Down or Keys.Up)
        {
            int delta = e.KeyCode == Keys.Down ? 1 : -1;
            if (Items.Count > 0)
                SelectedIndex = Math.Clamp(SelectedIndex + delta, 0, Items.Count - 1);
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            ShowMenu();
            e.Handled = true;
        }
    }

    private void ShowMenu()
    {
        if (_open || Items.Count == 0) return;
        _open = true;
        var menu = new ContextMenuStrip
        {
            BackColor = Color.FromArgb(20, 20, 28),
            ForeColor = ForeColor,
            ShowImageMargin = false,
            Font = Font,
            Renderer = new ToolStripProfessionalRenderer(new NeonMenuColors()),
        };
        for (int i = 0; i < Items.Count; i++)
        {
            int idx = i;
            var it = new ToolStripMenuItem(Items[i]?.ToString() ?? "")
            {
                ForeColor = ForeColor,
                BackColor = Color.FromArgb(20, 20, 28),
                Padding = new Padding(6, 4, 6, 4),
            };
            it.Click += (_, _) => SelectedIndex = idx;
            menu.Items.Add(it);
        }
        menu.Closed += (_, _) => { _open = false; Invalidate(); };
        menu.Show(this, new Point(0, Height + 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        int rad = Math.Min(7, Math.Min(Width, Height) / 2);
        using var path = NeonButton.RoundPath(Width, Height, rad);
        using var ring = NeonButton.RingPath(Width, Height, rad);
        Color fill = _hover ? Color.FromArgb(32, 32, 44) : BackColor;
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        Color border = Focused ? Color.FromArgb(226, 59, 59) : Color.FromArgb(58, 58, 74);
        using (var p = new SolidBrush(border)) g.FillPath(p, ring);

        string text = SelectedItem?.ToString() ?? "";
        var textRect = new Rectangle(10, 0, Math.Max(0, Width - 34), Height);
        TextRenderer.DrawText(g, text, Font, textRect, ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        var arrowRect = new Rectangle(Math.Max(0, Width - 24), 0, 18, Height);
        TextRenderer.DrawText(g, "▾", Font, arrowRect, Color.FromArgb(180, 180, 196),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private sealed class NeonMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.FromArgb(20, 20, 28);
        public override Color MenuItemSelected => Color.FromArgb(226, 59, 59);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(226, 59, 59);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(226, 59, 59);
        public override Color MenuItemBorder => Color.FromArgb(226, 59, 59);
        public override Color ImageMarginGradientBegin => Color.FromArgb(20, 20, 28);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(20, 20, 28);
        public override Color ImageMarginGradientEnd => Color.FromArgb(20, 20, 28);
    }
}
