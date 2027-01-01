using System.Runtime.InteropServices;
using DBDVibeHud.Core.Interop;

namespace DBDVibeHud.Core.HotKeys;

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

    /// <summary>Подписка на отпускание клавиши (vkCode), когда активен включённый процесс.</summary>
    public event Action<uint>? KeyReleased;

    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12; // Alt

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
        if (nCode >= HC_ACTION)
        {
            int msg = wParam.ToInt32();
            bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
            bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
            if ((down || up) && IsAllowedForeground())
            {
                var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                if (down)
                    KeyPressed?.Invoke(data.vkCode);
                else
                    KeyReleased?.Invoke(data.vkCode);
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    /// <summary>Зажат ли сейчас Shift/Ctrl/Alt (нужно, чтобы Alt+Tab не считался открытием меню).</summary>
    public static bool AnyModifierDown() =>
        IsDown(VK_SHIFT) || IsDown(VK_CONTROL) || IsDown(VK_MENU);

    private const uint HK_MOD_ALT = 0x1;
    private const uint HK_MOD_CONTROL = 0x2;
    private const uint HK_MOD_SHIFT = 0x4;

    /// <summary>Совпадает ли текущее состояние Shift/Ctrl/Alt с модификаторами хоткея.
    /// Нужно для автозахвата: комбинация вида Ctrl+F3 должна ловиться, а «чистая» клавиша —
    /// не срабатывать, если игрок удерживает модификатор (например, при Alt+Tab).</summary>
    public static bool ModifiersMatch(uint hotkeyMods)
    {
        bool wantAlt = (hotkeyMods & HK_MOD_ALT) != 0;
        bool wantCtrl = (hotkeyMods & HK_MOD_CONTROL) != 0;
        bool wantShift = (hotkeyMods & HK_MOD_SHIFT) != 0;
        return IsDown(VK_MENU) == wantAlt
            && IsDown(VK_CONTROL) == wantCtrl
            && IsDown(VK_SHIFT) == wantShift;
    }

    private static bool IsDown(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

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