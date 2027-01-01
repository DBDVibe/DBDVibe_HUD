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
    /// <summary>Выбор профиля раскладки на главном экране (синхронизирован с координатором).</summary>
    private WheelBox? _profileCombo;
    /// <summary>Квадратная красная кнопка «воспроизвести» справа от списка профилей.</summary>
    private UiButton? _btnProfilePlay;
    private bool _profileSyncing;
    private readonly UiInfo _infoZones = new();
    private readonly UiInfo _infoKeys = new();
    private readonly UiInfo _infoMode = new();
    private readonly UiInfo _infoLimit = new();
    /// <summary>Красные треугольники «поле заблокировано» рядом с клавишами снимка и меню:
    /// появляются, только когда поле действительно недоступно в текущем режиме.</summary>
    private readonly UiInfo _warnCapture = new() { Kind = UiInfoKind.Warning };
    private readonly UiInfo _warnMenu = new() { Kind = UiInfoKind.Warning };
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
    private readonly UiStepper _stepperMinutes = new();

    private UiRow? _rowCaptureKey;
    private UiRow? _rowDelay;
    private Panel? _rowLimit;

    private Label _statusText = new();
    private string _statusLine = "";
    private Label _statusDot = new();
    /// <summary>Описание текущего режима работы под логотипом (обновляется по биндам)</summary>
    private Label _introText = new();
    /// <summary>Зарезервированная высота описания (одинаковая для обоих способов захвата), чтобы переключение Зажатие/Ручной не меняло раскладку.</summary>
    private int _introReservedH = 0;
    /// <summary>Кэш замера высоты описания по ширине: TextRenderer.MeasureText зовётся
    /// из LayoutHeader на каждом проходе ресайза — без кэша это заметная часть работы.</summary>
    private int _introMeasureW = -1;
    private int _introMeasureH;
    private int _introMeasureStamp;

    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 800 };

    private Bitmap? _wideLogo;
    private Panel? _mainScrollRoot;
    private Panel? _mainScrollHost;
    private VScrollBar? _mainVScroll;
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
        // Собственный вертикальный скроллбара вместо AutoScroll: AutoScroll-панель WinForms
        // при ресайзе оставляла «призрачную» горизонтальную полосу (DisplayRectangle по
        // ширине не пересчитывался). Без AutoScroll горизонтальной полосы нет в принципе.
        var scrollRoot = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
        };
        var scroll = new Panel
        {
            Location = new Point(0, 0),
            AutoScroll = false,
            BackColor = Theme.Bg,
        };
        var vbar = new VScrollBar
        {
            Width = SystemInformation.VerticalScrollBarWidth,
            Visible = false,
            BackColor = Theme.Bg,
        };
        vbar.Scroll += (_, _) =>
        {
            if (_mainHost != null)
                _mainHost.Top = -vbar.Value;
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
        scrollRoot.Controls.Add(scroll);
        scrollRoot.Controls.Add(vbar);
        scrollRoot.Resize += (_, _) =>
        {
            LayoutScrollViewport();
            int w = EffectiveHostWidth();
            if (host.Width != w)
                host.Width = w;
            RequestRelayout();
        };

        Controls.Add(scrollRoot);
        _mainScrollRoot = scrollRoot;
        _mainScrollHost = scroll;
        _mainVScroll = vbar;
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

        LayoutScrollViewport();
        host.Width = EffectiveHostWidth();
        RelayoutMain();
        HookMainMouseWheel(scrollRoot);
        MouseWheel -= OnMainMouseWheel;
        MouseWheel += OnMainMouseWheel;

        _statusTimer.Tick -= OnStatusTick;
        _statusTimer.Tick += OnStatusTick;
        _statusTimer.Start();
        RefreshStatus();
        UpdateCaptureModeUi();
        if (_segKeys != null && _segKeys.Count == 2)
            _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
    }

    /// <summary>Раскладывает область прокрутки и сам вертикальный скроллбар внутри корня.</summary>
    private void LayoutScrollViewport()
    {
        if (_mainScrollRoot == null || _mainScrollHost == null || _mainVScroll == null)
            return;
        int rootW = _mainScrollRoot.ClientSize.Width;
        int rootH = _mainScrollRoot.ClientSize.Height;
        int barW = _mainVScroll.Visible ? _mainVScroll.Width : 0;
        var sb = new Rectangle(0, 0, Math.Max(1, rootW - barW), rootH);
        if (_mainScrollHost.Bounds != sb)
            _mainScrollHost.Bounds = sb;
        if (_mainVScroll.Visible)
            _mainVScroll.SetBounds(Math.Max(0, rootW - barW), 0, barW, rootH);
    }

    /// <summary>Прокрутка колесом мыши по любому элементу главного экрана (скроллбар свой).</summary>
    private void HookMainMouseWheel(Control control)
    {
        control.MouseWheel += OnMainMouseWheel;
        foreach (Control child in control.Controls)
            HookMainMouseWheel(child);
    }

    private void OnMainMouseWheel(object? sender, MouseEventArgs e)
    {
        if (_mainVScroll == null || !_mainVScroll.Visible || _mainHost == null)
            return;
        if (sender is WheelBox or UiStepper)
            return;
        int max = Math.Max(0, _mainVScroll.Maximum - _mainVScroll.LargeChange + 1);
        int step = Math.Sign(e.Delta) * Math.Max(40, _mainVScroll.LargeChange / 4);
        int value = Math.Clamp(_mainVScroll.Value - step, 0, max);
        _mainVScroll.Value = value;
        _mainHost.Top = -value;
    }

    // ----- адаптивная сетка -------------------------------------------
    /// <summary>Минимальная ширина клиентской области для двухколоночной сетки.</summary>
    private const int WideMinWidth = 1030;
    /// <summary>Боковые поля страницы (одинаковые у всех секций и сетки): слева это
    /// видимый отступ, справа он же — минус постоянный резерв под скроллбар
    /// (host = ClientSize.Width - sbw) — визуально поля слева и справа равны.</summary>
    private const int PagePadX = 22;
    /// <summary>Зазор между колонками сетки.</summary>
    private const int GridGap = Theme.Sp4;
    /// <summary>Максимальная высота баннера-шапки: шире окно — картинка вписывается по высоте.</summary>
    private const int BannerMaxH = 240;

    /// <summary>Широкая сетка включается по ширине клиентской области окна (а не контента —
    /// иначе появившийся скроллбар менял бы ширину и переключал раскладку туда-обратно).</summary>
    private bool IsWideLayout => ClientSize.Width >= WideMinWidth;

    /// <summary>Ширина host-а = клиентская ширина окна минус ПОСТОЯННЫЙ резерв под
    /// вертикальный скроллбар (17 px), даже когда скроллбара нет. Иначе его появление
    /// сужало контент на 17 px → баннер (пропорционален ширине) и переносы меняли высоту
    /// контента → на каждом пикселе ресайза скроллбар мигал (V↔без V), а содержимое и
    /// правая сторона прыгали на 17 px. С резервом ширина контента от скроллбара не
    /// зависит, высота стабильна — переход «скроллбар появился» происходит один раз.</summary>
    private int PreferredHostWidth => Math.Max(320, ClientSize.Width - SystemInformation.VerticalScrollBarWidth);

    /// <summary>Фактическая ширина host-а: не больше видимой области скролл-панели.
    /// При системных полосах прокрутки иного размера (тема/масштаб) host не должен
    /// выходить за ClientSize панели — иначе WinForms включает горизонтальную полосу.</summary>
    private int EffectiveHostWidth()
    {
        int w = PreferredHostWidth;
        if (_mainScrollHost != null && _mainScrollHost.ClientSize.Width > 0)
            w = Math.Min(w, _mainScrollHost.ClientSize.Width);
        return Math.Max(320, w);
    }

    private bool _relayoutScheduled;

    /// <summary>Отложенная раскладка из обработчика Resize: при перетаскивании границы
    /// окна WM_SIZE приходит десятки раз в секунду. Синхронный полный перерасчёт
    /// (~25–50 мс) на каждом сообщении задерживает сам цикл изменения размера — граница
    /// и правый край окна двигаются рывками. Ставим раскладку в очередь сообщений:
    /// за время до её выполнения приходит серия WM_SIZE, и раскладка выполняется один
    /// раз на актуальный размер.</summary>
    private void RequestRelayout()
    {
        if (_mainHost == null)
            return;
        if (_relayoutGuard)
        {
            _resizeQueued = true;
            return;
        }
        if (_relayoutScheduled)
            return;
        if (!IsHandleCreated)
        {
            RelayoutMain();
            return;
        }
        _relayoutScheduled = true;
        try
        {
            BeginInvoke(new Action(() =>
            {
                _relayoutScheduled = false;
                RelayoutMain();
            }));
        }
        catch (ObjectDisposedException)
        {
            _relayoutScheduled = false;
        }
        catch (InvalidOperationException)
        {
            // handle уже уничтожен (закрытие окна) — раскладка не нужна
            _relayoutScheduled = false;
        }
    }

    /// <summary>Раскладывает секции: узкое окно — одна колонка, широкое — сетка из двух колонок.</summary>
    private void RelayoutMain()
    {
        if (_mainHost == null)
            return;
        // Реентерабельный вызов (например, SizeChanged от расстановки контролов,
        // которую делает сам RelayoutMain) НЕ теряем, а ставим в очередь: раньше такой
        // вызов отбрасывался, host.Width менялся без пересчёта — AutoScrollMinSize/
        // DisplayRectangle оставались старыми и вылезал «призрачный» H-скроллбар.
        if (_relayoutGuard)
        {
            _resizeQueued = true;
            return;
        }

        // Повторный проход выполняется ЦИКЛОМ, а не рекурсией: раньше хвост
        // `_resizeQueued → RelayoutMain()` после снятия guard-а запускал вложенный
        // вызов, а тот снова ставил в очередь — при «дребезжащей» высоте (скроллбар
        // меняет ширину → баннер меняет высоту → скроллбар появляется/исчезает)
        // получали бесконечную рекурсию и зависание UI-потока (достигало 80+ кадров
        // RelayoutMain на стеке — приложение «не отвечает», WM_ENTERSIZEMOVE не выходит).
        // Теперь: проходы идут в цикле и ограничены; если состояние раскладки повторяется
        // (ширина host + видимость скроллбаров + высота контента), цикл останавливается —
        // дальше «болтание» скроллбара ничего не меняет, крутиться нет смысла.
        const int maxPasses = 8;
        int passes = 0;
        var seen = new HashSet<string>();
        do
        {
            _resizeQueued = false;
            passes++;
            LayoutMainPass();
            string sig = LayoutStateSignature();
            if (!seen.Add(sig))
                break;
        }
        while (_resizeQueued && passes < maxPasses);

        _resizeQueued = false;
    }

    /// <summary>Подпись состояния раскладки: если она повторяется на следующем проходе,
    /// раскладка вошла в цикл (скроллбар мигает туда-обратно) — пора остановиться.</summary>
    private string LayoutStateSignature()
    {
        int w = _mainHost?.Width ?? 0;
        int h = _mainHost?.Height ?? 0;
        int flags = _mainVScroll?.Visible == true ? 1 : 0;
        int vw = _mainScrollHost?.ClientSize.Width ?? 0;
        int vh = _mainScrollHost?.ClientSize.Height ?? 0;
        return $"{w}x{h}|{flags}|{vw}x{vh}";
    }

    /// <summary>Обновляет собственный вертикальный скроллбар под высоту контента.
    /// Горизонтального скролла нет: не-скроллируемая панель не может показать полосу по ширине.</summary>
    private void UpdateMainScroll()
    {
        if (_mainScrollRoot == null || _mainScrollHost == null || _mainVScroll == null || _mainHost == null)
            return;
        int rootH = Math.Max(1, _mainScrollRoot.ClientSize.Height);
        int contentH = _mainHost.Height;
        bool need = contentH > rootH;
        if (_mainVScroll.Visible != need)
        {
            _mainVScroll.Visible = need;
            LayoutScrollViewport();
        }
        if (need)
        {
            int max = Math.Max(0, contentH - rootH);
            _mainVScroll.Minimum = 0;
            _mainVScroll.Maximum = Math.Max(0, contentH - 1);
            _mainVScroll.LargeChange = rootH;
            _mainVScroll.SmallChange = 40;
            if (_mainVScroll.Value > max)
                _mainVScroll.Value = max;
            int top = -_mainVScroll.Value;
            if (_mainHost.Top != top)
                _mainHost.Top = top;
        }
        else
        {
            if (_mainVScroll.Value != 0)
                _mainVScroll.Value = 0;
            if (_mainHost.Top != 0)
                _mainHost.Top = 0;
        }
    }

    /// <summary>Один проход раскладки секций (вызывается только из RelayoutMain).</summary>
    private void LayoutMainPass()
    {
        _relayoutGuard = true;
        var host = _mainHost!;
        var scroll = _mainScrollHost;
        // Батчим перерасчёт: без SuspendLayout каждая установка Width/Top у секций
        // запускает собственный layout-проход (двойная работа на каждом шаге ресайза).
        host.SuspendLayout();
        scroll?.SuspendLayout();
        try
        {
            const int padTop = 12;
            const int padBottom = 4;

            // Ширина контента — от клиентской ширины окна минус постоянный резерв под
            // скроллбар (см. PreferredHostWidth): от видимости скроллбара не зависит.
            int hostW = EffectiveHostWidth();
            if (host.Width != hostW)
                host.Width = hostW;

            int width = Math.Max(280, Math.Min(ClientSize.Width - PagePadX * 2, host.Width - 5));
            int y = padTop;

            if (IsWideLayout && _stack.Count >= 4)
            {
                // Широкая сетка (как на сайте): шапка во всю ширину, затем две равные
                // колонки — «Захват» и «Поведение», подвал под ними. Вертикальный ритм
                // плотнее, чтобы сетка целиком влезала в рабочую область 1280×720.
                y = 8;
                var header = _stack[0];
                var capture = _stack[1];
                var behavior = _stack[2];
                var footer = _stack[3];

                if (header.Visible)
                {
                    header.SetBounds(PagePadX, y, width, header.Height);
                    y += header.Height + Theme.Sp3;
                }

                int colW = (width - GridGap) / 2;
                int rowTop = y;
                if (capture.Visible)
                    capture.SetBounds(PagePadX, rowTop, colW, capture.Height);
                if (behavior.Visible)
                    behavior.SetBounds(PagePadX + colW + GridGap, rowTop, colW, behavior.Height);

                int colH = 0;
                if (capture.Visible)
                    colH = Math.Max(colH, capture.Height);
                if (behavior.Visible)
                    colH = Math.Max(colH, behavior.Height);
                y = rowTop + colH + Theme.Sp1;

                if (footer.Visible)
                {
                    footer.SetBounds(PagePadX, y, width, footer.Height);
                    y += footer.Height;
                }

                _captureAnchorY = capture.Top;
            }
            else
            {
                foreach (var control in _stack)
                {
                    if (!control.Visible)
                        continue;
                    if (control is Label { AutoSize: true })
                        control.Location = new Point(PagePadX, y);
                    else
                        control.SetBounds(PagePadX, y, width, control.Height);
                    y += control.Height + control.Margin.Bottom;
                }

                // Всплывающая надпись «Изменения сохранены» — над блоком «Захват»
                // (вторая секция в стеке, первая — шапка), поверх всего окна.
                _captureAnchorY = _stack.Count > 1 ? _stack[1].Top : y;
            }

            host.Height = y + padBottom;
            UpdateMainScroll();

            // НЕ подгоняем высоту окна под контент тут: это создаёт порочный круг
            // (баннер меняет высоту от ширины → контент меняется → снова ресайз),
            // из-за которого окно «дышит» и дёргается при перетаскивании.
            // Размер окна задаётся один раз в ResizeToContent по запросу, а не при каждой
            // перестройке; лишний контент уходит в скролл.
        }
        finally
        {
            host.ResumeLayout(false);
            scroll?.ResumeLayout(true);
            _relayoutGuard = false;
        }
    }
    // ----- шапка ------------------------------------------------------
    // Логотип — самостоятельная шапка на всю ширину (не внутри карточки),
    // под ним лозунг и сайт, затем строка статуса и переключатель языка.
    private Control BuildHeader()
    {
        var header = new BufferedPanel { BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Theme.Sp4) };

        _wideLogo ??= LoadWideLogo();
        // Логотип — самостоятельная широкая шапка на всю ширину окна. Рисуем вручную
        // (не PictureBox): так широкий логотип не вжимается в высокий бокс и не «съезжает».
        var banner = new BufferedPanel { BackColor = Theme.Bg, Margin = new Padding(0) };
        Rectangle _siteRect = Rectangle.Empty;
        void FitBanner()
        {
            if (_wideLogo == null || _wideLogo.Width <= 0 || banner.Width <= 0)
                return;
            // Высота баннера пропорциональна ширине, но ограничена сверху: на средней
            // ширине (около 960) пропорциональный баннер раздувался до 400 px и съедал
            // половину окна. Свыше капа картинка вписывается по высоте (contain) и
            // центрируется; на обычной узкой ширине (520) всё как раньше.
            double aspect = (double)_wideLogo.Height / _wideLogo.Width;
            int h = Math.Clamp((int)Math.Round(banner.Width * aspect), 40, BannerMaxH);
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
            int maxH = Math.Max(1, banner.Height - 2);
            int imgH = (int)Math.Round(banner.Width * imgAspect);
            int imgW = banner.Width;
            if (imgH > maxH)
            {
                // Баннер упёрся в потолок высоты: вписываем картинку по высоте и
                // центрируем по горизонтали (contain), а не режем лого.
                imgH = maxH;
                imgW = Math.Max(1, (int)Math.Round(imgH / imgAspect));
            }
            int imgX = (banner.Width - imgW) / 2;
            var dest = new RectangleF(imgX, 1, imgW, imgH);
            var src = new RectangleF(0, 0, _wideLogo.Width, _wideLogo.Height);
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
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            Text = "",
        };
        // Строка статуса всегда в одну строку: длинный текст на узком окне обрезается
        // многоточием, а не переносится и не вылезает за высоту строки.
        _statusText.Paint += (_, pe) =>
        {
            var g = pe.Graphics;
            using (var b = new SolidBrush(Theme.Bg))
                g.FillRectangle(b, _statusText.ClientRectangle);
            TextRenderer.DrawText(g, _statusLine, _statusText.Font, _statusText.ClientRectangle,
                _statusText.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        var status = new BufferedPanel { Height = 32, BackColor = Theme.Bg };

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
            bool wide = ClientSize.Width >= WideMinWidth;

            if (wide)
            {
                // Широкая шапка-«hero» (как на сайте): слева баннер по ширине первой колонки
                // (выровнен с колонкой «Захват»), справа — описание режима и строка статуса,
                // вертикально отцентрованные относительно баннера.
                _introText.TextAlign = ContentAlignment.MiddleLeft;
                int bannerW = Math.Max(240, (w - GridGap) / 2);
                banner.Width = bannerW;
                FitBanner();
                banner.SetBounds(0, 0, bannerW, banner.Height);

                int rightX = bannerW + GridGap;
                int rightW = Math.Max(160, w - rightX);
                int introH = MeasureIntroHeight(rightW);
                _introReservedH = introH;
                _introText.Height = introH;
                int blockH = introH + 4 + status.Height;
                int top = Math.Max(0, (banner.Height - blockH) / 2);
                _introText.SetBounds(rightX, top, rightW, introH);
                status.SetBounds(rightX, top + introH + 4, rightW, status.Height);
                header.Height = Math.Max(banner.Height, top + blockH);
            }
            else
            {
                _introText.TextAlign = ContentAlignment.MiddleCenter;
                FitBanner();
                banner.SetBounds(0, 0, w, banner.Height);
                int iy = banner.Bottom + 4;
                // Высота описания — фиксированная (резерв обоих вариантов), чтобы
                // переключение способа захвата не меняло высоту шапки и окно не пересобиралось.
                int introH = MeasureIntroHeight(w);
                _introReservedH = introH;
                _introText.Height = introH;
                _introText.SetBounds(0, iy, w, introH);
                int sy = _introText.Bottom + 4;
                status.SetBounds(0, sy, w, status.Height);
                header.Height = sy + status.Height;
            }

            int right = Math.Max(0, status.Width - _segLang.Width);
            _segLang.SetBounds(right, (status.Height - _segLang.Height) / 2, _segLang.Width, _segLang.Height);
            int textW = Math.Max(0, right - Theme.Sp2 - 18);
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
        var (auto, manual) = IntroVariants();
        _introText.Text = _binds.IsAutoCapture ? auto : manual;
        _introMeasureStamp++;
        // Высота резервируется в LayoutHeader по фактической ширине шапки/колонки:
        // переключение способа не меняет высоту и окно не пересобирается.
    }

    /// <summary>Оба варианта описания режима (Зажатие/Ручной) — для замера резервной высоты.</summary>
    private (string Auto, string Manual) IntroVariants()
    {
        string show = _binds.Show;
        string auto = Loc.F("Без инжектов: в игре откройте таблицу счёта и удерживайте {0} — снимок снимется сам. {1} покажет перки, предметы и имена сверху экрана.",
            _binds.Menu, show);
        string manual = Loc.F("Без инжектов: в игре откройте таблицу счёта (Tab) и нажмите {0} — программа вырежет перки, предметы и имена. {1} покажет их сверху экрана.",
            _binds.Capture, show);
        return (auto, manual);
    }

    /// <summary>Высота описания: резерв под больший из двух вариантов при данной ширине.</summary>
    private int MeasureIntroHeight(int width)
    {
        int w = Math.Max(120, width);
        if (w == _introMeasureW && _introMeasureStamp == _introMeasureStampCache)
            return _introMeasureH;
        var (auto, manual) = IntroVariants();
        var sz = TextRenderer.MeasureText(auto, Theme.Small, new Size(w, 0), TextFormatFlags.WordBreak);
        var ts = TextRenderer.MeasureText(manual, Theme.Small, new Size(w, 0), TextFormatFlags.WordBreak);
        if (ts.Height > sz.Height)
            sz = ts;
        _introMeasureW = w;
        _introMeasureH = Math.Max(Theme.Font.Height, sz.Height + 2);
        _introMeasureStampCache = _introMeasureStamp;
        return _introMeasureH;
    }
    private int _introMeasureStampCache = -1;

    private void OnStatusTick(object? sender, EventArgs e) => RefreshStatus();

    private void RefreshStatus()
    {
        if (_statusText == null || _statusDot == null)
            return;

        bool ready = _hasSnapshot;
        _statusDot.ForeColor = ready ? Theme.Ok : Theme.Faint;
        _statusText.ForeColor = ready ? Theme.Text : Theme.Dim;
        _statusLine = ready
            ? Loc.F("Снимок сохранён — {0} покажет его поверх игры", ShowKeyText())
            : IsAutoCapture
                ? Loc.F("Снимка нет — в игре откройте таблицу и удерживайте {0}", MenuKeyText())
                : Loc.F("Снимка нет — в игре откройте таблицу и нажмите {0}", CaptureKeyText());
        _statusText.Invalidate();
    }

    // ----- секция «Захват» --------------------------------------------
    private Control BuildCaptureSection()
    {
        var section = Ui.Section(Loc.T("Захват"), out var card);

        // Профиль раскладки — можно выбрать прямо здесь; список и выбор синхронизированы
        // с координатором. Смена профиля загружает его раскладку и режим «Панели/Фигуры».
        _profileCombo = new WheelBox { Width = 240, Height = 34 };
        _tt.SetToolTip(_profileCombo, Loc.T("Профиль раскладки: выбор сразу загружает его зоны и форму «Панели/Фигуры»."));
        _profileCombo.SelectedIndexChanged += (_, _) => OnMainProfileChanged();

        // Квадратная красная кнопка «воспроизвести» справа от выбранного профиля.
        // Значок — тот же белый треугольник «▶», что и на кнопках «▶ Воспроизвести» в координаторе;
        // CenterGlyph центрирует его внутри кнопки по фактической метрике.
        _btnProfilePlay = new UiButton
        {
            Kind = UiKind.Primary,
            Width = 34,
            Height = 34,
            Padding = new Padding(0),
            Margin = new Padding(0),
            Text = "▶",
            Font = Theme.Font,
            CenterGlyph = true,
        };
        _tt.SetToolTip(_btnProfilePlay, Loc.T("Воспроизвести: показать панели по сохранённому снимку."));
        _btnProfilePlay.Click += (_, _) => PlayPreview();

        // Серая подпись «демо» справа от кнопки — как поясняющие подписи в других местах.
        var demoLabel = new Label
        {
            Text = Loc.T("демо"),
            AutoSize = false,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            BackColor = Theme.Card,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        int demoW = TextRenderer.MeasureText(demoLabel.Text, demoLabel.Font).Width + 2;
        const int profileComboW = 240;
        const int playGap = 6;
        var profileRowHost = new BufferedPanel
        {
            BackColor = Theme.Card,
            Height = 34,
            Width = profileComboW + playGap + 34 + 6 + demoW,
            Margin = new Padding(0),
        };
        void LayoutProfileRow()
        {
            _profileCombo.SetBounds(0, 0, profileComboW, _profileCombo.Height);
            _btnProfilePlay.SetBounds(profileComboW + playGap, 0, _btnProfilePlay.Width, _btnProfilePlay.Height);
            demoLabel.SetBounds(_btnProfilePlay.Right + 6, 0, demoW, profileRowHost.Height);
        }
        profileRowHost.Controls.Add(_profileCombo);
        profileRowHost.Controls.Add(_btnProfilePlay);
        profileRowHost.Controls.Add(demoLabel);
        profileRowHost.Resize += (_, _) => LayoutProfileRow();
        profileRowHost.Layout += (_, _) => LayoutProfileRow();
        LayoutProfileRow();
        card.Add(new UiRow(Loc.T("Профиль"), profileRowHost, 100, gap: 2));
        ReloadMainProfiles();

        // Режим областей — отдельной группой вверху: способ разметки областей
        // идёт раньше способа захвата и регистрации клавиш (по запросу пользователя).
        _segZones = new UiSegmented { Width = 240, Height = 34 };
        _segZones.SetItems(Loc.T("Панели"), Loc.T("Фигуры"));
        _segZones.SetSelectedSilent(Math.Clamp(_settings.Layout.ZoneMode, 0, 1));
        _segZones.SelectionChanged += (_, _) => SetZoneModeFromMain(_segZones.SelectedIndex);
        _infoZones.Info = Loc.T("Форма — как раскладывается снимок таблицы.\n\n" +
                          "• Панели: таблица режется на панели игроков.\n" +
                          "  Подходит для обычного счёта из 4 строк.\n" +
                          "• Фигуры: области рисуете сами — ромб, круг,\n" +
                          "  шестиугольник, квадрат, прямоугольник.\n" +
                          "  Каждая фигура показывает свой кроп на своём месте.\n\n" +
                          "Выбор сохраняется в профиль и применяется сразу.");
        _tt.SetToolTip(_infoZones, _infoZones.Info);
        card.Add(new UiRow(Loc.T("Форма"), Fields.WithInfo(_segZones, _infoZones), 100, gap: 2));

        // Регистрация клавиш — сразу под «Режимом»: способ разметки областей и регистрация
        // клавиш логически идут рядом.
        _segKeys = new UiSegmented { Width = 240, Height = 34 };
        _segKeys.SetItems(Loc.T("Только в игре"), Loc.T("Глобальная"));
        _segKeys.SetSelectedSilent(IsGameMode ? 0 : 1);
        _segKeys.SelectionChanged += (_, _) => SetHotkeyMode(_segKeys.SelectedIndex == 1 ? "global" : "game");
        _infoKeys.Info = Loc.T("Регистрация — как программа ловит ваши клавиши.\n\n" +
                          "• Только в игре: клавиши работают, только когда\n" +
                          "  открыто окно Dead by Daylight. В других\n" +
                          "  программах они свободны.\n" +
                          "• Глобальная: клавиши работают в любой программе,\n" +
                          "  даже вне игры. Возможны конфликты, если\n" +
                          "  комбинацию заняла другая программа.\n\n" +
                          "Совет: если клавиша занята — включите «Только в игре»\n" +
                          "или смените комбинацию.");
        _tt.SetToolTip(_infoKeys, _infoKeys.Info);
        card.Add(new UiRow(Loc.T("Регистрация"), Fields.WithInfo(_segKeys, _infoKeys), 100, gap: 2));

        // Способ захвата — такой же по размеру и с такой же кнопкой «?», как остальные переключатели.
        _segMode = new UiSegmented { Width = 240, Height = 34 };
        _segMode.SetItems(Loc.T("Зажатие"), Loc.T("Ручной"));
        _segMode.SetSelectedSilent(IsAutoCapture ? 0 : 1);
        _segMode.SelectionChanged += (_, _) => SetCaptureMode(_segMode.SelectedIndex == 0 ? "auto" : "manual");
        _infoMode.Info = Loc.T("Способ — как снимается снимок таблицы.\n\n" +
                          "• Зажатие: откройте таблицу счёта и держите\n" +
                          "  клавишу меню (по умолчанию Tab) заданное\n" +
                          "  время (150–1500 мс). Снимок снимется сам,\n" +
                          "  когда таблица отрисуется.\n" +
                          "  Отпустили раньше — снимка не будет.\n" +
                          "• Ручной: откройте таблицу и нажмите клавишу\n" +
                          "  снимка — программа вырежет панели.\n" +
                          "  Больше контроля над моментом снятия.\n\n" +
                          "В обоих способах клавиша показа показывает\n" +
                          "запомненный снимок сверху экрана.");
        _tt.SetToolTip(_infoMode, _infoMode.Info);
        card.Add(new UiRow(Loc.T("Способ"), Fields.WithInfo(_segMode, _infoMode), 100, gap: 2));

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

        // Треугольники «нельзя» — справа у заблокированных полей клавиш (видны только когда
        // поле действительно заблокировано; ширину ряда не меняют).
        _warnCapture.Visible = false;
        _warnMenu.Visible = false;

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

        var captureField = Fields.WithWarn(_hotkeyCapture, _warnCapture, 4);
        var menuField = Fields.WithWarn(_hotkeyMenu, _warnMenu, 4);

        _rowCaptureKey = new UiRow(Loc.T(""), Fields.Pair(Loc.T("Клавиша снимка"), captureField,
            Loc.T("Клавиша показа"), _hotkeyShow, 14), 100, stretch: false, gap: 2);

        _rowDelay = new UiRow(Loc.T(""), Fields.Pair(Loc.T("Клавиша меню"), menuField,
            Loc.T("Задержка"), _stepperDelay, 14), 100, stretch: false, gap: 6);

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
    /// <summary>Заполняет выпадающий список профилей на главном экране и выбирает активный.</summary>
    private void ReloadMainProfiles()
    {
        if (_profileCombo == null || _profileCombo.IsDisposed)
            return;
        _profileSyncing = true;
        try
        {
            _profileCombo.Items.Clear();
            var names = LayoutProfiles.List();
            foreach (var n in names)
                _profileCombo.Items.Add(n);
            int idx = names.IndexOf(_settings.ActiveLayout);
            _profileCombo.SelectedIndex = idx >= 0 ? idx : (names.Count > 0 ? 0 : -1);
        }
        finally
        {
            _profileSyncing = false;
        }
    }

    /// <summary>Профиль выбран на главном экране: загружаем его раскладку (вместе с режимом
    /// «Панели/Фигуры») и сохраняем активный профиль в конфиге.</summary>
    private void OnMainProfileChanged()
    {
        if (_profileSyncing || _profileCombo?.SelectedItem is not string name || string.IsNullOrWhiteSpace(name))
            return;
        if (string.Equals(name, _settings.ActiveLayout, StringComparison.OrdinalIgnoreCase))
            return;

        var layout = LayoutProfiles.Load(name);
        if (layout == null)
        {
            ReloadMainProfiles();
            return;
        }
        // Старый пустой профиль в «Фигурах» без зон — даём заготовку, чтобы он не был пустым.
        if (layout.EnsureFigureZone() && !LayoutProfiles.IsBase(name))
            LayoutProfiles.Save(name, layout.Clone());
        _settings.Layout = layout;
        _settings.Layout.Normalize();
        _settings.ActiveLayout = name;
        _settings.Opacity = _settings.Layout.Opacity;
        _settings.ShowDurationMs = _settings.Layout.ShowDurationMs;
        _settings.Save();
        // Время показа панели — часть профиля: обновляем таймер (как в ApplySettings).
        if (_settings.ShowDurationMs > 0)
            _showTimeout.Interval = _settings.ShowDurationMs;
        else
            _showTimeout.Stop();
        SyncZoneSegFromSettings();
        ShowSavedFlash();
    }

    /// <summary>Показывает в переключателе «Форма» режим активного профиля (без вызова обработчика).</summary>
    private void SyncZoneSegFromSettings()
    {
        if (_segZones is { IsDisposed: false } && _segZones.Count > 0)
            _segZones.SetSelectedSilent(Math.Clamp(_settings.Layout.ZoneMode, 0, 1));
    }

    /// <summary>Переключает режим областей с главного экрана. Режим — часть активного профиля:
    /// сразу пишем его в файл профиля, чтобы координатор и следующий запуск видели то же самое.
    /// В «Фигурах» без единой зоны «Фигур» создаём заготовку зоны — как координатор при
    /// переключении на «Фигуры»: иначе профиль пустой на холсте и при воспроизведении.</summary>
    private void SetZoneModeFromMain(int mode)
    {
        mode = Math.Clamp(mode, 0, 1);
        if (_settings.Layout.ZoneMode == mode)
        {
            SyncZoneSegFromSettings();
            return;
        }

        _settings.Layout.ZoneMode = mode;
        if (mode == 1 && _settings.Layout.EnsureFigureZone())
        {
            // Заготовка зоны — не только поле режима: сохраняем раскладку целиком,
            // чтобы зона пережила перезапуск и её видел координатор.
            if (!LayoutProfiles.IsBase(_settings.ActiveLayout))
                LayoutProfiles.Save(_settings.ActiveLayout, _settings.Layout.Clone());
        }
        else
        {
            LayoutProfiles.SaveZoneMode(_settings.ActiveLayout, mode);
        }
        _settings.Save();
        SyncZoneSegFromSettings();
        ShowSavedFlash();
    }

    /// <summary>Гарантирует, что у активного профиля в «Фигурах» есть зона (заготовка, как при
    /// переключении на «Фигуры»). Без неё показ/демо выводит пустоту и выглядит как поломка.
    /// Возвращает true, если зона добавлена (и сохранена в профиль).</summary>
    private bool EnsureFigureZone()
    {
        if (!_settings.Layout.EnsureFigureZone())
            return false;
        if (!LayoutProfiles.IsBase(_settings.ActiveLayout))
            LayoutProfiles.Save(_settings.ActiveLayout, _settings.Layout.Clone());
        _settings.Save();
        return true;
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
        _tt.SetToolTip(_swClear, Loc.T("Снимок очистится по лимиту показов и по таймеру (в минутах) ниже."));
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
            RestartAutoClearTimer();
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
        _stepperLimit.Height = 26;
        _stepperLimit.SetValueSilent(Math.Clamp(_settings.ShowLimit, 0, 50));
        _stepperLimit.ValueChanged += (_, _) =>
        {
            _settings.ShowLimit = _stepperLimit.Value;
            _settings.Save();
            ShowSavedFlash();
        };
        _tt.SetToolTip(_stepperLimit, Loc.T("Сколько раз показать снимок до очистки. 0 — без лимита."));

        _stepperMinutes.Minimum = 0;
        _stepperMinutes.Maximum = 240;
        _stepperMinutes.Increment = 5;
        _stepperMinutes.Height = 26;
        _stepperMinutes.Suffix = Loc.T("мин");
        _stepperMinutes.SetValueSilent(Math.Clamp(_settings.AutoClearMinutes, 0, 240));
        _stepperMinutes.ValueChanged += (_, _) =>
        {
            _settings.AutoClearMinutes = _stepperMinutes.Value;
            _settings.Save();
            RestartAutoClearTimer();
            ShowSavedFlash();
        };
        _tt.SetToolTip(_stepperMinutes, Loc.T("Через сколько минут после захвата очистить снимок. 0 — без таймера."));

        _infoLimit.Info = Loc.T("Очистка снимка при включённом переключателе\n" +
                          "«Очищать снимок после показа».\n\n" +
                          "• Показов — лимит показов:\n" +
                          "  0 — без лимита, N — очистка после N показов.\n" +
                          "• Таймер — очистка по времени, в минутах:\n" +
                          "  0 — без таймера, N — очистка через N минут\n" +
                          "  после захвата.\n\n" +
                          "Сразу после скрытия панели снимок тоже очищается.");
        _tt.SetToolTip(_infoLimit, _infoLimit.Info);

        Label RowLabel(string text) => new Label
        {
            Text = text,
            AutoSize = false,
            Height = 28,
            ForeColor = Theme.Dim,
            Font = Theme.Font,
            BackColor = Theme.Card,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };

        // Строка очистки в одну строку: «Показов [N]  Таймер [M мин] (?)».
        // Подписи — вплотную к своим полям, поля одной ширины; всё слева направо.
        _rowLimit = new BufferedPanel { BackColor = Theme.Card, Height = 28, Margin = new Padding(0, 0, 0, Theme.Gap) };
        var limitLabel = RowLabel(Loc.T("Показов"));
        var minutesLabel = RowLabel(Loc.T("Таймер"));
        const int fieldW = 112;
        _stepperLimit.Width = fieldW;
        _stepperMinutes.Width = fieldW;
        _rowLimit.Controls.Add(limitLabel);
        _rowLimit.Controls.Add(_stepperLimit);
        _rowLimit.Controls.Add(minutesLabel);
        _rowLimit.Controls.Add(_stepperMinutes);
        _rowLimit.Controls.Add(_infoLimit);
        _rowLimit.Resize += (_, _) =>
        {
            const int h = 28;
            int x = 0;
            int lLabelW = TextRenderer.MeasureText(limitLabel.Text, limitLabel.Font).Width + 2;
            limitLabel.SetBounds(x, 0, lLabelW, h);
            x += lLabelW + 4;
            _stepperLimit.SetBounds(x, (h - _stepperLimit.Height) / 2, fieldW, _stepperLimit.Height);
            x += fieldW + 12;
            int mLabelW = TextRenderer.MeasureText(minutesLabel.Text, minutesLabel.Font).Width + 2;
            minutesLabel.SetBounds(x, 0, mLabelW, h);
            x += mLabelW + 4;
            _stepperMinutes.SetBounds(x, (h - _stepperMinutes.Height) / 2, fieldW, _stepperMinutes.Height);
            x += fieldW + 4;
            _infoLimit.SetBounds(Math.Max(0, Math.Min(x, _rowLimit.Width - _infoLimit.Width)),
                (h - _infoLimit.Height) / 2, _infoLimit.Width, _infoLimit.Height);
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
        _stepperMinutes.Enabled = on;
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
        var row = new BufferedPanel { Height = 40, BackColor = Theme.Bg, Margin = new Padding(0) };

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
    /// <summary>Максимальная высота клиентской области окна: рабочая область ТОГО экрана,
    /// на котором окно (а не обязательно первичного) минус запас.</summary>
    private int AvailableMaxHeight()
    {
        var wa = Screen.FromControl(this).WorkingArea;
        int maxH = wa.Height - 40;
        if (int.TryParse(Environment.GetEnvironmentVariable("DBDVIBEHUD_MAXH"), out int forcedH) && forcedH > 0)
            maxH = forcedH;
        return maxH;
    }

    /// <summary>
    /// Адаптация под экран: если в одну колонку контент не влезает по высоте, а экран
    /// достаточно широкий — окно переводится в широкую двухколоночную сетку.
    /// </summary>
    private void FitLayoutToScreen()
    {
        try
        {
            if (_mainRoot == null || ClientSize.Width >= WideMinWidth)
                return;
            int maxH = AvailableMaxHeight();
            int content = _mainRoot.Height + 4 + 24;
            if (content <= maxH + 4)
                return; // влезает одной колонкой — оставляем узкое окно
            var wa = Screen.FromControl(this).WorkingArea;
            if (wa.Width - 40 < WideMinWidth)
                return; // экран слишком узкий даже для двух колонок
            ClientSize = new Size(WideMinWidth, ClientSize.Height);
            RelayoutMain();
        }
        catch (Exception)
        {
            // не критично
        }
    }

    private void ResizeToContent()
    {
        try
        {
            if (_mainRoot == null)
                return;
            // Контент + запас: границы окна и (если добавится) вертикальный скроллбар съедают
            // несколько пикселей от ClientSize. Без запаса контент оказывался на 1–4 px выше окна
            // и WinForms показывал ненужный скроллбар.
            int content = _mainRoot.Height + 4 + 24;
            // Вписываем окно в рабочую область экрана: на HD (768) и FullHD (1080) — целиком.
            int maxH = AvailableMaxHeight();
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
        // «Зажатие» несовместимо с «Глобальной»: удержание клавиши меню работает только в игре,
        // поэтому при выборе «Зажатия» регистрация сама переключается на «Только в игре».
        if (IsAutoCapture && !IsGameMode)
        {
            _settings.HotkeyMode = "game";
            if (_segKeys != null && _segKeys.Count == 2)
                _segKeys.SetSelectedSilent(0);
        }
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

        // Мышь записывается только при регистрации «Только в игре»: в «Глобальной» поле
        // принимает только клавиатуру (RegisterHotKey мышь не поддерживает).
        _hotkeyCapture.AllowMouse = !global;
        _hotkeyShow.AllowMouse = !global;
        _hotkeyMenu.AllowMouse = false;

        // Заблокированные поля: красная рамка (HotkeyBox рисует её при Active=false, за 7 с
        // растворяется) и эмодзи-предупреждение рядом с полем — по клику поясняет, почему нельзя.
        bool captureMouseInGlobal = captureActive && global && IsMouseCombo(_settings.HotkeyCapture);
        _warnCapture.Info = captureMouseInGlobal
            ? Loc.T("Клавиша снимка — мышь:\n" +
                    "она работает только при регистрации «Только в игре».\n\n" +
                    "Выберите «Только в игре» или назначьте клавишу\n" +
                    "клавиатуры — поле само примет только клавиатуру.")
            : Loc.T("Клавиша снимка недоступна:\n" +
                    "в способе «Зажатие» снимок делается сам —\n" +
                    "удержанием клавиши меню.\n\n" +
                    "Переключите «Способ» на «Ручной»,\n" +
                    "чтобы назначить клавишу снимка.");
        _warnCapture.Visible = !captureActive || captureMouseInGlobal;
        _warnMenu.Info = auto && global
            ? Loc.T("Клавиша меню недоступна:\n" +
                    "при регистрации «Глобальная» удержание клавиши\n" +
                    "невозможно — его нельзя перехватывать во всей\n" +
                    "системе, оно работает только в игре.\n\n" +
                    "Выберите «Только в игре» или способ «Ручной».")
            : Loc.T("Клавиша меню недоступна:\n" +
                    "она используется только в способе «Зажатие» —\n" +
                    "удержанием клавиши меню снимается снимок.\n\n" +
                    "Переключите «Способ» на «Зажатие»,\n" +
                    "чтобы её изменить.");
        _warnMenu.Visible = !menuActive;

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
        // «Глобальная» несовместима с «Зажатием»: удержание клавиши меню невозможно глобально,
        // поэтому при выборе «Глобальной» способ сам переключается на «Ручной».
        if (!IsGameMode && IsAutoCapture)
            _settings.CaptureMode = "manual";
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

        // Режим областей — часть профиля: сброс возвращает «Панели» (0) и в активном профиле.
        _settings.Layout.ZoneMode = 0;
        LayoutProfiles.SaveZoneMode(LayoutProfiles.BaseName, 0);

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

            // Редактор мог сменить профиль или режим областей — подтягиваем оба,
            // чтобы главный экран и профиль показывали одно и то же.
            ReloadMainProfiles();
            SyncZoneSegFromSettings();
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

