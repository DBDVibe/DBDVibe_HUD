using System.Runtime.InteropServices;

namespace DBDColor;

/// <summary>
/// Tier 1: белый способ смены цветового профиля — гамма-LUT через SetDeviceGammaRamp.
/// Без инжекта, без ввода, без файлов игры. Восстановление исходных значений при выходе
/// и при сбое (watchdog).
/// </summary>
public static class GammaTier1
{
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool GetDeviceGammaRamp(IntPtr hdc, out GammaRamp lpRamp);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool SetDeviceGammaRamp(IntPtr hdc, ref GammaRamp lpRamp);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [StructLayout(LayoutKind.Sequential)]
    private struct GammaRamp
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ushort[] Red;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ushort[] Green;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ushort[] Blue;

        public static GammaRamp Create()
        {
            return new GammaRamp
            {
                Red = new ushort[256],
                Green = new ushort[256],
                Blue = new ushort[256],
            };
        }
    }

    private static ushort[]? _savedRamp;

    /// <summary>Сохраняет текущую гамма (для восстановления). Пытается GetDeviceGammaRamp; при неудаче — линейная.</summary>
    public static bool Save()
    {
        _savedRamp = new ushort[768];
        IntPtr dc = GetDC(IntPtr.Zero);
        if (dc != IntPtr.Zero)
        {
            try
            {
                if (GetDeviceGammaRamp(dc, out var ramps))
                {
                    Array.Copy(ramps.Red, 0, _savedRamp, 0, 256);
                    Array.Copy(ramps.Green, 0, _savedRamp, 256, 256);
                    Array.Copy(ramps.Blue, 0, _savedRamp, 512, 256);
                    return true;
                }
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }
        // Fallback: линейная гамма — безопасно восстанавливать, если чтение недоступно.
        for (int i = 0; i < 256; i++)
        {
            ushort v = (ushort)(i * 257);
            _savedRamp[i] = _savedRamp[256 + i] = _savedRamp[512 + i] = v;
        }
        return true;
    }

    /// <summary>Восстанавливает сохранённую гамма (или линейную, если не сохраняли).</summary>
    public static void Restore()
    {
        IntPtr dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return;
        try
        {
            var ramp = GammaRamp.Create();
            if (_savedRamp != null)
            {
                Array.Copy(_savedRamp, 0, ramp.Red, 0, 256);
                Array.Copy(_savedRamp, 256, ramp.Green, 0, 256);
                Array.Copy(_savedRamp, 512, ramp.Blue, 0, 256);
            }
            else
            {
                for (int i = 0; i < 256; i++)
                {
                    ushort v = (ushort)(i * 257);
                    ramp.Red[i] = ramp.Green[i] = ramp.Blue[i] = v;
                }
            }
            SetDeviceGammaRamp(dc, ref ramp);
        }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }

    /// <summary>
    /// Применяет профиль: насыщенность/контраст как параметр gamma curve.
    /// saturation &gt; 1 — ярче/насыщеннее (упрощённо — усиливаем каналы), &lt; 1 — мягче.
    /// </summary>
    public static bool Apply(float saturation, float contrast)
    {
        IntPtr dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try
        {
            var ramp = GammaRamp.Create();
            // базовая гамма — линейная скорректированная контрастом
            for (int i = 0; i < 256; i++)
            {
                float x = (i - 128f) * contrast + 128f;
                x = Math.Clamp(x, 0, 255);
                ushort v = (ushort)(x * 257);
                ramp.Red[i] = ramp.Green[i] = ramp.Blue[i] = v;
            }
            // насыщенность: раздвигаем каналы вокруг середины (грубое приближение)
            if (Math.Abs(saturation - 1f) > 0.01f)
            {
                for (int i = 0; i < 256; i++)
                {
                    float c = (i - 128f) * saturation + 128f;
                    c = Math.Clamp(c, 0, 255);
                    ramp.Red[i] = (ushort)(c * 257);
                }
            }
            return SetDeviceGammaRamp(dc, ref ramp);
        }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }
}