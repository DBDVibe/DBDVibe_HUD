using System.Text.Json;

namespace DBDColor;

/// <summary>
/// Конфигурация DBD Color: маппинг реалм -> цветовой/ReShade-профиль.
/// Файл: %APPDATA%\DBDColor\config.json
/// </summary>
public sealed class ColorConfig
{
    public string Mode { get; set; } = "manual"; // manual | gamma | reshade
    public string GameDir { get; set; } = "";
    public float Saturation { get; set; } = 1.15f;
    public float Contrast { get; set; } = 1.05f;
    public List<RealmEntry> Realms { get; set; } = new();

    public sealed class RealmEntry
    {
        public string Realm { get; set; } = "";
        /// <summary>Для reshade: комбинация, назначенная пресету (ctr+alt+f1 и т.п.).</summary>
        public string Combo { get; set; } = "";
        /// <summary>Путь к ReShade-пресету для реалма.</summary>
        public string PresetPath { get; set; } = "";
    }

    private static string PathConfig => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDColor", "config.json");

    public static ColorConfig Load()
    {
        try
        {
            if (File.Exists(PathConfig))
                return JsonSerializer.Deserialize<ColorConfig>(File.ReadAllText(PathConfig)) ?? new ColorConfig();
        }
        catch (Exception) { }
        return new ColorConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathConfig)!);
            File.WriteAllText(PathConfig, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }
    }

    public RealmEntry? FindRealm(string mapName)
    {
        var lower = mapName.ToLowerInvariant();
        return Realms.FirstOrDefault(r =>
            r.Realm.Length > 0 && lower.Contains(r.Realm.ToLowerInvariant(), StringComparison.Ordinal));
    }
}