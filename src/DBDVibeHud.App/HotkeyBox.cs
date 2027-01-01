using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DBDVibeHud.App;

/// <summary>
/// Поле горячей клавиши: скруглённая плашка с комбинацией и крестиком очистки.
/// Клик — запись комбинации, Esc или клик мимо — отмена. Поддержаны Ctrl/Alt/Shift.
/// </summary>
public sealed class HotkeyBox : Control
{
    private bool _capturing;
    private bool _hover;
    private bool _hoverClear;
    private bool _justRecordedMouse;
    private string _combo = "";

    /// <summary>Принимать ли кнопки и прокрутку мыши при записи. Мышь работает только при
    /// регистрации «Только в игре»; в «Глобальной» поле записывает только клавиатуру.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AllowMouse { get; set; } = true;

    /// <summary>Актуальна ли клавиша в текущей комбинации «Регистрация × Способ».
    /// Неактуальные поля затемняются (текст и рамка тусклые) и не реагируют на клик.</summary>
    private bool _active = true;

    /// <summary>Сколько длится растворение красной рамки заблокированного поля (мс).</summary>
    private const int BlockedFadeMs = 7000;
    private DateTime _blockedSince;
    private readonly System.Windows.Forms.Timer _blockedFade = new() { Interval = 33 };

    private const int ClearW = 34;

    public HotkeyBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.UserMouse, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.Font;
        Width = 210;
        Height = 40;

