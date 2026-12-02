using DBDPerkHud.Core.Capture;
using DBDPerkHud.Core.HotKeys;
using DBDPerkHud.Core.Template;
using DBDPerkHud.Overlay;

namespace DBDPerkHud.App;

/// <summary>
/// Главное окно приложения. Живёт в трее. Режим ручной фиксации:
///  - F4 (фиксация): игрок открывает Tab, жмёт F4 — снимаем экран, вырезаем по шаблону
///    полосы scoreboard (портрет + ник + имя персонажа + 4 перка + подношение + предмет +
///    2 аддона) и запоминаем как текущий снапшот;
///  - F2 (показ): показывает запомненный снапшот сверху экрана на заданное время
///    (по умолчанию 5 с), затем прячет.
/// Никакого распознавания, OCR, паков иконок и калибровки — только вырезка кадра.
/// </summary>
public partial class MainForm : Form
{
    private const int HotkeyIdCapture = 3;
    private const int HotkeyIdShow = 4;

    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly HotKeyManager _hotKeys;
    private readonly OverlayWindow _overlay = new();
    private readonly System.Windows.Forms.Timer _showTimeout = new();
    private readonly System.Windows.Forms.Timer _animTimer = new();
    private readonly AppSettings _settings = AppSettings.Load();

    private bool _hasSnapshot;

    // Готовые панели игроков, собранные на F4. Player — индекс в Layout.Panels (0 = Пользователь).
    private readonly List<(byte[] Bgra, int W, int H, int Player)> _panels = new();

    // Состояние текущей анимации показа/скрытия.
    private sealed class AnimState
    {
        public bool ShowPhase;        // true = появление, false = скрытие
        public double Progress;       // 0..1
        public double DurationMs;
        public List<(int X, int Y, int W, int H)> TargetRects = new(); // финальные rect панелей
        public DateTime StartedAt;
    }

    private AnimState? _anim;
    private bool _isAnimating;

    /// <summary>Признак, что на F4 был собран хотя бы один комплект панелей.</summary>
    private bool PanelsReady => _panels.Count == 3;

