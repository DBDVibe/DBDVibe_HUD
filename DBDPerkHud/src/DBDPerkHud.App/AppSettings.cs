using System.Text.Json;

namespace DBDPerkHud.App;

/// <summary>Настройки приложения в %APPDATA%\DBDPerkHud\config.json.</summary>
public sealed class AppSettings
{
    public string HotkeyCalibrate { get; set; } = "ctrl+alt+f11";
    public string HotkeyToggle { get; set; } = "ctrl+alt+f12";
    public string HotkeyClear { get; set; } = "ctrl+alt+f10";
    public string HotkeyShow { get; set; } = "f2";
    public bool AutoStart { get; set; }
    public bool HideFromCapture { get; set; }
    public float Opacity { get; set; } = 1f;
    public float Scale { get; set; } = 1f;
    public bool ShowPortraits { get; set; } = true;
    public int PanelX { get; set; } = 0;
    public int PanelY { get; set; } = 0;
    public bool PanelPositionSet { get; set; }
    /// <summary>Сколько миллисекунд панель видна после F2 (0 — не скрывать).</summary>
    public int ShowDurationMs { get; set; } = 5000;

    private static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDPerkHud", "config.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch (Exception)
        {
            // повреждённый конфиг — начинаем с дефолтов
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // не критично
        }
    }
}