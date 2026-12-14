using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using DBDVibeHud.Core.Capture;
using DBDVibeHud.Core.HotKeys;
using DBDVibeHud.Core.Template;
using DBDVibeHud.Overlay;

namespace DBDVibeHud.App;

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

    /// <summary>Конвертирует FrameStyle (App) в FrameSpec (Overlay) для рендера.</summary>
    private static FrameSpec ToFrameSpec(FrameStyle? s) => s == null
        ? FrameSpec.Default
        : new FrameSpec
        {
            BackdropEnabled = s.BackdropEnabled,
            BackdropColor = s.BackdropColor,
            Padding = s.Padding,
            CornerRadius = s.CornerRadius,
            BorderEnabled = s.BorderEnabled,
            BorderStyle = s.BorderStyle,
            BorderWidth = s.BorderWidth,
            BorderColor = s.BorderColor,
            BorderOutset = s.BorderOutset,
            ShadowEnabled = s.ShadowEnabled,
            ShadowColor = s.ShadowColor,
            ShadowOffsetX = s.ShadowOffsetX,
            ShadowOffsetY = s.ShadowOffsetY,
            ShadowBlur = s.ShadowBlur,
            Blend = s.Blend,
        };

    /// <summary>FrameSpec для панели с формой (ромб/круг/шестиугольник/квадрат): рамка рисуется
    /// контуром фигуры (подложка/обводка/тень по форме), а не прямоугольником. Для Rectangle —
    /// обычный прямоугольный FrameSpec.</summary>
    private static FrameSpec ShapeFrameSpec(int shape, FrameStyle? s)
    {
        if (shape == AreaShape.Rectangle)
            return ToFrameSpec(s);
        var spec = ToFrameSpec(s);
        spec.Shape = shape switch
        {
            AreaShape.Rhombus => 1,
            AreaShape.Circle => 2,
            AreaShape.Hexagon => 3,
            _ => 4, // Square
        };
        // Отступы нулевые: фигура уже имеет нужную форму, padding не нужен.
        spec.Padding = 0;
        return spec;
    }

    /// <summary>Служебный индекс «панели» для области подношения киллера.</summary>
    private const int KillerIndex = 4;

    /// <summary>Служебный индекс «панели» для области «Ваше подношение» (выжившего).</summary>
    private const int MyIndex = 5;

    /// <summary>Служебный индекс «панели» для области «Карта».</summary>
    private const int MapIndex = 6;

    /// <summary>Базовый индекс ручных зон: ручная зона i → ManualBase + i.</summary>
    private const int ManualBase = 100;

    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly HotKeyManager _hotKeys;
    private LowLevelKeyboardHook? _llHook;
    private readonly OverlayWindow _overlay = new();
    private readonly System.Windows.Forms.Timer _showTimeout = new();
    private readonly System.Windows.Forms.Timer _animTimer = new();
    private readonly System.Windows.Forms.Timer _splashTimer = new();
    private readonly Thread _showSignalThread;
    private readonly AppSettings _settings = AppSettings.Load();

    // Стартовый сплэш: логотип быстро растворяется в прозрачность.
    private byte[]? _splashBgra;
    private int _splashW, _splashH, _splashX, _splashY;
    private DateTime _splashStart;

    private readonly HotkeyBox _hotkeyCapture = new();
    private readonly HotkeyBox _hotkeyShow = new();
    private readonly HotkeyBox _hotkeyMenu = new();
    // Переключатель режима захвата в карточке «Захват».
    private Button? _autoModeBtn;
    private Button? _manualModeBtn;
    private Control? _captureLabel;
    private Control? _captureManualRow;
    private Control? _captureMenuRow;
    private readonly NeonNumberBox _autoDelay = new();
    private Control? _delayRow;
    private readonly Button _btnRu = new NeonButton();
    private readonly Button _btnEn = new NeonButton();
    private readonly CheckBox _startMinimized = new NeonCheckBox();
    private readonly CheckBox _hideFromCapture = new NeonCheckBox();
    private readonly CheckBox _autoClearBuffer = new NeonCheckBox();
    // Лимит показов перед очисткой: после N нажатий «Показ» снимок очищается (0 — не очищать).
    private readonly NeonNumberBox _showLimit = new();
    private int _showCount;
    private readonly CheckBox _chkShowLogo = new NeonCheckBox();
    private readonly CheckBox _chkStartupSound = new NeonCheckBox();
    // Уведомления Windows (баллуны трея) можно отключить.
    private readonly CheckBox _chkNotifications = new NeonCheckBox();
    // Растворяющаяся надпись «Изменения сохранены» внизу главного окна.
    private readonly Label _savedFlash = new();
    private readonly System.Windows.Forms.Timer _savedFlashTimer = new();
    private bool _savedFlashVisible;
    private int _savedFlashFrames;
    // Автоочистка снимка: если прошло 20 минут с захвата — очищаем буфер и файл.
    private readonly System.Windows.Forms.Timer _autoClearTimer = new();
    private DateTime _captureTime;
    // Автозахват по открытию меню игры (режим «Авто»): Tab вниз → выдержка → снимок.
    private readonly System.Windows.Forms.Timer _autoCaptureTimer = new();
    private bool _menuHeld;
    // Блок «Регистрация клавиш»: две кнопки и адаптивная подсказка.
    private Button? _keyGlobalBtn;
    private Button? _keyGameBtn;
    private Label? _keyModeHint;
    // Кулдаун уведомлений: одно и то же сообщение не чаще раза в 6 секунд,
    // иначе Windows ставит баллуны в очередь и они идут вереницей.
    private readonly Dictionary<string, DateTime> _notifyLast = new();
    private const int NotifyCooldownMs = 6000;
    private const int NotifyShowMs = 5000;
    // Единая всплывающая подсказка для элементов главного окна.
    private readonly ToolTip _tt = new() { ShowAlways = true, InitialDelay = 150, AutoPopDelay = 20000, ReshowDelay = 100 };
    // Тексты инструкции под логотипом — обновляются при смене хоткеев.
    private readonly Label _introLabel = new();
    private readonly Label _hintLabel = new();

    /// <summary>Запускать в трей без показа окна (читает Program.Main до Application.Run).</summary>
    public bool StartInTray => _settings.StartMinimized;

    private bool _hasSnapshot;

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
    private bool PanelsReady => _panels.Count > 0;

    public MainForm(EventWaitHandle showSignal)
    {
        InitializeComponent();
        Font = Theme.Font;
        // Иконка окна: заголовок, панель задач, ALT+Tab, а также аудио-микшер Windows
        // (он берёт иконку через WM_SETICON, обычного Icon иногда не хватает).
        Icon = LoadIconFromLogo();
        using (var ico16 = new Icon(Icon, 16, 16))
        using (var ico32 = new Icon(Icon, 32, 32))
        {
            SendMessage(Handle, WM_SETICON, 0, ico16.Handle); // ICON_SMALL
            SendMessage(Handle, WM_SETICON, 1, ico32.Handle); // ICON_BIG
            // Иконка класса окна — именно её видит аудио-микшер Windows.
            IntPtr cls = GetClassLongPtr(Handle, GCLP_HICONSM);
            if (cls == IntPtr.Zero)
                SetClassLongPtr(Handle, GCLP_HICONSM, ico16.Handle);
            SetClassLongPtr(Handle, GCLP_HICON, ico32.Handle);
        }

        _showSignalThread = new Thread(() =>
        {
            try
            {
                while (showSignal.WaitOne())
                    BeginInvoke(new Action(ShowFromTray));
            }
            catch (Exception)
            {
                // Поток завершается вместе с приложением.
            }
        })
        { IsBackground = true };
        _showSignalThread.Start();

        BuildTray();
        SetupOverlay();

        Text = "DBDVibe HUD";
        ShowInTaskbar = true; // системное сворачивание — штатно через панель задач
        WindowState = FormWindowState.Normal;
        _tray.Visible = true;

        // Главное окно — единственный экран программы: вся вёрстка бывших «Настроек»
        // (логотип, хоткеи, язык, поведение) живёт прямо здесь.
        BuildMainUi();
        InitSavedFlash();
        ResizeToContent(); // подгоняем размер под контент ещё до первого показа

        // Хоткеи регистрируем ТОЛЬКО после того, как handle окна гарантированно стабилен:
        // обращение к Handle до полной инициализации (или смена Icon) пересоздаёт окно,
        // и старый handle становится невалидным → RegisterHotKey падает с ERROR_INVALID_WINDOW_HANDLE (1400).
        CreateControl();
        _hotKeys = new HotKeyManager(Handle);
        ApplyHotkeyMode(initial: true);

        // Автоскрытие панели после показа (F2) через заданную паузу (с обратной анимацией).
        _showTimeout.Interval = _settings.ShowDurationMs > 0 ? _settings.ShowDurationMs : 5000;
        _showTimeout.Tick += (_, _) => AnimatedHide();

        _animTimer.Interval = 16; // ~60 FPS
        _animTimer.Tick += (_, _) => AnimTimerTick();

        // Автоочистка снимка через 20 минут после захвата (если включена настройка).
        _autoClearTimer.Interval = 20 * 60 * 1000;
        _autoClearTimer.Tick += (_, _) =>
        {
            if (_settings.AutoClearBuffer && _hasSnapshot)
                ClearSnapshot(deleteFile: true);
        };

        // Автозахват: меню открыли и держат — через заданную задержку снимаем кадр (таблица успела отрисоваться).
        _autoCaptureTimer.Interval = Math.Clamp(_settings.AutoCaptureDelayMs, 150, 1500);
        _autoCaptureTimer.Tick += (_, _) =>
        {
            _autoCaptureTimer.Stop();
            if (_menuHeld)
                CaptureSnapshot();
        };

        // Запуск сразу в трей: окно не показываем — ни мерцания, ни лишней панели задач.
        // Пользователь вернёт окно из трея (клик/двойной клик/повторный запуск).
        // Основной механизм — Program.Main вызывает Application.Run() без формы,
        // чтобы сама форма гарантированно не показывалась; здесь дублируем на случай
        // прямого запуска окна в других сценариях.
        if (_settings.StartMinimized)
            Hide();

        // «Запущено»: приятный сигнал + растворяющийся логотип (по настройкам).
        if (_settings.StartupSound)
            PlayStartupSound();
        if (_settings.ShowStartupLogo)
            ShowStartupSplash();
    }

    /// <summary>Проигрывает встроенный mp3 — звук запуска, не блокируя UI.</summary>
    /// <remarks>
    /// Воспроизводим через MCI (winmm) в STA-потоке: MCI на MTA не открывает mpegvideo
    /// (rc 263/266), на STA — открывает и поддерживает setaudio volume (50% — вдвое тише).
    /// WPF MediaPlayer и WMP COM в фоновом потоке ненадёжны/молчат без окна.
    /// </remarks>
    private void PlayStartupSound()
    {
        try
        {
            var asm = typeof(MainForm).Assembly;
            using var stream = asm.GetManifestResourceStream("DBDVibeHud.App.Resources.startup.mp3");
            if (stream == null)
                return;
            string tmp = Path.Combine(Path.GetTempPath(), "DBDVibeHud_startup.mp3");
            using (var file = File.Create(tmp))
                stream.CopyTo(file);
            var t = new Thread(() =>
            {
                try
                {
                    PlayMciQuiet(tmp);
                }
                catch (Exception)
                {
                    // звук не критичен
                }
            })
            { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        catch (Exception)
        {
            // не критично
        }
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int mciSendString(string command, System.Text.StringBuilder? returnString, int returnLength, IntPtr hwndCallback);

    /// <summary>MCI-проигрывание mp3 тихо (50%), блокирует поток до конца звука или 5 сек.</summary>
    private static void PlayMciQuiet(string path)
    {
        const string alias = "dbdstartup";
        var sb = new System.Text.StringBuilder(512);
        mciSendString("close " + alias, null!, 0, IntPtr.Zero);
        int rc = mciSendString("open \"" + path + "\" type mpegvideo alias " + alias, sb, sb.Capacity, IntPtr.Zero);
        if (rc != 0)
            return;
        mciSendString("setaudio " + alias + " volume to 300", null!, 0, IntPtr.Zero); // 30% — заметно тише
        mciSendString("play " + alias + " wait", sb, sb.Capacity, IntPtr.Zero);       // до конца
        mciSendString("close " + alias, null!, 0, IntPtr.Zero);
    }

    /// <summary>
    /// Логотип по центру экрана, быстро растворяется в прозрачность.
    /// Даёт понять, что программа запустилась (особенно при запуске в трей).
    /// </summary>
    private void ShowStartupSplash()
    {
        try
        {
            using var logo = LoadLogo();
            int max = 320;
            double k = Math.Min(1.0, (double)max / Math.Max(logo.Width, logo.Height));
            int w = Math.Max(1, (int)(logo.Width * k));
            int h = Math.Max(1, (int)(logo.Height * k));
            using var scaled = new Bitmap(logo, w, h);
            var bgra = new byte[w * h * 4];
            var data = scaled.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                var row = new byte[stride];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(data.Scan0 + y * stride, row, 0, stride);
                    Array.Copy(row, 0, bgra, y * w * 4, w * 4);
                }
            }
            finally
            {
                scaled.UnlockBits(data);
            }

            _splashBgra = bgra;
            _splashW = w;
            _splashH = h;

            var scr = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            int splashX = scr.X + (scr.Width - w) / 2;
            int splashY = scr.Y + (scr.Height - h) / 2;
            _splashX = splashX;
            _splashY = splashY;

            _overlay.UpdateContent(bgra, w, h, splashX, splashY, 1f);
            _overlay.SetVisible(true);
            _splashStart = DateTime.UtcNow;
            _splashTimer.Interval = 33; // ~30 FPS
            _splashTimer.Tick += (_, _) => SplashTick();
            _splashTimer.Start();
        }
        catch (Exception)
        {
            // Не критично: сплэш — украшение, падение не страшно.
        }
    }

    private void SplashTick()
    {
        double elapsed = (DateTime.UtcNow - _splashStart).TotalSeconds;
        // 0.4 c — логотип стоит, 0.8 с — растворяется.
        float alpha = elapsed < 0.4f ? 1f : Math.Max(0f, 1f - (float)(elapsed - 0.4f) / 0.8f);
        if (_splashBgra != null)
            _overlay.UpdateContent(_splashBgra, _splashW, _splashH, _splashX, _splashY, alpha);

        if (alpha <= 0f)
        {
            _splashTimer.Stop();
            _overlay.SetVisible(false);
            _overlay.Clear();
            _splashBgra = null;
        }
    }

    /// <summary>Иконка трея и повторный запуск просят показать главное окно (приложение живёт в трее).</summary>
    public void ShowFromTray()
    {
        if (IsDisposed)
            return;
        ResizeToContent();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Окно уже скрыто в конструкторе при «запуске в трей» (без мерцания).
        // Этот обработчик срабатывает только когда окно показывают из трея —
        // прятать его повторно не нужно.
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide(); // крестик — в трей; выход только из меню трея
            return;
        }
        base.OnFormClosing(e);
    }

    private void BuildTray()
    {
        _tray.Text = "DBDVibe HUD";
        // Меню трея — в стилистике приложения: красная подсветка вместо системной синей,
        // без левой серой полосы под иконки (ShowImageMargin/ShowCheckMargin).
        _trayMenu.Renderer = new AppMenuRenderer();
        _trayMenu.ShowImageMargin = false;
        _trayMenu.ShowCheckMargin = false;
        _trayMenu.BackColor = Theme.Card;
        _trayMenu.ForeColor = Theme.Text;
        _trayMenu.Font = new Font("Segoe UI", 9f);
        _tray.ContextMenuStrip = _trayMenu;
        _tray.Icon = LoadIconFromLogo();
        _tray.Visible = true;
        // Клик по иконке — сразу Настройки (раньше открывалось пустое окно без функций).
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowFromTray();
        };
        FillTrayMenu();
        Notify(NotifyTitle(),
            Loc.F("Захват экрана перков {0}, Показ {1}.",
                CaptureKeyText(), ShowKeyText()));
    }

    /// <summary>Пункты меню трея (пересобираются при смене языка).</summary>
    private void FillTrayMenu()
    {
        _trayMenu.Items.Clear();
        _trayMenu.Items.Add(Loc.T("Захват Tab (F4)"), null, (_, _) => CaptureSnapshot());
        _trayMenu.Items.Add(Loc.T("Показать панель (F2)"), null, (_, _) => ShowSnapshot());
        _trayMenu.Items.Add(Loc.T("Скрыть панель"), null, (_, _) => _overlay.SetVisible(false));
        _trayMenu.Items.Add(Loc.T("Координатор…"), null, (_, _) => OpenLayoutEditor());
        _trayMenu.Items.Add(Loc.T("Открыть окно программы"), null, (_, _) => ShowFromTray());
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

    private void RegisterAllHotKeys(bool includeCapture = true)
    {
        var results = new List<string>();
        // В режиме «Зажатие» клавиша захвата не нужна (снимок делает удержание клавиши меню).
        // Если её всё же зарегистрировать и она совпадёт с клавишей меню — будет двойной захват.
        if (includeCapture)
        {
            AppendHotKeyResult(results, Loc.T("Фиксация (F4)"), _settings.HotkeyCapture,
                _hotKeys.TryRegister("capture", HotkeyIdCapture, _settings.HotkeyCapture));
        }
        // Клавиша «Показать» срабатывает даже при удержанном Shift (бег в игре) — регистрируем
        // все комбинации модификаторов, сопоставляя по virtual key.
        AppendHotKeyResult(results, Loc.T("Показать (F2)"), _settings.HotkeyShow,
            _hotKeys.TryRegisterIgnoringMods("show", HotkeyIdShow, _settings.HotkeyShow));
        if (results.Count > 0)
            Notify(NotifyTitle(), string.Join("\n", results), ToolTipIcon.Warning);
    }

    private static void AppendHotKeyResult(List<string> list, string label, string combo,
        HotKeyManager.HotKeyInfo info)
    {
        if (info.IsRegistered)
            return;
        string pretty = string.IsNullOrWhiteSpace(combo) ? Loc.T("(пустая)") : combo.ToUpperInvariant();
        list.Add(Loc.F("Хоткей {0} ({1}) занят другой программой — откройте Настройки и смените.", label, pretty));
    }

    /// <summary>Показ уведомления трея с кулдауном: одно и то же сообщение не чаще раза
    /// в 6 секунд (показ 5 секунд). Иначе быстрые нажатия копят баллуны в очередь Windows
    /// и они показываются друг за другом.</summary>
    private void Notify(string title, string text, ToolTipIcon icon = ToolTipIcon.Info)
    {
        try
        {
            // Уведомления можно полностью отключить в настройках.
            if (!_settings.ShowNotifications)
                return;
            string key = title + "\n" + text;
            if (_notifyLast.TryGetValue(key, out var last)
                && (DateTime.UtcNow - last).TotalMilliseconds < NotifyCooldownMs)
                return;
            _notifyLast[key] = DateTime.UtcNow;

            // Сброс очереди: прячем иконку — Windows выбрасывает ещё не показанные баллуны.
            _tray.Visible = false;
            _tray.Visible = true;
            _tray.ShowBalloonTip(NotifyShowMs, title, text, icon);
        }
        catch (Exception)
        {
            // уведомления не критичны
        }
    }

    /// <summary>Читаемая клавиша захвата (без пробела в начале) для подписей.</summary>
    private string CaptureKeyText() => KeyText(_settings.HotkeyCapture).Trim();

    /// <summary>Читаемая клавиша показа (без пробела в начале) для подписей.</summary>
    private string ShowKeyText() => KeyText(_settings.HotkeyShow).Trim();

    /// <summary>Читаемая клавиша меню (без пробела в начале) для подписей.</summary>
    private string MenuKeyText() => KeyText(_settings.MenuKey).Trim();

    /// <summary>Заголовок уведомления (например «F4») — всегда название программы + сочетания.</summary>
    private string NotifyTitle() => "DBDVibe HUD";

    /// <summary>
    /// Применяет режим регистрации хоткеев.
    /// "global" — RegisterHotKey (клавиши перехватываются во всей системе; могут заниматься у других приложений).
    /// "game" — низкоуровневый крючок, срабатывает только когда активна игра (список процессов-«игр»);
    ///          в остальных приложениях F2/F4 остаются свободными.
    /// </summary>
    private void ApplyHotkeyMode(bool initial = false)
    {
        _hotKeys.UnregisterAll();
        _llHook?.Dispose();
        _llHook = null;
        _autoCaptureTimer.Stop();
        _menuHeld = false;

        // «Вся система» — регистрируем хоткеи через RegisterHotKey всегда, независимо от режима
        // захвата. Иначе при включённом автозахвате глобальные клавиши вообще не работали.
        bool global = string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);

        // Крючок нужен: в game-режиме (клавиши только в игре) и для удержания клавиши меню
        // (автозахват) — Tab нельзя регистрировать как глобальный хоткей.
        bool needHook = IsAutoCapture || !global;

        if (needHook)
        {
            try
            {
                // «Глобальная» — крючок без фильтра по процессу: удержание клавиши меню должно
                // работать в любой программе. «Только в игре» — фильтр по процессу DBD
                // (проверено тестом: с фильтром вне игры крючок не получает ни одного события).
                _llHook = new LowLevelKeyboardHook
                {
                    GetAllowedProcesses = () => global ? Array.Empty<string>() : GameProcessNames(),
                };
                _llHook.KeyPressed += OnLowLevelKeyPressed;
                _llHook.KeyReleased += OnLowLevelKeyReleased;
            }
            catch (Exception)
            {
                // Крючок не поднялся — откатываемся на глобальные хоткеи, чтобы не оставить без управления.
                _settings.HotkeyMode = "global";
                _settings.Save();
                _llHook = null;
                global = true;
            }
        }

        // В global хоткеи регистрируются всегда (и при ручном, и при авто захвате):
        // Ctrl+F4 и показ должны работать в любой программе. В «Зажатии» клавиша захвата
        // не регистрируется — снимок делает удержание клавиши меню.
        if (global || _llHook == null)
            RegisterAllHotKeys(includeCapture: !IsAutoCapture);
    }

    /// <summary>Режим «Авто»: снимок снимается сам при открытии меню игры.</summary>
    private bool IsAutoCapture =>
        string.Equals(_settings.CaptureMode, "auto", StringComparison.OrdinalIgnoreCase);

    /// <summary>В авторежиме регистрируем только показ; клавиша захвата не нужна.</summary>
    private void RegisterShowHotkeyOnly()
    {
        // Хук уже перехватывает показ; здесь ничего не регистрируем, чтобы Tab остался игре.
    }

    /// <summary>Список имён процессов, в которых должен срабатывать game-режим (без .exe).</summary>
    private IReadOnlyCollection<string> GameProcessNames()
    {
        // По умолчанию — сама игра Dead by Daylight. Пользователь может расширить через настройки (не реализовано).
        return new[] { "DeadByDaylight", "DeadByDaylight-Win64-Shipping" };
    }

    /// <summary>Обработчик клавиш из низкоуровневого крючка (game-режим).</summary>
    private void OnLowLevelKeyPressed(uint vkCode)
    {
        try
        {
            uint capVk = HotKeyManager.Parse(_settings.HotkeyCapture)?.Vk ?? 0;
            uint showVk = HotKeyManager.Parse(_settings.HotkeyShow)?.Vk ?? 0;
            bool global = string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);

            // Автозахват: меню игры открыли клавишей меню. Если комбинация с модификатором
            // (например Ctrl+F3), требуем именно эти модификаторы; для «чистой» клавиши —
            // чтобы модификаторы не были зажаты (Alt+Tab не должен считаться открытием меню).
            if (IsAutoCapture)
            {
                var menu = HotKeyManager.Parse(_settings.MenuKey);
                if (menu is { } m && vkCode == m.Vk && LowLevelKeyboardHook.ModifiersMatch(m.Mods))
                {
                    BeginAutoCapture();
                }
                // В global захват/показ приходят из RegisterHotKey — крючок их не дублирует.
                if (global)
                    return;
            }
            else if (!global && vkCode == capVk)
            {
                BeginInvoke(CaptureSnapshot);
                return;
            }

            if (!global && vkCode == showVk)
                BeginInvoke(ShowSnapshot);
        }
        catch (Exception)
        {
            // не критично
        }
    }

    /// <summary>Отпускание клавиши: быстрое «чирканье» меню отменяет запланированный автозахват.</summary>
    private void OnLowLevelKeyReleased(uint vkCode)
    {
        try
        {
            if (!IsAutoCapture)
                return;
            uint menuVk = HotKeyManager.Parse(_settings.MenuKey)?.Vk ?? 0;
            if (menuVk != 0 && vkCode == menuVk)
            {
                _menuHeld = false;
                _autoCaptureTimer.Stop();
            }
        }
        catch (Exception)
        {
            // не критично
        }
    }

    /// <summary>Меню открыли: ждём выдержку, чтобы таблица успела отрисоваться.</summary>
    private void BeginAutoCapture()
    {
        if (_menuHeld)
            return; // автоповтор удержания не должен плодить захваты
        _menuHeld = true;
        _autoCaptureTimer.Stop();
        _autoCaptureTimer.Start();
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
                Notify(NotifyTitle(), Loc.T("Не удалось снять экран."), ToolTipIcon.Warning);
                return;
            }

            var panels = BuildPanelsFromFrame(frame, w, h);
            if (panels == null)
            {
                Notify(NotifyTitle(),
                    Loc.T("Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4."),
                    ToolTipIcon.Warning);
                return;
            }
            if (panels.Count == 0)
            {
                Notify(NotifyTitle(),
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
            // Новый снимок обнуляет счётчик показов: лимит отсчитывается от свежего захвата.
            _showCount = 0;
            // Таймер автоочистки: снимок живёт максимум 20 минут после захвата.
            _captureTime = DateTime.UtcNow;
            _autoClearTimer.Stop();
            _autoClearTimer.Start();
            Notify(NotifyTitle(),
                IsAutoCapture
                    ? Loc.T("Снимок обновлён.")
                    : Loc.F("Захват экрана перков {0}, Показ {1}.",
                        CaptureKeyText(), ShowKeyText()));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CaptureSnapshot: " + ex);
            Notify(NotifyTitle(), Loc.T("Ошибка захвата: ") + ex.Message, ToolTipIcon.Warning);
        }
    }

    /// <summary>
    /// Собирает панели игроков и подношения из полного кадра (BGRA): вырезка строк по шаблону,
    /// масштаб и явные размеры вывода. null — строки не вырезались.
    /// </summary>
    private List<(byte[] Bgra, int W, int H, int Player)>? BuildPanelsFromFrame(byte[] frame, int w, int h)
    {
        var panels = new List<(byte[] Bgra, int W, int H, int Player)>();

        // Ручной режим: панели — это пользовательские области (ManualZones), каждая своим кропом.
        if (_settings.Layout.ZoneMode == 1)
        {
            var zones = _settings.Layout.ManualZones;
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                // «Захват» — читать кроп; «Вывод» — показывать панель в оверлее.
                if (!z.Enabled || !z.ShowOutput || z.CaptWidth <= 0.001f || z.CaptHeight <= 0.001f)
                    continue;
                int zx = (int)(z.CaptLeft * w);
                int zy = (int)(z.CaptTop * h);
                int zw = Math.Max(1, (int)(z.CaptWidth * w));
                int zh = Math.Max(1, (int)(z.CaptHeight * h));

                // Зона с формой (ромб/круг/шестиугольник/квадрат): кроп режется формой —
                // пиксели вне фигуры прозрачные, вывод повторяет фигуру зоны.
                if (z.Shape != AreaShape.Rectangle)
                {
                    var crop = CropArea(frame, w, h, zx, zy, zw, zh);
                    if (crop == null)
                        continue;
                    crop = ScaleCrop(crop, zw, zh, z.CaptScale, _settings.Layout.Resampler);
                    int cw = crop.Length / 4 / Math.Max(1, (int)Math.Round(zh * (z.CaptScale <= 0 ? 1f : z.CaptScale)));
                    int ch = Math.Max(1, (int)Math.Round(zh * (z.CaptScale <= 0 ? 1f : z.CaptScale)));

                    // Фигуру маскируем СРАЗУ в финальном размере вывода: раньше маска
                    // накладывалась на кроп (90×90), а потом весь кадр неравномерно
                    // растягивался до OutW×OutH (гекс 78×90) — контур сжимался по X,
                    // и шестиугольник выглядел «другой фигурой».
                    int fw, fh;
                    int ow = z.OutPixelsW(w);
                    int oh = z.OutPixelsH(h);
                    if (ow > 0 && oh > 0)
                    {
                        fw = ow;
                        fh = oh;
                    }
                    else
                    {
                        float sc = z.Scale <= 0 ? 1f : z.Scale;
                        fw = Math.Max(1, (int)Math.Round(cw * sc));
                        fh = Math.Max(1, (int)Math.Round(ch * sc));
                    }
                    if (z.Shape == AreaShape.Circle)
                    {
                        int side = Math.Max(fw, fh);
                        fw = side;
                        fh = side;
                    }

                    crop = ScaleCropTo(crop, cw, ch, fw, fh, _settings.Layout.Resampler);
                    if (crop == null)
                        continue;
                    var shaped = CropShapeMask(crop, fw, fh, z.Shape);
                    if (shaped == null)
                        continue;
                    var cutRow = new TabStripCut.RowCut(shaped, fw, fh);
                    // scale=1: размер уже финальный, ComposeAt только добавит рамку/подложку.
                    var compRow = StripRenderer.ComposeAt(cutRow, 1f, frame: ShapeFrameSpec(z.Shape, z.Frame));
                    if (compRow != null)
                        panels.Add((compRow.Bgra, compRow.Width, compRow.Height, ManualBase + i));
                    continue;
                }

                var crop2 = CropArea(frame, w, h, zx, zy, zw, zh);
                if (crop2 == null)
                    continue;
                crop2 = ScaleCrop(crop2, zw, zh, z.CaptScale, _settings.Layout.Resampler);
                int cw2 = crop2.Length / 4 / Math.Max(1, (int)Math.Round(zh * (z.CaptScale <= 0 ? 1f : z.CaptScale)));
                int ch2 = Math.Max(1, (int)Math.Round(zh * (z.CaptScale <= 0 ? 1f : z.CaptScale)));
                var cut = new TabStripCut.RowCut(crop2, cw2, ch2);
                var composed = StripRenderer.ComposeAt(cut, z.Scale <= 0 ? 1f : z.Scale, frame: ToFrameSpec(z.Frame));
                composed = ApplyOutputSize(composed, z.OutPixelsW(w), z.OutPixelsH(h));
                if (composed != null)
                    panels.Add((composed.Bgra, composed.Width, composed.Height, ManualBase + i));
            }
            SharpenPanels(panels, _settings.Layout.Sharpness, _settings.Layout.SharpMode);
            return panels;
        }

        // Авто-режим (текущая реализация): нарезка по строкам Tab.
        var template = BuildTemplate(_settings.Layout);
        var cutter = new TabStripCut(template);
        var rows = cutter.Cut(frame, w, h);
        if (rows == null || rows.Count < 4)
            return null;

        // Собираем панели по всем 4 строкам Tab; скрытые (по умолчанию «Пользователь») пропускаем.
        int rowsCount = Math.Min(rows.Count, _settings.Layout.Panels.Count);
        for (int i = 0; i < rowsCount; i++)
        {
            var cfg = _settings.Layout.Panels[i];
            if (cfg.Hidden)
                continue;
            var composed = StripRenderer.ComposeAt(rows[i], cfg.Scale <= 0 ? _settings.Scale : cfg.Scale, frame: ToFrameSpec(cfg.Frame));
            composed = ApplyOutputSize(composed, cfg.OutPixelsW(w), cfg.OutPixelsH(h));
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
                var composed = StripRenderer.ComposeAt(cut, killer.Scale <= 0 ? 1f : killer.Scale, frame: ToFrameSpec(killer.Frame));
                composed = ApplyOutputSize(composed, killer.OutPixelsW(w), killer.OutPixelsH(h));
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
                var mcomposed = StripRenderer.ComposeAt(mcut, my.Scale <= 0 ? 1f : my.Scale, frame: ToFrameSpec(my.Frame));
                mcomposed = ApplyOutputSize(mcomposed, my.OutPixelsW(w), my.OutPixelsH(h));
                if (mcomposed != null)
                    panels.Add((mcomposed.Bgra, mcomposed.Width, mcomposed.Height, MyIndex));
            }
        }

        // Отдельная область «Карта» (название локации), выключена по умолчанию.
        var map = _settings.Layout.MapZone;
        if (map.Enabled && map.CaptWidth > 0.001f && map.CaptHeight > 0.001f)
        {
            int mx = (int)(map.CaptLeft * w);
            int my_ = (int)(map.CaptTop * h);
            int mw = Math.Max(1, (int)(map.CaptWidth * w));
            int mh = Math.Max(1, (int)(map.CaptHeight * h));
            var mcrop = CropArea(frame, w, h, mx, my_, mw, mh);
            if (mcrop != null)
            {
                var mcut = new TabStripCut.RowCut(mcrop, mw, mh);
                var mcomposed = StripRenderer.ComposeAt(mcut, map.Scale <= 0 ? 1f : map.Scale, frame: ToFrameSpec(map.Frame));
                mcomposed = ApplyOutputSize(mcomposed, map.OutPixelsW(w), map.OutPixelsH(h));
                if (mcomposed != null)
                    panels.Add((mcomposed.Bgra, mcomposed.Width, mcomposed.Height, MapIndex));
            }
        }

        SharpenPanels(panels, _settings.Layout.Sharpness, _settings.Layout.SharpMode);
        return panels;
    }

    /// <summary>Применяет явный размер вывода (px), заданный в редакторе (0 — авто).
    /// Для круга (forceSquare=true) размер приводится к квадрату по большей стороне,
    /// чтобы вывод оставался кругом и не растягивался в эллипс.</summary>
    private StripFrame? ApplyOutputSize(StripFrame? frame, int outW, int outH, bool forceSquare = false)
    {
        if (frame == null || outW <= 0 || outH <= 0)
            return frame;
        if (forceSquare && outW != outH)
        {
            int side = Math.Max(outW, outH);
            outW = side;
            outH = side;
        }
        if (_settings.Layout.Resampler == 1)
            return StripRenderer.ResizeLanczos(frame, outW, outH) ?? frame;
        return StripRenderer.Resize(frame, outW, outH) ?? frame;
    }

    /// <summary>Лёгкий unsharp mask для маленьких панелей (0 — выключено).</summary>
    private static void SharpenPanels(List<(byte[] Bgra, int W, int H, int Player)> panels, int sharpness, int mode)
    {
        int pct = Math.Clamp(sharpness, 0, 100);
        if (pct <= 0 || panels == null)
            return;

        if (mode == 1)
        {
            // CAS: контрастно-адаптивная резкость, без ореолов на мелких деталях.
            float strength = pct / 100f;
            for (int i = 0; i < panels.Count; i++)
            {
                var (src, w, h, player) = panels[i];
                if (w < 3 || h < 3)
                    continue;
                var dst = (byte[])src.Clone();
                for (int y = 1; y < h - 1; y++)
                {
                    int row = y * w;
                    for (int x = 1; x < w - 1; x++)
                    {
                        int idx = (row + x) * 4;
                        if (src[idx + 3] == 0)
                            continue;
                        for (int c = 0; c < 3; c++)
                        {
                            float e = src[idx + c] / 255f;
                            float b = src[((y - 1) * w + x) * 4 + c] / 255f;
                            float d = src[(row + x - 1) * 4 + c] / 255f;
                            float f = src[(row + x + 1) * 4 + c] / 255f;
                            float hh = src[((y + 1) * w + x) * 4 + c] / 255f;
                            float mn = Math.Min(Math.Min(b, d), Math.Min(f, hh));
                            float mx = Math.Max(Math.Max(b, d), Math.Max(f, hh));
                            float amp = Math.Clamp(Math.Min(mn, 1f - mx) / Math.Max(mx, 1e-4f), 0f, 1f);
                            amp = MathF.Sqrt(amp) * strength;
                            if (amp <= 0.0001f)
                                continue;
                            float wgt = -amp / (8f - 3f * amp);
                            float o = (b * wgt + d * wgt + f * wgt + hh * wgt + e) / (1f + 4f * wgt);
                            dst[idx + c] = (byte)Math.Clamp((int)Math.Round(o * 255f), 0, 255);
                        }
                    }
                }
                panels[i] = (dst, w, h, player);
            }
            return;
        }

        float amount = pct / 100f * 1.2f;
        for (int i = 0; i < panels.Count; i++)
        {
            var (src, w, h, player) = panels[i];
            if (w < 3 || h < 3)
                continue;
            var dst = (byte[])src.Clone();
            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = (row + x) * 4;
                    if (src[idx + 3] == 0)
                        continue;
                    for (int c = 0; c < 3; c++)
                    {
                        int sum = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                sum += src[((y + dy) * w + (x + dx)) * 4 + c];
                        int avg = sum / 9;
                        int v = src[idx + c];
                        int s = v + (int)Math.Round((v - avg) * amount);
                        dst[idx + c] = (byte)Math.Clamp(s, 0, 255);
                    }
                }
            }
            panels[i] = (dst, w, h, player);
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

    /// <summary>Масштабирует BGRA-кроп (захват) — отдельный масштаб зоны захвата CaptScale.
    /// Nearest-neighbor, увеличивает кроп в scale раз (scale ≤ 1 не меняет).</summary>
    private static byte[]? ScaleCrop(byte[]? bgra, int cw, int ch, float scale, int resampler)
    {
        if (bgra == null || cw <= 0 || ch <= 0 || scale <= 0f || Math.Abs(scale - 1f) < 0.001f)
            return bgra;
        int nw = Math.Max(1, (int)Math.Round(cw * scale));
        int nh = Math.Max(1, (int)Math.Round(ch * scale));
        if (nw == cw && nh == ch)
            return bgra;
        return ScaleCropTo(bgra, cw, ch, nw, nh, resampler);
    }

    /// <summary>Масштабирует BGRA-кроп до ТОЧНОГО размера (бикубик) — для фигурного вывода.
    /// Нужно, чтобы маску фигуры накладывать уже в финальной геометрии: иначе после маски
    /// неравномерный resize до OutW×OutH сжимает контур (гекс превращается в «другую фигуру»).</summary>
    private static byte[]? ScaleCropTo(byte[]? bgra, int cw, int ch, int nw, int nh, int resampler)
    {
        if (bgra == null || cw <= 0 || ch <= 0 || nw <= 0 || nh <= 0)
            return null;
        if (cw == nw && ch == nh)
            return bgra;
        if (resampler == 1)
            return StripRenderer.ResizeLanczos(new StripFrame(bgra, cw, ch, 0, 0), nw, nh)?.Bgra;

        using var src = new Bitmap(cw, ch, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var sd = src.LockBits(new Rectangle(0, 0, cw, ch),
            System.Drawing.Imaging.ImageLockMode.WriteOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, sd.Scan0, cw * ch * 4);
        }
        finally
        {
            src.UnlockBits(sd);
        }

        using var dst = new Bitmap(nw, nh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImage(src, new Rectangle(0, 0, nw, nh), 0, 0, cw, ch, GraphicsUnit.Pixel);
        }

        var bytes = new byte[nw * nh * 4];
        var dd = dst.LockBits(new Rectangle(0, 0, nw, nh),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(dd.Stride);
            var row = new byte[stride];
            for (int y = 0; y < nh; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(dd.Scan0, y * dd.Stride), row, 0, stride);
                Array.Copy(row, 0, bytes, y * nw * 4, nw * 4);
            }
        }
        finally
        {
            dst.UnlockBits(dd);
        }
        return bytes;
    }
    private static byte[]? CropShapeMask(byte[] bgra, int cw, int ch, int shape)
    {
        if (bgra == null || cw <= 0 || ch <= 0)
            return null;
        if (shape == AreaShape.Rectangle)
            return bgra;

        byte[] mask = new byte[bgra.Length];
        var rect = new RectangleF(0, 0, cw, ch);
        // Круг всегда вписываем в КВАДРАТ (сторона = max(cw,ch)), иначе при некратных
        // OutW/OutH маска была эллипсом и вокруг круга оставался «квадрат».
        if (shape == AreaShape.Circle)
        {
            int side = Math.Max(cw, ch);
            float ccx = cw / 2f;
            float ccy = ch / 2f;
            float rad = side / 2f;
            for (int yy = 0; yy < ch; yy++)
            {
                for (int xx = 0; xx < cw; xx++)
                {
                    float dx = (xx + 0.5f - ccx);
                    float dy = (yy + 0.5f - ccy);
                    if (dx * dx + dy * dy > rad * rad)
                        continue;
                    int dst = (yy * cw + xx) * 4;
                    mask[dst] = bgra[dst];
                    mask[dst + 1] = bgra[dst + 1];
                    mask[dst + 2] = bgra[dst + 2];
                    mask[dst + 3] = bgra[dst + 3];
                }
            }
            return mask;
        }
        for (int yy = 0; yy < ch; yy++)
        {
            for (int xx = 0; xx < cw; xx++)
            {
                if (!LayoutEditorForm.ShapeContains(shape, rect, new PointF(xx + 0.5f, yy + 0.5f)))
                    continue; // вне фигуры — оставляем прозрачным
                int dst = (yy * cw + xx) * 4;
                int src = dst;
                mask[dst] = bgra[src];
                mask[dst + 1] = bgra[src + 1];
                mask[dst + 2] = bgra[src + 2];
                mask[dst + 3] = bgra[src + 3];
            }
        }
        return mask;
    }

    /// <summary>F2: показывает запомненные панели в позициях из раскладки, с анимацией.</summary>
    private void ShowSnapshot()
    {
        List<(byte[] Bgra, int W, int H, int Player)> panels;
        lock (this)
        {
            if (!_hasSnapshot || _panels.Count == 0)
            {
                Notify(NotifyTitle(),
                    Loc.F("Сначала захватите снимок ({0}) с открытым Tab в игре.", CaptureKeyText()),
                    ToolTipIcon.Warning);
                return;
            }
            panels = new List<(byte[] Bgra, int W, int H, int Player)>(_panels);
        }

        ShowPanels(panels, demo: false);
    }

    /// <summary>Показ набора панелей с анимацией (demo — из снимка редактора, автоскрытие всегда).</summary>
    private void ShowPanels(List<(byte[] Bgra, int W, int H, int Player)> panels, bool demo)
    {
        // Один вызов «Показ» = один показ панели. Число показов — отдельный счётчик
        // (лимит перед очисткой), а не повторы подряд.
        _showCount++;
        StartShowOnce(panels, demo);
        ApplyShowLimit();
    }

    /// <summary>Если достигнут лимит показов (ShowLimit > 0) — очищаем снимок после показа.</summary>
    private void ApplyShowLimit()
    {
        if (_settings.ShowLimit <= 0)
            return;
        if (_showCount >= _settings.ShowLimit)
        {
            _showCount = 0;
            _autoClearTimer.Stop();
            if (_hasSnapshot)
                ClearSnapshot();
        }
    }

    /// <summary>Один цикл показа (появление + автоскрытие).</summary>
    private void StartShowOnce(List<(byte[] Bgra, int W, int H, int Player)> panels, bool demo)
    {
        if (panels == null || panels.Count == 0)
            return;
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

        // Сначала рисуем первый кадр (прозрачный при fade/slide) и показываем окно,
        // и только потом запускаем отсчёт: создание/показ layered-окна не должно
        // съедать начало анимации появления (из-за этого fade-in был почти не виден).
        RenderPanelsAtTime(panels, rects, 0.0, hidePhase: false);
        _overlay.SetVisible(true);
        _anim.StartedAt = DateTime.UtcNow;
        _animTimer.Start();
        ScheduleAutoHide(demo);
    }

    /// <summary>Завершение одного цикла показа.</summary>
    private void FinishShowCycle()
    {
        _animTimer.Stop();
        _isAnimating = false;
        _anim = null;
        _animPanels = null;
        _overlay.SetVisible(false);

        // Автоочистка по чекбоксу «Очищать снимок после показа» — прежнее поведение.
        if (_settings.AutoClearBuffer)
            ClearSnapshot();
    }

    /// <summary>Плей в редакторе: демонстрация анимации по сохранённому снимку и областям.</summary>
    public void PlayPreview(string? pathOverride = null)
    {
        // Редактор передаёт снимок «Захват» (жёлтая группа) — Play берёт содержимое из него.
        string path = !string.IsNullOrWhiteSpace(pathOverride) && File.Exists(pathOverride)
            ? pathOverride!
            : SnapshotPath;
        if (!File.Exists(path))
            path = _settings.LastLayoutPng;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Notify(NotifyTitle(),
                Loc.T("Снимок не найден — сделайте захват или откройте PNG в редакторе."), ToolTipIcon.Warning);
            return;
        }

        var bgra = LoadBgra(path, out int w, out int h);
        if (bgra == null)
        {
            Notify(NotifyTitle(), Loc.T("Не удалось снять экран."), ToolTipIcon.Warning);
            return;
        }

        var panels = BuildPanelsFromFrame(bgra, w, h);
        if (panels == null)
        {
            Notify(NotifyTitle(),
                Loc.T("Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4."),
                ToolTipIcon.Warning);
            return;
        }
        if (panels.Count == 0)
        {
            Notify(NotifyTitle(),
                Loc.T("Все панели скрыты. Включите хотя бы одного игрока или подношение в редакторе раскладки."),
                ToolTipIcon.Warning);
            return;
        }

        ShowPanels(panels, demo: true);
    }

    /// <summary>Снимок, который открывает редактор (полный кадр экрана).</summary>
    private static string SnapshotPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDVibeHud", "layout_source.png");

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

    /// <summary>Центр вывода элемента: панель игрока или область подношения киллера/своего/карты.</summary>
    private (float X, float Y) ItemCenter(int item)
    {
        if (item >= ManualBase)
        {
            var z = _settings.Layout.ManualZoneAt(item - ManualBase);
            return z == null ? (0.5f, 0.5f) : (z.X, z.Y);
        }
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
        if (item == MapIndex)
        {
            var m = _settings.Layout.MapZone;
            return (m.X, m.Y);
        }
        if (item >= 0 && item < _settings.Layout.Panels.Count)
        {
            var p = _settings.Layout.Panels[item];
            return (p.X, p.Y);
        }
        return (0.5f, 0.5f);
    }

    /// <summary>Ручная зона по индексу панели (или null).</summary>
    private AreaConfig? ManualZoneOf(int item) =>
        item >= ManualBase ? _settings.Layout.ManualZoneAt(item - ManualBase) : null;

    /// <summary>Свойства анимации элемента: типы появления/исчезания и направление Slide в обе стороны.</summary>
    private (int Show, int Hide, string SlideFrom, string HideSlideFrom) ItemAnim(int item)
    {
        var z = ManualZoneOf(item);
        if (z != null)
            return (z.AnimShow, z.AnimHide, z.SlideFrom, z.HideSlideFrom);
        if (item is KillerIndex or MyIndex or MapIndex)
        {
            var k = item == KillerIndex ? _settings.Layout.KillerOffering
                : item == MyIndex ? _settings.Layout.MyOffering
                : _settings.Layout.MapZone;
            return (k.AnimShow, k.AnimHide, k.SlideFrom, k.HideSlideFrom);
        }
        if (item >= 0 && item < _settings.Layout.Panels.Count)
        {
            var p = _settings.Layout.Panels[item];
            return (p.AnimShow, p.AnimHide, p.SlideFrom, p.HideSlideFrom);
        }
        return (AnimKind.Slide, AnimKind.Fade, "top", "top");
    }

    /// <summary>Дополнительные эффекты элемента для фазы показа/скрытия.</summary>
    private List<PanelEffect> ItemExtras(int item, bool show)
    {
        var z = ManualZoneOf(item);
        if (z != null)
            return show ? z.ShowExtras : z.HideExtras;
        if (item is KillerIndex or MyIndex or MapIndex)
        {
            var k = item == KillerIndex ? _settings.Layout.KillerOffering
                : item == MyIndex ? _settings.Layout.MyOffering
                : _settings.Layout.MapZone;
            return show ? k.ShowExtras : k.HideExtras;
        }
        if (item >= 0 && item < _settings.Layout.Panels.Count)
        {
            var p = _settings.Layout.Panels[item];
            return show ? p.ShowExtras : p.HideExtras;
        }
        return new List<PanelEffect>();
    }

    /// <summary>Длительность фазы элемента (мс): длительность × нелинейный зазор скорости (100 = мгновенно).</summary>
    private double PhaseDuration(int item, bool show)
    {
        int durMs, speed;
        var z = ManualZoneOf(item);
        if (z != null)
        {
            durMs = show ? z.ShowDurationMs : z.HideDurationMs;
            speed = show ? z.ShowSpeed : z.HideSpeed;
        }
        else if (item is KillerIndex or MyIndex or MapIndex)
        {
            var k = item == KillerIndex ? _settings.Layout.KillerOffering
                : item == MyIndex ? _settings.Layout.MyOffering
                : _settings.Layout.MapZone;
            durMs = show ? k.ShowDurationMs : k.HideDurationMs;
            speed = show ? k.ShowSpeed : k.HideSpeed;
        }
        else if (item < _settings.Layout.Panels.Count)
        {
            var p = _settings.Layout.Panels[item];
            durMs = show ? p.ShowDurationMs : p.HideDurationMs;
            speed = show ? p.ShowSpeed : p.HideSpeed;
        }
        else
        {
            return 0;
        }
        return PhaseDurationFor(durMs, speed);
    }

    /// <summary>Длительность фазы по длительности и скорости (общий расчёт для панели и эффектов).</summary>
    private static double PhaseDurationFor(int durMs, int speed)
    {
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
    /// Рисует кадр анимации: для каждой панели — свой основной эффект (AnimShow/AnimHide)
    /// плюс дополнительные эффекты (ShowExtras/HideExtras). Эффекты композируются:
    /// alpha перемножается, сдвиг суммируется, масштаб перемножается, частицы каждого
    /// эффекта рисуются отдельным слоем поверх панели.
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

            // Композиция эффектов: alpha, масштаб и сдвиг накапливаются.
            float alpha = 1f;
            float scaleW = 1f, scaleH = 1f;
            float dx = 0f, dy = 0f;

            // Основной эффект.
            ApplyEffect(anim, slideDir, vis, rect.W, rect.H, ref alpha, ref scaleW, ref scaleH, ref dx, ref dy);

            // Дополнительные эффекты — поверх основного.
            var extras = ItemExtras(p.Player, show: !hidePhase);
            foreach (var ex in extras)
            {
                if (ex.Kind <= AnimKind.None)
                    continue;
                float strength = Math.Clamp(ex.Intensity, 0, 100) / 100f;
                // Собственный тайминг эффекта: если задана длительность (0 = не задана),
                // эффект живёт в своей шкале времени, иначе — в шкале панели.
                float exVis = vis;
                if (ex.ShowDurationMs > 0)
                {
                    double exDur = PhaseDurationFor(ex.ShowDurationMs, ex.ShowSpeed);
                    double exRaw = exDur <= 0 ? 1.0 : Math.Clamp(elapsedMs / exDur, 0.0, 1.0);
                    exVis = hidePhase ? (float)(1.0 - exRaw) : (float)exRaw;
                }
                ApplyEffect(ex.Kind, ex.SlideFrom, exVis, rect.W, rect.H,
                    ref alpha, ref scaleW, ref scaleH, ref dx, ref dy, strength);
            }

            if (alpha <= 0.001f)
                continue;

            int w = Math.Max(1, (int)(p.W * scaleW));
            int h = Math.Max(1, (int)(p.H * scaleH));
            int cx = rect.X + rect.W / 2;
            int x = cx - w / 2 + (int)dx;
            int y = rect.Y + (int)dy + (rect.H - h) / 2;

            // Целевой монитор панели (для клампа и виртуального старта слайда).
            var targetScreen = Screen.FromRectangle(new Rectangle(rect.X, rect.Y, rect.W, rect.H));
            var tb = targetScreen.Bounds;

            // Слайд (показ/скрытие): старт и уход — виртуально за краем экрана,
            // а не сдвиг на ширину элемента (иначе у края элемент «стоит» и не выезжает).
            bool slide = anim == AnimKind.Slide && vis < 0.999f;
            if (slide)
            {
                float ev2 = 1f - (1f - vis) * (1f - vis);
                int finalX = cx - w / 2;
                int finalY = rect.Y + (rect.H - h) / 2;
                switch (slideDir)
                {
                    case "left": x = (int)Math.Round(tb.Left - w + (finalX - (tb.Left - w)) * ev2); break;
                    case "right": x = (int)Math.Round(tb.Right + (finalX - tb.Right) * ev2); break;
                    case "top": y = (int)Math.Round(tb.Top - h + (finalY - (tb.Top - h)) * ev2); break;
                    case "bottom": y = (int)Math.Round(tb.Bottom + (finalY - tb.Bottom) * ev2); break;
                }
            }

            // В конечной позиции элемент целиком в кадре; во время слайда может выходить за край.
            int minX = slide && slideDir == "left" ? tb.Left - w : tb.Left;
            int maxX = slide && slideDir == "right" ? tb.Right + w : Math.Max(tb.Left, tb.Right - w);
            int minY = slide && slideDir == "top" ? tb.Top - h : tb.Top;
            int maxY = slide && slideDir == "bottom" ? tb.Bottom + h : Math.Max(tb.Top, tb.Bottom - h);
            x = Math.Clamp(x, minX, maxX);
            y = Math.Clamp(y, minY, maxY);

            layers.Add(new OverlayWindow.PanelLayer(p.Bgra, w, h, x, y, _settings.Opacity * alpha));

            // Частицы: каждый эффект с частицами рисует свой слой поверх панели.
            if (AnimKind.HasParticles(anim))
                AddParticles(layers, p, w, h, x, y, anim, vis);

            foreach (var ex in extras)
            {
                if (ex.Kind > AnimKind.None && AnimKind.HasParticles(ex.Kind))
                    AddParticles(layers, p, w, h, x, y, ex.Kind, vis);
            }
        }

        _overlay.UpdateScene(layers);
    }

    /// <summary>
    /// Применяет один эффект к композиции: alpha перемножается, сдвиг суммируется,
    /// масштаб перемножается. Использует полный прогресс vis (0..1 по фазе панели).
    /// </summary>
    private static void ApplyEffect(int anim, string slideDir, float vis,
        float rectW, float rectH, ref float alpha, ref float scaleW, ref float scaleH,
        ref float dx, ref float dy, float strength = 1f)
    {
        float ev = 1f - (1f - vis) * (1f - vis); // ease-out

        switch (anim)
        {
            case AnimKind.None:
                alpha *= vis > 0.001f ? 1f : 0f;
                break;

            case AnimKind.Fade:
                // Сила 0 = мгновенно прозрачный. В остальном — обычное появление.
                if (strength <= 0f)
                    alpha *= vis > 0.001f ? 1f : 0f;
                else
                    alpha *= vis > 0.001f ? (float)Math.Pow(ev, 1f / strength) : 0f;
                break;

            case AnimKind.Slide:
            {
                alpha *= ev;
                float off = (1f - ev) * strength;
                switch (slideDir)
                {
                    case "left": dx += -rectW * off; break;
                    case "right": dx += rectW * off; break;
                    case "bottom": dy += rectH * off; break;
                    default: dy += -rectH * off; break; // top
                }
                break;
            }

            case AnimKind.Pop:
            {
                // Плавный «выстрел» с лёгкой пружинкой: масштаб из 0.7 → 1.05 → 1.0.
                alpha *= ev;
                float s = 0.70f + 0.30f * ev;
                if (ev > 0.7f)
                {
                    float t = (ev - 0.7f) / 0.3f;
                    float spring = (float)(0.06 * Math.Sin(t * Math.PI * 2.0) * (1.0 - t));
                    s += spring * strength;
                }
                s = Math.Clamp(s, 0.4f, 1.4f);
                scaleW *= s;
                scaleH *= s;
                break;
            }

            case AnimKind.Zoom3D:
            {
                // Честный масштабный зум с перспективой: высота меняется чуть меньше ширины,
                // но без «квадрата» и без сдвига вниз. Начало 0.55 → конечный 1.0.
                alpha *= ev;
                float s = 0.55f + 0.45f * ev;
                float sDepth = 0.75f + 0.25f * ev; // «глубина»: ширина быстрее высоты, но плавно
                scaleW *= s * (1f + 0.12f * (1f - sDepth));
                scaleH *= s * sDepth;
                break;
            }

            case AnimKind.Glitch:
            {
                // Контролируемый глитч: лёгкое дрожание и мерцание, затухающие к концу фазы.
                alpha *= ev;
                float damp = (1f - ev) * strength;
                float jx = (float)(Math.Sin(vis * 38.0) * 6.0 - Math.Sin(vis * 91.0) * 2.0) * damp;
                float jy = (float)(Math.Cos(vis * 57.0) * 2.0) * damp;
                dx += jx;
                dy += jy;
                alpha *= 0.9f + 0.1f * (float)Math.Abs(Math.Sin(vis * 33.0));
                break;
            }

            case AnimKind.Spin:
            {
                // Плавное вращение вокруг центра: -110° → 0° по входу, 0° → +110° по выходу.
                alpha *= ev;
                float angle = (float)((1f - ev) * 110.0 * Math.PI / 180.0);
                // Применяем через центр: вращение вокруг центра — нужно пиксельный поворот, но
                // в композиции доступны только scale/dx/dy. Используем scale + сдвиг как
                // псевдовращение (узкий эффект — горизонтальный сдвиг по бокам).
                float squeeze = 0.35f + 0.65f * ev;
                scaleW *= squeeze;
                scaleH *= 0.8f + 0.2f * ev;
                break;
            }

            case AnimKind.Impulse:
            {
                // Импульс: резкое увеличение со вспышкой и плавным возвратом к 1.0.
                alpha *= ev;
                float s = 0.8f + 0.2f * ev;
                if (ev > 0.35f)
                {
                    float t = (ev - 0.35f) / 0.65f;
                    s += (float)(0.18 * Math.Sin(t * Math.PI * 2.0) * (1.0 - t));
                }
                s = Math.Clamp(s, 0.6f, 1.5f);
                scaleW *= s;
                scaleH *= s;
                alpha *= 0.85f + 0.15f * (float)Math.Sin(ev * Math.PI); // вспышка ближе к концу
                break;
            }

            case AnimKind.Shine:
            {
                // Блик: появляется с белым свечением по краю, затем проясняется.
                alpha *= ev;
                float shine = (float)(Math.Sin(ev * Math.PI)); // 0→1→0
                alpha *= 0.75f + 0.25f * shine;
                float s = 1f + 0.06f * shine * strength;
                scaleW *= s;
                scaleH *= s;
                break;
            }

            case AnimKind.Flip:
            {
                // Разворот (3D): ширина сжимается к середине фазы, затем распрямляется.
                alpha *= ev;
                float mid = Math.Abs(ev - 0.5f) * 2f; // 1 в середине, 0 по краям
                float sw = 0.15f + 0.85f * mid;
                scaleW *= sw;
                scaleH *= 1f;
                break;
            }

            case AnimKind.Shake:
            {
                // Тряска: короткое дрожание с затуханием к концу.
                alpha *= ev;
                float damp = (1f - ev) * strength;
                float a = (float)(Math.Sin(vis * 42.0) * 5.0) * damp;
                float b = (float)(Math.Cos(vis * 67.0) * 4.0) * damp;
                dx += a;
                dy += b;
                break;
            }

            default: // Stars / Sparks / Smoke — панель плавно, частицы отдельным слоем
                alpha *= ev;
                break;
        }
    }

    /// <summary>Добавляет слой частиц эффекта поверх панели (звёзды / искры / дым).</summary>
    private void AddParticles(List<OverlayWindow.PanelLayer> layers,
        (byte[] Bgra, int W, int H, int Player) p, int w, int h, int x, int y,
        int kind, float vis)
    {
        float particleSeconds = (float)((DateTime.UtcNow - _particleClock).TotalSeconds * 3.0);
        var fx = EffectRenderer.Build(p.Bgra, w, h, x, y, kind, particleSeconds, vis, p.Player * 7919 + 31 + kind);
        if (fx != null)
            layers.Add(fx);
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

        FinishShowCycle();
    }

    /// <summary>Есть ли среди панелей текущей анимации эффект частиц (звёзды/искры/дым).</summary>
    private bool AnyParticles()
    {
        foreach (var p in CurrentAnimPanels())
        {
            var (animShow, animHide, _, _) = ItemAnim(p.Player);
            if (AnimKind.HasParticles(animShow) || AnimKind.HasParticles(animHide))
                return true;
            if (ItemExtras(p.Player, show: true).Any(e => AnimKind.HasParticles(e.Kind)))
                return true;
            if (ItemExtras(p.Player, show: false).Any(e => AnimKind.HasParticles(e.Kind)))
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

    private void ClearSnapshot(bool deleteFile = false)
    {
        lock (this)
        {
            _panels.Clear();
            _hasSnapshot = false;
        }
        if (deleteFile)
        {
            try
            {
                string path = SnapshotPath;
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception)
            {
                // Файл может быть занят редактором — очистку буфера оставляем как есть.
            }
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

    // ------------------------------------------------------------------
    // Главный экран программы: вся вёрстка бывших «Настроек» живёт в окне
    // (логотип, хоткеи, язык, поведение). Изменения применяются сразу.
    // ------------------------------------------------------------------
    private static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(7, 7, 10);
        public static readonly Color Card = Color.FromArgb(20, 20, 28);
        public static readonly Color Text = Color.FromArgb(243, 243, 247);
        public static readonly Color Dim = Color.FromArgb(140, 140, 156);
        public static readonly Color Accent = Color.FromArgb(226, 59, 59);
        public static readonly Color Accent2 = Color.FromArgb(255, 107, 107);
        public static readonly Color Ok = Color.FromArgb(87, 227, 155);
        public static readonly Color InputBg = Color.FromArgb(26, 26, 36);
        public static readonly Color Line = Color.FromArgb(38, 38, 51);
        public static readonly Font Font = new("Segoe UI", 9f);
        public static readonly Font Small = new("Segoe UI", 8.25f);
        public static readonly Font Brand = new("Segoe UI", 16.5f, FontStyle.Bold);
    }

    /// <summary>Тёмная отрисовка выпадающих списков (закрытое поле + пункты).</summary>
    private static void ApplyComboTheme(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is ComboBox cb)
            {
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = Theme.InputBg;
                cb.ForeColor = Theme.Text;
                cb.DrawMode = DrawMode.OwnerDrawFixed;
                cb.ItemHeight = 22;
                cb.DrawItem += (_, e) =>
                {
                    if (e.Index < 0) return;
                    bool sel = (e.State & DrawItemState.Selected) != 0;
                    using (var b = new SolidBrush(sel ? Theme.Accent : Theme.InputBg))
                        e.Graphics.FillRectangle(b, e.Bounds);
                    TextRenderer.DrawText(e.Graphics, cb.Items[e.Index]?.ToString() ?? "", cb.Font,
                        e.Bounds, sel ? Color.White : Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                };
            }
            ApplyComboTheme(c);
        }
    }
    private void BuildMainUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Theme.Bg,
            Padding = new Padding(20, 4, 20, 4),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // root ДОЛЖЕН быть docked-top, а скролл формы иначе. Чтобы контент не обрезался
        // при невысоком экране, форма использует AutoScroll, а root позиционируется сверху.
        // Docked-контролы не прокручиваются — поэтому root помещаем в обёртку с Anchoring.
        var scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Bg,
        };
        root.Location = new Point(0, 0);
        root.Margin = new Padding(0);
        root.Controls.Add(LogoAndIntro(), 0, 0);
        root.Controls.Add(BuildCaptureCard(), 0, 1);
        root.Controls.Add(BuildLanguageCard(), 0, 2);
        root.Controls.Add(BuildBehaviorCard(), 0, 3);
        root.Controls.Add(BuildFooter(), 0, 4);
        // Растворяющаяся надпись «Изменения сохранены» — последней внизу.
        root.RowCount = 6;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _savedFlash.Visible = false;
        root.Controls.Add(_savedFlash, 0, 5);
        scrollHost.Controls.Add(root);
        root.Location = new Point(0, 0);
        root.Width = scrollHost.ClientSize.Width;
        scrollHost.Resize += (_, _) =>
        {
            root.Width = scrollHost.ClientSize.Width;
            scrollHost.AutoScrollMinSize = new Size(0, root.Height);
        };
        root.SizeChanged += (_, _) => scrollHost.AutoScrollMinSize = new Size(0, root.Height);
        scrollHost.AutoScrollMinSize = new Size(0, root.Height);
        Controls.Add(scrollHost);
        _mainScrollHost = scrollHost;
        _mainRoot = root;
        ApplyComboTheme(this);
    }

    /// <summary>Контейнер главного окна и его внутренняя таблица (для авто-подгонки высоты).</summary>
    private Panel? _mainScrollHost;
    private TableLayoutPanel? _mainRoot;
    private Bitmap? _wideLogo;

    /// <summary>
    /// Подгоняет высоту окна под контент: если содержимое ниже текущего размера — окно сжимается,
    /// если выше — оставляем как есть (появится скролл). Убирает пустоту под кнопками.
    /// </summary>
    private void ResizeToContent()
    {
        try
        {
            if (_mainRoot == null)
                return;
            int content = _mainRoot.Height + 40; // паддинг окна + небольшой запас
            // Лимит — высота рабочей области экрана, чтобы окно влезало без скролла.
            int maxH = (Screen.PrimaryScreen?.WorkingArea.Height ?? 1080) - 48;
            if (int.TryParse(Environment.GetEnvironmentVariable("DBDVIBEHUD_MAXH"), out int forcedH) && forcedH > 0) maxH = forcedH;
            int target = Math.Clamp(content, 520, Math.Max(520, maxH));
            // FixedSingle: меняем размеры через ClientSize.
            if (Math.Abs(ClientSize.Height - target) > 4)
            {
                ClientSize = new Size(ClientSize.Width, target);
                PerformLayout();
            }
        }
        catch (Exception)
        {
            // не критично
        }
    }

    /// <summary>
    /// Растворяющаяся надпись «Изменения сохранены» внизу главного окна.
    /// Показывается при любом сохранении настроек и плавно исчезает (курсив).
    /// </summary>
    private void InitSavedFlash()
    {
        _savedFlash.Text = Loc.T("Изменения сохранены");
        _savedFlash.AutoSize = true;
        _savedFlash.Font = new Font("Segoe UI", 8.25f, FontStyle.Italic);
        _savedFlash.ForeColor = Theme.Ok;
        _savedFlash.BackColor = Color.Transparent;
        _savedFlash.Margin = new Padding(0, 6, 0, 0);
        _savedFlash.Visible = false;

        _savedFlashTimer.Interval = 25; // ~40 FPS растворения
        _savedFlashTimer.Tick += (_, _) =>
        {
            if (!_savedFlashVisible)
                return;
            _savedFlashFrames++;
            float t = _savedFlashFrames / 40f; // ~1 секунда
            if (t >= 1f)
            {
                _savedFlashVisible = false;
                _savedFlash.Visible = false;
                _savedFlashTimer.Stop();
                return;
            }
            int alpha = (int)(255 * (1f - t * t));
            _savedFlash.ForeColor = Color.FromArgb(alpha, Theme.Ok);
        };
    }

    /// <summary>Показывает растворяющуюся надпись «Изменения сохранены».</summary>
    private void ShowSavedFlash()
    {
        _savedFlash.Text = Loc.T("Изменения сохранены");
        _savedFlash.ForeColor = Theme.Ok;
        _savedFlash.Visible = true;
        _savedFlashFrames = 0;
        _savedFlashVisible = true;
        _savedFlashTimer.Stop();
        _savedFlashTimer.Start();
    }

    /// <summary>Логотип по центру и краткое описание программы (инжекты не используются).</summary>
    private Control LogoAndIntro()
    {
        // Каждый элемент — отдельная строка таблицы: подписи больше не лежат поверх
        // картинки и не срезают её низ, а высоты строк считаются по тексту (не режутся
        // при другом масштабе шрифта и не дают пустых полос).
        var box = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Theme.Bg,
            Margin = new Padding(0, 0, 0, 2),
        };
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        box.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (int i = 1; i < 5; i++)
            box.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Широкая шапка: логотип на всю ширину окна плюс красное свечение (drop-shadow из макета).
        _wideLogo ??= LoadWideLogo();
        var banner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 120,
            Margin = new Padding(0),
            BackColor = Theme.Bg,
        };
        bool fitBusy = false;
        void FitBanner()
        {
            if (fitBusy || _wideLogo == null || _wideLogo.Width <= 0 || banner.Width <= 0)
                return;
            fitBusy = true;
            try
            {
                int imgW = Math.Max(40, banner.Width - 20);
                int imgH = (int)Math.Round(imgW * (double)_wideLogo.Height / _wideLogo.Width);
                int h = imgH + 10; // небольшой отступ под логотипом
                h = Math.Max(80, Math.Min(380, h));
                if (banner.Height != h)
                {
                    banner.Height = h;
                    // Шапка меняет высоту после первичной вёрстки — подгоняем окно ещё раз.
                    if (IsHandleCreated)
                        BeginInvoke(new Action(ResizeToContent));
                }
            }
            finally
            {
                fitBusy = false;
            }
        }
        banner.SizeChanged += (_, _) => FitBanner();
        banner.Paint += (_, e) =>
        {
            if (_wideLogo == null || banner.Width <= 0 || banner.Height <= 0)
                return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;

            int imgW = Math.Max(40, banner.Width - 20);
            int imgH = Math.Min(banner.Height - 10, (int)Math.Round(imgW * (double)_wideLogo.Height / _wideLogo.Width));
            var dest = new RectangleF(10, 4, imgW, imgH);

            g.DrawImage(_wideLogo, dest);

            // Название поверх логотипа (как в макете).
            using (var font = new Font("Segoe UI", 15f, FontStyle.Bold))
            {
                const string name = "DBDVibe";
                var size = TextRenderer.MeasureText(g, name, font);
                int tx = (int)(dest.X + (dest.Width - size.Width) / 2);
                int ty = (int)(dest.Y + dest.Height - size.Height - 8);
                using var shadow = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
                g.DrawString(name, font, shadow, tx + 2, ty + 2);
                using var fg = new SolidBrush(Color.White);
                g.DrawString(name, font, fg, tx, ty);
            }
        };
        box.Controls.Add(banner, 0, 0);

        var slogan = new Label
        {
            Text = Loc.T("Твоя игра. Твой экран. Твой вайб."),
            AutoSize = true,
            Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Dim,
            Font = new Font(Theme.Small, FontStyle.Italic),
            BackColor = Theme.Bg,
            Margin = new Padding(0, 1, 0, 0),
        };
        box.Controls.Add(slogan, 0, 1);

        var site = new Label
        {
            Text = "dbdvibe.com",
            AutoSize = true,
            Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Accent,
            Font = Theme.Small,
            BackColor = Theme.Bg,
            Margin = new Padding(0, 1, 0, 0),
            Cursor = Cursors.Hand,
        };
        site.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://dbdvibe.com") { UseShellExecute = true }); }
            catch { }
        };
        box.Controls.Add(site, 0, 2);

        var intro = _introLabel;
        intro.AutoSize = true;
        intro.Dock = DockStyle.Top;
        intro.ForeColor = Theme.Dim;
        intro.Font = Theme.Small;
        intro.TextAlign = ContentAlignment.MiddleCenter;
        intro.Margin = new Padding(0, 6, 0, 0);
        intro.Padding = new Padding(8, 0, 8, 0);
        box.Controls.Add(intro, 0, 3);

        var hint = _hintLabel;
        hint.AutoSize = true;
        hint.Dock = DockStyle.Top;
        hint.ForeColor = Theme.Dim;
        hint.Font = Theme.Small;
        hint.TextAlign = ContentAlignment.MiddleCenter;
        hint.Margin = new Padding(0, 2, 0, 0);
        hint.Padding = new Padding(8, 0, 8, 0);


        UpdateIntroText(intro, hint);
        return box;
    }

    /// <summary>Читаемый текст хоткея («F4», «Ctrl + Shift + F2») для инструкции.</summary>
    private static string KeyText(string combo) =>
        string.IsNullOrWhiteSpace(combo) ? "" : " " + combo.Trim().ToUpperInvariant();

    /// <summary>Обновляет текст инструкции под логотипом по текущим биндам.</summary>
    private void UpdateIntroText(Label intro, Label hint)
    {
        string showKey = KeyText(_settings.HotkeyShow);
        if (IsAutoCapture)
        {
            string menuKey = " (" + (string.IsNullOrWhiteSpace(_settings.MenuKey)
                ? "Tab"
                : _settings.MenuKey.ToUpperInvariant()) + ")";
            intro.Text = Loc.F(
                "Без инжектов. Работает так: в редакторе «Координатор» задайте область строк и предметов,\n" +
                "в игре нажмите и удерживайте{0} — снимок снимется сам, пока открыта таблица счёта.\n" +
                "{1} покажет перки, предметы, подношения, ники и имена сверху экрана.",
                menuKey, showKey);
            hint.Text = Loc.F("В игре: зажмите{0} при открытии меню — снимок.{1} Воспроизвести.",
                menuKey, showKey);
        }
        else
        {
            string capKey = KeyText(_settings.HotkeyCapture);
            intro.Text = Loc.F(
                "Без инжектов. Работает так: в редакторе «Координатор» задайте область строк и предметов,\n" +
                "в игре откройте таблицу счёта (Tab) и нажмите{0} — программа вырежет перки, предметы,\n" +
                "подношения, ники и имена.{1} покажет их сверху экрана на заданное время.",
                capKey, showKey);
            hint.Text = Loc.F("В игре: откройте счёт (Tab), нажмите{0} — распознавание.{1} Воспроизвести.",
                capKey, showKey);
        }
        hint.ForeColor = Theme.Dim;
    }

    private static Bitmap LoadLogo()
    {
        try
        {
            using var s = typeof(MainForm).Assembly
                .GetManifestResourceStream("DBDVibeHud.App.Resources.logo.png");
            if (s != null)
                return new Bitmap(s);
        }
        catch (Exception)
        {
            // пустой логотип
        }
        return new Bitmap(1, 1);
    }

    /// <summary>Широкая шапка (логотип на всю ширину); при отсутствии — обычный квадратный.</summary>
    private static Bitmap LoadWideLogo()
    {
        try
        {
            using var s = typeof(MainForm).Assembly
                .GetManifestResourceStream("DBDVibeHud.App.Resources.logo_wide.png");
            if (s != null)
                return new Bitmap(s);
        }
        catch (Exception)
        {
            // остаётся квадратный логотип
        }
        return LoadLogo();
    }

    /// <summary>Иконка трея и окна — встроенный app.ico (многоразмерный, чёткий в панели задач).</summary>
    private static Icon LoadIconFromLogo()
    {
        try
        {
            using var s = typeof(MainForm).Assembly
                .GetManifestResourceStream("DBDVibeHud.App.Resources.app.ico");
            if (s != null)
                return new Icon(s);
        }
        catch (Exception)
        {
            // fallback ниже
        }
        using var bmp = new Bitmap(LoadLogo(), 16, 16);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var ico = Icon.FromHandle(hIcon);
            return (Icon)ico.Clone();
        }
        finally
        {
            if (hIcon != IntPtr.Zero)
                DestroyIcon(hIcon);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private const int WM_SETICON = 0x0080;
    private const int GCLP_HICONSM = -34;
    private const int GCLP_HICON = -14;

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetClassLongPtr", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern IntPtr GetClassLongPtr(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetClassLongPtr", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private Control BuildCaptureCard()
    {
        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);
        _hotkeyMenu.SetCombo(_settings.MenuKey);
        // Отписываемся перед подпиской: BuildCaptureCard вызывается повторно (язык/пересборка),
        // иначе обработчики копятся и одно изменение срабатывает несколько раз.
        _hotkeyCapture.OnComboChanged -= OnCaptureComboChanged;
        _hotkeyShow.OnComboChanged -= OnShowComboChanged;
        _hotkeyMenu.OnComboChanged -= OnMenuComboChanged;
        _hotkeyCapture.OnComboChanged += OnCaptureComboChanged;
        _hotkeyShow.OnComboChanged += OnShowComboChanged;
        _hotkeyMenu.OnComboChanged += OnMenuComboChanged;
        _tt.SetToolTip(_hotkeyCapture, Loc.T("Хоткей захвата: откройте Tab в игре и нажмите эту клавишу (снимок и вырезка)."));
        _tt.SetToolTip(_hotkeyShow, Loc.T("Хоткей показа: показать запомненный снимок сверху экрана на заданное время."));
        _tt.SetToolTip(_hotkeyMenu, Loc.T("Клавиша меню в игре: при её нажатии снимок снимается сам (по умолчанию Tab)."));

        var card = Card(5, 34, 92, 34, 40, 42);

        card.Controls.Add(LabelCell(Loc.T("Режим:")), 0, 0);
        card.Controls.Add(BuildCaptureModeRow(), 1, 0);

        // Регистрация клавиш — той же строкой, что и «Режим:» (подпись слева, выбор справа).
        var keyReg = BuildKeyRegistrationBlock();
        card.Controls.Add(keyReg, 0, 1);
        card.SetColumnSpan(keyReg, 2);

        // Одна строка: ручной хоткей захвата либо клавиша меню + задержка (в одну линию).
        _captureLabel = LabelCell(Loc.T("Захват:"));
        var captureRows = new TableLayoutPanel
        {
            AutoSize = false,
            Width = 300,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
        };
        captureRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        captureRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 178));
        captureRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _captureManualRow = HotkeyRow(_hotkeyCapture);
        _captureMenuRow = HotkeyRow(_hotkeyMenu);
        captureRows.Controls.Add(_captureManualRow, 0, 0);
        captureRows.Controls.Add(_captureMenuRow, 0, 0);

        // Задержка автозахвата (только в режиме «По Tab»).
        _autoDelay.Minimum = 150;
        _autoDelay.Maximum = 1500;
        _autoDelay.Increment = 50;
        _autoDelay.Value = Math.Clamp(_settings.AutoCaptureDelayMs, 150, 1500);
        _autoDelay.Width = 62;
        _autoDelay.BackColor = Theme.InputBg;
        _autoDelay.ForeColor = Theme.Text;
        _autoDelay.BorderStyle = BorderStyle.None;
        _autoDelay.ValueChanged += (_, _) =>
        {
            _settings.AutoCaptureDelayMs = (int)_autoDelay.Value;
            _autoCaptureTimer.Interval = Math.Clamp((int)_autoDelay.Value, 150, 1500);
            SaveAndApply();
        };
        _tt.SetToolTip(_autoDelay, Loc.T("Сколько держать клавишу меню, чтобы снимок снялся (150–1500 мс)."));

        var delayRow = new TableLayoutPanel
        {
            AutoSize = false,
            Width = 178,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(6, 0, 0, 0),
        };
        delayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
        delayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        delayRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        delayRow.Controls.Add(WrapField(_autoDelay), 0, 0);
        delayRow.Controls.Add(new Label
        {
            Text = Loc.T("мс задержка"),
            Dock = DockStyle.Fill,
            ForeColor = Theme.Dim,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(6, 0, 0, 0),
            AutoSize = false,
        }, 1, 0);
        _delayRow = delayRow;
        captureRows.Controls.Add(delayRow, 1, 0);

        card.Controls.Add(_captureLabel, 0, 2);
        card.Controls.Add(HotkeyCell(captureRows), 1, 2);
        card.Controls.Add(LabelCell(Loc.T("Показ:")), 0, 3);
        card.Controls.Add(HotkeyCell(HotkeyRow(_hotkeyShow)), 1, 3);
        UpdateCaptureModeUi();

        var rowCoord = new TableLayoutPanel
        {
            AutoSize = false,
            Dock = DockStyle.Top,
            Width = 320,
            Height = 38,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 4, 0, 0),
        };
        rowCoord.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rowCoord.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        rowCoord.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var btn = new NeonButton
        {
            Text = Loc.T("Координатор"),
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 0, 0),
            Margin = new Padding(0),
        };
        btn.Click += (_, _) => OpenLayoutEditor();
        _tt.SetToolTip(btn, Loc.T("Открыть редактор раскладки: области вырезки, перки, подношения, анимации."));

        var help = new NeonButton
        {
            Text = "?",
            Dock = DockStyle.Fill,
            Margin = new Padding(4, 0, 0, 0),
            Padding = new Padding(0),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            BackColor = Theme.InputBg,
            ForeColor = Theme.Accent,
            Cursor = Cursors.Help,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        var tip = new ToolTip { ShowAlways = true, InitialDelay = 150, AutoPopDelay = 20000, ReshowDelay = 100 };
        tip.SetToolTip(help,
            Loc.T("Координатор — редактор раскладки захвата: положение и размер областей вырезки\n" +
                  "(строки игроков, подношения), анимация показа/скрытия, скорость и длительность."));

        rowCoord.Controls.Add(btn, 0, 0);
        rowCoord.Controls.Add(help, 1, 0);

        card.Controls.Add(rowCoord, 0, 4);
        card.SetColumnSpan(rowCoord, 2);

        return card;
    }

    /// <summary>Переключатель «Авто / Ручной» для способа захвата.</summary>
    private Control BuildCaptureModeRow()
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Width = 230,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Anchor = AnchorStyles.Left,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _autoModeBtn = ModeButton(Loc.T("Зажатие"));
        _manualModeBtn = ModeButton(Loc.T("Ручной"));
        _autoModeBtn.Margin = new Padding(0, 0, 3, 0);
        _manualModeBtn.Margin = new Padding(3, 0, 0, 0);
        _autoModeBtn.Click += (_, _) => SetCaptureMode("auto");
        _manualModeBtn.Click += (_, _) => SetCaptureMode("manual");
        _tt.SetToolTip(_autoModeBtn, Loc.T("Нажмите и удерживайте клавишу меню в игре — снимок снимет себя сам; отпустили раньше — отмена."));
        _tt.SetToolTip(_manualModeBtn, Loc.T("Снимок снимается только по вашей клавише захвата."));

        row.Controls.Add(_autoModeBtn, 0, 0);
        row.Controls.Add(_manualModeBtn, 1, 0);
        return row;
    }

    private static Button ModeButton(string text)
    {
        var b = new NeonButton
        {
            Text = text,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0),
        };
        return b;
    }

    private void SetCaptureMode(string mode)
    {
        if (string.Equals(_settings.CaptureMode, mode, StringComparison.OrdinalIgnoreCase))
            return;
        _settings.CaptureMode = mode;
        SaveAndApply();
        UpdateCaptureModeUi();
        UpdateIntroText(_introLabel, _hintLabel);
    }

    /// <summary>Подсвечивает выбранный режим и показывает нужное поле вместо второго.</summary>
    private void UpdateCaptureModeUi()
    {
        bool auto = IsAutoCapture;
        if (_autoModeBtn != null)
        {
            _autoModeBtn.BackColor = auto ? Theme.Accent : Theme.InputBg;
            _autoModeBtn.ForeColor = auto ? Color.White : Theme.Dim;
        }
        if (_manualModeBtn != null)
        {
            _manualModeBtn.BackColor = auto ? Theme.InputBg : Theme.Accent;
            _manualModeBtn.ForeColor = auto ? Theme.Dim : Color.White;
        }
        if (_captureLabel is Label lbl)
            lbl.Text = auto ? Loc.F("Клавиша меню {0}", MenuKeyText()) : Loc.T("Захват:");
        if (_captureManualRow != null)
            _captureManualRow.Visible = !auto;
        if (_captureMenuRow != null)
            _captureMenuRow.Visible = auto;
        if (_delayRow != null)
            _delayRow.Visible = auto;
    }

    private static TableLayoutPanel HotkeyRow(HotkeyBox box)
    {
        box.Dock = DockStyle.Fill;
        var clear = new NeonButton
        {
            Width = 30,
            Height = 30,
            Margin = new Padding(2, 0, 0, 0),
            Padding = new Padding(0),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            BackColor = Theme.InputBg,
            ForeColor = Color.FromArgb(214, 96, 96),
            Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        // Иконка удаления — эмодзи-крестик из Resources/Emoji, а не текстовый глиф.
        Emoji.Apply(clear, "cross", 14);
        var tooltip = new ToolTip { ShowAlways = true };
        tooltip.SetToolTip(clear, Loc.T("Очистить хоткей (Delete)"));
        clear.Click += (_, _) => box.Clear();

        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Width = 230,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(WrapField(box), 0, 0);
        row.Controls.Add(clear, 1, 0);
        return row;
    }

    private static Control HotkeyCell(TableLayoutPanel row)
    {
        row.Anchor = AnchorStyles.Left;
        return row;
    }

    private Control BuildLanguageCard()
    {
        StyleLangButton(_btnRu, "Ru", active: !Loc.IsEn);
        _btnRu.Click += (_, _) => OnLanguageSelected("ru");
        StyleLangButton(_btnEn, "Eng", active: Loc.IsEn);
        _btnEn.Click += (_, _) => OnLanguageSelected("en");
        _tt.SetToolTip(_btnRu, Loc.T("Переключить интерфейс на русский"));
        _tt.SetToolTip(_btnEn, Loc.T("Switch UI to English"));

        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        row.Controls.Add(_btnRu);
        row.Controls.Add(_btnEn);

        var card = Card(1, 44);
        card.Controls.Add(LabelCell(Loc.T("Интерфейс:")), 0, 0);
        card.Controls.Add(InputCell(row), 1, 0);
        return card;
    }

    private static void StyleLangButton(Button b, string text, bool active)
    {
        b.Text = text;
        b.Width = 70;
        b.Height = 34;
        b.FlatStyle = FlatStyle.Flat;
        b.Cursor = Cursors.Hand;
        b.Margin = new Padding(0, 0, 8, 0);
        if (active)
        {
            b.BackColor = Theme.Accent;
            b.ForeColor = Color.White;
        }
        else
        {
            b.BackColor = Theme.InputBg;
            b.ForeColor = Theme.Text;
        }
    }

    private void OnLanguageSelected(string lang)
    {
        if (string.Equals(lang, _settings.Language, StringComparison.OrdinalIgnoreCase))
            return;
        _settings.Language = lang;
        Loc.Lang = lang;
        _settings.Save();
        ApplySettings();
        ShowSavedFlash();
        // Пересборка окна под новый язык.
        RebuildMainUi();
    }

    private Control BuildBehaviorCard()
    {
        string captureKeyText = string.IsNullOrWhiteSpace(_settings.HotkeyCapture) ? "" : _settings.HotkeyCapture.ToUpperInvariant();
        string showKeyText = string.IsNullOrWhiteSpace(_settings.HotkeyShow) ? "" : _settings.HotkeyShow.ToUpperInvariant();
        StyleCheck(_startMinimized, Loc.T("Запускать свёрнутым в трей"), _settings.StartMinimized);
        StyleCheck(_hideFromCapture, Loc.T("Скрывать панель от записи (OBS, стрим)"), _settings.HideFromCapture);
        StyleCheck(_chkShowLogo, Loc.T("Показывать логотип при запуске"), _settings.ShowStartupLogo);
        StyleCheck(_chkStartupSound, Loc.T("Звук при запуске"), _settings.StartupSound);
        StyleCheck(_chkNotifications, Loc.T("Уведомления Windows (всплывающие)"), _settings.ShowNotifications);

        // «Очищать снимок после показов» + компактное поле — одной строкой, выровнено по центру.
        StyleCheck(_autoClearBuffer, Loc.T("Очищать снимок после показа (и через 20 мин):"), _settings.AutoClearBuffer);
        _autoClearBuffer.Anchor = AnchorStyles.Left;
        _autoClearBuffer.Margin = new Padding(4, 0, 10, 0);
        _showLimit.Minimum = 0;
        _showLimit.Maximum = 50;
        _showLimit.Value = Math.Clamp(_settings.ShowLimit, 0, 50);
        _showLimit.Width = 64;
        _showLimit.BackColor = Theme.InputBg;
        _showLimit.ForeColor = Theme.Text;
        _showLimit.BorderStyle = BorderStyle.None;

        var limitHost = WrapField(_showLimit);
        limitHost.Dock = DockStyle.None;
        limitHost.Width = 76;
        limitHost.Height = 24;
        limitHost.Margin = new Padding(0);

        // Ручная раскладка без вложенной таблицы: чекбокс начинается ровно там же, где
        // в остальных строках карточки (вложенный TableLayoutPanel давал лишний отступ).
        var clearRow = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            BackColor = Theme.Card,
            Height = 26,
        };
        clearRow.Controls.Add(_autoClearBuffer);
        clearRow.Controls.Add(limitHost);
        var zeroHint = new Label
        {
            Text = Loc.T("0 — выкл"),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            BackColor = Theme.Card,
        };
        clearRow.Controls.Add(zeroHint);
        void LayoutClearRow()
        {
            // Ровно как в остальных строках: чекбокс прижат к верху строки, без центрирования.
            _autoClearBuffer.Location = new Point(4, 0);
            // Поле и подпись — на той же линии, что и текст чекбокса (верх строки).
            limitHost.Location = new Point(_autoClearBuffer.Width + 14, 0);
            zeroHint.Location = new Point(
                limitHost.Right + 8,
                Math.Max(0, (limitHost.Height - zeroHint.Height) / 2));
        }
        clearRow.Resize += (_, _) => LayoutClearRow();
        clearRow.Layout += (_, _) => LayoutClearRow();
        LayoutClearRow();

        _tt.SetToolTip(_startMinimized, Loc.T("При запуске не показывать окно — программа живёт в трее."));
        _tt.SetToolTip(_hideFromCapture, Loc.T("Не показывать в записи OBS/стрима (Windows Display Affinity)."));
        _tt.SetToolTip(_autoClearBuffer, Loc.F("Если включено: снимок удаляется после автоскрытия панели и автоматически через 20 минут после захвата. Повторный {0} ничего не покажет, пока снова не нажать {1}.", showKeyText, captureKeyText));
        _tt.SetToolTip(_chkShowLogo, Loc.T("Показывать логотип при запуске (короткая вспышка по центру)."));
        _tt.SetToolTip(_chkStartupSound, Loc.T("Проигрывать короткий звук при запуске программы."));
        _tt.SetToolTip(_chkNotifications,
            Loc.T("Показывать всплывающие уведомления Windows о захвате и ошибках. Снимите галочку, чтобы отключить их полностью."));

        _startMinimized.CheckedChanged += (_, _) => { _settings.StartMinimized = _startMinimized.Checked; _settings.Save(); ShowSavedFlash(); };
        _hideFromCapture.CheckedChanged += (_, _) => { _settings.HideFromCapture = _hideFromCapture.Checked; _settings.Save(); ApplySettings(); ShowSavedFlash(); };
        _autoClearBuffer.CheckedChanged += (_, _) => { _settings.AutoClearBuffer = _autoClearBuffer.Checked; _settings.Save(); ShowSavedFlash(); };
        _chkShowLogo.CheckedChanged += (_, _) => { _settings.ShowStartupLogo = _chkShowLogo.Checked; _settings.Save(); ShowSavedFlash(); };
        _chkStartupSound.CheckedChanged += (_, _) =>
        {
            bool was = _settings.StartupSound;
            _settings.StartupSound = _chkStartupSound.Checked;
            _settings.Save();
            ShowSavedFlash();
            // При установке галочки (была снята) сразу проигрываем звук — проверка/справка.
            if (!was && _chkStartupSound.Checked)
                PlayStartupSound();
        };
        _chkNotifications.CheckedChanged += (_, _) =>
        {
            _settings.ShowNotifications = _chkNotifications.Checked;
            _settings.Save();
            ShowSavedFlash();
        };
        _showLimit.ValueChanged += (_, _) =>
        {
            _settings.ShowLimit = (int)_showLimit.Value;
            _settings.Save();
            ShowSavedFlash();
        };

        var card = Card(6, 26, 26, 26, 26, 26, 26);
        card.Controls.Add(_startMinimized, 0, 0);
        card.SetColumnSpan(_startMinimized, 2);
        card.Controls.Add(_hideFromCapture, 0, 1);
        card.SetColumnSpan(_hideFromCapture, 2);
        card.Controls.Add(clearRow, 0, 2);
        card.SetColumnSpan(clearRow, 2);
        card.Controls.Add(_chkNotifications, 0, 3);
        card.SetColumnSpan(_chkNotifications, 2);
        card.Controls.Add(_chkShowLogo, 0, 4);
        card.SetColumnSpan(_chkShowLogo, 2);
        card.Controls.Add(_chkStartupSound, 0, 5);
        card.SetColumnSpan(_chkStartupSound, 2);
        return card;
    }

    /// <summary>Блок «Регистрация клавиш»: две кнопки, как «Зажатие/Ручной», и пояснение.</summary>
    private Control BuildKeyRegistrationBlock()
    {
        var modeLabel = LabelCell(Loc.T("Регистрация клавиш:"));

        _keyGlobalBtn = ModeButton(Loc.T("Глобальная"));
        _keyGameBtn = ModeButton(Loc.T("Только в игре"));
        _keyGlobalBtn.Margin = new Padding(0, 0, 3, 0);
        _keyGameBtn.Margin = new Padding(3, 0, 0, 0);
        _keyGlobalBtn.Click += (_, _) => SetHotkeyMode("global");
        _keyGameBtn.Click += (_, _) => SetHotkeyMode("game");
        _tt.SetToolTip(_keyGlobalBtn,
            Loc.T("Клавиши срабатывают в любой программе (системный RegisterHotKey)."));
        _tt.SetToolTip(_keyGameBtn,
            Loc.T("Клавиши срабатывают только в игре (крючок Windows); в других программах остаются свободными."));

        var buttons = new TableLayoutPanel
        {
            AutoSize = false,
            Width = 230,
            Height = 32,
            Anchor = AnchorStyles.Left,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        buttons.Controls.Add(_keyGlobalBtn, 0, 0);
        buttons.Controls.Add(_keyGameBtn, 1, 0);

        _keyModeHint = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            TextAlign = ContentAlignment.TopLeft,
            Margin = new Padding(0, 4, 0, 0),
        };

        UpdateKeyModeUi();
        UpdateKeyModeHint(IsGameMode ? 0 : 1);

        var block = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(0),
            BackColor = Theme.Card,
        };
        block.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        block.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        block.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        block.Controls.Add(modeLabel, 0, 0);
        block.Controls.Add(buttons, 1, 0);
        block.Controls.Add(_keyModeHint, 0, 1);
        block.SetColumnSpan(_keyModeHint, 2);
        return block;
    }

    /// <summary>Переключает способ регистрации хоткеев по нажатию кнопки.</summary>
    private void SetHotkeyMode(string mode)
    {
        if (string.Equals(_settings.HotkeyMode, mode, StringComparison.OrdinalIgnoreCase))
            return;
        _settings.HotkeyMode = mode;
        _settings.Save();
        ApplyHotkeyMode();
        UpdateKeyModeUi();
        UpdateKeyModeHint(IsGameMode ? 0 : 1);
        ShowSavedFlash();
    }

    /// <summary>Подсвечивает выбранный способ регистрации клавиш.</summary>
    private void UpdateKeyModeUi()
    {
        bool game = IsGameMode;
        if (_keyGlobalBtn != null)
        {
            _keyGlobalBtn.BackColor = game ? Theme.InputBg : Theme.Accent;
            _keyGlobalBtn.ForeColor = game ? Theme.Dim : Color.White;
        }
        if (_keyGameBtn != null)
        {
            _keyGameBtn.BackColor = game ? Theme.Accent : Theme.InputBg;
            _keyGameBtn.ForeColor = game ? Color.White : Theme.Dim;
        }
    }

    private bool IsGameMode =>
        !string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);

    /// <summary>Подсказка под кнопками — с текущими биндами.</summary>
    private void UpdateKeyModeHint(int index)
    {
        if (_keyModeHint == null)
            return;
        string show = ShowKeyText();
        string cap = CaptureKeyText();
        _keyModeHint.Text = index == 0
            ? Loc.F(
                "Клавиши регистрируются через низкоуровневый крючок Windows (WH_KEYBOARD_LL) — " +
                "это функция системы, а не перехват. Срабатывание происходит, только когда активно " +
                "окно Dead by Daylight; в других программах {0} и {1} остаются доступными.",
                show, cap)
            : Loc.F(
                "Клавиши регистрируются через системный механизм RegisterHotKey — это функция Windows. " +
                "{0} и {1} срабатывают в любой активной программе, поэтому могут конфликтовать " +
                "с другими приложениями.",
                show, cap);
        if (_keyGlobalBtn != null)
            _tt.SetToolTip(_keyGlobalBtn,
                Loc.F("Срабатывают в любой программе. Сейчас: захват {0}, показ {1}.", cap, show));
        if (_keyGameBtn != null)
            _tt.SetToolTip(_keyGameBtn,
                Loc.F("Срабатывают только в игре. Сейчас: захват {0}, показ {1}.", cap, show));
    }

    /// <summary>Обновляет подсказку и подсветку блока регистрации после смены биндов.</summary>
    private void RefreshKeyRegistrationTexts()
    {
        UpdateKeyModeHint(IsGameMode ? 0 : 1);
        UpdateKeyModeUi();
    }

    private void OnCaptureComboChanged(string combo)
    {
        _settings.HotkeyCapture = combo;
        SaveAndApply();
        UpdateIntroText(_introLabel, _hintLabel);
        RefreshKeyRegistrationTexts();
    }

    private void OnShowComboChanged(string combo)
    {
        _settings.HotkeyShow = combo;
        SaveAndApply();
        UpdateIntroText(_introLabel, _hintLabel);
        RefreshKeyRegistrationTexts();
    }

    private void OnMenuComboChanged(string combo)
    {
        _settings.MenuKey = combo;
        SaveAndApply();
        UpdateIntroText(_introLabel, _hintLabel);
        UpdateCaptureModeUi();
    }

    private static void StyleCheck(CheckBox check, string text, bool checkedValue)
    {
        check.Text = text;
        check.Checked = checkedValue;
        check.ForeColor = Theme.Text;
        check.BackColor = Theme.Card;
        check.AutoSize = true;
        check.FlatStyle = FlatStyle.Flat;
        // Выравниваем квадратик по той же левой линии, что текст в других блоках:
        // контрол начинается на 4 px правее внутреннего отступа карточки (боковой пробел глифов).
        check.Margin = new Padding(4, 0, 0, 0);
        check.Padding = new Padding(0);
    }

    private Control BuildFooter()
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Width = 610,
            Margin = new Padding(0, 12, 0, 0),
            BackColor = Theme.Bg,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var reset = new NeonButton
        {
            Text = Loc.T("Сбросить настройки"),
            Width = 200,
            Height = 36,
            Anchor = AnchorStyles.Left,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.InputBg,
            ForeColor = Color.FromArgb(235, 120, 120),
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 9f),
        };
        reset.Click += (_, _) => ResetSettings();
        _tt.SetToolTip(reset, Loc.T("Вернуть все настройки и раскладку к значениям по умолчанию."));

        var close = new NeonButton
        {
            Text = Loc.T("Свернуть в трей"),
            Width = 180,
            Height = 36,
            Anchor = AnchorStyles.Right,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 10f),
        };
        close.Click += (_, _) => { Hide(); };
        _tt.SetToolTip(close, Loc.T("Свернуть окно в трей (программа продолжит работать)."));

        row.Controls.Add(reset, 0, 0);
        row.Controls.Add(close, 1, 0);
        return row;
    }

    /// <summary>
    /// Сбрасывает настройки и раскладку: возвращает хоткеи F4/F2, язык ru, снимает флажки,
    /// восстанавливает базовый профиль (эталон) и пересобирает окно.
    /// </summary>
    private void ResetSettings()
    {
        if (MessageBox.Show(this,
                Loc.F("Сбросить все настройки и раскладку к значениям по умолчанию? Профиль «{0}» будет восстановлен.",
                    LayoutProfiles.BaseName),
                Loc.T("Сбросить настройки"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        _settings.Language = "ru";
        Loc.Lang = "ru";
        _settings.HotkeyCapture = "f4";
        _settings.HotkeyShow = "f2";
        _settings.HotkeyMode = "game";
        _settings.CaptureMode = "auto";
        _settings.MenuKey = "tab";
        _settings.AutoCaptureDelayMs = 300;
        _settings.StartMinimized = false;
        _settings.HideFromCapture = false;
        _settings.AutoClearBuffer = false;
        _settings.ShowStartupLogo = true;
        _settings.StartupSound = true;
        _settings.ShowNotifications = true;
        _settings.Opacity = 1f;
        _settings.Scale = 1f;
        _settings.ShowDurationMs = 5000;
        _settings.ActiveLayout = LayoutProfiles.BaseName;

        // «Базовый» восстанавливаем встроенным эталоном (если есть), иначе чистый дефолт.
        var baseLayout = LayoutProfiles.Load(LayoutProfiles.BaseName);
        if (baseLayout != null)
        {
            _settings.Layout = baseLayout;
        }
        else
        {
            _settings.Layout = new LayoutSettings();
            _settings.Layout.Normalize();
        }

        // Непрозрачность и время показа — часть профиля: у режимов Авто/Ручное свои значения.
        _settings.Opacity = _settings.Layout.EffectiveOpacity;
        _settings.ShowDurationMs = _settings.Layout.EffectiveShowDurationMs;

        // Задержка автозахвата: таймер перечитает значение при следующем захвате.
        _autoCaptureTimer.Interval = Math.Clamp(_settings.AutoCaptureDelayMs, 150, 1500);

        _settings.Save();
        ApplySettings();
        RebuildMainUi();
    }

    /// <summary>Скруглённая рамка вокруг поля (без изменения самого контрола).</summary>
    private static Control WrapField(Control input)
    {
        if (input is NumericUpDown nud) FieldSkin.ApplyNumeric(nud);
        bool numeric = input is NeonNumberBox;
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.InputBg,
            Padding = numeric ? new Padding(8, 2, 4, 2) : new Padding(8, 2, 4, 2),
            Margin = new Padding(0),
        };

        if (input is NeonNumberBox nb)
        {
            // Внутренний контейнер со скруглённой областью: дети не должны залезать
            // на рамку поля, иначе низ/правый край выглядят обрезанными.
            var inner = new Panel
            {
                BackColor = Theme.InputBg,
                Dock = DockStyle.None,
            };

            var spin = new NeonStepSpinner { Width = 16 };
            spin.Up += (_, _) => nb.Value = Math.Min(nb.Maximum, nb.Value + Math.Max(1, nb.Increment));
            spin.Down += (_, _) => nb.Value = Math.Max(nb.Minimum, nb.Value - Math.Max(1, nb.Increment));
            inner.Controls.Add(spin);

            nb.BorderStyle = BorderStyle.None;
            nb.Dock = DockStyle.None;
            nb.BackColor = Theme.InputBg;
            nb.ForeColor = Theme.Text;
            inner.Controls.Add(nb);

            void Center()
            {
                int w = Math.Max(1, host.ClientSize.Width - 2);
                int h = Math.Max(1, host.ClientSize.Height - 2);
                inner.SetBounds(1, 1, w, h);
                inner.Region?.Dispose();
                inner.Region = NeonButton.RoundRegion(w, h, 5);
                int right = inner.ClientSize.Width - 5;
                spin.SetBounds(right - spin.Width, 2, spin.Width, Math.Max(14, inner.ClientSize.Height - 4));
                int tw = Math.Max(20, right - spin.Width - 4 - 8);
                nb.SetBounds(8, Math.Max(0, (inner.ClientSize.Height - nb.Height) / 2), tw, nb.Height);
            }

            host.Controls.Add(inner);
            host.Resize += (_, _) => Center();
            host.Layout += (_, _) => Center();
            Center();
        }
        else
        {
            FieldSkin.Host(input, host);
        }

        host.Paint += (_, e) =>
        {
            if (host.Width <= 0 || host.Height <= 0) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var back = new SolidBrush(host.Parent?.BackColor ?? Theme.Card))
                g.FillRectangle(back, host.ClientRectangle);
            using var path = NeonButton.RoundPath(host.Width, host.Height, 6);
            using var ring = NeonButton.RingPath(host.Width, host.Height, 6);
            using (var fill = new SolidBrush(Theme.InputBg))
                g.FillPath(fill, path);
            using var bp = new SolidBrush(Color.FromArgb(58, 58, 74));
            g.FillPath(bp, ring);
        };
        return host;
    }

    private static Label LabelCell(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Theme.Text,
        AutoSize = false,
        Margin = new Padding(0, 0, 8, 0),
    };

    private static Control InputCell(Control input)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Margin = new Padding(0) };
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        host.Controls.Add(input);
        host.Layout += (_, _) =>
        {
            input.Width = Math.Max(120, host.ClientSize.Width - 8);
            input.Left = 0;
            input.Top = Math.Max(0, (host.ClientSize.Height - input.Height) / 2);
        };
        return host;
    }

    private static Label Header(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        Height = 34,
        Font = new Font("Segoe UI Semibold", 11f),
        ForeColor = Theme.Accent,
        TextAlign = ContentAlignment.BottomLeft,
        Margin = new Padding(0, 10, 0, 6),
        AutoSize = false,
    };

    private TableLayoutPanel Card(int rows, params int[] heights)
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = rows,
            BackColor = Theme.Card,
            Padding = new Padding(14, 12, 14, 12),
            Margin = new Padding(0, 0, 0, 4),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows; i++)
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, i < heights.Length ? heights[i] : 44));
        void RoundCard()
        {
            if (t.Width <= 0 || t.Height <= 0) return;
            var old = t.Region;
            t.Region = NeonButton.RoundRegion(t.Width, t.Height, 10);
            old?.Dispose();
        }
        t.Resize += (_, _) => RoundCard();
        t.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = NeonButton.RoundPath(t.Width, t.Height, 10);
            using var ring = NeonButton.RingPath(t.Width, t.Height, 10);
            using var pen = new Pen(Theme.Line);
            using (var bp = new SolidBrush(pen.Color)) e.Graphics.FillPath(bp, ring);
        };
        RoundCard();
        return t;
    }

    /// <summary>Сохраняет настройки и применяет их (перечитывание хоткеев/трея).</summary>
    private void SaveAndApply()
    {
        _settings.Save();
        ApplySettings();
        ShowSavedFlash();
    }

    private void RebuildMainUi()
    {
        Controls.Clear();
        BuildMainUi();
        ResizeToContent();
    }

    private void OpenLayoutEditor()
    {
        // Модальное окно само блокирует повторное открытие; guard не нужен — иначе
        // кнопка «Открыть редактор…» из настроек (где _dialogOpen уже true) не сработает.
        ShowFromTray();
        _hotKeys.UnregisterAll();
        try
        {
            using var form = new LayoutEditorForm(_settings, ApplySettings, PlayPreview);
            form.ShowDialog(this);
        }
        finally
        {
            ApplyHotkeyMode();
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

        // Перерегистрация хоткеев по текущему режиму (global/game).
        ApplyHotkeyMode();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _llHook?.Dispose();
            _llHook = null;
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
