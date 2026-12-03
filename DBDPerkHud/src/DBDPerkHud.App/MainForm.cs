using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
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

    /// <summary>Служебный индекс «панели» для области подношения киллера.</summary>
    private const int KillerIndex = 4;

    /// <summary>Служебный индекс «панели» для области «Ваше подношение» (выжившего).</summary>
    private const int MyIndex = 5;

    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly HotKeyManager _hotKeys;
    private readonly OverlayWindow _overlay = new();
    private readonly System.Windows.Forms.Timer _showTimeout = new();
    private readonly System.Windows.Forms.Timer _animTimer = new();
    private readonly AppSettings _settings = AppSettings.Load();

    private bool _hasSnapshot;

    // Пока открыт диалог (настройки/редактор), повторные вызовы из трея игнорируем,
    // чтобы не плодить несколько окон.
    private bool _dialogOpen;

    // Готовые панели игроков, собранные на F4. Player — индекс в Layout.Panels (0 = Пользователь).
    private readonly List<(byte[] Bgra, int W, int H, int Player)> _panels = new();

    // Панели текущей анимации: демо-показ из снимка не затирает буфер, собранный по F4.
    private List<(byte[] Bgra, int W, int H, int Player)>? _animPanels;

    // Состояние текущей анимации показа/скрытия.
    private sealed class AnimState
    {
        public bool ShowPhase;        // true = появление, false = скрытие
        public double MaxMs;          // максимальная длительность среди панелей
        public List<(int X, int Y, int W, int H)> TargetRects = new(); // финальные rect панелей
        public DateTime StartedAt;
    }

    private AnimState? _anim;
    private bool _isAnimating;

    // Точка отсчёта для непрерывной фазы частиц (звёзды/искры/дым крутятся и в статичном показе).
    private DateTime _particleClock;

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

        // При запуске показываем окно программы (если не включён запуск свёрнутым).
        if (!_settings.StartMinimized)
            BeginInvoke(new Action(OpenSettings));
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
        FillTrayMenu();
        _tray.ShowBalloonTip(2000, "DBD Perk HUD",
            Loc.T("Откройте Tab и нажмите F4 — захват. F2 — показать."), ToolTipIcon.Info);
    }

    /// <summary>Пункты меню трея (пересобираются при смене языка).</summary>
    private void FillTrayMenu()
    {
        _trayMenu.Items.Clear();
        _trayMenu.Items.Add(Loc.T("Захват Tab (F4)"), null, (_, _) => CaptureSnapshot());
        _trayMenu.Items.Add(Loc.T("Показать панель (F2)"), null, (_, _) => ShowSnapshot());
        _trayMenu.Items.Add(Loc.T("Скрыть панель"), null, (_, _) => _overlay.SetVisible(false));
        _trayMenu.Items.Add(Loc.T("Координатор…"), null, (_, _) => OpenLayoutEditor());
        _trayMenu.Items.Add(Loc.T("Настройки"), null, (_, _) => OpenSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(Loc.T("Выход"), null, (_, _) => { _tray.Visible = false; Application.Exit(); });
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
        AppendHotKeyResult(results, Loc.T("Фиксация (F4)"), _settings.HotkeyCapture,
            _hotKeys.TryRegister("capture", HotkeyIdCapture, _settings.HotkeyCapture));
        // Клавиша «Показать» срабатывает даже при удержанном Shift (бег в игре) — регистрируем
        // все комбинации модификаторов, сопоставляя по virtual key.
        AppendHotKeyResult(results, Loc.T("Показать (F2)"), _settings.HotkeyShow,
            _hotKeys.TryRegisterIgnoringMods("show", HotkeyIdShow, _settings.HotkeyShow));
        if (results.Count > 0)
            _tray.ShowBalloonTip(4000, "DBD Perk HUD", string.Join("\n", results), ToolTipIcon.Warning);
    }

    private static void AppendHotKeyResult(List<string> list, string label, string combo,
        HotKeyManager.HotKeyInfo info)
    {
        if (info.IsRegistered)
            return;
        string pretty = string.IsNullOrWhiteSpace(combo) ? Loc.T("(пустая)") : combo.ToUpperInvariant();
        list.Add(Loc.F("Хоткей {0} ({1}) занят другой программой — откройте Настройки и смените.", label, pretty));
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_HOTKEY = 0x0312;
        if (m.Msg == WM_HOTKEY)
        {
            // TryRegisterIgnoringMods регистрирует каждую комбинацию под своим физическим id,
            // поэтому сопоставляем его с логическим действием.
            int actionId = _hotKeys.ActionIdFor(m.WParam.ToInt32());
            if (actionId == HotkeyIdCapture)
                CaptureSnapshot();
            else if (actionId == HotkeyIdShow)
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
                _tray.ShowBalloonTip(3000, "DBD Perk HUD", Loc.T("Не удалось снять экран."), ToolTipIcon.Warning);
                return;
            }

            var panels = BuildPanelsFromFrame(frame, w, h);
            if (panels == null)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    Loc.T("Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4."),
                    ToolTipIcon.Warning);
                return;
            }
            if (panels.Count == 0)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    Loc.T("Все панели скрыты. Включите хотя бы одного игрока или подношение в редакторе раскладки."),
                    ToolTipIcon.Warning);
                return;
            }

            lock (this)
            {
                _panels.Clear();
                _panels.AddRange(panels);
                _hasSnapshot = true;
                _animPanels = null;
            }
            _tray.ShowBalloonTip(1500, "DBD Perk HUD", Loc.T("Tab захвачен (F4). F2 — показать."), ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CaptureSnapshot: " + ex);
            _tray.ShowBalloonTip(3000, "DBD Perk HUD", Loc.T("Ошибка захвата: ") + ex.Message, ToolTipIcon.Warning);
        }
    }

    /// <summary>
    /// Собирает панели игроков и подношения из полного кадра (BGRA): вырезка строк по шаблону,
    /// масштаб и явные размеры вывода. null — строки не вырезались.
    /// </summary>
    private List<(byte[] Bgra, int W, int H, int Player)>? BuildPanelsFromFrame(byte[] frame, int w, int h)
    {
        var template = BuildTemplate(_settings.Layout);
        var cutter = new TabStripCut(template);
        var rows = cutter.Cut(frame, w, h);
        if (rows == null || rows.Count < 4)
            return null;

        // Собираем панели по всем 4 строкам Tab; скрытые (по умолчанию «Пользователь») пропускаем.
        var panels = new List<(byte[] Bgra, int W, int H, int Player)>();
        int rowsCount = Math.Min(rows.Count, _settings.Layout.Panels.Count);
        for (int i = 0; i < rowsCount; i++)
        {
            var cfg = _settings.Layout.Panels[i];
            if (cfg.Hidden)
                continue;
            var composed = StripRenderer.ComposeAt(rows[i], cfg.Scale <= 0 ? _settings.Scale : cfg.Scale);
            composed = ApplyOutputSize(composed, cfg.OutW, cfg.OutH);
            if (composed != null)
                panels.Add((composed.Bgra, composed.Width, composed.Height, i));
        }

        // Отдельная область «Подношение киллера» (если включена в редакторе).
        var killer = _settings.Layout.KillerOffering;
        if (killer.Enabled && killer.CaptWidth > 0.001f && killer.CaptHeight > 0.001f)
        {
            int kx = (int)(killer.CaptLeft * w);
            int ky = (int)(killer.CaptTop * h);
            int kw = Math.Max(1, (int)(killer.CaptWidth * w));
            int kh = Math.Max(1, (int)(killer.CaptHeight * h));
            var crop = CropArea(frame, w, h, kx, ky, kw, kh);
            if (crop != null)
            {
                var cut = new TabStripCut.RowCut(crop, kw, kh);
                var composed = StripRenderer.ComposeAt(cut, killer.Scale <= 0 ? 1f : killer.Scale);
                composed = ApplyOutputSize(composed, killer.OutW, killer.OutH);
                if (composed != null)
                    panels.Add((composed.Bgra, composed.Width, composed.Height, KillerIndex));
            }
        }

        // Отдельная область «Ваше подношение» (выжившего), по образцу подношения киллера.
        var my = _settings.Layout.MyOffering;
        if (my.Enabled && my.CaptWidth > 0.001f && my.CaptHeight > 0.001f)
        {
            int mx = (int)(my.CaptLeft * w);
            int my_ = (int)(my.CaptTop * h);
            int mw = Math.Max(1, (int)(my.CaptWidth * w));
            int mh = Math.Max(1, (int)(my.CaptHeight * h));
            var mcrop = CropArea(frame, w, h, mx, my_, mw, mh);
            if (mcrop != null)
            {
                var mcut = new TabStripCut.RowCut(mcrop, mw, mh);
                var mcomposed = StripRenderer.ComposeAt(mcut, my.Scale <= 0 ? 1f : my.Scale);
                mcomposed = ApplyOutputSize(mcomposed, my.OutW, my.OutH);
                if (mcomposed != null)
                    panels.Add((mcomposed.Bgra, mcomposed.Width, mcomposed.Height, MyIndex));
            }
        }

        return panels;
    }

    /// <summary>Применяет явный размер вывода (px), заданный в редакторе (0 — авто).</summary>
    private static StripFrame? ApplyOutputSize(StripFrame? frame, int outW, int outH)
    {
        if (frame == null || outW <= 0 || outH <= 0)
            return frame;
        return StripRenderer.Resize(frame, outW, outH) ?? frame;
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

    /// <summary>Вырезает прямоугольник из кадра BGRA (для отдельной области подношения).</summary>
    private static byte[]? CropArea(byte[] bgra, int w, int h, int x, int y, int cw, int ch)
    {
        if (bgra == null || w <= 0 || h <= 0 || cw <= 0 || ch <= 0)
            return null;
        if (x < 0 || y < 0 || x + cw > w || y + ch > h)
            return null;

        byte[] crop = new byte[cw * ch * 4];
        for (int yy = 0; yy < ch; yy++)
            Array.Copy(bgra, (y + yy) * w * 4 + x * 4, crop, yy * cw * 4, cw * 4);
        return crop;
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
                    Loc.T("Сначала захватите Tab (F4) с открытым Tab в игре."), ToolTipIcon.Warning);
                return;
            }
            panels = new List<(byte[] Bgra, int W, int H, int Player)>(_panels);
        }

        ShowPanels(panels, demo: false);
    }

    /// <summary>Показ набора панелей с анимацией (demo — из снимка редактора, автоскрытие всегда).</summary>
    private void ShowPanels(List<(byte[] Bgra, int W, int H, int Player)> panels, bool demo)
    {
        var rects = BuildRects(panels);
        _animPanels = panels;
        _particleClock = DateTime.UtcNow; // сброс фазы частиц для этого показа

        double maxShow = MaxPhaseDuration(panels, show: true);
        _anim = new AnimState
        {
            ShowPhase = true,
            MaxMs = maxShow,
            TargetRects = rects,
            StartedAt = DateTime.UtcNow,
        };
        _isAnimating = true;
        _animTimer.Start();

        // Сразу рисуем первый кадр (при maxShow<=0 длительность 0 → ev=1, панель сразу видна).
        RenderPanelsAtTime(panels, rects, 0.0, hidePhase: false);
        _overlay.SetVisible(true);
        ScheduleAutoHide(demo);
    }

    /// <summary>Плей в редакторе: демонстрация анимации по сохранённому снимку и областям.</summary>
    public void PlayPreview()
    {
        string path = SnapshotPath;
        if (!File.Exists(path))
            path = _settings.LastLayoutPng;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                Loc.T("Снимок не найден — сделайте захват или откройте PNG в редакторе."), ToolTipIcon.Warning);
            return;
        }

        var bgra = LoadBgra(path, out int w, out int h);
        if (bgra == null)
        {
            _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                Loc.T("Не удалось снять экран."), ToolTipIcon.Warning);
            return;
        }

        var panels = BuildPanelsFromFrame(bgra, w, h);
        if (panels == null)
        {
            _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                Loc.T("Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4."),
                ToolTipIcon.Warning);
            return;
        }
        if (panels.Count == 0)
        {
            _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                Loc.T("Все панели скрыты. Включите хотя бы одного игрока или подношение в редакторе раскладки."),
                ToolTipIcon.Warning);
            return;
        }

        ShowPanels(panels, demo: true);
    }

    /// <summary>Снимок, который открывает редактор (полный кадр экрана).</summary>
    private static string SnapshotPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDPerkHud", "layout_source.png");

    /// <summary>Читает PNG в BGRA (32bpp) для вырезки панелей по снимку.</summary>
    private static byte[]? LoadBgra(string path, out int w, out int h)
    {
        w = h = 0;
        try
        {
            using var bmp = new Bitmap(path);
            w = bmp.Width;
            h = bmp.Height;
            var data = bmp.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                var pixels = new byte[stride * h];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                if (stride == w * 4)
                    return pixels;

                var tight = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    Array.Copy(pixels, y * stride, tight, y * w * 4, w * 4);
                return tight;
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
        catch (Exception)
        {
            return null;
        }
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
            var (cx, cy) = ItemCenter(p.Player);
            int x = (int)(screenW * cx - p.W * 0.5f);
            int y = (int)(screenH * cy - p.H * 0.5f);
            rects.Add((x, y, p.W, p.H));
        }
        return rects;
    }

    /// <summary>Центр вывода элемента: панель игрока или область подношения киллера/своего.</summary>
    private (float X, float Y) ItemCenter(int item)
    {
        if (item == KillerIndex)
        {
            var k = _settings.Layout.KillerOffering;
            return (k.X, k.Y);
        }
        if (item == MyIndex)
        {
            var m = _settings.Layout.MyOffering;
            return (m.X, m.Y);
        }
        var p = _settings.Layout.Panels[item];
        return (p.X, p.Y);
    }

    /// <summary>Свойства анимации элемента: типы появления/исчезания и направление Slide в обе стороны.</summary>
    private (int Show, int Hide, string SlideFrom, string HideSlideFrom) ItemAnim(int item)
    {
        if (item is KillerIndex or MyIndex)
        {
            var k = item == KillerIndex ? _settings.Layout.KillerOffering : _settings.Layout.MyOffering;
            return (k.AnimShow, k.AnimHide, "top", "top");
        }
        var p = _settings.Layout.Panels[item];
        return (p.AnimShow, p.AnimHide, p.SlideFrom, p.HideSlideFrom);
    }

    /// <summary>Длительность фазы элемента (мс): длительность × нелинейный зазор скорости (100 = мгновенно).</summary>
    private double PhaseDuration(int item, bool show)
    {
        int durMs, speed;
        if (item is KillerIndex or MyIndex)
        {
            var k = item == KillerIndex ? _settings.Layout.KillerOffering : _settings.Layout.MyOffering;
            durMs = show ? k.ShowDurationMs : k.HideDurationMs;
            speed = show ? k.ShowSpeed : k.HideSpeed;
        }
        else
        {
            var p = _settings.Layout.Panels[item];
            durMs = show ? p.ShowDurationMs : p.HideDurationMs;
            speed = show ? p.ShowSpeed : p.HideSpeed;
        }
        durMs = Math.Clamp(durMs, 0, 5000);
        speed = Math.Clamp(speed, 0, 100);

        // speed — доля «скорости»: 100 = мгновенно, 0 = максимально медленно при заданной длительности.
        // Квадратичная кривая: низкие значения дают заметно более длинную анимацию (внятно различимую),
        // а не почти мгновенную, как при линейной формуле durMs*(100-speed)/100.
        if (durMs <= 0)
            return 0;
        double factor = (100 - speed) / 100.0;
        factor = factor * factor;
        return System.Math.Max(50, durMs * factor);
    }

    /// <summary>Максимальная длительность фазы среди панелей (0 — все мгновенно).</summary>
    private double MaxPhaseDuration(
        List<(byte[] Bgra, int W, int H, int Player)> panels, bool show)
    {
        double max = 0;
        foreach (var p in panels)
            max = Math.Max(max, PhaseDuration(p.Player, show));
        return max;
    }

    /// <summary>
    /// Рисует кадр анимации: для каждой панели — своя длительность появления/исчезания,
    /// Fade (прозрачность), Slide (сдвиг), Pop/Zoom3D (масштаб). hidePhase=true — скрытие.
    /// </summary>
    private void RenderPanelsAtTime(
        List<(byte[] Bgra, int W, int H, int Player)> panels,
        List<(int X, int Y, int W, int H)> rects,
        double elapsedMs, bool hidePhase)
    {
        var layers = new List<OverlayWindow.PanelLayer>();
        int count = Math.Min(panels.Count, rects.Count);
        for (int i = 0; i < count; i++)
        {
            var p = panels[i];
            var rect = rects[i];
            var (animShow, animHide, slideFrom, hideSlideFrom) = ItemAnim(p.Player);
            int anim = hidePhase ? animHide : animShow;
            string slideDir = hidePhase ? hideSlideFrom : slideFrom;

            // Прогресс данной панели в своей шкале времени.
            double dur = PhaseDuration(p.Player, show: !hidePhase);
            double raw = dur <= 0 ? 1.0 : Math.Clamp(elapsedMs / dur, 0.0, 1.0);
            // vis — насколько элемент виден: 0 = скрыт, 1 = полностью показан.
            float vis = hidePhase ? (float)(1.0 - raw) : (float)raw;
            float ev = 1f - (1f - vis) * (1f - vis); // ease-out

            float alpha = ev;
            float scaleW = 1f, scaleH = 1f;
            float dx = 0f, dy = 0f;

            switch (anim)
            {
                case AnimKind.None:
                    alpha = vis > 0.001f ? 1f : 0f;
                    break;

                case AnimKind.Fade:
                    alpha = ev;
                    break;

                case AnimKind.Slide:
                {
                    alpha = ev;
                    float off = 1f - ev;
                    switch (slideDir)
                    {
                        case "left": dx = -rect.W * off; break;
                        case "right": dx = rect.W * off; break;
                        case "bottom": dy = rect.H * off; break;
                        default: dy = -rect.H * off; break; // top
                    }
                    break;
                }

                case AnimKind.Pop:
                {
                    alpha = ev;
                    scaleW = scaleH = 0.8f + 0.2f * ev;
                    if (ev > 0.75f)
                    {
                        float extra = (float)(0.05 * Math.Sin((ev - 0.75f) / 0.25f * Math.PI));
                        scaleW += extra;
                        scaleH += extra;
                    }
                    break;
                }

                case AnimKind.Zoom3D:
                {
                    // Псевдо-3D: элемент «разворачивается» — ширина растёт быстрее высоты.
                    alpha = ev;
                    scaleW = 0.55f + 0.45f * ev;
                    scaleH = (0.55f + 0.45f * ev) * (0.60f + 0.40f * ev);
                    dy = -(1f - ev) * rect.H * 0.12f;
                    break;
                }

                case AnimKind.Glitch:
                {
                    // Дрожание + мерцание.
                    alpha = ev * (0.65f + 0.35f * (float)Math.Abs(Math.Sin(vis * 47.0 + i * 3.7)));
                    dx = (float)((Math.Sin(vis * 91.0 + i) * 0.5 + 0.5) * 8.0 - 4.0) * (1f - ev);
                    break;
                }

                default: // Stars / Sparks / Smoke — панель плавно, частицы отдельным слоем
                    alpha = ev;
                    break;
            }

            if (alpha <= 0.001f)
                continue;

            int w = Math.Max(1, (int)(p.W * scaleW));
            int h = Math.Max(1, (int)(p.H * scaleH));
            int cx = rect.X + rect.W / 2;
            int x = cx - w / 2 + (int)dx;
            int y = rect.Y + (int)dy + (rect.H - h) / 2;

            // Анимация не должна уводить панель за границы основного экрана.
            var bounds = Screen.PrimaryScreen?.Bounds;
            if (bounds.HasValue)
            {
                x = Math.Clamp(x, bounds.Value.Left, Math.Max(bounds.Value.Left, bounds.Value.Right - w));
                y = Math.Clamp(y, bounds.Value.Top, Math.Max(bounds.Value.Top, bounds.Value.Bottom - h));
            }

            layers.Add(new OverlayWindow.PanelLayer(p.Bgra, w, h, x, y, _settings.Opacity * alpha));

            // Частицы вокруг панели (звёзды / искры / дым).
            if (AnimKind.HasParticles(anim))
            {
                // t — непрерывно растущая фаза (зациклена в EffectRenderer), чтобы частицы
                // продолжили анимироваться даже в статичном показе (ev=1), когда панель видна.
                // intensity — яркость слоя (0 → 1 по мере появления).
                float particleSeconds = (float)((DateTime.UtcNow - _particleClock).TotalSeconds * 3.0);
                var fx = EffectRenderer.Build(p.Bgra, w, h, x, y, anim, particleSeconds, ev, p.Player * 7919 + 31);
                if (fx != null)
                    layers.Add(fx);
            }
        }

        _overlay.UpdateScene(layers);
    }

    /// <summary>Тик таймера анимации: рисуем кадр по прошедшему времени; по завершении — стоп/скрытие.</summary>
    private void AnimTimerTick()
    {
        var anim = _anim;
        if (anim == null || !_isAnimating)
            return;

        double elapsed = (DateTime.UtcNow - anim.StartedAt).TotalMilliseconds;
        double max = anim.MaxMs <= 0 ? 1 : anim.MaxMs;

        if (anim.ShowPhase)
        {
            // Показ/удержание: появление анимируем до max; после панель полностью видна (ev=1),
            // но таймер продолжает тикать, чтобы крутились частицы до автоскрытия по _showTimeout.
            double showElapsed = Math.Min(elapsed, max);
            RenderPanelsAtTime(CurrentAnimPanels(), anim.TargetRects, showElapsed, hidePhase: false);

            // Если у панелей нет частиц — после появления можно остановить таймер и ждать автоскрытия,
            // чтобы не гонять 60 FPS впустую.
            if (elapsed >= max && !AnyParticles())
                _animTimer.Stop();
            return;
        }

        // Скрытие.
        RenderPanelsAtTime(CurrentAnimPanels(), anim.TargetRects, elapsed, hidePhase: true);
        if (elapsed < max)
            return;

        _animTimer.Stop();
        _isAnimating = false;
        _anim = null;
        _animPanels = null;
        _overlay.SetVisible(false);
        if (_settings.AutoClearBuffer)
            ClearSnapshot();
    }

    /// <summary>Есть ли среди панелей текущей анимации эффект частиц (звёзды/искры/дым).</summary>
    private bool AnyParticles()
    {
        foreach (var p in CurrentAnimPanels())
        {
            var (animShow, animHide, _, _) = ItemAnim(p.Player);
            if (AnimKind.HasParticles(animShow) || AnimKind.HasParticles(animHide))
                return true;
        }
        return false;
    }

    /// <summary>Панели текущей анимации: демо-набор из снимка или буфер, собранный на F4.</summary>
    private List<(byte[] Bgra, int W, int H, int Player)> CurrentAnimPanels()
    {
        if (_animPanels != null)
            return _animPanels;
        lock (this)
            return new List<(byte[] Bgra, int W, int H, int Player)>(_panels);
    }

    /// <summary>Анимированное скрытие (обратная анимация), вызывается таймером автоскрытия.</summary>
    private void AnimatedHide()
    {
        _showTimeout.Stop();

        var panels = CurrentAnimPanels();
        if (panels.Count == 0)
        {
            _overlay.SetVisible(false);
            _animPanels = null;
            return;
        }
        var rects = BuildRects(panels);

        double maxHide = MaxPhaseDuration(panels, show: false);
        if (maxHide <= 0)
        {
            _animPanels = null;
            _overlay.SetVisible(false);
            if (_settings.AutoClearBuffer)
                ClearSnapshot();
            return;
        }

        _anim = new AnimState
        {
            ShowPhase = false,
            MaxMs = maxHide,
            TargetRects = rects,
            StartedAt = DateTime.UtcNow,
        };
        _isAnimating = true;
        RenderPanelsAtTime(panels, rects, 0.0, hidePhase: true);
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

    private void ScheduleAutoHide(bool demo = false)
    {
        int ms = _settings.ShowDurationMs;
        // Демо не должно «залипнуть» навсегда, если показ выставлен без автоскрытия.
        if (demo && ms <= 0)
            ms = 4000;
        if (ms <= 0)
            return;
        _showTimeout.Interval = ms;
        _showTimeout.Stop();
        _showTimeout.Start();
    }

    private void OpenSettings()
    {
        if (_dialogOpen)
            return; // уже открыто одно окно настроек/редактора — не плодим дополнительные
        _dialogOpen = true;

        // Смена языка требует пересборки окна — настройки могут попросить открыть себя заново.
        // Пока открыто окно, глобальные хоткеи снимаем: иначе F2/F4 перехватываются самим
        // приложением и не доходят до полей переназначения.
        _hotKeys.UnregisterAll();
        try
        {
            while (true)
            {
                using var form = new SettingsForm(_settings, ApplySettings, OpenLayoutEditor);
                form.ShowDialog(this);
                if (!form.ReopenRequested)
                    break;
            }
        }
        finally
        {
            RegisterAllHotKeys();
            _dialogOpen = false;
        }
    }

    private void OpenLayoutEditor()
    {
        // Модальное окно само блокирует повторное открытие; guard не нужен — иначе
        // кнопка «Открыть редактор…» из настроек (где _dialogOpen уже true) не сработает.
        _hotKeys.UnregisterAll();
        try
        {
            using var form = new LayoutEditorForm(_settings, ApplySettings, PlayPreview);
            form.ShowDialog(this);
        }
        finally
        {
            RegisterAllHotKeys();
        }
    }

    private void ApplySettings()
    {
        _overlay.SetHideFromCapture(_settings.HideFromCapture);
        if (_settings.ShowDurationMs > 0)
            _showTimeout.Interval = _settings.ShowDurationMs;
        else
            _showTimeout.Stop();

        // Язык мог измениться — пересобираем меню трея.
        FillTrayMenu();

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