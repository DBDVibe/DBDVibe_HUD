using System.Runtime.InteropServices;
using DBDVibeHud.Core.Interop;

namespace DBDVibeHud.Core.HotKeys;

/// <summary>
/// Низкоуровневый крючок мыши (WH_MOUSE_LL) с фильтром по активному окну: сообщает о нажатиях
/// кнопок и прокрутке, только когда окно под фокусом принадлежит разрешённому процессу.
/// Нажатия не блокируются и не изменяются — CallNextHookEx вызывается всегда.
/// Кнопки и прокрутка приходят псевдо-VK из HotKeyManager (VkMouseLeft..VkTiltRight).
/// </summary>
public sealed class LowLevelMouseHook : IDisposable
{
    private const int HC_ACTION = 0;

    private readonly IntPtr _hook;
    private readonly Native.LowLevelKeyboardProc _proc; // GC-корень, иначе delegate соберёт сборщик

    /// <summary>Нажатие кнопки мыши или прокрутка (псевдо-VK), когда активен разрешённый процесс.</summary>
    public event Action<uint>? ButtonPressed;

    /// <summary>Отпускание кнопки мыши (псевдо-VK), когда активен разрешённый процесс.</summary>
    public event Action<uint>? ButtonReleased;

    /// <summary>Имена процессов (без .exe), при активации которых крючок срабатывает.
    /// Пустой список — при любом активном окне.</summary>
    public Func<IReadOnlyCollection<string>> GetAllowedProcesses { get; set; } = () => Array.Empty<string>();

    public LowLevelMouseHook()
    {
        _proc = HookProc;
        _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc,
            Marshal.GetHINSTANCE(typeof(LowLevelMouseHook).Module), 0);
        if (_hook == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"SetWindowsHookEx WH_MOUSE_LL failed err={err} (0x{err:X8})");
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= HC_ACTION && IsAllowedForeground())
        {
            int msg = wParam.ToInt32();
            var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
            uint code = 0;
            bool down = false;
            switch (msg)
            {
                case Native.WM_LBUTTONDOWN: code = HotKeyManager.VkMouseLeft; down = true; break;
                case Native.WM_LBUTTONUP: code = HotKeyManager.VkMouseLeft; break;
                case Native.WM_RBUTTONDOWN: code = HotKeyManager.VkMouseRight; down = true; break;
                case Native.WM_RBUTTONUP: code = HotKeyManager.VkMouseRight; break;
                case Native.WM_MBUTTONDOWN: code = HotKeyManager.VkMouseMiddle; down = true; break;
                case Native.WM_MBUTTONUP: code = HotKeyManager.VkMouseMiddle; break;
                case Native.WM_XBUTTONDOWN:
                case Native.WM_XBUTTONUP:
                {
                    int xbtn = (int)((data.mouseData >> 16) & 0xFFFF);
                    code = xbtn == 1 ? HotKeyManager.VkMouseX1
                        : xbtn == 2 ? HotKeyManager.VkMouseX2 : 0;
                    down = msg == Native.WM_XBUTTONDOWN;
                    break;
                }
                case Native.WM_MOUSEWHEEL:
                {
                    int delta = unchecked((short)((data.mouseData >> 16) & 0xFFFF));
                    if (delta == 0)
                        break;
                    code = delta > 0 ? HotKeyManager.VkWheelUp : HotKeyManager.VkWheelDown;
                    down = true;
                    break;
                }
                case Native.WM_MOUSEHWHEEL:
                {
                    int delta = unchecked((short)((data.mouseData >> 16) & 0xFFFF));
                    if (delta == 0)
                        break;
                    code = delta > 0 ? HotKeyManager.VkTiltRight : HotKeyManager.VkTiltLeft;
                    down = true;
                    break;
                }
            }

            if (code != 0)
            {
                if (down)
                    ButtonPressed?.Invoke(code);
                else
                    ButtonReleased?.Invoke(code);
            }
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
            return true;

        string? exe = GetProcessName(pid);
        if (string.IsNullOrEmpty(exe))
            return false;
        string name = Path.GetFileNameWithoutExtension(exe);
        foreach (var a in allowed)
            if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static string? GetProcessName(uint pid)
    {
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
