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
    private readonly UiInfo _infoZones = new();
    private readonly UiInfo _infoKeys = new();
    private readonly UiInfo _infoMode = new();
    private readonly UiInfo _infoLimit = new();
    private UiSegmented _segLang = new();
    private UiSegmented _segZones = new();

    private readonly UiSwitch _swStartMin = new();
    private readonly UiSwitch _swHideCapture = new();
    private readonly UiSwitch _swClear = new();
    private readonly UiSwitch _swNotify = new();
    private readonly UiSwitch _swLogo = new();
    private readonly UiSwitch _swSound = new();

    private readonly UiStepper _stepperDelay = new();
    private readonly UiStepper _stepperLimit = new();

    private UiRow? _rowCaptureKey;
    private UiRow? _rowDelay;
    private Panel? _rowLimit;

    private Label _statusText = new();
    private Label _statusDot = new();
    /// <summary>Описание текущего режима работы под логотипом (обновляется по биндам)</summary>
    private Label _introText = new();
    /// <summary>Зарезервированная высота описания (одинаковая для обоих способов захвата), чтобы переключение Зажатие/Ручной не меняло раскладку.</summary>
    private int _introReservedH = 0;

    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 800 };

    private Bitmap? _wideLogo;
    private Panel? _mainScrollHost;
    private Control? _mainRoot;

    /// <summary>Y-координата «под блоком Захват» для всплывающей надписи «Изменения сохранены».</summary>
    private int _captureAnchorY = 120;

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

        // «Изменения сохранены» — поверх ВСЕГО окна (после scroll-панели, т.е. выше по z-order).
        // Позиция — по центру окна, вертикально сразу НАД блоком «Захват» (первая карточка).
        _savedFlash.AutoSize = true;
        _savedFlash.Font = Theme.SmallBold;
        _savedFlash.BackColor = Color.Transparent;
        _savedFlash.ForeColor = Theme.Ok;
        _savedFlash.Visible = false;
        Controls.Add(_savedFlash);
        Controls.SetChildIndex(_savedFlash, 0);

        _savedFlash.BringToFront();

        host.Width = Math.Max(320, scroll.ClientSize.Width);
        RelayoutMain();

        _statusTimer.Tick -= OnStatusTick;
        _statusTimer.Tick += OnStatusTick;
        _statusTimer.Start();
        RefreshStatus();
        UpdateCaptureModeUi();
        if (_segKeys != null && _segKeys.Count == 2)
            _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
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
            const int padTop = 12;
            const int padBottom = 4;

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

            // Всплывающая надпись «Изменения сохранены» — над блоком «Захват»
            // (вторая секция в стеке, первая — шапка), поверх всего окна.
            _captureAnchorY = _stack.Count > 1 ? _stack[1].Top : y;

            _mainHost.Height = y + padBottom;
            if (_mainScrollHost != null)
                _mainScrollHost.AutoScrollMinSize = new Size(0, _mainHost.Height);

            // НЕ подгоняем высоту окна под контент тут: это создаёт порочный круг
            // (баннер меняет высоту от ширины → контент меняется → снова ресайз),
            // из-за которого окно «дышит» и дёргается при перетаскивании.
            // Размер окна задаётся один раз в ResizeToContent по запросу, а не при каждой
            // перестройке; лишний контент уходит в скролл.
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
        // Логотип — самостоятельная широкая шапка на всю ширину окна. Рисуем вручную
        // (не PictureBox): так широкий логотип не вжимается в высокий бокс и не «съезжает».
        var banner = new Panel { BackColor = Theme.Bg, Margin = new Padding(0) };
        Rectangle _siteRect = Rectangle.Empty;
        void FitBanner()
        {
            if (_wideLogo == null || _wideLogo.Width <= 0 || banner.Width <= 0)
                return;
            // Лого рисуется на всю ширину баннера, поэтому высота баннера — строго
            // пропорциональная полной ширине (без сжатия по высоте, иначе картинка
            // сузится и перестанет занимать всю ширину).
            double aspect = (double)_wideLogo.Height / _wideLogo.Width;
            int h = Math.Max(40, (int)Math.Round(banner.Width * aspect));
            if (banner.Height != h)
                banner.Height = h;
        }
        void OpenSite()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://dbdvibe.com") { UseShellExecute = true }); }
            catch { }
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
            double imgAspect = (double)_wideLogo.Height / _wideLogo.Width;
            int imgW = Math.Max(40, banner.Width);
            int imgH = (int)Math.Round(imgW * imgAspect);
            // Во всю ширину, а лишнюю высоту (если баннер ниже пропорции) отрезаем из
            // центра исходника, чтобы лого занимало ровно всю ширину без сужения.
            var dest = new RectangleF(0, 1, imgW, Math.Max(1, banner.Height - 2));
            var src = _wideLogo.Width > 0 && _wideLogo.Height > 0
                ? new RectangleF(0, (float)(_wideLogo.Height - Math.Min(_wideLogo.Height, dest.Height * _wideLogo.Width / dest.Width)) / 2f,
                    _wideLogo.Width, Math.Min(_wideLogo.Height, dest.Height * _wideLogo.Width / dest.Width))
                : RectangleF.Empty;
            g.DrawImage(_wideLogo, dest, src, GraphicsUnit.Pixel);

            // Лозунг и сайт — поверх лого, по центру ВНИЗУ баннера. Порядок снизу вверх:
            // СНАЧАЛА лозунг (в самом низу), ПОВЕРХ — плашка сайта (по запросу
            // «лозунг и сайт поменяй местами»: раньше сайт был ниже, лозунг выше).
            var sloganText = Loc.T("Твоя игра. Твой экран. Твой вайб.");
            const int pillH = 22;
            const int pillBottom = 4;
            int sloganY = banner.Height - 15 - pillBottom;   // лозунг — прижат к низу
            int siteY = sloganY - pillH - 4;                 // сайт — над лозунгом

            // Лозунг в самом низу, с чёрной тенью, чтобы читался на любом лого.
            var sloganRect = new Rectangle(0, sloganY, banner.Width, 15);
            var shadowColor = Color.FromArgb(200, 0, 0, 0);
            TextRenderer.DrawText(g, sloganText, Theme.Small,
                new Rectangle(sloganRect.X, sloganRect.Y + 1, sloganRect.Width, sloganRect.Height),
                shadowColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, sloganText, Theme.Small,
                new Rectangle(sloganRect.X, sloganRect.Y - 1, sloganRect.Width, sloganRect.Height),
                shadowColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, sloganText, Theme.Small,
                new Rectangle(sloganRect.X - 1, sloganRect.Y, sloganRect.Width, sloganRect.Height),
                shadowColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, sloganText, Theme.Small,
                new Rectangle(sloganRect.X + 1, sloganRect.Y, sloganRect.Width, sloganRect.Height),
                shadowColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, sloganText, Theme.Small,
                sloganRect,
                Theme.Alpha(Color.White, 235),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // Плашка сайта — заметная и отдельная от лозунга: высотой 22, с запасом под клик.
            var siteText = "dbdvibe.com";
            const int pillPadX = 14;
            var siteW = TextRenderer.MeasureText(siteText, Theme.SmallBold).Width + pillPadX * 2 + 12;
            int siteX = (banner.Width - siteW) / 2;
            _siteRect = new Rectangle(siteX, siteY, siteW, pillH);
            using (var bg = new SolidBrush(Theme.Alpha(Theme.Accent, 215)))
            using (var path = Theme.Round(new RectangleF(_siteRect.X, _siteRect.Y, _siteRect.Width, _siteRect.Height), pillH / 2f))
                g.FillPath(bg, path);
            TextRenderer.DrawText(g, siteText, Theme.SmallBold,
                _siteRect,
                Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        banner.MouseClick += (_, e) =>
        {
            if (_siteRect.Contains(e.Location))
                OpenSite();
        };
        banner.Cursor = Cursors.Hand;

        _introText = new Label
        {
            AutoSize = false,
            AutoEllipsis = false,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        UpdateIntroText();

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
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        var status = new Panel { Height = 32, BackColor = Theme.Bg };

        header.Controls.Add(banner);
        header.Controls.Add(_introText);
        header.Controls.Add(status);
        status.Controls.Add(_statusDot);
        status.Controls.Add(_statusText);
        status.Controls.Add(_segLang);
        // «Изменения сохранены» НЕ добавляем в строку статуса: надпись живёт на верхнем
        // контейнере формы поверх всего (см. BuildMainUi и ShowSavedFlash).

        void LayoutHeader()
        {
            int w = Math.Max(160, header.Width);
            FitBanner();
            banner.SetBounds(0, 0, w, banner.Height);
            int iy = banner.Bottom + 4;
            // Высота описания — фиксированная (резерв обоих вариантов), чтобы
            // переключение способа захвата не меняло высоту шапки и окно не пересобиралось.
            int introH = _introReservedH > 0 ? _introReservedH : Math.Max(Theme.Font.Height, Theme.Small.Height + 2);
            _introText.Height = introH;
            _introText.SetBounds(0, iy, w, introH);
            int sy = _introText.Bottom + 4;
            status.SetBounds(0, sy, w, status.Height);
            header.Height = sy + status.Height;

            int right = Math.Max(0, status.Width - _segLang.Width);
            _segLang.SetBounds(right, (status.Height - _segLang.Height) / 2, _segLang.Width, _segLang.Height);
            int textW = Math.Max(0, right - Theme.Sp4 - 18);
            _statusText.SetBounds(18, 0, textW, status.Height);
            _statusDot.Location = new Point(1, Math.Max(0, (status.Height - _statusDot.Height) / 2));
        }

        banner.Resize += (_, _) => FitBanner();
        banner.HandleCreated += (_, _) => FitBanner();
        header.Resize += (_, _) => LayoutHeader();
        header.Layout += (_, _) => LayoutHeader();
        LayoutHeader();

        return header;
    }

    /// <summary>
    /// Актуальное описание режима работы под логотипом. Все клавиши берутся из единого
    /// источника активных биндов (_binds) — при смене клавиш/способа текст обновляется.
    /// Высота пересчитывается в LayoutHeader по фактической ширине шапки.
    /// </summary>
    private void UpdateIntroText()
    {
        if (_introText == null || _introText.IsDisposed)
            return;
        string show = _binds.Show;
        string auto = Loc.F("Без инжектов: в игре откройте таблицу счёта и удерживайте {0} — снимок снимется сам. {1} покажет перки, предметы и имена сверху экрана.",
            _binds.Menu, show);
        string manual = Loc.F("Без инжектов: в игре откройте таблицу счёта (Tab) и нажмите {0} — программа вырежет перки, предметы и имена. {1} покажет их сверху экрана.",
            _binds.Capture, show);

        int w = Math.Max(160, _mainRoot != null ? _mainRoot.Width - 16 : 200);
        var sz = TextRenderer.MeasureText(_introText.Text, Theme.Small, new Size(w, 0), TextFormatFlags.WordBreak);
        foreach (var t in (string[])[auto, manual])
        {
            var ts = TextRenderer.MeasureText(t, Theme.Small, new Size(w, 0), TextFormatFlags.WordBreak);
            if (ts.Height > sz.Height)
                sz = ts;
        }
        // Резервируем максимальную высоту обоих вариантов: так переключение способа не
        // меняет высоту шапки и не перерисовывает всё окно.
        _introReservedH = Math.Max(Theme.Font.Height, sz.Height + 2);

        _introText.Text = _binds.IsAutoCapture ? auto : manual;
        // Не вызываем RelayoutMain: высота уже зарезервирована и не меняется.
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

        // Режим областей — отдельной группой вверху: способ разметки областей
        // идёт раньше способа захвата и регистрации клавиш (по запросу пользователя).
        _segZones = new UiSegmented { Width = 240, Height = 34 };
        _segZones.SetItems(Loc.T("Панели"), Loc.T("Фигуры"));
        _segZones.SetSelectedSilent(Math.Clamp(_settings.Layout.ZoneMode, 0, 1));
        _segZones.SelectionChanged += (_, _) => SetZoneModeFromMain(_segZones.SelectedIndex);
        _infoZones.Info = Loc.T("Форма — как раскладывается снимок таблицы на экране.\n\n" +
                          "• Панели: область выживших автоматически режется на отдельные панели игроков — " +
                          "по одной панели на каждого игрока (Пользователь, Игрок 2–4). Подходит, когда " +
                          "в игре обычный счёт с 4 строками. \n\n" +
                          "• Фигуры: вы сами рисуете области в координаторе (ромб, круг, шестиугольник, " +
                          "квадрат, прямоугольник). Каждая фигура независимо режет свой кроп и показывает " +
                          "его на своём месте. Подходит для нестандартных разрешений, стримов и любых " +
                          "произвольных областей.\n\n" +
                          "Переключение сохраняется в конфиг и применяется сразу при захвате.");
        _tt.SetToolTip(_infoZones, _infoZones.Info);
        card.Add(new UiRow(Loc.T("Форма"), Fields.WithInfo(_segZones, _infoZones), 120, gap: 2));

        // Регистрация клавиш — сразу под «Режимом»: способ разметки областей и регистрация
        // клавиш логически идут рядом.
        _segKeys = new UiSegmented { Width = 240, Height = 34 };
        _segKeys.SetItems(Loc.T("Только в игре"), Loc.T("Глобальная"));
        _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
        _segKeys.SelectionChanged += (_, _) => SetHotkeyMode(_segKeys.SelectedIndex == 1 ? "global" : "game");
        _infoKeys.Info = Loc.T("Регистрация — как программа ловит ваши клавиши.\n\n" +
                          "• Только в игре: низкоуровневый крючок Windows срабатывает, только когда активно " +
                          "окно Dead by Daylight. В других программах клавиши остаются свободными — нет конфликтов.\n\n" +
                          "• Глобальная: клавиши регистрируются системно (RegisterHotKey) и работают в любом " +
                          "приложении, даже вне игры. Возможны конфликты, если та же комбинация занята другой программой.\n\n" +
                          "Совет: если клавиша «занята» другой программой — переключитесь на «Только в игре» " +
                          "или смените комбинацию.");
        _tt.SetToolTip(_infoKeys, _infoKeys.Info);
        card.Add(new UiRow(Loc.T("Регистрация"), Fields.WithInfo(_segKeys, _infoKeys), 120, gap: 2));

        // Способ захвата — такой же по размеру и с такой же кнопкой «?», как остальные переключатели.
        _segMode = new UiSegmented { Width = 240, Height = 34 };
        _segMode.SetItems(Loc.T("Зажатие"), Loc.T("Ручной"));
        _segMode.SetSelectedSilent(IsAutoCapture ? 0 : 1);
        _segMode.SelectionChanged += (_, _) => SetCaptureMode(_segMode.SelectedIndex == 0 ? "auto" : "manual");
        _infoMode.Info = Loc.T("Способ — как снимается снимок таблицы.\n\n" +
                          "• Зажатие: в игре откройте таблицу счёта и удерживайте клавишу меню (по умолчанию Tab) " +
                          "заданное время (150–1500 мс) — снимок снимется сам, как только таблица отрисовалась. " +
                          "Отпустили раньше — ничего не снимется. Удобно, не нужно тянуться до отдельной клавиши.\n\n" +
                          "• Ручной: в игре откройте таблицу (Tab) и нажмите клавишу снимка — программа вырежет " +
                          "панели. Максимальный контроль над моментом снятия.\n\n" +
                          "В обоих способах клавиша «Показ» показывает запомненный снимок сверху экрана.");
        _tt.SetToolTip(_infoMode, _infoMode.Info);
        card.Add(new UiRow(Loc.T("Способ"), Fields.WithInfo(_segMode, _infoMode), 120, gap: 2));

        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);
        _hotkeyMenu.SetCombo(_settings.MenuKey);
        _hotkeyCapture.Height = 26;
        _hotkeyShow.Height = 26;
        _hotkeyMenu.Height = 26;
        _hotkeyCapture.Width = 150;
        _hotkeyShow.Width = 150;
        _hotkeyMenu.Width = 150;

        _hotkeyCapture.OnComboChanged -= OnCaptureComboChanged;
        _hotkeyShow.OnComboChanged -= OnShowComboChanged;
        _hotkeyMenu.OnComboChanged -= OnMenuComboChanged;
        _hotkeyCapture.OnComboChanged += OnCaptureComboChanged;
        _hotkeyShow.OnComboChanged += OnShowComboChanged;
        _hotkeyMenu.OnComboChanged += OnMenuComboChanged;

        _tt.SetToolTip(_hotkeyCapture, Loc.T("Хоткей захвата: откройте Tab в игре и нажмите эту клавишу."));
        _tt.SetToolTip(_hotkeyShow, Loc.T("Хоткей показа: показать запомненный снимок сверху экрана."));
        _tt.SetToolTip(_hotkeyMenu, Loc.T("Клавиша меню в игре: при её удержании снимок снимается сам (по умолчанию Tab)."));

        _hotkeyCapture.Width = 150;
        _hotkeyShow.Width = 150;
        _hotkeyMenu.Width = 150;

        // Два фиксированных ряда-пары. Ничего не скрывается: при «Зажатии» активны меню
        // и задержка, при «Ручном» — снимок и показ. Ряд всегда один и тот же по составу,
        // поэтому переключение Способа не меняет высоту карточки (ни перерендера, ни
        // пустого резерва).

        _stepperDelay.Minimum = 150;
        _stepperDelay.Maximum = 1500;
        _stepperDelay.Increment = 50;
        _stepperDelay.Suffix = Loc.T("мс");
        _stepperDelay.Width = 150;
        _stepperDelay.Height = 26;
        _stepperDelay.SetValueSilent(Math.Clamp(_settings.AutoCaptureDelayMs, 150, 1500));
        _stepperDelay.ValueChanged += (_, _) =>
        {
            _settings.AutoCaptureDelayMs = _stepperDelay.Value;
            _autoCaptureTimer.Interval = Math.Clamp(_stepperDelay.Value, 150, 1500);
            SaveAndApply();
        };
        _tt.SetToolTip(_stepperDelay, Loc.T("Сколько держать клавишу меню, чтобы снимок снялся (150–1500 мс)."));

        _rowCaptureKey = new UiRow(Loc.T(""), Fields.Pair(Loc.T("Клавиша снимка"), _hotkeyCapture,
            Loc.T("Клавиша показа"), _hotkeyShow, 14), 120, stretch: false, gap: 2);

        _rowDelay = new UiRow(Loc.T(""), Fields.Pair(Loc.T("Клавиша меню"), _hotkeyMenu,
            Loc.T("Задержка"), _stepperDelay, 14), 120, stretch: false, gap: 6);

        card.Add(_rowCaptureKey);
        card.Add(_rowDelay);

        card.Add(Ui.Divider(), 14);

        var open = new UiButton
        {
            Text = Loc.T("Открыть координатор  →"),
            Kind = UiKind.Primary,
            Dock = DockStyle.Top,
            Height = 36,
            Font = Theme.FontBold,
        };
        open.Click += (_, _) => OpenLayoutEditor();
        _tt.SetToolTip(open, Loc.T("Редактор раскладки: области вырезки, перки, подношения, анимации."));
        card.Add(open, 0);

        return section;
    }

    // ----- секция «Поведение» -----------------------------------------
    /// <summary>Переключает режим областей с главного экрана и сохраняет выбор в профиле и конфиге.</summary>
    private void SetZoneModeFromMain(int mode)
    {
        mode = Math.Clamp(mode, 0, 1);
        if (_settings.Layout.ZoneMode == mode && _settings.ZoneModePreference == mode)
        {
            if (_segZones != null)
                _segZones.SetSelectedSilent(mode);
            return;
        }

        _settings.Layout.ZoneMode = mode;
        _settings.ZoneModePreference = mode;
        _settings.Save();
        if (_segZones != null)
            _segZones.SetSelectedSilent(mode);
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
        _stepperLimit.Height = 26;
        _stepperLimit.SetValueSilent(Math.Clamp(_settings.ShowLimit, 0, 50));
        _stepperLimit.ValueChanged += (_, _) =>
        {
            _settings.ShowLimit = _stepperLimit.Value;
            _settings.Save();
            ShowSavedFlash();
        };
        _tt.SetToolTip(_stepperLimit, Loc.T("Сколько показов до очистки снимка. 0 — без лимита. Помимо этого — самочистка через 20 минут после захвата."));
        _infoLimit.Info = Loc.T("Очистка снимка после показа.\n\n" +
                          "• 0 — без лимита: снимок можно показывать сколько угодно раз.\n" +
                          "• N — снимок очистится после N показов.\n" +
                          "Дополнительно снимок автоматически очищается через 20 минут после захвата.");
        _tt.SetToolTip(_infoLimit, _infoLimit.Info);
        // Ряд в одну строку (высота как у переключателей): заголовок + кнопка «?» слева,
        // числовое поле у правой границы карточки (там же, где правые края тумблеров).
        // Подробности про 0/20 минут — во всплывающей подсказке по «?».
        _rowLimit = new Panel { BackColor = Theme.Card, Height = 28, Margin = new Padding(0, 0, 0, Theme.Gap) };
        var limitLabel = new Label
        {
            Text = Loc.T("Очищать после показов"),
            AutoSize = false,
            Height = 28,
            ForeColor = Theme.Dim,
            Font = Theme.Font,
            BackColor = Theme.Card,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        const int limitFieldW = 130;
        _stepperLimit.Width = limitFieldW;
        _rowLimit.Controls.Add(limitLabel);
        _rowLimit.Controls.Add(_infoLimit);
        _rowLimit.Controls.Add(_stepperLimit);
        _rowLimit.Resize += (_, _) =>
        {
            int labelW = Math.Max(50, _rowLimit.Width - limitFieldW - 8 - _infoLimit.Width - 6);
            limitLabel.SetBounds(0, 0, labelW, 28);
            _infoLimit.SetBounds(labelW + 6, (28 - _infoLimit.Height) / 2, _infoLimit.Width, _infoLimit.Height);
            _stepperLimit.SetBounds(Math.Max(0, _rowLimit.Width - limitFieldW - 5), (28 - _stepperLimit.Height) / 2, limitFieldW, _stepperLimit.Height);
        };
        _rowLimit.Resize += (_, _) => _rowLimit.PerformLayout();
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
        sw.Height = 28;
        sw.SetCheckedSilent(value);
    }

    private void UpdateLimitEnabled()
    {
        if (_rowLimit == null)
            return;
        bool on = _swClear.Checked;
        _stepperLimit.Enabled = on;
        // Ряд «Лимит показов» показываем только когда очистка включена — иначе под
        // переключателем болтается лишняя толстая строка с непонятной функцией.
        if (_rowLimit.Visible != on)
        {
            _rowLimit.Visible = on;
            RelayoutMain();
            // Включение «Очищать» добавляет строку лимита: контент растёт выше окна,
            // появлялся вертикальный скроллбар. Подгоняем окно под новый контент.
            ResizeToContent();
        }
    }

    // ----- подвал -----------------------------------------------------
    private Control BuildFooter()
    {
        var row = new Panel { Height = 40, BackColor = Theme.Bg, Margin = new Padding(0) };

        var reset = new UiButton
        {
            Text = Loc.T("Сбросить настройки"),
            Kind = UiKind.Danger,
            Width = 190,
            Height = 38,
        };
        reset.Click += (_, _) => ResetSettings();
        _tt.SetToolTip(reset, Loc.T("Вернуть все настройки и раскладку к значениям по умолчанию."));

        var close = new UiButton
        {
            Text = Loc.T("Свернуть в трей"),
            Kind = UiKind.Secondary,
            Width = 180,
            Height = 38,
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
            // Контент + запас: границы окна и (если добавится) вертикальный скроллбар съедают
            // несколько пикселей от ClientSize. Без запаса контент оказывался на 1–4 px выше окна
            // и WinForms показывал ненужный скроллбар (probe: _mainRoot.Height=938, ClientSize=935).
            int content = _mainRoot.Height + 4 + 24;
            // Вписываем окно в рабочую область экрана: на HD (768) и FullHD (1080) — целиком.
            int maxH = (Screen.PrimaryScreen?.WorkingArea.Height ?? 1080) - 40;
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
        _savedFlash.AutoSize = true;
        // ВАЖНО: после прошлого затухания ForeColor оставался alpha≈0 — надпись была не видна.
        // Всегда сбрасываем цвет в непрозрачный перед показом.
        _savedFlash.ForeColor = Theme.Ok;
        // Надпись живёт на ВЕРХНЕМ контейнере формы (поверх скролл-панели). Позиция —
        // горизонтально по центру окна, вертикально — сразу над блоком «Захват».
        int areaW = Math.Max(1, _savedFlash.Parent.ClientSize.Width);
        int fx = Math.Max(0, (areaW - _savedFlash.Width) / 2);
        int fy = Math.Max(4, Math.Min(ClientSize.Height - _savedFlash.Height - 12,
            _captureAnchorY - _savedFlash.Height - 8));
        _savedFlash.Location = new Point(fx, fy);
        _savedFlash.BringToFront();
        _savedFlash.Visible = true;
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

    /// <summary>Подсвечивает поля клавиш по текущей комбинации «Способ × Регистрация»:
    /// активны ровно те бинды, которые реально работают (см. таблицу в ApplyHotkeyMode).
    /// Оба ряда всегда видны — переключение не меняет высоту карточки (без перерендера).</summary>
    private void UpdateCaptureModeUi()
    {
        bool auto = IsAutoCapture;
        bool global = string.Equals(_settings.HotkeyMode, "global", StringComparison.OrdinalIgnoreCase);

        if (_segMode != null && _segMode.Count == 2)
            _segMode.SetSelectedSilent(auto ? 0 : 1);

        // Какие клавиши задействованы:
        //  • Клавиша снимка — только в «Ручном» (в «Зажатии» снимок делает удержание меню).
        //  • Клавиша показа — всегда (в любом способе и при любой регистрации).
        //  • Клавиша меню — только в «Зажатии» И только при регистрации «Только в игре»:
        //    удержание одиночной клавиши (Tab) глобально перехватывать нельзя — RegisterHotKey
        //    её не берёт, а крючок без фильтра отнимал бы Tab у всех программ. При «Глобальной»
        //    поле меню гаснет (зажатие работает только в игре).
        bool captureActive = !auto;
        bool showActive = true;
        bool menuActive = auto && !global;

        _hotkeyCapture.Active = captureActive;
        _hotkeyShow.Active = showActive;
        _hotkeyMenu.Active = menuActive;

        _hotkeyCapture.Enabled = captureActive;
        _hotkeyShow.Enabled = showActive;
        _hotkeyMenu.Enabled = menuActive;
        _stepperDelay.Enabled = auto;

        RefreshStatus();
        UpdateIntroText();
        // Раскладка не меняется — окно не пересобираем и размер не подгоняем.
    }

    private void SetHotkeyMode(string mode)
    {
        if (string.Equals(_settings.HotkeyMode, mode, StringComparison.OrdinalIgnoreCase))
        {
            if (_segKeys != null && _segKeys.Count == 2)
                _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
            return;
        }
        _settings.HotkeyMode = mode;
        _settings.Save();
        ApplyHotkeyMode();
        UpdateCaptureModeUi();
        if (_segKeys != null && _segKeys.Count == 2)
            _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
        ShowSavedFlash();
    }

    private void OnCaptureComboChanged(string combo)
    {
        _settings.HotkeyCapture = combo;
        SaveAndApply();
        RefreshStatus();
        UpdateIntroText();
    }

    private void OnShowComboChanged(string combo)
    {
        _settings.HotkeyShow = combo;
        SaveAndApply();
        RefreshStatus();
        UpdateIntroText();
    }

    private void OnMenuComboChanged(string combo)
    {
        _settings.MenuKey = combo;
        SaveAndApply();
        RefreshStatus();
        UpdateIntroText();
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

    private bool _editorOpen;

    private void OpenLayoutEditor()
    {
        if (_editorOpen)
            return;
        _editorOpen = true;
        try
        {
            ShowFromTray();
            _hotKeys.UnregisterAll();
            using var form = new LayoutEditorForm(_settings, ApplySettings, PlayPreview);
            form.ShowDialog(this);

            // Редактор мог сменить режим областей — подтягиваем значение,
            // чтобы главный экран и профиль показывали одно и то же.
            if (_segZones is { IsDisposed: false } && _segZones.Count > 0)
                _segZones.SetSelectedSilent(Math.Clamp(_settings.Layout.ZoneMode, 0, 1) == _segZones.SelectedIndex
                    ? _segZones.SelectedIndex
                    : Math.Clamp(_settings.Layout.ZoneMode, 0, 1));
        }
        finally
        {
            _editorOpen = false;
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