        LostFocus += (_, _) => { if (_capturing) StopCapture(false); };
        _blockedFade.Tick += (_, _) =>
        {
            if (_active || (DateTime.UtcNow - _blockedSince).TotalMilliseconds >= BlockedFadeMs)
                _blockedFade.Stop();
            Invalidate();
        };
    }

    /// <summary>Показывает актуальность клавиши: true — работает в текущей комбинации,
    /// false — не задействована (затемнена, клик игнорируется); красная рамка «нельзя»
    /// появляется сразу и за 7 секунд растворяется.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value)
                return;
            _active = value;
            if (!_active)
            {
                _blockedSince = DateTime.UtcNow;
                _blockedFade.Start();
            }
            else
            {
                _blockedFade.Stop();
            }
            if (!_active && _capturing)
                StopCapture(false);
            Invalidate();
        }
    }

    /// <summary>Комбинация в формате HotKeyManager: «f4», «ctrl+shift+f2».</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Combo => _combo;

    public event Action<string>? OnComboChanged;

    public void SetCombo(string combo)
    {
        _combo = (combo ?? "").Trim();
        _capturing = false;
        Invalidate();
    }

    /// <summary>Очищает комбинацию (удаляет хоткей) и оповещает слушателя.</summary>
    public void Clear()
    {
        _capturing = false;
        _combo = "";
        Invalidate();
        OnComboChanged?.Invoke(_combo);
    }

    private Rectangle ClearRect => new(Width - ClearW - 4, 4, ClearW, Height - 8);

    private void StartCapture()
    {
        _capturing = true;
        Invalidate();
        Focus();
    }

    private void StopCapture(bool apply)
    {
        _capturing = false;
        Invalidate();
        if (apply)
            OnComboChanged?.Invoke(_combo);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key == Keys.Tab && !_capturing)
            return false;
        return _capturing || base.IsInputKey(keyData);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool h = _active && !_capturing && _combo.Length > 0 && ClearRect.Contains(e.Location);
        bool any = _active && ClientRectangle.Contains(e.Location);
        if (h != _hoverClear || any != _hover)
        {
            _hoverClear = h;
            _hover = any;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _hoverClear = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (_capturing && _active && AllowMouse)
        {
            string? name = e.Button switch
            {
                MouseButtons.Left => "mouse1",
                MouseButtons.Right => "mouse2",
                MouseButtons.Middle => "mouse3",
                MouseButtons.XButton1 => "mouse4",
                MouseButtons.XButton2 => "mouse5",
                _ => null,
            };
            if (name != null)
            {
                // Эта же кнопка (обычно левая) подняла запись кликом — её отпускание
                // после записи не должно заново включать запись.
                _justRecordedMouse = e.Button == MouseButtons.Left;
                RecordMouse(name);
                return;
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_justRecordedMouse)
        {
            _justRecordedMouse = false;
            base.OnMouseUp(e);
            return;
        }
        if (e.Button != MouseButtons.Left || !_active)
        {
            base.OnMouseUp(e);
            return;
        }

        Focus();
        if (_hoverClear)
        {
            Clear();
            base.OnMouseUp(e);
            return;
        }

        if (_capturing)
            StopCapture(false);
        else
            StartCapture();
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (_capturing && _active && AllowMouse && e.Delta != 0)
        {
            RecordMouse(e.Delta > 0 ? "wheelup" : "wheeldown");
            return;
        }
        base.OnMouseWheel(e);
    }

    /// <summary>Горизонтальный наклон колеса (WM_MOUSEHWHEEL) — WinForms его не выставляет событием.</summary>
    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEHWHEEL = 0x020E;
        if (m.Msg == WM_MOUSEHWHEEL && _capturing && _active && AllowMouse)
        {
            int delta = unchecked((short)((m.WParam.ToInt64() >> 16) & 0xFFFF));
            if (delta != 0)
            {
                RecordMouse(delta > 0 ? "tiltright" : "tiltleft");
                return;
            }
        }
        base.WndProc(ref m);
    }

    private void RecordMouse(string name)
    {
        var mods = Control.ModifierKeys;
        string combo = "";
        if ((mods & Keys.Control) != 0) combo += "ctrl+";
        if ((mods & Keys.Alt) != 0) combo += "alt+";
        if ((mods & Keys.Shift) != 0) combo += "shift+";
        _combo = combo + name;
        StopCapture(apply: true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!_capturing)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                e.Handled = true;
                StartCapture();
            }
            base.OnKeyDown(e);
            return;
        }

        e.SuppressKeyPress = true;
        e.Handled = true;

        Keys key = e.KeyCode;

        if (key == Keys.Escape)
        {
            StopCapture(apply: false);
            return;
        }

        // Чистые модификаторы — ждём основную клавишу.
        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu
            or Keys.LWin or Keys.RWin or Keys.LControlKey or Keys.RControlKey
            or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu)
            return;

        string name = KeyToName(key);
        if (name.Length == 0)
            return;

        string combo = "";
        if (e.Control) combo += "ctrl+";
        if (e.Alt) combo += "alt+";
        if (e.Shift) combo += "shift+";
        _combo = combo + name;

        StopCapture(apply: true);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.ClearToParentBg(g, this);

        var rect = new RectangleF(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        Color border = _capturing ? Theme.Accent : _hover ? Theme.LineHi : Theme.Line;
        // У заблокированного поля рамка чуть толще — красный запрет должен читаться сразу.
        float ringThickness = 1f;
        // Неактуальная клавиша — заблокирована: тусклые текст и заливка + красная рамка «нельзя».
        // Красная рамка появляется сразу и за 7 секунд растворяется до обычной тусклой.
        if (!_active)
        {
            double fade = Math.Clamp((DateTime.UtcNow - _blockedSince).TotalMilliseconds / BlockedFadeMs, 0d, 1d);
            int alpha = (int)Math.Round(255 * (1d - fade));
            if (alpha > 0)
            {
                border = Theme.Alpha(Theme.Danger, alpha);
                ringThickness = 1.6f;
            }
        }

        using (var path = Theme.Round(rect, Theme.RadiusControl))
        using (var brush = new SolidBrush(_capturing ? Theme.Alpha(Theme.Accent, 22)
            : _active ? Theme.InputBg : Theme.Alpha(Theme.InputBg, 70)))
            g.FillPath(brush, path);
        using (var ring = Theme.Ring(rect, Theme.RadiusControl, ringThickness))
        using (var brush = new SolidBrush(border))
            g.FillPath(brush, ring);

        bool hasCombo = !string.IsNullOrWhiteSpace(_combo);
        var textRect = new Rectangle(14, 0, Math.Max(0, Width - (hasCombo && !_capturing ? ClearW + 16 : 20)), Height);
        // Текст и крестик у неактуальной клавиши — заметно тусклее.
        Color textColor = !_active ? Theme.Faint : Theme.Text;
        Color crossColor = !_active ? Theme.Alpha(Theme.Faint, 120) : Theme.Faint;

        if (_capturing)
        {
            TextRenderer.DrawText(g, Loc.T("Нажмите клавишу…"), Theme.Font, textRect, Theme.Accent2,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Esc", Theme.SmallBold,
                new Rectangle(Width - 48, 0, 40, Height), Theme.Faint,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        if (hasCombo)
        {
            TextRenderer.DrawText(g, Pretty(_combo), Theme.FontBold, textRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
            DrawCross(g, ClearRect, _hoverClear, crossColor);
        }
        else
        {
            TextRenderer.DrawText(g, Loc.T("не задано — нажмите"), Theme.Font, textRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private static void DrawCross(Graphics g, Rectangle area, bool hot, Color color)
    {
        if (hot)
        {
            using var brush = new SolidBrush(Theme.Alpha(Theme.Danger, 40));
            using var path = Theme.Round(new RectangleF(area.X, area.Y, area.Width - 1, area.Height - 1), 7);
            g.FillPath(brush, path);
        }

        int cx = area.X + area.Width / 2;
        int cy = area.Y + area.Height / 2;
        int s = 5;
        using var pen = new Pen(hot ? Theme.Danger : color, 1.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
        g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
    }

    private static string KeyToName(Keys key)
    {
        if (key >= Keys.F1 && key <= Keys.F24)
            return "f" + (key - Keys.F1 + 1);
        if (key >= Keys.A && key <= Keys.Z)
            return ((char)('a' + (key - Keys.A))).ToString();
        if (key >= Keys.D0 && key <= Keys.D9)
            return ((char)('0' + (key - Keys.D0))).ToString();
        if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            return ((char)('0' + (key - Keys.NumPad0))).ToString();

        return key switch
        {
            Keys.Enter => "enter",
            Keys.Space => "space",
            Keys.Tab => "tab",
            Keys.Delete => "delete",
            Keys.Insert => "insert",
            Keys.Home => "home",
            Keys.End => "end",
            Keys.PageUp => "pageup",
            Keys.PageDown => "pagedown",
            Keys.Pause => "pause",
            Keys.Scroll => "scrolllock",
            Keys.NumLock => "numlock",
            Keys.CapsLock => "capslock",
            Keys.MediaPlayPause => "mediaplaypause",
            Keys.MediaStop => "mediastop",
            Keys.MediaNextTrack => "medianext",
            Keys.MediaPreviousTrack => "mediaprev",
            Keys.VolumeUp => "volumeup",
            Keys.VolumeDown => "volumedown",
            Keys.VolumeMute => "volumemute",
            _ => "",
        };
    }

    private static string Pretty(string combo) => BindText.Pretty(combo);
}
