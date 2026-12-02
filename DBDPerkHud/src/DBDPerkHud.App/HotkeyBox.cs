using System.Drawing;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Поле горячей клавиши: кнопка с читаемой комбинацией («F4», «Ctrl+Shift+F2»).
/// Клик — режим записи: «Нажмите клавишу…», затем пользователь жмёт комбинацию.
/// Esc — отмена, повторный клик — тоже отмена.
/// </summary>
public sealed class HotkeyBox : Button
{
    private bool _capturing;
    private string _combo = "";

    public HotkeyBox()
    {
        AutoSize = false;
        Height = 36;
        Width = 240;
        FlatStyle = FlatStyle.Flat;
        BackColor = Color.FromArgb(46, 46, 60);
        ForeColor = Color.FromArgb(235, 235, 242);
        Font = new Font("Segoe UI", 10f);
        TextAlign = ContentAlignment.MiddleLeft;
        Padding = new Padding(10, 0, 0, 0);
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        FlatAppearance.BorderSize = 1;
        FlatAppearance.BorderColor = Color.FromArgb(72, 72, 92);
        RefreshText();
    }

    /// <summary>Комбинация в формате HotKeyManager: «f4», «ctrl+shift+f2». Пустая — не задана.</summary>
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
            Text = "Нажмите клавишу…  (Esc — отмена)";
            FlatAppearance.BorderColor = Color.FromArgb(110, 145, 255);
            return;
        }

        Text = string.IsNullOrWhiteSpace(_combo) ? "не задано — нажмите" : Pretty(_combo);
        FlatAppearance.BorderColor = Color.FromArgb(72, 72, 92);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_capturing)
        {
            StopCapture(apply: false);
            return;
        }
        StartCapture();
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

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!_capturing)
            return base.ProcessCmdKey(ref msg, keyData);

        Keys key = keyData & Keys.KeyCode;
        Keys mods = keyData & Keys.Modifiers;

        if (key == Keys.Escape)
        {
            StopCapture(apply: false);
            return true;
        }

        // Чистые модификаторы игнорируем — ждём основную клавишу.
        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu
            or Keys.LWin or Keys.RWin or Keys.LControlKey or Keys.RControlKey
            or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu)
            return true;

        string name = KeyToName(key);
        if (name.Length == 0)
        {
            Text = "Эта клавиша не подходит";
            return true;
        }

        _combo = BuildMods(mods) + name;
        StopCapture(apply: true);
        return true;
    }

    private static string BuildMods(Keys mods)
    {
        string s = "";
        if (mods.HasFlag(Keys.Control)) s += "ctrl+";
        if (mods.HasFlag(Keys.Alt)) s += "alt+";
        if (mods.HasFlag(Keys.Shift)) s += "shift+";
        return s;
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