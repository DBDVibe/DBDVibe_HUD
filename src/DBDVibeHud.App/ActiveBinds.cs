using System;
using System.Linq;

namespace DBDVibeHud.App;

/// <summary>
/// Единый источник «активных биндов» для всех текстов интерфейса (статус, подсказки,
/// меню трея, уведомления). Держит читаемые строки клавиш, выведенные из настроек,
/// — чтобы ни одна надпись не показывала зашитый F4/F2, а все обновлялись согласованно
/// при смене биндов или языка. Сама логика регистрации хоткеев в HotKeyManager/LowLevelKeyboardHook
/// не трогается; этот класс отвечает только за единое представление биндов для надписей.
/// </summary>
public sealed class ActiveBinds
{
    private readonly AppSettings _settings;

    /// <summary>Создаёт обёртку над настройками. Экземпляр живёт вместе с главным окном.</summary>
    public ActiveBinds(AppSettings settings)
    {
        _settings = settings;
    }

    /// <summary>Читаемая клавиша захвата («F4») без лишних пробелов, в верхнем регистре.</summary>
    public string Capture => BindText.Pretty(_settings.HotkeyCapture);

    /// <summary>Читаемая клавиша показа («F2»).</summary>
    public string Show => BindText.Pretty(_settings.HotkeyShow);

    /// <summary>Читаемая клавиша меню («Tab»).</summary>
    public string Menu => BindText.Pretty(_settings.MenuKey);

    /// <summary>Режим регистрации: "game" (только в игре) или "global" (вся система).</summary>
    public string HotkeyMode => _settings.HotkeyMode;

    /// <summary>Режим захвата: "auto" (зажатие клавиши меню) или "manual" (по клавише захвата).</summary>
    public string CaptureMode => _settings.CaptureMode;

    public bool IsAutoCapture =>
        string.Equals(_settings.CaptureMode, "auto", StringComparison.OrdinalIgnoreCase);

    public bool IsGameMode =>
        !string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Читаемые подписи комбинаций клавиш и кнопок мыши: «Ctrl + F4», «Мышь 4», «Колесо вверх».</summary>
internal static class BindText
{
    public static string Pretty(string combo) =>
        string.IsNullOrWhiteSpace(combo) ? "" : string.Join(" + ",
            combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(Part));

    private static string Part(string part)
    {
        string k = part.Trim().ToLowerInvariant();
        return k switch
        {
            "ctrl" => "Ctrl",
            "alt" => "Alt",
            "shift" => "Shift",
            "mouse1" => Loc.T("ЛКМ"),
            "mouse2" => Loc.T("ПКМ"),
            "mouse3" => Loc.T("СКМ"),
            "mouse4" => Loc.T("Мышь 4"),
            "mouse5" => Loc.T("Мышь 5"),
            "wheelup" => Loc.T("Колесо вверх"),
            "wheeldown" => Loc.T("Колесо вниз"),
            "tiltleft" => Loc.T("Наклон влево"),
            "tiltright" => Loc.T("Наклон вправо"),
            "mediaplaypause" => Loc.T("Плей/пауза"),
            "mediastop" => Loc.T("Стоп"),
            "medianext" => Loc.T("Следующий трек"),
            "mediaprev" => Loc.T("Предыдущий трек"),
            "volumeup" => Loc.T("Громкость +"),
            "volumedown" => Loc.T("Громкость −"),
            "volumemute" => Loc.T("Без звука"),
            "pageup" => "PageUp",
            "pagedown" => "PageDown",
            "home" => "Home",
            "end" => "End",
            "insert" => "Insert",
            "delete" => "Delete",
            "space" => "Space",
            "enter" => "Enter",
            "tab" => "Tab",
            "pause" => "Pause",
            "scrolllock" => "ScrollLock",
            "numlock" => "NumLock",
            "capslock" => "CapsLock",
            _ => part.ToUpperInvariant(),
        };
    }
}