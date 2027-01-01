using System.IO;
using System.Text.Json;

namespace DBDVibeHud.App;

/// <summary>
/// Профили раскладок: каждый профиль — отдельный JSON в %APPDATA%\DBDVibeHud\layouts.
/// Профиль «Базовый» создаётся из текущего конфига и всегда доступен.
/// </summary>
public static class LayoutProfiles
{
    public const string BaseName = "2560x1440";

    /// <summary>«Базовый» — эталон: редактирование уводится в новый профиль.</summary>
    public static bool IsBase(string name) =>
        string.Equals(name, BaseName, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Следующее свободное имя вида «Профиль N» (локальная «Profile N»).</summary>
    public static string NextFreeName()
    {
        var used = new HashSet<string>(List(), StringComparer.CurrentCultureIgnoreCase);
        for (int i = 1; i < 1000; i++)
        {
            string name = Loc.F("Профиль {0}", i);
            if (!used.Contains(name))
                return name;
        }
        return Loc.F("Профиль {0}", Guid.NewGuid().ToString("N")[..6]);
    }

    private static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDVibeHud", "layouts");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Список имён профилей (без расширения), «Базовый» первым.</summary>
    public static List<string> List()
    {
        var result = new List<string>();
        try
        {
            Directory.CreateDirectory(Dir);
            result = Directory.GetFiles(Dir, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!)
                .ToList();
        }
        catch (Exception)
        {
            // не критично
        }
        result.Sort(StringComparer.CurrentCultureIgnoreCase);
        if (result.Remove(BaseName))
            result.Insert(0, BaseName);
        return result;
    }

    public static LayoutSettings? Load(string name)
    {
        try
        {
            string path = Path.Combine(Dir, Sanitize(name) + ".json");
            if (!File.Exists(path))
                return null;
            var json = File.ReadAllText(path);
            var layout = JsonSerializer.Deserialize<LayoutSettings>(json);
            layout?.Normalize();
            return layout;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool Save(string name, LayoutSettings layout)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string path = Path.Combine(Dir, Sanitize(name) + ".json");
            File.WriteAllText(path, JsonSerializer.Serialize(layout, JsonOptions));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Записывает в файл профиля ТОЛЬКО режим зон («Панели»/«Фигуры»), не трогая
    /// остальную раскладку. Режим — часть профиля и применяется сразу (в отличие от правок
    /// в координаторе, которые ждут «Сохранить»), поэтому его сохраняют отдельно.
    /// Рядом могут быть несохранённые правки редактора — они не должны попасть в файл.</summary>
    public static bool SaveZoneMode(string name, int zoneMode)
    {
        var layout = Load(name);
        if (layout == null)
            return false;
        layout.ZoneMode = zoneMode == 1 ? 1 : 0;
        return Save(name, layout);
    }

    public static bool Delete(string name)
    {
        if (IsBase(name))
            return false; // базовый не удаляем
        try
        {
            string path = Path.Combine(Dir, Sanitize(name) + ".json");
            if (!File.Exists(path))
                return false;
            File.Delete(path);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Переименовывает профиль. Возвращает false, если имя занято или пустое.</summary>
    public static bool Rename(string oldName, string newName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(newName))
                return false;
            oldName = Sanitize(oldName);
            string newCleaned = Sanitize(newName);
            if (string.Equals(oldName, newCleaned, StringComparison.CurrentCultureIgnoreCase))
                return true; // без изменений

            string oldPath = Path.Combine(Dir, oldName + ".json");
            if (!File.Exists(oldPath))
                return false;
            string newPath = Path.Combine(Dir, newCleaned + ".json");
            if (File.Exists(newPath))
                return false; // целевое имя занято
            File.Move(oldPath, newPath);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Гарантирует, что базовый профиль «2560x1440» существует (создаёт один раз из вшитого эталона).
    /// НЕ перезаписывает существующий файл: пользовательская раскладка (или её отсутствие) сохраняется —
    /// это исключает «сброс» раскладки при каждом запуске (раньше сравнивали количество ручных зон
    /// с эталоном и молча перезаписывали файл базы).</summary>
    public static void EnsureBase(LayoutSettings current)
    {
        string path = Path.Combine(Dir, BaseName + ".json");
        if (File.Exists(path))
            return; // файл уже есть — не трогаем пользовательскую раскладку

        // Новая машина: создаём базовый из эталона, вшитого в ресурсы приложения.
        Save(BaseName, LoadEmbeddedBase() ?? current);
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        string cleaned = new string(chars).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "profile" : cleaned;
    }

    /// <summary>Эталонный базовый профиль, вшитый в ресурсы приложения (наш «2560x1440»).</summary>
    private static LayoutSettings? LoadEmbeddedBase()
    {
        try
        {
            using var s = typeof(LayoutProfiles).Assembly
                .GetManifestResourceStream("DBDVibeHud.App.Resources.base_layout.json");
            if (s == null)
                return null;
            using var r = new System.IO.StreamReader(s);
            var layout = System.Text.Json.JsonSerializer.Deserialize<LayoutSettings>(r.ReadToEnd());
            layout?.Normalize();
            return layout;
        }
        catch (Exception)
        {
            return null;
        }
    }
}