using System.Runtime.InteropServices;
using DBDVibeHud.Core.Interop;

namespace DBDVibeHud.Core.HotKeys;

/// <summary>
/// Глобальные горячие клавиши через RegisterHotKey — штатный механизм Windows.
/// По дизайну не используем Tab/WASD/F-клавиши без модификаторов и никогда не
/// перехватываем клавиши, которые нужны игре.
/// </summary>
public sealed class HotKeyManager : IDisposable
{
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;

    // Псевдо-VK для кнопок мыши: RegisterHotKey их не поддерживает, их ловит только
    // крючок мыши в режиме «Только в игре». Диапазон не пересекается с клавиатурными VK.
    public const uint VkMouseLeft = 0x2001;
    public const uint VkMouseRight = 0x2002;
    public const uint VkMouseMiddle = 0x2003;
    public const uint VkMouseX1 = 0x2004; // боковая «назад»
    public const uint VkMouseX2 = 0x2005; // боковая «вперёд»
    public const uint VkWheelUp = 0x2006;
    public const uint VkWheelDown = 0x2007;
    public const uint VkTiltLeft = 0x2008;
    public const uint VkTiltRight = 0x2009;

    /// <summary>Псевдо-VK кнопки или прокрутки мыши (не клавиатура).</summary>
    public static bool IsMouseVk(uint vk) => vk >= VkMouseLeft && vk <= VkTiltRight;

    private readonly IntPtr _hwnd;
    private readonly Dictionary<int, HotKeyInfo> _registered = new();
    // Каждая успешно зарегистрированная комбинация: физический id (тот, что отдают WM_HOTKEY),
    // моды, клавиша и логический id действия. Логический id может покрываться несколькими
    // физическими (TryRegisterIgnoringMods), поэтому снимаем и сопоставляем все отдельно.
    private readonly List<(int PhysId, int ActionId, uint Mods, uint Vk)> _activeRegs = new();
    private int _nextPhysId = 1000; // базовый диапазон физических id, не пересекается с Actionid

    public HotKeyManager(IntPtr hwnd)
    {
        _hwnd = hwnd;
    }