    public MainForm()
    {
        InitializeComponent();
        _hotKeys = new HotKeyManager(Handle);

        BuildTray();
        SetupOverlay();

        Text = "DBD Perk HUD";
        ShowInTaskbar = false;
        WindowState = FormWindowState.Normal;
        _tray.Visible = true;

        RegisterAllHotKeys();

        // Автоскрытие панели после показа (F2) через заданную паузу (с обратной анимацией).
        _showTimeout.Interval = _settings.ShowDurationMs > 0 ? _settings.ShowDurationMs : 5000;
        _showTimeout.Tick += (_, _) => AnimatedHide();

        _animTimer.Interval = 16; // ~60 FPS
        _animTimer.Tick += (_, _) => AnimTimerTick();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Hide(); // прячем в трей
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    private void BuildTray()
    {
        _trayMenu.Items.Add("Захват Tab (F4)", null, (_, _) => CaptureSnapshot());
        _trayMenu.Items.Add("Показать панель (F2)", null, (_, _) => ShowSnapshot());
        _trayMenu.Items.Add("Скрыть панель", null, (_, _) => _overlay.SetVisible(false));
        _trayMenu.Items.Add("Раскладка…", null, (_, _) => OpenLayoutEditor());
        _trayMenu.Items.Add("Настройки", null, (_, _) => OpenSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Выход", null, (_, _) => { _tray.Visible = false; Application.Exit(); });

        _tray.Text = "DBD Perk HUD";
        _tray.ContextMenuStrip = _trayMenu;
        _tray.Icon = SystemIcons.Application;
        _tray.Visible = true;
        // Клик по иконке — сразу Настройки (раньше открывалось пустое окно без функций).
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                OpenSettings();
        };
        _tray.ShowBalloonTip(2000, "DBD Perk HUD",
            "Откройте Tab и нажмите F4 — захват. F2 — показать.", ToolTipIcon.Info);
    }

    private void SetupOverlay()
    {
        _overlay.OnWindowReady += () =>
        {
            _overlay.SetVisible(false);
            _overlay.SetHideFromCapture(_settings.HideFromCapture);
        };
        _overlay.Start();
    }

    private void RegisterAllHotKeys()
    {
        var results = new List<string>();
        AppendHotKeyResult(results, "Фиксация (F4)", _settings.HotkeyCapture,
            _hotKeys.TryRegister("capture", HotkeyIdCapture, _settings.HotkeyCapture));
        AppendHotKeyResult(results, "Показать (F2)", _settings.HotkeyShow,
            _hotKeys.TryRegister("show", HotkeyIdShow, _settings.HotkeyShow));
        if (results.Count > 0)
            _tray.ShowBalloonTip(4000, "DBD Perk HUD", string.Join("\n", results), ToolTipIcon.Warning);
    }

    private static void AppendHotKeyResult(List<string> list, string label, string combo,
        HotKeyManager.HotKeyInfo info)
    {
        if (info.IsRegistered)
            return;
        string pretty = string.IsNullOrWhiteSpace(combo) ? "(пустая)" : combo.ToUpperInvariant();
        list.Add($"Хоткей {label} ({pretty}) занят другой программой — откройте Настройки и смените.");
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_HOTKEY = 0x0312;
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == HotkeyIdCapture)
                CaptureSnapshot();
            else if (id == HotkeyIdShow)
                ShowSnapshot();
        }
        base.WndProc(ref m);
    }

    /// <summary>
    /// F4: снимает текущий экран (игрок сам открыл Tab), вырезает строки по шаблону,
    /// собирает 3 отдельные панели игроков 2..4 (игрок 1 — сам пользователь — не показывается)
    /// и запоминает их для последующего показа.
    /// </summary>
    private void CaptureSnapshot()
    {
        try
        {
            int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            using var cap = new ScreenCapture(0, 0, w, h, "DISPLAY");
            var frame = cap.Grab();
            if (frame == null)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Не удалось снять экран.", ToolTipIcon.Warning);
                return;
            }

            var template = BuildTemplate(_settings.Layout);
            var cutter = new TabStripCut(template);
            var rows = cutter.Cut(frame, w, h);
            if (rows == null || rows.Count < 4)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    "Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4.",
                    ToolTipIcon.Warning);
                return;
            }

            // Собираем панели по всем 4 строкам Tab; скрытые (по умолчанию «Пользователь») пропускаем.
            var panels = new List<(byte[] Bgra, int W, int H, int Player)>();
            int rowsCount = Math.Min(rows.Count, _settings.Layout.Panels.Count);
            for (int i = 0; i < rowsCount; i++)
            {
                var cfg = _settings.Layout.Panels[i];
                if (cfg.Hidden)
                    continue;
                var frame2 = StripRenderer.ComposeAt(rows[i], cfg.Scale <= 0 ? _settings.Scale : cfg.Scale);
                if (frame2 == null)
                    continue;
                panels.Add((frame2.Bgra, frame2.Width, frame2.Height, i));
            }
            if (panels.Count == 0)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    "Все панели скрыты. Включите хотя бы одного игрока в редакторе раскладки.",
                    ToolTipIcon.Warning);
                return;
            }

            lock (this)
            {
                _panels.Clear();
                _panels.AddRange(panels);
                _hasSnapshot = true;
            }
            _tray.ShowBalloonTip(1500, "DBD Perk HUD", "Tab захвачен (F4). F2 — показать.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CaptureSnapshot: " + ex);
            _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Ошибка захвата: " + ex.Message, ToolTipIcon.Warning);
        }
    }

    private static TemplateProfile BuildTemplate(LayoutSettings layout)
    {
        // Регион из редактора раскладки (в долях экрана) → TemplateProfile.
        return new TemplateProfile
        {
            Left = layout.CaptLeft,
            Right = layout.CaptLeft + layout.CaptWidth,
            Top = layout.CaptTop,
            RowHeight = layout.RowHeightFrac,
            RowStep = layout.RowStepFrac,
            Rows = layout.Rows,
        };
    }

    /// <summary>F2: показывает запомненные панели в позициях из раскладки, с анимацией.</summary>
    private void ShowSnapshot()
    {
        List<(byte[] Bgra, int W, int H, int Player)> panels;
        lock (this)
        {
            if (!_hasSnapshot || _panels.Count == 0)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    "Сначала захватите Tab (F4) с открытым Tab в игре.", ToolTipIcon.Warning);
                return;
            }
            panels = new List<(byte[] Bgra, int W, int H, int Player)>(_panels);
        }

        var rects = BuildRects(panels);

        // При скорости 100 анимации нет — сразу показываем финальную сцену.
        bool instant = _settings.AnimateSpeed >= 100;
        if (instant)
        {
            RenderPanelsAtTime(panels, rects, progress: 1f, hidePhase: false);
            _overlay.SetVisible(true);
            ScheduleAutoHide();
            return;
        }

        _anim = new AnimState
        {
            ShowPhase = true,
            Progress = 0,
            DurationMs = DurationForSpeed(_settings.AnimateSpeed),
            TargetRects = rects,
            StartedAt = DateTime.UtcNow,
        };
        _isAnimating = true;
        _animTimer.Start();

        // Сразу рисуем первый кадр (прогресс 0).
        RenderPanelsAtTime(panels, rects, progress: 0f, hidePhase: false);
        _overlay.SetVisible(true);
        ScheduleAutoHide();
    }

    /// <summary>Финальные прямоугольники панелей: X и Y — центр панели, в долях экрана.</summary>
    private List<(int X, int Y, int W, int H)> BuildRects(
        List<(byte[] Bgra, int W, int H, int Player)> panels)
    {
        int screenW = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
        int screenH = Screen.PrimaryScreen?.Bounds.Height ?? 1080;

        var rects = new List<(int X, int Y, int W, int H)>();
        foreach (var p in panels)
        {
            var cfg = _settings.Layout.Panels[p.Player];
            int x = (int)(screenW * cfg.X - p.W * 0.5f);
            int y = (int)(screenH * cfg.Y - p.H * 0.5f);
            rects.Add((x, y, p.W, p.H));
        }
        return rects;
    }

    /// <summary>Длительность анимации по скорости (0..100, 100 = мгновенно).</summary>
    private double DurationForSpeed(int speed)
    {
        speed = Math.Clamp(speed, 0, 100);
        // Линейная шкала: 0 -> 500 мс, 100 -> 0 мс.
        return 500.0 * (1.0 - speed / 100.0);
    }

    /// <summary>
    /// Рисует текущее состояние анимации: для каждой панели считает Fade (прозрачность),
    /// Slide (сдвиг) и Pop (масштаб) от прогресса. hidePhase=true — скрытие (обратно).
    /// </summary>
    private void RenderPanelsAtTime(
        List<(byte[] Bgra, int W, int H, int Player)> panels,
        List<(int X, int Y, int W, int H)> rects,
        float progress, bool hidePhase)
    {
        float t = Math.Clamp(progress, 0f, 1f);
        // Плавное (ease-out) значение: быстрый старт, мягкое завершение — без рывков.
        float et = 1f - (1f - t) * (1f - t);
        if (hidePhase)
        {
            // При скрытии анимация «обратная»: от 1 к 0, но тоже плавная.
            t = 1f - t;
            et = 1f - (1f - t) * (1f - t);
        }

        var layers = new List<OverlayWindow.PanelLayer>();
        for (int i = 0; i < panels.Count; i++)
        {
            var p = panels[i];
            var cfg = _settings.Layout.Panels[p.Player];
            var rect = rects[i];

            // По умолчанию всё открыто; для скрытия alpha/offset считаем от (1 - t).
            float alpha = 1f;
            float scale = 1f;
            float dx = 0f, dy = 0f;

            if (cfg.Animation == 0) // Fade
            {
                alpha = et;
            }
            else if (cfg.Animation == 1) // Slide: выезд из-за края в позицию (или обратно при скрытии)
            {
                alpha = et;
                float off = 1f - et; // 1 в начале, 0 в конце
                switch (cfg.SlideFrom)
                {
                    case "left": dx = -rect.W * off; break;
                    case "right": dx = rect.W * off; break;
                    case "bottom": dy = rect.H * off; break;
                    default: dy = -rect.H * off; break; // top
                }
            }
            else if (cfg.Animation == 2) // Pop: масштаб 0.8→1.0 с лёгким отскоком
            {
                alpha = et;
                scale = 0.8f + 0.2f * et;
                if (et > 0.75f)
                {
                    float over = (et - 0.75f) / 0.25f;
                    scale += (float)(0.05 * Math.Sin(over * Math.PI));
                }
            }

            // Применяем масштаб к позиции (центр панели сохраняется).
            int w = Math.Max(1, (int)(p.W * scale));
            int h = Math.Max(1, (int)(p.H * scale));
            int cx = rect.X + rect.W / 2;
            int x = cx - w / 2 + (int)dx;
            int y = rect.Y + (int)dy + (rect.H - h) / 2;

            layers.Add(new OverlayWindow.PanelLayer(p.Bgra, w, h, x, y, _settings.Opacity * alpha));
        }

        _overlay.UpdateScene(layers);
    }

    /// <summary>Тик таймера анимации: обновляем прогресс и рисуем кадр; по завершении — стоп/скрытие.</summary>
    private void AnimTimerTick()
    {
        var anim = _anim;
        if (anim == null || !_isAnimating)
            return;

        double elapsed = (DateTime.UtcNow - anim.StartedAt).TotalMilliseconds;
        double dur = anim.DurationMs <= 0 ? 1 : anim.DurationMs;
        anim.Progress = Math.Clamp(elapsed / dur, 0.0, 1.0);

        if (anim.Progress >= 1.0)
        {
            // Окончание текущей фазы.
            if (anim.ShowPhase)
            {
                // Появление завершено — ждём таймер автоскрытия.
                _animTimer.Stop();
                _isAnimating = false;
                _anim = null;
                RenderPanelsAtTime(_panels, anim.TargetRects, progress: 1f, hidePhase: false);
            }
            else
            {
                // Скрытие завершено — прячем окно и очищаем буфер по настройке.
                _animTimer.Stop();
                _isAnimating = false;
                _anim = null;
                _overlay.SetVisible(false);
                if (_settings.AutoClearBuffer)
                    ClearSnapshot();
            }
            return;
        }

        List<(byte[] Bgra, int W, int H, int Player)> panels;
        lock (this) { panels = new List<(byte[] Bgra, int W, int H, int Player)>(_panels); }
        // ВАЖНО: параметр — hidePhase, а не ShowPhase. Иначе фазы инвертированы
        // (при показе рисовалось скрытие и наоборот).
        RenderPanelsAtTime(panels, anim.TargetRects, (float)anim.Progress, hidePhase: !anim.ShowPhase);
    }

    /// <summary>Анимированное скрытие (обратная анимация), вызывается таймером автоскрытия.</summary>
    private void AnimatedHide()
    {
        _showTimeout.Stop();
        if (_settings.AnimateSpeed >= 100)
        {
            _overlay.SetVisible(false);
            if (_settings.AutoClearBuffer)
                ClearSnapshot();
            return;
        }

        List<(byte[] Bgra, int W, int H, int Player)> panels;
        List<(int X, int Y, int W, int H)> rects;
        lock (this)
        {
            if (!_hasSnapshot || _panels.Count == 0)
            {
                _overlay.SetVisible(false);
                return;
            }
            panels = new List<(byte[] Bgra, int W, int H, int Player)>(_panels);
            rects = BuildRects(panels);
        }

        _anim = new AnimState
        {
            ShowPhase = false,
            Progress = 0,
            DurationMs = DurationForSpeed(_settings.AnimateSpeed),
            TargetRects = rects,
            StartedAt = DateTime.UtcNow,
        };
        _isAnimating = true;
        _animTimer.Start();
    }

    private void ClearSnapshot()
    {
        lock (this)
        {
            _panels.Clear();
            _hasSnapshot = false;
        }
    }

    private void ScheduleAutoHide()
    {
        if (_settings.ShowDurationMs <= 0)
            return;
        _showTimeout.Interval = _settings.ShowDurationMs;
        _showTimeout.Stop();
        _showTimeout.Start();
    }

    private void OpenSettings()
    {
        var form = new SettingsForm(_settings, ApplySettings, OpenLayoutEditor);
        form.ShowDialog(this);
    }

    private void OpenLayoutEditor()
    {
        var form = new LayoutEditorForm(_settings, ApplySettings);
        form.ShowDialog(this);
    }

    private void ApplySettings()
    {
        _overlay.SetHideFromCapture(_settings.HideFromCapture);
        if (_settings.ShowDurationMs > 0)
            _showTimeout.Interval = _settings.ShowDurationMs;
        else
            _showTimeout.Stop();

        // Перерегистрация хоткеев: старые снимаем, новые пытаемся занять.
        _hotKeys.UnregisterAll();
        RegisterAllHotKeys();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Dispose();
            _trayMenu.Dispose();
            _hotKeys.Dispose();
            _overlay.Dispose();
            _showTimeout.Dispose();
            _animTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}