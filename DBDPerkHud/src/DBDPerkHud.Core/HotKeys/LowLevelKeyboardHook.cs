using System.Runtime.InteropServices;
using DBDPerkHud.Core.Interop;

namespace DBDPerkHud.Core.HotKeys;

/// <summary>
/// Низкоуровневый крючок клавиатуры (WH_KEYBOARD_LL) с фильтром по активному окну.
/// Используется в режиме "game": перехватывает только клавиши целевого действия,
/// когда окно под фокусом принадлежит игре (или разрешённому процессу).
/// В остальных приложениях клавиши не трогает — F2/F4 остаются доступны играм.
/// </summary>
public sealed class LowLevelKeyboardHook : IDisposable
{
    private const int HC_ACTION = 0;

    private readonly IntPtr _hook;
    private readonly Native.LowLevelKeyboardProc _proc; // GC-корень, иначе delegate соберёт сборщик

    /// <summary>Подписка на нажатие клавиши (vkCode), когда активен включённый процесс.</summary>
    public event Action<uint>? KeyPressed;

    /// <summary>
    /// Имена процессов (без .exe), при активации которых крючок срабатывает.
    /// Пустой список — срабатывать при любом активном окне (не глобальный перехват,
    /// а только по клавишам внутри наших действий).
    /// </summary>
    public Func<IReadOnlyCollection<string>> GetAllowedProcesses { get; set; } = () => Array.Empty<string>();

    public LowLevelKeyboardHook()
    {
        _proc = HookProc;
        _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc,
            Marshal.GetHINSTANCE(typeof(LowLevelKeyboardHook).Module), 0);
        if (_hook == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"SetWindowsHookEx WH_KEYBOARD_LL failed err={err} (0x{err:X8})");
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= HC_ACTION && (wParam == (IntPtr)Native.WM_KEYDOWN || wParam == (IntPtr)Native.WM_SYSKEYDOWN))
        {
            var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if (IsAllowedForeground())
                KeyPressed?.Invoke(data.vkCode);
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private bool IsAllowedForeground()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return false;
        Native.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == 0)
            return false;

        var allowed = GetAllowedProcesses();
        if (allowed == null || allowed.Count == 0)
            return true; // без фильтра — при любом активном окне

        string? exe = GetProcessName(pid, fg);
        if (string.IsNullOrEmpty(exe))
            return false;
        string name = Path.GetFileNameWithoutExtension(exe);
        foreach (var a in allowed)
            if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static string? GetProcessName(uint pid, IntPtr fg)
    {
        // Быстрый путь: имя исполняемого файла процесса через QueryFullProcessImageName.
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        IntPtr h = Native.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero)
            return null;
        try
        {
            var sb = new System.Text.StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            if (Native.QueryFullProcessImageName(h, 0, sb, ref size))
                return sb.ToString();
            return null;
        }
        finally
        {
            Native.CloseHandle(h);
        }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
            Native.UnhookWindowsHookEx(_hook);
    }
}