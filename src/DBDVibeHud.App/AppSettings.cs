using System.IO;
using System.Text.Json;

namespace DBDVibeHud.App;

/// <summary>Настройки приложения в %APPDATA%\DBDVibeHud\config.json.</summary>
public sealed class AppSettings
{
    public string HotkeyShow { get; set; } = "f2";
    public string HotkeyCapture { get; set; } = "f4";
    /// <summary>
    /// Режим регистрации горячих клавиш:
    /// "game" (по умолчанию) — низкоуровневый крючок срабатывает только когда активна игра
    ///     (F2/F4 свободны в других приложениях);
    /// "global" — RegisterHotKey перехватывает клавиши во всей системе.
    /// </summary>
    public string HotkeyMode { get; set; } = "game";
    /// <summary>
    /// Режим захвата: "auto" (по умолчанию) — снимок снимается сам при открытии меню игры
    /// (клавиша MenuKey), ручная клавиша захвата не нужна; "manual" — как раньше, по хоткею захвата.
    /// </summary>
    public string CaptureMode { get; set; } = "auto";
    /// <summary>Клавиша открытия меню/таблицы в игре для автозахвата (по умолчанию Tab).</summary>
    public string MenuKey { get; set; } = "tab";
    /// <summary>Сколько миллисекунд нужно удерживать MenuKey для автозахвата (150–1500).</summary>
    public int AutoCaptureDelayMs { get; set; } = 300;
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
    /// <summary>
    /// Лимит показов: после N нажатий «Показ» (F2 / ▶ в редакторе) снимок очищается.
    /// Минимум 1 (0 больше не используется — «без лимита» задаётся снятым чекбоксом очистки).
    /// </summary>
    public int ShowLimit { get; set; } = 0;
    /// <summary>Через сколько минут после захвата автоматически очищать снимок (0 — без таймера).</summary>
    public int AutoClearMinutes { get; set; } = 20;

    /// <summary>Показывать уведомления Windows (всплывающие подсказки трея).</summary>
    public bool ShowNotifications { get; set; } = true;

    /// <summary>Показывать растворяющийся логотип при запуске.</summary>
    public bool ShowStartupLogo { get; set; } = true;
    /// <summary>Играть приятный короткий сигнал при запуске.</summary>
    public bool StartupSound { get; set; } = true;

    /// <summary>Раскладка: зона строк scoreboard + 4 панели (Пользователь + игроки 2..4).</summary>
    public LayoutSettings Layout { get; set; } = new();

    /// <summary>Имя активного профиля раскладки (файл в %APPDATA%\DBDVibeHud\layouts).</summary>
    public string ActiveLayout { get; set; } = LayoutProfiles.BaseName;

    /// <summary>Устаревшее глобальное предпочтение «Панели/Фигуры» (до того, как режим стал частью
    /// профиля). Читается один раз при загрузке для переноса в Layout.ZoneMode активного профиля;
    /// после переноса = null и в конфиг больше не пишется.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ZoneModePreference { get; set; }

    /// <summary>Последний выбранный PNG для редактора раскладки (чтобы не выбирать заново).</summary>
    public string LastLayoutPng { get; set; } = "";

    private static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDVibeHud", "config.json");

    /// <summary>Переносит старую папку данных в новую (переименование приложения), если новая пуста.</summary>
    private static void MigrateDataDir(string oldName, string newName)
    {
        try
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string oldDir = Path.Combine(appData, oldName);
            string newDir = Path.Combine(appData, newName);
            if (!Directory.Exists(oldDir))
                return;
            if (Directory.Exists(newDir) && Directory.GetFiles(newDir, "*", SearchOption.AllDirectories).Length > 0)
                return;
            Directory.CreateDirectory(newDir);
            foreach (var file in Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(oldDir, file);
                string dest = Path.Combine(newDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, overwrite: true);
            }
        }
        catch (Exception)
        {
            // миграция не критична — данные останутся в старой папке
        }
    }

    public static AppSettings Load()
    {
        // Миграция данных: приложения переименовано DBD Perk HUD → DBDVibe HUD.
        // Переносим старую папку данных, если новая ещё не создана.
        MigrateDataDir("DBDPerkHud", "DBDVibeHud");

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

        // Захват: значение по умолчанию — авто; неизвестное/пустое приводим к нему.
        if (!string.Equals(settings.CaptureMode, "manual", StringComparison.OrdinalIgnoreCase))
            settings.CaptureMode = "auto";
        if (string.IsNullOrWhiteSpace(settings.MenuKey))
            settings.MenuKey = "tab";

        // Лимит показов — минимум 1 (старое значение 0 больше не поддерживается).
        // Таймер автоочистки снимка — от 0 (выключен) до 240 минут.
        settings.AutoClearMinutes = Math.Clamp(settings.AutoClearMinutes, 0, 240);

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

        // Режим областей («Панели»/«Фигуры») — часть профиля: settings.Layout уже загружен
        // из файла активного профиля вместе со своим ZoneMode. Старое глобальное предпочтение
        // (если осталось в конфиге от прошлых версий) один раз переносим в активный профиль
        // и убираем из конфига.
        if (settings.ZoneModePreference is 0 or 1)
        {
            settings.Layout.ZoneMode = settings.ZoneModePreference.Value;
            settings.Layout.Normalize();
            LayoutProfiles.SaveZoneMode(settings.ActiveLayout, settings.Layout.ZoneMode);
            settings.ZoneModePreference = null;
            settings.Save();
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
