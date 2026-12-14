using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DBDVibeHud.App;

/// <summary>Главный экран: шапка, секции настроек и подвал. Вся вёрстка — здесь.</summary>
public partial class MainForm
{
    // ----- элементы управления главного экрана ------------------------
    private readonly HotkeyBox _hotkeyCapture = new();
    private readonly HotkeyBox _hotkeyShow = new();
    private readonly HotkeyBox _hotkeyMenu = new();

    private UiSegmented _segMode = new();
    private UiSegmented _segKeys = new();
    private UiSegmented _segLang = new();
    private UiSegmented _segZones = new();
    private Label _zoneHint = new();

    private readonly UiSwitch _swStartMin = new();
    private readonly UiSwitch _swHideCapture = new();
    private readonly UiSwitch _swClear = new();
    private readonly UiSwitch _swNotify = new();
    private readonly UiSwitch _swLogo = new();
    private readonly UiSwitch _swSound = new();

    private readonly UiStepper _stepperDelay = new();
    private readonly UiStepper _stepperLimit = new();

    private UiRow? _rowCaptureKey;
    private UiRow? _rowMenuKey;
    private UiRow? _rowDelay;
    private UiRow? _rowLimit;

    private Label _keyModeHint = new();
    private Label _statusText = new();
    private Label _statusDot = new();

    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 800 };

    private Bitmap? _wideLogo;
    private Panel? _mainScrollHost;
    private Control? _mainRoot;

    // ==================================================================
    // Сборка окна
    // ==================================================================
    private readonly List<Control> _stack = new();
    private Panel? _mainHost;
    private bool _relayoutGuard;
    private bool _resizeQueued;

    private void BuildMainUi()
    {
        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Bg,
        };

        var host = new Panel
        {
            BackColor = Theme.Bg,
            Location = new Point(0, 0),
            AutoSize = false,
        };

        _stack.Clear();
        host.Controls.Clear();

        void Add(Control control)
        {
            host.Controls.Add(control);
            _stack.Add(control);
            control.SizeChanged += (_, _) => RelayoutMain();
        }

        Add(BuildHeader());
        Add(BuildCaptureSection());
        Add(BuildBehaviorSection());
        Add(BuildFooter());

        _savedFlash.Text = Loc.T("Изменения сохранены");
        _savedFlash.AutoSize = true;
        _savedFlash.Font = Theme.Small;
        _savedFlash.ForeColor = Theme.Ok;
        _savedFlash.BackColor = Theme.Bg;
        _savedFlash.Margin = new Padding(2, 2, 0, 0);
        _savedFlash.Visible = false;
        Add(_savedFlash);

        scroll.Controls.Add(host);
        scroll.Resize += (_, _) =>
        {
            host.Width = Math.Max(320, scroll.ClientSize.Width);
            RelayoutMain();
        };

        Controls.Add(scroll);
        _mainScrollHost = scroll;
        _mainHost = host;
        _mainRoot = host;

        host.Width = Math.Max(320, scroll.ClientSize.Width);
        RelayoutMain();

        _statusTimer.Tick -= OnStatusTick;
        _statusTimer.Tick += OnStatusTick;
        _statusTimer.Start();
        RefreshStatus();
        UpdateCaptureModeUi();
        UpdateKeyModeHint();
    }

    /// <summary>Раскладывает секции сверху вниз с едиными отступами.</summary>
    private void RelayoutMain()
    {
        if (_mainHost == null || _relayoutGuard)
            return;

        _relayoutGuard = true;
        try
        {
            const int padX = 22;
            const int padTop = 20;
            const int padBottom = 18;

            int width = Math.Max(280, _mainHost.Width - padX * 2);
            int y = padTop;

            foreach (var control in _stack)
            {
                if (!control.Visible)
                    continue;
                control.Left = padX;
                control.Top = y;
                if (!(control is Label { AutoSize: true }))
                    control.Width = width;
                y += control.Height + control.Margin.Bottom;
            }

            _mainHost.Height = y + padBottom;
            if (_mainScrollHost != null)
                _mainScrollHost.AutoScrollMinSize = new Size(0, _mainHost.Height);

            // Секции могли изменить высоту после первичной подгонки окна — подгоняем ещё раз.
            if (IsHandleCreated && !_resizeQueued &&
                Math.Abs(ClientSize.Height - (_mainHost.Height + 44)) > 4)
            {
                _resizeQueued = true;
                BeginInvoke(new Action(() =>
                {
                    _resizeQueued = false;
                    ResizeToContent();
                }));
            }
        }
        finally
        {
            _relayoutGuard = false;
        }
    }
    // ----- шапка ------------------------------------------------------
    // Логотип — самостоятельная шапка на всю ширину (не внутри карточки),
    // под ним лозунг и сайт, затем строка статуса и переключатель языка.
    private Control BuildHeader()
    {
        var header = new Panel { BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Theme.Sp4) };

        _wideLogo ??= LoadWideLogo();
        double aspect = _wideLogo.Width > 0 ? (double)_wideLogo.Height / _wideLogo.Width : 0.43;
        var logo = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = _wideLogo,
            BackColor = Theme.Bg,
            Margin = new Padding(0),
        };
        void FitLogo()
        {
            int w = Math.Max(120, logo.Width);
            int h = Math.Min(180, (int)Math.Round(w * aspect));
            if (logo.Height != h && w > 0)
                logo.Height = Math.Max(80, h);
        }

        var slogan = new Label
        {
            Text = Loc.T("Твоя игра. Твой экран. Твой вайб."),
            AutoSize = false,
            Height = 22,
            ForeColor = Theme.Dim,
            Font = Theme.Font,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        var site = new Label
        {
            Text = "dbdvibe.com",
            AutoSize = false,
            Height = 18,
            ForeColor = Theme.Accent,
            Font = Theme.SmallBold,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.Hand,
        };
        site.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://dbdvibe.com") { UseShellExecute = true }); }
            catch { }
        };

        _segLang = new UiSegmented { Width = 118, Height = 32 };
        _segLang.SetItems("RU", "EN");
        _segLang.SetSelectedSilent(Loc.IsEn ? 1 : 0);
        _segLang.SelectionChanged += (_, _) => OnLanguageSelected(_segLang.SelectedIndex == 1 ? "en" : "ru");
        _tt.SetToolTip(_segLang, Loc.T("Язык интерфейса"));

        _statusDot = new Label
        {
            Text = "●",
            AutoSize = true,
            ForeColor = Theme.Faint,
            Font = Theme.Small,
            BackColor = Theme.Bg,
        };
        _statusText = new Label
        {
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            BackColor = Theme.Bg,
        };
        var status = new Panel { Height = 32, BackColor = Theme.Bg };

        header.Controls.Add(logo);
        header.Controls.Add(slogan);
        header.Controls.Add(site);
        header.Controls.Add(status);
        status.Controls.Add(_statusDot);
        status.Controls.Add(_statusText);
        status.Controls.Add(_segLang);

        void LayoutHeader()
        {
            int w = Math.Max(160, header.Width);
            FitLogo();
            logo.SetBounds(0, 0, w, logo.Height);
            slogan.SetBounds(0, logo.Bottom + 6, w, slogan.Height);
            site.SetBounds(0, slogan.Bottom + 2, w, site.Height);
            int sy = site.Bottom + 4;
            status.SetBounds(0, sy, w, status.Height);
            header.Height = sy + status.Height;

            int right = Math.Max(0, status.Width - _segLang.Width);
            _segLang.SetBounds(right, (status.Height - _segLang.Height) / 2, _segLang.Width, _segLang.Height);
            int textW = Math.Max(0, right - Theme.Sp4);
            _statusText.MaximumSize = new Size(textW, 0);
            _statusDot.Location = new Point(1, Math.Max(0, (status.Height - _statusDot.Height) / 2));
            _statusText.Location = new Point(18, Math.Max(0, (status.Height - _statusText.Height) / 2));
        }

        logo.Resize += (_, _) => FitLogo();
        logo.HandleCreated += (_, _) => FitLogo();
        header.Resize += (_, _) => LayoutHeader();
        header.Layout += (_, _) => LayoutHeader();
        LayoutHeader();

        return header;
    }

    private void OnStatusTick(object? sender, EventArgs e) => RefreshStatus();

    private void RefreshStatus()
    {
        if (_statusText == null || _statusDot == null)
            return;

        bool ready = _hasSnapshot;
        _statusDot.ForeColor = ready ? Theme.Ok : Theme.Faint;
        _statusText.ForeColor = ready ? Theme.Text : Theme.Dim;
        _statusText.Text = ready
            ? Loc.F("Снимок сохранён — {0} покажет его поверх игры", ShowKeyText())
            : IsAutoCapture
                ? Loc.F("Снимка нет — в игре откройте таблицу и удерживайте {0}", MenuKeyText())
                : Loc.F("Снимка нет — в игре откройте таблицу и нажмите {0}", CaptureKeyText());
    }

    // ----- секция «Захват» --------------------------------------------
    private Control BuildCaptureSection()
    {
        var section = Ui.Section(Loc.T("Захват"), out var card);

        _segMode = new UiSegmented { Width = 300 };
        _segMode.SetItems(Loc.T("Зажатие"), Loc.T("Ручной"));
        _segMode.SetSelectedSilent(IsAutoCapture ? 0 : 1);
        _segMode.SelectionChanged += (_, _) => SetCaptureMode(_segMode.SelectedIndex == 0 ? "auto" : "manual");

        _segMode.Click += (_, _) => SetCaptureMode(_segMode.SelectedIndex == 0 ? "auto" : "manual");


        _segMode.SetTip(0, Loc.T("Нажмите и удерживайте клавишу меню в игре — снимок снимет себя сам."));
        _segMode.SetTip(1, Loc.T("Снимок снимается только по вашей клавише захвата."));
        card.Add(new UiRow(Loc.T("Способ"), _segMode, 150, gap: 4));

        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);
        _hotkeyMenu.SetCombo(_settings.MenuKey);

        _hotkeyCapture.OnComboChanged -= OnCaptureComboChanged;
        _hotkeyShow.OnComboChanged -= OnShowComboChanged;
        _hotkeyMenu.OnComboChanged -= OnMenuComboChanged;
        _hotkeyCapture.OnComboChanged += OnCaptureComboChanged;
        _hotkeyShow.OnComboChanged += OnShowComboChanged;
        _hotkeyMenu.OnComboChanged += OnMenuComboChanged;

        _tt.SetToolTip(_hotkeyCapture, Loc.T("Хоткей захвата: откройте Tab в игре и нажмите эту клавишу."));
        _tt.SetToolTip(_hotkeyShow, Loc.T("Хоткей показа: показать запомненный снимок сверху экрана."));
        _tt.SetToolTip(_hotkeyMenu, Loc.T("Клавиша меню в игре: при её удержании снимок снимается сам (по умолчанию Tab)."));

        _rowCaptureKey = new UiRow(Loc.T("Клавиша снимка"), _hotkeyCapture, 150);
        _rowMenuKey = new UiRow(Loc.T("Клавиша меню"), _hotkeyMenu, 150);
        card.Add(_rowCaptureKey);
        card.Add(_rowMenuKey);

        _stepperDelay.Minimum = 150;
        _stepperDelay.Maximum = 1500;
        _stepperDelay.Increment = 50;
        _stepperDelay.Suffix = Loc.T("мс");
        _stepperDelay.Width = 130;
        _stepperDelay.SetValueSilent(Math.Clamp(_settings.AutoCaptureDelayMs, 150, 1500));
        _stepperDelay.ValueChanged += (_, _) =>
        {
            _settings.AutoCaptureDelayMs = _stepperDelay.Value;
            _autoCaptureTimer.Interval = Math.Clamp(_stepperDelay.Value, 150, 1500);
            SaveAndApply();
        };
        _tt.SetToolTip(_stepperDelay, Loc.T("Сколько держать клавишу меню, чтобы снимок снялся (150–1500 мс)."));
        _rowDelay = new UiRow(Loc.T("Задержка"), _stepperDelay, 150);
        card.Add(_rowDelay);

        card.Add(new UiRow(Loc.T("Клавиша показа"), _hotkeyShow, 150, gap: 6));

        card.Add(Ui.Divider(), 14);

        _segKeys = new UiSegmented { Width = 300 };
        _segKeys.SetItems(Loc.T("Только в игре"), Loc.T("Глобальная"));
        _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
        _segKeys.SelectionChanged += (_, _) => SetHotkeyMode(_segKeys.SelectedIndex == 1 ? "global" : "game");
        _segKeys.Click += (_, _) => SetHotkeyMode(_segKeys.SelectedIndex == 1 ? "global" : "game");
        card.Add(new UiRow(Loc.T("Регистрация"), _segKeys, 150, gap: 2));

        _keyModeHint = new Label
        {
            AutoSize = true,
            ForeColor = Theme.Faint,
            Font = Theme.Small,
            BackColor = Theme.Card,
            MaximumSize = new Size(596, 0),
        };
        card.Add(_keyModeHint, 8);
        UpdateKeyModeHint();

        // Режим областей — той же карточкой, одной строкой с остальными.
        _segZones = new UiSegmented { Width = 300 };
        _segZones.SetItems(Loc.T("Панели"), Loc.T("Фигуры"));
        _segZones.SetSelectedSilent(Math.Clamp(_settings.Layout.ZoneMode, 0, 1));
        _segZones.SelectionChanged += (_, _) => SetZoneModeFromMain(_segZones.SelectedIndex);
        _segZones.Click += (_, _) => SetZoneModeFromMain(_segZones.SelectedIndex);
        _segZones.SetTip(0, Loc.T("Область выживших автоматически режется на панели игроков."));
        _segZones.SetTip(1, Loc.T("Свои области задаются вручную — их рисуют в координаторе."));
        _tt.SetToolTip(_segZones, Loc.T("Способ разметки областей: панели или фигуры."));
        card.Add(new UiRow(Loc.T("Режим"), _segZones, 150, gap: 4));

        _zoneHint = new Label
        {
            AutoSize = true,
            ForeColor = Theme.Faint,
            Font = Theme.Small,
            BackColor = Theme.Card,
            MaximumSize = new Size(596, 0),
            Margin = new Padding(0),
        };
        card.Add(_zoneHint, 10);
        UpdateZoneHint();

        var open = new UiButton
        {
            Text = Loc.T("Открыть координатор  →"),
            Kind = UiKind.Primary,
            Dock = DockStyle.Top,
            Height = 42,
            Font = Theme.FontBold,
        };
        open.Click += (_, _) => OpenLayoutEditor();
        _tt.SetToolTip(open, Loc.T("Редактор раскладки: области вырезки, перки, подношения, анимации."));
        card.Add(open, 0);

        return section;
    }

    // ----- секция «Поведение» -----------------------------------------
    /// <summary>Текст-пояснение под переключателем режима областей.</summary>
    private void UpdateZoneHint()
    {
        if (_zoneHint == null || _zoneHint.IsDisposed)
            return;
        _zoneHint.Text = _settings.Layout.ZoneMode == 1
            ? Loc.T("Фигуры: свои области рисуются вручную в координаторе.")
            : Loc.T("Панели: область выживших автоматически делится на панели игроков.");
    }

    /// <summary>Переключает режим областей с главного экрана и сохраняет выбор в профиле и конфиге.</summary>
    private void SetZoneModeFromMain(int mode)
    {
        mode = Math.Clamp(mode, 0, 1);
        if (_settings.Layout.ZoneMode == mode && _settings.ZoneModePreference == mode)
        {
            UpdateZoneHint();
            return;
        }

        _settings.Layout.ZoneMode = mode;
        _settings.ZoneModePreference = mode;
        _settings.Save();
        if (_segZones != null)
            _segZones.SetSelectedSilent(mode);
        UpdateZoneHint();
        ShowSavedFlash();
    }

    private Control BuildBehaviorSection()
    {
        var section = Ui.Section(Loc.T("Поведение"), out var card);

        StyleSwitch(_swStartMin, Loc.T("Запускать свёрнутым в трей"), _settings.StartMinimized);
        StyleSwitch(_swHideCapture, Loc.T("Скрывать панель от записи (OBS, стрим)"), _settings.HideFromCapture);
        StyleSwitch(_swClear, Loc.T("Очищать снимок после показа"), _settings.AutoClearBuffer);
        StyleSwitch(_swNotify, Loc.T("Уведомления Windows"), _settings.ShowNotifications);
        StyleSwitch(_swLogo, Loc.T("Показывать логотип при запуске"), _settings.ShowStartupLogo);
        StyleSwitch(_swSound, Loc.T("Звук при запуске"), _settings.StartupSound);

        _tt.SetToolTip(_swStartMin, Loc.T("При запуске не показывать окно — программа живёт в трее."));
        _tt.SetToolTip(_swHideCapture, Loc.T("Не показывать в записи OBS/стрима (Windows Display Affinity)."));
        _tt.SetToolTip(_swClear, Loc.T("Снимок удаляется после автоскрытия панели и через 20 минут после захвата."));
        _tt.SetToolTip(_swNotify, Loc.T("Всплывающие уведомления Windows о захвате и ошибках."));
        _tt.SetToolTip(_swLogo, Loc.T("Показывать логотип при запуске (короткая вспышка по центру)."));
        _tt.SetToolTip(_swSound, Loc.T("Проигрывать короткий звук при запуске программы."));

        _swStartMin.CheckedChanged += (_, _) =>
        {
            _settings.StartMinimized = _swStartMin.Checked;
            _settings.Save();
            ShowSavedFlash();
        };
        _swHideCapture.CheckedChanged += (_, _) =>
        {
            _settings.HideFromCapture = _swHideCapture.Checked;
            _settings.Save();
            ApplySettings();
            ShowSavedFlash();
        };
        _swClear.CheckedChanged += (_, _) =>
        {
            _settings.AutoClearBuffer = _swClear.Checked;
            _settings.Save();
            UpdateLimitEnabled();
            ShowSavedFlash();
        };
        _swNotify.CheckedChanged += (_, _) =>
        {
            _settings.ShowNotifications = _swNotify.Checked;
            _settings.Save();
            ShowSavedFlash();
        };
        _swLogo.CheckedChanged += (_, _) =>
        {
            _settings.ShowStartupLogo = _swLogo.Checked;
            _settings.Save();
            ShowSavedFlash();
        };
        _swSound.CheckedChanged += (_, _) =>
        {
            bool was = _settings.StartupSound;
            _settings.StartupSound = _swSound.Checked;
            _settings.Save();
            ShowSavedFlash();
            if (!was && _swSound.Checked)
                PlayStartupSound();
        };

        card.Add(_swStartMin, 2);
        card.Add(_swHideCapture, 2);
        card.Add(_swClear, 2);

        _stepperLimit.Minimum = 0;
        _stepperLimit.Maximum = 50;
        _stepperLimit.Increment = 1;
        _stepperLimit.Width = 130;
        _stepperLimit.SetValueSilent(Math.Clamp(_settings.ShowLimit, 0, 50));
        _stepperLimit.ValueChanged += (_, _) =>
        {
            _settings.ShowLimit = _stepperLimit.Value;
            _settings.Save();
            ShowSavedFlash();
        };
        _tt.SetToolTip(_stepperLimit, Loc.T("Сколько показов до очистки снимка. 0 — без ограничения."));
        _rowLimit = new UiRow(Loc.T("Лимит показов"), _stepperLimit, 150);
        card.Add(_rowLimit);

        card.Add(Ui.Divider(), 12);

        card.Add(_swNotify, 2);
        card.Add(_swLogo, 2);
        card.Add(_swSound, 0);

        UpdateLimitEnabled();
        return section;
    }

    private static void StyleSwitch(UiSwitch sw, string text, bool value)
    {
        sw.Text = text;
        sw.Height = 34;
        sw.SetCheckedSilent(value);
    }

    private void UpdateLimitEnabled()
    {
        if (_rowLimit == null)
            return;
        _stepperLimit.Enabled = _swClear.Checked;
        _rowLimit.Enabled = _swClear.Checked;
        _rowLimit.Label.ForeColor = _swClear.Checked ? Theme.Dim : Theme.Faint;
    }

    // ----- подвал -----------------------------------------------------
    private Control BuildFooter()
    {
        var row = new Panel { Height = 44, BackColor = Theme.Bg, Margin = new Padding(0) };

        var reset = new UiButton
        {
            Text = Loc.T("Сбросить настройки"),
            Kind = UiKind.Danger,
            Width = 190,
            Height = 42,
        };
        reset.Click += (_, _) => ResetSettings();
        _tt.SetToolTip(reset, Loc.T("Вернуть все настройки и раскладку к значениям по умолчанию."));

        var close = new UiButton
        {
            Text = Loc.T("Свернуть в трей"),
            Kind = UiKind.Secondary,
            Width = 180,
            Height = 42,
            Font = Theme.FontBold,
        };
        close.Click += (_, _) => Hide();
        _tt.SetToolTip(close, Loc.T("Свернуть окно в трей (программа продолжит работать)."));

        row.Controls.Add(reset);
        row.Controls.Add(close);
        row.Resize += (_, _) =>
        {
            reset.SetBounds(0, 1, reset.Width, reset.Height);
            close.SetBounds(Math.Max(0, row.Width - close.Width), 1, close.Width, close.Height);
        };
        return row;
    }

    // ==================================================================
    // Поведение интерфейса
    // ==================================================================
    private void ResizeToContent()
    {
        try
        {
            if (_mainRoot == null)
                return;
            int content = _mainRoot.Height + 44;
            int maxH = (Screen.PrimaryScreen?.WorkingArea.Height ?? 1080) - 48;
            if (int.TryParse(Environment.GetEnvironmentVariable("DBDVIBEHUD_MAXH"), out int forcedH) && forcedH > 0)
                maxH = forcedH;
            int target = Math.Clamp(content, 480, Math.Max(480, maxH));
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

    private void InitSavedFlash()
    {
        _savedFlashTimer.Interval = 25;
        _savedFlashTimer.Tick += (_, _) =>
        {
            if (!_savedFlashVisible)
                return;
            _savedFlashFrames++;
            float t = _savedFlashFrames / 40f;
            if (t >= 1f)
            {
                _savedFlashVisible = false;
                _savedFlash.Visible = false;
                _savedFlashTimer.Stop();
                RelayoutMain();
                return;
            }
            int alpha = (int)(255 * (1f - t * t));
            _savedFlash.ForeColor = Color.FromArgb(alpha, Theme.Ok);
        };
    }

    private void ShowSavedFlash()
    {
        if (_savedFlash.Parent == null)
            return;
        _savedFlash.Text = Loc.T("Изменения сохранены");
        _savedFlash.ForeColor = Theme.Ok;
        _savedFlash.Visible = true;
        RelayoutMain();
        _savedFlashFrames = 0;
        _savedFlashVisible = true;
        _savedFlashTimer.Stop();
        _savedFlashTimer.Start();
    }

    private bool IsGameMode =>
        !string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);

    private void SetCaptureMode(string mode)
    {
        if (string.Equals(_settings.CaptureMode, mode, StringComparison.OrdinalIgnoreCase))
        {
            UpdateCaptureModeUi();
            return;
        }
        _settings.CaptureMode = mode;
        SaveAndApply();
        UpdateCaptureModeUi();
        RefreshStatus();
    }

    /// <summary>Показывает поля, относящиеся к выбранному способу захвата.</summary>
    private void UpdateCaptureModeUi()
    {
        bool auto = IsAutoCapture;

        if (_segMode != null && _segMode.Count == 2)
            _segMode.SetSelectedSilent(auto ? 0 : 1);

        if (_rowCaptureKey != null)
            _rowCaptureKey.Visible = !auto;
        if (_rowMenuKey != null)
            _rowMenuKey.Visible = auto;
        if (_rowDelay != null)
            _rowDelay.Visible = auto;

        RefreshStatus();
        if (IsHandleCreated)
            BeginInvoke(new Action(ResizeToContent));
    }

    private void SetHotkeyMode(string mode)
    {
        if (string.Equals(_settings.HotkeyMode, mode, StringComparison.OrdinalIgnoreCase))
        {
            UpdateKeyModeHint();
            return;
        }
        _settings.HotkeyMode = mode;
        _settings.Save();
        ApplyHotkeyMode();
        UpdateKeyModeHint();
        ShowSavedFlash();
    }

    private void UpdateKeyModeHint()
    {
        if (_keyModeHint == null)
            return;

        if (_segKeys != null && _segKeys.Count == 2)
            _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);

        string show = ShowKeyText();
        string cap = CaptureKeyText();
        _keyModeHint.Text = IsGameMode
            ? Loc.F(
                "Клавиши работают только в окне Dead by Daylight, в других программах {0} и {1} остаются свободными.",
                show, cap)
            : Loc.F(
                "Клавиши работают в любой программе и могут конфликтовать с другими приложениями. Сейчас: {0} и {1}.",
                show, cap);
    }

    private void RefreshKeyRegistrationTexts() => UpdateKeyModeHint();

    private void OnCaptureComboChanged(string combo)
    {
        _settings.HotkeyCapture = combo;
        SaveAndApply();
        RefreshKeyRegistrationTexts();
        RefreshStatus();
    }

    private void OnShowComboChanged(string combo)
    {
        _settings.HotkeyShow = combo;
        SaveAndApply();
        RefreshKeyRegistrationTexts();
        RefreshStatus();
    }

    private void OnMenuComboChanged(string combo)
    {
        _settings.MenuKey = combo;
        SaveAndApply();
        RefreshStatus();
    }

    private void OnLanguageSelected(string lang)
    {
        if (string.Equals(lang, _settings.Language, StringComparison.OrdinalIgnoreCase))
            return;
        _settings.Language = lang;
        Loc.Lang = lang;
        _settings.Save();
        ApplySettings();
        RebuildMainUi();
        ShowSavedFlash();
    }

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
        _settings.ShowLimit = 0;
        _settings.ZoneModePreference = 0;
        _settings.Opacity = 1f;
        _settings.Scale = 1f;
        _settings.ShowDurationMs = 5000;
        _settings.ActiveLayout = LayoutProfiles.BaseName;

        var baseLayout = LayoutProfiles.Load(LayoutProfiles.BaseName);
        if (baseLayout != null)
            _settings.Layout = baseLayout;
        else
        {
            _settings.Layout = new LayoutSettings();
            _settings.Layout.Normalize();
        }

        _settings.Opacity = _settings.Layout.EffectiveOpacity;
        _settings.ShowDurationMs = _settings.Layout.EffectiveShowDurationMs;

        _autoCaptureTimer.Interval = Math.Clamp(_settings.AutoCaptureDelayMs, 150, 1500);

        _settings.Save();
        ApplySettings();
        RebuildMainUi();
    }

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
        ShowFromTray();
        _hotKeys.UnregisterAll();
        try
        {
            using var form = new LayoutEditorForm(_settings, ApplySettings, PlayPreview);
            form.ShowDialog(this);

            // Редактор мог сменить режим областей — подтягиваем значение,
            // чтобы главный экран и профиль показывали одно и то же.
            if (_segZones is { IsDisposed: false } && _segZones.Count > 0)
                _segZones.SetSelectedSilent(Math.Clamp(_settings.Layout.ZoneMode, 0, 1) == _segZones.SelectedIndex
                    ? _segZones.SelectedIndex
                    : Math.Clamp(_settings.Layout.ZoneMode, 0, 1));
            UpdateZoneHint();
        }
        finally
        {
            ApplyHotkeyMode();
            RefreshStatus();
        }
    }

    private void ApplySettings()
    {
        _overlay.SetHideFromCapture(_settings.HideFromCapture);
        if (_settings.ShowDurationMs > 0)
            _showTimeout.Interval = _settings.ShowDurationMs;
        else
            _showTimeout.Stop();

        FillTrayMenu();
        ApplyHotkeyMode();
    }

    // ==================================================================
    // Ресурсы и системные вызовы
    // ==================================================================
    /// <summary>Читаемый текст хоткея («F4», «Ctrl + Shift + F2»).</summary>
    private static string KeyText(string combo) =>
        string.IsNullOrWhiteSpace(combo) ? "" : " " + combo.Trim().ToUpperInvariant();

    /// <summary>Широкая прямоугольная шапка (logo_wide); при отсутствии — квадратный логотип.</summary>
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

    /// <summary>Иконка трея и окна — встроенный app.ico.</summary>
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private const int WM_SETICON = 0x0080;
    private const int GCLP_HICONSM = -34;
    private const int GCLP_HICON = -14;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetClassLongPtr", CharSet = CharSet.Auto)]
    private static extern IntPtr GetClassLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtr", CharSet = CharSet.Auto)]
    private static extern IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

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
            _statusTimer.Dispose();
            _savedFlashTimer.Dispose();
            _autoClearTimer.Dispose();
            _autoCaptureTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
