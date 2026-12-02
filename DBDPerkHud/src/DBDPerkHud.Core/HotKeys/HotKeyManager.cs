using System.Runtime.InteropServices;
using DBDPerkHud.Core.Interop;

namespace DBDPerkHud.Core.HotKeys;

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

    private readonly IntPtr _hwnd;
    private readonly Dictionary<int, HotKeyInfo> _registered = new();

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
        mods |= MOD_NOREPEAT;
        return (mods, vk);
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
        bool ok = Native.RegisterHotKey(_hwnd, id, parsed.Value.Mods, parsed.Value.Vk);
        var info = new HotKeyInfo(id, name, parsed.Value.Mods, parsed.Value.Vk) { IsRegistered = ok };
        if (ok)
            _registered[id] = info;
        return info;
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
        foreach (int id in _registered.Keys)
            Native.UnregisterHotKey(_hwnd, id);
        _registered.Clear();
    }

    public void Dispose() => UnregisterAll();
}