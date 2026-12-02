using DBDPerkHud.Core.Calibration;
using DBDPerkHud.Core.HotKeys;
using DBDPerkHud.Core.Interop;
using DBDPerkHud.Core.Live;
using DBDPerkHud.Core.Recognition;
using DBDPerkHud.Core.State;
using DBDPerkHud.Core.Watcher;
using DBDPerkHud.Overlay;

namespace DBDPerkHud.App;

/// <summary>
/// Главное окно приложения (настройки). Живёт в трее; по закрытии — сворачивается в трей.
/// Владеет GameWatcher, HotKeyManager и OverlayWindow.
/// </summary>
public partial class MainForm : Form
{
    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly GameWatcher _watcher = new();
    private readonly HotKeyManager _hotKeys;
    private readonly OverlayWindow _overlay = new();
    private readonly System.Windows.Forms.Timer _overlayKeepAlive = new();
    private readonly System.Windows.Forms.Timer _showTimeout = new();
    private readonly AppSettings _settings = AppSettings.Load();
    private ToolStripMenuItem? _miPack;

    private bool _gameActive;
    private string? _packError;
    private ProfileStore _store = new();
    private MatchStateMachine _machine = new();
    private LiveSession? _session;
    private IconGallery? _gallery;
    private MatchSnapshot? _lastSnapshot;