    public static (uint Mods, uint Vk)? Parse(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo))
            return null;
        string[] parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        uint mods = 0;
        string key = "";
        foreach (string p in parts)
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= MOD_CONTROL; break;
                case "alt": mods |= MOD_ALT; break;
                case "shift": mods |= MOD_SHIFT; break;
                default: key = p; break;
            }
        }
        if (key.Length == 0)
            return null;
        uint vk = KeyNameToVk(key);
        if (vk == 0)
            return null;

        // Чистую клавишу без модификаторов, которая нужна игре (Tab и пр.), как глобальный
        // хоткей регистрировать нельзя: Windows либо отклоняет сам, либо она «съедается» игрой.
        // Разрешаем только с Ctrl/Alt/Shift (Alt+Tab, Ctrl+Tab и пр.) — тогда это осознанная комбинация.
        if (mods == 0 && IsUnsafeBareKey(vk))
            return null;
        mods |= MOD_NOREPEAT;
        return (mods, vk);
    }

    /// <summary>Разбор комбинации БЕЗ блокировки "unsafe" клавиш: tab/esc/пробел/enter.
    /// Нужен для сравнения vk в низкоуровневом крючке (клавиша меню в «Зажатии» — Tab),
    /// где RegisterHotKey не участвует и клавиша ничего не перехватывает у игры.
    /// </summary>
    public static (uint Mods, uint Vk)? ParseRaw(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo))
            return null;
        string[] parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        uint mods = 0;
        string key = "";
        foreach (string p in parts)
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= MOD_CONTROL; break;
                case "alt": mods |= MOD_ALT; break;
                case "shift": mods |= MOD_SHIFT; break;
                default: key = p; break;
            }
        }
        if (key.Length == 0)
            return null;
        uint vk = KeyNameToVk(key);
        if (vk == 0)
            return null;
        return (mods, vk);
    }

    /// <summary>Клавиши, которые нельзя перехватывать глобально без модификаторов:
    /// Tab (меню), Esc, пробел, Enter и системные — иначе «всей системы» ломает игру/ОС.</summary>
    private static bool IsUnsafeBareKey(uint vk) =>
        vk == 0x09 || vk == 0x1B || vk == 0x20 || vk == 0x0D || vk == 0x2D || vk == 0x2E;

    /// <summary>Комбинация не сможет работать через RegisterHotKey (чистая Tab/Esc/пробел/…)
    /// и требует низкоуровневого крючка. Нужно, чтобы не давать молча выбрать нерабочий режим.</summary>
    public static bool RequiresHook(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo))
            return false;
        string[] parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool hasMod = parts.Any(p =>
            p.Equals("ctrl", StringComparison.OrdinalIgnoreCase)
            || p.Equals("control", StringComparison.OrdinalIgnoreCase)
            || p.Equals("alt", StringComparison.OrdinalIgnoreCase)
            || p.Equals("shift", StringComparison.OrdinalIgnoreCase));
        if (hasMod)
            return false;
        string key = parts.LastOrDefault() ?? "";
        uint vk = KeyNameToVk(key);
        return vk != 0 && IsUnsafeBareKey(vk);
    }

    private static uint KeyNameToVk(string key)
    {
        // Простая таблица для F1..F24 и букв/цифр — расширяется по необходимости.
        if (key.StartsWith("f", StringComparison.OrdinalIgnoreCase) && key.Length > 1
            && int.TryParse(key[1..], out int fn) && fn >= 1 && fn <= 24)
            return 0x70 + (uint)(fn - 1); // VK_F1=0x70, F2=0x71, ... F11=0x7A, F12=0x7B
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
            return char.ToUpperInvariant(key[0]);
        return key.ToLowerInvariant() switch
        {
            "esc" => 0x1B, "escape" => 0x1B,
            "enter" => 0x0D, "return" => 0x0D,
            "space" => 0x20,
            "tab" => 0x09, // не назначаем, но распознаём для предупреждения
            "pageup" => 0x21, "pagedown" => 0x22, "end" => 0x23, "home" => 0x24,
            "insert" => 0x2D, "delete" => 0x2E, "del" => 0x2E,
            "scrolllock" => 0x91, "pause" => 0x13,
            "numlock" => 0x90, "capslock" => 0x14,
            "mediaplaypause" => 0xB3, "mediastop" => 0xB2,
            "medianext" => 0xB0, "mediaprev" => 0xB1,
            "volumeup" => 0xAF, "volumedown" => 0xAE, "volumemute" => 0xAD,
            "mouse1" => VkMouseLeft, "mouse2" => VkMouseRight, "mouse3" => VkMouseMiddle,
            "mouse4" => VkMouseX1, "mouse5" => VkMouseX2,
            "wheelup" => VkWheelUp, "wheeldown" => VkWheelDown,
            "tiltleft" => VkTiltLeft, "tiltright" => VkTiltRight,
            _ => 0,
        };
    }

    public record HotKeyInfo(int Id, string Name, uint Mods, uint Vk)
    {
        public bool IsRegistered { get; set; }
    }

    /// <summary>
    /// Пытается зарегистрировать комбинацию с явным id. Возвращает информацию;
    /// IsRegistered == true при успехе, false если комбинация занята другой программой.
    /// </summary>
    public HotKeyInfo TryRegister(string name, int id, string combo)
    {
        var parsed = Parse(combo);
        if (parsed is null)
            return new HotKeyInfo(-1, name, 0, 0);
        // Мышь глобальной регистрации не подлежит: её ловит только крючок «Только в игре».
        if (IsMouseVk(parsed.Value.Vk))
            return new HotKeyInfo(-1, name, 0, 0);
        bool ok = Native.RegisterHotKey(_hwnd, id, parsed.Value.Mods, parsed.Value.Vk);
        var info = new HotKeyInfo(id, name, parsed.Value.Mods, parsed.Value.Vk) { IsRegistered = ok };
        if (ok)
        {
            _registered[id] = info;
            _activeRegs.Add((id, id, parsed.Value.Mods, parsed.Value.Vk));
        }
        return info;
    }

    /// <summary>
    /// Регистрирует клавишу так, чтобы срабатывала независимо от удержанных модификаторов
    /// (Shift/Ctrl/Alt): глобальный хоткей без модов не срабатывает, если игрок удерживает
    /// Shift (например, бег в игре). Для этого регистрируем ту же клавишу со всеми комбинациями
    /// модификаторов. Важно: Windows требует уникальных id в потоке — если регистрировать разные
    /// комбинации под одним id, поздние перетирают ранние и клавиша перестаёт срабатывать.
    /// Поэтому каждой модификации даём свой физический id, а все они мапятся на один логический
    /// action id. Сопоставление в WndProc — по физическому id через ActionIdFor.
    /// </summary>
    public HotKeyInfo TryRegisterIgnoringMods(string name, int actionId, string combo)
    {
        var parsed = Parse(combo);
        if (parsed is null)
            return new HotKeyInfo(-1, name, 0, 0);
        if (IsMouseVk(parsed.Value.Vk))
            return new HotKeyInfo(-1, name, 0, 0);

        uint baseMods = parsed.Value.Mods & ~(MOD_SHIFT | MOD_CONTROL | MOD_ALT); // без Shift/Ctrl/Alt
        uint vk = parsed.Value.Vk;
        bool anyOk = false;

        // Все комбинации модов (0..7) для той же клавиши.
        for (int mask = 0; mask < 8; mask++)
        {
            uint mods = baseMods;
            if ((mask & 1) != 0) mods |= MOD_SHIFT;
            if ((mask & 2) != 0) mods |= MOD_CONTROL;
            if ((mask & 4) != 0) mods |= MOD_ALT;
            mods |= MOD_NOREPEAT;

            int physId = _nextPhysId++;
            if (Native.RegisterHotKey(_hwnd, physId, mods, vk))
            {
                anyOk = true;
                _activeRegs.Add((physId, actionId, mods, vk));
            }
        }

        var info = new HotKeyInfo(actionId, name, baseMods, vk) { IsRegistered = anyOk };
        if (anyOk)
            _registered[actionId] = info;
        return info;
    }

    /// <summary>По физическому id, пришедшему в WM_HOTKEY, возвращает логический id действия.</summary>
    public int ActionIdFor(int physId)
    {
        foreach (var (pid, aid, _, _) in _activeRegs)
            if (pid == physId)
                return aid;
        return physId;
    }

    /// <summary>Найти зарегистрированный id по virtual key и модификаторам (для WM_HOTKEY).</summary>
    public int? FindId(uint vk, uint mods)
    {
        foreach (var kv in _registered)
        {
            if (kv.Value.Vk == vk && kv.Value.Mods == mods)
                return kv.Key;
        }
        return null;
    }

    public void UnregisterAll()
    {
        foreach (var (physId, _, _, _) in _activeRegs)
            Native.UnregisterHotKey(_hwnd, physId);
        _activeRegs.Clear();
        _registered.Clear();
        _nextPhysId = 1000;
    }

    public void Dispose() => UnregisterAll();
}