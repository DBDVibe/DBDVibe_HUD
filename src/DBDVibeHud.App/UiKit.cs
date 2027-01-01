using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

public enum UiKind
{
    Primary,
    Secondary,
    Ghost,
    Danger,
}

/// <summary>Кнопка в стиле приложения: скруглённая, с мягким hover и кольцом фокуса.</summary>
public sealed class UiButton : Control
{
    private bool _hover;
    private bool _down;

    public UiButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // StandardClick ВКЛЮЧЁН по умолчанию: система сама вызывала бы OnClick при WM_LBUTTONUP,
        // и вместе с ручным OnClick в OnMouseUp кнопка давала ДВА события Click на один физический
        // клик (второй «застревает» и срабатывал после закрытия модального ShowDialog — двойное
        // открытие координатора/двойной сброс). Отключаем системный клик — остаётся только наш.
        SetStyle(ControlStyles.StandardClick, false);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.Font;
        Height = 40;
        Radius = Theme.RadiusSmall;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public UiKind Kind { get; set; } = UiKind.Secondary;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LeftAlign { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Image? Icon { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int IconSize { get; set; } = 18;

    /// <summary>Центрировать одиночный текстовый значок (например «▶») точно по центру кнопки
    /// по его реальной метрике — обычный DrawText с VerticalCenter задирает фигуру вверх-влево.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CenterGlyph { get; set; }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        // _down сбрасываем только если кнопку действительно покинули.
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _down = true;
            Focus();
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool wasDown = _down;
        _down = false;
        Invalidate();
        base.OnMouseUp(e);

        // Control не поднимает Click сам (нет StandardClick) — делаем явно.
        // Попадание считаем по сетке координат клика, а не по HitTest/Bounds контрола.
        bool inside = e.X >= 0 && e.Y >= 0 && e.X < Width && e.Y < Height;
        if (wasDown && e.Button == MouseButtons.Left && inside && Enabled)
            OnClick(EventArgs.Empty);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            if (Enabled)
                OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);

        var rect = new RectangleF(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

        Color fill, border, text;
        switch (Kind)
        {
            case UiKind.Primary:
                fill = _down ? Theme.Press(Theme.Accent) : _hover ? Theme.Hover(Theme.Accent) : Theme.Accent;
                border = Color.Transparent;
                text = Color.White;
                break;
            case UiKind.Danger:
                fill = _down ? Theme.Alpha(Theme.Danger, 44) : _hover ? Theme.Alpha(Theme.Danger, 26) : Color.Transparent;
                border = Color.Transparent;
                text = Theme.Danger;
                break;
            case UiKind.Ghost:
                fill = _down ? Theme.Alpha(Color.White, 16) : _hover ? Theme.Alpha(Color.White, 9) : Color.Transparent;
                border = Color.Transparent;
                text = Theme.Dim;
                break;
            default: // Secondary
                fill = _down ? Theme.Press(Theme.InputBg) : _hover ? Theme.Hover(Theme.InputBg) : Theme.InputBg;
                border = _hover ? Theme.LineHi : Theme.Line;
                text = Theme.Text;
                break;
        }

        if (!Enabled)
        {
            fill = Theme.Alpha(fill, Math.Min((int)fill.A, 120));
            text = Theme.Faint;
            border = Theme.Line;
        }

        using (var path = Theme.Round(rect, Radius))
        {
            if (fill.A > 0)
                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
        }

        if (border.A > 0)
        {
            using var ring = Theme.Ring(rect, Radius);
            using var brush = new SolidBrush(border);
            g.FillPath(brush, ring);
        }

        if (Focused && Enabled)
        {
            var focusRect = RectangleF.Inflate(rect, -2f, -2f);
            using var ring = Theme.Ring(focusRect, Math.Max(2f, Radius - 2f), 1f);
            using var brush = new SolidBrush(Theme.Alpha(Theme.Text, 70));
            g.FillPath(brush, ring);
        }

        int padding = LeftAlign ? 16 : 0;
        int iconW = Icon != null ? IconSize + 10 : 0;
        var textRect = LeftAlign
            ? new Rectangle(padding + iconW, 0, Math.Max(0, Width - padding - iconW - 12), Height)
            : new Rectangle(padding, 0, Math.Max(0, Width - padding * 2), Height);

        if (Icon != null)
        {
            // Кнопка только с иконкой (текст пуст) — иконка ровно по центру.
            int textW = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font).Width + 10;
            int x = LeftAlign ? padding : (Width - IconSize - textW) / 2;
            int y = (Height - IconSize) / 2;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(Icon, new Rectangle(x, y, IconSize, IconSize));
        }

        if (CenterGlyph && !string.IsNullOrEmpty(Text) && Icon == null)
        {
            // Одиночный значок («▶»): центрируем по его фактическим размерам без паддингов,
            // иначе обычный DrawText (VerticalCenter) поднимает фигуру вверх и смещает влево.
            var sz = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Text, Font,
                new Point((Width - sz.Width) / 2, (Height - sz.Height) / 2), text,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        else
        {
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            flags |= LeftAlign ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g, Text, Font, textRect, text, flags);
        }
    }
}

