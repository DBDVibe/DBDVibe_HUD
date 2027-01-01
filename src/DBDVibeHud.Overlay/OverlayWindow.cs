using System.Drawing;
using System.Runtime.InteropServices;
using DBDVibeHud.Core.Interop;

namespace DBDVibeHud.Overlay;

/// <summary>
/// Прозрачное click-through окно поверх игры. Создаётся в отдельном потоке с собственным
/// message pump; обновление — только из потока-владельца через PostMessage(WM_APP_RENDER).
/// Клики и клавиатура проходят сквозь (HTTRANSPARENT / WS_EX_TRANSPARENT | NOACTIVATE).
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private const uint WS_POPUP = 0x80000000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint WM_APP_RENDER = 0x8000;
    private const uint WM_APP_VISIBLE = 0x8001;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_DESTROY = 0x0002;
    private const uint WM_NCHITTEST = 0x0084;
    private const uint WM_EXITSIZEMOVE = 0x0232;
    private const int HTTRANSPARENT = -1;
    private const int HTCAPTION = 2;
    private const uint HWND_TOPMOST = 0xFFFFFFFF;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
    private const uint WDA_NONE = 0x00000000;

    private readonly object _lock = new();
    private Thread? _thread;
    private bool _disposed;
    private RenderJob? _pending;
    private List<PanelLayer>? _pendingLayers;
    private bool _visible = true;
    private bool _hideFromCapture;
    private bool _moveMode;   // режим перетаскивания панели мышью
    // GC-корень для WNDCLASS delegate: если его собрать, окно перестанет получать сообщения.
    private Native.WndProc? _wndProc;

    private sealed class RenderJob
    {
        public byte[] BgraPixels = Array.Empty<byte>();
        public int Width;
        public int Height;
        public int ScreenX;
        public int ScreenY;
        public float Opacity = 1f;
    }

    /// <summary>Одна панель для сцены (позиция на экране, собственная прозрачность).</summary>
    public sealed record PanelLayer(byte[] Bgra, int W, int H, int X, int Y, float Opacity);

    public event Action? OnWindowReady;
    /// <summary>Панель перетащена мышью в новое место; обновить сохранённую позицию.</summary>
    public event Action? OnPanelMoved;

    public IntPtr Handle { get; private set; }

    /// <summary>Текущая позиция окна на экране (после перетаскивания).</summary>
    public Native.POINT CurrentPosition
    {
        get
        {
            lock (_lock) return _curPos;
        }
    }

    private Native.POINT _curPos;

    /// <summary>Включает режим перетаскивания панели мышью (окно перестаёт быть click-through).</summary>
    public void EnableMoveMode(bool enable)
    {
        lock (_lock) _moveMode = enable;
        if (Handle != IntPtr.Zero)
        {
            // Снимаем/возвращаем WS_EX_TRANSPARENT, чтобы окно могло ловить мышь.
            int ex = Native.GetWindowLong(Handle, -20); // GWL_EXSTYLE
            const int WS_EX_TRANSPARENT = 0x20;
            ex = enable ? (ex & ~WS_EX_TRANSPARENT) : (ex | WS_EX_TRANSPARENT);
            Native.SetWindowLong(Handle, -20, ex);
        }
    }

    /// <summary>Текущее желаемое состояние видимости окна.</summary>
    public bool Visible
    {
        get
        {
            lock (_lock) { return _visible; }
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_thread != null)
                return;
            _thread = new Thread(ThreadProc) { IsBackground = true, Name = "overlay" };
            _thread.Start();
            // ждём создания окна
            while (Handle == IntPtr.Zero && _thread.IsAlive)
                Thread.Sleep(10);
        }
    }

    private void ThreadProc()
    {
        IntPtr hinst = Native.GetModuleHandle(null);
        _wndProc = new Native.WndProc(WndProc);
        IntPtr fn = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_wndProc);
        var wc = new Native.WNDCLASS
        {
            lpfnWndProc = fn,
            hInstance = hinst,
            lpszClassName = "DBDVibeHudOverlay",
        };
        var regRet = (ushort)Native.RegisterClass(ref wc);
        if (regRet == 0)
        {
            int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"[OverlayWindow] RegisterClass failed err={err} (0x{err:X8})");
        }

        int exStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        IntPtr hwnd = Native.CreateWindowEx(exStyle, "DBDVibeHudOverlay", "DBDVibeHud overlay",
            (uint)WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, hinst, IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
        {
            int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"[OverlayWindow] CreateWindowEx failed err={err} (0x{err:X8}), hinst=0x{(long)hinst:X}");
            return;
        }
        Handle = hwnd;
        Native.ShowWindow(hwnd, SW_HIDE);
        OnWindowReady?.Invoke();

        var msg = new Native.MSG();
        while (Native.GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
        {
            Native.TranslateMessage(ref msg);
            Native.DispatchMessageW(ref msg);
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_NCHITTEST:
                // В режиме перетаскивания вся площадь — заголовок (система двигает окно за курсор).
                if (_moveMode)
                {
                    int x = unchecked((short)(long)lParam & 0xFFFF);
                    int y = unchecked((short)(((long)lParam >> 16) & 0xFFFF));
                    return new IntPtr(HTCAPTION);
                }
                return new IntPtr(HTTRANSPARENT);
            case WM_EXITSIZEMOVE:
                // Завершение перетаскивания: окно получило новую позицию — сообщаем наружу.
                Native.GetWindowRect(hWnd, out var rc);
                lock (_lock) _curPos = new Native.POINT { X = rc.Left, Y = rc.Top };
                OnPanelMoved?.Invoke();
                return IntPtr.Zero;
            case WM_APP_RENDER:
                FlushPending();
                return IntPtr.Zero;
            case WM_APP_VISIBLE:
                ApplyVisibleState();
                return IntPtr.Zero;
            case WM_CLOSE:
                Native.DestroyWindow(hWnd);
                return IntPtr.Zero;
            case WM_DESTROY:
                Native.PostMessage(hWnd, 0x0012 /*WM_QUIT*/, IntPtr.Zero, IntPtr.Zero);
                return IntPtr.Zero;
        }
        return Native.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    /// <summary>Показывает/скрывает окно (без активации).</summary>
    public void SetVisible(bool visible)
    {
        lock (_lock)
        {
            _visible = visible;
        }
        if (Handle != IntPtr.Zero)
            Native.PostMessage(Handle, WM_APP_VISIBLE, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Подтверждает topmost-позицию окна (вызывается при получении игрой фокуса).</summary>
    public void KeepAlive()
    {
        if (Handle != IntPtr.Zero && _visible)
        {
            Native.SetWindowPos(Handle, new IntPtr(unchecked((int)HWND_TOPMOST)), 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    /// <summary>Скрывает окно и сбрасывает содержимое.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _pending = new RenderJob
            {
                BgraPixels = Array.Empty<byte>(),
                Width = 0,
                Height = 0,
                ScreenX = 0,
                ScreenY = 0,
                Opacity = 1f,
            };
            _pendingLayers = null;
        }
        _visible = false;
        if (Handle != IntPtr.Zero)
        {
            Native.PostMessage(Handle, WM_APP_RENDER, IntPtr.Zero, IntPtr.Zero);
            Native.PostMessage(Handle, WM_APP_VISIBLE, IntPtr.Zero, IntPtr.Zero);
        }
    }

    /// <summary>Включает/выключает исключение окна из захвата рабочего стола (стрим/скриншоты).</summary>
    public void SetHideFromCapture(bool hide)
    {
        lock (_lock)
        {
            _hideFromCapture = hide;
        }
        if (Handle != IntPtr.Zero)
            Native.SetWindowDisplayAffinity(Handle, hide ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
    }

    /// <summary>
    /// Обновляет содержимое окна. bgras — BGRA пиксели размером w*h*4; окно позиционируется
    /// в (screenX, screenY) и обрезается до bbox контента.
    /// </summary>
    public void UpdateContent(byte[] bgras, int w, int h, int screenX, int screenY, float opacity = 1f)
    {
        lock (_lock)
        {
            _pending = new RenderJob
            {
                BgraPixels = bgras,
                Width = w,
                Height = h,
                ScreenX = screenX,
                ScreenY = screenY,
                Opacity = opacity,
            };
            _pendingLayers = null;
        }
        if (Handle != IntPtr.Zero)
            Native.PostMessage(Handle, WM_APP_RENDER, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Показывает сцену из нескольких независимых панелей на полноэкранном прозрачном окне.</summary>
    public void UpdateScene(IReadOnlyList<PanelLayer> layers)
    {
        lock (_lock)
        {
            _pendingLayers = layers?.ToList() ?? new List<PanelLayer>();
            _pending = null;
        }
        if (Handle != IntPtr.Zero)
            Native.PostMessage(Handle, WM_APP_RENDER, IntPtr.Zero, IntPtr.Zero);
    }

    private void ApplyVisibleState()
    {
        bool visible;
        lock (_lock) { visible = _visible; }
        if (Handle != IntPtr.Zero)
        {
            if (visible)
            {
                Native.ShowWindow(Handle, SW_SHOWNOACTIVATE);
                Native.SetWindowPos(Handle, new IntPtr(unchecked((int)HWND_TOPMOST)), 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                // Пере-рендер отложенного контента, чтобы он не терялся при скрытом окне.
                FlushPending();
            }
            else
            {
                Native.ShowWindow(Handle, SW_HIDE);
            }
        }
    }

    private void FlushPending()
    {
        RenderJob? job;
        List<PanelLayer>? layers;
        lock (_lock)
        {
            job = _pending;
            layers = _pendingLayers;
            _pending = null;
            _pendingLayers = null;
        }

        if (!_visible)
        {
            // Пока окно скрыто — сохраняем джоб, чтобы отрисовать его при показе.
            if (job != null || layers != null)
            {
                lock (_lock)
                {
                    if (_pending == null) _pending = job;
                    if (_pendingLayers == null) _pendingLayers = layers;
                }
            }
            return;
        }

        if (layers != null && layers.Count > 0)
        {
            RenderScene(layers);
            return;
        }

        if (job == null || job.Width <= 0 || job.Height <= 0)
            return;

        // Окно только в bbox контента.
        int w = job.Width, h = job.Height;
        if (w <= 0 || h <= 0)
            return;
        RenderViaGdi(job, w, h);
        ApplyVisibleState();
    }

    private void RenderScene(IReadOnlyList<PanelLayer> layers)
    {
        if (Handle == IntPtr.Zero || layers.Count == 0)
            return;

        // Считаем общий bbox всех панелей: рисуем только его, а не весь экран —
        // иначе каждый кадр анимации копировал 8 МБ и анимация дёргалась.
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var layer in layers)
        {
            if (layer == null || layer.W <= 0 || layer.H <= 0 || layer.Bgra.Length < layer.W * layer.H * 4)
                continue;
            if (layer.Opacity <= 0.001f)
                continue;
            minX = Math.Min(minX, layer.X);
            minY = Math.Min(minY, layer.Y);
            maxX = Math.Max(maxX, layer.X + layer.W);
            maxY = Math.Max(maxY, layer.Y + layer.H);
        }
        if (minX == int.MaxValue || maxX <= minX || maxY <= minY)
            return;

        int bx = minX, by = minY;
        int bw = maxX - minX;
        int bh = maxY - minY;

        using var scene = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(scene))
        {
            g.Clear(Color.Transparent);
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
            g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighSpeed;

            foreach (var layer in layers)
            {
                if (layer == null || layer.W <= 0 || layer.H <= 0 || layer.Bgra.Length < layer.W * layer.H * 4)
                    continue;
                if (layer.Opacity <= 0.001f)
                    continue;

                using var bmp = ToBitmap(layer.Bgra, layer.W, layer.H);
                if (bmp == null)
                    continue;

                var attr = new System.Drawing.Imaging.ImageAttributes();
                var cm = new System.Drawing.Imaging.ColorMatrix
                {
                    Matrix00 = 1, Matrix11 = 1, Matrix22 = 1,
                    Matrix33 = Math.Clamp(layer.Opacity, 0f, 1f),
                    Matrix44 = 1,
                };
                attr.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default,
                    System.Drawing.Imaging.ColorAdjustType.Bitmap);
                g.DrawImage(bmp,
                    new Rectangle(layer.X - bx, layer.Y - by, layer.W, layer.H),
                    0, 0, layer.W, layer.H,
                    GraphicsUnit.Pixel, attr);
            }
        }

        // PARGB для UpdateLayeredWindow.
        using var outBmp = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g2 = Graphics.FromImage(outBmp))
        {
            g2.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g2.Clear(Color.Transparent);
            g2.DrawImage(scene, 0, 0);
        }

        var data = outBmp.LockBits(new Rectangle(0, 0, bw, bh),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        byte[] pixels;
        try
        {
            int stride = Math.Abs(data.Stride);
            pixels = new byte[stride * bh];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        }
        finally
        {
            outBmp.UnlockBits(data);
        }

        var job = new RenderJob
        {
            BgraPixels = pixels,
            Width = bw,
            Height = bh,
            ScreenX = bx,
            ScreenY = by,
            Opacity = 1f,
        };
        RenderViaGdi(job, bw, bh);
        ApplyVisibleState();
    }

    private static Bitmap? ToBitmap(byte[] bgra, int w, int h)
    {
        if (bgra.Length < w * h * 4 || w <= 0 || h <= 0)
            return null;
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, data.Scan0, w * h * 4);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        return bmp;
    }

    private void RenderViaGdi(RenderJob job, int w, int h)
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        var bmi = new Native.BITMAPINFO
        {
            bmiHeader = new Native.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            },
            bmiColors = new uint[3],
        };
        IntPtr dib = Native.CreateDIBSection(memDc, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
            return;
        }
        IntPtr old = Native.SelectObject(memDc, dib);

        // Копируем BGRA-пиксели, применяя глобальную прозрачность (уже pre-multiplied in images).
        // Здесь просто кладём raw BGRA; альфа премультиплицирована в LayerRenderer.
        Marshal.Copy(job.BgraPixels, 0, bits, w * h * 4);

        var blend = new Native.BLENDFUNCTION
        {
            BlendOp = 0 /*AC_SRC_OVER*/,
            BlendFlags = 0,
            SourceConstantAlpha = (byte)(Math.Clamp(job.Opacity, 0f, 1f) * 255),
            AlphaFormat = 1 /*AC_SRC_ALPHA*/,
        };
        var ptDst = new Native.POINT { X = job.ScreenX, Y = job.ScreenY };
        var size = new Native.SIZE { Width = w, Height = h };
        var ptSrc = new Native.POINT { X = 0, Y = 0 };
        Native.UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref blend, Native.ULW_ALPHA);

        Native.SelectObject(memDc, old);
        Native.DeleteObject(dib);
        Native.DeleteDC(memDc);
        Native.ReleaseDC(IntPtr.Zero, screenDc);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _disposed = true;
        }
        if (Handle != IntPtr.Zero)
            Native.PostMessage(Handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }
}