using System.Runtime.InteropServices;
using DBDVibeHud.Core.Interop;

namespace DBDVibeHud.Core.Capture;

/// <summary>Захват области экрана конкретного монитора через BitBlt в постоянный DIB section.</summary>
public sealed class ScreenCapture : IDisposable
{
    private readonly IntPtr _screenDc;
    private readonly IntPtr _memDc;
    private IntPtr _dib;
    private IntPtr _oldBitmap;
    private readonly int _roiX0, _roiY0;
    private readonly int _width, _height;
    private readonly Native.BITMAPINFO _bmi;
    private readonly byte[] _buffer;

    /// <summary>Геометрия монитора (физические пиксели).</summary>
    public static (int Left, int Top, int Width, int Height)? GetMonitorBounds(IntPtr hwnd)
    {
        IntPtr mon = Native.MonitorFromWindow(hwnd, 2 /*MONITOR_DEFAULTTONEAREST*/);
        if (mon == IntPtr.Zero)
            return null;
        var mi = new Native.MONITORINFO();
        mi.cbSize = (uint)Marshal.SizeOf<Native.MONITORINFO>();
        if (!Native.GetMonitorInfo(mon, ref mi))
            return null;
        return (mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Width, mi.rcMonitor.Height);
    }

    /// <summary>
    /// Создаёт захватчик области монитора. Координаты roi заданы в системных пикселях
    /// (уже с учётом левого-верхнего угла монитора), обычно это монитор игры.
    /// </summary>
    public ScreenCapture(int roiX, int roiY, int width, int height, string deviceName)
    {
        _roiX0 = roiX;
        _roiY0 = roiY;
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
        _screenDc = Native.CreateDC("DISPLAY", deviceName, null, IntPtr.Zero);
        if (_screenDc == IntPtr.Zero)
            throw new InvalidOperationException("CreateDC('DISPLAY') failed");
        _memDc = Native.CreateCompatibleDC(_screenDc);

        _bmi = new Native.BITMAPINFO
        {
            bmiHeader = new Native.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
                biWidth = _width,
                biHeight = -_height, // top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            },
            bmiColors = new uint[3],
        };
        _dib = Native.CreateDIBSection(_memDc, ref _bmi, 0, out _, IntPtr.Zero, 0);
        if (_dib == IntPtr.Zero)
            throw new InvalidOperationException("CreateDIBSection failed");
        _oldBitmap = Native.SelectObject(_memDc, _dib);
        _buffer = new byte[_width * _height * 4];
    }

    /// <summary>Снимает текущий кадр ROI. Возвращает BGRA top-down байты (длина w*h*4) или null при ошибке.</summary>
    public byte[]? Grab()
    {
        bool ok = Native.BitBlt(_memDc, 0, 0, _width, _height, _screenDc, _roiX0, _roiY0, Native.SRCCOPY);
        if (!ok)
            return null;
        var bmi = _bmi;
        uint lines = Native.GetDIBits(_memDc, _dib, 0, (uint)_height, _buffer, ref bmi, 0);
        return lines == 0 ? null : _buffer;
    }

    public int Width => _width;
    public int Height => _height;
    public int RoiX0 => _roiX0;
    public int RoiY0 => _roiY0;

    public void Dispose()
    {
        if (_memDc != IntPtr.Zero && _oldBitmap != IntPtr.Zero)
            Native.SelectObject(_memDc, _oldBitmap);
        if (_dib != IntPtr.Zero)
        {
            Native.DeleteObject(_dib);
            _dib = IntPtr.Zero;
        }
        if (_memDc != IntPtr.Zero)
        {
            Native.DeleteDC(_memDc);
        }
        if (_screenDc != IntPtr.Zero)
        {
            Native.DeleteDC(_screenDc);
        }
    }
}