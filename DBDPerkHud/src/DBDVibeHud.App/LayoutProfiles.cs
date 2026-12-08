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

    /// <summary>Гарантирует, что базовый профиль «2560x1440» существует и равен переданному конфигу (создаёт один раз).</summary>
    public static void EnsureBase(LayoutSettings current)
    {
        string path = Path.Combine(Dir, BaseName + ".json");
        if (File.Exists(path))
            return;

        // Миграция на новый базовый «2560x1440»: наполняем его содержимым «Профиля 1»
        // (предыдущего рабочего) либо старого «Базовый», если «Профиля 1» нет.
        LayoutSettings? source = null;
        try
        {
            source = Load("Профиль 1") ?? Load("Базовый");
        }
        catch (Exception)
        {
            // не критично — ниже используем current
        }

        if (Save(BaseName, source ?? current))
        {
            // Перенос завершён: старые «Профиль 1» и «Базовый» вытеснены базовым
            // «2560x1440» — удаляем их файлы, чтобы не висели в списке профилей.
            foreach (string old in new[] { "Базовый", "Профиль 1" })
            {
                try
                {
                    string oldPath = Path.Combine(Dir, old + ".json");
                    if (File.Exists(oldPath))
                        File.Delete(oldPath);
                }
                catch (Exception)
                {
                    // не критично
                }
            }
        }
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        string cleaned = new string(chars).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "profile" : cleaned;
    }
}