using System.Drawing;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Поле для ввода горячей клавиши: клик по нему — «Нажмите комбинацию…»,
/// затем пользователь жмёт нужные модификаторы и клавишу (например Ctrl+Shift+F2).
/// Формат значения — как у HotKeyManager.Parse: "ctrl+shift+f2".
/// </summary>
public sealed class HotkeyBox : TextBox
{
    private bool _capturing;
    private bool _shift, _ctrl, _alt;

    public HotkeyBox()
    {
        ReadOnly = true;
        AutoSize = false;
        BackColor = Color.FromArgb(38, 38, 52);
        ForeColor = Color.FromArgb(236, 236, 244);
        BorderStyle = BorderStyle.FixedSingle;
        Font = new Font("Segoe UI", 10f);
        Height = 30;
        Cursor = Cursors.Hand;
        Text = "";
        Click += (_, _) => StartCapture();
        KeyDown += HotkeyBox_KeyDown;
        LostFocus += (_, _) => StopCapture(false);
        SetPlaceholder();
    }

    /// <summary>Текущая комбинация в формате HotKeyManager ("ctrl+shift+f2") или "" если не задана.</summary>
    public string Combo => _capturing ? "" : _combo;
    private string _combo = "";

    private void SetPlaceholder()
    {
        if (!_capturing && string.IsNullOrEmpty(Text))
        {
            Text = "— нет (кликните для записи)";
            ForeColor = Color.FromArgb(148, 148, 168);
        }
        else if (!_capturing)
        {
            ForeColor = Color.FromArgb(236, 236, 244);
        }
    }

    private void StartCapture()
    {
        _capturing = true;
        _shift = _ctrl = _alt = false;
        Text = "Нажмите комбинацию… (Esc — отмена)";
        ForeColor = Color.FromArgb(108, 140, 255);
    }

    private void StopCapture(bool apply)
    {
        if (!_capturing)
            return;
        _capturing = false;
        if (apply && !string.IsNullOrEmpty(_combo))
        {
            Text = PrettyCombo(_combo);
            OnComboChanged?.Invoke(_combo);
        }
        else
        {
            Text = _combo;
            SetPlaceholder();
        }
    }

    public event Action<string>? OnComboChanged;

    private void HotkeyBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturing)
            return;

        e.SuppressKeyPress = true;

        // Отслеживаем нажатия модификаторов.
        _shift = e.Shift;
        _ctrl = e.Control;
        _alt = e.Alt;

        if (e.KeyCode == Keys.Escape)
        {
            StopCapture(false);
            return;
        }

        // Чистый модификатор без основной клавиши — ждём дальше.
        int kc = (int)e.KeyCode;
        bool isModifier = kc is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;
        if (isModifier)
            return;

        string key = KeyToName(e.KeyCode);
        if (key.Length == 0)
        {
            Text = "Клавиша не поддерживается, попробуйте другую";
            return;
        }

        _combo = BuildCombo();
        _combo += key;
        StopCapture(true);
    }

    private string BuildCombo()
    {
        string mods = "";
        if (_ctrl) mods += "ctrl+";
        if (_alt) mods += "alt+";
        if (_shift) mods += "shift+";
        return mods;
    }

    private static string KeyToName(Keys key)
    {
        // Приоритет: F-клавиши, буквы/цифры, затем спец.
        if (key >= Keys.F1 && key <= Keys.F24)
            return "f" + (key - Keys.F1 + 1);

        if (key >= Keys.A && key <= Keys.Z)
            return ((char)('a' + (key - Keys.A))).ToString();

        if (key >= Keys.D0 && key <= Keys.D9)
            return ((char)('0' + (key - Keys.D0))).ToString();

        // Клавиши основной клавиатуры (не numpad) сопоставляются с D0..D9.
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
            Keys.Escape => "esc",
            _ => "",
        };
    }

    private static string PrettyCombo(string combo)
    {
        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries);
        return string.Join("+", parts.Select(p =>
            p.Equals("ctrl", StringComparison.OrdinalIgnoreCase) ? "Ctrl" :
            p.Equals("alt", StringComparison.OrdinalIgnoreCase) ? "Alt" :
            p.Equals("shift", StringComparison.OrdinalIgnoreCase) ? "Shift" :
            p.ToUpperInvariant()));
    }

    /// <summary>Устанавливает значение из настроек (пусто — плейсхолдер).</summary>
    public void SetCombo(string combo)
    {
        _combo = combo ?? "";
        Text = _combo;
        SetPlaceholder();
    }
}