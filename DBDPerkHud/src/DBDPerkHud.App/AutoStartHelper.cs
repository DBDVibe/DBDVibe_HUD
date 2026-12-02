using Microsoft.Win32;

namespace DBDPerkHud.App;

/// <summary>Автозапуск через HKCU Run (без прав администратора).</summary>
public static class AutoStartHelper
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DBDPerkHud";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(ValueName) is string s && s.Length > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void Enable()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
            string exe = Environment.ProcessPath ?? Application.ExecutablePath;
            key?.SetValue(ValueName, $"\"{exe}\"");
        }
        catch (Exception)
        {
            // не критично
        }
    }

    public static void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            key?.DeleteValue(ValueName, false);
        }
        catch (Exception)
        {
            // не критично
        }
    }
}