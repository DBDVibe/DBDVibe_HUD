using System.Diagnostics;
using System.Runtime.InteropServices;
using DBDPerkHud.Core.Interop;

namespace DBDPerkHud.Core.Watcher;

/// <summary>
/// Следит за сменой активного окна через SetWinEventHook (без таймеров и опросов).
/// Сигналит, когда игра DBD получает фокус и когда его теряет; при закрытии окна игры —
/// событие очистки.
/// </summary>
public sealed class GameWatcher : IDisposable
{
    public const string GameWindowClass = "UnrealWindow";

    private readonly object _lock = new();
    private IntPtr _hook = IntPtr.Zero;
    private IntPtr _destroyHook = IntPtr.Zero;
    private Native.WinEventDelegate? _delegate;      // держим ссылку, чтобы GC не снёс
    private Native.WinEventDelegate? _destroyDelegate;
    private IntPtr _lastGameHwnd = IntPtr.Zero;
    private bool _disposed;

    public event Action? GameFocused;
    public event Action? GameLostFocus;
    public event Action? GameClosed;

    public bool IsGameActive { get; private set; }

    public GameWatcher()
    {
        _delegate = OnWinEvent;
        _hook = Native.SetWinEventHook(
            0x0003, 0x0003, IntPtr.Zero, _delegate, 0, 0, // EVENT_SYSTEM_FOREGROUND
            0x0000 | 0x0002);                             // WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS
        // Второй хук: уничтожение окна (EVENT_OBJECT_DESTROY)
        _destroyDelegate = OnDestroyEvent;
        _destroyHook = Native.SetWinEventHook(
            0x8001, 0x8001, IntPtr.Zero, _destroyDelegate, 0, 0, // EVENT_OBJECT_DESTROY
            0x0000 | 0x0002);
    }

    /// <summary>Проверяет, является ли активное окно игрой DBD.</summary>
    public static bool IsForegroundGame()
    {
        IntPtr hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return false;
        return IsGameWindow(hwnd);
    }

    private static bool IsGameWindow(IntPtr hwnd)
    {
        uint threadId = Native.GetWindowThreadProcessId(hwnd, out uint pid);
        _ = threadId; // возврат — идентификатор потока; PID приходит через out
        if (pid == 0)
            return false;
        string? name = GetProcessName(pid);
        return string.Equals(name, "DeadByDaylight.exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "DeadByDaylightEGS.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Имя процесса по PID через PROCESS_QUERY_LIMITED_INFORMATION (без чтения памяти).</summary>
    public static string? GetProcessName(uint pid)
    {
        IntPtr h = Native.OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
        if (h == IntPtr.Zero)
            return null;
        try
        {
            var sb = new System.Text.StringBuilder(520);
            uint size = (uint)sb.Capacity;
            if (!Native.QueryFullProcessImageName(h, 0, sb, ref size))
                return null;
            return System.IO.Path.GetFileName(sb.ToString());
        }
        finally
        {
            Native.CloseHandle(h);
        }
    }

    private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (eventType != 0x0003) // EVENT_SYSTEM_FOREGROUND
            return;
        bool isGame = hwnd != IntPtr.Zero && IsGameWindow(hwnd);
        lock (_lock)
        {
            if (isGame == IsGameActive && hwnd == _lastGameHwnd)
                return;
            _lastGameHwnd = isGame ? hwnd : IntPtr.Zero;
            IsGameActive = isGame;
        }

        try
        {
            if (isGame)
                GameFocused?.Invoke();
            else
                GameLostFocus?.Invoke();
        }
        catch (Exception)
        {
            // не даём ошибке наблюдателя сломать программу
        }
    }

    private void OnDestroyEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        // idObject 0 (OBJID_WINDOW) — уничтожение окна.
        if (eventType != 0x8001 || idObject != 0)
            return;
        lock (_lock)
        {
            if (_lastGameHwnd == IntPtr.Zero || hwnd != _lastGameHwnd)
                return;
            _lastGameHwnd = IntPtr.Zero;
            if (!IsGameActive)
                return;
            IsGameActive = false;
        }
        try { GameClosed?.Invoke(); } catch (Exception) { }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_hook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(_hook);
                _hook = IntPtr.Zero;
            }
            if (_destroyHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(_destroyHook);
                _destroyHook = IntPtr.Zero;
            }
        }
    }
}