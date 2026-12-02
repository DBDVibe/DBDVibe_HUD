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
    private readonly AppSettings _settings = AppSettings.Load();

    private byte[]? _snapshotBgra;
    private int _snapshotW, _snapshotH;
    private bool _hasSnapshot;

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

        // Автоскрытие панели после показа (F2) через заданную паузу.
        _showTimeout.Interval = _settings.ShowDurationMs > 0 ? _settings.ShowDurationMs : 5000;
        _showTimeout.Tick += (_, _) => { _showTimeout.Stop(); _overlay.SetVisible(false); };

        var about = new Label
        {
            Text = "DBD Perk HUD\nОверлей строки scoreboard для Dead by Daylight.\n"
                 + "F4 — открыть Tab и зафиксировать (запомнить).\n"
                 + "F2 — показать запомненное сверху на 5 секунд.\n"
                 + "Не инжектится, не читает память, не трогает файлы игры.\n"
                 + "Использование — на ваш риск; не affiliated with Behaviour Interactive.",
            AutoSize = true,
            Padding = new Padding(12),
            Font = new Font("Segoe UI", 9),
        };
        Controls.Add(about);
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
        _trayMenu.Items.Add("Показать", null, (_, _) => { Show(); Activate(); });
        _trayMenu.Items.Add("Зафиксировать Tab (F4)", null, (_, _) => CaptureSnapshot());
        _trayMenu.Items.Add("Показать панель (F2)", null, (_, _) => ShowSnapshot());
        _trayMenu.Items.Add("Скрыть панель", null, (_, _) => _overlay.SetVisible(false));
        _trayMenu.Items.Add("Настройки", null, (_, _) => OpenSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Выход", null, (_, _) => { _tray.Visible = false; Application.Exit(); });

        _tray.Text = "DBD Perk HUD";
        _tray.ContextMenuStrip = _trayMenu;
        _tray.Icon = SystemIcons.Application;
        _tray.Visible = true;
        _tray.DoubleClick += (_, _) => { Show(); Activate(); };
        _tray.ShowBalloonTip(2000, "DBD Perk HUD",
            "Откройте Tab и нажмите F4 — зафиксировать. F2 — показать.", ToolTipIcon.Info);
    }

    private void SetupOverlay()
    {
        _overlay.OnWindowReady += () => _overlay.SetVisible(false);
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
    /// F4: снимает текущий экран (игрок сам открыл Tab), вырезает полосы по шаблону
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

            var template = new TemplateProfile();
            var cutter = new TabStripCut(template);
            var rows = cutter.Cut(frame, w, h);
            if (rows == null)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    "Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4.",
                    ToolTipIcon.Warning);
                return;
            }

            // Собираем панель заранее и запоминаем pixels — F2 будет лишь показывать их.
            var composed = ComposePanel(rows, w);
            if (composed is null)
                return;

            lock (this)
            {
                _snapshotBgra = composed.Bgra;
                _snapshotW = composed.Width;
                _snapshotH = composed.Height;
                _hasSnapshot = true;
            }
            _tray.ShowBalloonTip(1500, "DBD Perk HUD", "Tab зафиксирован (F4). F2 — показать.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CaptureSnapshot: " + ex);
            _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Ошибка фиксации: " + ex.Message, ToolTipIcon.Warning);
        }
    }

    /// <summary>F2: показывает запомненный снапшот сверху на заданное время.</summary>
    private void ShowSnapshot()
    {
        byte[]? bgra;
        int w, h;
        lock (this)
        {
            if (!_hasSnapshot || _snapshotBgra == null)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                    "Сначала зафиксируйте Tab (F4) с открытым Tab в игре.", ToolTipIcon.Warning);
                return;
            }
            bgra = _snapshotBgra;
            w = _snapshotW;
            h = _snapshotH;
        }

        int screenW = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
        int x = (int)((screenW * 0.5f) - (w * 0.5f));
        int y = 8;
        _overlay.UpdateContent(bgra, w, h, x, y, _settings.Opacity);
        _overlay.SetVisible(true);
        ScheduleAutoHide();
    }

    private StripFrame? ComposePanel(IReadOnlyList<TabStripCut.RowCut> rows, int screenW)
    {
        int x = (int)((screenW * 0.5f) - (rows.Max(r => r.W) * 0.5f));
        int y = 8;
        var composed = StripRenderer.Compose(rows, x, y, _settings.Opacity, _settings.Scale, withBackdrop: true);
        return composed;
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
        var form = new SettingsForm(_settings, ApplySettings);
        form.ShowDialog(this);
    }

    private void ApplySettings()
    {
        _overlay.SetHideFromCapture(_settings.HideFromCapture);
        if (_settings.ShowDurationMs > 0)
            _showTimeout.Interval = _settings.ShowDurationMs;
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
        }
        base.Dispose(disposing);
    }
}