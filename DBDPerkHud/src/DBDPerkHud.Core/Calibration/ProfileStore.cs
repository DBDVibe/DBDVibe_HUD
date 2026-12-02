using System.Text.Json;

namespace DBDPerkHud.Core.Calibration;

/// <summary>Хранилище профилей калибровки в %APPDATA%\DBDPerkHud\profiles.json.</summary>
public sealed class ProfileStore
{
    private readonly string _path;
    private List<CalibrationProfile> _profiles = new();

    public ProfileStore(string? baseDir = null)
    {
        string dir = baseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDPerkHud");
        _path = Path.Combine(dir, "profiles.json");
        Load();
    }

    public IReadOnlyList<CalibrationProfile> Profiles => _profiles;

    public CalibrationProfile? Find(string id) =>
        _profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public CalibrationProfile? FindFor(int screenW, int screenH, string monitor) =>
        _profiles.FirstOrDefault(p => Math.Abs(p.ScreenWidth - screenW) <= 16
                                   && Math.Abs(p.ScreenHeight - screenH) <= 16
                                   && (string.IsNullOrEmpty(monitor) || string.Equals(p.Monitor, monitor, StringComparison.OrdinalIgnoreCase)));

    public void Upsert(CalibrationProfile profile)
    {
        int i = _profiles.FindIndex(p => string.Equals(p.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) _profiles[i] = profile;
        else _profiles.Add(profile);
        Save();
    }

    public void Remove(string id)
    {
        _profiles.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        Save();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                _profiles = JsonSerializer.Deserialize<List<CalibrationProfile>>(json) ?? new();
            }
        }
        catch (Exception) { _profiles = new(); }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_profiles, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }
    }
}