/// <summary>Вид кнопки-подсказки: «?» (справка) или предупреждающий треугольник (запрет/блокировка).</summary>
public enum UiInfoKind
{
    Question,
    Warning,
}

/// <summary>
/// Компактная круглая кнопка «?» — по НАЖАТИЮ показывает подробную подсказку (Info)
/// у кнопки. Текст всплывает рядом и висит долго (пока не уведёте мышь/не пройдёт время),
/// в отличие от обычного hover-тултипа. С видом Warning рисуется красный треугольник.
/// </summary>
public sealed class UiInfo : Control
{
    private bool _hover;
    private UiInfoKind _kind = UiInfoKind.Question;
    private readonly ToolTip _clickTip = new()
    {
        ShowAlways = true,
        InitialDelay = 0,
        AutoPopDelay = 60000,
        ReshowDelay = 0,
        UseAnimation = true,
        UseFading = true,
    };

    public UiInfo()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Help;
        Font = Theme.SmallBold;
        Width = 22;
        Height = 22;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Info { get; set; }

    /// <summary>Вид кнопки: «?» (справка) или предупреждающий треугольник (поле заблокировано).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public UiInfoKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value)
                return;
            _kind = value;
            Cursor = _kind == UiInfoKind.Warning ? Cursors.Hand : Cursors.Help;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    /// <summary>Клик по «?»/треугольнику — подробная подсказка рядом с кнопкой (долго висит).</summary>
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(Info))
        {
            _clickTip.Show(Info, this, 26, 0, 60000);
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);
        var rect = new RectangleF(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        float radius = Math.Min(Width, Height) / 2f;
        if (_kind == UiInfoKind.Warning)
        {
            // Значок предупреждения — эмодзи-картинка (Resources/Emoji/warning.png), как остальные
            // иконки приложения; при наведении — лёгкая подложка.
            if (_hover)
            {
                using var path = Theme.Round(rect, radius);
                using var brush = new SolidBrush(Theme.Alpha(Theme.Danger, 34));
                g.FillPath(brush, path);
            }
            var emoji = Emoji.Get("warning", Math.Max(12, Math.Min(Width, Height)));
            if (emoji != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(emoji, (Width - emoji.Width) / 2, (Height - emoji.Height) / 2, emoji.Width, emoji.Height);
            }
            else
            {
                TextRenderer.DrawText(g, "⚠", Theme.SmallBold, Rectangle.Round(rect), Theme.Danger,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            return;
        }

        using (var path = Theme.Round(rect, radius))
        using (var brush = new SolidBrush(_hover ? Theme.Hover(Theme.InputBg) : Theme.InputBg))
            g.FillPath(brush, path);
        using (var ring = Theme.Ring(rect, radius))
        using (var brush = new SolidBrush(Theme.LineHi))
            g.FillPath(brush, ring);
        // «?» — точно по центру кружка по фактической метрике (без смещения влево от DrawText).
        var qSize = TextRenderer.MeasureText(g, "?", Theme.SmallBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "?", Theme.SmallBold,
            new Point((Width - qSize.Width) / 2, (Height - qSize.Height) / 2), Theme.Dim,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Переключатель в виде дорожки с бегунком. Весь ряд кликабелен, текст слева.</summary>
public sealed class UiSwitch : Control
{
    private bool _checked;
    private bool _hover;
    private float _pos; // 0 — выкл, 1 — вкл
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };

    public UiSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // Переключение делаем сами в OnMouseUp (системный Click не нужен).
        SetStyle(ControlStyles.StandardClick, false);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.Font;
        Height = 34;
        _anim.Tick += (_, _) =>
        {
            float target = _checked ? 1f : 0f;
            float delta = target - _pos;
            if (Math.Abs(delta) <= 0.08f)
            {
                _pos = target;
                _anim.Stop();
            }
            else
            {
                _pos += delta * 0.35f;
            }
            Invalidate();
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
                return;
            _checked = value;
            _anim.Stop();
            _anim.Start();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Установить состояние без уведомления слушателей (инициализация).</summary>
    public void SetCheckedSilent(bool value)
    {
        _checked = value;
        _pos = value ? 1f : 0f;
        Invalidate();
    }

    public event EventHandler? CheckedChanged;

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.X >= 0 && e.X <= Width && e.Y >= 0 && e.Y <= Height)
        {
            Focus();
            Checked = !Checked;
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            Checked = !Checked;
        }
        base.OnKeyDown(e);
    }

    /// <summary>Клик мышью так же переключает состояние, вызывая CheckedChanged.</summary>
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);

        const int trackW = 42;
        const int trackH = 24;
        var track = new Rectangle(Width - trackW - 5, (Height - trackH) / 2, trackW, trackH);

        // Подложка строки под курсором.
        if (_hover)
        {
            using var bg = new SolidBrush(Theme.Alpha(Color.White, 7));
            using var path = Theme.Round(new RectangleF(0, 1, Width - 1, Height - 3), Theme.RadiusSmall);
            g.FillPath(bg, path);
        }

        var textRect = new Rectangle(0, 0, Math.Max(0, track.Left - 12), Height);
        TextRenderer.DrawText(g, Text, Font, textRect,
            _checked ? Theme.Text : Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis);

        Color trackColor = Color.FromArgb(0x2C, 0x2C, 0x3A);
        var target = Theme.Mix(trackColor, Theme.Accent, _pos);
        using (var path = Theme.Round(new RectangleF(track.X, track.Y, track.Width - 1, track.Height - 1), track.Height / 2f))
        {
            using (var brush = new SolidBrush(target))
                g.FillPath(brush, path);
            using var ring = Theme.Ring(new RectangleF(track.X, track.Y, track.Width - 1, track.Height - 1), track.Height / 2f);
            using var brush2 = new SolidBrush(Theme.Alpha(Theme.Mix(Theme.Line, Theme.Accent2, _pos * 0.6f), 220));
            g.FillPath(brush2, ring);
        }

        int knob = 18;
        int travel = track.Width - knob - 6;
        int kx = track.X + 3 + (int)Math.Round(travel * _pos);
        int ky = track.Y + (track.Height - knob) / 2;
        using (var brush = new SolidBrush(Theme.Mix(Color.FromArgb(0x8A, 0x8A, 0x9E), Color.White, _pos)))
            g.FillEllipse(brush, kx, ky, knob, knob);

        if (Focused)
        {
            using var ring = Theme.Ring(new RectangleF(0, 1, Width - 1, Height - 3), Theme.RadiusSmall, 1f);
            using var brush = new SolidBrush(Theme.Alpha(Theme.Text, 60));
            g.FillPath(brush, ring);
        }
    }
}

