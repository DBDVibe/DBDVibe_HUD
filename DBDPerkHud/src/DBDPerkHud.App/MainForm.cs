using DBDPerkHud.Core.Capture;
using DBDPerkHud.Core.HotKeys;
using DBDPerkHud.Core.Template;
using DBDPerkHud.Overlay;

namespace DBDPerkHud.App;

/// <summary>
/// Главное окно приложения. Живёт в трее. По нажатию F2:
/// снимает текущий экран, вырезает по шаблону полосы scoreboard (портрет + ник +
/// имя персонажа + 4 перка + подношение + предмет + 2 аддона) и показывает их
/// сверху экрана на заданное время (по умолчанию 5 с), затем прячет.
/// Никакого распознавания, OCR, паков иконок и калибровки — только вырезка кадра.
/// </summary>
public partial class MainForm : Form
{
    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly HotKeyManager _hotKeys;
    private readonly OverlayWindow _overlay = new();
    private readonly System.Windows.Forms.Timer _showTimeout = new();
    private readonly AppSettings _settings = AppSettings.Load();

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
                 + "F2 — снять Tab и показать сверху на 5 секунд.\n"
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
        _trayMenu.Items.Add("Показать панель (F2)", null, (_, _) => ShowPanelFromScreen());
        _trayMenu.Items.Add("Скрыть панель", null, (_, _) => _overlay.SetVisible(false));
        _trayMenu.Items.Add("Настройки", null, (_, _) => OpenSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Выход", null, (_, _) => { _tray.Visible = false; Application.Exit(); });

        _tray.Text = "DBD Perk HUD";
        _tray.ContextMenuStrip = _trayMenu;
        _tray.Icon = SystemIcons.Application;
        _tray.Visible = true;
        _tray.DoubleClick += (_, _) => { Show(); Activate(); };
        _tray.ShowBalloonTip(2000, "DBD Perk HUD", "F2 в игре — показать строки scoreboard сверху.", ToolTipIcon.Info);
    }

    private void SetupOverlay()
    {
        _overlay.OnWindowReady += () => _overlay.SetVisible(false);
        _overlay.Start();
    }

    private void RegisterAllHotKeys()
    {
        var results = new List<string>();
        AppendHotKeyResult(results, "Показать (F2)", _settings.HotkeyShow,
            _hotKeys.TryRegister("show", 4, _settings.HotkeyShow));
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
            if (id == 4)
                ShowPanelFromScreen();
        }
        base.WndProc(ref m);
    }

    /// <summary>
    /// F2: снимает текущий экран, вырезает полосы по шаблону и показывает панель сверху.
    /// </summary>
    private void ShowPanelFromScreen()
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
                _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Не удалось вырезать строки по шаблону.", ToolTipIcon.Warning);
                return;
            }

            // Панель — сверху по центру.
            int x = (int)((w * 0.5f) - (rows.Max(r => r.W) * 0.5f));
            int y = 8;
            var composed = StripRenderer.Compose(rows, x, y, _settings.Opacity, _settings.Scale, withBackdrop: true);
            if (composed is null)
                return;

            _overlay.UpdateContent(composed.Bgra, composed.Width, composed.Height,
                composed.X, composed.Y, _settings.Opacity);
            _overlay.SetVisible(true);
            ScheduleAutoHide();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ShowPanelFromScreen: " + ex);
            _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Ошибка: " + ex.Message, ToolTipIcon.Warning);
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