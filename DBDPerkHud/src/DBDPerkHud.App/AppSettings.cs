using System.Text.Json;

namespace DBDPerkHud.App;

/// <summary>Настройки приложения в %APPDATA%\DBDPerkHud\config.json.</summary>
public sealed class AppSettings
{
    public string HotkeyShow { get; set; } = "f2";
    public string HotkeyCapture { get; set; } = "f4";
    public bool HideFromCapture { get; set; }
    public float Opacity { get; set; } = 1f;
    public float Scale { get; set; } = 1f;
    /// <summary>Сколько миллисекунд панель видна после F2 (0 — не скрывать).</summary>
    public int ShowDurationMs { get; set; } = 5000;
    /// <summary>После автоскрытия очищать буфер захвата (повторный F2 не покажет старое).</summary>
    public bool AutoClearBuffer { get; set; }
    /// <summary>Скорость анимации появления/скрытия: 0..100. 100 = мгновенно, без анимации.</summary>
    public int AnimateSpeed { get; set; } = 50;

    /// <summary>Раскладка: регион вырезки строк + позиции трёх панелей (игроки 2..4).</summary>
    public LayoutSettings Layout { get; set; } = new();

    /// <summary>Последний выбранный PNG для редактора раскладки (чтобы не выбирать заново).</summary>
    public string LastLayoutPng { get; set; } = "";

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