    public MainForm()
    {
        InitializeComponent();
        _hotKeys = new HotKeyManager(Handle);

        BuildTray();
        WireWatcher();
        SetupOverlay();

        Text = "DBD Perk HUD";
        ShowInTaskbar = false;
        WindowState = FormWindowState.Normal;
        _tray.Visible = true;

        RegisterAllHotKeys();
        _overlayKeepAlive.Interval = 2000;
        _overlayKeepAlive.Tick += (_, _) => KeepTopmost();
        _overlayKeepAlive.Start();

        // Автоскрытие панели после показа (F2) через заданную паузу.
        _showTimeout.Interval = _settings.ShowDurationMs;
        _showTimeout.Tick += (_, _) => { _showTimeout.Stop(); _overlay.SetVisible(false); };

        var about = new Label
        {
            Text = "DBD Perk HUD\nОверлей перков союзников для Dead by Daylight.\n"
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
        _miPack = new ToolStripMenuItem("Пак иконок: …") { Enabled = false };
        _trayMenu.Items.Add(_miPack);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Показать", null, (_, _) => { Show(); Activate(); });
        _trayMenu.Items.Add("Демо перков (F2)", null, (_, _) => ShowPerksManual());
        _trayMenu.Items.Add("Демо-панель (иконки из пака)", null, (_, _) => ShowDemoPerks());
        _trayMenu.Items.Add("Настройки", null, (_, _) => OpenSettings());
        _trayMenu.Items.Add("Выбрать папку пака иконок", null, (_, _) => ChooseIconPackFolder());
        _trayMenu.Items.Add("Калибровка (Ctrl+Alt+F11)", null, (_, _) => TriggerCalibration());
        _trayMenu.Items.Add("Показать/скрыть (Ctrl+Alt+F12)", null, (_, _) => ToggleOverlay());
        _trayMenu.Items.Add("Очистить (Ctrl+Alt+F10)", null, (_, _) => ClearSnapshot());
        _trayMenu.Items.Add("Настроить позицию панели (мышью)", null, (_, _) => MovePanelByMouse());
        _trayMenu.Items.Add("Снять и сохранить кадр экрана", null, (_, _) => SaveFrameToFile());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Выход", null, (_, _) => { _tray.Visible = false; Application.Exit(); });

        _tray.Text = "DBD Perk HUD";
        _tray.ContextMenuStrip = _trayMenu;
        _tray.Icon = SystemIcons.Application;
        _tray.Visible = true;
        _tray.DoubleClick += (_, _) => { Show(); Activate(); };

        // показываем статус пака
        int n = LoadGallery().Count;
        if (_miPack != null)
            _miPack.Text = n > 0 ? $"Пак иконок: загружено ({n} перков)" : "Пак иконок: НЕ ЗАГРУЖЕН";
        if (n == 0)
            _tray.ShowBalloonTip(6000, "DBD Perk HUD",
                "Пак иконок не загружен: " + (_packError ?? "не найден manifest.json/PNG"),
                ToolTipIcon.Warning);
    }

    private void WireWatcher()
    {
        _watcher.GameFocused += () =>
        {
            _gameActive = true;
            _overlay.KeepAlive();
            _machine.OnGameFocused();
            StartSessionIfReady();
        };
        _watcher.GameLostFocus += () =>
        {
            _gameActive = false;
            _overlay.SetVisible(false);
            _machine.OnGameLostFocus();
        };
        _watcher.GameClosed += () =>
        {
            _machine.OnGameClosed();
            _session?.Stop();
            _session = null;
            _overlay.Clear();
        };
    }

    /// <summary>Запускает живой цикл, если есть профиль и галерея.</summary>
    private void StartSessionIfReady()
    {
        if (_session != null)
            return;
        var profile = FindProfileForCurrentMonitor();
        var gallery = LoadGallery();
        if (profile is null || gallery.Count == 0)
            return;

        var monitor = "DISPLAY";
        int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
        int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
        _session = new LiveSession(profile, monitor, w, h, _machine, gallery);
        _session.SnapshotAccepted += snap =>
        {
            _lastSnapshot = snap;
            try
            {
                RenderSnapshotToOverlay(snap);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("RenderSnapshotToOverlay: " + ex);
            }
        };
        _machine.StateChanged += (state, snap) =>
        {
            if (state == MatchState.Idle)
                _overlay.Clear();
        };
        _session.Start();
    }

    private CalibrationProfile? FindProfileForCurrentMonitor()
    {
        int w = Screen.PrimaryScreen?.Bounds.Width ?? 0;
        int h = Screen.PrimaryScreen?.Bounds.Height ?? 0;
        _store = new ProfileStore();
        return _store.FindFor(w, h, "DISPLAY");
    }

    private IconGallery LoadGallery()
    {
        if (_gallery != null)
            return _gallery;
        _gallery = new IconGallery();
        _packError = null;
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var candidates = new[]
        {
            Path.Combine(appData, "DBDPerkHud", "icons"),
            Path.Combine(appData, "DBDPerkHud", "icons", "dbd_icon_pack"),
            Path.Combine(AppContext.BaseDirectory, "data", "dbd_icon_pack"),
            Path.Combine(AppContext.BaseDirectory, "icons"),
        };
        foreach (var dir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir))
                continue;
            var manifest = DBDPerkHud.Icons.IconPackVerifier.LoadManifest(dir);
            if (manifest != null)
            {
                string? error = DBDPerkHud.Icons.IconPackVerifier.Verify(manifest, dir);
                if (error != null)
                    _packError ??= error;
            }
            // Даже при несовпавшем хеше пробуем загрузить иконки: пользователю нужнее перки, чем подпись.
            _gallery.LoadFromDirectory(dir);
            if (_gallery.Count > 0)
                break;
        }
        if (_gallery.Count == 0)
            _packError ??= "не найден manifest.json/PNG. Укажите папку пака в трее.";
        return _gallery;
    }

    /// <summary>Рисует снимок матча как панель оверлея.</summary>
    private void RenderSnapshotToOverlay(MatchSnapshot snap)
    {
        var rows = new List<PanelRow>();
        foreach (var s in snap.Rows)
        {
            var icons = new List<byte[]?>();
            for (int i = 0; i < s.Perks.Length; i++)
            {
                icons.Add(GetPerkIconBgra(s.Perks[i].Id.Id, 30));
            }
            // Строгий порядок: 4 перка → подношение → предмет → 2 аддона.
            // Предмет/аддоны/подношение показываем сырыми кропами, без распознавания перков.
            byte[]? item = FitIcon(s.ItemBgra, 24)
                ?? (s.Item is { Id.IsKnown: true } ? GetPerkIconBgra(s.Item.Value.Id.Id, 24) : null);
            var addons = s.AddonBgra?.Select(a => FitIcon(a, 24)).ToList()
                ?? s.Addons?.Select(a => a is { Id.IsKnown: true } ? GetPerkIconBgra(a.Id.Id, 24) : (byte[]?)null).ToList();
            byte[]? offering = FitIcon(s.OfferingBgra, 24)
                ?? (s.Offering is { Id.IsKnown: true } ? GetPerkIconBgra(s.Offering.Value.Id.Id, 24) : null);
            rows.Add(new PanelRow(s.PortraitBgra, s.PortraitW, s.PortraitH, icons, 30,
                Nickname: s.Nickname, CharacterName: s.CharacterName,
                ItemIcon: item, AddonIcons: addons, OfferingIcon: offering));
        }
        var style = new LayerRenderer.PanelStyle(Opacity: _settings.Opacity, Scale: _settings.Scale,
            ShowPortraits: _settings.ShowPortraits);
        int x = _settings.PanelPositionSet ? _settings.PanelX : 20;
        int y = _settings.PanelPositionSet ? _settings.PanelY : 100;
        var frame = LayerRenderer.Render(rows, x, y, style);
        if (frame is null)
            return;
        _overlay.UpdateContent(frame.Bgra, frame.Width, frame.Height, frame.X, frame.Y, _settings.Opacity);
        _overlay.SetVisible(true);
        ScheduleAutoHide();
    }

    /// <summary>Запускает таймер автоскрытия панели (если задана длительность).</summary>
    private void ScheduleAutoHide()
    {
        if (_settings.ShowDurationMs <= 0)
            return;
        _showTimeout.Interval = _settings.ShowDurationMs;
        _showTimeout.Stop();
        _showTimeout.Start();
    }
    /// <summary>Иконка перка по Id из галереи; fallback — цветной квадрат.</summary>
    private byte[]? GetPerkIconBgra(string perkId, int size)
    {
        if (string.IsNullOrEmpty(perkId))
            return null;
        // Ищем в галерее шаблон с таким Id (первый попавшийся рендишен — 64×64 grayscale).
        var tpl = _gallery?.Templates.FirstOrDefault(t => t.Id.Id == perkId);
        if (tpl is null)
            return SolidBgra(size, size, (uint)(0xFF000000 | ((perkId.GetHashCode() & 0xFFFFFF))));
        // grayscale 64×64 → BGRA
        byte[] px = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int srcX = x * tpl.Size / size, srcY = y * tpl.Size / size;
                byte v = tpl.Gray[srcY * tpl.Size + srcX];
                int o = (y * size + x) * 4;
                px[o] = v; px[o + 1] = v; px[o + 2] = v; px[o + 3] = 255;
            }
        }
        return px;
    }

    private void SetupOverlay()
    {
        _overlay.OnWindowReady += () => _overlay.SetVisible(false);
        // При перетаскивании панели мышью — сохраняем новую позицию в настройки.
        _overlay.OnPanelMoved += () =>
        {
            var p = _overlay.CurrentPosition;
            _settings.PanelX = p.X;
            _settings.PanelY = p.Y;
            _settings.PanelPositionSet = true;
            _settings.Save();
            _overlay.EnableMoveMode(false);
            _moveModeActive = false;
        };
        _overlay.Start();
    }

    private void RegisterAllHotKeys()
    {
        var results = new List<string>();
        AppendHotKeyResult(results, "Калибровка", _settings.HotkeyCalibrate,
            _hotKeys.TryRegister("calibrate", 1, _settings.HotkeyCalibrate));
        AppendHotKeyResult(results, "Показать/скрыть", _settings.HotkeyToggle,
            _hotKeys.TryRegister("toggle", 2, _settings.HotkeyToggle));
        AppendHotKeyResult(results, "Очистить", _settings.HotkeyClear,
            _hotKeys.TryRegister("clear", 3, _settings.HotkeyClear));
        AppendHotKeyResult(results, "Показать перки (F2)", _settings.HotkeyShow,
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
            HandleHotKey(id);
        }
        base.WndProc(ref m);
    }

    private void HandleHotKey(int id)
    {
        // id здесь — это то значение, что мы передали в RegisterHotKey.
        if (id == 1) TriggerCalibration();
        else if (id == 2) ToggleOverlay();
        else if (id == 3) ClearSnapshot();
        else if (id == 4) ShowPerksManual();
    }

    /// <summary>Ручной показ панели перков (F2): снимает текущий экран и распознаёт перки без задержки.</summary>
    private void ShowPerksManual()
    {
        var profile = FindProfileForCurrentMonitor();
        var gallery = LoadGallery();
        if (profile is null || gallery.Count == 0)
        {
            _tray.ShowBalloonTip(3000, "DBD Perk HUD",
                "Нет данных для показа: настройте калибровку и пак иконок.",
                ToolTipIcon.Warning);
            return;
        }
        try
        {
            int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            using var cap = new DBDPerkHud.Core.Capture.ScreenCapture(0, 0, w, h, "DISPLAY");
            var bgra = cap.Grab();
            if (bgra == null)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Не удалось снять экран.", ToolTipIcon.Warning);
                return;
            }
            var reader = new DBDPerkHud.Core.Recognition.ScoreboardReader(profile,
                new DBDPerkHud.Core.Recognition.PerkRecognizer(gallery));
            var snap = reader.Read(bgra, w, h);
            if (snap is null)
            {
                _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Не удалось распознать перки на текущем экране.",
                    ToolTipIcon.Warning);
                return;
            }
            _lastSnapshot = snap;
            RenderSnapshotToOverlay(snap);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ShowPerksManual: " + ex);
            _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Ошибка распознавания: " + ex.Message, ToolTipIcon.Warning);
        }
    }

    private void TriggerCalibration()
    {
        try
        {
            // Пак иконок обязателен для распознавания. Проверяем и предупреждаем заранее.
            int iconCount = LoadGallery().Count;
            if (iconCount == 0)
            {
                MessageBox.Show(this,
                    "Пак иконок не загружен. Выберите папку с паком через трей → «Выбрать папку пака иконок» "
                    + "или положите файлы в %APPDATA%\\DBDPerkHud\\icons.",
                    "DBD Perk HUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Определяем монитор, на котором игра (или основной).
            string monitor = "DISPLAY";
            int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            if (_watcher.IsGameActive)
            {
                // используем размеры текущего активного монитора
                var scr = Screen.FromHandle(Native.GetForegroundWindow());
                if (scr != null && scr.Bounds.Width > 0)
                {
                    w = scr.Bounds.Width;
                    h = scr.Bounds.Height;
                    monitor = "DISPLAY";
                }
            }

            _store = new ProfileStore();
            var wizard = new CalibrationWizardForm(_store, w, h, monitor);
            wizard.ShowDialog(this);
            if (wizard.Result is not null && _session is not null)
            {
                // перезапускаем сессию с новым профилем
                _session.Stop();
                _session = null;
                StartSessionIfReady();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось открыть мастер калибровки: " + ex.Message,
                "DBD Perk HUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ToggleOverlay()
    {
        _overlay.SetVisible(!_overlay.Visible);
    }

    /// <summary>
    /// Настройка позиции панели мышью: если панель не видна — показываем последний снимок,
    /// затем включаем режим перетаскивания. Позиция сохраняется по отпусканию кнопки.
    /// </summary>
    private void MovePanelByMouse()
    {
        if (_lastSnapshot != null && !_overlay.Visible && !_moveModeActive)
            RenderSnapshotToOverlay(_lastSnapshot);

        _overlay.EnableMoveMode(true);
        _moveModeActive = true;
        _showTimeout.Stop(); // не прячем панель, пока настраиваем позицию
        _tray.ShowBalloonTip(2000, "DBD Perk HUD",
            "Захватите панель мышью и перетащите. Позиция сохранится автоматически.", ToolTipIcon.Info);
    }

    private bool _moveModeActive;

    /// <summary>Снимает текущий экран и сохраняет его как PNG в папку данных (для отладки распознавания).</summary>
    private void SaveFrameToFile()
    {
        try
        {
            int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            using var cap = new DBDPerkHud.Core.Capture.ScreenCapture(0, 0, w, h, "DISPLAY");
            var bgra = cap.Grab();
            if (bgra == null)
            {
                MessageBox.Show(this, "Не удалось снять экран.", "DBD Perk HUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDPerkHud", "captures");
            Directory.CreateDirectory(dir);
            string name = $"frame_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            string path = Path.Combine(dir, name);
            SaveBgraPng(bgra, w, h, path);
            MessageBox.Show(this, $"Кадр сохранён:\n{path}\n\nПоложите его в проект (data\\user_tab.png) для проверки распознавания.",
                "DBD Perk HUD", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Ошибка сохранения кадра: " + ex.Message, "DBD Perk HUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Сохраняет BGRA top-down массив как PNG.</summary>
    private static void SaveBgraPng(byte[] bgra, int w, int h, string path)
    {
        using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            // Копируем нативными вызовами: массив построчно, т.к. stride может отличаться от w*4.
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, data.Scan0, w * h * 4);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private void OpenSettings()
    {
        var form = new SettingsForm(_settings, ApplySettings);
        form.ShowDialog(this);
    }

    private void ApplySettings()
    {
        // применяем настройки на лету
        _overlay.SetHideFromCapture(_settings.HideFromCapture);
        _showTimeout.Interval = _settings.ShowDurationMs <= 0 ? _showTimeout.Interval : _settings.ShowDurationMs;
        if (_settings.AutoStart)
            AutoStartHelper.Enable();
        else
            AutoStartHelper.Disable();
    }

    private void ClearSnapshot()
    {
        _machine.Clear();
        _overlay.Clear();
    }

    /// <summary>Выбор папки пака иконок: копирует выбранную папку в %APPDATA%\DBDPerkHud\icons.</summary>
    private void ChooseIconPackFolder()
    {
        // диалог поверх скрытого окна: показываем форму на время выбора
        Show();
        try
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Выберите папку с паком иконок (PNG + manifest.json)",
                UseDescriptionForTitle = true,
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;
            string srcDir = dlg.SelectedPath;
            if (!File.Exists(Path.Combine(srcDir, "manifest.json")))
            {
                // Разрешаем выбрать папку-контейнер: ищем manifest.json рекурсивно.
                var manifest = Directory.GetFiles(srcDir, "manifest.json", SearchOption.AllDirectories).FirstOrDefault();
                if (manifest != null)
                    srcDir = Path.GetDirectoryName(manifest)!;
            }
            string dest = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBDPerkHud", "icons");
            Directory.CreateDirectory(dest);
            foreach (var f in Directory.GetFiles(srcDir))
            {
                string name = Path.GetFileName(f);
                if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
                    File.Copy(f, Path.Combine(dest, name), true);
            }
            // Перечитать галерею
            _gallery = null;
            LoadGallery();
            int count = _gallery?.Count ?? 0;
            if (_miPack != null)
                _miPack.Text = count > 0 ? $"Пак иконок: загружено ({count} перков)" : "Пак иконок: НЕ ЗАГРУЖЕН";
            MessageBox.Show(this, count > 0
                ? $"Пак иконок загружен: {count} перков."
                : "Пак иконок не найден или повреждён: " + (_packError ?? "нужны PNG + manifest.json"),
                "DBD Perk HUD", MessageBoxButtons.OK,
                count > 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось скопировать пак: " + ex.Message,
                "DBD Perk HUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Hide();
        }
    }

    private void KeepTopmost()
    {
        if (_gameActive)
            _overlay.KeepAlive();
    }

    /// <summary>Панель перков с реальными иконками из загруженного пака (для проверки внешнего вида).</summary>
    private void ShowDemoPerks()
    {
        var gallery = LoadGallery();
        if (gallery.Count == 0)
        {
            _tray.ShowBalloonTip(3000, "DBD Perk HUD", "Пак иконок не загружен.", ToolTipIcon.Warning);
            return;
        }
        // Берём первые попавшиеся известные перки из галереи для демонстрации.
        var perkIds = gallery.Templates.Select(t => t.Id.Id).Distinct().OrderBy(x => x).Take(12).ToList();
        var rows = new List<PanelRow>();
        for (int i = 0; i < 4; i++)
        {
            var icons = new List<byte[]?>();
            for (int k = 0; k < 3; k++)
            {
                int idx = i * 3 + k;
                icons.Add(idx < perkIds.Count ? GetPerkIconBgra(perkIds[idx], 30) : null);
            }
            rows.Add(new PanelRow(
                SolidBgra(44, 44, (uint)(0xFF000000 | ((0x40 + i * 0x40) << 16) | 0x66AA)),
                44, 44, icons, 30,
                Nickname: "Игрок" + (i + 1),
                CharacterName: new[] { "Дуайт", "Мэг", "Клодетт", "Джейк" }[i],
                ItemIcon: GetPerkIconBgra("adrenaline", 24),
                AddonIcons: new byte[]?[] { GetPerkIconBgra("bond", 24), GetPerkIconBgra("kindred", 24), null },
                OfferingIcon: GetPerkIconBgra("hope", 24)));
        }
        var style = new LayerRenderer.PanelStyle(Opacity: _settings.Opacity, Scale: _settings.Scale,
            ShowPortraits: _settings.ShowPortraits);
        int x = _settings.PanelPositionSet ? _settings.PanelX : 100;
        int y = _settings.PanelPositionSet ? _settings.PanelY : 100;
        var frame = LayerRenderer.Render(rows, x, y, style);
        if (frame is null)
            return;
        _overlay.UpdateContent(frame.Bgra, frame.Width, frame.Height, frame.X, frame.Y, _settings.Opacity);
        _overlay.SetVisible(true);
        ScheduleAutoHide();
    }

    /// <summary>Тестовая панель с настройками из конфига: две строки с цветными заглушками.</summary>
    private void ShowTestPanel()
    {
        var rows = new List<PanelRow>
        {
            MakeRow(0xFF2222CC, 0xFF22AA44, 0xFFCC7722, 0xFF44CCCC),
            MakeRow(0xFF8822AA, 0xFFCC2222, 0xFF22CC44, 0xFF7777FF),
        };
        var style = new LayerRenderer.PanelStyle(Opacity: _settings.Opacity, Scale: _settings.Scale,
            ShowPortraits: _settings.ShowPortraits);
        int x = _settings.PanelPositionSet ? _settings.PanelX : 100;
        int y = _settings.PanelPositionSet ? _settings.PanelY : 100;
        var frame = LayerRenderer.Render(rows, x, y, style);
        if (frame is null)
            return;
        _overlay.UpdateContent(frame.Bgra, frame.Width, frame.Height, frame.X, frame.Y, _settings.Opacity);
        _overlay.SetVisible(true);
    }

    private PanelRow MakeRow(uint c1, uint c2, uint c3, uint c4)
    {
        const int ps = 44, perk = 30;
        byte[] portrait = SolidBgra(ps, ps, c1);
        var icons = new List<byte[]?>
        {
            SolidBgra(perk, perk, c2),
            SolidBgra(perk, perk, c3),
            SolidBgra(perk, perk, c4),
        };
        return new PanelRow(portrait, ps, ps, icons, perk);
    }

    /// <summary>Приводит квадратный BGRA-кроп к размеру ячейки панели.</summary>
    private static byte[]? FitIcon(byte[]? src, int size)
    {
        if (src == null || src.Length < 16) return null;
        int sw = (int)Math.Sqrt(src.Length / 4.0);
        if (sw <= 0) return null;
        int sh = src.Length / 4 / sw;
        if (sw == size && sh == size) return src;
        var dst = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int sx = Math.Min(sw - 1, x * sw / size);
                int sy = Math.Min(sh - 1, y * sh / size);
                int si = (sy * sw + sx) * 4, di = (y * size + x) * 4;
                dst[di] = src[si]; dst[di + 1] = src[si + 1];
                dst[di + 2] = src[si + 2]; dst[di + 3] = src[si + 3];
            }
        return dst;
    }

    private static byte[] SolidBgra(int w, int h, uint argb)
    {
        byte[] px = new byte[w * h * 4];
        byte b = (byte)(argb & 0xFF), g = (byte)((argb >> 8) & 0xFF), r = (byte)((argb >> 16) & 0xFF), a = (byte)((argb >> 24) & 0xFF);
        for (int i = 0; i < w * h; i++)
        {
            px[i * 4 + 0] = b;
            px[i * 4 + 1] = g;
            px[i * 4 + 2] = r;
            px[i * 4 + 3] = a;
        }
        return px;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Dispose();
            _trayMenu.Dispose();
            _watcher.Dispose();
            _hotKeys.Dispose();
            _overlay.Dispose();
            _overlayKeepAlive.Dispose();
        }
        base.Dispose(disposing);
    }
}