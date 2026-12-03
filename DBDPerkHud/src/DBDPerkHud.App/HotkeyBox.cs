using System.Drawing;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Поле горячей клавиши: показывает читаемую комбинацию («F4», «Ctrl + Shift + F2»).
/// Клик — режим записи; Esc или клик вне поля — отмена. Поддержаны Ctrl/Alt/Shift.
/// </summary>
public sealed class HotkeyBox : TextBox
{
    private bool _capturing;
    private string _combo = "";

    public HotkeyBox()
    {
        ReadOnly = true;
        BorderStyle = BorderStyle.FixedSingle;
        BackColor = Color.FromArgb(46, 46, 60);
        ForeColor = Color.FromArgb(235, 235, 242);
        Font = new Font("Segoe UI", 10.5f);
        Width = 240;
        Cursor = Cursors.Hand;
        TabStop = true;

        Click += (_, _) => { if (_capturing) StopCapture(false); else StartCapture(); };
        KeyDown += HotkeyBox_KeyDown;
        LostFocus += (_, _) => { if (_capturing) StopCapture(false); };
        RefreshText();
    }

    /// <summary>Комбинация в формате HotKeyManager: «f4», «ctrl+shift+f2».</summary>
    public string Combo => _combo;

    public event Action<string>? OnComboChanged;

    public void SetCombo(string combo)
    {
        _combo = (combo ?? "").Trim();
        _capturing = false;
        RefreshText();
    }

    private void RefreshText()
    {
        if (_capturing)
        {
            Text = Loc.T("Нажмите клавишу…  (Esc — отмена)");
            BackColor = Color.FromArgb(58, 74, 130);
            ForeColor = Color.White;
        }
        else
        {
            BackColor = Color.FromArgb(46, 46, 60);
            ForeColor = string.IsNullOrWhiteSpace(_combo)
                ? Color.FromArgb(150, 150, 170)
                : Color.FromArgb(235, 235, 242);
            Text = string.IsNullOrWhiteSpace(_combo) ? Loc.T("не задано — нажмите") : Pretty(_combo);
        }

        SelectionStart = Text.Length;
        SelectionLength = 0;
    }

    private void StartCapture()
    {
        _capturing = true;
        RefreshText();
        Focus();
    }

    private void StopCapture(bool apply)
    {
        _capturing = false;
        RefreshText();
        if (apply)
            OnComboChanged?.Invoke(_combo);
    }

    protected override bool IsInputKey(Keys keyData)
        => _capturing || base.IsInputKey(keyData);

    private void HotkeyBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturing)
            return;

        e.SuppressKeyPress = true;
        e.Handled = true;

        Keys key = e.KeyCode;

        if (key == Keys.Escape)
        {
            StopCapture(apply: false);
            return;
        }

        // Удаление хоткея: Delete/Backspace очищают комбинацию (галочка «не назначать»).
        if (key is Keys.Delete or Keys.Back)
        {
            _combo = "";
            StopCapture(apply: true);
            return;
        }

        // Чистые модификаторы — ждём основную клавишу.
        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu
            or Keys.LWin or Keys.RWin or Keys.LControlKey or Keys.RControlKey
            or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu)
            return;

        string name = KeyToName(key);
        if (name.Length == 0)
        {
            Text = Loc.T("Эта клавиша не подходит — нажмите другую");
            return;
        }

        string combo = "";
        if (e.Control) combo += "ctrl+";
        if (e.Alt) combo += "alt+";
        if (e.Shift) combo += "shift+";
        _combo = combo + name;

        StopCapture(apply: true);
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
            _ => "",
        };
    }

    private static string Pretty(string combo)
    {
        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" + ", parts.Select(p =>
            p.Equals("ctrl", StringComparison.OrdinalIgnoreCase) ? "Ctrl" :
            p.Equals("alt", StringComparison.OrdinalIgnoreCase) ? "Alt" :
            p.Equals("shift", StringComparison.OrdinalIgnoreCase) ? "Shift" :
            p.ToUpperInvariant()));
    }
}