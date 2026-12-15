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
    public string Capture => Pretty(_settings.HotkeyCapture);

    /// <summary>Читаемая клавиша показа («F2»).</summary>
    public string Show => Pretty(_settings.HotkeyShow);

    /// <summary>Читаемая клавиша меню («Tab»).</summary>
    public string Menu => Pretty(_settings.MenuKey);

    /// <summary>Режим регистрации: "game" (только в игре) или "global" (вся система).</summary>
    public string HotkeyMode => _settings.HotkeyMode;

    /// <summary>Режим захвата: "auto" (зажатие клавиши меню) или "manual" (по клавише захвата).</summary>
    public string CaptureMode => _settings.CaptureMode;

    public bool IsAutoCapture =>
        string.Equals(_settings.CaptureMode, "auto", StringComparison.OrdinalIgnoreCase);

    public bool IsGameMode =>
        !string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);

    /// <summary>Читаемый текст хоткея («F4», «Ctrl + Shift + F2»), верхним регистром, без ведущего пробела.</summary>
    private static string Pretty(string combo) =>
        string.IsNullOrWhiteSpace(combo) ? "" : string.Join(" + ",
            combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();
}