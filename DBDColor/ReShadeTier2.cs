using System.Runtime.InteropServices;

namespace DBDColor;

/// <summary>
/// Tier 2: ReShade-пресеты отдельным exe. Маппинг реалмов на пресеты выполняется один раз
/// при установке (до запуска игры): переписываем PresetShortcutKeys/Paths в ReShade.ini.
/// В рантайме — OCR карты + одна виртуальная комбинация на экране загрузки.
///
/// ВАЖНО: ReShade — инжектор; статус у EAC меняется. Использование — на свой риск.
/// Синтетический ввод здесь — единственное место, где он есть (только на загрузочном экране).
/// </summary>
public static class ReShadeTier2
{
    private const uint KEYEVENTF_SCANCODE = 0x0008;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public KEYBDINPUT ki;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    // Scan-коды (как в DBDPerkOverlay)
    private static readonly Dictionary<string, byte> ScanCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["f1"] = 0x3B, ["f2"] = 0x3C, ["f3"] = 0x3D, ["f4"] = 0x3E,
        ["f5"] = 0x3F, ["f6"] = 0x40, ["f7"] = 0x41, ["f8"] = 0x42,
        ["f9"] = 0x43, ["f10"] = 0x44, ["f11"] = 0x57, ["f12"] = 0x58,
        ["1"] = 0x02, ["2"] = 0x03, ["3"] = 0x04, ["4"] = 0x05, ["5"] = 0x06,
        ["6"] = 0x07, ["7"] = 0x08, ["8"] = 0x09, ["9"] = 0x0A, ["0"] = 0x0B,
    };
    private static readonly byte Ctl = 0x1D, Shift = 0x2A, Alt = 0x38;

    /// <summary>Находит ReShade.ini рядом с exe игры.</summary>
    public static string? FindReShadeIni(string gameDir)
    {
        foreach (var d in new[] { gameDir, Path.GetDirectoryName(gameDir) ?? "" })
        {
            if (!string.IsNullOrEmpty(d))
            {
                string p = Path.Combine(d, "ReShade.ini");
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    /// <summary>
/// Назначает сочетания клавиш для пресетов реалмов (при установке). За один вызов
/// переписывает ВСЕ записи PresetShortcut* в [INPUT], чтобы старые не оставались.
/// </summary>
public static bool MapRealmPresets(string iniPath, IReadOnlyList<(string Realm, string Combo, string PresetPath)> mappings, out string error)
{
    error = "";
    try
    {
        var lines = File.ReadAllLines(iniPath).ToList();

        // Удаляем все старые строки PresetShortcut* в [INPUT].
        bool inInput = false;
        lines.RemoveAll(l =>
        {
            string t = l.TrimStart();
            if (t.StartsWith("[", StringComparison.OrdinalIgnoreCase))
            {
                inInput = t.StartsWith("[INPUT]", StringComparison.OrdinalIgnoreCase);
                return false;
            }
            return inInput && (t.StartsWith("PresetShortcutKeys", StringComparison.OrdinalIgnoreCase)
                            || t.StartsWith("PresetShortcutPaths", StringComparison.OrdinalIgnoreCase));
        });

        // Ищем/создаём секцию [INPUT]; вставляем пары после неё.
        int inputIdx = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith("[INPUT]", StringComparison.OrdinalIgnoreCase))
            {
                inputIdx = i;
                break;
            }
        }
        int insertAt;
        if (inputIdx >= 0)
        {
            insertAt = inputIdx + 1;
            while (insertAt < lines.Count && !lines[insertAt].TrimStart().StartsWith("[")) insertAt++;
        }
        else
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add("");
            lines.Add("[INPUT]");
            insertAt = lines.Count;
        }

        foreach (var m in mappings)
        {
            lines.Insert(insertAt++, "PresetShortcutKeys=" + KeyComboToVkString(m.Combo));
            lines.Insert(insertAt++, "PresetShortcutPaths=" + m.PresetPath);
        }

        File.WriteAllLines(iniPath, lines, System.Text.Encoding.UTF8);
        return true;
    }
    catch (Exception ex)
    {
        error = ex.Message;
        return false;
    }
}

    /// <summary>Пресет-комбинация → строки VK для ReShade.ini (например "0x21,0,1,0").</summary>
    private static string KeyComboToVkString(string combo)
    {
        // MVP: комбинации вида "ctrl+alt+f8" → vk=0x77(119) ctrl=1 alt=0 shift=0
        var parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        uint vk = parts.Length > 0 && ScanCodes.TryGetValue(parts[^1], out byte sc) ? ScanVkFromScan(sc) : 0;
        bool ctrl = parts.Any(p => p.Equals("ctrl", StringComparison.OrdinalIgnoreCase));
        bool shift = parts.Any(p => p.Equals("shift", StringComparison.OrdinalIgnoreCase));
        bool alt = parts.Any(p => p.Equals("alt", StringComparison.OrdinalIgnoreCase));
        return $"{vk},{(ctrl ? 1 : 0)},{(shift ? 1 : 0)},{(alt ? 1 : 0)}";
    }

    private static uint ScanVkFromScan(byte sc)
    {
        // F1-F12: VK_F1=0x70..0x7B; цифры 1-0: 0x31..0x40
        if (sc >= 0x3B && sc <= 0x44) return 0x70 + (uint)(sc - 0x3B);
        if (sc >= 0x57 && sc <= 0x58) return 0x7A + (uint)(sc - 0x57);
        if (sc >= 0x02 && sc <= 0x0B) return 0x30 + (uint)(sc - 0x02);
        return 0;
    }

    /// <summary>Эмулирует нажатие комбинации (используется ТОЛЬКО на экране загрузки).</summary>
    public static void PressCombo(string combo)
    {
        var parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var keys = new List<(byte scan, bool ext)>();
        if (parts.Any(p => p.Equals("ctrl", StringComparison.OrdinalIgnoreCase))) keys.Add((Ctl, false));
        if (parts.Any(p => p.Equals("alt", StringComparison.OrdinalIgnoreCase))) keys.Add((Alt, false));
        if (parts.Any(p => p.Equals("shift", StringComparison.OrdinalIgnoreCase))) keys.Add((Shift, false));
        if (parts.Length > 0 && ScanCodes.TryGetValue(parts[^1], out byte sc))
            keys.Add((sc, false));

        // down
        foreach (var (sc2, ext) in keys)
            SendScan(sc2, ext, false);
        // up в обратном порядке
        for (int i = keys.Count - 1; i >= 0; i--)
            SendScan(keys[i].scan, keys[i].ext, true);
    }

    private static void SendScan(byte scan, bool extended, bool up)
    {
        uint flags = KEYEVENTF_SCANCODE;
        if (extended) flags |= KEYEVENTF_EXTENDEDKEY;
        if (up) flags |= KEYEVENTF_KEYUP;
        var input = new INPUT
        {
            type = 1, // INPUT_KEYBOARD
            ki = new KEYBDINPUT { wScan = scan, dwFlags = flags },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }
}