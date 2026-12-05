using System.IO;
using System.Text.Json;

namespace DBDPerkHud.App;

/// <summary>Настройки приложения в %APPDATA%\DBDPerkHud\config.json.</summary>
public sealed class AppSettings
{
    public string HotkeyShow { get; set; } = "f2";
    public string HotkeyCapture { get; set; } = "f4";
    /// <summary>
    /// Режим регистрации горячих клавиш:
    /// "global" — RegisterHotKey перехватывает клавиши во всей системе (по умолчанию, как раньше);
    /// "game" — низкоуровневый крючок срабатывает только когда активна игра (F2/F4 не заняты в других приложениях).
    /// </summary>
    public string HotkeyMode { get; set; } = "global";
    /// <summary>Язык интерфейса: "ru" или "en".</summary>
    public string Language { get; set; } = "ru";
    /// <summary>Запускать приложение свёрнутым в трей (без окна настроек).</summary>
    public bool StartMinimized { get; set; }
    public bool HideFromCapture { get; set; }
    public float Opacity { get; set; } = 1f;
    public float Scale { get; set; } = 1f;
    /// <summary>Сколько миллисекунд панель видна после F2 (0 — не скрывать).</summary>
    public int ShowDurationMs { get; set; } = 5000;
    /// <summary>После автоскрытия очищать буфер захвата (повторный F2 не покажет старое).</summary>
    public bool AutoClearBuffer { get; set; }

    /// <summary>Показывать растворяющийся логотип при запуске.</summary>
    public bool ShowStartupLogo { get; set; } = true;
    /// <summary>Играть приятный короткий сигнал при запуске.</summary>
    public bool StartupSound { get; set; } = true;

    /// <summary>Раскладка: зона строк scoreboard + 4 панели (Пользователь + игроки 2..4).</summary>
    public LayoutSettings Layout { get; set; } = new();

    /// <summary>Имя активного профиля раскладки (файл в %APPDATA%\DBDPerkHud\layouts).</summary>
    public string ActiveLayout { get; set; } = LayoutProfiles.BaseName;

    /// <summary>Последний выбранный PNG для редактора раскладки (чтобы не выбирать заново).</summary>
    public string LastLayoutPng { get; set; } = "";

    private static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDPerkHud", "config.json");

    public static AppSettings Load()
    {
        AppSettings settings;
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
            else
            {
                settings = new AppSettings();
            }
        }
        catch (Exception)
        {
            // повреждённый конфиг — начинаем с дефолтов
            settings = new AppSettings();
        }

        // Раскладка в config — legacy/migration. Источник истины — файл активного профиля.
        settings.Layout ??= new LayoutSettings();
        settings.Layout.Normalize();
        if (string.IsNullOrWhiteSpace(settings.ActiveLayout))
            settings.ActiveLayout = LayoutProfiles.BaseName;

        Loc.Lang = string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";

        // «Базовый» создаётся из текущего (legacy) Layout при первом запуске.
        LayoutProfiles.EnsureBase(settings.Layout);

        // Загружаем активный профиль из файла — это и есть рабочая раскладка (не фантом из config).
        var active = LayoutProfiles.Load(settings.ActiveLayout);
        if (active != null)
        {
            settings.Layout = active;
        }
        else
        {
            // Активный профиль удалён/не найден — откатываемся на «Базовый».
            settings.ActiveLayout = LayoutProfiles.BaseName;
            var fallback = LayoutProfiles.Load(LayoutProfiles.BaseName);
            if (fallback != null)
                settings.Layout = fallback;
        }

        // Профиль — источник непрозрачности и времени показа (deserialization может их не иметь).
        if (settings.Layout.Opacity <= 0)
            settings.Layout.Opacity = settings.Opacity > 0 ? settings.Opacity : 1f;
        settings.Opacity = settings.Layout.Opacity;
        if (settings.Layout.ShowDurationMs < 0)
            settings.Layout.ShowDurationMs = settings.ShowDurationMs;
        settings.ShowDurationMs = settings.Layout.ShowDurationMs;

        return settings;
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