/// <summary>Сегментированный переключатель: выбранный пункт подсвечивается «таблеткой».</summary>
public sealed class UiSegmented : Control
{
    private string[] _items = Array.Empty<string>();
    private int _selected;
    private float _pos;
    private int _hover = -1;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private readonly ToolTip _tips = new() { ShowAlways = true };

    public UiSegmented()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // Клик обрабатываем сами в OnMouseUp; системный StandardClick не нужен (событие Click
        // никто не подписывает, но оно дублировало бы выбор при стандартной генерации).
        SetStyle(ControlStyles.StandardClick, false);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.Font;
        Height = 40;
        _anim.Tick += (_, _) =>
        {
            float delta = _selected - _pos;
            if (Math.Abs(delta) <= 0.04f)
            {
                _pos = _selected;
                _anim.Stop();
            }
            else
            {
                _pos += delta * 0.3f;
            }
            Invalidate();
        };
    }

    public void SetItems(params string[] items)
    {
        _items = items ?? Array.Empty<string>();
        _pos = _selected;
        Invalidate();
    }

    public int Count => _items.Length;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int clamped = Math.Clamp(value, 0, Math.Max(0, _items.Length - 1));
            if (_selected == clamped)
                return;
            _selected = clamped;
            _anim.Stop();
            _anim.Start();
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Установить выбор без события (инициализация).</summary>
    public void SetSelectedSilent(int index)
    {
        _selected = Math.Clamp(index, 0, Math.Max(0, _items.Length - 1));
        _pos = _selected;
        Invalidate();
    }

    public void SetTip(int index, string text)
    {
        if (index >= 0 && index < _items.Length)
            _tips.SetToolTip(this, text);
    }

    public event EventHandler? SelectionChanged;

    private int IndexAt(int x)
    {
        if (_items.Length == 0)
            return -1;
        int w = Math.Max(1, Width - 6);
        int i = (int)Math.Floor((x - 3) * (double)_items.Length / w);
        return Math.Clamp(i, 0, _items.Length - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexAt(e.X);
        if (i != _hover)
        {
            _hover = i;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.X >= 0 && e.Y >= 0 && e.X < Width && e.Y < Height)
        {
            Focus();
            int i = IndexAt(e.X);
            if (i >= 0)
                SelectedIndex = i;
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left)
        {
            SelectedIndex = Math.Max(0, _selected - 1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Right)
        {
            SelectedIndex = Math.Min(_items.Length - 1, _selected + 1);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);

        if (_items.Length == 0)
            return;

        var rect = new RectangleF(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using (var path = Theme.Round(rect, Theme.RadiusControl))
        using (var brush = new SolidBrush(Theme.InputBg))
            g.FillPath(brush, path);
        using (var ring = Theme.Ring(rect, Theme.RadiusControl))
        using (var brush = new SolidBrush(Focused ? Theme.LineHi : Theme.Line))
            g.FillPath(brush, ring);

        float segW = (rect.Width - 6f) / _items.Length;
        float pillX = 3f + segW * _pos;

        var pill = new RectangleF(pillX, 3f, segW, rect.Height - 6f);
        using (var path = Theme.Round(pill, Theme.RadiusSmall))
        using (var brush = new SolidBrush(Theme.Accent))
            g.FillPath(brush, path);

        for (int i = 0; i < _items.Length; i++)
        {
            var cell = new RectangleF(3f + segW * i, 0, segW, rect.Height);
            bool active = i == _selected;
            bool hot = i == _hover && !active;
            var color = active ? Color.White : hot ? Theme.Text : Theme.Dim;
            var font = active ? Theme.FontBold : Theme.Font;
            TextRenderer.DrawText(g, _items[i], font,
                Rectangle.Round(cell), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        if (Focused)
        {
            using var ring = Theme.Ring(RectangleF.Inflate(rect, -2f, -2f), Math.Max(2f, Theme.RadiusControl - 2f), 1f);
            using var brush = new SolidBrush(Theme.Alpha(Theme.Text, 70));
            g.FillPath(brush, ring);
        }
    }
}

/// <summary>Числовой шаг: значение и стрелки ↑/↓ в одном скруглённом поле.</summary>
public sealed class UiStepper : Control
{
    private int _value;
    private int _hot; // 0 — нет, 1 — вверх, 2 — вниз

    public UiStepper()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // Значение меняем сами в OnMouseUp (системный Click не нужен, чтобы не задваивать).
        SetStyle(ControlStyles.StandardClick, false);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.Font;
        Height = 40;
        Width = 120;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get; set; } = 1000;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Increment { get; set; } = 1;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Suffix { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, Minimum, Maximum);
            if (clamped == _value)
                return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetValueSilent(int value)
    {
        _value = Math.Clamp(value, Minimum, Maximum);
        Invalidate();
    }

    public event EventHandler? ValueChanged;

    private const int ArrowW = 34;

    private Rectangle UpRect => new(Width - ArrowW, 4, ArrowW - 6, (Height - 8) / 2);
    private Rectangle DownRect => new(Width - ArrowW, 4 + (Height - 8) / 2, ArrowW - 6, (Height - 8) / 2);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int hot = UpRect.Contains(e.Location) ? 1 : DownRect.Contains(e.Location) ? 2 : 0;
        if (hot != _hot)
        {
            _hot = hot;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hot = 0; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            if (UpRect.Contains(e.Location))
                Value += Math.Max(1, Increment);
            else if (DownRect.Contains(e.Location))
                Value -= Math.Max(1, Increment);
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Value += e.Delta > 0 ? Math.Max(1, Increment) : -Math.Max(1, Increment);
        base.OnMouseWheel(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up)
        {
            Value += Math.Max(1, Increment);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            Value -= Math.Max(1, Increment);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);

        var rect = new RectangleF(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using (var path = Theme.Round(rect, Theme.RadiusControl))
        using (var brush = new SolidBrush(Theme.InputBg))
            g.FillPath(brush, path);
        using (var ring = Theme.Ring(rect, Theme.RadiusControl))
        using (var brush = new SolidBrush(Focused ? Theme.Accent : Theme.Line))
            g.FillPath(brush, ring);

        var textRect = new Rectangle(14, 0, Math.Max(0, Width - ArrowW - 18), Height);
        string text = _value + (string.IsNullOrEmpty(Suffix) ? "" : " " + Suffix);
        TextRenderer.DrawText(g, text, Theme.Font, textRect, Enabled ? Theme.Text : Theme.Faint,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        DrawArrow(g, UpRect, up: true, hot: _hot == 1, enabled: Enabled);
        DrawArrow(g, DownRect, up: false, hot: _hot == 2, enabled: Enabled);
    }

    private static void DrawArrow(Graphics g, Rectangle r, bool up, bool hot, bool enabled = true)
    {
        if (hot && enabled)
        {
            using var brush = new SolidBrush(Theme.Alpha(Theme.Accent, 30));
            using var path = Theme.Round(new RectangleF(r.X - 2, r.Y, r.Width + 4, r.Height), 6);
            g.FillPath(brush, path);
        }

        int cx = r.X + r.Width / 2;
        int cy = r.Y + r.Height / 2;
        int s = 4;
        var pts = up
            ? new[] { new Point(cx - s, cy + 2), new Point(cx + s, cy + 2), new Point(cx, cy - 3) }
            : new[] { new Point(cx - s, cy - 2), new Point(cx + s, cy - 2), new Point(cx, cy + 3) };
        using var fill = new SolidBrush(!enabled ? Theme.Faint : hot ? Color.White : Theme.Dim);
        g.FillPolygon(fill, pts);
    }
}

/// <summary>Ползунок в стиле приложения: скруглённая дорожка, акцентная заливка и круглый бегунок.
/// Колесо мыши не меняет значение — оно прокручивает панель.</summary>
public sealed class UiSlider : Control
{
    private int _value;
    private int _min;
    private int _max = 100;
    private bool _drag;

    public UiSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        // Значение меняем сами в OnMouseDown/OnMouseMove (системный Click не нужен).
        SetStyle(ControlStyles.StandardClick, false);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 28;
        Width = 160;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => _min;
        set { _min = value; if (_value < _min) Value = _min; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _max;
        set { _max = Math.Max(value, _min + 1); if (_value > _max) Value = _max; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, _min, _max);
            if (clamped == _value)
                return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetValueSilent(int value)
    {
        _value = Math.Clamp(value, _min, _max);
        Invalidate();
    }

    public event EventHandler? ValueChanged;

    private const int Knob = 16;
    private const int TrackH = 6;

    private Rectangle TrackRect => new(Knob / 2, (Height - TrackH) / 2, Math.Max(1, Width - Knob), TrackH);

    private int ValueAt(int x)
    {
        var t = TrackRect;
        double p = Math.Clamp((x - t.Left) / (double)Math.Max(1, t.Width), 0d, 1d);
        return _min + (int)Math.Round(p * (_max - _min));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            _drag = true;
            Value = ValueAt(e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag)
            Value = ValueAt(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _drag = false;
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // Колесо прокручивает панель, а не меняет значение.
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = Math.Max(1, (_max - _min) / 20);
        switch (e.KeyCode)
        {
            case Keys.Left: Value -= step; e.Handled = true; break;
            case Keys.Right: Value += step; e.Handled = true; break;
            case Keys.Home: Value = _min; e.Handled = true; break;
            case Keys.End: Value = _max; e.Handled = true; break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);

        var track = TrackRect;
        using (var path = Theme.Round(new RectangleF(track.X, track.Y, track.Width, track.Height), TrackH / 2f))
        using (var brush = new SolidBrush(Theme.InputBg))
            g.FillPath(brush, path);
        using (var ring = Theme.Ring(new RectangleF(track.X, track.Y, track.Width, track.Height), TrackH / 2f))
        using (var brush = new SolidBrush(Theme.Line))
            g.FillPath(brush, ring);

        double p = (_value - _min) / (double)Math.Max(1, _max - _min);
        int fillW = (int)Math.Round(track.Width * p);
        if (fillW > 0)
        {
            using var path = Theme.Round(new RectangleF(track.X, track.Y, fillW, track.Height), TrackH / 2f);
            using var brush = new SolidBrush(Theme.Accent);
            g.FillPath(brush, path);
        }

        int kx = track.Left + (int)Math.Round((track.Width - Knob) * p);
        int ky = (Height - Knob) / 2;
        using (var brush = new SolidBrush(Color.White))
            g.FillEllipse(brush, kx, ky, Knob, Knob);
        using (var pen = new Pen(Theme.Accent, 2f))
            g.DrawEllipse(pen, kx + 1, ky + 1, Knob - 2, Knob - 2);

        if (Focused)
        {
            using var pen = new Pen(Theme.Alpha(Theme.Text, 80), 1f);
            g.DrawEllipse(pen, kx - 2, ky - 2, Knob + 4, Knob + 4);
        }
    }
}

/// <summary>Карточка-контейнер: скруглённая поверхность с тонкой обводкой.
/// Высота считается по содержимому, ширина задаётся родителем.</summary>
public sealed class UiCard : Panel
{
    private bool _adjusting;

    public UiCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Padding = new Padding(18, 12, 18, 12);
        Margin = new Padding(0);
        AutoSize = false;
        Radius = Theme.RadiusCard;

        Body = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Card,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        Controls.Add(Body);

        Body.SizeChanged += (_, _) => UpdateHeight();
        Body.Resize += (_, _) => StretchChildren();
        Resize += (_, _) => ApplyRegion();
        HandleCreated += (_, _) => ApplyRegion();
        ApplyRegion();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; }

    /// <summary>Заголовок карточки: рисуется самой карточкой как легенда на верхней границе.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Title { get; set; }

    /// <summary>Внутренняя колонка строк карточки.</summary>
    public FlowLayoutPanel Body { get; }

    public UiCard Add(Control control, int bottomGap = Theme.Gap)
    {
        control.Margin = new Padding(0, 0, 0, bottomGap);
        Body.Controls.Add(control);
        control.Width = Math.Max(80, Body.ClientSize.Width);
        UpdateHeight();
        return this;
    }

    private void StretchChildren()
    {
        int w = Body.ClientSize.Width;
        if (w <= 0)
            return;
        // SuspendLayout: иначе каждая установка width ребёнка запускает перерасчёт
        // FlowLayoutPanel (и так по числу детей) — один layout в конце дешевле.
        Body.SuspendLayout();
        try
        {
            foreach (Control child in Body.Controls)
                child.Width = w;
        }
        finally
        {
            Body.ResumeLayout(true);
        }
    }

    private void UpdateHeight()
    {
        if (_adjusting)
            return;
        _adjusting = true;
        try
        {
            int h = Math.Max(0, Body.Height) + Padding.Vertical;
            if (Height != h)
                Height = h;
            StretchChildren();
        }
        finally
        {
            _adjusting = false;
        }
    }

    private void ApplyRegion()
    {
        if (Width <= 0 || Height <= 0)
            return;
        var old = Region;
        Region = Theme.RoundRegion(Size, Radius);
        old?.Dispose();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Radius))
        using (var brush = new SolidBrush(Theme.Card))
            g.FillPath(brush, path);
        using (var ring = Theme.Ring(new RectangleF(0, 0, Width - 1, Height - 1), Radius))
        using (var brush = new SolidBrush(Theme.Line))
            g.FillPath(brush, ring);
        // Заголовок секции рисует НЕ карточка, а контейнер UiSection (см. там):
        // без чёрной подложки и с подъёмом над верхней границей.
    }
}

/// <summary>
/// Секция — это карточка с заголовком-легендой ВЫШЕ неё. Заголовок рисует сама секция
/// (полоса над карточкой на фоне окна): без чёрной подложки и приподнят на 5 px над
/// верхней границей карточки. Карточка легенду не рисует (см. UiCard.OnPaint).
/// </summary>
public sealed class UiSection : Panel
{
    private readonly string _caption;

    /// <summary>Высота полосы заголовка над карточкой: 13px текст + 5px подъём.</summary>
    private const int CaptionBandH = 18;

    public UiSection(string caption)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Margin = new Padding(0, 0, 0, 8);
        AutoSize = false;
        _caption = caption.ToUpperInvariant();

        Card = new UiCard
        {
            Dock = DockStyle.None,
            Padding = new Padding(14, 12, 14, 10),
            Title = null,
        };
        Controls.Add(Card);

        Card.Resize += (_, _) => Arrange();
        Card.SizeChanged += (_, _) => UpdateHeight();
        Resize += (_, _) => Arrange();
        Arrange();
    }

    public UiCard Card { get; }

    private void Arrange()
    {
        Card.SetBounds(0, CaptionBandH, Width, Card.Height);
        UpdateHeight();
    }

    private void UpdateHeight()
    {
        int h = CaptionBandH + Card.Height;
        if (Height != h)
            Height = h;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(Theme.Bg);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // Заголовок: текст в полосе (0..CaptionBandH), дно текста ровно на 5 px выше
        // верхней границы карточки (CaptionBandH - 5). Без чёрной подложки — читается
        // прямо на фоне окна.
        const int textH = 13; // Theme.Section (8pt bold) примерно 13 px высотой
        int textY = CaptionBandH - 5 - textH;
        int captionX = Card.Padding.Left; // выровнен с левым краем содержимого карточки
        TextRenderer.DrawText(g, _caption, Theme.Section,
            new Rectangle(captionX, textY, Math.Max(0, Width - captionX - Card.Padding.Right), textH),
            Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
/// <summary>Строка «подпись слева — контрол справа» с точным выравниванием по центру.</summary>
public sealed class UiRow : Panel
{
    private readonly Label _label;
    private readonly Control _control;
    private readonly bool _stretch;
    private readonly int _labelWidth;

    public UiRow(string label, Control control, int labelWidth = 150, bool stretch = false, int gap = 0)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Margin = new Padding(0, 0, 0, Theme.Gap);
        _labelWidth = labelWidth;
        _stretch = stretch;
        _control = control;

        _label = new Label
        {
            Text = label,
            AutoSize = false,
            ForeColor = Theme.Dim,
            Font = Theme.Font,
            BackColor = Theme.Card,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };

        Controls.Add(_label);
        Controls.Add(control);
        Height = Math.Max(34, control.Height);
        if (gap > 0)
            Height += gap;
    }

    public Label Label => _label;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int h = Math.Max(_control.Height, _label.Font.Height + 6);
        _label.SetBounds(0, 0, _labelWidth, Math.Max(h, Height));
        int cw = _stretch ? Math.Max(80, Width - _labelWidth) : _control.Width;
        _control.SetBounds(_labelWidth, Math.Max(0, (Height - _control.Height) / 2), cw, _control.Height);
    }
}

/// <summary>Мелкие фабрики однотипных элементов.</summary>
public static class Ui
{
    public static Label Caption(string text)
    {
        return new Label
        {
            Text = text.ToUpperInvariant(),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Section,
            BackColor = Theme.Bg,
            Margin = new Padding(2, 0, 0, 8),
        };
    }

    public static Label Note(string text, int width)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(width, 0),
            ForeColor = Theme.Faint,
            Font = Theme.Small,
            BackColor = Theme.Card,
            Margin = new Padding(0, 2, 0, 0),
        };
    }

    public static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Dim,
        Font = Theme.Font,
        BackColor = Theme.Card,
        Margin = new Padding(0, 0, 0, 0),
    };

    /// <summary>Секция: заголовок-капс + карточка.</summary>
    public static UiSection Section(string caption, out UiCard card)
    {
        var section = new UiSection(caption);
        card = section.Card;
        return section;
    }

    /// <summary>Горизонтальная линия-разделитель внутри карточки.</summary>
    public static Panel Divider()
    {
        return new Panel
        {
            Height = 1,
            Dock = DockStyle.Top,
            BackColor = Theme.Line,
            Margin = new Padding(0, 4, 0, 8),
        };
    }

    public static Control Gap(int height) => new Panel
    {
        Height = height,
        Dock = DockStyle.Top,
        BackColor = Theme.Card,
        Margin = new Padding(0),
    };
}

/// <summary>Мелкие компоновщики для строк карточки.</summary>
public static class Fields
{
    /// <summary>
    /// Ставит кнопку «?» сразу справа от переключателя (вплотную), возвращая составной
    /// контрол одинаковой высоты с сегментом — для UiRow. Кнопка не влияет на ширину ряда.
    /// </summary>
    public static Control WithInfo(UiSegmented segmented, UiInfo info)
    {
        var host = new Control
        {
            Width = segmented.Width + info.Width + 6,
            Height = segmented.Height,
            BackColor = Theme.Card,
        };
        segmented.Location = new Point(0, 0);
        info.Location = new Point(segmented.Width + 6, (segmented.Height - info.Height) / 2);
        host.Controls.Add(segmented);
        host.Controls.Add(info);
        return host;
    }

    /// <summary>
    /// Поле + кнопка-треугольник предупреждения справа. Треугольник появляется, только когда
    /// поле заблокировано (Visible задаёт UpdateCaptureModeUi); ширину хост-панели не меняет.
    /// </summary>
    public static Control WithWarn(Control field, UiInfo warn, int gap = 4)
    {
        var host = new Control
        {
            Width = field.Width + gap + warn.Width,
            Height = field.Height,
            BackColor = Theme.Card,
            Margin = new Padding(0),
        };
        field.Location = new Point(0, 0);
        warn.Location = new Point(field.Width + gap, (field.Height - warn.Height) / 2);
        host.Controls.Add(field);
        host.Controls.Add(warn);
        return host;
    }

    /// <summary>
    /// Пара «подпись над полем» слева и справа в одной строке карточки. Оба поля всегда
    /// видны и не меняют высоту ряда при переключении режима — только гаснут (Enabled).
    /// </summary>
    public static Control Pair(string label1, Control c1, string label2, Control c2, int gap = 12)
    {
        int fh = Math.Max(c1.Height, c2.Height);
        var l1 = new Label
        {
            Text = label1,
            AutoSize = false,
            Width = c1.Width,
            Height = 15,
            Font = Theme.Small,
            ForeColor = Theme.Faint,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Card,
            Margin = new Padding(0),
        };
        var l2 = new Label
        {
            Text = label2,
            AutoSize = false,
            Width = c2.Width,
            Height = 15,
            Font = Theme.Small,
            ForeColor = Theme.Faint,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Card,
            Margin = new Padding(0),
        };
        var host = new Panel
        {
            BackColor = Theme.Card,
            Height = 15 + fh,
            Width = c1.Width + gap + c2.Width,
            Margin = new Padding(0),
        };
        c1.Location = new Point(0, 15);
        l1.Location = new Point(0, 0);
        c2.Location = new Point(c1.Width + gap, 15);
        l2.Location = new Point(c1.Width + gap, 0);
        host.Controls.Add(l1);
        host.Controls.Add(c1);
        host.Controls.Add(l2);
        host.Controls.Add(c2);
        return host;
    }
}

/// <summary>Панель с двойной буферизацией и полной перерисовкой при изменении размера.
/// Нужна панелям с содержимым, зависящим от размера (баннер-шапка, строки с переносом):
/// без ResizeRedraw+буфера при растяжении окна WinForms дорисовывает только новый кусок,
/// и старые кадры остаются «лестницей».</summary>
public sealed class BufferedPanel : Panel
{
    public BufferedPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint, true);
    }
}
