using DBDPerkHud.Core.Capture;

namespace DBDColor;

/// <summary>CLI-реализации: scan, autogamma, reshade-setup, reshade-watch.</summary>
public static class CliCommands
{
    public static int Scan(string[] args)
    {
        int w = 1920, h = 1080;
        string monitor = "DISPLAY";
        try
        {
            using var cap = new ScreenCapture(0, 0, w, h, monitor);
            var bgra = cap.Grab();
            if (bgra is null)
            {
                Console.WriteLine("Не удалось снять кадр.");
                return 1;
            }
            string? map = MapReader.DetectMapName(bgra, w, h);
            Console.WriteLine("Карта: " + (map ?? "(не распознана)"));
            return map is null ? 2 : 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Ошибка: " + ex.Message);
            return 1;
        }
    }

    public static int Autogamma(string[] args)
    {
        // Бесконечный/цикл наблюдения — MVP: одна итерация для проверки.
        Console.WriteLine("Tier 1 (гамма) — MVP: применим профиль к текущему экрану и восстановим через 3 сек.");
        if (!GammaTier1.Save())
        {
            Console.WriteLine("Не удалось сохранить гамма-рамп.");
            return 1;
        }
        GammaTier1.Apply(saturation: 1.15f, contrast: 1.05f);
        Thread.Sleep(3000);
        GammaTier1.Restore();
        Console.WriteLine("Гамма восстановлена.");
        return 0;
    }

    public static int ReShadeSetup(string[] args)
    {
        // reshade-setup --game <папка игры> --presets <realm>:<preset.ini>[,realm2:<preset2.ini>]
        // Например: --presets macmillan=C:\presets\mac.ini,coldwind=C:\presets\cold.ini
        if (args.Length < 3)
        {
            Console.WriteLine("Использование: DBDColor reshade-setup --game <папка> --presets macmillan=C:\\preset.ini,coldwind=C:\\p2.ini");
            return 2;
        }
        string? gameDir = null;
        string? presetsSpec = null;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--game") gameDir = args[++i];
            else if (args[i] == "--presets") presetsSpec = args[++i];
        }
        if (gameDir is null || presetsSpec is null)
        {
            Console.WriteLine("Нужны --game и --presets.");
            return 2;
        }
        string ini = ReShadeTier2.FindReShadeIni(gameDir) ?? "";
        if (ini.Length == 0)
        {
            Console.WriteLine("ReShade.ini не найден рядом с игрой.");
            return 1;
        }
        var entries = presetsSpec.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length == 0)
        {
            Console.WriteLine("Нет пресетов для назначения.");
            return 2;
        }
        var mappings = new List<(string Realm, string Combo, string PresetPath)>();
        int idx = 0;
        foreach (var e in entries)
        {
            var parts = e.Split('=', 2);
            if (parts.Length != 2) continue;
            string realm = parts[0].Trim();
            string path = parts[1].Trim();
            // автоматом назначаем: F1..F12, затем 1..9 (CTRL+ALT+F1..F12, CTRL+ALT+1..9)
            string key = idx < 12 ? $"f{idx + 1}" : (idx - 12).ToString();
            mappings.Add((realm, "ctrl+alt+" + key, path));
            Console.WriteLine($"Назначено: {realm} -> {path}  (комбо CTRL+ALT+{key.ToUpperInvariant()}, перезапустите игру)");
            idx++;
        }
        if (!ReShadeTier2.MapRealmPresets(ini, mappings, out var err))
        {
            Console.WriteLine("Не удалось записать маппинг в ReShade.ini: " + err);
            return 1;
        }

        // Сохраняем конфиг, чтобы reshade-watch знал маппинг реалм->комбо.
        var cfg = ColorConfig.Load();
        cfg.Mode = "reshade";
        cfg.GameDir = gameDir;
        cfg.Realms = mappings.Select(m => new ColorConfig.RealmEntry
        {
            Realm = m.Realm,
            Combo = m.Combo,
            PresetPath = m.PresetPath,
        }).ToList();
        cfg.Save();
        Console.WriteLine("Конфиг DBDColor сохранён (режим reshade).");
        return 0;
    }

    public static int ReShadeWatch(string[] args)
    {
        // reshade-watch [--once]
        var cfg = ColorConfig.Load();
        if (cfg.Mode != "reshade" || cfg.Realms.Count == 0)
        {
            Console.WriteLine("Конфиг не настроен на reshade. Сначала: DBDColor reshade-setup --game <папка> --presets ...");
            return 2;
        }
        bool once = args.Contains("--once");
        Console.WriteLine("Tier 2 (ReShade) — наблюдение за загрузочным экраном. Нажмите Ctrl+C для выхода.");
        int attempts = 0;
        while (true)
        {
            attempts++;
            int w = 1920, h = 1080;
            try
            {
                using var cap = new ScreenCapture(0, 0, w, h, "DISPLAY");
                var bgra = cap.Grab();
                if (bgra is not null)
                {
                    string? map = MapReader.DetectMapName(bgra, w, h);
                    var realm = map is null ? null : cfg.FindRealm(map);
                    if (realm is not null && map is not null)
                    {
                        Console.WriteLine($"[{attempts}] Карта: {map} -> реалм {realm.Realm}, комбо {realm.Combo.ToUpperInvariant()}");
                        ReShadeTier2.PressCombo(realm.Combo);
                        if (once) return 0;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Ошибка наблюдения: " + ex.Message);
            }
            if (once)
                return 0;
            Thread.Sleep(800);
        }
    }
}