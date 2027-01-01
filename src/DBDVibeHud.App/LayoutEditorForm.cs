using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>
/// Редактор раскладки. Слева — снимок (по центру), справа — профили, области и список игроков.
/// Клик — выбрать объект; стрелки — сдвиг на 1 px (Shift — 10 px); угол — масштаб/размер.
/// Области («все выжившие», «подношение киллера») выделяются отдельными кнопками.
/// </summary>
public sealed class LayoutEditorForm : Form
{

    private const int SelNone = -1;
    private const int SelKiller = 4;
    private const int SelMy = 5;
    private const int SelSurvivorsZone = 6;
    private const int SelKillerZone = 7;
    private const int SelMyZone = 8;
    private const int SelMapZone = 9;
    private const int SelMap = 10;

    // ----- единая геометрическая сетка редактора ----------------------
    // Колонка контента 608 + поле 16 слева/справа + постоянный резерв 17 под
    // вертикальный скроллбар справа. Раньше панель была 640, скроллбар съедал 17 px
    // и край карточек (636/608) обрезался. Теперь контент всегда ровно ContentW.
    // Все ширины и отступы кратны шкале Theme.Sp1..Sp5.
    private const int SidePad = Theme.Sp4;
    private const int ContentW = 608;
    private const int ScrollBarReserve = 17;
    private const int SideWidth = ContentW + SidePad * 2 + ScrollBarReserve; // 657
    private const int CardPad = 14;
    private const int CardInner = ContentW - CardPad * 2;      // 580
    private const int FieldLabelW = 140;
    // Две равные колонки (секции «Захват | Вывод» и «Появление | Исчезание»):
    // 300 + зазор 8 + 300 = 608; внутренняя ширина карточки 272.
    private const int TwoColGap = 8;
    private const int HalfCardW = (ContentW - TwoColGap) / 2;  // 300
    private const int HalfCardInner = HalfCardW - CardPad * 2; // 272
    private const int HalfLabelW = 118;

    private static string SourcePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDVibeHud", "layout_source.png");

    // Слоты снимков хранятся отдельными файлами, чтобы переживать перезапуск:
    // slot1.png — базовый (вшитый по умолчанию), slot2/slot3 — по мере сохранения.
    private static string SlotPath(int idx) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDVibeHud", "slots", $"slot{idx + 1}.png");
    private static string SlotsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDVibeHud", "slots");

    private readonly AppSettings _settings;
    private readonly Action _apply;
    private readonly Action<string?>? _playPreview;

    // Снимки состояния профиля на момент загрузки/сохранения — для dirty-трекинга.
    private LayoutSettings _savedLayout;
    private bool _dirty;

    // Стек истории правок для Undo/Redo (Ctrl+Z / Ctrl+Shift+Z).
    private readonly List<LayoutSettings> _undoStack = new();
    private readonly List<LayoutSettings> _redoStack = new();

    private Bitmap? _image;
    private float _zoom = 1f;

    /// <summary>Подписи объектов на холсте: при малом масштабе (маленький холст) они
    /// сливаются в кашу, поэтому показываем только подпись выбранного объекта.</summary>
    private bool CanvasLabelsFit => _imgW * _zoom >= 1100f;
    private PointF _offset;
    private int _imgW, _imgH;
    // Поколение снимка: растёт при каждой замене _image; входит в ключ кэша кропов,
    // чтобы даже при совпадении размеров не отдавать вырезки со старого кадра.
    private int _imageGen;
    // Четыре слота снимков: индекс 0 — вшитый базовый (из ресурсов exe, нельзя перезаписать/удалить);
// 1–3 — пользовательские, каждый хранится файлом slots\slotN.png. Активный слот — в него
// пишут «Снять экран»/«Открыть PNG»; клик по кнопке показывает его снимок.
private readonly Bitmap?[] _slotImages = new Bitmap?[4];
private int _slotIndex;          // «Воспроизведение»: снимок, открытый в редакторе
private int _captureSlotIndex = -1; // «Захват»: источник содержимого областей при Play (-1 — как у воспроизведения)
private const int SlotCount = 4;
private readonly Button[] _slotButtons = new Button[SlotCount];
private readonly Button[] _captureButtons = new Button[SlotCount];

    private int _selection = SelNone;
    // Мультивыделение (Shift+клик): набор выбранных панелей игроков и подношений.
    // Зоны и области в мультивыбор не попадают. _selection — «активный» элемент набора.
    private readonly HashSet<int> _multiSel = new();
    private bool _showHelp;            // HELP-подсказка поверх картинки (слева сверху)
    private bool _showGrid;            // пиксельная сетка поверх снимка (для центровки)
    private int _zoneTarget = -1;      // SelSurvivorsZone / SelKillerZone при рисовании
    private bool _drawingZone;
    private bool _zoneMode;
    private int _dragMode;             // 1 = перемещение, 2 = масштаб/размер
    private bool _dragging;          // идёт перетаскивание: состояние для отмены берём один раз
    private bool _undoPushed;        // состояние для отмены уже зафиксировано
    private bool _undoPendingOnMouseUp; // запись сделана на клике-старте, убрать её, если движения не было
    private bool _gestureChanged;    // в текущем жесте мыши реально что-то изменилось (Touch с изменением)
    private Point _dragStart;
    private PointF _dragPosStart;
    private Rectangle _dragRectStart;
    private float _dragScaleStart;
    private bool _sync;
    // Повторный клик в ту же точку без движения — следующий слой под курсором.
    private Point _lastSelClick = new(-1, -1);
    private int _lastSelClickItem = SelNone;
    /// <summary>Объект, «захваченный» при зажатии (MouseDown) для перетаскивания; SelNone — нет.</summary>
    private int _pendingDragItem = SelNone;
    /// <summary>Объект, который реально тащится в данный момент (SelNone — нет). Отдельно от
    /// _selection: перенос всегда двигает именно его, даже если выбор меняется.</summary>
    private int _dragMoveItem = SelNone;
    /// <summary>Точка нажатия (для отличия клика от перетаскивания в MouseUp).</summary>
    private Point _mouseDownPoint;
    /// <summary>Стартовые позиции элементов набора при перетаскивании мультивыбора (item → CaptLeft/Top или X/Y).</summary>
    private readonly Dictionary<int, PointF> _multiDragStart = new();
    private Point _panStart;           // панорамирование камеры: точка зажатия по пустой области
    private PointF _offsetStartPan;    // _offset на момент начала панорамирования
    private bool _shiftDown;           // Shift зафиксирован в MouseDown (не зависит от отпускания в MouseUp)

    private readonly Panel _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 14, 20) };
    private readonly WheelBox _profileCombo = new();
    private readonly Button _btnZoneSurvivors = new NeonButton();
    private readonly Button _btnZoneKiller = new NeonButton();
    private readonly Button _btnZoneMy = new NeonButton();
    private readonly Button _btnZoneMap = new NeonButton();
    private Button? _btnZoneAuto;
    private Button? _btnZoneManual;
    private FlowLayoutPanel? _manualZonesPanel;
    /// <summary>Авто-блок (кнопки-зоны, чекбоксы «рамка», сетка объектов) — скрывается целиком в ручном режиме.</summary>
    private FlowLayoutPanel? _autoZoneBlock;
    /// <summary>Кнопка «+ Создать зону» (для теста и доступа).</summary>
    private Button? _btnAddManualZone;

    /// <summary>Кнопка «+ Создать ряд» (для теста и доступа).</summary>
    private Button? _btnAddRowZone;
    /// <summary>Сетка чекбоксов объектов (игроки/подношения/карта) — скрывается в ручном режиме.</summary>
    private TableLayoutPanel? _objectsGrid;
    /// <summary>Индекс первой ручной зоны (совпадает с MainForm.ManualBase).</summary>
    private const int ManualBase = 100;

    /// <summary>Индекс объекта «вывод» ручной зоны (кроп — ManualBase+i, вывод — ManualOutBase+i).
    /// Кроп и вывод — независимые выбираемые сущности: клик по кропу выделяет кроп,
    /// клик по панели вывода выделяет вывод.</summary>
    private const int ManualOutBase = 200;

    /// <summary>Радиус (px), в котором клик считается «повторным в ту же точку» — переключает
    /// слой под курсором. Больше 0, чтобы дрожание мыши не сбрасывало переключение.</summary>
    private const int RepeatClickRadius = 5;
    /// <summary>Кнопки «Выделить область…» авто-зон (скрываются в ручном режиме).</summary>
    private readonly Button[] _zoneButtons = new Button[4];
    /// <summary>Чекбоксы «рамка» авто-зон (скрываются в ручном режиме).</summary>
    private readonly CheckBox[] _zoneVisChecks = new CheckBox[4];
    private readonly CheckBox _killerShowCheck = new NeonCheckBox();
    private readonly CheckBox _myShowCheck = new NeonCheckBox();
    private readonly CheckBox _mapShowCheck = new NeonCheckBox();
    private readonly CheckBox[] _playerChecks = new CheckBox[4];
    private readonly WheelBox _animShow = new();
    private readonly WheelBox _animHide = new();
    private readonly WheelBox _slideCombo = new();
    private readonly WheelBox _hideSlideCombo = new();
    private readonly FlowLayoutPanel _extrasPanel = new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.TopDown, WrapContents = false,
        Margin = new Padding(0, 2, 0, 2), BackColor = Theme.Card,
    };
    private readonly FlowLayoutPanel _hideExtrasPanel = new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.TopDown, WrapContents = false,
        Margin = new Padding(0, 2, 0, 2), BackColor = Theme.Card,
    };
    // Рабочие списки дополнительных эффектов текущего выбора (ShowExtras/HideExtras).
    private readonly List<PanelEffect> _detailShowExtras = new();
    private readonly List<PanelEffect> _detailHideExtras = new();
    // Последний пересозданный состав эффектов — чтобы не пересобирать панель при простом переключении выбора.
    private readonly List<PanelEffect> _lastExtrasShown = new();
    private readonly List<PanelEffect> _lastExtrasHidden = new();
    // Контролы секции «Рамка» (подложка/обводка/скругление/тень/наложение).
    private readonly FrameUi _frameUi = new();
    // Снимок настроек объекта для «Копировать/Вставить» (не в буфер обмена, в память редактора).
    private PanelConfig? _copied; // null — ничего не скопировано
    // Отдельные буферы секций: позиция/масштаб, появление, исчезание.
    private (float X, float Y, float Scale, int OutW, int OutH)? _copiedPos;
    private (int AnimShow, int ShowDur, int ShowSpd, string SlideFrom, List<PanelEffect> Extras)? _copiedShow;
    private (int AnimHide, int HideDur, int HideSpd, string HideSlideFrom, List<PanelEffect> Extras)? _copiedHide;
    private FrameStyle? _copiedFrame;
    // Внутренний «лист»-буфер параметров захвата ручной зоны (X/Y/Ш/В/масштаб).
    // Копирование дополняет список; вставка применяет последний снимок и очищает лист.
    private readonly List<(float Left, float Top, float Width, float Height, float Scale)> _capClipboard = new();
    private readonly List<(float X, float Y, float Scale, int OutW, int OutH)> _outClipboard = new();
    private readonly FocusWheel _scaleBox = new();
    private readonly FocusWheel _scaleBoxManual = new();
    private readonly FocusWheel _posX = new();
    private readonly FocusWheel _posY = new();
    // Колонка «Захват» (для ручных зон): позиция/размер зоны захвата в px.
    private readonly FocusWheel _capX = new();
    private readonly FocusWheel _capY = new();
    private readonly FocusWheel _capW = new();
    private readonly FocusWheel _capH = new();
    // Масштаб зоны захвата (независим от масштаба вывода).
    private readonly FocusWheel _capScaleBox = new();
    // Колонка «Вывод» (для ручных зон): позиция/размер панели вывода в px.
    private readonly FocusWheel _outX = new();
    private readonly FocusWheel _outY = new();
    private readonly FocusWheel _outW = new();
    private readonly FocusWheel _outH = new();
    // Обычный блок «Позиция и масштаб» (для авто-объектов) — скрывается для ручных зон,
    // вместо него показывается _detailsGrid.
    private FlowLayoutPanel? _posFieldsPanel;
    // Две колонки «Захват | Вывод» (скрываются для объектов без захвата).
    private FlowLayoutPanel? _detailsGrid;
    private Label? _capTitleLabel;
    private Label? _outTitleLabel;
    // Две колонки «Появление | Исчезание».
    private FlowLayoutPanel? _animGrid;
    private Label? _animShowTitle;
    private Label? _animHideTitle;
    // Ряд маленьких кнопок-форм выбранной зоны (круг/ромб/шестиугольник/квадрат).
    private FlowLayoutPanel? _shapePickRow;
    private Dictionary<int, Button> _shapeButtons = new();
    private readonly FocusWheel _showDur = new();
    private readonly FocusWheel _showSpd = new();
    private readonly FocusWheel _hideDur = new();
    private readonly FocusWheel _hideSpd = new();
    private readonly Label _detailsTitle = new();
    private readonly Label _status = new();
    private readonly Label _killerInfo = new();
    private readonly Label _copiedInfo = new();
    private readonly ToolTip _tooltip = new();
    private readonly Button _btnPlay = new NeonButton();
    private readonly Button _btnSave = new NeonButton();
    /// <summary>Кнопка «Отмена» (откатить несохранённые правки). Гасится, когда правок нет.
    /// Заполняется в BuildProfileBar, поэтому не readonly.</summary>
    private Button _btnCancel = new NeonButton();
    private readonly Button _btnUndo = new NeonButton();
    private readonly Button _btnRedo = new NeonButton();
    private readonly FocusWheel _sizeW = new();
    private readonly FocusWheel _sizeH = new();
    private readonly UiSlider _opacity = new();
    private readonly Label _opacityValue = new();
    private readonly FocusWheel _duration = new();
    private readonly FocusWheel _sharpness = new();
    private readonly WheelBox _resampler = new();
    private readonly WheelBox _sharpMode = new();
    private Panel? _side; // правая панель с Autoscroll — для сохранения прокрутки при переключении выбора

    public LayoutEditorForm(AppSettings settings, Action apply, Action<string?>? playPreview = null)
    {
        _settings = settings;
        _apply = apply;
        _playPreview = playPreview;

        _settings.Layout.Normalize();
        // Режим областей («Панели»/«Фигуры») — часть профиля: он уже загружен вместе с
        // раскладкой активного профиля, отдельного глобального предпочтения больше нет.
        _savedLayout = _settings.Layout.Clone();

        Text = Loc.T("Координатор");
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        StartPosition = FormStartPosition.CenterScreen;
        // Окно подстраивается под рабочую область экрана: на ноутбуках (1366×768 и т.п.)
        // не вылезает за экран. Минимум — чтобы поместились холст и боковая панель.
        MinimumSize = new Size(1000, 600);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        int initW = Math.Min(1416, wa.Width);
        int initH = Math.Min(979, wa.Height);
        Size = new Size(Math.Max(MinimumSize.Width, initW), Math.Max(MinimumSize.Height, initH));

        Build();
        LoadStartupImage();
        // Открытый профиль в «Фигурах» без зон выглядит пустым — даём заготовку зоны
        // (как при переключении на «Фигуры») и сохраняем её в профиль.
        if (_settings.Layout.EnsureFigureZone())
        {
            if (!LayoutProfiles.IsBase(_settings.ActiveLayout))
                LayoutProfiles.Save(_settings.ActiveLayout, _settings.Layout.Clone());
            RebuildManualZonesPanel();
            _canvas.Invalidate();
        }
        // Инициализация UI может нормализовать значения — фиксируем их как сохранённые,
        // иначе редактор сразу считает профиль изменённым и спрашивает при закрытии.
        _savedLayout = _settings.Layout.Clone();
        _dirty = false;
        RefreshDirty(); // гасим «Сохранить» и «Отмена»: правок при открытии нет
    }

    private LayoutSettings L
    {
        get => _settings.Layout;
        set => _settings.Layout = value;
    }

    // ------------------------------------------------------------------ разметка

    /// <summary>Верхняя строка редактора: выбор профиля и действия с ним (как в макете).</summary>
    private Control BuildProfileBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            ColumnCount = 8,
            RowCount = 1,
            BackColor = Theme.Card,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0),
        };
        // Слева: фиксированная колонка профиля (276) и вплотную справа от него красная
        // «▶ Воспроизвести» (132). Затем растяжка и прижатые вправо кнопки профиля (5×108).
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 276));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++)
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        _profileCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _profileCombo.Dock = DockStyle.Fill;
        _profileCombo.BackColor = Theme.InputBg;
        _profileCombo.ForeColor = Theme.Text;
        _profileCombo.FlatStyle = FlatStyle.Flat;
        _profileCombo.Margin = new Padding(0, 0, 8, 0);
        _profileCombo.SelectedIndexChanged += (_, _) => OnProfileChanged();
        _profileCombo.DoubleClick += (_, _) => RenameProfile();
        bar.Controls.Add(_profileCombo, 0, 0);

        NeonButton Make(string text, EventHandler onClick, bool primary = false)
        {
            var b = new NeonButton
            {
                Text = text,
                Dock = DockStyle.Fill,
                BackColor = primary ? Theme.Accent : Theme.InputBg,
                ForeColor = primary ? Color.White : Theme.Text,
                Font = Theme.Small,
                Margin = new Padding(4, 0, 0, 0),
            };
            b.Click += onClick;
            return b;
        }

        // Предпросмотр анимации по снимку — вплотную справа от выбранного профиля, красная.
        var btnPlayTop = Make(Loc.T("▶ Воспроизвести"), (_, _) => PlayPreview(), primary: true);
        _tooltip.SetToolTip(btnPlayTop, Loc.T("Показать превью анимации объектов по снимку"));
        bar.Controls.Add(btnPlayTop, 1, 0);

        var btnNew = Make(Loc.T("Создать"), (_, _) => CreateNewProfile());
        _tooltip.SetToolTip(btnNew, Loc.T("Создать новый профиль раскладки"));
        bar.Controls.Add(btnNew, 3, 0);

        var btnRename = Make(Loc.T("Переименовать"), (_, _) => RenameProfile());
        _tooltip.SetToolTip(btnRename, Loc.T("Переименовать текущий профиль (или двойной клик по списку)"));
        bar.Controls.Add(btnRename, 4, 0);

        _btnSave.Text = Loc.T("Сохранить");
        _btnSave.Dock = DockStyle.Fill;
        _btnSave.AutoSize = false;
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.ForeColor = Color.White;
        _btnSave.Cursor = Cursors.Hand;
        _btnSave.Margin = new Padding(4, 0, 0, 0);
        _btnSave.Click += (_, _) => SaveProfile();
        _tooltip.SetToolTip(_btnSave, Loc.T("Сохранить изменения профиля"));
        bar.Controls.Add(_btnSave, 5, 0);

        var btnDelete = Make(Loc.T("Удалить"), (_, _) => DeleteProfile());
        _tooltip.SetToolTip(btnDelete, Loc.T("Удалить текущий профиль"));
        bar.Controls.Add(btnDelete, 6, 0);

        var btnCancel = Make(Loc.T("Отмена"), (_, _) => RevertProfileChanges());
        _tooltip.SetToolTip(btnCancel, Loc.T("Отменить несохранённые изменения"));
        bar.Controls.Add(btnCancel, 7, 0);
        _btnCancel = btnCancel;

        return bar;
    }
    private void Build()
    {
        var side = new Panel
        {
            Dock = DockStyle.Right,
            Width = SideWidth,
            BackColor = Theme.Bg,
            AutoScroll = true,
            Padding = new Padding(SidePad),
        };

        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            MaximumSize = new Size(ContentW, 0),
        };

        // Профиль — отдельной строкой сверху окна (см. BuildProfileBar).



        // Undo/Redo: две кнопки-стрелки (кроме Ctrl+Z / Ctrl+Shift+Z).
        var undoRow = new TableLayoutPanel { AutoSize = false, Width = ContentW, Height = 40, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, Theme.Sp3) };
        undoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        undoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        undoRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _btnUndo.Text = "↺ " + Loc.T("Отменить");
        _btnUndo.Dock = DockStyle.Fill;
        _btnUndo.Height = 34;
        _btnUndo.FlatStyle = FlatStyle.Flat;
        _btnUndo.FlatAppearance.BorderSize = 0;
        _btnUndo.UseVisualStyleBackColor = false;
        _btnUndo.BackColor = Theme.Card;
        _btnUndo.ForeColor = Theme.Text;
        _btnUndo.Cursor = Cursors.Hand;
        _btnUndo.Click += (_, _) => Undo();
        _tooltip.SetToolTip(_btnUndo, Loc.T("Отменить последнее действие (Ctrl+Z)"));
        undoRow.Controls.Add(_btnUndo, 0, 0);
        _btnRedo.Text = "↻ " + Loc.T("Вернуть");
        _btnRedo.Dock = DockStyle.Fill;
        _btnRedo.Height = 34;
        _btnRedo.FlatStyle = FlatStyle.Flat;
        _btnRedo.FlatAppearance.BorderSize = 0;
        _btnRedo.UseVisualStyleBackColor = false;
        _btnRedo.BackColor = Theme.Card;
        _btnRedo.ForeColor = Theme.Text;
        _btnRedo.Cursor = Cursors.Hand;
        _btnRedo.Click += (_, _) => Redo();
        _tooltip.SetToolTip(_btnRedo, Loc.T("Вернуть отменённое действие (Ctrl+Shift+Z)"));
        undoRow.Controls.Add(_btnRedo, 1, 0);
        stack.Controls.Add(undoRow);
        RefreshUndoButtons();
        RefreshDirty();

// Снимок.
        stack.Controls.Add(Section(Loc.T("Снимок")));
        stack.Controls.Add(NeonCard(BuildSnapshotRow()));

        // Режим областей — отдельная секция над объектами.
        stack.Controls.Add(Section(Loc.T("Режим областей")));
        stack.Controls.Add(NeonCard(BuildZoneModeSection()));

        // Отображение (прозрачность, длительность показа и кнопка воспроизведения) —
        // сразу под «Режимом областей».
        stack.Controls.Add(Section(Loc.T("Отображение")));
        stack.Controls.Add(NeonCard(BuildDisplaySection()));

        // Области + объекты — одна компактная секция (по 2 в ряд).
        stack.Controls.Add(Section(Loc.T("Области и объекты")));
        var zonesBox = BuildZonesAndObjects();
        stack.Controls.Add(NeonCard(zonesBox));
        // Подсветка активного режима и панель ручных зон при первом открытии.
        // НЕ через SetZoneMode: он сохраняет конфиг, добавляет заготовку зоны и ставит
        // Touch()/_dirty — при открытии редактора «горит» кнопка Сохранить и конфиг
        // переписывается, хотя пользователь ничего не менял. SyncZoneModeUi только
        // синхронизирует кнопки/видимость блоков с текущим режимом.
        SyncZoneModeUi();

        // Детали выбранного.
        stack.Controls.Add(Section(Loc.T("Выбранный объект")));
        _detailsTitle.ForeColor = Theme.Text;
        _detailsTitle.AutoSize = true;
        _detailsTitle.Font = new Font("Segoe UI Semibold", 9.75f);
        _detailsTitle.Margin = new Padding(0, 0, 0, 4);
        stack.Controls.Add(_detailsTitle);

        // Форма выбранной зоны: маленькие кнопки-фигуры (круг/ромб/шестиугольник/квадрат).
        // Видны только для ручных зон — меняют z.Shape.
        var shapePickRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        _shapeButtons = new Dictionary<int, Button>();
        foreach (var (shape, tip) in new (int, string)[]
        {
            (AreaShape.Rectangle, Loc.T("Прямоугольник")),
            (AreaShape.Rhombus, Loc.T("Ромб")),
            (AreaShape.Circle, Loc.T("Круг")),
            (AreaShape.Hexagon, Loc.T("Шестиугольник")),
            (AreaShape.Square, Loc.T("Квадрат")),
        })
        {
            int sh = shape;
            var b = SmallSquareBtn("", theme: false);
            b.Width = 34;
            b.Height = 30;
            // NeonButton рисует себя сам и не вызывает base.OnPaint, поэтому Paint += … не работает.
            // Иконку формы рисуем через PaintOverlay внутри скруглённого контура кнопки.
            if (b is NeonButton nbShape)
                nbShape.PaintOverlay = g => PaintShapeButton(b, g, sh);
            _tooltip.SetToolTip(b, tip);
            b.Click += (_, _) => SetZoneShape(sh);
            _shapeButtons[sh] = b;
            shapePickRow.Controls.Add(b);
        }
        _shapePickRow = shapePickRow;
        stack.Controls.Add(shapePickRow);

        var copyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 4) };
        var btnCopy = SmallButton(Loc.T("Копировать"), primary: false);
        btnCopy.Width = 130;
        btnCopy.Height = 34;
        btnCopy.Margin = new Padding(0, 0, 6, 0);
        _tooltip.SetToolTip(btnCopy, Loc.T("Скопировать настройки выбранного объекта (кроме позиции)"));
        btnCopy.Click += (_, _) => CopyObjectSettings();
        copyRow.Controls.Add(btnCopy);
        var btnPaste = SmallButton(Loc.T("Вставить"), primary: false);
        btnPaste.Width = 130;
        btnPaste.Height = 34;
        btnPaste.Margin = new Padding(0, 0, 6, 0);
        _tooltip.SetToolTip(btnPaste, Loc.T("Вставить скопированные настройки в выбранный объект"));
        btnPaste.Click += (_, _) => PasteObjectSettings();
        copyRow.Controls.Add(btnPaste);
        stack.Controls.Add(copyRow);

        _copiedInfo.ForeColor = Theme.Dim;
        _copiedInfo.Font = Theme.Small;
        _copiedInfo.AutoSize = true;
        _copiedInfo.MaximumSize = new Size(CardInner, 0);
        _copiedInfo.Margin = new Padding(0, 0, 0, 4);
        _copiedInfo.Text = _copied == null ? Loc.T("Настройки не скопированы.") : Loc.T("Скопировано: {0}.");
        stack.Controls.Add(_copiedInfo);

        _animShow.Items.AddRange(AnimKind.Names.Select(n => (object)Loc.T(n)).ToArray());
        _animShow.Width = 150;
        _animShow.BackColor = Theme.InputBg;
        _animShow.ForeColor = Theme.Text;
        _animShow.FlatStyle = FlatStyle.Flat;
        _animShow.SelectedIndexChanged += (_, _) => ApplyDetails();

        _animHide.Items.AddRange(AnimKind.Names.Select(n => (object)Loc.T(n)).ToArray());
        _animHide.Width = 150;
        _animHide.BackColor = Theme.InputBg;
        _animHide.ForeColor = Theme.Text;
        _animHide.FlatStyle = FlatStyle.Flat;
        _animHide.SelectedIndexChanged += (_, _) => ApplyDetails();

        _slideCombo.Items.AddRange(new object[]
        {
            Loc.T("сверху"), Loc.T("снизу"), Loc.T("слева"), Loc.T("справа"),
        });
        _slideCombo.Width = 100;
        _slideCombo.BackColor = Theme.InputBg;
        _slideCombo.ForeColor = Theme.Text;
        _slideCombo.FlatStyle = FlatStyle.Flat;
        _slideCombo.SelectedIndexChanged += (_, _) => ApplyDetails();

        _hideSlideCombo.Items.AddRange(new object[]
        {
            Loc.T("сверху"), Loc.T("снизу"), Loc.T("слева"), Loc.T("справа"),
        });
        _hideSlideCombo.Width = 100;
        _hideSlideCombo.BackColor = Theme.InputBg;
        _hideSlideCombo.ForeColor = Theme.Text;
        _hideSlideCombo.FlatStyle = FlatStyle.Flat;
        _hideSlideCombo.SelectedIndexChanged += (_, _) => ApplyDetails();

        _scaleBox.Minimum = 50;
        _scaleBox.Maximum = 300;
        _scaleBox.Increment = 5;
        _scaleBox.Width = 90;
        _scaleBox.BackColor = Theme.InputBg;
        _scaleBox.ForeColor = Theme.Text;
        _scaleBox.ValueChanged += (_, _) => OnScaleChanged();
        _scaleBox.ValueChanged += (_, _) => ApplyDetails();
        _scaleBox.DeltaCommit += d => OnScaleDelta(d);
        _scaleBox.Leave += (_, _) => ResetUndoOnce();

        _scaleBoxManual.Minimum = 50;
        _scaleBoxManual.Maximum = 300;
        _scaleBoxManual.Increment = 5;
        _scaleBoxManual.Width = 90;
        _scaleBoxManual.BackColor = Theme.InputBg;
        _scaleBoxManual.ForeColor = Theme.Text;
        _scaleBoxManual.ValueChanged += (_, _) => OnScaleChanged();
        _scaleBoxManual.ValueChanged += (_, _) => ApplyDetails();
        _scaleBoxManual.DeltaCommit += d => OnScaleDelta(d);
        _scaleBoxManual.Leave += (_, _) => ResetUndoOnce();

        _capScaleBox.Minimum = 50;
        _capScaleBox.Maximum = 300;
        _capScaleBox.Increment = 5;
        _capScaleBox.Width = 90;
        _capScaleBox.BackColor = Theme.InputBg;
        _capScaleBox.ForeColor = Theme.Text;
        _capScaleBox.ValueChanged += (_, _) => ApplyDetails();

        _sizeW.Minimum = 1;
        _sizeW.Maximum = 4000;
        _sizeW.Width = 90;
        _sizeW.BackColor = Theme.InputBg;
        _sizeW.ForeColor = Theme.Text;
        _sizeW.ValueChanged += (_, _) => OnSizeChanged();
        _sizeW.DeltaCommit += d => OnSizeDelta(true, d);
        _sizeW.Leave += (_, _) => ResetUndoOnce();

        _sizeH.Minimum = 1;
        _sizeH.Maximum = 4000;
        _sizeH.Width = 90;
        _sizeH.BackColor = Theme.InputBg;
        _sizeH.ForeColor = Theme.Text;
        _sizeH.ValueChanged += (_, _) => OnSizeChanged();
        _sizeH.DeltaCommit += d => OnSizeDelta(false, d);
        _sizeH.Leave += (_, _) => ResetUndoOnce();

        foreach (var num in new[] { _posX, _posY })
        {
            num.Minimum = 0;
            num.Maximum = 4000;
            num.Width = 90;
            num.BackColor = Theme.InputBg;
            num.ForeColor = Theme.Text;
        }
        _posX.ValueChanged += (_, _) => OnPosChanged(x: true);
        _posY.ValueChanged += (_, _) => OnPosChanged(x: false);
        _posX.DeltaCommit += d => OnPosDelta(true, false, d);
        _posY.DeltaCommit += d => OnPosDelta(false, false, d);
        _posX.Leave += (_, _) => ResetUndoOnce();
        _posY.Leave += (_, _) => ResetUndoOnce();

        foreach (var num in new[] { _capX, _capY, _capW, _capH, _outX, _outY, _outW, _outH })
        {
            num.Minimum = 0;
            num.Maximum = 4000;
            num.Width = 90;
            num.BackColor = Theme.InputBg;
            num.ForeColor = Theme.Text;
        }
        _capX.ValueChanged += (_, _) => OnCaptPosChanged(x: true);
        _capY.ValueChanged += (_, _) => OnCaptPosChanged(x: false);
        _capW.ValueChanged += (_, _) => OnCaptSizeChanged(x: true);
        _capH.ValueChanged += (_, _) => OnCaptSizeChanged(x: false);
        _outX.ValueChanged += (_, _) => OnPosChanged(x: true, useOut: true);
        _outY.ValueChanged += (_, _) => OnPosChanged(x: false, useOut: true);
        _outW.ValueChanged += (_, _) => OnOutSizeChanged(x: true);
        _outH.ValueChanged += (_, _) => OnOutSizeChanged(x: false);
        _capX.DeltaCommit += d => OnCaptPosDelta(true, d);
        _capY.DeltaCommit += d => OnCaptPosDelta(false, d);
        _capW.DeltaCommit += d => OnCaptSizeDelta(true, d);
        _capH.DeltaCommit += d => OnCaptSizeDelta(false, d);
        _outX.DeltaCommit += d => OnPosDelta(true, true, d);
        _outY.DeltaCommit += d => OnPosDelta(false, true, d);
        _outW.DeltaCommit += d => OnOutSizeDelta(true, d);
        _outH.DeltaCommit += d => OnOutSizeDelta(false, d);
        foreach (var num in new[] { _capX, _capY, _capW, _capH, _outX, _outY, _outW, _outH })
            num.Leave += (_, _) => ResetUndoOnce();

        foreach (var num in new[] { _showDur, _hideDur })
        {
            num.Minimum = 0;
            num.Maximum = 3000;
            num.Increment = 50;
            num.Width = 90;
            num.BackColor = Theme.InputBg;
            num.ForeColor = Theme.Text;
        }
        _showDur.ValueChanged += (_, _) => ApplyDetails();
        _hideDur.ValueChanged += (_, _) => ApplyDetails();

        // Скорость — числовое поле (множитель длительности), 0..100; 100 = мгновенно.
        foreach (var num in new[] { _showSpd, _hideSpd })
        {
            num.Minimum = 0;
            num.Maximum = 100;
            num.Increment = 5;
            num.Width = 90;
            num.BackColor = Theme.InputBg;
            num.ForeColor = Theme.Text;
        }
        _showSpd.ValueChanged += (_, _) => ApplyDetails();
        _hideSpd.ValueChanged += (_, _) => ApplyDetails();

        // Порядок полей: позиция, размеры, масштаб, затем группировки «Появление»/«Исчезание».
        // Обычный блок для авто-объектов (панели/подношения/карта) и всех, у кого нет захвата.
        _posFieldsPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Bg,
            Margin = new Padding(0),
        };
        _posFieldsPanel.Controls.Add(SectionHeader(Loc.T("Позиция и масштаб"), "pos", CardInner));
        _posFieldsPanel.Controls.Add(FieldRow(Loc.T("Позиция X:"), _posX));
        _posFieldsPanel.Controls.Add(FieldRow(Loc.T("Позиция Y:"), _posY));
        _posFieldsPanel.Controls.Add(FieldRow(Loc.T("Ширина, px:"), _sizeW));
        _posFieldsPanel.Controls.Add(FieldRow(Loc.T("Высота, px:"), _sizeH));
        _posFieldsPanel.Controls.Add(FieldRow(Loc.T("Масштаб, %:"), _scaleBox));
        stack.Controls.Add(NeonCard(_posFieldsPanel));

        // --- Захват | Вывод: две равные карточки 300 + зазор 8 + 300 = 608 ---
        _detailsGrid = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Theme.Bg,
            Visible = false,
        };

        var capPanel = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Card };
        capPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var capTitleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4), BackColor = Theme.Card };
        _capTitleLabel = new Label { Text = Loc.T("Захват"), AutoSize = true, Font = Theme.Section, ForeColor = Theme.Warn, Margin = new Padding(0, 6, 8, 0) };
        var capCopy = SmallSquareBtn("⧉", theme: true);
        capCopy.Width = 24;
        capCopy.Height = 24;
        capCopy.Margin = new Padding(0, 2, 4, 0);
        _tooltip.SetToolTip(capCopy, Loc.T("Копировать параметры захвата (X, Y, ширина, высота, масштаб)"));
        capCopy.Click += (_, _) => CopyCaptureParams();
        var capPaste = SmallSquareBtn("📋", theme: true);
        capPaste.Width = 24;
        capPaste.Height = 24;
        capPaste.Margin = new Padding(0, 2, 0, 0);
        _tooltip.SetToolTip(capPaste, Loc.T("Вставить параметры захвата из буфера"));
        capPaste.Click += (_, _) => PasteCaptureParams();
        capTitleRow.Controls.Add(_capTitleLabel);
        capTitleRow.Controls.Add(capCopy);
        capTitleRow.Controls.Add(capPaste);
        capPanel.Controls.Add(capTitleRow);
        capPanel.Controls.Add(FieldRow(Loc.T("X:"), _capX, HalfCardInner, HalfLabelW));
        capPanel.Controls.Add(FieldRow(Loc.T("Y:"), _capY, HalfCardInner, HalfLabelW));
        capPanel.Controls.Add(FieldRow(Loc.T("Ширина, px:"), _capW, HalfCardInner, HalfLabelW));
        capPanel.Controls.Add(FieldRow(Loc.T("Высота, px:"), _capH, HalfCardInner, HalfLabelW));
        capPanel.Controls.Add(FieldRow(Loc.T("Масштаб, %:"), _capScaleBox, HalfCardInner, HalfLabelW));

        var outPanel = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Card };
        outPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var outTitleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4), BackColor = Theme.Card };
        _outTitleLabel = new Label { Text = Loc.T("Вывод"), AutoSize = true, Font = Theme.Section, ForeColor = Theme.Accent, Margin = new Padding(0, 6, 8, 0) };
        var outCopy = SmallSquareBtn("⧉", theme: true);
        outCopy.Width = 24;
        outCopy.Height = 24;
        outCopy.Margin = new Padding(0, 2, 4, 0);
        _tooltip.SetToolTip(outCopy, Loc.T("Копировать параметры вывода (позиция, масштаб, ширина, высота)"));
        outCopy.Click += (_, _) => CopyOutputParams();
        var outPaste = SmallSquareBtn("📋", theme: true);
        outPaste.Width = 24;
        outPaste.Height = 24;
        outPaste.Margin = new Padding(0, 2, 0, 0);
        _tooltip.SetToolTip(outPaste, Loc.T("Вставить параметры вывода из буфера"));
        outPaste.Click += (_, _) => PasteOutputParams();
        outTitleRow.Controls.Add(_outTitleLabel);
        outTitleRow.Controls.Add(outCopy);
        outTitleRow.Controls.Add(outPaste);
        outPanel.Controls.Add(outTitleRow);
        outPanel.Controls.Add(FieldRow(Loc.T("X:"), _outX, HalfCardInner, HalfLabelW));
        outPanel.Controls.Add(FieldRow(Loc.T("Y:"), _outY, HalfCardInner, HalfLabelW));
        outPanel.Controls.Add(FieldRow(Loc.T("Ширина, px:"), _outW, HalfCardInner, HalfLabelW));
        outPanel.Controls.Add(FieldRow(Loc.T("Высота, px:"), _outH, HalfCardInner, HalfLabelW));
        outPanel.Controls.Add(FieldRow(Loc.T("Масштаб, %:"), _scaleBoxManual, HalfCardInner, HalfLabelW));
        var capCard = NeonCard(capPanel);
        capCard.Margin = new Padding(0, 0, TwoColGap, Theme.Sp3);
        var outCard = NeonCard(outPanel);
        outCard.Margin = new Padding(0, 0, 0, Theme.Sp3);
        _detailsGrid.Controls.Add(capCard);
        _detailsGrid.Controls.Add(outCard);
        stack.Controls.Add(_detailsGrid);

        // --- Появление | Исчезание: две равные карточки 300 + зазор 8 + 300 = 608 ---
        _animGrid = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Theme.Bg,
        };

        var showPanel = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Card };
        showPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _animShowTitle = new Label { Text = Loc.T("Появление"), AutoSize = true, Font = Theme.Section, ForeColor = Theme.Accent, Margin = new Padding(0, 0, 0, Theme.Sp3) };
        showPanel.Controls.Add(_animShowTitle);
        showPanel.Controls.Add(FieldRow(Loc.T("Тип:"), _animShow, HalfCardInner, HalfLabelW));
        showPanel.Controls.Add(FieldRow(Loc.T("Длит., мс:"), _showDur, HalfCardInner, HalfLabelW));
        showPanel.Controls.Add(FieldRow(Loc.T("Скорость:"), _showSpd, HalfCardInner, HalfLabelW));
        showPanel.Controls.Add(FieldRow(Loc.T("Slide из:"), _slideCombo, HalfCardInner, HalfLabelW));

        var hidePanel = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Card };
        hidePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _animHideTitle = new Label { Text = Loc.T("Исчезание"), AutoSize = true, Font = Theme.Section, ForeColor = Theme.Killer, Margin = new Padding(0, 0, 0, Theme.Sp3) };
        hidePanel.Controls.Add(_animHideTitle);
        hidePanel.Controls.Add(FieldRow(Loc.T("Тип:"), _animHide, HalfCardInner, HalfLabelW));
        hidePanel.Controls.Add(FieldRow(Loc.T("Длит., мс:"), _hideDur, HalfCardInner, HalfLabelW));
        hidePanel.Controls.Add(FieldRow(Loc.T("Скорость:"), _hideSpd, HalfCardInner, HalfLabelW));
        hidePanel.Controls.Add(FieldRow(Loc.T("Slide из:"), _hideSlideCombo, HalfCardInner, HalfLabelW));
        var showCard = NeonCard(showPanel);
        showCard.Margin = new Padding(0, 0, TwoColGap, Theme.Sp3);
        var hideCard = NeonCard(hidePanel);
        hideCard.Margin = new Padding(0, 0, 0, Theme.Sp3);
        _animGrid.Controls.Add(showCard);
        _animGrid.Controls.Add(hideCard);
        stack.Controls.Add(_animGrid);
        // Кнопки «+ Эффект» — под своими колонками: слева у «Появления», справа у «Исчезания».
        showPanel.Controls.Add(BuildExtrasMini(_extrasPanel));
        hidePanel.Controls.Add(BuildExtrasMini(_hideExtrasPanel));

        // Рамка (подложка/обводка/скругление/тень/наложение).
        stack.Controls.Add(SectionHeader(Loc.T("Рамка"), "frame"));
        _frameUi.OnChanged += () => ApplyFrameDetails();
        _frameUi.Build();
        stack.Controls.Add(NeonCard(_frameUi.Root));

        _status.ForeColor = Theme.Dim;
        _status.Font = Theme.Small;
        _status.AutoSize = true;
        _status.MaximumSize = new Size(CardInner, 0);
        _status.Margin = new Padding(0, 8, 0, 0);
        stack.Controls.Add(_status);

        side.Controls.Add(stack);
        _side = side;

        _canvas.Paint += CanvasPaint;
        _canvas.MouseDown += CanvasMouseDown;
        _canvas.MouseMove += CanvasMouseMove;
        _canvas.MouseUp += CanvasMouseUp;
        // Если кнопку отпустили вне канваса — MouseUp может не прийти, а захват мыши
        // (при перетаскивании) теряется. Сбрасываем dragging, иначе «залипшее»
        // перетаскивание: следующий клик/движение продолжают тащить объект.
        _canvas.MouseCaptureChanged += (_, _) => ResetDragState();
        _canvas.Resize += (_, _) => { FitZoom(); _canvas.Invalidate(); };
        _canvas.MouseClick += (_, e) => { if (e.Button == MouseButtons.Right) CancelZoneMode(); };
        // Зум колесом при зажатом Ctrl.
        _canvas.MouseWheel += (_, e) =>
        {
            if ((ModifierKeys & Keys.Control) != 0)
            {
                ZoomAt(e.Delta > 0 ? 1 : -1, e.Location);
                ((HandledMouseEventArgs)e).Handled = true;
            }
        };
        TryEnableDoubleBuffer();

        Controls.Add(_canvas);
        Controls.Add(side);
        Controls.Add(BuildProfileBar());
        ApplyComboTheme(this);

        _sync = true;
        _sync = false;
        RefreshKillerInfo();
        ReloadProfiles();
        SelectItem(1);
    }

    private void TryEnableDoubleBuffer()
    {
        _canvas.GetType().GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(_canvas, true);
    }

    /// <summary>Ряд кнопок секции «Снимок»: 3 слота, захват, открыть PNG, сброс зума, сетка, очистка/папка.</summary>
    private Control BuildSnapshotRow()
    {
        // Строки карточки фиксированы по ширине CardInner (580), чтобы карточка «Снимок»
        // была ровно ContentW (608) — как и все остальные.
        var srcRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, Theme.Sp1),
        };

        // Снимки: слева группа «Захват» (жёлтая) — источник содержимого областей захвата,
        // справа «Воспроизведение» (синяя) — снимок, открытый в редакторе и используемый Play.
        var groupsRow = new FlowLayoutPanel
        {
            AutoSize = false,
            Width = CardInner,
            Height = 42,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, Theme.Sp1),
        };

        groupsRow.Controls.Add(new Label
        {
            Text = Loc.T("Захват"),
            ForeColor = Theme.Warn,
            AutoSize = true,
            // 6 px сверху: подпись ровно по центру 34-пиксельных кнопок слота (было 8 — ниже на 2 px).
            Margin = new Padding(0, 6, 6, 0),
        });
        for (int i = 0; i < SlotCount; i++)
        {
            int idx = i;
            var b = SmallSquareBtn(i.ToString());
            b.Width = 34;
            b.Height = 34;
            b.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            _tooltip.SetToolTip(b,
                idx == 0
                    ? Loc.T("Захват: слот 0 — вшитый базовый снимок (источник содержимого)")
                    : Loc.F("Захват: слот {0} — источник содержимого областей", idx));
            b.Click += (_, _) => SelectCaptureSlot(idx);
            _captureButtons[i] = b;
            groupsRow.Controls.Add(b);
        }

        groupsRow.Controls.Add(new Label
        {
            Text = Loc.T("Воспроизведение"),
            ForeColor = Theme.Accent,
            AutoSize = true,
            Margin = new Padding(12, 6, 6, 0),
        });
        for (int i = 0; i < SlotCount; i++)
        {
            int idx = i;
            var b = SmallSquareBtn(i.ToString());
            b.Width = 34;
            b.Height = 34;
            b.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            _tooltip.SetToolTip(b,
                idx == 0
                    ? Loc.T("Воспроизведение: слот 0 — вшитый базовый снимок")
                    : Loc.F("Воспроизведение: слот {0} — снимок в редакторе и Play", idx));
            b.Click += (_, _) => SelectSlot(idx);
            _slotButtons[i] = b;
            groupsRow.Controls.Add(b);
        }
        srcRow.Controls.Add(groupsRow);

        var btnsRow = new FlowLayoutPanel
        {
            AutoSize = false,
            Width = CardInner,
            Height = 42,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 2),
        };
        var btnCapture = SmallButton(Loc.T("Снять экран"));
        btnCapture.Click += (_, _) => CaptureScreen();
        _tooltip.SetToolTip(btnCapture, Loc.T("Снять текущий экран (игра с открытым Tab) в активный слот"));
        btnsRow.Controls.Add(btnCapture);
        // Кнопка-скрепка открывает PNG/JPEG-скриншот (квадратная, компактная).
        var btnOpen = SmallSquareBtn("");
        btnOpen.Width = 34;
        btnOpen.Height = 34;
        Emoji.Apply(btnOpen, "paperclip", 16);
        _tooltip.SetToolTip(btnOpen, Loc.T("Открыть свой скриншот Tab в активный слот"));
        btnOpen.Click += (_, _) => OpenPng();
        btnsRow.Controls.Add(btnOpen);
        // «Сбросить зум» — квадратная кнопка с лупой и минусом (иконка), в ряду со скрепкой и «?».
        var btnResetView = SmallSquareBtn("");
        btnResetView.Width = 34;
        btnResetView.Height = 34;
        Emoji.Apply(btnResetView, "search", 16);
        _tooltip.SetToolTip(btnResetView, Loc.T("Сбросить зум и вписать снимок в окно"));
        btnResetView.Click += (_, _) => FitZoomButton();
        btnsRow.Controls.Add(btnResetView);
        var btnHelp = SmallSquareBtn("");
        btnHelp.Width = 34;
        btnHelp.Height = 34;
        Emoji.Apply(btnHelp, "question", 16);
        _tooltip.SetToolTip(btnHelp, Loc.T("Показать/скрыть справку по управлению"));
        btnHelp.Click += (_, _) => ToggleHelp();
        btnsRow.Controls.Add(btnHelp);
        // Кнопка «Сетка» — квадратная с рисунком сетки 3×3 (без текста и внешних рамок).
        var btnGrid = SmallSquareBtn("");
        btnGrid.Width = 34;
        btnGrid.Height = 34;
        Emoji.Apply(btnGrid, "grid", 16);
        _tooltip.SetToolTip(btnGrid, Loc.T("Показать/скрыть пиксельную сетку"));
        btnGrid.Click += (_, _) =>
        {
            _showGrid = !_showGrid;
            btnGrid.BackColor = _showGrid ? Theme.Accent : Theme.InputBg;
            btnGrid.ForeColor = _showGrid ? Color.White : Theme.Text;
            btnGrid.Invalidate();
            _canvas.Invalidate();
        };
        btnsRow.Controls.Add(btnGrid);
        // Очистить активный слот (с подтверждением) — квадратная с корзиной.
        var btnClearSlot = SmallSquareBtn("");
        btnClearSlot.Width = 34;
        btnClearSlot.Height = 34;
        Emoji.Apply(btnClearSlot, "trash", 16);
        _tooltip.SetToolTip(btnClearSlot, Loc.T("Очистить снимок в активном слоте (с подтверждением)"));
        btnClearSlot.Click += (_, _) => DeleteSavedSnapshot(ask: true);
        btnsRow.Controls.Add(btnClearSlot);
        srcRow.Controls.Add(btnsRow);
        // Подпись «где хранится» — на отдельной строке, рядом маленькая кнопка-папка.
        var pathLabel = new Label
        {
            Text = Loc.F("Снимок хранится здесь: {0}", SourcePath),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            Margin = new Padding(0, 0, 0, Theme.Sp2),
            MaximumSize = new Size(480, 0),
        };
        // Авто-высота: путь может перенестись на 2 строки (длинный профиль пользователя) —
        // фиксированная высота 28 обрезала вторую строку снизу.
        var pathRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 2),
        };
        pathRow.Controls.Add(pathLabel);
        // Маленькая кнопка-папка открывает папку со снимком.
        var btnOpenFolder = SmallSquareBtn("");
        btnOpenFolder.Width = 22;
        btnOpenFolder.Height = 22;
        btnOpenFolder.Margin = new Padding(4, 0, 0, 0);
        Emoji.Apply(btnOpenFolder, "folder", 14);
        _tooltip.SetToolTip(btnOpenFolder, Loc.T("Открыть папку, где хранится снимок (layout_source.png)"));
        btnOpenFolder.Click += (_, _) =>
        {
            string dir = Path.GetDirectoryName(SourcePath) ?? "";
            try
            {
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
            }
            catch (Exception)
            {
                UpdateStatus(Loc.T("Не удалось открыть папку со снимком."));
            }
        };
        pathRow.Controls.Add(btnOpenFolder);
        srcRow.Controls.Add(pathRow);
        RefreshSlotChecks();
        return srcRow;
    }

    private void RefreshSlotChecks()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (_slotButtons[i] == null)
                continue;
            bool active = i == _slotIndex;
            _slotButtons[i].BackColor = active ? Theme.Accent : Color.FromArgb(52, 52, 70);
            _slotButtons[i].ForeColor = active ? Color.White : Theme.Text;
        }
    }

    /// <summary>Подсветка группы «Захват» (жёлтая): её снимок — источник содержимого областей при Play.</summary>
    private void RefreshCaptureChecks()
    {
        int active = _captureSlotIndex >= 0 ? _captureSlotIndex : _slotIndex;
        for (int i = 0; i < SlotCount; i++)
        {
            if (_captureButtons[i] == null)
                continue;
            bool on = i == active;
            _captureButtons[i].BackColor = on ? Theme.Warn : Color.FromArgb(52, 52, 70);
            _captureButtons[i].ForeColor = on ? Color.White : Theme.Text;
        }
    }

    /// <summary>Выбор снимка «Захват»: из него Play берёт содержимое областей захвата.</summary>
    private void SelectCaptureSlot(int idx)
    {
        if (idx < 0 || idx >= SlotCount)
            return;
        _captureSlotIndex = idx;
        RefreshCaptureChecks();
        UpdateStatus(Loc.F("Захват: источник содержимого — снимок {0}.", idx));
    }

    /// <summary>Выбор слота: показывает его снимок (если есть) и подсвечивает активный.</summary>
    private void SelectSlot(int idx)
    {
        if (idx < 0 || idx >= SlotCount)
            return;
        _slotIndex = idx;
        RefreshSlotChecks();
        RefreshCaptureChecks();
        if (_slotImages[idx] != null)
        {
            SetImageFromBitmap(_slotImages[idx]!);
            UpdateStatus(Loc.F("Воспроизведение: снимок {0}.", idx));
        }
        else
        {
            // Слот пуст — снимок не показываем, канвас очищаем.
            _image?.Dispose();
            _image = null;
            _imgW = 0;
            _imgH = 0;
            _imageGen++;
            ClearZoneCropCache();
            FitZoom();
            _canvas.Invalidate();
            RefreshPositionLabel();
            UpdateStatus(Loc.F("Слот {0} пуст.", idx));
        }
    }

    /// <summary>Кладёт текущий снимок в активный слот и пишет его файл.</summary>
    private void StoreCurrentToSlot()
    {
        if (_image == null)
            return;
        if (_slotIndex == 0)
            return; // вшитый базовый слот нельзя перезаписать
        try
        {
            _slotImages[_slotIndex]?.Dispose();
            _slotImages[_slotIndex] = new Bitmap(_image);
            Directory.CreateDirectory(SlotsDir);
            _slotImages[_slotIndex]!.Save(SlotPath(_slotIndex), System.Drawing.Imaging.ImageFormat.Png);
            // Глобальный файл-источник тоже обновляем, чтобы «Воспроизвести» видело активный снимок.
            SaveSourceCopy();
        }
        catch (Exception)
        {
            // не критично
        }
    }

    /// <summary>
    /// Очищает активный слот. Если ask — спрашиваем подтверждение; также удаляет
    /// сохранённый файл layout_source.png, чтобы следующий запуск не показал старый снимок.
    /// </summary>
    private void DeleteSavedSnapshot(bool ask)
    {
        if (_slotIndex == 0)
        {
            UpdateStatus(Loc.T("Базовый слот нельзя удалить."));
            return;
        }
        if (ask)
        {
            var q = MessageBox.Show(this,
                Loc.T("Очистить снимок в активном слоте и удалить сохранённый файл?"),
                Loc.T("Очистить снимок"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (q != DialogResult.Yes)
                return;
        }
        try
        {
            if (File.Exists(SourcePath))
                File.Delete(SourcePath);
        }
        catch (Exception)
        {
            // не критично
        }
        if (_slotIndex >= 0 && _slotIndex < SlotCount)
        {
            _slotImages[_slotIndex]?.Dispose();
            _slotImages[_slotIndex] = null;
            try
            {
                if (File.Exists(SlotPath(_slotIndex)))
                    File.Delete(SlotPath(_slotIndex));
            }
            catch (Exception)
            {
                // не критично
            }
        }
        if (_image != null)
        {
            _image.Dispose();
            _image = null;
            _imgW = 0;
            _imgH = 0;
        }
        FitZoom();
        _canvas.Invalidate();
        RefreshPositionLabel();
        UpdateStatus(Loc.T("Снимок в активном слоте очищен."));
    }

    private void SetImageFromBitmap(Bitmap src)
    {
        _image?.Dispose();
        _image = new Bitmap(src);
        _imgW = src.Width;
        _imgH = src.Height;
        _imageGen++;
        ClearZoneCropCache();
        FitZoom();
        RefreshPositionLabel();
        _canvas.Invalidate();
    }

    /// <summary>Отдельная секция режима областей: «Панели» (автонарезка) и «Фигуры» (ручные области).</summary>
    private Control BuildZoneModeSection()
    {
        var box = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Card,
            Margin = new Padding(0, 0, 0, 4),
        };

        var hint = new Label
        {
            Text = Loc.T("Панели — область выживших нарезается автоматически, Фигуры — свои области вручную."),
            AutoSize = true,
            MaximumSize = new Size(CardInner, 0),
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            Margin = new Padding(0, 0, 0, 6),
        };
        box.Controls.Add(hint);

        var modeRow = new TableLayoutPanel
        {
            AutoSize = false,
            Width = CardInner,
            Height = 34,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 0),
            BackColor = Theme.Card,
        };
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        modeRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _btnZoneAuto = SmallButton(Loc.T("Панели"), primary: true);
        _btnZoneManual = SmallButton(Loc.T("Фигуры"), primary: false);
        _tooltip.SetToolTip(_btnZoneAuto, Loc.T("Автоматически резать область выживших на панели игроков"));
        _tooltip.SetToolTip(_btnZoneManual, Loc.T("Создавать свои области вручную (для любых разрешений и задач)"));
        _btnZoneAuto.AutoSize = false;
        _btnZoneManual.AutoSize = false;
        _btnZoneAuto.Dock = DockStyle.Fill;
        _btnZoneManual.Dock = DockStyle.Fill;
        _btnZoneAuto.Margin = new Padding(0, 0, 3, 0);
        _btnZoneManual.Margin = new Padding(3, 0, 0, 0);
        _btnZoneAuto.Click += (_, _) => SetZoneMode(0);
        _btnZoneManual.Click += (_, _) => SetZoneMode(1);
        modeRow.Controls.Add(_btnZoneAuto, 0, 0);
        modeRow.Controls.Add(_btnZoneManual, 1, 0);
        box.Controls.Add(modeRow);
        return box;
    }

    /// <summary>Единый компактный блок: 3 кнопки-зоны + чекбоксы объектов в 2 колонки.</summary>
    private Control BuildZonesAndObjects()
    {
        var box = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Card,
            Margin = new Padding(0, 0, 0, 4),
        };

        // Кнопки-зоны (свёрнутые, компактные) + чекбокс видимости рамки зоны на канвасе.
        // Весь авто-блок собирается в отдельный контейнер, который в ручном режиме
        // скрывается целиком — переключение не дёргает нижние секции.
        var autoBlock = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Card,
            Margin = new Padding(0),
        };
        _autoZoneBlock = autoBlock;
        box.Controls.Add(autoBlock);

        AddZoneVisibilityRow(autoBlock, _btnZoneSurvivors, SelSurvivorsZone, Theme.Warn,
            Loc.T("Выделить область выживших"),
            Loc.T("Обвести область со списком выживших на снимке"),
            () => L.ShowSurvivorsZone, v => L.ShowSurvivorsZone = v);

        AddZoneVisibilityRow(autoBlock, _btnZoneKiller, SelKillerZone, Theme.Killer,
            Loc.T("Подношение киллера"),
            Loc.T("Обвести область подношения киллера"),
            () => L.ShowKillerZone, v => L.ShowKillerZone = v);

        AddZoneVisibilityRow(autoBlock, _btnZoneMy, SelMyZone, Theme.Accent,
            Loc.T("Ваше подношение"),
            Loc.T("Обвести область вашего подношения"),
            () => L.ShowMyZone, v => L.ShowMyZone = v);

        AddZoneVisibilityRow(autoBlock, _btnZoneMap, SelMapZone, Theme.Map,
            Loc.T("Карта"),
            Loc.T("Обвести область карты (название локации)"),
            () => L.ShowMapZone, v => L.ShowMapZone = v);

        // Панель ручных зон (в режиме «Ручное»): список + кнопки.
        _manualZonesPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Card,
            Margin = new Padding(0, 4, 0, 0),
        };
        box.Controls.Add(_manualZonesPanel);
        RebuildManualZonesPanel();

        // Чекбоксы объектов в 2 колонки на всю ширину карточки (колонки равные, 290 px).
        var grid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 4,
            Margin = new Padding(0, 6, 0, 0),
            BackColor = Theme.Card,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, CardInner / 2));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, CardInner / 2));
        for (int r = 0; r < 4; r++)
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        autoBlock.Controls.Add(grid);
        _objectsGrid = grid;

        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var cfg = L.Panels[i];
            var check = new NeonCheckBox
            {
                Text = LocalizedName(cfg.Name),
                Checked = !cfg.Hidden,
                AutoSize = true,
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(2, 4, 2, 4),
            };
            check.CheckedChanged += (_, _) =>
            {
                if (_sync) return;
                L.Panels[idx].Hidden = !check.Checked;
                SelectItem(idx);
                Touch();
                _canvas.Invalidate();
            };
            check.MouseClick += (_, _) => SelectItem(idx);
            _playerChecks[i] = check;
            grid.Controls.Add(check, i < 2 ? 0 : 1, i % 2);
        }

        _killerShowCheck.Text = Loc.T("Подношение киллера");
        _killerShowCheck.Checked = L.KillerOffering.Enabled;
        _killerShowCheck.AutoSize = true;
        _killerShowCheck.ForeColor = Theme.Killer;
        _killerShowCheck.BackColor = Theme.Card;
        _killerShowCheck.FlatStyle = FlatStyle.Flat;
        _killerShowCheck.Margin = new Padding(2, 4, 2, 4);
        _killerShowCheck.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            L.KillerOffering.Enabled = _killerShowCheck.Checked;
            SelectItem(SelKiller);
            RefreshKillerInfo();
            Touch();
            _canvas.Invalidate();
        };
        _killerShowCheck.MouseClick += (_, _) => SelectItem(SelKiller);
        grid.Controls.Add(_killerShowCheck, 0, 2);

        _myShowCheck.Text = Loc.T("Ваше подношение");
        _myShowCheck.Checked = L.MyOffering.Enabled;
        _myShowCheck.AutoSize = true;
        _myShowCheck.ForeColor = Theme.Accent;
        _myShowCheck.BackColor = Theme.Card;
        _myShowCheck.FlatStyle = FlatStyle.Flat;
        _myShowCheck.Margin = new Padding(2, 4, 2, 4);
        _myShowCheck.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            L.MyOffering.Enabled = _myShowCheck.Checked;
            SelectItem(SelMy);
            RefreshKillerInfo();
            Touch();
            _canvas.Invalidate();
        };
        _myShowCheck.MouseClick += (_, _) => SelectItem(SelMy);
        grid.Controls.Add(_myShowCheck, 1, 2);

        _mapShowCheck.Text = Loc.T("Карта");
        _mapShowCheck.Checked = L.MapZone.Enabled;
        _mapShowCheck.AutoSize = true;
        _mapShowCheck.ForeColor = Theme.Map;
        _mapShowCheck.BackColor = Theme.Card;
        _mapShowCheck.FlatStyle = FlatStyle.Flat;
        _mapShowCheck.Margin = new Padding(2, 4, 2, 4);
        _mapShowCheck.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            L.MapZone.Enabled = _mapShowCheck.Checked;
            SelectItem(SelMap);
            RefreshKillerInfo();
            Touch();
            _canvas.Invalidate();
        };
        _mapShowCheck.MouseClick += (_, _) => SelectItem(SelMap);
        grid.Controls.Add(_mapShowCheck, 0, 3);

        // grid уже добавлен в autoBlock при создании (строка выше) — не добавляем в box.

        _killerInfo.ForeColor = Theme.Dim;
        _killerInfo.Font = Theme.Small;
        _killerInfo.AutoSize = true;
        _killerInfo.MaximumSize = new Size(CardInner, 0);
        _killerInfo.Visible = false; // пустая подпись не должна занимать строку в карточке
        box.Controls.Add(_killerInfo);

        return box;
    }

    /// <summary>Устанавливает режим зоны выживших: 0 — Авто, 1 — Ручное.</summary>
    private void SetZoneMode(int mode)
    {
        if (_sync) return;
        L.ZoneMode = mode;
        // Режим — часть профиля: применяется сразу и пишется в файл профиля (только поле
        // режима, остальные правки раскладки остаются несохранёнными до «Сохранить»).
        // _savedLayout держим в том же режиме, чтобы переключатель не помечал профиль
        // изменённым и отмена не возвращала старый режим.
        _savedLayout.ZoneMode = mode;
        LayoutProfiles.SaveZoneMode(_settings.ActiveLayout, mode);
        _settings.Save();
        if (_btnZoneAuto != null && _btnZoneManual != null)
        {
            _btnZoneAuto.BackColor = mode == 0 ? Theme.Accent : Theme.InputBg;
            _btnZoneAuto.ForeColor = mode == 0 ? Color.White : Theme.Text;
            _btnZoneManual.BackColor = mode == 1 ? Theme.Accent : Theme.InputBg;
            _btnZoneManual.ForeColor = mode == 1 ? Color.White : Theme.Text;
        }
        // У режимов своя непрозрачность и своё время показа — поля сразу показывают значения режима.
        RefreshDisplayControls();
        // Смена режима — строгое разделение: сбрасываем выделение и перетаскивание,
        // чтобы объекты одного режима не «залипали» при переключении в другой.
        CancelZoneMode(silent: true);
        _dragMode = 0;
        _dragging = false;
        _undoPushed = false;
        _multiSel.Clear();
        SelectItem(SelNone);

        // В ручном режиме блок авто-зон не нужен: кнопки-зоны, чекбоксы «рамка» и сетка
        // чекбоксов игроков/подношений/карты скрываются — пользователь создаёт всё сам с нуля.
        bool manual = mode == 1;
        if (_autoZoneBlock != null)
            _autoZoneBlock.Visible = !manual;
        // Чтобы экран не был пустым при переключении в «Фигуры» — создаём заготовку зоны
        // (кроп+вывод), если зон «Фигур» ещё нет (зоны «Панелей» не считаются: у режимов
        // свои наборы, и в «Фигурах» без фигур профиль выглядел бы пустым).
        if (manual && !L.HasFigureZone)
            AddManualZone();
        RebuildManualZonesPanel();
        // Переключатель «Панели/Фигуры» применяется сразу и пишется в профиль (только поле
        // режима) — _savedLayout обновлён в том же режиме, поэтому сам переключатель НЕ
        // помечает профиль несохранённым (иначе при закрытии редактор спрашивал
        // «сохранить изменения?» без единой правки). Если в ручном режиме создана
        // заготовка зоны — dirty уже поставил AddManualZone.
        _canvas.Invalidate();
    }

    /// <summary>Перестраивает список ручных зон в панели (в ручном режиме видим, в авто скрыт).</summary>
    private void RebuildManualZonesPanel()
    {
        if (_manualZonesPanel == null)
            return;
        _manualZonesPanel.SuspendLayout();
        _manualZonesPanel.Controls.Clear();
        _manualZoneButtons.Clear();
        _manualZoneCards.Clear();
        // Панель ручных зон видна в обоих режимах, но содержимое раздельное:
        // «Фигуры» — «+ Создать зону» + «+ Создать ряд» + список своих зон;
        // «Панели» — только «+ Создать зону» и свои доп. зоны (список зон «Фигур» сюда не попадает).
        _manualZonesPanel.Visible = true;
        bool panelMode = L.ZoneMode != 1;
        {
            var addBtn = SmallButton("+ " + Loc.T("Создать зону"), primary: false);
            addBtn.Click += (_, _) => AddManualZone();
            _btnAddManualZone = addBtn;
            _btnAddRowZone = null;
            if (panelMode)
            {
                // В «Панелях» — одна кнопка на всю ширину: «Создать ряд» там не нужен.
                addBtn.Width = CardInner;
                addBtn.Margin = new Padding(0, Theme.Sp1, 0, 0);
                _manualZonesPanel.Controls.Add(addBtn);
            }
            else
            {
                // Кнопки «Создать зону» и «Создать ряд» — две равные колонки на всю ширину.
                var addRowBtns = new TableLayoutPanel
                {
                    AutoSize = false,
                    Height = 40,
                    ColumnCount = 2,
                    RowCount = 1,
                    Width = CardInner,
                    Margin = new Padding(0, Theme.Sp1, 0, 0),
                    BackColor = Theme.Bg,
                };
                addRowBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                addRowBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                addRowBtns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                addBtn.Dock = DockStyle.Fill;
                addBtn.Margin = new Padding(0, 0, 4, 0);
                addRowBtns.Controls.Add(addBtn, 0, 0);

                var addRowBtn = SmallButton("+ " + Loc.T("Создать ряд"), primary: false);
                addRowBtn.Dock = DockStyle.Fill;
                addRowBtn.Margin = new Padding(4, 0, 0, 0);
                _tooltip.SetToolTip(addRowBtn, Loc.T("Создать зону-ряд: N фигур в ряд из колонок кропа"));
                addRowBtn.Click += (_, _) => AddRowZone();
                _btnAddRowZone = addRowBtn;
                addRowBtns.Controls.Add(addRowBtn, 1, 0);
                _manualZonesPanel.Controls.Add(addRowBtns);
            }

            // Список зон текущего режима — сеткой в 2 столбца: компактная карточка на каждую зону
            // (кнопка-форма, «Захват/Вывод», ✎, ✕). Зоны другого режима сюда не попадают.
            {
                const int cardW = (CardInner - TwoColGap) / 2; // 286 — две равные колонки с зазором 8
                var zonesGrid = new TableLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    ColumnCount = 2,
                    RowCount = 0,
                    Margin = new Padding(0, 4, 0, 0),
                    BackColor = Theme.Bg,
                };
                // Левая колонка шире на зазор: карточка 286 + margin справа 8 = ячейка 294,
                // правая — 286. Итого 580 = ширина внутренней области карточки.
                zonesGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, cardW + TwoColGap));
                zonesGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, cardW));
                int shown = 0;
                for (int i = 0; i < L.ManualZones.Count; i++)
                {
                    int idx = i;
                    var z = L.ManualZones[i];
                    if (!ZoneInMode(z))
                        continue;
                    var name = string.IsNullOrWhiteSpace(z.Name) ? Loc.T("Зона") + " " + (idx + 1) : LocalizedName(z.Name);
                    // Карточка зоны: кнопка-фигура, переключатели «Захват/Вывод», ✎, ✕.
                    var card = new TableLayoutPanel
                    {
                        AutoSize = false,
                        Width = cardW,
                        Height = 40,
                        ColumnCount = 5,
                        RowCount = 1,
                        Margin = new Padding(0, 2, (shown % 2 == 0 ? TwoColGap : 0), 0),
                        BackColor = Theme.Card,
                    };
                    // Колонки в сумме ровно ширина карточки: фигура 52, переключатели делят
                    // остаток поровну (по 89), кнопки ✎/✕ — по 28. Раньше колонки были
                    // фиксированные (52/82/82/26/26 = 268 < 286), и весь остаток уходил
                    // последней колонке — кнопка ✕ разъезжалась (38–42 px вместо 26).
                    card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
                    card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                    card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                    card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
                    card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
                    card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

                    // Номер зоны — порядок в списке (создание), подпись кнопки — её имя.
                    string number = (idx + 1).ToString();
                    var btn = ShapeGridButton(z.Shape, number, _selection == ManualBase + idx);
                    btn.Dock = DockStyle.Fill;
                    btn.Margin = new Padding(1, 2, 2, 2);
                    if (btn is NeonButton nbShape) nbShape.CustomPaint = true;
        btn.Paint += (s, e) => PaintShapeButton(s, e, z.Shape);
                    btn.Click += (_, _) => SelectItem(ManualBase + idx);
                    _tooltip.SetToolTip(btn, LocalizedName(name));
                    _manualZoneButtons[idx] = btn;
                    card.Controls.Add(btn, 0, 0);

                    // Переключатели «Захват»/«Вывод»: клик только переключает флаг (выделение не меняет).
                    // Состояние показывается цветной заливкой квадрата и подписью.
                    var cap = new UserPaintCheckBox
                    {
                        Text = "", // текст рисует PaintZoneToggle — иначе дублируется
                        Checked = z.Enabled,
                        AutoSize = false,
                        Dock = DockStyle.Fill,
                        ForeColor = Theme.Card,
                        BackColor = Theme.Card,
                        FlatStyle = FlatStyle.Flat,
                        Margin = new Padding(2, 0, 0, 0),
                        TextAlign = ContentAlignment.MiddleLeft,
                        CheckAlign = ContentAlignment.MiddleLeft,
                        Cursor = Cursors.Hand,
                    };
                    _tooltip.SetToolTip(cap, Loc.T("Считывать область (кроп)"));
                    Color capOn = Theme.Warn, capOff = Theme.Dim;
                    cap.PaintCallback = (s, pe) => PaintZoneToggle(s, pe, z.Enabled, Loc.T("Захват"), capOn, capOff);
                    cap.CheckedChanged += (_, _) =>
                    {
                        if (_sync) return;
                        z.Enabled = cap.Checked;
                        cap.Invalidate();
                        Touch();
                        _canvas.Invalidate();
                    };
                    card.Controls.Add(cap, 1, 0);

                    var outp = new UserPaintCheckBox
                    {
                        Text = "", // текст рисует PaintZoneToggle — иначе дублируется
                        Checked = z.ShowOutput,
                        AutoSize = false,
                        Dock = DockStyle.Fill,
                        ForeColor = Theme.Card,
                        BackColor = Theme.Card,
                        FlatStyle = FlatStyle.Flat,
                        Margin = new Padding(2, 0, 0, 0),
                        TextAlign = ContentAlignment.MiddleLeft,
                        CheckAlign = ContentAlignment.MiddleLeft,
                        Cursor = Cursors.Hand,
                    };
                    _tooltip.SetToolTip(outp, Loc.T("Показывать панель вывода"));
                    Color outOn = Theme.Accent, outOff = Theme.Dim;
                    outp.PaintCallback = (s, pe) => PaintZoneToggle(s, pe, z.ShowOutput, Loc.T("Вывод"), outOn, outOff);
                    outp.CheckedChanged += (_, _) =>
                    {
                        if (_sync) return;
                        z.ShowOutput = outp.Checked;
                        outp.Invalidate();
                        Touch();
                        _canvas.Invalidate();
                    };
                    card.Controls.Add(outp, 2, 0);

                    var rename = SmallSquareBtn("✎", theme: false);
                    rename.Dock = DockStyle.Fill;
                    rename.Margin = new Padding(2, 3, 2, 3);
                    _tooltip.SetToolTip(rename, Loc.T("Переименовать зону"));
                    rename.Click += (_, _) => RenameManualZone(idx);
                    card.Controls.Add(rename, 3, 0);

                    var del = SmallSquareBtn("✕", theme: false);
                    del.Dock = DockStyle.Fill;
                    del.Margin = new Padding(0, 3, 2, 3);
                    _tooltip.SetToolTip(del, Loc.T("Удалить зону"));
                    del.Click += (_, _) => DeleteManualZone(idx);
                    card.Controls.Add(del, 4, 0);
                    _manualZoneCards[idx] = card;

                    int gridRow = shown / 2;
                    if (zonesGrid.RowStyles.Count <= gridRow)
                        zonesGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
                    zonesGrid.RowCount = gridRow + 1;
                    zonesGrid.Controls.Add(card, shown % 2, gridRow);
                    shown++;
                }
                if (shown > 0)
                    _manualZonesPanel.Controls.Add(zonesGrid);
            }
        }
        _manualZonesPanel.ResumeLayout(true);
        RefreshSelectionHighlights();
    }

    /// <summary>Зона относится к текущему режиму: созданные в «Фигурах» (PanelMode=false)
    /// видны и выводятся только в «Фигурах», созданные в «Панелях» (PanelMode=true) — только в «Панелях».</summary>
    private bool ZoneInMode(AreaConfig z) => z.PanelMode == (L.ZoneMode != 1);

    /// <summary>Подсвечивает выбранный объект в панелях «Области» и «Объекты» и прокручивает к нему список.</summary>
    private void RefreshSelectionHighlights()
    {
        // Тот же бирюзовый, что и рамка выделения на канвасе (Theme.Ok) — заметно.
        Color on = Theme.Ok;
        foreach (var kv in _manualZoneCards)
        {
            bool sel = _selection == ManualBase + kv.Key || _selection == ManualOutBase + kv.Key
                || _multiSel.Contains(ManualBase + kv.Key) || _multiSel.Contains(ManualOutBase + kv.Key);
            Color want = sel ? on : Theme.Card;
            if (kv.Value.BackColor != want)
                kv.Value.BackColor = want;
        }

        for (int i = 0; i < 4; i++)
            if (_playerChecks[i] != null)
            {
                bool sel = _selection == i || _multiSel.Contains(i);
                _playerChecks[i].BackColor = sel ? on : Theme.Card;
                _playerChecks[i].ForeColor = sel ? Color.Black : Theme.Text;
            }
        _killerShowCheck.BackColor = (_selection == SelKiller || _multiSel.Contains(SelKiller)) ? on : Theme.Card;
        _killerShowCheck.ForeColor = _killerShowCheck.BackColor == on ? Color.Black : Theme.Text;
        _myShowCheck.BackColor = (_selection == SelMy || _multiSel.Contains(SelMy)) ? on : Theme.Card;
        _myShowCheck.ForeColor = _myShowCheck.BackColor == on ? Color.Black : Theme.Text;
        _mapShowCheck.BackColor = (_selection == SelMap || _multiSel.Contains(SelMap)) ? on : Theme.Card;
        _mapShowCheck.ForeColor = _mapShowCheck.BackColor == on ? Color.Black : Theme.Text;

        int zidx = _selection >= ManualOutBase ? _selection - ManualOutBase
            : _selection >= ManualBase ? _selection - ManualBase : -1;
        if (zidx >= 0 && _manualZoneCards.TryGetValue(zidx, out var card))
            _manualZonesPanel?.ScrollControlIntoView(card);
    }

    /// <summary>Кнопки выбора ручных зон (индекс зоны → кнопка) для быстрой подсветки без пересоздания.</summary>
    private readonly Dictionary<int, Button> _manualZoneButtons = new();
    // Карточки зон в панели «Области» (индекс зоны → карточка) — подсветка выбранной.
    private readonly Dictionary<int, Control> _manualZoneCards = new();
    // Кэш вырезанных кропов ручных зон: пересчёт на каждый Paint тормозит канвас
    // при многих зонах. Ключ — item, значение — параметры кропа + bitmap; при запросе
    // сверяем актуальность (позиция/размер/форма могли поменяться) и пересчитываем только
    // при несовпадении — это быстрее, чем сбрасывать весь кэш в Touch() на каждом шаге.
    private readonly Dictionary<int, (float L, float T, float W, float H, int Shape, int ImgW, int ImgH, int Gen, Bitmap Bmp)> _zoneCropCache = new();
    // Запомненная свободная геометрия зоны (до подгонки под форму): чтобы возврат из
    // круга/квадрата/ромба/гекса в «Прямоугольник» восстановил прежний прямоугольник.
    private readonly Dictionary<AreaConfig, (float L, float T, float W, float H, bool OutExplicit, int OutW, int OutH)> _freeZoneGeom = new();

    /// <summary>Сбрасывает кэш кропов ручных зон (снимок или раскладка изменились).</summary>
    private void ClearZoneCropCache()
    {
        foreach (var e in _zoneCropCache.Values)
            e.Bmp.Dispose();
        _zoneCropCache.Clear();
    }

    /// <summary>Рисует переключатель «Захват/Вывод»: цветной квадрат-индикатор + подпись.
    /// Включено — заливка цветом (onColor), выключено — тёмный контур (offColor).
    /// Подпись передаётся явно, т.к. у CheckBox текст отключён (иначе дублируется).</summary>
    private static void PaintZoneToggle(object sender, PaintEventArgs e, bool on, string label, Color onColor, Color offColor)
    {
        var cb = (CheckBox)sender;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int box = 16;
        int y = (cb.Height - box) / 2;
        using var fill = new SolidBrush(on ? onColor : cb.BackColor);
        using var pen = new Pen(on ? onColor : offColor, 1.5f);
        g.FillRectangle(fill, 3, y, box, box);
        g.DrawRectangle(pen, 3, y, box, box);
        if (on)
        {
            using var check = new Pen(Color.White, 2f);
            g.DrawLine(check, 5, y + 8, 9, y + 12);
            g.DrawLine(check, 9, y + 12, 15, y + 4);
        }
        using var f = new Font("Segoe UI", 9f);
        using var br = new SolidBrush(on ? onColor : Theme.Dim);
        g.DrawString(label, f, br, box + 9, y - 1);
    }

    /// <summary>CheckBox, в котором полностью отключена стандартная отрисовка квадрата/галочки:
    /// рисование целиком выполняет PaintZoneToggle. Переопределён OnPaint — это гарантированно
    /// убирает системный чекбокс (иначе под кастомным квадратом виден системный — «двойной чекбокс»).</summary>
    private sealed class UserPaintCheckBox : CheckBox
    {
        // Рисование «квадрат + подпись» делает PaintZoneToggle. Вызываем его напрямую:
        // при UserPaint базовый OnPaint не поднимает событие Paint, и обработчики
        // Paint += … не срабатывали — переключатели были невидимы.
        public Action<object?, PaintEventArgs>? PaintCallback;

        public UserPaintCheckBox()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            PaintCallback?.Invoke(this, e);
        }
    }

    /// <summary>Кнопка-фигура ручной зоны: рисует форму (ромб/круг/шестиугольник/квадрат/прямоугольник)
    /// и номер вида «01_01» (ряд_номер в ряду). Компактная, с подсветкой выбора.</summary>
    private static Button ShapeGridButton(int shape, string number, bool active)
    {
        var b = new NeonButton
        {
            Text = number,
            Width = 56,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = active ? Theme.Accent : Theme.InputBg,
            ForeColor = active ? Color.White : Theme.Text,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Margin = new Padding(1, 1, 1, 1),
            Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        return b;
    }

    /// <summary>Отрисовывает форму зоны (ромб/круг/шестиугольник/квадрат/прямоугольник) внутри кнопки.
    /// Форма — крупный контур, по центру остаётся место для номера. Все симметричные фигуры
    /// вписываются в КВАДРАТ по центру кнопки, чтобы круг не был эллипсом, а ромб/гекс
    /// не искажались на неквадратной кнопке.</summary>
    private static void PaintShapeButton(object sender, PaintEventArgs e, int shape)
    {
        if (sender is Button btn)
            PaintShapeButton(btn, e.Graphics, shape);
    }

    private static void PaintShapeButton(Button b, Graphics g, int shape)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(b.ForeColor, 1.7f);
        // Квадрат по центру кнопки: фигура должна оставаться правильной (1:1).
        float cx = b.Width / 2f;
        float cy = b.Height / 2f;
        float side = Math.Max(10f, Math.Min(b.Width, b.Height) - 10f);
        float x = cx - side / 2f;
        float y = cy - side / 2f;
        var r = new RectangleF(x, y, side, side);
        switch (shape)
        {
            case AreaShape.Rhombus:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(r.X + r.Width / 2f, r.Y),
                    new PointF(r.Right, r.Y + r.Height / 2f),
                    new PointF(r.X + r.Width / 2f, r.Bottom),
                    new PointF(r.X, r.Y + r.Height / 2f),
                });
                break;
            case AreaShape.Circle:
                g.DrawEllipse(pen, r);
                break;
            case AreaShape.Hexagon:
                {
                    // Вертикальный гекс: ширина 0.866 × высоты (как в HexagonPoints/рендере).
                    float nrx = side * AreaShape.HexRatio / 2f;
                    var pts = new[]
                    {
                        new PointF(cx, r.Y),
                        new PointF(cx + nrx, cy - side * 0.25f),
                        new PointF(cx + nrx, cy + side * 0.25f),
                        new PointF(cx, r.Bottom),
                        new PointF(cx - nrx, cy + side * 0.25f),
                        new PointF(cx - nrx, cy - side * 0.25f),
                    };
                    g.DrawPolygon(pen, pts);
                }
                break;
            case AreaShape.Square:
                // Квадрат — 1:1.
                g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                break;
            default:
                // Прямоугольник — заметно шире, чем выше (раньше рисовался таким же
                // квадратом, как «Квадрат», и кнопки были неразличимы).
                {
                    float rw = Math.Min(b.Width - 8f, side + 8f);
                    float rh = Math.Max(8f, rw * 0.62f);
                    g.DrawRectangle(pen, cx - rw / 2f, cy - rh / 2f, rw, rh);
                }
                break;
        }
    }

    /// <summary>Обновляет подсветку кнопок в списке ручных зон без пересоздания контролов.</summary>
    private void RefreshManualZoneButtons(int selected)
    {
        foreach (var kv in _manualZoneButtons)
        {
            bool active = kv.Key == selected;
            kv.Value.BackColor = active ? Theme.Accent : Theme.InputBg;
            kv.Value.ForeColor = active ? Color.White : Theme.Text;
        }
    }

    /// <summary>Создаёт новую ручную зону с дефолтным прямоугольником в центре снимка.</summary>
    /// <summary>Локализует имена по умолчанию («Круг1», «Зона 3», «Игрок 1»); пользовательские имена не трогает.</summary>
    private static string LocalizedName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Loc.T("Зона");
        string s = name.Trim();
        foreach (var w in new[] { "Прямоугольник", "Шестиугольник", "Квадрат", "Ромб", "Круг", "Зона", "Игрок", "Пользователь" })
        {
            if (!s.StartsWith(w, StringComparison.Ordinal))
                continue;
            string tail = s.Substring(w.Length);
            bool digits = tail.Length > 0 && tail.All(char.IsDigit);
            bool spaceDigits = tail.Length > 1 && tail[0] == ' ' && tail.Substring(1).All(char.IsDigit);
            if (tail.Length == 0 || digits || spaceDigits)
                return Loc.T(w) + (digits ? " " : "") + tail;
            break;
        }
        return Loc.T(s);
    }

    private void AddManualZone()
    {
        PushUndo();
        // Зона принадлежит режиму, в котором её создали: «Панели» не смешиваются с «Фигурами».
        // Вывод сразу виден отдельно от кропа — правее/ниже, чтобы две сущности не слипались
        // и их можно было двигать по отдельности; рамка по умолчанию выключена.
        var z = LayoutSettings.NewManualZone(L.ManualZones.Count + 1, L.ZoneMode != 1);
        L.ManualZones.Add(z);
        RebuildManualZonesPanel();
        SelectItem(ManualBase + (L.ManualZones.Count - 1));
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Создаёт «подарок» — набор зон разных форм: круг, 4 ромба, шестиугольник,
    /// 3 квадрата. Каждая — отдельная область, которую пользователь сам расставит.
    /// Формы по умолчанию выстраиваются горизонтально с шагом (как фигуры на эталоне).</summary>
    private void AddRowZone()
    {
        PushUndo();
        int startIdx = L.ManualZones.Count;

        // Берём ПОСЛЕДНИЙ выставленный ряд (до 9 фигур): именно его позиции «ввода» и «вывода»
        // пользователь настроил вручную, и новый ряд должен повторять их с одним шагом смещения.
        // Только зоны «Фигур» — доп. зоны «Панелей» в ряды не входят.
        var shaped = L.ManualZones.Where(z => z.Shape != AreaShape.Rectangle && !z.PanelMode).ToList();
        int rowsDone = shaped.Count / 9;
        int tail = shaped.Count % 9;
        var template = tail >= 3
            ? shaped.Skip(rowsDone * 9).Take(tail).ToList()                 // текущий неполный ряд
            : rowsDone > 0
                ? shaped.Skip((rowsDone - 1) * 9).Take(9).ToList()          // последний полный ряд
                : shaped.Take(9).ToList();
        if (template.Count < 3)
        {
            var from777 = LayoutProfiles.Load("777");
            if (from777 != null)
                template = from777.ManualZones.Where(z => z.Shape != AreaShape.Rectangle && !z.PanelMode).Take(9).ToList();
        }
        if (template.Count >= 3)
        {
            // Один шаг смещения от позиции ряда-шаблона (2% экрана), чтобы новый ряд
            // не накладывался ровно на предыдущий.
            const float step = 0.02f;
            float dx = step;
            float dy = step;
            foreach (var t in template)
            {
                L.ManualZones.Add(new AreaConfig
                {
                    Name = string.IsNullOrWhiteSpace(t.Name) ? Loc.T("Зона") : LocalizedName(t.Name),
                    Shape = t.Shape,
                    Enabled = true,
                    ShowOutput = true,
                    CaptLeft = Math.Clamp(t.CaptLeft + dx, 0f, Math.Max(0f, 1f - t.CaptWidth)),
                    CaptTop = Math.Clamp(t.CaptTop + dy, 0f, Math.Max(0f, 1f - t.CaptHeight)),
                    CaptWidth = t.CaptWidth,
                    CaptHeight = t.CaptHeight,
                    X = Math.Clamp(t.X + dx, 0f, 1f),
                    Y = Math.Clamp(t.Y + dy, 0f, 1f),
                    Scale = t.Scale,
                    CaptScale = t.CaptScale,
                    OutW = t.OutW,
                    OutH = t.OutH,
                    AnimShow = t.AnimShow,
                    AnimHide = t.AnimHide,
                    ShowDurationMs = t.ShowDurationMs,
                    ShowSpeed = t.ShowSpeed,
                    HideDurationMs = t.HideDurationMs,
                    HideSpeed = t.HideSpeed,
                    SlideFrom = t.SlideFrom,
                    HideSlideFrom = t.HideSlideFrom,
                    Frame = t.Frame?.Clone() ?? new FrameStyle(),
                });
            }
            RebuildManualZonesPanel();
            SelectItem(ManualBase + (L.ManualZones.Count - template.Count));
            Touch();
            _canvas.Invalidate();
            return;
        }

        // Порядок: Круг, Ромб×4, Шестиугольник, Квадрат×3.
        // OutW/OutH — пиксельный размер вывода. КРОП В ПИКСЕЛЯХ КВАДРАТНЫЙ: CaptWidth*imgW == CaptHeight*imgH,
        // иначе фигуры (круг/ромб/гекс/квадрат) искажаются на канвасе и в рантайме.
        // Высота кропа 90px (на 1440) → CaptHeight=0.0625; ширина на 2560 = 0.0625*1440/2560 = 0.03515625.
        // Вывод: круг/ромб/квадрат 90×90 (1:1), вертикальный гекс — ширина 0.866 × высоты.
        const float capH = 0.0625f;                 // высота кропа (~90px на 1440)
        const float capW = 0.03515625f;             // ширина кропа (~90px на 2560) — квадрат в px
        const float hexRatio = 0.866f;
        var shapes = new List<(string Name, int Shape, float W, float H, int OutW, int OutH)>
        {
            (Loc.T("Круг"), AreaShape.Circle, capW, capH, 90, 90),
            (Loc.T("Ромб"), AreaShape.Rhombus, capW, capH, 90, 90),
            (Loc.T("Ромб"), AreaShape.Rhombus, capW, capH, 90, 90),
            (Loc.T("Ромб"), AreaShape.Rhombus, capW, capH, 90, 90),
            (Loc.T("Ромб"), AreaShape.Rhombus, capW, capH, 90, 90),
            (Loc.T("Шестиугольник"), AreaShape.Hexagon, capW * hexRatio, capH, (int)Math.Round(90 * hexRatio), 90),
            (Loc.T("Квадрат"), AreaShape.Square, capW, capH, 90, 90),
            (Loc.T("Квадрат"), AreaShape.Square, capW, capH, 90, 90),
            (Loc.T("Квадрат"), AreaShape.Square, capW, capH, 90, 90),
        };
        // Шаг между фигурами — в долях ШИРИНЫ экрана: кроп в px = 90px, шаг 90*1.15=103px → 103/2560.
        const float stepFrac = 0.03515625f * 1.15f; // ~90px шаг в долях ширины (на 2560)
        const float startX = 0.30f;                  // начать слева, чтобы ряд умещался
        for (int k = 0; k < shapes.Count; k++)
        {
            var (sname, shp, w, h, outW, outH) = shapes[k];
            var z = new AreaConfig
            {
                Name = sname + (startIdx + k + 1),
                Shape = shp,
                Enabled = true,
                ShowOutput = true,
                CaptLeft = 0.30f + k * stepFrac,
                CaptTop = 0.4f,
                CaptWidth = w,
                CaptHeight = h,
                // Выводы — тоже по порядку, с шагом, чтобы не накладывались.
                X = startX + k * stepFrac,
                Y = 0.72f,
                Scale = 1f,
                OutW = outW,
                OutH = outH,
                AnimShow = AnimKind.Slide,
                AnimHide = AnimKind.Fade,
               // Рамка по умолчанию ВЫКЛЮЧЕНА (как и у обычной новой зоны);
               // подложка у новых зон тоже выключена.
               Frame = new FrameStyle { BackdropEnabled = false },
            };
            L.ManualZones.Add(z);
        }
        RebuildManualZonesPanel();
        SelectItem(ManualBase + (L.ManualZones.Count - shapes.Count)); // выделяем первую фигуру
        Touch();
        _canvas.Invalidate();
    }

    private void RenameManualZone(int idx)
    {
        if (idx < 0 || idx >= L.ManualZones.Count)
            return;
        var old = L.ManualZones[idx].Name;
        var name = Prompt.Show(Loc.T("Имя зоны:"), Loc.T("Переименовать зону"), old);
        if (name == null)
            return;
        L.ManualZones[idx].Name = name.Trim();
        RebuildManualZonesPanel();
        Touch();
        _canvas.Invalidate();
    }

    private void DeleteManualZone(int idx)
    {
        if (idx < 0 || idx >= L.ManualZones.Count)
            return;
        if (MessageBox.Show(this, Loc.T("Удалить зону?") + "\n" + L.ManualZones[idx].Name,
                Loc.T("Удалить зону"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        PushUndo();
        L.ManualZones.RemoveAt(idx);
        RebuildManualZonesPanel();
        if (_selection >= ManualBase)
            SelectItem(SelNone);
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Удаляет выбранные объекты (кнопка Del): весь мультивыбор или одну ручную зону.
    /// Авто-объекты (панели/подношения/карта) не удаляются.</summary>
    private void DeleteSelectedObjects()
    {
        var targets = _multiSel.Count > 0
            ? new List<int>(_multiSel)
            : new List<int> { _selection };
        var zones = targets.Where(t => t >= ManualBase).ToList();
        if (zones.Count == 0)
            return;
        if (MessageBox.Show(this, Loc.F("Удалить выбранные объекты ({0})?", zones.Count),
                Loc.T("Удалить"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        PushUndo();
        // Удаляем по индексам зон, начиная с конца. Индекс зоны нормализуем по обеим базам:
        // кроп (ManualBase+i) и вывод (ManualOutBase+i) относятся к одной зоне i —
        // иначе при удалении вывода индексы «уезжают» и ничего не удаляется.
        var zoneIdx = zones
            .Select(z => z >= ManualOutBase ? z - ManualOutBase : z - ManualBase)
            .Distinct()
            .OrderByDescending(i => i)
            .ToList();
        foreach (int idx in zoneIdx)
        {
            if (idx >= 0 && idx < L.ManualZones.Count)
                L.ManualZones.RemoveAt(idx);
        }
        _multiSel.Clear();
        SelectItem(SelNone);
        RebuildManualZonesPanel();
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Строка «кнопка зоны + чекбокс видимости рамки» в блоке «Области и объекты».</summary>
    private void AddZoneVisibilityRow(FlowLayoutPanel box, Button btn, int item, Color accent,
        string label, string tooltip, Func<bool> getVisible, Action<bool> setVisible)
    {
        StyleZoneButton(btn, accent);
        btn.Text = label; // иначе кнопка пустая, пока не кликнешь
        _tooltip.SetToolTip(btn, tooltip);
        btn.Click += (_, _) => ToggleZoneMode(item);

        var vis = new NeonCheckBox
        {
            Text = Loc.T("рамка"),
            Checked = getVisible(),
            AutoSize = true,
            ForeColor = Theme.Dim,
            BackColor = Theme.Card,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(8, 0, 0, 2),
            Cursor = Cursors.Hand,
        };
        _tooltip.SetToolTip(vis, Loc.T("Показывать рамку зоны на холсте (не влияет на показ в игре)"));
        _zoneVisChecks[item switch
        {
            SelSurvivorsZone => 0,
            SelKillerZone => 1,
            SelMyZone => 2,
            _ => 3,
        }] = vis;
        vis.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            setVisible(vis.Checked);
            Touch();
            _canvas.Invalidate();
        };

        // Кнопка и её чекбокс «рамка» — в одной строке таблицей: кнопка занимает всю
        // доступную ширину, чекбокс прижат к правому краю, ничего не переносится.
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 42,
            Width = CardInner,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 0),
            BackColor = Theme.Card,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        btn.Width = 0;
        btn.Dock = DockStyle.Fill;
        vis.Dock = DockStyle.Fill;
        vis.TextAlign = ContentAlignment.MiddleLeft;
        vis.CheckAlign = ContentAlignment.MiddleLeft;
        row.Controls.Add(btn, 0, 0);
        row.Controls.Add(vis, 1, 0);
        box.Controls.Add(row);
    }

    private static void StyleZoneButton(Button b, Color accent)
    {
        b.Height = 38;
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = Theme.InputBg;
        b.ForeColor = Theme.Text;
        b.Cursor = Cursors.Hand;
        b.Margin = new Padding(0, 3, 0, 3);
        b.TextAlign = ContentAlignment.MiddleLeft;
        b.Padding = new Padding(14, 0, 0, 0);
        b.Font = Theme.Font;
        // Тонкая рамка своего цвета (как заливка при нажатии), чтобы кнопки зон различались в режиме «Панели».
        if (b is NeonButton nb) nb.BorderColor = accent;
    }

    // ------------------------------------------------------------------ выбор и детали

    private void SelectItem(int item)
    {
        ResetUndoOnce();
        // Подтверждаем незавершённый ввод в числовых полях: иначе при переключении
        // выбора введённое значение теряется/заменяется данными из модели.
        foreach (var num in new[] { _scaleBox, _posX, _posY, _showDur, _showSpd,
                                   _hideDur, _hideSpd, _sizeW, _sizeH, _duration })
            num.CommitEdit();

        // Сохраняем прокрутку правой панели: обновление деталей не должно «прыгать» экраном.
        int scrollY = _side?.VerticalScroll.Value ?? 0;

        _selection = item;
        _sync = true;

        for (int i = 0; i < 4; i++)
            _playerChecks[i].BackColor = i == item || _multiSel.Contains(i)
                ? Color.FromArgb(52, 52, 70)
                : Theme.Card;

        bool isZone = item is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone;
        _animShow.Enabled = item != SelNone && !isZone;
        _animHide.Enabled = item != SelNone && !isZone;
        _slideCombo.Enabled = item != SelNone && !isZone;
        _hideSlideCombo.Enabled = item != SelNone && !isZone;
        _scaleBox.Enabled = item != SelNone && !isZone;
        _showDur.Enabled = item != SelNone && !isZone;
        _hideDur.Enabled = item != SelNone && !isZone;
        _showSpd.Enabled = item != SelNone && !isZone;
        _hideSpd.Enabled = item != SelNone && !isZone;

        // Ряд кнопок-фигур и двухколоночная сетка «Захват|Вывод» — только для ручных зон.
        if (_shapePickRow != null)
            _shapePickRow.Visible = item >= ManualBase;
        if (_detailsGrid != null)
            _detailsGrid.Visible = item >= ManualBase;
        if (_posFieldsPanel != null)
            _posFieldsPanel.Visible = item < ManualBase;

        // Секция «Рамка» доступна для объектов, у которых есть Frame.
        var fr = FrameOf();
        _frameUi.Root.Enabled = fr != null;
        if (fr != null)
            _frameUi.Load(fr);

        // Подсветка выбранного элемента в панелях «Области»/«Объекты».
        RefreshSelectionHighlights();

        if (item is SelKiller or SelMy)
        {
            var a = item == SelKiller ? L.KillerOffering : L.MyOffering;
            _detailsTitle.Text = Loc.T(item == SelKiller ? "Подношение убийцы" : "Ваше подношение");
            _animShow.SelectedIndex = Math.Clamp(a.AnimShow, 0, AnimKind.Names.Length - 1);
            _animHide.SelectedIndex = Math.Clamp(a.AnimHide, 0, AnimKind.Names.Length - 1);
            _slideCombo.SelectedIndex = a.SlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _hideSlideCombo.SelectedIndex = a.HideSlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _scaleBox.Value = Math.Clamp((decimal)(a.Scale * 100), 50, 300);
            _showDur.Value = a.ShowDurationMs;
            _hideDur.Value = a.HideDurationMs;
            _showSpd.Value = a.ShowSpeed;
            _hideSpd.Value = a.HideSpeed;
            _posX.Value = Math.Clamp((int)(a.X * _imgW), 0, (int)_posX.Maximum);
            _posY.Value = Math.Clamp((int)(a.Y * _imgH), 0, (int)_posY.Maximum);
        }
        else if (item >= 0 && item < 4)
        {
            var p = L.Panels[item];
            _detailsTitle.Text = LocalizedName(p.Name) + (p.Hidden ? " · " + Loc.T("скрыт") : "");
            _animShow.SelectedIndex = Math.Clamp(p.AnimShow, 0, AnimKind.Names.Length - 1);
            _animHide.SelectedIndex = Math.Clamp(p.AnimHide, 0, AnimKind.Names.Length - 1);
            _slideCombo.SelectedIndex = p.SlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _hideSlideCombo.SelectedIndex = p.HideSlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _scaleBox.Value = Math.Clamp((decimal)(p.Scale * 100), 50, 300);
            _showDur.Value = p.ShowDurationMs;
            _hideDur.Value = p.HideDurationMs;
            _showSpd.Value = p.ShowSpeed;
            _hideSpd.Value = p.HideSpeed;
            _posX.Value = Math.Clamp((int)(p.X * _imgW), 0, (int)_posX.Maximum);
            _posY.Value = Math.Clamp((int)(p.Y * _imgH), 0, (int)_posY.Maximum);
        }
        else if (item == SelSurvivorsZone)
        {
            _detailsTitle.Text = Loc.T("Область всех выживших");
        }
        else if (item == SelKillerZone)
        {
            _detailsTitle.Text = Loc.T("Область подношения убийцы");
        }
        else if (item == SelMyZone)
        {
            _detailsTitle.Text = Loc.T("Область вашего подношения");
        }
        else if (item == SelMap)
        {
            var a = L.MapZone;
            _detailsTitle.Text = Loc.T("Карта");
            _animShow.SelectedIndex = Math.Clamp(a.AnimShow, 0, AnimKind.Names.Length - 1);
            _animHide.SelectedIndex = Math.Clamp(a.AnimHide, 0, AnimKind.Names.Length - 1);
            _slideCombo.SelectedIndex = a.SlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _hideSlideCombo.SelectedIndex = a.HideSlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _scaleBox.Value = Math.Clamp((decimal)(a.Scale * 100), 50, 300);
            _showDur.Value = a.ShowDurationMs;
            _hideDur.Value = a.HideDurationMs;
            _showSpd.Value = a.ShowSpeed;
            _hideSpd.Value = a.HideSpeed;
            _posX.Value = Math.Clamp((int)(a.X * _imgW), 0, (int)_posX.Maximum);
            _posY.Value = Math.Clamp((int)(a.Y * _imgH), 0, (int)_posY.Maximum);
        }
        else if (item >= ManualBase)
        {
            var z = AreaItem(item);
            if (z == null)
            {
                _detailsTitle.Text = Loc.T("ничего не выбрано");
            }
            else
            {
                bool isOut = item >= ManualOutBase;
                int zIdx = isOut ? item - ManualOutBase : item - ManualBase;
                _detailsTitle.Text = string.IsNullOrWhiteSpace(z.Name) ? Loc.T("Зона") + " " + (zIdx + 1) : LocalizedName(z.Name);
                _animShow.SelectedIndex = Math.Clamp(z.AnimShow, 0, AnimKind.Names.Length - 1);
                _animHide.SelectedIndex = Math.Clamp(z.AnimHide, 0, AnimKind.Names.Length - 1);
                _slideCombo.SelectedIndex = z.SlideFrom switch
                {
                    "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
                };
                _hideSlideCombo.SelectedIndex = z.HideSlideFrom switch
                {
                    "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
                };
                _scaleBox.Value = Math.Clamp((decimal)(z.Scale * 100), 50, 300);
                _showDur.Value = z.ShowDurationMs;
                _hideDur.Value = z.HideDurationMs;
                _showSpd.Value = z.ShowSpeed;
                _hideSpd.Value = z.HideSpeed;
                _posX.Value = Math.Clamp((int)(z.X * _imgW), 0, (int)_posX.Maximum);
                _posY.Value = Math.Clamp((int)(z.Y * _imgH), 0, (int)_posY.Maximum);
                // Обновляем подсветку кнопки в списке ручных зон (кроп-индекс).
                RefreshManualZoneButtons(ManualBase + zIdx);
                // Заполняем поля «Захват» (кроп) — только при выборе захвата (не вывода).
                if (!isOut)
                {
                    _capX.Value = Math.Clamp((int)(z.CaptLeft * _imgW), 0, (int)_capX.Maximum);
                    _capY.Value = Math.Clamp((int)(z.CaptTop * _imgH), 0, (int)_capY.Maximum);
                    _capW.Value = Math.Clamp((int)(z.CaptWidth * _imgW), 0, (int)_capW.Maximum);
                    _capH.Value = Math.Clamp((int)(z.CaptHeight * _imgH), 0, (int)_capH.Maximum);
                }
            }
        }
        else if (item == SelMapZone)
        {
            _detailsTitle.Text = Loc.T("Область карты");
        }
        else
        {
            _detailsTitle.Text = Loc.T("ничего не выбрано");
        }

        // Синхронизация списков дополнительных эффектов с выбранным объектом.
        SyncExtras();

        // Ручная зона (кроп ИЛИ вывод): показываем двухколоночную сетку «Захват | Вывод»,
        // обычный блок «Позиция и масштаб» скрываем (поля вывода/захвата в сетке).
        bool isManualZone = _selection >= ManualBase;
        if (_posFieldsPanel != null)
            _posFieldsPanel.Visible = !isManualZone;
        if (_detailsGrid != null)
            _detailsGrid.Visible = isManualZone;
        if (isManualZone)
        {
            var z = AreaItem(_selection);
            if (z != null)
            {
                _capX.Value = Math.Clamp((int)(z.CaptLeft * _imgW), 0, (int)_capX.Maximum);
                _capY.Value = Math.Clamp((int)(z.CaptTop * _imgH), 0, (int)_capY.Maximum);
                _capW.Value = Math.Clamp((int)(z.CaptWidth * _imgW), 0, (int)_capW.Maximum);
                _capH.Value = Math.Clamp((int)(z.CaptHeight * _imgH), 0, (int)_capH.Maximum);
                _capScaleBox.Value = Math.Clamp((decimal)(z.CaptScale <= 0 ? 1f : z.CaptScale) * 100, 50, 300);
                _outX.Value = Math.Clamp((int)(z.X * _imgW), 0, (int)_outX.Maximum);
                _outY.Value = Math.Clamp((int)(z.Y * _imgH), 0, (int)_outY.Maximum);
                _outW.Value = Math.Clamp(z.OutPixelsW(_imgW) > 0 ? z.OutPixelsW(_imgW) : (int)(z.CaptWidth * _imgW), 1, 4000);
                _outH.Value = Math.Clamp(z.OutPixelsH(_imgH) > 0 ? z.OutPixelsH(_imgH) : (int)(z.CaptHeight * _imgH), 1, 4000);
                _scaleBoxManual.Value = Math.Clamp((decimal)(z.Scale * 100), 50, 300);
            }
        }

        RefreshPositionLabel();
        _sync = false;
        UpdateSizeFields();
        PopShapePickHighlight();
        // Восстанавливаем прокрутку: у Panel+вложенного AutoSize-стека скролл сбрасывается,
        // когда высота содержимого меняется при выборе другого объекта (авто→ручной и т.п.).
        // Ставим восстановление через BeginInvoke — после того, как layout реально пересчитан,
        // и без условия «== 0», чтобы не «подпрыгивало» к началу.
        if (_side != null && scrollY > 0)
        {
            int y = scrollY;
            _side.BeginInvoke(() =>
            {
                _side.AutoScrollPosition = new Point(0, y);
                _side.PerformLayout();
            });
        }
        _canvas.Invalidate();
    }

    /// <summary>Копирует ShowExtras/HideExtras выбранного объекта в рабочие списки и перестраивает аккордеон.</summary>
    private void SyncExtras()
    {
        if (_selection is SelKiller or SelMy or SelMap or >= ManualBase)
        {
            var a = AreaItem(_selection);
            CopyExtras(a.ShowExtras, _detailShowExtras);
            CopyExtras(a.HideExtras, _detailHideExtras);
        }
        else if (_selection >= 0 && _selection < 4)
        {
            var p = L.Panels[_selection];
            CopyExtras(p.ShowExtras, _detailShowExtras);
            CopyExtras(p.HideExtras, _detailHideExtras);
        }
        else
        {
            _detailShowExtras.Clear();
            _detailHideExtras.Clear();
        }
        // Пересоздаём панель эффектов только если состав реально изменился:
        // иначе при каждом переключении выбора окно «прыгает» (сбрасывается прокрутка).
        if (!ExtrasEqual(_detailShowExtras, _lastExtrasShown) || !ExtrasEqual(_detailHideExtras, _lastExtrasHidden))
        {
            RebuildExtras();
            CopyExtras(_detailShowExtras, _lastExtrasShown);
            CopyExtras(_detailHideExtras, _lastExtrasHidden);
        }
    }

    private bool ExtrasEqual(List<PanelEffect> a, List<PanelEffect> b)
    {
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            var x = a[i];
            var y = b[i];
            if (x.Kind != y.Kind || x.SlideFrom != y.SlideFrom ||
                x.Intensity != y.Intensity || x.ShowDurationMs != y.ShowDurationMs ||
                x.ShowSpeed != y.ShowSpeed)
                return false;
        }
        return true;
    }

    private static void CopyExtras(List<PanelEffect> src, List<PanelEffect> dst)
    {
        dst.Clear();
        dst.AddRange(src.Select(e => e.Clone()));
    }

    // ------------------------------------------------------------------ копирование/вставка настроек объекта

    /// <summary>Копирует настройки выбранного объекта (позиция, размер, масштаб, анимация, длительности, скорости, slide, extras).</summary>
    private void CopyObjectSettings()
    {
        if (_selection is not (>= 0 and < 4) and not (SelKiller or SelMy) and not (>= ManualBase))
        {
            _copiedInfo.Text = Loc.T("Копировать можно только настройки игрока или подношения.");
            return;
        }

        if (_selection is SelKiller or SelMy or SelMap or >= ManualBase)
        {
            var a = AreaItem(_selection);
            _copied = new PanelConfig
            {
                X = a.X, Y = a.Y, Scale = a.Scale, OutW = a.OutW, OutH = a.OutH,
                AnimShow = a.AnimShow, AnimHide = a.AnimHide,
                ShowDurationMs = a.ShowDurationMs, ShowSpeed = a.ShowSpeed,
                HideDurationMs = a.HideDurationMs, HideSpeed = a.HideSpeed,
                SlideFrom = a.SlideFrom, HideSlideFrom = a.HideSlideFrom,
                ShowExtras = a.ShowExtras.Select(e => e.Clone()).ToList(),
                HideExtras = a.HideExtras.Select(e => e.Clone()).ToList(),
            };
            if (_selection >= ManualBase && _copied != null)
                _copied.CaptScale = a.CaptScale;
        }
        else
        {
            var p = L.Panels[_selection];
            _copied = new PanelConfig
            {
                X = p.X, Y = p.Y, Scale = p.Scale, OutW = p.OutW, OutH = p.OutH,
                AnimShow = p.AnimShow, AnimHide = p.AnimHide,
                ShowDurationMs = p.ShowDurationMs, ShowSpeed = p.ShowSpeed,
                HideDurationMs = p.HideDurationMs, HideSpeed = p.HideSpeed,
                SlideFrom = p.SlideFrom, HideSlideFrom = p.HideSlideFrom,
                ShowExtras = p.ShowExtras.Select(e => e.Clone()).ToList(),
                HideExtras = p.HideExtras.Select(e => e.Clone()).ToList(),
            };
        }

        _copiedInfo.Text = Loc.T("Настройки скопированы.");
        UpdateStatus(Loc.T("Настройки объекта скопированы."));
    }

    /// <summary>Вставляет скопированные настройки в выбранный объект (позиция сохраняется у цели).</summary>
    private void PasteObjectSettings()
    {
        if (_copied == null)
        {
            _copiedInfo.Text = Loc.T("Сначала скопируйте настройки объекта.");
            return;
        }
        if (_selection is not (>= 0 and < 4) and not (SelKiller or SelMy or SelMap) and not (>= ManualBase))
        {
            _copiedInfo.Text = Loc.T("Выберите объект для вставки настроек.");
            return;
        }

        var c = _copied;
        // Снимок состояния ДО вставки — чтобы Ctrl+Z вернул прежние значения.
        PushUndo();
        if (_selection is SelKiller or SelMy or SelMap or >= ManualBase)
        {
            var a = AreaItem(_selection);
            // Позицию цели не трогаем: «Вставить» переносит настройки, а не место.
            a.Scale = c.Scale; a.SetOutPixels(c.OutW, c.OutH, _imgW, _imgH);
            if (_selection >= ManualBase)
                a.CaptScale = c.CaptScale;
            a.AnimShow = c.AnimShow; a.AnimHide = c.AnimHide;
            a.ShowDurationMs = c.ShowDurationMs; a.ShowSpeed = c.ShowSpeed;
            a.HideDurationMs = c.HideDurationMs; a.HideSpeed = c.HideSpeed;
            a.SlideFrom = c.SlideFrom; a.HideSlideFrom = c.HideSlideFrom;
            a.ShowExtras = c.ShowExtras.Select(e => e.Clone()).ToList();
            a.HideExtras = c.HideExtras.Select(e => e.Clone()).ToList();
        }
        else
        {
            var p = L.Panels[_selection];
            // Позицию цели не трогаем: «Вставить» переносит настройки, а не место.
            p.Scale = c.Scale; p.SetOutPixels(c.OutW, c.OutH, _imgW, _imgH);
            p.AnimShow = c.AnimShow; p.AnimHide = c.AnimHide;
            p.ShowDurationMs = c.ShowDurationMs; p.ShowSpeed = c.ShowSpeed;
            p.HideDurationMs = c.HideDurationMs; p.HideSpeed = c.HideSpeed;
            p.SlideFrom = c.SlideFrom; p.HideSlideFrom = c.HideSlideFrom;
            p.ShowExtras = c.ShowExtras.Select(e => e.Clone()).ToList();
            p.HideExtras = c.HideExtras.Select(e => e.Clone()).ToList();
        }

        // Синхронизируем поля редактора.
        SelectItem(_selection);
        Touch();
        _canvas.Invalidate();
        _copiedInfo.Text = Loc.T("Настройки вставлены.");
        UpdateStatus(Loc.T("Настройки объекта вставлены."));
    }

    private void ToggleHelp()
    {
        _showHelp = !_showHelp;
        _canvas.Invalidate();
    }

    // ------------------------------------------------------------------ секционные копировать/вставить

    /// <summary>Источник текущего выбора: PanelConfig либо AreaConfig (для подношений и карты).</summary>
    private object CurrentTarget()
    {
        if (_selection is SelKiller or SelMy or SelMap)
            return AreaItem(_selection);
        if (_selection >= ManualBase)
            return AreaItem(_selection);
        return L.Panels[_selection];
    }

    /// <summary>FrameStyle текущего выбранного объекта (панель/область/зона).
    /// Зоны ЗАХВАТА рамки не имеют: ручной кроп (ManualBase+i) и авто-зоны захвата
    /// (SelSurvivorsZone/SelKillerZone/SelMyZone/SelMapZone) — это лишь источники кропа.
    /// Рамка применима только к ВЫВОДУ: панели (0..3), подношения (SelKiller/SelMy),
    /// карта (SelMap) и вывод ручной зоны (ManualOutBase+i).</summary>
    private FrameStyle? FrameOf()
    {
        if (_selection is SelKiller or SelMy or SelMap)
            return AreaItem(_selection).Frame;
        if (_selection is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone)
            return null; // зоны захвата в авто — рамки нет
        if (_selection is >= 0 and < 4)
            return L.Panels[_selection].Frame;
        if (_selection >= ManualBase)
            return AreaItem(_selection).Frame;   // ручная зона: ЕДИНЫЙ Frame для кропа и вывода —
                                                 // секция «Рамка» работает при выделении любого из них.
        return null;
    }

    /// <summary>Применяет значения секции «Рамка» к текущему объекту.</summary>
    private void ApplyFrameDetails()
    {
        var selected = SelectedObjects();
        if (selected.Count == 0)
            return;
        PushUndoOnce(_frameUi.Root);
        _sync = true;
        try
        {
            foreach (var o in selected)
            {
                FrameStyle? fr = o switch
                {
                    PanelConfig p => p.Frame,
                    AreaConfig a => a.Frame,
                    _ => null,
                };
                if (fr != null)
                    _frameUi.Apply(fr);
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Копирует значения FrameStyle src в dst.</summary>
    private static void ApplyFrameStyle(FrameStyle dst, FrameStyle src)
    {
        dst.BackdropEnabled = src.BackdropEnabled;
        dst.BackdropColorArgb = src.BackdropColorArgb;
        dst.BackdropAlpha = src.BackdropAlpha;
        dst.Padding = src.Padding;
        dst.CornerRadius = src.CornerRadius;
        dst.BorderEnabled = src.BorderEnabled;
        dst.BorderStyle = src.BorderStyle;
        dst.BorderWidth = src.BorderWidth;
        dst.BorderColorArgb = src.BorderColorArgb;
        dst.BorderAlpha = src.BorderAlpha;
        dst.BorderOutset = src.BorderOutset;
        dst.ShadowEnabled = src.ShadowEnabled;
        dst.ShadowColorArgb = src.ShadowColorArgb;
        dst.ShadowAlpha = src.ShadowAlpha;
        dst.ShadowOffsetX = src.ShadowOffsetX;
        dst.ShadowOffsetY = src.ShadowOffsetY;
        dst.ShadowBlur = src.ShadowBlur;
        dst.Blend = src.Blend;
    }

    private static (float X, float Y, float Scale, int OutW, int OutH) PosOf(object o) =>
        o switch
        {
            PanelConfig p => (p.X, p.Y, p.Scale, p.OutW, p.OutH),
            AreaConfig a => (a.X, a.Y, a.Scale, a.OutW, a.OutH),
            _ => (0, 0, 1, 0, 0),
        };

    private static (int AnimShow, int ShowDur, int ShowSpd, string SlideFrom, List<PanelEffect> Extras) ShowOf(object o) =>
        o switch
        {
            PanelConfig p => (p.AnimShow, p.ShowDurationMs, p.ShowSpeed, p.SlideFrom,
                p.ShowExtras.Select(e => e.Clone()).ToList()),
            AreaConfig a => (a.AnimShow, a.ShowDurationMs, a.ShowSpeed, a.SlideFrom,
                a.ShowExtras.Select(e => e.Clone()).ToList()),
            _ => (AnimKind.Fade, 400, 50, "top", new List<PanelEffect>()),
        };

    private static (int AnimHide, int HideDur, int HideSpd, string HideSlideFrom, List<PanelEffect> Extras) HideOf(object o) =>
        o switch
        {
            PanelConfig p => (p.AnimHide, p.HideDurationMs, p.HideSpeed, p.HideSlideFrom,
                p.HideExtras.Select(e => e.Clone()).ToList()),
            AreaConfig a => (a.AnimHide, a.HideDurationMs, a.HideSpeed, a.HideSlideFrom,
                a.HideExtras.Select(e => e.Clone()).ToList()),
            _ => (AnimKind.Fade, 400, 50, "top", new List<PanelEffect>()),
        };

    private void CopySection(string which)
    {
        // «Рамка» копируется с любого объекта, у которого есть Frame (панель, подношения, карта);
        // позиция/анимации — как раньше (игрок/подношение).
        if (which == "frame")
        {
            if (FrameOf() is null)
            {
                _copiedInfo.Text = Loc.T("Копировать можно только настройки игрока или подношения.");
                return;
            }
            _copiedFrame = FrameOf()!.Clone();
            _copiedInfo.Text = Loc.T("Секция скопирована.");
            UpdateStatus(Loc.T("Секция скопирована."));
            return;
        }
        if (_selection is not (>= 0 and < 4) and not (SelKiller or SelMy or SelMap) and not (>= ManualBase))
        {
            _copiedInfo.Text = Loc.T("Копировать можно только настройки игрока или подношения.");
            return;
        }
        var o = CurrentTarget();
        switch (which)
        {
            case "pos":
                _copiedPos = PosOf(o);
                break;
            case "show":
                _copiedShow = ShowOf(o);
                break;
            case "hide":
                _copiedHide = HideOf(o);
                break;
        }
        _copiedInfo.Text = Loc.T("Секция скопирована.");
        UpdateStatus(Loc.T("Секция скопирована."));
    }

    private void PasteSection(string which)
    {
        if (_selection is not (>= 0 and < 4) and not (SelKiller or SelMy or SelMap) and not (>= ManualBase))
        {
            _copiedInfo.Text = Loc.T("Выберите объект для вставки настроек.");
            return;
        }
        // Проверяем, что секция скопирована, ДО PushUndo: иначе пустая вставка клала
        // в историю снимок без изменений и зажигала кнопку «Отменить».
        bool has = which switch
        {
            "pos" => _copiedPos != null,
            "show" => _copiedShow != null,
            "hide" => _copiedHide != null,
            "frame" => _copiedFrame != null && FrameOf() != null,
            _ => false,
        };
        if (!has)
        {
            _copiedInfo.Text = Loc.T("Сначала скопируйте секцию.");
            return;
        }
        var o = CurrentTarget();
        // Снимок состояния ДО вставки — чтобы Ctrl+Z вернул прежние позицию/анимации.
        PushUndo();
        switch (which)
        {
            case "pos":
                if (_copiedPos is { } pos)
                {
                    // «Позиция и масштаб» применяем ко всем выделенным (мультивыбор) либо к одному объекту.
                    foreach (var t in _multiSel.Count > 0 ? new List<int>(_multiSel) : new List<int> { _selection })
                    {
                        if (t >= 0 && t < 4)
                        {
                            var pp = L.Panels[t];
                            pp.X = pos.X; pp.Y = pos.Y; pp.Scale = pos.Scale; pp.SetOutPixels(pos.OutW, pos.OutH, _imgW, _imgH);
                        }
                        else if (t is SelKiller or SelMy or SelMap or >= ManualBase)
                        {
                            var aa = AreaItem(t);
                            aa.X = pos.X; aa.Y = pos.Y; aa.Scale = pos.Scale; aa.SetOutPixels(pos.OutW, pos.OutH, _imgW, _imgH);
                        }
                    }
                }
                break;
            case "show":
                if (_copiedShow is { } sh)
                {
                    if (o is PanelConfig p2) { p2.AnimShow = sh.AnimShow; p2.ShowDurationMs = sh.ShowDur; p2.ShowSpeed = sh.ShowSpd; p2.SlideFrom = sh.SlideFrom; CopyExtras(sh.Extras, p2.ShowExtras); }
                    if (o is AreaConfig a2) { a2.AnimShow = sh.AnimShow; a2.ShowDurationMs = sh.ShowDur; a2.ShowSpeed = sh.ShowSpd; a2.SlideFrom = sh.SlideFrom; CopyExtras(sh.Extras, a2.ShowExtras); }
                }
                break;
            case "hide":
                if (_copiedHide is { } hd)
                {
                    if (o is PanelConfig p3) { p3.AnimHide = hd.AnimHide; p3.HideDurationMs = hd.HideDur; p3.HideSpeed = hd.HideSpd; p3.HideSlideFrom = hd.HideSlideFrom; CopyExtras(hd.Extras, p3.HideExtras); }
                    if (o is AreaConfig a3) { a3.AnimHide = hd.AnimHide; a3.HideDurationMs = hd.HideDur; a3.HideSpeed = hd.HideSpd; a3.HideSlideFrom = hd.HideSlideFrom; CopyExtras(hd.Extras, a3.HideExtras); }
                }
                break;
            case "frame":
                if (_copiedFrame is { } fr && FrameOf() is { } ff)
                    ApplyFrameStyle(ff, fr.Clone());
                break;
        }
        SelectItem(_selection);
        Touch();
        _canvas.Invalidate();
        _copiedInfo.Text = Loc.T("Секция вставлена.");
        UpdateStatus(Loc.T("Секция вставлена."));
    }

    /// <summary>Заголовок секции с маленькими квадратными кнопками «копировать/вставить» справа.</summary>
    private Control SectionHeader(string title, string which, int width = ContentW)
    {
        // Колонок под кнопки ровно столько, сколько их есть: у «Рамки» 3 (⧉, ⇪, применить всем),
        // у остальных 2. Раньше у «Позиции и масштаба» была лишняя пустая колонка 32 px —
        // иконки не прижимались к правому краю и не совпадали с «Рамкой».
        int btnCols = which == "frame" ? 3 : 2;
        var row = new TableLayoutPanel { AutoSize = false, Width = width, Height = 34, ColumnCount = 1 + btnCols, RowCount = 1, Margin = new Padding(0, 8, 0, 2) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < btnCols; i++)
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            Text = title,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 9f),
            ForeColor = Theme.Killer,
            Margin = new Padding(0),
        }, 0, 0);
        var copy = SmallSquareBtn("⧉");
        copy.Dock = DockStyle.Fill;
        _tooltip.SetToolTip(copy, Loc.T("Скопировать раздел: ") + title);
        copy.Click += (_, _) => CopySection(which);
        row.Controls.Add(copy, 1, 0);
        var paste = SmallSquareBtn("⇪");
        paste.Dock = DockStyle.Fill;
        _tooltip.SetToolTip(paste, Loc.T("Вставить раздел: ") + title);
        paste.Click += (_, _) => PasteSection(which);
        row.Controls.Add(paste, 2, 0);

        if (which == "frame")
        {
            var applyAll = SmallSquareBtn("⤢", theme: false);
            applyAll.Dock = DockStyle.Fill;
            applyAll.Height = 30;
            _tooltip.SetToolTip(applyAll, Loc.T("Применить рамку ко всем элементам профиля"));
            applyAll.Click += (_, _) =>
            {
                var src = FrameOf()?.Clone();
                if (src == null)
                    return;
                PushUndo();
                foreach (var p in L.Panels)
                    ApplyFrameStyle(p.Frame, src.Clone());
                ApplyFrameStyle(L.KillerOffering.Frame, src.Clone());
                ApplyFrameStyle(L.MyOffering.Frame, src.Clone());
                ApplyFrameStyle(L.MapZone.Frame, src.Clone());
                ApplyFrameStyle(L.SurvivorsFrame, src.Clone());
                SelectItem(_selection);
                Touch();
                _canvas.Invalidate();
                _copiedInfo.Text = Loc.T("Рамка применена ко всем.");
                UpdateStatus(Loc.T("Рамка применена ко всем."));
            };
            applyAll.Dock = DockStyle.Fill;
            row.Controls.Add(applyAll, 3, 0);
        }
        return row;
    }

    /// <summary>Квадратная кнопка-иконка; theme:false — тёмная заливка без акцента.</summary>
    private static Button SmallSquareBtn(string glyph, bool theme = true)
    {
        var b = new NeonButton
        {
            Text = glyph,
            Width = 26,
            Height = 26,
            FlatStyle = FlatStyle.Flat,
            BackColor = theme ? Color.FromArgb(52, 52, 70) : Theme.InputBg,
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 11f),
            Margin = new Padding(0, 0, Theme.Sp2, Theme.Sp2), // как у SmallButton — ровный ряд
        };
        switch (glyph)
        {
            case "⧉": Emoji.Apply(b, "clipboard", 15); break;
            case "📋": Emoji.Apply(b, "inbox", 15); break;
            case "📎": Emoji.Apply(b, "paperclip", 14); break;
            case "🗑": Emoji.Apply(b, "trash", 14); break;
            case "📂": Emoji.Apply(b, "folder", 12); break;
            case "✎": Emoji.Apply(b, "pencil", 13); break;
            case "✕": Emoji.Apply(b, "cross", 12); break;
            case "⇪": Emoji.Apply(b, "inbox", 15); break;
        }
        return b;
    }

    /// <summary>Рисует подсказку об управлении поверх картинки — слева сверху по угловому маркеру.</summary>
    private void DrawHelpOverlay(Graphics g)
    {
        if (!_showHelp)
            return;
        using var font = new Font("Segoe UI", 9f);
        using var titleFont = new Font("Segoe UI Semibold", 9.5f);
        using var accent = new SolidBrush(Theme.Accent);
        using var dim = new SolidBrush(Theme.Dim);
        using var text = new SolidBrush(Theme.Text);
        using var fill = new SolidBrush(Color.FromArgb(215, 18, 18, 26));
        using var border = new Pen(Color.FromArgb(90, Theme.Accent));

        var lines = new[]
        {
            Loc.T("Клик по объекту — выбрать объект и перетащить"),
            Loc.T("Повторный клик в ту же точку — следующий слой под курсором"),
            Loc.T("Рамка — тянет за углы: размер"),
            Loc.T("Квадратик в правом нижнем углу — размер/масштаб (тянуть)"),
            Loc.T("ЛКМ+Shift — тянуть за грань"),
            Loc.T("Стрелки ←↑→↓ — смещение на 1 px"),
            Loc.T("Shift+стрелки — смещение на 10 px"),
            Loc.T("Ctrl+колесо — зум снимка"),
            Loc.T("Ctrl+Z / Ctrl+Shift+Z — отмена/возврат"),
            Loc.T("ПКМ — отменить выделение области"),
        };
        float w = 330;
        float h = 20 + lines.Length * 18 + 12;
        float x = 12, y = 12;
        g.FillRectangle(fill, x, y, w, h);
        g.DrawRectangle(border, x, y, w, h);
        g.DrawString(Loc.T("Управление редактором"), titleFont, accent, x + 10, y + 8);
        for (int i = 0; i < lines.Length; i++)
            g.DrawString(lines[i], font, i == 0 || i == 5 ? dim : text, x + 10, y + 28 + i * 18);
    }

    private void ApplyDetails()
    {
        if (_sync || _selection == SelNone || _selection is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone)
            return;
        PushUndoOnce(_animShow);

        int animShow = Math.Max(0, _animShow.SelectedIndex);
        int animHide = Math.Max(0, _animHide.SelectedIndex);
        string slide = _slideCombo.SelectedIndex switch
        {
            1 => "bottom", 2 => "left", 3 => "right", _ => "top",
        };
        string hideSlide = _hideSlideCombo.SelectedIndex switch
        {
            1 => "bottom", 2 => "left", 3 => "right", _ => "top",
        };
        float scale = (float)(_selection >= ManualBase ? _scaleBoxManual.Value : _scaleBox.Value) / 100f;
        float captScale = _selection >= ManualBase ? (float)_capScaleBox.Value / 100f : 1f;
        int showDur = (int)_showDur.Value;
        int showSpd = (int)_showSpd.Value;
        int hideDur = (int)_hideDur.Value;
        int hideSpd = (int)_hideSpd.Value;

        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
            {
                if (o is AreaConfig a)
                {
                    a.AnimShow = animShow;
                    a.AnimHide = animHide;
                    a.SlideFrom = slide;
                    a.HideSlideFrom = hideSlide;
                    a.Scale = scale;
                    if (_selection >= ManualBase)
                        a.CaptScale = captScale;
                    a.ShowDurationMs = showDur;
                    a.ShowSpeed = showSpd;
                    a.HideDurationMs = hideDur;
                    a.HideSpeed = hideSpd;
                    a.ShowExtras = _detailShowExtras.Select(e => e.Clone()).ToList();
                    a.HideExtras = _detailHideExtras.Select(e => e.Clone()).ToList();
                }
                else if (o is PanelConfig p)
                {
                    p.AnimShow = animShow;
                    p.AnimHide = animHide;
                    p.SlideFrom = slide;
                    p.HideSlideFrom = hideSlide;
                    p.Scale = scale;
                    p.ShowDurationMs = showDur;
                    p.ShowSpeed = showSpd;
                    p.HideDurationMs = hideDur;
                    p.HideSpeed = hideSpd;
                    p.ShowExtras = _detailShowExtras.Select(e => e.Clone()).ToList();
                    p.HideExtras = _detailHideExtras.Select(e => e.Clone()).ToList();
                }
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        UpdateSizeFields();
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Поля позиции X/Y (px) <-> доли экспрана.</summary>
    private void SetPosFields(float x, float y)
    {
        if (_imgW <= 0 || _imgH <= 0)
            return;
        _sync = true;
        _posX.Value = Math.Clamp((int)(x * _imgW), (int)_posX.Minimum, (int)_posX.Maximum);
        _posY.Value = Math.Clamp((int)(y * _imgH), (int)_posY.Minimum, (int)_posY.Maximum);
        _sync = false;
    }

    /// <summary>Поле «Масштаб»: у зон с заданными OutW/OutH масштаб игнорировался
    /// (размер вывода шёл от пикселей). Сбрасываем пиксельный размер, чтобы масштаб работал,
    /// и сразу перерисовываем канвас.</summary>
    /// <summary>Дельта масштаба (+10/-10 %): пропорционально меняет размер вывода у всех выделенных.</summary>
    private void OnScaleDelta(decimal delta)
    {
        if (_sync) return;
        var field = _selection >= ManualBase ? _scaleBoxManual : _scaleBox;
        PushUndoOnce(field);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
            {
                if (o is AreaConfig a)
                {
                    float prev = a.Scale <= 0 ? 1f : a.Scale;
                    float next = Math.Clamp(prev + (float)delta / 100f, 0.5f, 3f);
                    int nw = a.OutPixelsW(_imgW), nh = a.OutPixelsH(_imgH);
                    if (nw > 0 && nh > 0 && Math.Abs(next - prev) > 1e-4f)
                    {
                        float k = next / prev;
                        nw = Math.Clamp((int)Math.Round(nw * k), 1, 4000);
                        nh = Math.Clamp((int)Math.Round(nh * k), 1, 4000);
                    }
                    a.SetOutPixels(nw, nh, _imgW, _imgH);
                    a.Scale = next;
                }
                else if (o is PanelConfig p)
                {
                    float prev = p.Scale <= 0 ? 1f : p.Scale;
                    float next = Math.Clamp(prev + (float)delta / 100f, 0.5f, 3f);
                    int nw = p.OutPixelsW(_imgW), nh = p.OutPixelsH(_imgH);
                    if (nw > 0 && nh > 0 && Math.Abs(next - prev) > 1e-4f)
                    {
                        float k = next / prev;
                        nw = Math.Clamp((int)Math.Round(nw * k), 1, 4000);
                        nh = Math.Clamp((int)Math.Round(nh * k), 1, 4000);
                    }
                    p.SetOutPixels(nw, nh, _imgW, _imgH);
                    p.Scale = next;
                }
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        UpdateSizeFields();
        Touch();
        _canvas.Invalidate();
    }

    private void OnScaleChanged()
    {
        if (_sync || _selection == SelNone || _imgW <= 0 || _imgH <= 0)
            return;
        var field = _selection >= ManualBase ? _scaleBoxManual : _scaleBox;
        PushUndoOnce(field);
        float scale = Math.Clamp((float)field.Value / 100f, 0.5f, 3f);

        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
            {
                if (o is AreaConfig a)
                {
                    float prev = a.Scale <= 0 ? 1f : a.Scale;
                    int nw = a.OutPixelsW(_imgW), nh = a.OutPixelsH(_imgH);
                    if (nw > 0 && nh > 0 && Math.Abs(scale - prev) > 1e-4f)
                    {
                        float k = scale / prev;
                        nw = Math.Clamp((int)Math.Round(nw * k), 1, 4000);
                        nh = Math.Clamp((int)Math.Round(nh * k), 1, 4000);
                    }
                    a.SetOutPixels(nw, nh, _imgW, _imgH);
                    a.Scale = scale;
                }
                else if (o is PanelConfig p)
                {
                    float prev = p.Scale <= 0 ? 1f : p.Scale;
                    int nw = p.OutPixelsW(_imgW), nh = p.OutPixelsH(_imgH);
                    if (nw > 0 && nh > 0 && Math.Abs(scale - prev) > 1e-4f)
                    {
                        float k = scale / prev;
                        nw = Math.Clamp((int)Math.Round(nw * k), 1, 4000);
                        nh = Math.Clamp((int)Math.Round(nh * k), 1, 4000);
                    }
                    p.SetOutPixels(nw, nh, _imgW, _imgH);
                    p.Scale = scale;
                }
            }

            if (_selection >= ManualBase)
            {
                var a = AreaItem(_selection);
                _outW.Value = Math.Clamp(a.OutPixelsW(_imgW) > 0 ? a.OutPixelsW(_imgW) : (int)(a.CaptWidth * _imgW), 1, 4000);
                _outH.Value = Math.Clamp(a.OutPixelsH(_imgH) > 0 ? a.OutPixelsH(_imgH) : (int)(a.CaptHeight * _imgH), 1, 4000);
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }

        UpdateSizeFields();
        Touch();
        _canvas.Invalidate();
    }

    private void OnPosChanged(bool x, bool useOut = false)
    {
        if (_sync || _imgW <= 0 || _imgH <= 0) return;
        if (_selection == SelNone || _selection is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone) return;
        if (useOut && _selection < ManualBase) return;
        var field = useOut ? (x ? _outX : _outY) : (x ? _posX : _posY);
        PushUndoOnce(field);
        float v = Math.Clamp((float)field.Value / (x ? _imgW : _imgH), 0f, 1f);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
            {
                switch (o)
                {
                    case PanelConfig p when !useOut:
                        if (x) p.X = v; else p.Y = v;
                        break;
                    case AreaConfig a:
                        if (x) a.X = v; else a.Y = v;
                        break;
                }
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Дельта позиции (+500/-300): сдвиг всех выделенных на столько пикселей.</summary>
    private void OnPosDelta(bool x, bool useOut, decimal delta)
    {
        if (_imgW <= 0 || _imgH <= 0) return;
        var field = useOut ? (x ? _outX : _outY) : (x ? _posX : _posY);
        PushUndoOnce(field);
        float d = (float)delta / (x ? _imgW : _imgH);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
            {
                switch (o)
                {
                    case PanelConfig p when !useOut:
                        if (x) p.X = Math.Clamp(p.X + d, 0f, 1f);
                        else p.Y = Math.Clamp(p.Y + d, 0f, 1f);
                        break;
                    case AreaConfig a:
                        if (x) a.X = Math.Clamp(a.X + d, 0f, 1f);
                        else a.Y = Math.Clamp(a.Y + d, 0f, 1f);
                        break;
                }
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Поля колонки «Вывод»: размер панели вывода (OutW/OutH).</summary>
    private void OnOutSizeChanged(bool x)
    {
        if (_sync || _selection is SelNone or SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone || _selection < ManualBase || _imgW <= 0 || _imgH <= 0)
            return;
        var field = x ? _outW : _outH;
        PushUndoOnce(field);
        int v = (int)Math.Clamp(field.Value, 1, 4000);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
                if (o is AreaConfig a)
                {
                    int nw = x ? v : a.OutPixelsW(_imgW);
                    int nh = x ? a.OutPixelsH(_imgH) : v;
                    a.SetOutPixels(nw, nh, _imgW, _imgH);
                }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Дельта размера вывода (+60/-40): ко всем выделенным зонам.</summary>
    private void OnOutSizeDelta(bool x, decimal delta)
    {
        var field = x ? _outW : _outH;
        PushUndoOnce(field);
        int d = (int)delta;
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
                if (o is AreaConfig a)
                {
                    int nw = x ? Math.Clamp(a.OutPixelsW(_imgW) + d, 1, 4000) : a.OutPixelsW(_imgW);
                    int nh = x ? a.OutPixelsH(_imgH) : Math.Clamp(a.OutPixelsH(_imgH) + d, 1, 4000);
                    a.SetOutPixels(nw, nh, _imgW, _imgH);
                }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Поля колонки «Захват»: позиция зоны захвата (CaptLeft/CaptTop).</summary>
    private void OnCaptPosChanged(bool x)
    {
        if (_sync || _imgW <= 0 || _imgH <= 0) return;
        if (_selection is < ManualBase or >= ManualOutBase) return;
        var field = x ? _capX : _capY;
        PushUndoOnce(field);
        float v = Math.Clamp((float)field.Value / (x ? _imgW : _imgH), 0f, 1f);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
                if (o is AreaConfig a)
                {
                    if (x) a.CaptLeft = Math.Clamp(v, 0f, Math.Max(0f, 1f - a.CaptWidth));
                    else a.CaptTop = Math.Clamp(v, 0f, Math.Max(0f, 1f - a.CaptHeight));
                }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Дельта позиции захвата: сдвиг зон на указанное число пикселей.</summary>
    private void OnCaptPosDelta(bool x, decimal delta)
    {
        if (_imgW <= 0 || _imgH <= 0) return;
        var field = x ? _capX : _capY;
        PushUndoOnce(field);
        float d = (float)delta / (x ? _imgW : _imgH);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
                if (o is AreaConfig a)
                {
                    if (x) a.CaptLeft = Math.Clamp(a.CaptLeft + d, 0f, Math.Max(0f, 1f - a.CaptWidth));
                    else a.CaptTop = Math.Clamp(a.CaptTop + d, 0f, Math.Max(0f, 1f - a.CaptHeight));
                }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Поля колонки «Захват»: размер зоны захвата (CaptWidth/CaptHeight).</summary>
    private void OnCaptSizeChanged(bool x)
    {
        if (_sync || _selection is < ManualBase or >= ManualOutBase || _imgW <= 0 || _imgH <= 0)
            return;
        var field = x ? _capW : _capH;
        PushUndoOnce(field);
        float v = (float)field.Value / (x ? _imgW : _imgH);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
                if (o is AreaConfig a)
                {
                    if (x) a.CaptWidth = Math.Clamp(v, 0.002f, Math.Max(0.002f, 1f - a.CaptLeft));
                    else a.CaptHeight = Math.Clamp(v, 0.002f, Math.Max(0.002f, 1f - a.CaptTop));
                }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Дельта размера захвата (+40/-40): ко всем выделенным зонам.</summary>
    private void OnCaptSizeDelta(bool x, decimal delta)
    {
        var field = x ? _capW : _capH;
        PushUndoOnce(field);
        float d = (float)delta / (x ? _imgW : _imgH);
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
                if (o is AreaConfig a)
                {
                    if (x) a.CaptWidth = Math.Clamp(a.CaptWidth + d, 0.002f, Math.Max(0.002f, 1f - a.CaptLeft));
                    else a.CaptHeight = Math.Clamp(a.CaptHeight + d, 0.002f, Math.Max(0.002f, 1f - a.CaptTop));
                }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Копирует параметры захвата (X, Y, ширина, высота, масштаб) выбранной ручной зоны
    /// во внутренний буфер. Копировать можно и с кропа, и с вывода — зона одна.</summary>
    private void CopyCaptureParams()
    {
        if (_selection < ManualBase)
        {
            _copiedInfo.Text = Loc.T("Выберите кроп или вывод ручной зоны.");
            return;
        }
        var a = AreaItem(_selection);
        if (a == null) return;
        _capClipboard.Add((a.CaptLeft, a.CaptTop, a.CaptWidth, a.CaptHeight,
            a.CaptScale <= 0 ? 1f : a.CaptScale));
        UpdateStatus(Loc.F("Захват скопирован в буфер ({0}).", _capClipboard.Count));
    }

    /// <summary>Вставляет параметры захвата из буфера в выбранную ручную зону (кроп).
    /// Буфер не очищается — можно вставить в несколько зон подряд.</summary>
    private void PasteCaptureParams()
    {
        if (_selection < ManualBase)
        {
            _copiedInfo.Text = Loc.T("Выберите кроп или вывод ручной зоны.");
            return;
        }
        if (_capClipboard.Count == 0)
        {
            _copiedInfo.Text = Loc.T("Буфер захвата пуст.");
            return;
        }
        var a = AreaItem(_selection);
        if (a == null) return;
        var s = _capClipboard[^1];
        PushUndo();
        a.CaptLeft = Math.Clamp(s.Left, 0f, Math.Max(0f, 1f - s.Width));
        a.CaptTop = Math.Clamp(s.Top, 0f, Math.Max(0f, 1f - s.Height));
        a.CaptWidth = Math.Clamp(s.Width, 0.002f, Math.Max(0.002f, 1f - s.Left));
        a.CaptHeight = Math.Clamp(s.Height, 0.002f, Math.Max(0.002f, 1f - s.Top));
        a.CaptScale = s.Scale;
        SyncDetailFields();
        Touch();
        _canvas.Invalidate();
        UpdateStatus(Loc.T("Параметры захвата вставлены."));
    }

    /// <summary>Копирует параметры вывода (позиция, масштаб, размер) выбранной ручной зоны.</summary>
    private void CopyOutputParams()
    {
        if (_selection < ManualBase)
        {
            _copiedInfo.Text = Loc.T("Выберите кроп или вывод ручной зоны.");
            return;
        }
        var a = AreaItem(_selection);
        if (a == null) return;
        _outClipboard.Add((a.X, a.Y, a.Scale <= 0 ? 1f : a.Scale, a.OutW, a.OutH));
        UpdateStatus(Loc.F("Вывод скопирован в буфер ({0}).", _outClipboard.Count));
    }

    /// <summary>Вставляет параметры вывода из буфера в выбранную ручную зону.
    /// Буфер не очищается — можно вставить в несколько зон подряд.</summary>
    private void PasteOutputParams()
    {
        if (_selection < ManualBase)
        {
            _copiedInfo.Text = Loc.T("Выберите кроп или вывод ручной зоны.");
            return;
        }
        if (_outClipboard.Count == 0)
        {
            _copiedInfo.Text = Loc.T("Буфер вывода пуст.");
            return;
        }
        var a = AreaItem(_selection);
        if (a == null) return;
        var s = _outClipboard[^1];
        PushUndo();
        a.X = Math.Clamp(s.X, 0f, 1f);
        a.Y = Math.Clamp(s.Y, 0f, 1f);
        a.Scale = Math.Clamp(s.Scale <= 0 ? 1f : s.Scale, 0.5f, 3f);
        a.SetOutPixels(Math.Clamp(s.OutW, 0, 4000), Math.Clamp(s.OutH, 0, 4000), _imgW, _imgH);
        SyncDetailFields();
        Touch();
        _canvas.Invalidate();
        UpdateStatus(Loc.T("Параметры вывода вставлены."));
    }

    /// <summary>Подтягивает поля «Захват/Вывод/Позиция» к текущей модели: после перетаскивания,
    /// ресайза, вставки значения видны сразу. Поле в фокусе не трогаем, чтобы не мешать вводу.</summary>
    private void SyncDetailFields()
    {
        if (_imgW <= 0 || _imgH <= 0 || _selection == SelNone)
            return;
        if (_selection >= ManualBase)
        {
            var a = AreaItem(_selection);
            if (a == null) return;
            _sync = true;
            try
            {
                if (!_capX.Focused) _capX.Value = Math.Clamp((int)(a.CaptLeft * _imgW), 0, (int)_capX.Maximum);
                if (!_capY.Focused) _capY.Value = Math.Clamp((int)(a.CaptTop * _imgH), 0, (int)_capY.Maximum);
                if (!_capW.Focused) _capW.Value = Math.Clamp((int)(a.CaptWidth * _imgW), 0, (int)_capW.Maximum);
                if (!_capH.Focused) _capH.Value = Math.Clamp((int)(a.CaptHeight * _imgH), 0, (int)_capH.Maximum);
                if (!_capScaleBox.Focused)
                    _capScaleBox.Value = Math.Clamp((decimal)((a.CaptScale <= 0 ? 1f : a.CaptScale) * 100), 50, 300);
                if (!_outX.Focused) _outX.Value = Math.Clamp((int)(a.X * _imgW), 0, (int)_outX.Maximum);
                if (!_outY.Focused) _outY.Value = Math.Clamp((int)(a.Y * _imgH), 0, (int)_outY.Maximum);
                if (!_outW.Focused) _outW.Value = Math.Clamp(a.OutPixelsW(_imgW) > 0 ? a.OutPixelsW(_imgW) : (int)(a.CaptWidth * _imgW), 1, 4000);
                if (!_outH.Focused) _outH.Value = Math.Clamp(a.OutPixelsH(_imgH) > 0 ? a.OutPixelsH(_imgH) : (int)(a.CaptHeight * _imgH), 1, 4000);
                if (!_scaleBoxManual.Focused)
                    _scaleBoxManual.Value = Math.Clamp((decimal)((a.Scale <= 0 ? 1f : a.Scale) * 100), 50, 300);
            }
            finally
            {
                _sync = false;
            }
        }
        else if (_selection is >= 0 and < 4)
        {
            var p = L.Panels[_selection];
            _sync = true;
            try
            {
                if (!_posX.Focused) _posX.Value = Math.Clamp((int)(p.X * _imgW), 0, (int)_posX.Maximum);
                if (!_posY.Focused) _posY.Value = Math.Clamp((int)(p.Y * _imgH), 0, (int)_posY.Maximum);
                if (!_scaleBox.Focused)
                    _scaleBox.Value = Math.Clamp((decimal)((p.Scale <= 0 ? 1f : p.Scale) * 100), 50, 300);
            }
            finally
            {
                _sync = false;
            }
            UpdateSizeFields();
        }
    }

    /// <summary>Меняет форму выбранной зоны (ромб/круг/шестиугольник/квадрат/прямоугольник).
    /// Захват и вывод подгоняются под правильные пропорции формы (центр сохраняется),
    /// иначе форма искажалась бы исходным прямоугольником зоны. При возврате в «Прямоугольник»
    /// восстанавливается прежний свободный прямоугольник зоны (а если его не было —
    /// область раскрывается в прямоугольник пропорций стандартной зоны). Ресайз после этого
    /// снова свободный, Shift сохраняет пропорции.</summary>
    private void SetZoneShape(int shape)
    {
        if (_selection is < ManualBase)
            return;
        var a = AreaItem(_selection);
        if (a == null) return;
        if (a.Shape == shape)
            return;
        PushUndo();
        int oldShape = a.Shape;
        if (oldShape == AreaShape.Rectangle && _imgW > 0 && _imgH > 0)
        {
            // Запоминаем свободную геометрию прямоугольника, чтобы вернуть её обратно.
            int ow0 = a.OutPixelsW(_imgW), oh0 = a.OutPixelsH(_imgH);
            _freeZoneGeom[a] = (a.CaptLeft, a.CaptTop, a.CaptWidth, a.CaptHeight,
                ow0 > 0 || oh0 > 0, ow0, oh0);
        }
        a.Shape = shape;
        if (shape == AreaShape.Rectangle)
        {
            if (_freeZoneGeom.TryGetValue(a, out var free))
            {
                a.CaptLeft = free.L;
                a.CaptTop = free.T;
                a.CaptWidth = free.W;
                a.CaptHeight = free.H;
                if (free.OutExplicit)
                    a.SetOutPixels(free.OutW, free.OutH, _imgW, _imgH);
            }
            else
            {
                WidenToRectangle(a);
            }
            _freeZoneGeom.Remove(a);
            ClearZoneCropCache();
        }
        else if (_imgW > 0 && _imgH > 0)
        {
            FitAreaToShape(a, shape);
        }
        PopShapePickHighlight();
        if (_selection is >= ManualBase)
            SyncDetailFields();
        Touch();
        _canvas.Invalidate();
    }

    /// <summary>Раскрывает область формы (круг/квадрат/ромб/гекс) в прямоугольник, когда
    /// прежний прямоугольник зоны не запомнен: высота сохраняется, ширина — пропорций
    /// стандартной зоны «Создать зону» (0.2×0.12 кадра, т.е. заметно шире высоты; в пределах
    /// снимка). Вывод (если задан явно) тоже расширяется до этих пропорций.</summary>
    private void WidenToRectangle(AreaConfig a)
    {
        if (_imgW <= 0 || _imgH <= 0)
            return;
        // Пропорции прямоугольника новой зоны (AddManualZone: 0.2×0.12 в долях кадра).
        float aspect = (0.20f * _imgW) / Math.Max(1f, 0.12f * _imgH);
        float px = a.CaptLeft * _imgW;
        float py = a.CaptTop * _imgH;
        float pw = Math.Max(2f, a.CaptWidth * _imgW);
        float ph = Math.Max(2f, a.CaptHeight * _imgH);
        float w = Math.Min(_imgW, ph * aspect);
        float h = ph;
        float x = Math.Clamp(px + (pw - w) / 2f, 0f, Math.Max(0f, _imgW - w));
        float y = Math.Clamp(py, 0f, Math.Max(0f, _imgH - h));
        a.CaptLeft = x / _imgW;
        a.CaptTop = y / _imgH;
        a.CaptWidth = w / _imgW;
        a.CaptHeight = h / _imgH;

        int ow = a.OutPixelsW(_imgW), oh = a.OutPixelsH(_imgH);
        if (ow > 0 || oh > 0)
        {
            float sc = a.Scale <= 0 ? 1f : a.Scale;
            float bw = Math.Max(6f, a.CaptWidth * _imgW);
            float bh = Math.Max(6f, a.CaptHeight * _imgH);
            int nh = oh > 0 ? oh : (int)Math.Round(bh * sc);
            int nw = (int)Math.Round(Math.Max(1, nh) * aspect);
            if (ow <= 0 && oh <= 0)
                nw = (int)Math.Round(bw * sc);
            a.SetOutPixels(Math.Max(1, nw), Math.Max(1, nh), _imgW, _imgH);
        }
        ClearZoneCropCache();
    }

    /// <summary>Подгоняет захват и явно заданный вывод ручной зоны под правильные пропорции
    /// формы (AreaShape.Fit: центр сохраняется, размер вписывается в прежний прямоугольник).</summary>
    private void FitAreaToShape(AreaConfig a, int shape)
    {
        var capPx = new RectangleF(a.CaptLeft * _imgW, a.CaptTop * _imgH,
            a.CaptWidth * _imgW, a.CaptHeight * _imgH);
        var fitCap = AreaShape.Fit(shape, capPx);
        a.CaptLeft = Math.Clamp(fitCap.X / _imgW, 0f, 1f);
        a.CaptTop = Math.Clamp(fitCap.Y / _imgH, 0f, 1f);
        a.CaptWidth = Math.Min(1f - a.CaptLeft, Math.Max(0.002f, fitCap.Width / _imgW));
        a.CaptHeight = Math.Min(1f - a.CaptTop, Math.Max(0.002f, fitCap.Height / _imgH));

        // Явный размер вывода (OutW/OutH/OutFrac) тоже приводим к пропорциям формы.
        int ow = a.OutPixelsW(_imgW), oh = a.OutPixelsH(_imgH);
        if (ow > 0 || oh > 0)
        {
            float sc = a.Scale <= 0 ? 1f : a.Scale;
            float bw = Math.Max(6f, a.CaptWidth * _imgW);
            float bh = Math.Max(6f, a.CaptHeight * _imgH);
            float w = ow > 0 ? ow : bw * sc;
            float h = oh > 0 ? oh : bh * sc;
            var fitOut = AreaShape.Fit(shape, new RectangleF(0, 0, w, h));
            a.SetOutPixels(Math.Max(1, (int)Math.Round(fitOut.Width)),
                Math.Max(1, (int)Math.Round(fitOut.Height)), _imgW, _imgH);
        }
        ClearZoneCropCache();
    }

    /// <summary>Подсветка активной кнопки-формы в секции «Выбранный объект».</summary>
    private void PopShapePickHighlight()
    {
        if (_shapeButtons == null) return;
        int active = SelNone;
        if (_selection >= ManualBase)
            active = AreaItem(_selection)?.Shape ?? AreaShape.Rectangle;
        foreach (var kv in _shapeButtons)
        {
            bool on = kv.Key == active;
            kv.Value.BackColor = on ? Theme.Accent : Theme.InputBg;
            kv.Value.ForeColor = on ? Color.White : Theme.Text;
        }
    }

    private void SetPhaseFields(int showDur, int showSpd, int hideDur, int hideSpd)
    {
        _sync = true;
        _showDur.Value = Math.Clamp(showDur, 0, 3000);
        _showSpd.Value = Math.Clamp(showSpd, 0, 100);
        _hideDur.Value = Math.Clamp(hideDur, 0, 3000);
        _hideSpd.Value = Math.Clamp(hideSpd, 0, 100);
        _sync = false;
    }

    /// <summary>Изменение размеров (px): зоны — размер снимка, объекты — размер вывода.</summary>
    private void OnSizeChanged()
    {
        if (_sync || _selection == SelNone || _imgW <= 0 || _imgH <= 0)
            return;

        PushUndoOnce(_sizeW);
        int w = (int)_sizeW.Value;
        int h = (int)_sizeH.Value;

        if (_selection is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone)
        {
            if (_selection == SelSurvivorsZone)
            {
                L.CaptWidth = Math.Clamp((float)w / _imgW, 0.002f, Math.Max(0.002f, 1f - L.CaptLeft));
                L.CaptHeight = Math.Clamp((float)h / _imgH, 0.002f, Math.Max(0.002f, 1f - L.CaptTop));
                L.RowStepFrac = L.CaptHeight / Math.Max(1, L.Rows);
                L.RowHeightFrac = L.RowStepFrac * 0.89f;
            }
            else if (_selection == SelKillerZone)
            {
                var k = L.KillerOffering;
                k.CaptWidth = Math.Clamp((float)w / _imgW, 0.002f, Math.Max(0.002f, 1f - k.CaptLeft));
                k.CaptHeight = Math.Clamp((float)h / _imgH, 0.002f, Math.Max(0.002f, 1f - k.CaptTop));
            }
            else if (_selection == SelMyZone)
            {
                var m = L.MyOffering;
                m.CaptWidth = Math.Clamp((float)w / _imgW, 0.002f, Math.Max(0.002f, 1f - m.CaptLeft));
                m.CaptHeight = Math.Clamp((float)h / _imgH, 0.002f, Math.Max(0.002f, 1f - m.CaptTop));
            }
            else
            {
                var m = L.MapZone;
                m.CaptWidth = Math.Clamp((float)w / _imgW, 0.002f, Math.Max(0.002f, 1f - m.CaptLeft));
                m.CaptHeight = Math.Clamp((float)h / _imgH, 0.002f, Math.Max(0.002f, 1f - m.CaptTop));
            }
        }
        else if (_selection >= ManualBase && _selection < ManualOutBase)
        {
            // Кроп ручной зоны: поля «Ширина/Высота» меняют РАЗМЕР ЗАХВАТА у всех выделенных зон.
            // Размеры свободные (форма следует за зоной); идеальные пропорции даёт Shift-ресайз.
            _sync = true;
            try
            {
                foreach (var o in SelectedObjects())
                    if (o is AreaConfig a)
                    {
                        a.CaptWidth = Math.Clamp((float)w / _imgW, 0.002f, Math.Max(0.002f, 1f - a.CaptLeft));
                        a.CaptHeight = Math.Clamp((float)h / _imgH, 0.002f, Math.Max(0.002f, 1f - a.CaptTop));
                    }
                SyncDetailFields();
            }
            finally
            {
                _sync = false;
            }
        }
        else
        {
            // Панели и зоны вывода: размер вывода у всех выделенных (свободно, без блокировки
            // пропорций — Shift применяется только при ресайзе мышью).
            _sync = true;
            try
            {
                foreach (var o in SelectedObjects())
                {
                    if (o is PanelConfig p) { p.SetOutPixels(w, h, _imgW, _imgH); }
                    else if (o is AreaConfig a) { a.SetOutPixels(w, h, _imgW, _imgH); }
                }
                SyncDetailFields();
            }
            finally
            {
                _sync = false;
            }
        }

        Touch();
        RefreshPositionLabel();
        _canvas.Invalidate();
    }

    /// <summary>Дельта размеров (+50/-20): ко всем выделенным, где применимо.</summary>
    private void OnSizeDelta(bool x, decimal delta)
    {
        if (_imgW <= 0 || _imgH <= 0) return;
        PushUndoOnce(x ? _sizeW : _sizeH);
        int d = (int)delta;
        bool zonesCrop = _selection >= ManualBase && _selection < ManualOutBase;
        _sync = true;
        try
        {
            foreach (var o in SelectedObjects())
            {
                if (o is PanelConfig p)
                {
                    int nw = x ? Math.Clamp(p.OutPixelsW(_imgW) + d, 1, 4000) : p.OutPixelsW(_imgW);
                    int nh = x ? p.OutPixelsH(_imgH) : Math.Clamp(p.OutPixelsH(_imgH) + d, 1, 4000);
                    p.SetOutPixels(nw, nh, _imgW, _imgH);
                }
                else if (o is AreaConfig a)
                {
                    if (zonesCrop)
                    {
                        if (x) a.CaptWidth = Math.Clamp(a.CaptWidth + (float)delta / _imgW, 0.002f, Math.Max(0.002f, 1f - a.CaptLeft));
                        else a.CaptHeight = Math.Clamp(a.CaptHeight + (float)delta / _imgH, 0.002f, Math.Max(0.002f, 1f - a.CaptTop));
                    }
                    else
                    {
                        int nw = x ? Math.Clamp(a.OutPixelsW(_imgW) + d, 1, 4000) : a.OutPixelsW(_imgW);
                        int nh = x ? a.OutPixelsH(_imgH) : Math.Clamp(a.OutPixelsH(_imgH) + d, 1, 4000);
                        a.SetOutPixels(nw, nh, _imgW, _imgH);
                    }
                }
            }
            SyncDetailFields();
        }
        finally
        {
            _sync = false;
        }
        Touch();
        RefreshPositionLabel();
        _canvas.Invalidate();
    }

    /// <summary>Актуализирует поля «Ширина/Высота, px» под текущий выбор.</summary>
    private void UpdateSizeFields()
    {
        if (_selection == SelNone || _imgW <= 0)
        {
            _sizeW.Enabled = _sizeH.Enabled = false;
            return;
        }
        _sizeW.Enabled = _sizeH.Enabled = true;
        var (w, h) = SelectionSize(_selection);
        _sync = true;
        _sizeW.Value = Math.Clamp(w, (int)_sizeW.Minimum, (int)_sizeW.Maximum);
        _sizeH.Value = Math.Clamp(h, (int)_sizeH.Minimum, (int)_sizeH.Maximum);
        _sync = false;
    }

    private (int W, int H) SelectionSize(int item)
    {
        if (item == SelSurvivorsZone)
            return (Math.Max(1, (int)(L.CaptWidth * _imgW)), Math.Max(1, (int)(L.CaptHeight * _imgH)));
        if (item is SelKillerZone or SelMyZone or SelMapZone)
        {
            var z = item == SelKillerZone ? KillerZoneImage()
                : item == SelMyZone ? MyZoneImage()
                : MapZoneImage();
            return (Math.Max(1, (int)z.Width), Math.Max(1, (int)z.Height));
        }
        if (item >= ManualBase && item < ManualOutBase)
        {
            // Кроп ручной зоны: показываем размер ЗАХВАТА (CaptWidth/CaptHeight в px).
            var a = AreaItem(item);
            return (Math.Max(1, (int)(a.CaptWidth * _imgW)), Math.Max(1, (int)(a.CaptHeight * _imgH)));
        }
        var r = PanelRectImage(item);
        return (Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height));
    }

    /// <summary>Плей: демонстрация анимации по текущему снимку и областям (через MainForm).</summary>
    private void PlayPreview()
    {
        if (_image == null)
        {
            MessageBox.Show(this, Loc.T("Сначала выберите снимок (Снять экран / Открыть PNG…)."),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // «Захват» (жёлтая группа) — снимок, из которого Play берёт содержимое областей.
        int srcIdx = _captureSlotIndex >= 0 ? _captureSlotIndex : _slotIndex;
        string? path = null;
        var bmp = (srcIdx >= 0 && srcIdx < SlotCount ? _slotImages[srcIdx] : null) ?? _image;
        if (bmp != null)
        {
            try
            {
                path = Path.Combine(Path.GetTempPath(), "dbdvibe_play_source.png");
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            catch (Exception)
            {
                path = null;
            }
        }

        _playPreview?.Invoke(path);
        UpdateStatus(Loc.F("Демонстрация: снимок {0}, анимация по областям.", srcIdx));
    }

    /// <summary>Раздел «Отображение»: только прозрачность и длительность показа на экране (без скорости анимации).</summary>
    private Control BuildDisplaySection()
    {
        _opacity.Minimum = 0;
        _opacity.Maximum = 100;
        _opacity.AutoSize = false;
        _opacity.Height = 28;
        _opacity.Width = 160;
        _opacity.BackColor = Theme.Card;
        _opacity.Value = Math.Clamp((int)(L.EffectiveOpacity * 100f), 0, 100);
        _opacity.ValueChanged += (_, _) =>
        {
            if (_sync)
                return; // программная установка (переключение профиля/отмена) не делает профиль изменённым
            float v = _opacity.Value / 100f;
            // Значение принадлежит активному режиму (Авто/Ручное) — у каждого своя непрозрачность.
            if (L.ZoneMode == 1)
                L.ManualOpacity = v;
            else
                L.AutoOpacity = v;
            L.Opacity = v; // совместимость со старыми профилями
            _settings.Opacity = v;
            _opacityValue.Text = $"{_opacity.Value}%";
            // Непрозрачность — часть профиля: помечаем профиль изменённым, чтобы
            // сохранение произошло кнопкой «Сохранить» (а не молча при движении).
            MarkProfileDirty();
        };
        _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.AutoSize = false;
        _opacityValue.Width = 44;
        _opacityValue.Height = 28;
        _opacityValue.ForeColor = Theme.Dim;
        _opacityValue.Font = Theme.Small;
        // Правое выравнивание: «100%» упирается в правый край колонки полей (как числовые поля ниже).
        _opacityValue.TextAlign = ContentAlignment.MiddleRight;

        _duration.Minimum = 0;
        _duration.Maximum = 600;
        _duration.AutoSize = false;
        _duration.Width = 90;
        _duration.Height = 28;
        _duration.BackColor = Theme.InputBg;
        _duration.ForeColor = Theme.Text;
        _duration.Value = Math.Clamp((L.EffectiveShowDurationMs + 999) / 1000, 0, 600);
        _duration.ValueChanged += (_, _) =>
        {
            if (_sync)
                return; // программная установка (переключение профиля/отмена) не делает профиль изменённым
            int ms = (int)_duration.Value * 1000;
            // Время показа тоже своё у каждого режима.
            if (L.ZoneMode == 1)
                L.ManualShowDurationMs = ms;
            else
                L.AutoShowDurationMs = ms;
            L.ShowDurationMs = ms; // совместимость со старыми профилями
            _settings.ShowDurationMs = ms;
            MarkProfileDirty();
        };

        _sharpness.Minimum = 0;
        _sharpness.Maximum = 100;
        _sharpness.Width = 90;
        _sharpness.BackColor = Theme.InputBg;
        _sharpness.ForeColor = Theme.Text;
        _sharpness.Value = Math.Clamp(L.Sharpness, 0, 100);
        _sharpness.ValueChanged += (_, _) =>
        {
            if (_sync) return;
            L.Sharpness = (int)_sharpness.Value;
            MarkProfileDirty();
        };

        _resampler.Items.AddRange(new object[] { Loc.T("Бикубик"), Loc.T("Lanczos") });
        _resampler.Width = 150;
        _resampler.BackColor = Theme.InputBg;
        _resampler.ForeColor = Theme.Text;
        _resampler.FlatStyle = FlatStyle.Flat;
        _resampler.SelectedIndex = L.Resampler == 1 ? 1 : 0;
        _tooltip.SetToolTip(_resampler, Loc.T("Бикубик: мягче и быстрее. Lanczos: резче и детальнее, но чуть дороже — считается один раз на захват, не на кадр."));
        _resampler.SelectedIndexChanged += (_, _) =>
        {
            if (_sync) return;
            L.Resampler = _resampler.SelectedIndex == 1 ? 1 : 0;
            MarkProfileDirty();
        };

        _sharpMode.Items.AddRange(new object[] { Loc.T("Unsharp"), Loc.T("CAS") });
        _sharpMode.Width = 150;
        _sharpMode.BackColor = Theme.InputBg;
        _sharpMode.ForeColor = Theme.Text;
        _sharpMode.FlatStyle = FlatStyle.Flat;
        _sharpMode.SelectedIndex = L.SharpMode == 1 ? 1 : 0;
        _tooltip.SetToolTip(_sharpMode, Loc.T("Unsharp — обычная резкость (может давать ореолы). CAS — адаптивная: усиливает края без ореолов, лучше для мелких иконок."));
        _sharpMode.SelectedIndexChanged += (_, _) =>
        {
            if (_sync) return;
            L.SharpMode = _sharpMode.SelectedIndex == 1 ? 1 : 0;
            MarkProfileDirty();
        };

        _btnPlay.Text = Loc.T("▶ Воспроизвести");
        // На всю ширину блока (как строки настроек выше).
        _btnPlay.Width = CardInner;
        _btnPlay.Height = 38;
        _btnPlay.Margin = new Padding(0, 4, 0, 0);
        _btnPlay.FlatStyle = FlatStyle.Flat;
        _btnPlay.BackColor = Theme.Accent;
        _btnPlay.ForeColor = Color.White;
        _btnPlay.Font = Theme.FontBold;
        _btnPlay.Cursor = Cursors.Hand;
        _btnPlay.Click += (_, _) => PlayPreview();
        _tooltip.SetToolTip(_btnPlay, Loc.T("Показать превью анимации объектов по снимку"));

        var stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Card,
            Margin = new Padding(0, 0, 0, 4),
        };
        stack.Controls.Add(DisplayRow(Loc.T("Непрозрачность (0 = прозрачно):"), SliderPair(_opacity, _opacityValue)));
        stack.Controls.Add(DisplayRow(Loc.T("Показ на экране, сек (0 = всегда):"), _duration));
        stack.Controls.Add(DisplayRow(Loc.T("Резкость (0–100):"), _sharpness));
        stack.Controls.Add(DisplayRow(Loc.T("Метод резкости:"), _sharpMode));
        stack.Controls.Add(DisplayRow(Loc.T("Масштабирование:"), _resampler));
        stack.Controls.Add(_btnPlay);
        return stack;
    }

    /// <summary>Строка «слайдер + значение»: слайдер тянется на всю колонку поля, значение
    /// прижато к её правому краю — правый край совпадает с числовыми полями ниже.</summary>
    private static Control SliderPair(Control bar, Label value)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = Theme.Card,
            Tag = "sliderPair",
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bar.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        bar.Margin = new Padding(0);
        row.Controls.Add(bar, 0, 0);
        value.Anchor = AnchorStyles.Left;
        value.Margin = new Padding(0);
        row.Controls.Add(value, 1, 0);
        return row;
    }

    private static Control DisplayRow(string label, Control input)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 40,
            Width = CardInner,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = Theme.Card,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Text,
            Margin = new Padding(0),
        }, 0, 0);
        input.Dock = DockStyle.Fill;
        input.Width = 1;
        if (input is NumericUpDown)
        {
            input.Margin = new Padding(8, 0, 0, 0);
            row.Controls.Add(FieldSkin.Wrap(input), 1, 0);
        }
        else if (input is NeonCombo)
        {
            // Список (NeonCombo) — ровно в колонке числовых полей: отступ 12 и высота 34
            // (как у FieldSkin.Wrap), иначе он был на 4 px левее и выше соседних полей.
            input.Margin = new Padding(12, 3, 0, 3);
            row.Controls.Add(input, 1, 0);
        }
        else if (ReferenceEquals(input.Tag, "sliderPair"))
        {
            // Слайдер: свой отступ 4 + внутренние 8 px трека = 12 px, как у полей;
            // правый край подписи значения — по правому краю колонки полей.
            input.Margin = new Padding(4, 0, 0, 0);
            row.Controls.Add(input, 1, 0);
        }
        else
        {
            input.Margin = new Padding(8, 0, 0, 0);
            row.Controls.Add(input, 1, 0);
        }
        return row;
    }

    private void RefreshKillerInfo()
    {
        // Текст зоны с % размера экрана убран по требованию — подпись остаётся пустой
        // и скрыта, чтобы не занимать строку в карточке «Области и объекты».
        _killerInfo.Text = "";
        _killerInfo.Visible = false;
    }

    /// <summary>
    /// Синхронизирует элементы «Отображения» (непрозрачность и время показа)
    /// с активным профилем: значение берётся из профиля (источник истины).
    /// </summary>
    private void RefreshDisplayControls()
    {
        _sync = true;
        _opacity.Value = Math.Clamp((int)(L.EffectiveOpacity * 100f), _opacity.Minimum, _opacity.Maximum);
        _opacityValue.Text = $"{_opacity.Value}%";
        _duration.Value = Math.Clamp((L.EffectiveShowDurationMs + 999) / 1000,
            (int)_duration.Minimum, (int)_duration.Maximum);
        _sharpness.Value = Math.Clamp(L.Sharpness, (int)_sharpness.Minimum, (int)_sharpness.Maximum);
        if (_resampler.Items.Count > 0)
            _resampler.SelectedIndex = L.Resampler == 1 && _resampler.Items.Count > 1 ? 1 : 0;
        if (_sharpMode.Items.Count > 0)
            _sharpMode.SelectedIndex = L.SharpMode == 1 && _sharpMode.Items.Count > 1 ? 1 : 0;
        _settings.Opacity = L.EffectiveOpacity;
        _settings.ShowDurationMs = L.EffectiveShowDurationMs;
        _sync = false;
    }

    // ------------------------------------------------------------------ дополнительные эффекты (аккордеон «Эффект +»)

    /// <summary>Компактная кнопка «+ Эффект» для одной колонки (появление или исчезание).</summary>
    private Control BuildExtrasMini(FlowLayoutPanel panel)
    {
        var box = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            // Без правого отступа: кнопка и блоки эффектов идут ровно по внутренней ширине карточки.
            Margin = new Padding(0, 0, 0, 2),
            BackColor = Theme.Card,
        };
        var btn = SmallButton("+ " + Loc.T("Эффект"), primary: false);
        btn.Width = HalfCardInner;
        // SmallButton несёт правый отступ 8 px — без него кнопка ровно по внутренней ширине
        // карточки (272), иначе коробка AutoSize раздувалась до 280 и карточка вылезала на 308.
        btn.Margin = new Padding(0, 0, 0, Theme.Sp2);
        _tooltip.SetToolTip(btn, Loc.T("Добавить дополнительный эффект (затем блок под кнопкой)"));
        btn.Click += (_, _) =>
        {
            bool show = ReferenceEquals(panel, _extrasPanel);
            var list = show ? _detailShowExtras : _detailHideExtras;
            list.Add(new PanelEffect { Kind = AnimKind.Fade });
            ApplyDetails();
            panel.Controls.Add(BuildEffectBlock(panel, list, list.Count - 1, show));
            RebindDeleteButtons(panel, list, show);
        };
        box.Controls.Add(btn);
        box.Controls.Add(panel);
        return box;
    }

    /// <summary>Переименовывает «Эффект N» и перепривязывает удаление (после +/−).</summary>
    private void RebindDeleteButtons(FlowLayoutPanel panel, List<PanelEffect> list, bool show)
    {
        // Подписи «Эффект N» пересоздаются вместе с блоками; здесь пересобираем без Clear,
        // только чтобы обновить номера на уже существующих блоках.
        for (int i = 0; i < list.Count && i < panel.Controls.Count; i++)
        {
            var box = panel.Controls[i] as FlowLayoutPanel;
            if (box == null || box.Controls.Count == 0 || box.Controls[0] is not FlowLayoutPanel head)
                continue;
            if (head.Controls.Count > 0 && head.Controls[0] is Label label)
                label.Text = Loc.F("Эффект {0}", i + 1);
        }
    }

    /// <summary>
    /// Полная пересборка блоков эффектов (при смене выбранного объекта). При +/−
    /// используется инкрементальное добавление, чтобы окно не прыгало.
    /// </summary>
    private void RebuildExtras()
    {
        RebuildExtrasPanel(_extrasPanel, _detailShowExtras, show: true);
        RebuildExtrasPanel(_hideExtrasPanel, _detailHideExtras, show: false);
    }

    private void RebuildExtrasPanel(FlowLayoutPanel panel, List<PanelEffect> list, bool show)
    {
        panel.SuspendLayout();
        panel.Controls.Clear();
        for (int i = 0; i < list.Count; i++)
            panel.Controls.Add(BuildEffectBlock(panel, list, i, show));
        panel.ResumeLayout(true);
    }

    /// <summary>Один блок эффекта: «Эффект N» + тип + направление Slide + кнопка «−».</summary>
    private Control BuildEffectBlock(FlowLayoutPanel panel, List<PanelEffect> list, int index, bool show)
    {
        var effect = list[index];

        // Внутренняя ширина блока = внутренняя ширина карточки-колонки (272) − padding 8+8.
        // Ряды эффекта — таблицы фиксированной ширины 256: подпись 96 + поле; раньше
        // поля-обёртки FieldSkin.Wrap имели ширину панели по умолчанию (200), блок
        // расползался до 301 и выталкивал соседнюю колонку за край карточки.
        const int blockInner = HalfCardInner - 16; // 256
        const int fxLabelW = 96;

        var box = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 4, 8, 4),
            Margin = new Padding(0, 0, 0, Theme.Sp2),
            BackColor = Color.FromArgb(52, 52, 70),
        };

        TableLayoutPanel MakeRow(string label, Control input)
        {
            var row = new TableLayoutPanel
            {
                AutoSize = false,
                Width = blockInner,
                Height = 30,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 2, 0, 0),
                BackColor = Color.FromArgb(52, 52, 70),
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, fxLabelW));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.Controls.Add(new Label
            {
                Text = label,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Theme.Text,
                Margin = new Padding(0),
            }, 0, 0);
            input.Dock = DockStyle.Fill;
            input.Margin = new Padding(0, 2, 0, 2);
            row.Controls.Add(input, 1, 0);
            return row;
        }

        var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 2) };
        head.Controls.Add(new Label
        {
            Text = Loc.F("Эффект {0}", index + 1),
            AutoSize = true,
            ForeColor = Theme.Accent,
            Font = new Font("Segoe UI Semibold", 9f),
            Margin = new Padding(0, 5, 10, 0),
        });
        var del = new NeonButton
        {
            Text = "−",
            Width = 26,
            Height = 26,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(70, 50, 50),
            ForeColor = Color.FromArgb(255, 150, 150),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 0),
        };
        _tooltip.SetToolTip(del, Loc.T("Удалить этот эффект"));
        del.Click += (_, _) =>
        {
            // Удаляем эффект и пересобираем панель: индексы оставшихся блоков сдвинулись,
            // по-другому корректно перенумеровать кнопки «−» нельзя. Удаление — редкое действие,
            // пересборка здесь не даёт заметного прыжка.
            list.RemoveAt(index);
            ApplyDetails();
            RebuildExtrasPanel(panel, list, show);
            RebindDeleteButtons(panel, list, show);
        };
        head.Controls.Add(del);
        box.Controls.Add(head);

        // Ряд «направление Slide» — постоянный, скрывается для не-Slide типов.
        var dir = new WheelBox();
        dir.Items.AddRange(new object[] { Loc.T("сверху"), Loc.T("снизу"), Loc.T("слева"), Loc.T("справа") });
        dir.SelectedIndex = effect.SlideFrom switch
        {
            "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
        };
        dir.BackColor = Theme.InputBg;
        dir.ForeColor = Theme.Text;
        dir.FlatStyle = FlatStyle.Flat;
        dir.SelectedIndexChanged += (_, _) =>
        {
            effect.SlideFrom = dir.SelectedIndex switch
            {
                1 => "bottom", 2 => "left", 3 => "right", _ => "top",
            };
            ApplyDetails();
        };
        var dirRow = MakeRow(Loc.T("Направление:"), dir);

        // Ряд «сила» (0..100) — настраиваемый параметр эффекта; для None/частиц скрыт.
        var intensity = new FocusWheel { Minimum = 0, Maximum = 100, Width = 90, Height = 28 };
        intensity.Value = Math.Clamp(effect.Intensity, 0, 100);
        intensity.ValueChanged += (_, _) =>
        {
            effect.Intensity = (int)intensity.Value;
            ApplyDetails();
        };
        var intensityRow = MakeRow(Loc.T("Сила, %:"), FieldSkin.Wrap(intensity));

        // Ряд «длительность, мс» (0 = по умолчанию как у панели).
        var dur = new FocusWheel { Minimum = 0, Maximum = 5000, Increment = 100, Width = 90, Height = 28 };
        dur.Value = Math.Clamp(effect.ShowDurationMs, 0, 5000);
        dur.ValueChanged += (_, _) =>
        {
            effect.ShowDurationMs = (int)dur.Value;
            ApplyDetails();
        };
        var durRow = MakeRow(Loc.T("Длит., мс:"), FieldSkin.Wrap(dur));

        // Ряд «скорость, %» (0 = по умолчанию как у панели).
        var speed = new FocusWheel { Minimum = 0, Maximum = 100, Width = 90, Height = 28 };
        speed.Value = Math.Clamp(effect.ShowSpeed, 0, 100);
        speed.ValueChanged += (_, _) =>
        {
            effect.ShowSpeed = (int)speed.Value;
            ApplyDetails();
        };
        var speedRow = MakeRow(Loc.T("Скорость:"), FieldSkin.Wrap(speed));

        // Ряд «тип»: при переключении поля направление Slide показываем/скрываем
        // без пересоздания всего блока (нет дерганья и потери фокуса).
        var kind = new WheelBox();
        kind.Items.AddRange(AnimKind.Names.Select(n => (object)Loc.T(n)).ToArray());
        kind.SelectedIndex = Math.Clamp(effect.Kind, 0, AnimKind.Names.Length - 1);
        kind.Width = blockInner; // по ширине блока, как и ряды ниже
        kind.BackColor = Theme.InputBg;
        kind.ForeColor = Theme.Text;
        kind.FlatStyle = FlatStyle.Flat;
        kind.SelectedIndexChanged += (_, _) =>
        {
            effect.Kind = Math.Max(0, kind.SelectedIndex);
            ApplyDetails();
            RefreshEffectKind(effect, dirRow, intensityRow, durRow, speedRow);
        };
        box.Controls.Add(kind);
        box.Controls.Add(dirRow);
        box.Controls.Add(intensityRow);
        box.Controls.Add(durRow);
        box.Controls.Add(speedRow);

        RefreshEffectKind(effect, dirRow, intensityRow, durRow, speedRow);
        return box;
    }

    /// <summary>
    /// Приводит видимость и значения блока эффекта в соответствие с текущим типом.
    /// Не пересоздаёт панель — только скрывает/показывает ряды, поэтому окно не дёргается.
    /// </summary>
    private static void RefreshEffectKind(PanelEffect effect, Control dirRow, Control intensityRow,
        Control durRow, Control speedRow)
    {
        bool isSlide = effect.Kind == AnimKind.Slide;
        // Настройки показываем для любых ненулевых типов, включая частицы:
        // у звёзд/искр/дыма работают Сила (яркость), Длительность и Скорость.
        bool hasSettings = effect.Kind != AnimKind.None;
        dirRow.Visible = isSlide;
        intensityRow.Visible = hasSettings;
        durRow.Visible = hasSettings;
        speedRow.Visible = hasSettings;
    }

    // ------------------------------------------------------------------ профили

    private void ReloadProfiles()
    {
        _sync = true;
        _profileCombo.Items.Clear();
        var names = LayoutProfiles.List();
        foreach (var n in names)
            _profileCombo.Items.Add(n);
        int idx = names.IndexOf(_settings.ActiveLayout);
        _profileCombo.SelectedIndex = idx >= 0 ? idx : (names.Count > 0 ? 0 : -1);
        _sync = false;
    }

    /// <summary>Синхронизирует UI переключателя режима зон с моделью раскладки.
    /// Нужно после загрузки профиля: иначе кнопки и авто-блок оставались в прежнем режиме.</summary>
    private void SyncZoneModeUi()
    {
        bool manual = L.ZoneMode == 1;
        if (_btnZoneAuto != null && _btnZoneManual != null)
        {
            _btnZoneAuto.BackColor = manual ? Theme.InputBg : Theme.Accent;
            _btnZoneAuto.ForeColor = manual ? Theme.Text : Color.White;
            _btnZoneManual.BackColor = manual ? Theme.Accent : Theme.InputBg;
            _btnZoneManual.ForeColor = manual ? Color.White : Theme.Text;
        }
        if (_autoZoneBlock != null)
            _autoZoneBlock.Visible = !manual;
        RebuildManualZonesPanel();
    }

    private void OnProfileChanged()
    {
        if (_sync || _profileCombo.SelectedItem is not string name)
            return;
        var layout = LayoutProfiles.Load(name);
        if (layout == null)
            return;

        _settings.Layout = layout;
        _settings.Layout.Normalize();
        _settings.ActiveLayout = name;
        // Профиль в «Фигурах» без зон не должен выглядеть пустым: даём заготовку зоны
        // (как при переключении на «Фигуры») и сохраняем её в профиль.
        if (_settings.Layout.EnsureFigureZone() && !LayoutProfiles.IsBase(name))
            LayoutProfiles.Save(name, layout.Clone());
        // Режим областей — часть профиля: берём его из загруженной раскладки как есть.
        _savedLayout = layout.Clone();
        // Смена профиля — загрузка: несохранённых правок больше нет.
        _dirty = false;
        // Непрозрачность/время показа — часть профиля: применяем к настройкам приложения.
        _settings.Opacity = L.Opacity;
        _settings.ShowDurationMs = L.ShowDurationMs;
        // Активный профиль запоминаем сразу — чтобы выбор пережил закрытие редактора.
        _settings.Save();
        _apply();
        RefreshDirty();

        _sync = true;
        for (int i = 0; i < 4; i++)
        {
            _playerChecks[i].Text = LocalizedName(L.Panels[i].Name);
            _playerChecks[i].Checked = !L.Panels[i].Hidden;
        }
        _killerShowCheck.Checked = L.KillerOffering.Enabled;
        _myShowCheck.Checked = L.MyOffering.Enabled;
        _mapShowCheck.Checked = L.MapZone.Enabled;
        _sync = false;

        // Режим зон — часть профиля: переключаем UI (кнопки/авто-блок), иначе
        // в ручном профиле продолжали показываться поля авто-режима.
        SyncZoneModeUi();
        RefreshDisplayControls();
        RefreshKillerInfo();
        RestoreZoneFromLayout();
        SelectItem(_selection);
        _canvas.Invalidate();
        UpdateStatus(Loc.F("Профиль «{0}» загружен.", name));
    }

    private void SaveProfile()
    {
        // «Базовый» — эталон: сохранить его нельзя. Спрашиваем, куда сохранить правки:
        // в новый профиль (создаём) или отмена. Никаких автоматических профилей.
        if (LayoutProfiles.IsBase(_settings.ActiveLayout))
        {
            string newName = LayoutProfiles.NextFreeName();
            var r = MessageBox.Show(this,
                Loc.F("«{0}» — базовый профиль, сохранить его нельзя.\nСоздать профиль «{1}» и сохранить правки в него?",
                    LayoutProfiles.BaseName, newName),
                Loc.T("Сохранить как новый профиль"),
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r != DialogResult.Yes)
                return;
            if (!LayoutProfiles.Save(newName, L.Clone()))
                return;
            _settings.ActiveLayout = newName;
            _savedLayout = L.Clone();
            _dirty = false;
            RefreshDirty();
            ReloadProfiles();
            UpdateStatus(Loc.F("Профиль «{0}» создан и сохранён.", newName));
            return;
        }

        SyncProfileNow(); // пишет и активный профиль, и конфиг (непрозрачность/время показа)
        _savedLayout = L.Clone();
        _dirty = false;
        RefreshDirty();
        ReloadProfiles();
        UpdateStatus(Loc.F("Профиль «{0}» сохранён.", _settings.ActiveLayout));
    }

    /// <summary>
    /// Помечает профиль изменённым (кнопка «Сохранить» активируется), без undo-снимков.
    /// Никаких автосозданий профилей: «Базовый» тоже помечается изменённым,
    /// а при «Сохранить» пользователь сам решает, в какой профиль писать.
    /// </summary>
    private void MarkProfileDirty()
    {
        _dirty = true;
        RefreshDirty();
    }

    /// <summary>
    /// Синхронизирует непрозрачность и время показа активного профиля с настройками
    /// приложения (источник истины — профиль) и сразу сохраняет профиль и конфиг.
    /// Вызывается из «Сохранить»; «Базовый» — эталон, его файл не перезаписываем.
    /// </summary>
    private void SyncProfileNow()
    {
        if (string.IsNullOrWhiteSpace(_settings.ActiveLayout))
            return;
        L.Opacity = _settings.Opacity = L.Opacity;
        L.ShowDurationMs = _settings.ShowDurationMs = L.ShowDurationMs;
        if (!LayoutProfiles.IsBase(_settings.ActiveLayout))
        {
            LayoutProfiles.Save(_settings.ActiveLayout, L.Clone());
            _savedLayout = L.Clone();
        }
        _settings.Save();
    }

    private void CreateNewProfile()
    {
        string initial = LayoutProfiles.NextFreeName();
        string? name = Prompt.Show(Loc.T("Название профиля"), Loc.T("Создать новый профиль"), initial);
        if (string.IsNullOrWhiteSpace(name))
            return;

        name = name.Trim();
        // Новый профиль не наследует зоны текущей раскладки, но и пустым не остаётся:
        // в ручном режиме сразу лежит заготовка зоны — как при первом переключении
        // на «Фигуры». Иначе холст и воспроизведение пустые, и это выглядит как поломка.
        var empty = EmptyLayout();
        empty.EnsureFigureZone();
        LayoutProfiles.Save(name, empty);
        _settings.ActiveLayout = name;
        _settings.Layout = empty;
        _savedLayout = empty.Clone();
        _undoStack.Clear();
        _redoStack.Clear();
        _dirty = false; // новый профиль уже сохранён на диске — кнопка «Сохранить» гаснет
        RefreshDirty();
        SelectItem(SelNone);
        SyncZoneModeUi();
        _canvas.Invalidate();
        ReloadProfiles();
        _settings.Save();
        UpdateStatus(Loc.F("Профиль «{0}» создан.", name));
    }

    /// <summary>Пустая раскладка для нового профиля: ручной режим, ни одной зоны.</summary>
    private static LayoutSettings EmptyLayout()
    {
        var l = new LayoutSettings { ZoneMode = 1 };
        l.ManualZones.Clear();
        l.Normalize();
        return l;
    }

    private void RenameProfile()
    {
        if (_profileCombo.SelectedItem is not string old)
            return;
        if (LayoutProfiles.IsBase(old))
        {
            MessageBox.Show(this, Loc.F("«{0}» — базовый профиль, его нельзя переименовать.", LayoutProfiles.BaseName), Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string? name = Prompt.Show(Loc.T("Название профиля"), Loc.T("Переименовать профиль"), old);
        if (string.IsNullOrWhiteSpace(name))
            return;

        name = name.Trim();
        if (!LayoutProfiles.Rename(old, name))
        {
            MessageBox.Show(this, Loc.T("Профиль с таким именем уже существует."), Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _settings.ActiveLayout = name;
        ReloadProfiles();
        UpdateStatus(Loc.F("Профиль переименован в «{0}».", name));
    }

    private void DeleteProfile()
    {
        if (_profileCombo.SelectedItem is not string name)
            return;
        if (LayoutProfiles.IsBase(name))
        {
            MessageBox.Show(this, Loc.F("«{0}» — базовый профиль, его нельзя удалить.", LayoutProfiles.BaseName), Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, Loc.F("Удалить профиль «{0}»?", name), Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        LayoutProfiles.Delete(name);
        _settings.ActiveLayout = LayoutProfiles.BaseName;
        var baseLayout = LayoutProfiles.Load(LayoutProfiles.BaseName);
        if (baseLayout != null)
        {
            _settings.Layout = baseLayout;
            _settings.Layout.Normalize();
            _savedLayout = _settings.Layout.Clone();
        }
        SyncZoneModeUi();
        _settings.Save();
        RefreshDirty();
        ReloadProfiles();
        RestoreZoneFromLayout();
        SelectItem(_selection);
        _canvas.Invalidate();
    }

    /// <summary>
    /// Помечает раскладку изменённой после любого действия в редакторе.
    /// «Сохранить» включается, только когда есть реальные несохранённые правки.
    /// Снимок для Undo (Ctrl+Z) кладётся один раз в начале перетаскивания/изменения,
    /// а не на каждое движение мыши.
    /// </summary>
    private void Touch()
    {
        _dirty = true;
        RefreshDirty();
        // Любое изменение раскладки делает ранее вырезанные кропы ручных зон неактуальными
        // (позиция/размер/форма могли поменяться) — сбрасываем кэш.
        ClearZoneCropCache();

        // Во время перетаскивания состояние для отмены (до первого изменения) уже
        // зафиксировано в MouseDown/StartDragMove/StartDragZone — здесь его НЕ кладём,
        // только помечаем, что реальное изменение произошло. _undoPushed=true ставится
        // и для зон-областей (там _dragging не форсится, чтобы клик оставался кликом).
        if (_dragging || _undoPushed)
        {
            _undoPushed = true;
            _gestureChanged = true;
        }
        else
        {
            PushUndo();
        }
        // Поля должны показывать актуальные значения сразу после перетаскивания/ресайза.
        SyncDetailFields();
    }

    /// <summary>Сохраняет текущее состояние раскладки в стек Undo (с ограничением истории).</summary>
    private void PushUndo()
    {
        _undoStack.Add(L.Clone());
        if (_undoStack.Count > 100)
            _undoStack.RemoveAt(0);
        _redoStack.Clear();
        RefreshUndoButtons();
    }

    private void Undo()
    {
        if (_undoStack.Count == 0)
            return;
        _redoStack.Add(L.Clone());
        L = _undoStack[^1]; // восстановить
        _undoStack.RemoveAt(_undoStack.Count - 1);
        // Отмена прерывает текущее перетаскивание/рисование — иначе следующий
        // Touch() не положит снимок в историю (из-за _dragging && _undoPushed).
        _dragging = false;
        _undoPushed = false;
        CancelZoneMode(silent: true);
        AfterHistoryRestore();
    }

    private void Redo()
    {
        if (_redoStack.Count == 0)
            return;
        _undoStack.Add(L.Clone());
        L = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _dragging = false;
        _undoPushed = false;
        CancelZoneMode(silent: true);
        AfterHistoryRestore();
    }

    /// <summary>Перерисовка/пересборка UI после Undo/Redo.</summary>
    private void AfterHistoryRestore()
    {
        // Dirty должен отражать фактическое отличие от сохранённого профиля: если после
        // Undo/Redo раскладка снова совпала с _savedLayout — «Сохранить» гаснет.
        _dirty = !LayoutEquals(_settings.Layout, _savedLayout);
        RefreshUndoButtons();
        _sync = true;
        for (int i = 0; i < 4; i++)
        {
            _playerChecks[i].Text = LocalizedName(L.Panels[i].Name);
            _playerChecks[i].Checked = !L.Panels[i].Hidden;
        }
        _killerShowCheck.Checked = L.KillerOffering.Enabled;
        _myShowCheck.Checked = L.MyOffering.Enabled;
        _mapShowCheck.Checked = L.MapZone.Enabled;
        _sync = false;
        RefreshKillerInfo();
        RefreshDisplayControls();
        RefreshDirty();
        RebuildManualZonesPanel(); // список зон мог измениться при отмене/возврате
        SelectItem(_selection);
        RestoreZoneFromLayout();
        _canvas.Invalidate();
    }

    /// <summary>Обновляет активность кнопок Undo/Redo по стекам истории.</summary>
    private void RefreshUndoButtons()
    {
        if (_btnUndo == null || _btnRedo == null)
            return;
        _btnUndo.Enabled = _undoStack.Count > 0;
        _btnRedo.Enabled = _redoStack.Count > 0;
    }

    /// <summary>Обновляет активность кнопок «Сохранить» и «Отмена» по dirty-флагу.
    /// При открытии редактора (правок нет) обе кнопки погашены.</summary>
    private void RefreshDirty()
    {
        if (_btnSave == null)
            return;
        _btnSave.Enabled = _dirty;
        _btnSave.BackColor = _dirty ? Theme.Accent : Theme.InputBg;
        _btnSave.ForeColor = _dirty ? Color.White : Theme.Dim;
        if (_btnCancel != null)
        {
            _btnCancel.Enabled = _dirty;
            _btnCancel.BackColor = _dirty ? Theme.InputBg : Theme.Card;
            _btnCancel.ForeColor = _dirty ? Theme.Text : Theme.Faint;
        }
    }

    // ------------------------------------------------------------------ снимок

    private void LoadStartupImage()
    {
        Directory.CreateDirectory(SlotsDir);
        // Слот 0 — вшитый базовый из ресурсов exe.
        LoadEmbeddedSlot(0, "DBDVibeHud.App.Resources.base_slot.png");

        bool any = _slotImages[0] != null;
        // Слоты 1–3 — пользовательские файлы.
        for (int i = 1; i < SlotCount; i++)
        {
            string p = SlotPath(i);
            if (File.Exists(p))
            {
                LoadSlotFromFile(i, p);
                any = true;
            }
        }

        if (any)
        {
            // Показываем активный слот (по умолчанию 1) или первый непустой.
            int show = _slotImages[_slotIndex] != null ? _slotIndex : FirstNonEmptySlot();
            if (show >= 0 && _slotImages[show] != null)
            {
                _slotIndex = show;
                SetImageFromBitmap(_slotImages[show]!);
            }
            UpdateStatus(Loc.T("Снимки загружены."));
            return;
        }

        if (!string.IsNullOrEmpty(_settings.LastLayoutPng) && File.Exists(_settings.LastLayoutPng))
        {
            LoadImageFile(_settings.LastLayoutPng);
            UpdateStatus(Loc.T("Загружен последний PNG."));
            return;
        }
        UpdateStatus(Loc.T("Нет снимка: нажмите «Снять экран» или «Открыть PNG…»."));
    }

    /// <summary>Сравнивает две раскладки через каноническую JSON-сериализацию
    /// (для dirty-флага после Undo/Redo, чтобы «Сохранить» гасла при возврате к сохранённому).</summary>
    private static bool LayoutEquals(LayoutSettings a, LayoutSettings b)
    {
        if (ReferenceEquals(a, b))
            return true;
        string ja = System.Text.Json.JsonSerializer.Serialize(a);
        string jb = System.Text.Json.JsonSerializer.Serialize(b);
        return ja == jb;
    }

    /// <summary>Загружает вшитый базовый слот из ресурсов сборки.</summary>
    private void LoadEmbeddedSlot(int idx, string resourceName)
    {
        try
        {
            using var s = typeof(LayoutEditorForm).Assembly.GetManifestResourceStream(resourceName);
            if (s == null)
                return;
            using var bmp = new Bitmap(s);
            _slotImages[idx]?.Dispose();
            _slotImages[idx] = new Bitmap(bmp);
        }
        catch (Exception)
        {
            // ресурс отсутствует/битый — слот пуст
        }
    }

    private int FirstNonEmptySlot()
    {
        for (int i = 0; i < SlotCount; i++)
            if (_slotImages[i] != null)
                return i;
        return -1;
    }

    /// <summary>Загружает снимок слота в сам слот (без объявления текущим изображением).</summary>
    private void LoadSlotFromFile(int idx, string path)
    {
        try
        {
            using var bmp = new Bitmap(path);
            _slotImages[idx]?.Dispose();
            _slotImages[idx] = new Bitmap(bmp);
        }
        catch (Exception)
        {
            // битый файл — слот остаётся пустым
        }
    }

    private void OpenPng()
    {
        var ofd = new OpenFileDialog
        {
            Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg|" + Loc.T("Все файлы") + "|*.*",
            Title = Loc.T("Открыть скриншот с открытым Tab"),
        };
        if (!string.IsNullOrEmpty(_settings.LastLayoutPng) && File.Exists(_settings.LastLayoutPng))
            ofd.FileName = _settings.LastLayoutPng;

        if (ofd.ShowDialog(this) != DialogResult.OK)
            return;

        LoadImageFile(ofd.FileName);
        _settings.LastLayoutPng = ofd.FileName;
        _settings.Save();
        UpdateStatus(Loc.T("Снимок загружен."));
    }

    private void CaptureScreen()
    {
        CancelZoneMode(silent: true);
        // Если текущий снимок уже есть — не стираем молча: спрашиваем подтверждение (фон сохранится в истории).
        if (_image != null)
        {
            var q = MessageBox.Show(this,
                Loc.T("Заменить текущий снимок на новый?"),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (q != DialogResult.Yes)
                return;
        }
        Hide();
        Application.DoEvents();
        Thread.Sleep(250);
        try
        {
            int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            using var cap = new Core.Capture.ScreenCapture(0, 0, w, h, "DISPLAY");
            var frame = cap.Grab();
            if (frame == null)
            {
                MessageBox.Show(this, Loc.T("Не удалось снять экран."), Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetImage(frame, w, h);
            SaveSourceCopy();
            UpdateStatus(Loc.T("Экран снят. Выделите область выживших и (при необходимости) подношения."));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Ошибка захвата: ") + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Show();
            Activate();
        }
    }

    private void LoadImageFile(string path)
    {
        try
        {
            using var bmp = new Bitmap(path);
            SetImage(BitsFromBitmap(bmp), bmp.Width, bmp.Height);
            // Открытая картинка становится текущим фоном редактора: сохраняем её в общий
            // файл layout_source.png, чтобы и «Воспроизвести», и следующий запуск редактора
            // показывали именно её, а не какой-то старый снимок.
            SaveSourceCopy();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось открыть файл: ") + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveSourceCopy()
    {
        if (_image == null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SourcePath)!);
            using var copy = new Bitmap(_image);
            copy.Save(SourcePath, System.Drawing.Imaging.ImageFormat.Png);
        }
        catch (Exception)
        {
            // не критично
        }
    }

    private void SetImage(byte[] bgra, int w, int h)
    {
        _image?.Dispose();
        _image = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = _image.LockBits(new Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.WriteOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, data.Scan0, bgra.Length);
        }
        finally
        {
            _image.UnlockBits(data);
        }
        _imgW = w;
        _imgH = h;
        _imageGen++;
        ClearZoneCropCache();

        // Снимок кладём в активный слот (копия).
        StoreCurrentToSlot();

        FitZoom();
        // Пиксельные подписи зависят от размера снимка — обновляем их сразу.
        RefreshPositionLabel();
        _canvas.Invalidate();
    }

    /// <summary>Актуализирует пиксельные подписи после загрузки снимка.</summary>
    private void RestoreZoneFromLayout()
    {
        SelectItem(_selection);
    }

    private void FitZoom()
    {
        if (_image == null || _canvas.ClientSize.Width <= 0 || _canvas.ClientSize.Height <= 0)
            return;
        float zw = (float)(_canvas.ClientSize.Width - 24) / _imgW;
        float zh = (float)(_canvas.ClientSize.Height - 24) / _imgH;
        _zoom = Math.Max(0.05f, Math.Min(zw, zh));
        _offset = new PointF(
            (_canvas.ClientSize.Width - _imgW * _zoom) / 2f,
            (_canvas.ClientSize.Height - _imgH * _zoom) / 2f);
    }

    /// <summary>Увеличивает/уменьшает масштаб снимка вокруг курсора (Ctrl+колесо / кнопки).</summary>
    private void ZoomAt(float delta, Point? around = null)
    {
        if (_image == null)
            return;
        if (around is null)
            around = new Point(_canvas.ClientSize.Width / 2, _canvas.ClientSize.Height / 2);
        var img = ToImage(around.Value);
        float next = Math.Clamp(_zoom * (float)Math.Pow(1.15, delta), 0.05f, 8f);
        _zoom = next;
        _offset = new PointF(around.Value.X - img.X * _zoom, around.Value.Y - img.Y * _zoom);
        _canvas.Invalidate();
    }

    /// <summary>Возвращает к «вписать снимок».</summary>
    private void FitZoomButton() { FitZoom(); _canvas.Invalidate(); }

    private static byte[] BitsFromBitmap(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        byte[] bgra = new byte[w * h * 4];
        var data = bmp.LockBits(new Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bgra, 0, bgra.Length);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        return bgra;
    }

    // ------------------------------------------------------------------ геометрия

    private PointF ToImage(Point p) => new(
        (p.X - _offset.X) / _zoom,
        (p.Y - _offset.Y) / _zoom);

    private RectangleF ToCanvas(RectangleF r) => new(
        _offset.X + r.X * _zoom, _offset.Y + r.Y * _zoom,
        r.Width * _zoom, r.Height * _zoom);

    private RectangleF SurvivorsZoneImage() => new(
        L.CaptLeft * _imgW, L.CaptTop * _imgH,
        L.CaptWidth * _imgW, L.CaptHeight * _imgH);

    private RectangleF KillerZoneImage()
    {
        var k = L.KillerOffering;
        return new RectangleF(k.CaptLeft * _imgW, k.CaptTop * _imgH,
            k.CaptWidth * _imgW, k.CaptHeight * _imgH);
    }

    private RectangleF MyZoneImage()
    {
        var m = L.MyOffering;
        return new RectangleF(m.CaptLeft * _imgW, m.CaptTop * _imgH,
            m.CaptWidth * _imgW, m.CaptHeight * _imgH);
    }

    private RectangleF MapZoneImage()
    {
        var m = L.MapZone;
        return new RectangleF(m.CaptLeft * _imgW, m.CaptTop * _imgH,
            m.CaptWidth * _imgW, m.CaptHeight * _imgH);
    }

    private RectangleF ManualZoneImage(int idx)
    {
        var z = L.ManualZoneAt(idx);
        if (z == null)
            return new RectangleF(0, 0, 1, 1);
        return new RectangleF(z.CaptLeft * _imgW, z.CaptTop * _imgH,
            z.CaptWidth * _imgW, z.CaptHeight * _imgH);
    }

    private (float W, float H) BasePanelSize(int item)
    {
        if (item is SelKiller or SelMy or SelMap or >= ManualBase)
        {
            var a = AreaItem(item);
            return (Math.Max(6f, a.CaptWidth * _imgW), Math.Max(6f, a.CaptHeight * _imgH));
        }
        var zone = SurvivorsZoneImage();
        return (Math.Max(6f, zone.Width), Math.Max(6f, zone.Height / Math.Max(1, L.Rows)));
    }

    private bool IsSelected(int item) => _selection == item || _multiSel.Contains(item);

    /// <summary>Объекты текущего выбора (мультивыбор + активный) без дублей: кроп и вывод
    /// одной ручной зоны — один AreaConfig.</summary>
    private List<object> SelectedObjects()
    {
        var items = new List<int>();
        if (_multiSel.Count > 0)
            foreach (var i in _multiSel)
                if (!items.Contains(i)) items.Add(i);
        if (_selection != SelNone && !items.Contains(_selection)) items.Add(_selection);

        var res = new List<object>();
        foreach (var it in items)
        {
            object? o = it switch
            {
                >= 0 and < 4 => L.Panels[it],
                SelKiller => L.KillerOffering,
                SelMy => L.MyOffering,
                SelMap => L.MapZone,
                _ when it >= ManualBase => AreaItem(it),
                _ => null,
            };
            if (o != null && !res.Any(r => ReferenceEquals(r, o))) res.Add(o);
        }
        return res;
    }

    // Один шаг Undo на серию правок одного поля/секции (сбрасывается по уходу фокуса/смене выбора).
    private Control? _undoOnce;
    private void PushUndoOnce(Control? field)
    {
        if (field != null && ReferenceEquals(_undoOnce, field)) return;
        PushUndo();
        _undoOnce = field;
        // Снимок уже сделан ДО изменения: Touch() не должен класть второй (после изменения).
        _undoPushed = true;
    }
    private void ResetUndoOnce()
    {
        _undoOnce = null;
        _undoPushed = false;
    }

    /// <summary>Конфигурация области вывода для служебных объектов (подношение киллера/своё/карта)
    /// и для ручной зоны: кроп (ManualBase+i) и вывод (ManualOutBase+i) ссылаются на один AreaConfig.</summary>
    private AreaConfig AreaItem(int item) => item switch
    {
        SelKiller => L.KillerOffering,
        SelMy => L.MyOffering,
        SelMap => L.MapZone,
        _ when item >= ManualBase && item < ManualOutBase => L.ManualZoneAt(item - ManualBase) ?? L.KillerOffering,
        _ when item >= ManualOutBase => L.ManualZoneAt(item - ManualOutBase) ?? L.KillerOffering,
        _ => L.KillerOffering,
    };

    private RectangleF PanelRectImage(int item)
    {
        float scale;
        float x, y;
        if (item is SelKiller or SelMy or SelMap or >= ManualBase)
        {
            var a = AreaItem(item);
            scale = a.Scale;
            x = a.X;
            y = a.Y;
        }
        else
        {
            var p = L.Panels[item];
            scale = p.Scale;
            x = p.X;
            y = p.Y;
        }

        var (bw, bh) = BasePanelSize(item);
        int outW = item is SelKiller or SelMy or SelMap or >= ManualBase ? AreaItem(item).OutPixelsW(_imgW) : L.Panels[item].OutPixelsW(_imgW);
        int outH = item is SelKiller or SelMy or SelMap or >= ManualBase ? AreaItem(item).OutPixelsH(_imgH) : L.Panels[item].OutPixelsH(_imgH);
        float w = outW > 0 ? outW : bw * scale;
        float h = outH > 0 ? outH : bh * scale;
        // Размеры вывода свободные (Shift при ресайзе — идеальные пропорции формы).
        return new RectangleF(x * _imgW - w / 2f, y * _imgH - h / 2f, w, h);
    }

    private static RectangleF HandleRect(RectangleF canvasRect) => new(
        canvasRect.Right - 7, canvasRect.Bottom - 7, 14, 14);

    /// <summary>Прямоугольник маркера (14×14): для ромба — правая вершина, иначе правый нижний угол.</summary>
    private static RectangleF HandleRectFor(RectangleF canvasRect, bool rhombus)
    {
        if (rhombus)
        {
            var pts = RhombusPoints(canvasRect);
            var right = pts[2]; // правый
            return new RectangleF(right.X - 7, right.Y - 7, 14, 14);
        }
        return HandleRect(canvasRect);
    }

    /// <summary>Вершины ромба, вписанного в прямоугольник (в канвас-координатах): центр,
    /// верх, право, низ, лево — по часовой стрелке.</summary>
    private static PointF[] RhombusPoints(RectangleF r)
    {
        float cx = r.X + r.Width / 2f;
        float cy = r.Y + r.Height / 2f;
        return new[]
        {
            new PointF(r.X, cy),
            new PointF(cx, r.Y),
            new PointF(r.Right, cy),
            new PointF(cx, r.Bottom),
        };
    }

    /// <summary>Вершины вертикального (стоячего) шестиугольника, вписанного в прямоугольник
    /// (острые вершины сверху и снизу, боковые стороны вертикальные; канвас-координаты).
    /// Ширина = ширина прямоугольника (при 0.866×H — правильный гекс; свободный ресайз
    /// растягивает его вместе с зоной), высота — его высота.</summary>
    private static PointF[] HexagonPoints(RectangleF r)
    {
        float cx = r.X + r.Width / 2f;
        float ry = r.Height / 2f;
        float nrx = r.Width / 2f;
        return new[]
        {
            new PointF(cx, r.Y),
            new PointF(cx + nrx, r.Y + ry * 0.5f),
            new PointF(cx + nrx, r.Bottom - ry * 0.5f),
            new PointF(cx, r.Bottom),
            new PointF(cx - nrx, r.Bottom - ry * 0.5f),
            new PointF(cx - nrx, r.Y + ry * 0.5f),
        };
    }

    /// <summary>Точки полигона для зоны заданной формы (в канвас-координатах).
    /// Все формы следуют прямоугольнику зоны (свободный ресайз: круг — эллипс, ромб и гекс
    /// тянутся вместе с прямоугольником; Shift сохраняет идеальные пропорции).</summary>
    private static PointF[] ShapePoints(int shape, RectangleF r)
    {
        switch (shape)
        {
            case AreaShape.Rhombus:
                return RhombusPoints(r);
            case AreaShape.Hexagon:
                return HexagonPoints(r);
            default:
                return new[] { new PointF(r.X, r.Y), new PointF(r.Right, r.Y), new PointF(r.Right, r.Bottom), new PointF(r.X, r.Bottom) };
        }
    }

    /// <summary>True, если точка лежит в пределах фигуры (полигон/эллипс). Для прямоугольника
    /// и квадрата — Contains по прямоугольнику зоны; для круга — внутри эллипса bbox.</summary>
    internal static bool ShapeContains(int shape, RectangleF r, PointF p)
    {
        switch (shape)
        {
            case AreaShape.Rhombus:
            case AreaShape.Hexagon:
                return PointInPolygon(ShapePoints(shape, r), p);
            case AreaShape.Circle:
                {
                    float cx = r.X + r.Width / 2f;
                    float cy = r.Y + r.Height / 2f;
                    float rx = Math.Max(1f, r.Width / 2f);
                    float ry = Math.Max(1f, r.Height / 2f);
                    float dx = (p.X - cx) / rx;
                    float dy = (p.Y - cy) / ry;
                    return dx * dx + dy * dy <= 1f;
                }
            default:
                return r.Contains(p);
        }
    }

    /// <summary>True, если точка лежит внутри полигона (алгоритм луча).</summary>
    private static bool PointInPolygon(PointF[] poly, PointF p)
    {
        bool inside = false;
        int j = poly.Length - 1;
        for (int i = 0; i < poly.Length; i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
            j = i;
        }
        return inside;
    }

    /// <summary>
    /// Кандидаты под курсором. В ручном режиме — только ручные зоны; в авто — авто-объекты
    /// и доп. ручные зоны (они видны/выводятся и в «Панелях»). В ручном клик не «проваливается»
    /// в авто-зону. Порядок z: сверху вниз, затем сортировка «меньшая площадь — выше».
    /// </summary>
    private List<int> BuildCandidates(Point canvasPoint)
    {
        var candidates = new List<int>();

        // Ручные зоны — только своего режима: в «Фигурах» свои, в «Панелях» — только доп. зоны
        // «Панелей» (зоны «Фигур» в «Панелях» не выбираются и не выводятся).
        for (int i = L.ManualZones.Count - 1; i >= 0; i--)
        {
            var z = L.ManualZones[i];
            if (!ZoneInMode(z) || !z.Enabled) continue;
            var zr = ManualZoneImage(i);
            // Кроп — отдельный кандидат; для формы (ромб/круг/шестиугольник/квадрат)
            // проверяем попадание внутри фигуры, а не её ограничивающего прямоугольника.
            var zrCanvas = ToCanvas(zr);
            bool insideCrop = ShapeContains(z.Shape, zrCanvas, canvasPoint);
            if (insideCrop)
                candidates.Add(ManualBase + i);
            // Вывод — отдельный кандидат (свой индекс, чтобы выделялся независимо).
            if (z.ShowOutput && ToCanvas(PanelRectImage(ManualOutBase + i)).Contains(canvasPoint))
                candidates.Add(ManualOutBase + i);
        }

        if (L.ZoneMode != 1)
        {
            // Авто-режим: панели игроков, подношения, зоны-области.
            for (int i = 3; i >= 0; i--)
            {
                if (L.Panels[i].Hidden) continue;
                if (ToCanvas(PanelRectImage(i)).Contains(canvasPoint))
                    candidates.Add(i);
            }
            if (L.KillerOffering.Enabled && ToCanvas(PanelRectImage(SelKiller)).Contains(canvasPoint))
                candidates.Add(SelKiller);
            if (L.MyOffering.Enabled && ToCanvas(PanelRectImage(SelMy)).Contains(canvasPoint))
                candidates.Add(SelMy);
            if (L.MapZone.Enabled && ToCanvas(PanelRectImage(SelMap)).Contains(canvasPoint))
                candidates.Add(SelMap);
            if (L.ShowSurvivorsZone && ToCanvas(SurvivorsZoneImage()).Contains(canvasPoint))
                candidates.Add(SelSurvivorsZone);
            if (L.ShowKillerZone && ToCanvas(KillerZoneImage()).Contains(canvasPoint))
                candidates.Add(SelKillerZone);
            if (L.ShowMyZone && ToCanvas(MyZoneImage()).Contains(canvasPoint))
                candidates.Add(SelMyZone);
            if (L.ShowMapZone && ToCanvas(MapZoneImage()).Contains(canvasPoint))
                candidates.Add(SelMapZone);
        }

        // Клик должен попадать в ВЕРХНИЙ (визуально ближайший) объект: меньшая
        // (вложенная) область — поверх большей. Сортируем по площади: меньшая в начало.
        if (candidates.Count > 1)
            candidates.Sort((a, b) => CandidateArea(a).CompareTo(CandidateArea(b)));
        return candidates;
    }

    /// <summary>Площадь объекта-кандидата в канвас-координатах (для сортировки «меньший сверху»).</summary>
    private float CandidateArea(int item)
    {
        try
        {
            var r = item switch
            {
                SelSurvivorsZone => ToCanvas(SurvivorsZoneImage()),
                SelKillerZone => ToCanvas(KillerZoneImage()),
                SelMyZone => ToCanvas(MyZoneImage()),
                SelMapZone => ToCanvas(MapZoneImage()),
                _ => ToCanvas(PanelRectImage(item)),
            };
            return r.Width * r.Height;
        }
        catch
        {
            return float.MaxValue;
        }
    }

    /// <summary>True, если канвас-точка лежит внутри области выбранного объекта (не только маркера).</summary>
    private bool IsInsideSelectionArea(Point canvasPoint)
    {
        if (_selection == SelNone || _selection is SelKiller or SelMy or SelMap)
        {
            if (_selection is SelKiller or SelMy or SelMap)
                return ToCanvas(PanelRectImage(_selection)).Contains(canvasPoint);
            return false;
        }
        if (_selection == SelSurvivorsZone)
            return ToCanvas(SurvivorsZoneImage()).Contains(canvasPoint);
        if (_selection == SelKillerZone)
            return ToCanvas(KillerZoneImage()).Contains(canvasPoint);
        if (_selection == SelMyZone)
            return ToCanvas(MyZoneImage()).Contains(canvasPoint);
        if (_selection == SelMapZone)
            return ToCanvas(MapZoneImage()).Contains(canvasPoint);
        if (_selection >= ManualOutBase)
            return ToCanvas(PanelRectImage(_selection)).Contains(canvasPoint);
        if (_selection >= ManualBase)
        {
            var z = L.ManualZoneAt(_selection - ManualBase);
            if (z != null && z.Shape != AreaShape.Rectangle)
            {
                var rc = ToCanvas(ManualZoneImage(_selection - ManualBase));
                return ShapeContains(z.Shape, rc, canvasPoint);
            }
            return ToCanvas(ManualZoneImage(_selection - ManualBase)).Contains(canvasPoint);
        }
        if (_selection >= 0 && _selection < 4)
            return ToCanvas(PanelRectImage(_selection)).Contains(canvasPoint);
        return false;
    }

    // ------------------------------------------------------------------ отрисовка

    private void CanvasPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.FromArgb(14, 14, 20));

        if (_image == null)
        {
            using var f = new Font("Segoe UI", 12f);
            g.DrawString(Loc.T("Нажмите «Снять экран» или «Открыть PNG…»"),
                f, new SolidBrush(Theme.Dim), 30, 30);
            return;
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(_image, _offset.X, _offset.Y, _imgW * _zoom, _imgH * _zoom);

        // Пиксельная сетка поверх снимка — помогает центровать элементы по линиям.
        if (_showGrid)
            DrawPixelGrid(g);

        // Области (рамки скрываются чекбоксами «рамка» рядом с кнопками зон).
        if (L.ZoneMode != 1)
        {
            // Авто-режим («Панели»): стандартные зоны и панели.
            if (L.ShowSurvivorsZone)
                DrawZone(g, SurvivorsZoneImage(), Theme.Warn, Loc.T("Область всех выживших"), IsSelected(SelSurvivorsZone));
            if (L.ShowKillerZone && (L.KillerOffering.Enabled || L.KillerOffering.CaptWidth > 0.001f))
                DrawZone(g, KillerZoneImage(), Theme.Killer, Loc.T("Подношение киллера"), IsSelected(SelKillerZone));
            if (L.ShowMyZone && (L.MyOffering.Enabled || L.MyOffering.CaptWidth > 0.001f))
                DrawZone(g, MyZoneImage(), Theme.Accent, Loc.T("Ваше подношение"), IsSelected(SelMyZone));
            if (L.ShowMapZone && (L.MapZone.Enabled || L.MapZone.CaptWidth > 0.001f))
                DrawZone(g, MapZoneImage(), Theme.Map, Loc.T("Карта"), IsSelected(SelMapZone));

            // Панели игроков.
            for (int i = 0; i < 4; i++)
                DrawPanel(g, i);

            // Подношение киллера как объект вывода.
            if (L.KillerOffering.Enabled)
                DrawPanel(g, SelKiller);

            // Ваше подношение как объект вывода.
            if (L.MyOffering.Enabled)
                DrawPanel(g, SelMy);

            // Карта как объект вывода.
            if (L.MapZone.Enabled)
                DrawPanel(g, SelMap);
        }

        // Ручные зоны текущего режима: в «Фигурах» — свои, в «Панелях» — только доп. зоны,
        // созданные в «Панелях» (зоны «Фигур» там не рисуются и не выводятся).
        for (int i = 0; i < L.ManualZones.Count; i++)
        {
            var z = L.ManualZones[i];
            if (!ZoneInMode(z) || !z.Enabled)
                continue;
            var rect = ManualZoneImage(i);
            string zname = string.IsNullOrWhiteSpace(z.Name) ? Loc.T("Зона") + " " + (i + 1) : LocalizedName(z.Name);
            DrawZone(g, rect, Theme.Warn, zname, IsSelected(ManualBase + i), z.Shape);
        }

        // Ручные зоны как объекты вывода (видна панель, которую тащит пользователь) — своего режима.
        for (int i = 0; i < L.ManualZones.Count; i++)
        {
            var z = L.ManualZones[i];
            if (ZoneInMode(z) && z.ShowOutput)
                DrawPanel(g, ManualOutBase + i);
        }

        // HELP-подсказка поверх картинки — слева сверху.
        DrawHelpOverlay(g);
    }

    /// <summary>Пиксельная сетка поверх снимка (в координатах канваса): линии через каждые 8 px.</summary>
    private void DrawPixelGrid(Graphics g)
    {
        float left = _offset.X;
        float top = _offset.Y;
        float right = left + _imgW * _zoom;
        float bottom = top + _imgH * _zoom;
        using var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f);
        float step = 8f * _zoom;
        if (step < 6f)
            step = 8f * _zoom < 4f ? 4f : 8f * _zoom;
        if (step < 4f)
            step = 8f;
        for (float x = left + step; x < right; x += step)
            g.DrawLine(pen, x, top, x, bottom);
        for (float y = top + step; y < bottom; y += step)
            g.DrawLine(pen, left, y, right, y);
    }

    private void DrawZone(Graphics g, RectangleF imgRect, Color color, string title, bool selected, int shape = AreaShape.Rectangle)
    {
        if (imgRect.Width < 1 || imgRect.Height < 1)
            return;
        var r = ToCanvas(imgRect);
        using var pen = new Pen(color, selected ? 2.4f : 1.6f) { DashStyle = DashStyle.Dash };
        using var brush = new SolidBrush(Color.FromArgb(26, color));
        switch (shape)
        {
            case AreaShape.Rhombus:
            case AreaShape.Hexagon:
            case AreaShape.Square:
                {
                    var pts = ShapePoints(shape, r);
                    g.DrawPolygon(pen, pts);
                    g.FillPolygon(brush, pts);
                }
                break;
            case AreaShape.Circle:
                {
                    g.DrawEllipse(pen, r);
                    g.FillEllipse(brush, r);
                }
                break;
            default:
                g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                g.FillRectangle(brush, r);
                break;
        }
        if (selected || CanvasLabelsFit)
        {
            using var font = new Font("Segoe UI", 9f);
            g.DrawString(title, font, new SolidBrush(color), r.X + 4, Math.Max(0, r.Y - 18));
        }
        if (selected)
        {
            // Маркер: у ромба — правый верхний, у других — правый нижний угол (кроме круга — угол).
            var h = HandleRectFor(r, shape == AreaShape.Rhombus);
            using var hb = new SolidBrush(color);
            g.FillRectangle(hb, h);
        }
    }

    private void DrawPanel(Graphics g, int item)
    {
        bool area = item is SelKiller or SelMy or SelMap or >= ManualBase;
        bool hidden;
        if (item >= ManualBase)
        {
            var zz0 = L.ManualZoneAt(item >= ManualOutBase ? item - ManualOutBase : item - ManualBase);
            // Кроп зависит только от «Захвата», вывод — только от «Вывода»:
            // выключение захвата больше не прячет область вывода на канвасе.
            hidden = item >= ManualOutBase ? !(zz0?.ShowOutput ?? false) : !(zz0?.Enabled ?? false);
        }
        else
        {
            hidden = area ? !AreaItem(item).Enabled : L.Panels[item].Hidden;
        }
        string name = item == SelKiller ? Loc.T("Подношение киллера")
            : item == SelMy ? Loc.T("Ваше подношение")
            : item == SelMap ? Loc.T("Карта")
            : item >= ManualBase ? (L.ManualZoneAt(item >= ManualOutBase ? item - ManualOutBase : item - ManualBase)?.Name ?? Loc.T("Зона"))
            : L.Panels[item].Name;
        int animShow = area
            ? AreaItem(item).AnimShow
            : L.Panels[item].AnimShow;

        var imgRect = PanelRectImage(item);
        var sr = ToCanvas(imgRect);

        // Нечего рисовать: нулевой/NaN размер (например, вывод новой зоны до первого ресайза).
        if (sr.Width < 1f || sr.Height < 1f
            || float.IsNaN(sr.X) || float.IsNaN(sr.Y) || float.IsNaN(sr.Width) || float.IsNaN(sr.Height)
            || float.IsInfinity(sr.X) || float.IsInfinity(sr.Y) || float.IsInfinity(sr.Width) || float.IsInfinity(sr.Height))
            return;

if (hidden)
        {
            // Ручные зоны (захват и вывод) при выключении на канвасе не рисуются вовсе —
            // рамка-заглушка не должна оставаться (см. также CanvasPaint: захват \+ "Вывод").
            if (item >= ManualBase)
                return;
            using var penH = new Pen(Color.FromArgb(110, 110, 130), 1f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(penH, sr.X, sr.Y, sr.Width, sr.Height);
            if (CanvasLabelsFit)
            {
                using var fontH = new Font("Segoe UI", 8.5f);
                g.DrawString($"{name} · {Loc.T("скрыт")}", fontH,
                    new SolidBrush(Color.FromArgb(150, 150, 170)), sr.X + 4, sr.Y + 2);
            }
            return;
        }

        // Превью кропа: для служебных объектов (подношения/карта) берём СВОЮ зону захвата,
        // а не всегда зону киллера (раньше все три кропали KillerZoneImage → мусор).
        Bitmap? crop = item switch
        {
            SelKiller => TryCropZoneImage(KillerZoneImage()),
            SelMy => TryCropZoneImage(MyZoneImage()),
            SelMap => TryCropZoneImage(MapZoneImage()),
            _ => TryCropRowOrZone(item),
        };

        // Ручная зона с формой (ромб/круг/шестиугольник/квадрат): кроп уже маскирован,
        // рисуем его фигурой ниже, НЕ прямоугольником (иначе вокруг формы виден квадрат).
        bool shapedZone = item >= ManualBase
            && (L.ManualZoneAt(item >= ManualOutBase ? item - ManualOutBase : item - ManualBase)?.Shape ?? AreaShape.Rectangle) != AreaShape.Rectangle;
        if (!shapedZone && crop != null)
        {
            using (crop)
                g.DrawImage(crop, sr);
        }
        else if (!shapedZone)
        {
            using var brush = new SolidBrush(Color.FromArgb(120, 60, 60, 90));
            g.FillRectangle(brush, sr);
        }

        bool sel = IsSelected(item);
        // Вывод ручной зоны с формой (ромб/круг/шестиугольник/квадрат) рисуем фигурой.
        if (item >= ManualBase)
        {
            var zz = L.ManualZoneAt(item >= ManualOutBase ? item - ManualOutBase : item - ManualBase);
            // Форма занимает весь прямоугольник зоны (свободный ресайз меняет её пропорции;
            // Shift сохраняет идеальные): кроп и эллипс рисуем по sr.
            var srShape = sr;
            if (zz != null && zz.Shape != AreaShape.Rectangle)
            {
                using (crop)
                using (var pen2 = new Pen(sel ? Theme.Ok : Theme.Accent, sel ? 2f : 1.4f))
                using (var brush2 = new SolidBrush(Color.FromArgb(120, 60, 60, 90)))
                {
                    if (zz.Shape == AreaShape.Circle)
                    {
                        if (crop != null)
                        {
                            var prevClip = g.Clip;
                            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
                            {
                                path.AddEllipse(srShape);
                                g.SetClip(path);
                                g.DrawImage(crop, srShape);
                            }
                            g.Clip = prevClip;
                        }
                        else
                            g.FillEllipse(brush2, srShape);
                        g.DrawEllipse(pen2, srShape);
                    }
                    else
                    {
                        var pts = ShapePoints(zz.Shape, sr);
                        if (crop != null)
                        {
                            var prevClip = g.Clip;
                            using (var path = new System.Drawing.Drawing2D.GraphicsPath(pts, Array.ConvertAll(pts, _ => (byte)1)))
                            {
                                g.SetClip(path);
                                g.DrawImage(crop, srShape);
                            }
                            g.Clip = prevClip;
                        }
                        else
                            g.FillPolygon(brush2, pts);
                        g.DrawPolygon(pen2, pts);
                    }
                }
            }
            // Рамка (Frame) — как в оверлее. Рисуем ВСЕГДА (в т.ч. у выделенного объекта),
            // чтобы изменения настроек «Рамки» сразу были видны на канвасе; маркер и цветной
            // контур выделения рисуются ПОВЕРХ рамки.
            if (zz != null && item >= ManualOutBase && zz.Frame is { BorderEnabled: true } fr2)
            {
                using var fpen2 = new Pen(fr2.BorderColor, Math.Max(1.2f, fr2.BorderWidth));
                if (zz.Shape == AreaShape.Circle)
                    g.DrawEllipse(fpen2, srShape);
                else if (zz.Shape == AreaShape.Rectangle)
                    g.DrawRectangle(fpen2, sr.X, sr.Y, sr.Width, sr.Height);
                else
                    g.DrawPolygon(fpen2, ShapePoints(zz.Shape, sr));
            }
            // Маркер выделения рисуем ПОСЛЕ рамки, чтобы он не перекрывался обводкой
            // (белая рамка прямоугольного вывода раньше закрывала зелёный квадрат в углу).
            if (sel && zz != null)
            {
                var h = HandleRectFor(sr, zz.Shape == AreaShape.Rhombus);
                using var hb = new SolidBrush(Theme.Ok);
                g.FillRectangle(hb, h);
            }
            // Контур вывода ручной зоны: как у панелей — цветной при выделении,
            // акцентный в обычном состоянии (раньше для прямоугольного вывода
            // рисовалась только белая рамка Frame, цветного выделения не было).
            if (zz != null)
            using (var penOut = new Pen(sel ? Theme.Ok : Theme.Accent, sel ? 2f : 1.4f))
            {
                if (zz.Shape == AreaShape.Circle)
                    g.DrawEllipse(penOut, sr);
                else if (zz.Shape == AreaShape.Rectangle)
                    g.DrawRectangle(penOut, sr.X, sr.Y, sr.Width, sr.Height);
                else
                    g.DrawPolygon(penOut, ShapePoints(zz.Shape, sr));
            }
                if (sel || CanvasLabelsFit)
                {
                    using var font2 = new Font("Segoe UI", 8.5f);
                    g.DrawString($"{LocalizedName(name)} · {Loc.T(AnimKind.Name(animShow))}",
                        font2, Brushes.White, sr.X + 4, sr.Y + 2);
                }
return;
            }

        using var pen = new Pen(sel ? Theme.Ok : Theme.Accent, sel ? 2f : 1.4f);
        g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
        // Маркер выбранного объекта (правый нижний угол) — как было до рефакторинга ручных зон.
        if (sel)
        {
            var h = HandleRect(sr);
            using var hb = new SolidBrush(Theme.Ok);
            g.FillRectangle(hb, h);
        }

        if (sel || CanvasLabelsFit)
        {
            using var font = new Font("Segoe UI", 8.5f);
            g.DrawString($"{LocalizedName(name)} · {Loc.T(AnimKind.Name(animShow))}",
                font, Brushes.White, sr.X + 4, sr.Y + 2);
        }
    }

    private Bitmap? TryCrop(int item)
    {
        if (_image == null || _imgW <= 0 || _imgH <= 0)
            return null;

        Rectangle src;
        if (item is SelKiller or SelMy or SelMap or >= ManualBase or >= ManualOutBase)
        {
            var z = item == SelKiller ? KillerZoneImage()
                : item == SelMy ? MyZoneImage()
                : item == SelMap ? MapZoneImage()
                : item >= ManualOutBase ? ManualZoneImage(item - ManualOutBase)
                : ManualZoneImage(item - ManualBase);
            src = new Rectangle((int)z.X, (int)z.Y, (int)z.Width, (int)z.Height);
        }
        else
        {
            var z = SurvivorsZoneImage();
            int step = Math.Max(1, (int)(z.Height / Math.Max(1, L.Rows)));
            src = new Rectangle((int)z.X, (int)(z.Y + item * step), (int)z.Width, step);
        }
        src.Intersect(new Rectangle(0, 0, _imgW, _imgH));
        if (src.Width < 2 || src.Height < 2)
            return null;

        var bmp = new Bitmap(src.Width, src.Height,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.DrawImage(_image, new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel);
        return bmp;
    }

    private Bitmap? TryCropZoneImage(RectangleF z)
    {
        if (_image == null || _imgW <= 0 || _imgH <= 0)
            return null;
        var src = new Rectangle((int)z.X, (int)z.Y, (int)z.Width, (int)z.Height);
        src.Intersect(new Rectangle(0, 0, _imgW, _imgH));
        if (src.Width < 2 || src.Height < 2)
            return null;
        var bmp = new Bitmap(src.Width, src.Height,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.DrawImage(_image, new Rectangle(0, 0, src.Width, src.Height), src, GraphicsUnit.Pixel);
        return bmp;
    }

    /// <summary>Кроп ручной зоны: обычной — весь прямоугольник; ромба (Shape=1) —
    /// ромбовидная вырезка (сужение к верху/низу), как перки-ромбы.</summary>
    private Bitmap? TryCropRowOrZone(int item)
    {
        if (_image == null || _imgW <= 0 || _imgH <= 0)
            return null;
        if (item < ManualBase)
            return TryCrop(item);
        var z = L.ManualZoneAt(item >= ManualOutBase ? item - ManualOutBase : item - ManualBase);
        if (z == null || z.Shape == AreaShape.Rectangle)
            return TryCrop(item);

        // Кэш: повторный вырез при каждом Paint дорогой (LockBits-маска на каждый пиксель).
        // Сверяем параметры кропа: если зона/снимок менялись — пересчитываем.
        // ВАЖНО: наружу отдаём КЛОН, а не мастер-копию — DrawPanel рисует кроп в using(crop)
        // и диспозит его после отрисовки; отдавая мастер, мы бы dispose'или кэш (ArgumentException).
        if (_zoneCropCache.TryGetValue(item, out var cached)
            && cached.L == z.CaptLeft && cached.T == z.CaptTop
            && cached.W == z.CaptWidth && cached.H == z.CaptHeight
            && cached.Shape == z.Shape && cached.ImgW == _imgW && cached.ImgH == _imgH
            && cached.Gen == _imageGen)
            return (Bitmap)cached.Bmp.Clone();

        // Вырезаем весь прямоугольник зоны: форма свободно следует за его пропорциями
        // (Shift при ресайзе сохраняет идеальные), маска — ShapeContains в этих же размерах.
        var capBox = new RectangleF(z.CaptLeft * _imgW, z.CaptTop * _imgH,
            z.CaptWidth * _imgW, z.CaptHeight * _imgH);
        int zx = (int)Math.Round(capBox.X);
        int zy = (int)Math.Round(capBox.Y);
        int zw = Math.Max(1, (int)Math.Round(capBox.Width));
        int zh = Math.Max(1, (int)Math.Round(capBox.Height));

        // Вырезаем прямоугольный кроп формы и маскируем по форме (ромб/круг/гекс/квадрат).
        var baseCrop = TryCropZoneImage(new RectangleF(zx, zy, zw, zh));
        if (baseCrop == null)
            return null;
        try
        {
            int bw = baseCrop.Width;
            int bh = baseCrop.Height;
            using var bmp = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var srcData = baseCrop.LockBits(new Rectangle(0, 0, bw, bh),
                System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var dstData = bmp.LockBits(new Rectangle(0, 0, bw, bh),
                System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int stride = dstData.Stride;
                // Прозрачный фон.
                IntPtr pDst0 = dstData.Scan0;
                for (int yy = 0; yy < bh; yy++)
                    System.Runtime.InteropServices.Marshal.Copy(new byte[bw * 4], 0,
                        IntPtr.Add(pDst0, yy * stride), bw * 4);

                var shapeRect = new RectangleF(0, 0, bw, bh);
                for (int yy = 0; yy < bh; yy++)
                {
                    for (int xx = 0; xx < bw; xx++)
                    {
                        if (!ShapeContains(z.Shape, shapeRect, new PointF(xx + 0.5f, yy + 0.5f)))
                            continue;
                        int si = yy * srcData.Stride + xx * 4;
                        int di = yy * stride + xx * 4;
                        byte b = System.Runtime.InteropServices.Marshal.ReadByte(srcData.Scan0, si);
                        byte g2 = System.Runtime.InteropServices.Marshal.ReadByte(srcData.Scan0, si + 1);
                        byte r = System.Runtime.InteropServices.Marshal.ReadByte(srcData.Scan0, si + 2);
                        byte a = System.Runtime.InteropServices.Marshal.ReadByte(srcData.Scan0, si + 3);
                        System.Runtime.InteropServices.Marshal.WriteByte(pDst0, di, b);
                        System.Runtime.InteropServices.Marshal.WriteByte(pDst0, di + 1, g2);
                        System.Runtime.InteropServices.Marshal.WriteByte(pDst0, di + 2, r);
                        System.Runtime.InteropServices.Marshal.WriteByte(pDst0, di + 3, a);
                    }
                }
            }
            finally
            {
                baseCrop.UnlockBits(srcData);
                bmp.UnlockBits(dstData);
            }
            var result = (Bitmap)bmp.Clone();
            _zoneCropCache[item] = (z.CaptLeft, z.CaptTop, z.CaptWidth, z.CaptHeight, z.Shape, _imgW, _imgH, _imageGen, result);
            // ВАЖНО: возвращаем КЛОН мастера, а не сам мастер — DrawPanel рисует кроп в using(crop)
            // и диспозит его; иначе на следующем Paint кэш вернёт освобождённый битмап (ArgumentException).
            return (Bitmap)result.Clone();
        }
        finally
        {
            baseCrop.Dispose();
        }
    }

    // ------------------------------------------------------------------ мышь и клавиши

    private void ToggleZoneMode(int target)
    {
        if (_zoneMode && _zoneTarget == target)
        {
            CancelZoneMode();
            return;
        }

        CancelZoneMode(silent: true);
        _zoneMode = true;
        _zoneTarget = target;

        var btn = target switch
        {
            SelKillerZone => _btnZoneKiller,
            SelMyZone => _btnZoneMy,
            SelMapZone => _btnZoneMap,
            _ => _btnZoneSurvivors,
        };
        btn.Text = Loc.T("Обведите область на снимке… (Esc)");
        btn.BackColor = target == SelKillerZone ? Theme.Killer
            : target == SelMyZone ? Theme.Accent
            : target == SelMapZone ? Theme.Map
            : Theme.Warn;
        btn.ForeColor = Color.Black;
        _canvas.Cursor = Cursors.Cross;
        UpdateStatus(Loc.T("Режим области: зажмите и растяните рамку."));
    }

    private void CancelZoneMode(bool silent = false)
    {
        if (!_zoneMode && !_drawingZone)
            return;
        _zoneMode = false;
        _drawingZone = false;
        _zoneTarget = -1;

        // Подписи возвращаем ровно те же, что ставит AddZoneVisibilityRow при сборке UI:
        // раньше после отмены кнопки переименовывались («Подношение киллера» →
        // «Выделить область подношения убийцы» и т.п.) и не совпадали с исходными.
        _btnZoneSurvivors.Text = Loc.T("Выделить область выживших");
        _btnZoneSurvivors.BackColor = Theme.InputBg;
        _btnZoneSurvivors.ForeColor = Theme.Text;

        _btnZoneKiller.Text = Loc.T("Подношение киллера");
        _btnZoneKiller.BackColor = Theme.InputBg;
        _btnZoneKiller.ForeColor = Theme.Text;

        _btnZoneMy.Text = Loc.T("Ваше подношение");
        _btnZoneMy.BackColor = Theme.InputBg;
        _btnZoneMy.ForeColor = Theme.Text;

        _btnZoneMap.Text = Loc.T("Карта");
        _btnZoneMap.BackColor = Theme.InputBg;
        _btnZoneMap.ForeColor = Theme.Text;

        _canvas.Cursor = Cursors.Default;
        if (!silent)
            UpdateStatus(Loc.T("Режим области отменён."));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _zoneMode)
        {
            CancelZoneMode();
            return true;
        }

        // Undo/Redo: Ctrl+Z / Ctrl+Shift+Z (или Ctrl+Y).
        bool ctrl = (keyData & Keys.Modifiers).HasFlag(Keys.Control);
        if (ctrl && (keyData & Keys.KeyCode) == Keys.Z)
        {
            bool shift = (keyData & Keys.Modifiers).HasFlag(Keys.Shift);
            if (shift) Redo(); else Undo();
            return true;
        }
        if (ctrl && (keyData & Keys.KeyCode) == Keys.Y)
        {
            Redo();
            return true;
        }

        Keys key = keyData & Keys.KeyCode;
        if (key == Keys.Delete && !ctrl)
        {
            // Del — удаление выбранного объекта. Для мультивыбора удаляем весь набор,
            // иначе — только выбранную ручную зону (у авто-объектов удаление не предусмотрено).
            if (_selection >= ManualBase || _multiSel.Count > 0)
            {
                DeleteSelectedObjects();
                return true;
            }
        }
        if (key is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            int step = (keyData & Keys.Modifiers).HasFlag(Keys.Shift) ? 10 : 1;
            int dx = key == Keys.Left ? -step : key == Keys.Right ? step : 0;
            int dy = key == Keys.Up ? -step : key == Keys.Down ? step : 0;
            if (MoveSelection(dx, dy))
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool MoveSelection(int dxPx, int dyPx)
    {
        if (_selection == SelNone || _imgW <= 0)
            return false;

        float fx = (float)dxPx / _imgW;
        float fy = (float)dyPx / _imgH;

        // База перемещения: при активном мультивыборе двигаем все элементы набора.
        var targets = _multiSel.Count > 0
            ? new List<int>(_multiSel)
            : new List<int> { _selection };

        bool moved = false;
        foreach (int item in targets)
        {
            if (item == SelSurvivorsZone)
            {
                L.CaptLeft = Math.Clamp(L.CaptLeft + fx, 0f, 1f);
                L.CaptTop = Math.Clamp(L.CaptTop + fy, 0f, 1f);
                moved = true;
            }
            else if (item == SelKillerZone)
            {
                var k = L.KillerOffering;
                k.CaptLeft = Math.Clamp(k.CaptLeft + fx, 0f, 1f);
                k.CaptTop = Math.Clamp(k.CaptTop + fy, 0f, 1f);
                moved = true;
            }
            else if (item == SelMyZone)
            {
                var m = L.MyOffering;
                m.CaptLeft = Math.Clamp(m.CaptLeft + fx, 0f, 1f);
                m.CaptTop = Math.Clamp(m.CaptTop + fy, 0f, 1f);
                moved = true;
            }
            else if (item == SelMapZone)
            {
                var m = L.MapZone;
                m.CaptLeft = Math.Clamp(m.CaptLeft + fx, 0f, 1f);
                m.CaptTop = Math.Clamp(m.CaptTop + fy, 0f, 1f);
                moved = true;
            }
            else if (item is SelKiller or SelMy or SelMap)
            {
                var a = AreaItem(item);
                a.X = Math.Clamp(a.X + fx, 0f, 1f);
                a.Y = Math.Clamp(a.Y + fy, 0f, 1f);
                moved = true;
            }
            else if (item >= ManualBase)
            {
                var a = AreaItem(item);
                if (item < ManualOutBase)
                {
                    // Зона захвата (кроп): стрелки двигают захват (CaptLeft/CaptTop),
                    // как и мышь — иначе «на стрелки уезжает вывод, а мышью — захват».
                    float w = a.CaptWidth, h = a.CaptHeight;
                    a.CaptLeft = Math.Clamp(a.CaptLeft + fx, 0f, 1f - w);
                    a.CaptTop = Math.Clamp(a.CaptTop + fy, 0f, 1f - h);
                }
                else
                {
                    a.X = Math.Clamp(a.X + fx, 0f, 1f);
                    a.Y = Math.Clamp(a.Y + fy, 0f, 1f);
                }
                moved = true;
            }
            else
            {
                var p = L.Panels[item];
                p.X = Math.Clamp(p.X + fx, 0f, 1f);
                p.Y = Math.Clamp(p.Y + fy, 0f, 1f);
                moved = true;
            }
        }

        if (!moved)
            return false;
        Touch();
        RefreshPositionLabel();
        _canvas.Invalidate();
        return true;
    }

    private void RefreshPositionLabel()
    {
        if (_selection == SelNone)
            return;
        if (_selection is SelKiller or SelMy or SelMap)
        {
            var a = AreaItem(_selection);
            SetPosFields(a.X, a.Y);
        }
        else if (_selection >= 0 && _selection < 4)
        {
            var p = L.Panels[_selection];
            SetPosFields(p.X, p.Y);
        }
        else if (_selection >= ManualBase)
        {
            var z = L.ManualZoneAt(_selection - ManualBase);
            if (z != null)
                SetPosFields(z.X, z.Y);
        }
    }

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (_image == null || e.Button != MouseButtons.Left)
            return;

        // Новый жест: сбрасываем признаки прошлого (иначе «висящий» флаг от
        // незавершённого жеста портил историю отмены на следующем клике).
        _gestureChanged = false;
        _undoPendingOnMouseUp = false;

        // Фиксируем Shift на момент нажатия: в MouseUp/MouseMove пользователь мог
        // уже отпустить Shift, а жест всё равно должен быть shift-жестом.
        _shiftDown = (ModifierKeys & Keys.Shift) != 0;

        if (_zoneMode && _zoneTarget >= 0)
        {
            _drawingZone = true;
            // Состояние для отмены фиксируем до рисования рамки (один раз).
            if (!_undoPushed)
            {
                _undoPushed = true;
                _undoPendingOnMouseUp = true;
                PushUndo();
            }
            _dragging = true;
            // Снимок «до» уже сделан; саму область до реального растягивания НЕ трогаем:
            // одиночный клик в режиме области раньше схлопывал зону в 1×1 без dirty.
            return;
        }

        // Маркер выбранного объекта: правый нижний угол (для ромба — правая вершина).
        if (_selection != SelNone)
        {
            bool isRhombus = false;
            if (_selection >= ManualBase)
            {
                // Индекс зоны: для вывода (ManualOutBase+i) нельзя брать _selection - ManualBase —
                // получался неверный/null зона, маркер ромба искался в правом нижнем углу
                // вместо правой вершины, и ресайз мышкой не срабатывал.
                int zi = _selection >= ManualOutBase ? _selection - ManualOutBase : _selection - ManualBase;
                var rz = L.ManualZoneAt(zi);
                isRhombus = rz != null && rz.Shape == AreaShape.Rhombus;
            }
            var selRect = _selection == SelSurvivorsZone ? ToCanvas(SurvivorsZoneImage())
                : _selection == SelKillerZone ? ToCanvas(KillerZoneImage())
                : _selection == SelMyZone ? ToCanvas(MyZoneImage())
                : _selection == SelMapZone ? ToCanvas(MapZoneImage())
                : _selection >= ManualOutBase ? ToCanvas(PanelRectImage(_selection))
                : _selection >= ManualBase ? ToCanvas(ManualZoneImage(_selection - ManualBase))
                : ToCanvas(PanelRectImage(_selection));
            if (HandleRectFor(selRect, isRhombus).Contains(e.Location))
            {
                _dragMode = 2;
                // Ресайз-жест: сбрасываем захват переноса, чтобы ветка движения
                // (перемещение _dragMoveItem) не перехватила жест раньше ресайза.
                _dragMoveItem = SelNone;
                _dragStart = e.Location;
                _dragScaleStart = _selection switch
                {
                    SelKiller => L.KillerOffering.Scale,
                    SelMy => L.MyOffering.Scale,
                    SelMap => L.MapZone.Scale,
                    SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone => 1f,
                    >= ManualBase => AreaItem(_selection).Scale,
                    _ => L.Panels[_selection].Scale,
                };
                _dragRectStart = _selection switch
                {
                    SelSurvivorsZone => Rectangle.Round(SurvivorsZoneImage()),
                    SelKillerZone => Rectangle.Round(KillerZoneImage()),
                    SelMyZone => Rectangle.Round(MyZoneImage()),
                    SelMapZone => Rectangle.Round(MapZoneImage()),
                    >= ManualOutBase => Rectangle.Round(PanelRectImage(_selection)),
                    >= ManualBase => Rectangle.Round(ManualZoneImage(_selection - ManualBase)),
                    _ => Rectangle.Round(PanelRectImage(_selection)),
                };
                // Состояние для отмены фиксируем до реального изменения (один раз).
                if (!_undoPushed)
                {
                    _undoPushed = true;
                    _undoPendingOnMouseUp = true;
                    PushUndo();
                }
                _dragging = true;
                return;
            }
        }

        // Модель «Клик = выбор/слой, зажатие = тащить под курсором».
        // При зажатии В ПЕРВУЮ ОЧЕРЕДЬ захватываем уже выбранный объект, если он лежит
        // под курсором (иначе выделен «Игрок 4», а тащится «Карта» под мышью). Если под
        // курсором нет выбранного — берём верхний объект (меньшая/вложенная область).
        // Выбор при этом НЕ меняется до реального старта движения (в MouseMove), чтобы
        // клик без движения остался выбором/переключением слоя.
        _mouseDownPoint = e.Location;

        int grabTarget = SelNone;
        // 1) Выбранный объект лежит под курсором — тащим его (даже если он не в кандидатах
        //    из-за флагов Enabled/ShowOutput: выбранную Карту/подношение двигаем всегда).
        if (_selection != SelNone && IsInsideSelectionArea(e.Location))
        {
            grabTarget = _selection;
        }
        else if (BuildCandidates(e.Location).Count > 0)
        {
            // 2) Иначе — верхний объект под курсором (меньшая/вложенная область приоритетнее).
            grabTarget = BuildCandidates(e.Location)[0];
        }
        else if (_image != null)
        {
            // 3) Пустая область (курсор-палец): зажатие панорамирует камеру (сдвиг _offset).
            _panStart = e.Location;
            _offsetStartPan = _offset;
            _canvas.Cursor = Cursors.Hand;
        }

        if (grabTarget != SelNone)
        {
            _dragStart = e.Location;
            if (grabTarget is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone)
            {
                _pendingDragItem = SelNone;
                _dragMoveItem = grabTarget; // захваченная зона: ветка _dragMode==3 использует её, а не _selection
                _dragMode = 3;
                _dragRectStart = grabTarget switch
                {
                    SelKillerZone => Rectangle.Round(KillerZoneImage()),
                    SelMyZone => Rectangle.Round(MyZoneImage()),
                    SelMapZone => Rectangle.Round(MapZoneImage()),
                    _ => Rectangle.Round(SurvivorsZoneImage()),
                };
                if (!_undoPushed)
                {
                    _undoPushed = true;
                    _undoPendingOnMouseUp = true;
                    PushUndo();
                }
                // _dragging НЕ ставим сразу: клик без движения должен остаться кликом
                // (выбор/переключение слоя). Ветка _dragMode==3 в MouseMove отработает
                // при реальном движении независимо от _dragging.
            }
            else
            {
                // Shift+клик — это мультивыбор, а не перетаскивание: не заводим драг,
                // чтобы случайное лёгкое движение не тащило объект вместо Shift-выбора.
                if (_shiftDown)
                {
                    _pendingDragItem = SelNone;
                    _dragMoveItem = SelNone;
                }
                else
                {
                    _pendingDragItem = grabTarget;
                    _dragMoveItem = grabTarget;
                }
            }
        }
        else
            _pendingDragItem = SelNone;
    }

    private void StartDragMove(MouseEventArgs e)
    {
        _dragMode = 1;
        _dragStart = e.Location;
        _dragMoveItem = _selection;
        _pendingDragItem = _selection;
        _dragPosStart = _selection is SelKiller or SelMy or SelMap or >= ManualBase
            ? _selection >= ManualBase && _selection < ManualOutBase
                ? new PointF(L.ManualZoneAt(_selection - ManualBase)?.CaptLeft ?? 0f,
                             L.ManualZoneAt(_selection - ManualBase)?.CaptTop ?? 0f)
                : new PointF(AreaItem(_selection).X, AreaItem(_selection).Y)
            : new PointF(L.Panels[_selection].X, L.Panels[_selection].Y);
        // Состояние для отмены фиксируем ДО первого реального изменения, в момент
        // начала перетаскивания. Возможный простой клик-выделение (без движения)
        // подтверждается в CanvasMouseUp и не создаёт истории.
        if (!_undoPushed)
        {
            _undoPushed = true;
            _undoPendingOnMouseUp = true;
            PushUndo();
        }
        _dragging = true;
        _canvas.Cursor = Cursors.SizeAll;
    }

    private void StartDragZone(MouseEventArgs e, int zone)
    {
        _dragMode = 3;
        _dragStart = e.Location;
        _dragMoveItem = zone;
        _pendingDragItem = zone;
        _dragRectStart = zone switch
        {
            SelKillerZone => Rectangle.Round(KillerZoneImage()),
            SelMyZone => Rectangle.Round(MyZoneImage()),
            SelMapZone => Rectangle.Round(MapZoneImage()),
            _ when zone >= ManualBase => Rectangle.Round(ManualZoneImage(zone - ManualBase)),
            _ => Rectangle.Round(SurvivorsZoneImage()),
        };
        // Состояние для отмены фиксируем до реального изменения (см. StartDragMove).
        if (!_undoPushed)
        {
            _undoPushed = true;
            _undoPendingOnMouseUp = true;
            PushUndo();
        }
        _dragging = true;
        _canvas.Cursor = Cursors.SizeAll;
    }

    private void SetZone(int zone, Rectangle imgRect, bool touch = true)
    {
        float l = Math.Clamp((float)imgRect.X / _imgW, 0f, 1f);
        float t = Math.Clamp((float)imgRect.Y / _imgH, 0f, 1f);
        float w = Math.Clamp((float)imgRect.Width / _imgW, 0.002f, 1f - l);
        float h = Math.Clamp((float)imgRect.Height / _imgH, 0.002f, 1f - t);

        if (zone == SelSurvivorsZone)
        {
            L.CaptLeft = l;
            L.CaptTop = t;
            L.CaptWidth = w;
            L.CaptHeight = h;
            float step = h / Math.Max(1, L.Rows);
            L.RowStepFrac = step;
            L.RowHeightFrac = step * 0.89f;
        }
        else if (zone == SelKillerZone)
        {
            var k = L.KillerOffering;
            k.CaptLeft = l;
            k.CaptTop = t;
            k.CaptWidth = w;
            k.CaptHeight = h;
        }
        else if (zone == SelMyZone)
        {
            var m = L.MyOffering;
            m.CaptLeft = l;
            m.CaptTop = t;
            m.CaptWidth = w;
            m.CaptHeight = h;
        }
        else if (zone == SelMapZone)
        {
            var m = L.MapZone;
            m.CaptLeft = l;
            m.CaptTop = t;
            m.CaptWidth = w;
            m.CaptHeight = h;
        }
        else if (zone >= ManualBase)
        {
            var z = L.ManualZoneAt(zone - ManualBase);
            if (z != null)
            {
                z.CaptLeft = l;
                z.CaptTop = t;
                z.CaptWidth = w;
                z.CaptHeight = h;
                // Кроп и вывод — независимые сущности: изменение кропа НЕ двигает вывод.
                // Вывод настраивается отдельно (X/Y/Scale) как у авто-панели.
            }
        }
        if (touch)
            Touch();
        RefreshPositionLabel();
    }

    private void CanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (_image == null)
            return;

        // Микро-дрожание мыши при клике (менее 3 px) не считается перемещением/правкой.
        if (_dragging && _dragMode is 1 or 2 or 3)
        {
            int dist = Math.Abs(e.Location.X - _dragStart.X) + Math.Abs(e.Location.Y - _dragStart.Y);
            if (dist < 3)
                return;
        }

        if (_drawingZone && _zoneTarget >= 0)
        {
            var start = _zoneTarget switch
            {
                SelKillerZone => Rectangle.Round(KillerZoneImage()),
                SelMyZone => Rectangle.Round(MyZoneImage()),
                SelMapZone => Rectangle.Round(MapZoneImage()),
                _ => Rectangle.Round(SurvivorsZoneImage()),
            };
            var (lx, ty, w, h) = ZoneStartValues;
            var cur = ToImage(e.Location);
            int x = Math.Min(lx, (int)cur.X);
            int y = Math.Min(ty, (int)cur.Y);
            var rect = new Rectangle(x, y, Math.Abs(lx - (int)cur.X), Math.Abs(ty - (int)cur.Y));
            // Клик/дрожание без реального растягивания (рамка < 3 px) не считается правкой:
            // модель не трогаем вовсе, иначе зона «схлопывалась» бы в 1×1 без dirty.
            if (rect.Width > 3 && rect.Height > 3)
                SetZone(_zoneTarget, rect, touch: true);
            _canvas.Invalidate();
            return;
        }

        // Панорамирование камеры: зажатие по пустой области двигает _offset (курсор-палец).
        if (_panStart != default && _dragMode == 0 && _pendingDragItem == SelNone && !_drawingZone)
        {
            _offset = new PointF(
                _offsetStartPan.X + (e.Location.X - _panStart.X),
                _offsetStartPan.Y + (e.Location.Y - _panStart.Y));
            _canvas.Invalidate();
            return;
        }

        // Начало перетаскивания: MouseDown «захватил» верхний объект под курсором
        // (_pendingDragItem). Движение мыши (>5px) стартует перенос. Перенос всегда
        // тащит тот объект, который был захвачен при зажатии, независимо от того,
        // выбран ли он (зажатие сразу тащит без предварительного клика).
        // В MouseMove кнопка может приходить как None — зажатие уже зафиксировано
        // в MouseDown (там _pendingDragItem установлен только при левой кнопке).
        if (!_dragging && _pendingDragItem != SelNone && !_drawingZone)
        {
            int dist = Math.Abs(e.Location.X - _dragStart.X) + Math.Abs(e.Location.Y - _dragStart.Y);
            if (dist > RepeatClickRadius)
            {
                _dragMoveItem = _pendingDragItem;
                // Стартовые позиции участников мультивыбора: двигаем набор от этих позиций
                // с общим сдвигом fx/fy (как стрелки). Без фиксации каждый кадр добавлял бы
                // приращение от точки зажатия к уже изменённой позиции — «улетает» по первому вектору.
                _multiDragStart.Clear();
                if (_multiSel.Count > 0 && _multiSel.Contains(_pendingDragItem))
                {
                    foreach (int mItem in _multiSel)
                    {
                        var zz = AreaItem(mItem);
                        if (zz != null)
                        {
                            _multiDragStart[mItem] = mItem is SelKiller or SelMy or SelMap or >= ManualOutBase
                                ? new PointF(zz.X, zz.Y)
                                : mItem >= ManualBase
                                    ? new PointF(zz.CaptLeft, zz.CaptTop)
                                    : new PointF(zz.X, zz.Y);
                        }
                    }
                }
                _dragPosStart = _dragMoveItem >= ManualBase && _dragMoveItem < ManualOutBase
                    ? new PointF(L.ManualZoneAt(_dragMoveItem - ManualBase)?.CaptLeft ?? 0f,
                                 L.ManualZoneAt(_dragMoveItem - ManualBase)?.CaptTop ?? 0f)
                    : _dragMoveItem is SelKiller or SelMy or SelMap or >= ManualBase and < ManualOutBase or >= ManualOutBase
                        ? new PointF(AreaItem(_dragMoveItem).X, AreaItem(_dragMoveItem).Y)
                        : new PointF(L.Panels[_dragMoveItem].X, L.Panels[_dragMoveItem].Y);
                // _dragStart НЕ перезаписываем: он уже фиксирует точку ЗАЖАТИЯ из MouseDown,
                // от неё считаются fx/fy. Запись e.Location здесь обнулила бы сдвиг.
                if (!_undoPushed)
                {
                    _undoPushed = true;
                    _undoPendingOnMouseUp = true;
                    PushUndo();
                }
                // Выделяем именно захваченный объект, чтобы рамка/маркер совпадали с тем,
                // что реально тащим (раньше оставался выбор «Игрок 4» при переносе «Карты»).
                if (_selection != _dragMoveItem && _dragMoveItem != SelNone)
                    SelectItem(_dragMoveItem);
                _dragging = true;
                _canvas.Cursor = Cursors.SizeAll;
            }
        }

        // --- Перемещение: двигаем ТОЛЬКО захваченный объект (_dragMoveItem), ---
        // выбор не трогаем, что бы ни оказалось под курсором.
        if (_dragging && _dragMoveItem != SelNone)
        {
            var start = ToImage(_dragStart);
            var cur = ToImage(e.Location);
            float fx = (cur.X - start.X) / _imgW;
            float fy = (cur.Y - start.Y) / _imgH;

            int mi = _dragMoveItem;

            // Мультивыбор: захваченный объект — участник набора; двигаем ВСЕ элементы
            // набора одинаково (приращение fx,fy от их ПОЗИЦИЙ НА МОМЕНТ ЗАЖАТИЯ), как стрелки.
            // Это согласует мышь со стрелками (_multiSel движется целиком) и не «улетает»:
            // без базы каждый кадр добавлял бы абсолютный сдвиг от точки зажатия.
            if (_multiSel.Count > 0 && _multiSel.Contains(mi))
            {
                Touch();
                foreach (int mItem in _multiSel)
                {
                    if (mItem == SelSurvivorsZone)
                    {
                        L.CaptLeft = Math.Clamp(L.CaptLeft + fx, 0f, 1f);
                        L.CaptTop = Math.Clamp(L.CaptTop + fy, 0f, 1f);
                    }
                    else if (mItem == SelKillerZone)
                    {
                        var k = L.KillerOffering;
                        k.CaptLeft = Math.Clamp(k.CaptLeft + fx, 0f, 1f);
                        k.CaptTop = Math.Clamp(k.CaptTop + fy, 0f, 1f);
                    }
                    else if (mItem == SelMyZone)
                    {
                        var m = L.MyOffering;
                        m.CaptLeft = Math.Clamp(m.CaptLeft + fx, 0f, 1f);
                        m.CaptTop = Math.Clamp(m.CaptTop + fy, 0f, 1f);
                    }
                    else if (mItem == SelMapZone)
                    {
                        var m = L.MapZone;
                        m.CaptLeft = Math.Clamp(m.CaptLeft + fx, 0f, 1f);
                        m.CaptTop = Math.Clamp(m.CaptTop + fy, 0f, 1f);
                    }
                    else if (mItem == SelKiller)
                    {
                        L.KillerOffering.X = Math.Clamp(L.KillerOffering.X + fx, 0f, 1f);
                        L.KillerOffering.Y = Math.Clamp(L.KillerOffering.Y + fy, 0f, 1f);
                    }
                    else if (mItem == SelMy)
                    {
                        L.MyOffering.X = Math.Clamp(L.MyOffering.X + fx, 0f, 1f);
                        L.MyOffering.Y = Math.Clamp(L.MyOffering.Y + fy, 0f, 1f);
                    }
                    else if (mItem == SelMap)
                    {
                        L.MapZone.X = Math.Clamp(L.MapZone.X + fx, 0f, 1f);
                        L.MapZone.Y = Math.Clamp(L.MapZone.Y + fy, 0f, 1f);
                    }
                    else if (mItem >= ManualBase)
                    {
                        var a = AreaItem(mItem);
                        if (_multiDragStart.TryGetValue(mItem, out var ms))
                        {
                            if (mItem < ManualOutBase)
                            {
                                float w = a.CaptWidth, h = a.CaptHeight;
                                a.CaptLeft = Math.Clamp(ms.X + fx, 0f, 1f - w);
                                a.CaptTop = Math.Clamp(ms.Y + fy, 0f, 1f - h);
                            }
                            else
                            {
                                a.X = Math.Clamp(ms.X + fx, 0f, 1f);
                                a.Y = Math.Clamp(ms.Y + fy, 0f, 1f);
                            }
                        }
                        else
                        {
                            // Не попал в стартовую базу (например, объект добавлен в набор позже):
                            // двигаем от текущей позиции с приращением — поведение как раньше.
                            if (mItem < ManualOutBase)
                            {
                                float w = a.CaptWidth, h = a.CaptHeight;
                                a.CaptLeft = Math.Clamp(a.CaptLeft + fx, 0f, 1f - w);
                                a.CaptTop = Math.Clamp(a.CaptTop + fy, 0f, 1f - h);
                            }
                            else
                            {
                                a.X = Math.Clamp(a.X + fx, 0f, 1f);
                                a.Y = Math.Clamp(a.Y + fy, 0f, 1f);
                            }
                        }
                    }
                    else if (mItem is >= 0 and < 4)
                    {
                        var p = L.Panels[mItem];
                        if (_multiDragStart.TryGetValue(mItem, out var ms))
                        {
                            p.X = Math.Clamp(ms.X + fx, 0f, 1f);
                            p.Y = Math.Clamp(ms.Y + fy, 0f, 1f);
                        }
                        else
                        {
                            p.X = Math.Clamp(p.X + fx, 0f, 1f);
                            p.Y = Math.Clamp(p.Y + fy, 0f, 1f);
                        }
                    }
                }
                RefreshPositionLabel();
                _canvas.Invalidate();
                return;
            }

            if (mi == SelKiller)
            {
                L.KillerOffering.X = Math.Clamp(_dragPosStart.X + fx, 0f, 1f);
                L.KillerOffering.Y = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f);
            }
            else if (mi >= ManualBase)
            {
                // Ручная зона: кроп (ManualBase+i) двигает CaptLeft/Top, вывод (ManualOutBase+i) — X/Y.
                if (mi < ManualOutBase)
                {
                    var z = L.ManualZoneAt(mi - ManualBase);
                    if (z != null)
                    {
                        float w = z.CaptWidth, h = z.CaptHeight;
                        z.CaptLeft = Math.Clamp(_dragPosStart.X + fx, 0f, 1f - w);
                        z.CaptTop = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f - h);
                        Touch();
                        RefreshPositionLabel();
                        _canvas.Invalidate();
                        return;
                    }
                }
                else
                {
                    var a = AreaItem(mi);
                    a.X = Math.Clamp(_dragPosStart.X + fx, 0f, 1f);
                    a.Y = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f);
                }
            }
            else if (mi is SelMy or SelMap)
            {
                var a = AreaItem(mi);
                a.X = Math.Clamp(_dragPosStart.X + fx, 0f, 1f);
                a.Y = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f);
            }
else if (mi is >= 0 and < 4)
            {
                var p = L.Panels[mi];
                p.X = Math.Clamp(_dragPosStart.X + fx, 0f, 1f);
                p.Y = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f);
            }
            // mi может оказаться зоной-областью (Sel*Zone), если сюда попал до включения
            // _dragMode==3 — не даём уйти в L.Panels[зонa] (защита от ArgumentOutOfRange).

            Touch();
            _canvas.Invalidate();
            return;
        }

        // Перенос зон-областей (захваченная зона двигается за курсором).
        // _dragMode==3 устанавливается в CanvasMouseDown для зон-областей и в StartDragZone.
        // Переносим ИМЕННО захваченную зону (_dragMoveItem), а не _selection: выбор может
        // остаться на другой области (клик не менял его), иначе сдвиг применялся бы
        // к неверной зоне, «из позиции другой области».
        int zoneDragItem = _dragMoveItem;
        if (_dragMode == 3 && zoneDragItem is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone)
        {
            // Выделяем захваченную зону (аналогично старту переноса), чтобы рамка/маркер
            // совпадали с тащимым объектом, а не оставались на другом.
            if (_selection != zoneDragItem)
                SelectItem(zoneDragItem);
            var start = ToImage(_dragStart);
            var cur = ToImage(e.Location);
            int dx = (int)(cur.X - start.X);
            int dy = (int)(cur.Y - start.Y);

            var baseRect = _dragRectStart;
            int nx = Math.Clamp(baseRect.X + dx, 0, Math.Max(0, _imgW - baseRect.Width));
            int ny = Math.Clamp(baseRect.Y + dy, 0, Math.Max(0, _imgH - baseRect.Height));
            SetZone(zoneDragItem, new Rectangle(nx, ny, baseRect.Width, baseRect.Height));
            _canvas.Invalidate();
            return;
        }

        // Ресайз: тянем правый нижний угол выбранного объекта.
        // Зоны и кроп ручных зон меняют размер (SetZone); панели/подношения — масштаб.
        if (_dragMode == 2 && _selection is not SelNone)
        {
            if (_selection is SelSurvivorsZone or SelKillerZone or SelMyZone or SelMapZone
                or (>= ManualBase and < ManualOutBase))
            {
                var baseRect = _dragRectStart;
                var cur = ToImage(e.Location);
                int w = Math.Max(2, (int)cur.X - baseRect.X);
                int h = Math.Max(2, (int)cur.Y - baseRect.Y);

                // Shift при ресайзе формы сохраняет пропорции (ромб/квадрат/круг — 1:1,
                // гекс — 0.866×H, прямоугольник — текущее соотношение сторон зоны);
                // без Shift форма меняется свободно вместе с зоной.
                // Проверяем ЖИВОЕ состояние Shift в момент движения: пользователь может нажать
                // Shift уже во время перетаскивания угла.
                bool shiftNow = (_shiftDown || (ModifierKeys & Keys.Shift) != 0) && _selection >= ManualBase;
                if (shiftNow)
                {
                    var szn = L.ManualZoneAt(_selection - ManualBase);
                    if (szn != null)
                    {
                        var sq = ApplyShiftResize(szn.Shape, baseRect.Width, baseRect.Height, w, h);
                        w = sq.W;
                        h = sq.H;
                    }
                }

                var nr = new Rectangle(baseRect.X, baseRect.Y, w, h);
                SetZone(_selection, nr);
                _canvas.Invalidate();
                return;
            }

            var p = ToImage(e.Location);
            var rect = PanelRectImage(_selection);
            float baseW = BasePanelSize(_selection).W;
            float scale = Math.Clamp((p.X - rect.X) / Math.Max(1f, baseW), 0.5f, 3f);

            if (_selection == SelKiller)
            {
                L.KillerOffering.Scale = scale;
                L.KillerOffering.OutW = 0;
                L.KillerOffering.OutH = 0;
            }
            else if (_selection == SelMy)
            {
                L.MyOffering.Scale = scale;
                L.MyOffering.OutW = 0;
                L.MyOffering.OutH = 0;
            }
            else if (_selection == SelMap)
            {
                L.MapZone.Scale = scale;
                L.MapZone.OutW = 0;
                L.MapZone.OutH = 0;
            }
            else if (_selection >= ManualOutBase)
            {
                // Вывод ручной зоны: ресайз меняет ПИКСЕЛЬНЫЙ размер OutW/OutH напрямую
                // (раньше ставили Scale и сбрасывали OutW/OutH → вывод не увеличивался).
                var a = AreaItem(_selection);
                var baseRect = _dragRectStart;
                var cur2 = ToImage(e.Location);
                int ow = Math.Max(2, (int)(cur2.X - baseRect.X));
                int oh = Math.Max(2, (int)(cur2.Y - baseRect.Y));
                // Без Shift — свободный ресайз вывода; с Shift — пропорции сохраняются
                // (круг/ромб/квадрат 1:1, гекс 0.866×H, прямоугольник — текущее соотношение).
                bool shiftOut = (_shiftDown || (ModifierKeys & Keys.Shift) != 0);
                if (shiftOut)
                {
                    var sq = ApplyShiftResize(a.Shape, baseRect.Width, baseRect.Height, ow, oh);
                    ow = sq.W;
                    oh = sq.H;
                }
                a.SetOutPixels(ow, oh, _imgW, _imgH);
            }
            else if (_selection >= 0 && _selection < 4)
            {
                var pn = L.Panels[_selection];
                pn.Scale = scale;
                pn.SetOutPixels(0, 0, _imgW, _imgH);
            }
            else
            {
                return;
            }

            Touch();
            RefreshPositionLabel();
            _canvas.Invalidate();
            return;
        }

        // Курсор перемещения/изменения размера: показываем ТОЛЬКО если под курсором
        // объект, который реально можно двигать при клике (выделен или выбирается кликом).
        Cursor want = Cursors.Default;
        if (_selection != SelNone)
        {
            var selRect = _selection == SelSurvivorsZone ? ToCanvas(SurvivorsZoneImage())
                : _selection == SelKillerZone ? ToCanvas(KillerZoneImage())
                : _selection == SelMyZone ? ToCanvas(MyZoneImage())
                : _selection == SelMapZone ? ToCanvas(MapZoneImage())
                : _selection >= ManualOutBase ? ToCanvas(PanelRectImage(_selection))
                : _selection >= ManualBase ? ToCanvas(ManualZoneImage(_selection - ManualBase))
                : ToCanvas(PanelRectImage(_selection));
            bool isRhombusCur = _selection >= ManualBase
                && L.ManualZoneAt(_selection >= ManualOutBase ? _selection - ManualOutBase : _selection - ManualBase)?.Shape == AreaShape.Rhombus;
            if (HandleRectFor(selRect, isRhombusCur).Contains(e.Location))
                want = Cursors.SizeNWSE; // правый нижний угол
            else if (IsInsideSelectionArea(e.Location))
                want = Cursors.SizeAll; // внутри выбранного объекта — можно двигать
        }
        if (want == Cursors.Default)
        {
            // Не выбран: показываем SizeAll над любым выбираемым объектом —
            // канвас-клик на нём начнёт перемещение.
            for (int i = 0; i < 4; i++)
            {
                if (L.Panels[i].Hidden) continue;
                if (ToCanvas(PanelRectImage(i)).Contains(e.Location)) { want = Cursors.SizeAll; break; }
            }
            if (want == Cursors.Default)
            {
                // Ручные зоны — только своего режима (в «Панелях» — доп. зоны «Панелей»).
                for (int i = L.ManualZones.Count - 1; i >= 0; i--)
                {
                    var z = L.ManualZones[i];
                    if (!ZoneInMode(z) || !z.Enabled) continue;
                    if (ToCanvas(ManualZoneImage(i)).Contains(e.Location))
                    { want = Cursors.SizeAll; break; }
                    if (z.ShowOutput && ToCanvas(PanelRectImage(ManualOutBase + i)).Contains(e.Location))
                    { want = Cursors.SizeAll; break; }
                }
            }
        }
        if (L.KillerOffering.Enabled && want == Cursors.Default
            && ToCanvas(PanelRectImage(SelKiller)).Contains(e.Location))
            want = Cursors.SizeAll;
        if (L.MyOffering.Enabled && want == Cursors.Default
            && ToCanvas(PanelRectImage(SelMy)).Contains(e.Location))
            want = Cursors.SizeAll;
        if (L.MapZone.Enabled && want == Cursors.Default
            && ToCanvas(PanelRectImage(SelMap)).Contains(e.Location))
            want = Cursors.SizeAll;
        if (want == Cursors.Default
            && ((L.ShowSurvivorsZone && ToCanvas(SurvivorsZoneImage()).Contains(e.Location))
                || (L.ShowKillerZone && ToCanvas(KillerZoneImage()).Contains(e.Location))
                || (L.ShowMyZone && ToCanvas(MyZoneImage()).Contains(e.Location))
                || (L.ShowMapZone && ToCanvas(MapZoneImage()).Contains(e.Location))))
            want = Cursors.Hand;

        // Пустая область (нет ни одного объекта под курсором) — зажатие панорамирует камеру,
        // поэтому показываем палец (Cursors.Hand) как приглашение к перемещению вида.
        if (want == Cursors.Default && _image != null)
        {
            var anyItem = false;
            if (_selection != SelNone && IsInsideSelectionArea(e.Location))
                anyItem = true;
            else if (BuildCandidates(e.Location).Count > 0)
                anyItem = true;
            if (!anyItem)
                want = Cursors.Hand;
        }

        if (_canvas.Cursor != want)
            _canvas.Cursor = want;
    }

    private (int X, int Y, int W, int H) ZoneStartValues
    {
        get
        {
            var r = _zoneTarget switch
            {
                SelKillerZone => KillerZoneImage(),
                SelMyZone => MyZoneImage(),
                SelMapZone => MapZoneImage(),
                _ => SurvivorsZoneImage(),
            };
            return ((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
        }
    }

    /// <summary>
    /// Жёсткий сброс состояния перетаскивания. Вызывается при потере захвата мыши
    /// (MouseCaptureChanged) и в конце MouseUp, чтобы перетаскивание никогда не
    /// «залипало»: после любого отпускания кнопки новый клик/движение не тащат объект.
    /// </summary>
    private void ResetDragState()
    {
        // НЕ снимаем запись undo здесь: MouseUp сам решает — после реального
        // перетаскивания запись (начало движения) остаётся в истории, и Undo вернёт
        // именно к началу этого перемещения, а не ко всему набору изменений.
        _undoPushed = false;
        _dragMode = 0;
        _dragging = false;
        _drawingZone = false;
        _pendingDragItem = SelNone;
        _dragMoveItem = SelNone;
        _multiDragStart.Clear();
        _panStart = default;
        _canvas.Cursor = Cursors.Default;
    }

    private void CanvasMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;

        if (_drawingZone)
        {
            _drawingZone = false;
            var target = _zoneTarget;
            bool zoneChanged = _gestureChanged;
            // Клик без растягивания (рамка < 3 px) область не менял — снимаем снимок «до»
            // и гасим кнопку «Отменить», чтобы она не горела на пустой истории.
            if (!zoneChanged && _undoPendingOnMouseUp)
            {
                if (_undoStack.Count > 0)
                    _undoStack.RemoveAt(_undoStack.Count - 1);
                RefreshUndoButtons();
            }
            _undoPendingOnMouseUp = false;
            _gestureChanged = false;
            CancelZoneMode(silent: true);
            if (target >= 0)
            {
                SelectItem(target);
                // Активная зона (по которой идёт перетаскивание) восстанавливается после
                // CancelZoneMode — иначе _zoneTarget=-1 и следующий клик/перетаскивание
                // зоны не находит активную область.
                _zoneTarget = target;
                var r = target switch
                {
                    SelKillerZone => KillerZoneImage(),
                    SelMyZone => MyZoneImage(),
                    SelMapZone => MapZoneImage(),
                    _ => SurvivorsZoneImage(),
                };
                UpdateStatus(!zoneChanged
                    ? Loc.T("Область не изменена.")
                    : r.Width > 10 && r.Height > 10
                        ? Loc.T("Область задана.")
                        : Loc.T("Слишком маленькая область — обведите ещё раз."));
            }
            _canvas.Invalidate();
            ResetDragState();
            return;
        }

        // Различаем «клик» (отпускание без движения) и «перетаскивание».
        int dist = Math.Abs(e.Location.X - _mouseDownPoint.X) + Math.Abs(e.Location.Y - _mouseDownPoint.Y);
        bool wasDrag = _dragging || dist > RepeatClickRadius;
        int grabbed = _pendingDragItem;

        // Если снимок «до» был положен на старте жеста (MouseDown), но реального изменения
        // не произошло (клик по маркеру ресайза/зоне без перемещения) — снимаем запись
        // и сразу гасим кнопку «Отменить», чтобы она не горела на пустой истории.
        // Решаем по фактическому изменению (_gestureChanged), а не по wasDrag:
        // клик по маркеру ставит _dragging=true ещё в MouseDown.
        if (_undoPendingOnMouseUp && !_gestureChanged)
        {
            if (_undoStack.Count > 0)
                _undoStack.RemoveAt(_undoStack.Count - 1);
            RefreshUndoButtons();
        }
        // Флаг снимаем всегда (при реальном драге тоже) — иначе следующий простой клик
        // «съедал» бы запись истории от предыдущего перемещения.
        _undoPendingOnMouseUp = false;
        _gestureChanged = false;

        ResetDragState();

        if (wasDrag)
            return;

        // --- Клик (нажатие+отпускание без движения): выбор/переключение слоя ---

        var candidates = BuildCandidates(e.Location);

        if (candidates.Count == 0)
        {
            // Пустой клик — снять выбор.
            _multiSel.Clear();
            SelectItem(SelNone);
            _lastSelClick = new Point(-1, -1);
            _lastSelClickItem = SelNone;
            return;
        }

        // Клик по уже выбранному объекту (повторный в радиусе) — следующий слой ниже.
        // Для зон-областей _pendingDragItem не выставляется (мы их тащим через
        // _dragMode==3), поэтому «повторность» определяем по последнему выбранному
        // кликом объекту, а не по grabbed.
        bool repeatedOnSelection = _selection != SelNone
            && !_shiftDown
            && (_lastSelClickItem == _selection || grabbed == _selection)
            && candidates.IndexOf(_selection) >= 0
            && Math.Abs(e.Location.X - _lastSelClick.X) <= RepeatClickRadius
            && Math.Abs(e.Location.Y - _lastSelClick.Y) <= RepeatClickRadius;

        int item;
        if (repeatedOnSelection)
        {
            int pos = candidates.IndexOf(_selection);
            item = pos + 1 < candidates.Count ? candidates[pos + 1] : _selection;
        }
        else
        {
            // Первый клик — верхний объект под курсором.
            item = candidates[0];
        }

        // Shift+клик — мультивыбор: добавляем/убираем объект из набора, не сбрасывая
        // остальные выбранные (зоны захвата/вывода/разные объекты одновременно).
        // Без Shift — обычный одиночный выбор. Shift фиксируем в MouseDown (_shiftDown),
        // чтобы не зависеть от отпускания клавиши до MouseUp.
        bool shift = _shiftDown;
        if (shift)
        {
            ToggleMultiSelect(item, e.Location);
            return;
        }

        _multiSel.Clear();
        SelectItem(item);
        _lastSelClick = e.Location;
        _lastSelClickItem = item;
    }

    /// <summary>Shift-клик по объекту: добавляет его в мультивыбор (или убирает, если
    /// он уже активен), сохраняя остальные выбранные объекты.</summary>
    private void ToggleMultiSelect(int item, Point click)
    {
        if (_selection == item)
        {
            _multiSel.Remove(item);
            if (_multiSel.Count == 0)
            {
                SelectItem(SelNone);
            }
            else
            {
                int next = _multiSel.Last();
                _selection = next;
                SelectItem(next);
            }
        }
        else
        {
            if (_selection != SelNone)
                _multiSel.Add(_selection);
            _multiSel.Add(item);
            SelectItem(item);
        }
        _lastSelClick = click;
        _lastSelClickItem = item;
    }

    /// <summary>Shift-ресайз: сохраняет пропорции формы зоны.
    /// Ромб/квадрат/круг — 1:1 (правильная фигура, круг не вытягивается в эллипс);
    /// вертикальный шестиугольник — ширина 0.866 от ВЫСОТЫ жеста (высота остаётся как тянет
    /// пользователь, иначе при вытягивании вширь гекс «переворачивается» и искажается);
    /// прямоугольник — без изменений.</summary>
    internal static (int W, int H) ApplyShiftSquareResize(int shape, int w, int h)
    {
        switch (shape)
        {
            case AreaShape.Rhombus:
            case AreaShape.Square:
            case AreaShape.Circle:
                {
                    int side = Math.Max(w, h);
                    return (side, side);
                }
            case AreaShape.Hexagon:
                {
                    // Оставляем высоту жеста, ширину делаем 0.866 × высоты (вертикальный гекс).
                    int side = Math.Max(8, h);
                    return ((int)Math.Round(side * 0.866f), side);
                }
            default:
                return (w, h);
        }
    }

    /// <summary>Shift-ресайз: у фигур — идеальные пропорции (ApplyShiftSquareResize:
    /// круг/ромб/квадрат 1:1, гекс 0.866×H), у прямоугольника — текущее соотношение сторон
    /// зоны (baseW×baseH до жеста), т.е. обычное пропорциональное масштабирование.</summary>
    internal static (int W, int H) ApplyShiftResize(int shape, int baseW, int baseH, int w, int h)
    {
        if (shape != AreaShape.Rectangle)
            return ApplyShiftSquareResize(shape, w, h);
        if (baseW <= 0 || baseH <= 0)
            return (w, h);
        float kx = w / (float)baseW;
        float ky = h / (float)baseH;
        if (kx >= ky)
            return (w, Math.Max(2, (int)Math.Round(w * baseH / (float)baseW)));
        return (Math.Max(2, (int)Math.Round(h * baseW / (float)baseH)), h);
    }

    private void UpdateStatus(string text) => _status.Text = text;

    // ------------------------------------------------------------------ сохранение

    private void SaveAndClose()
    {
        if (L.CaptWidth < 0.01f || L.CaptHeight < 0.01f)
        {
            MessageBox.Show(this,
                Loc.T("Сначала выделите область всех выживших: «Выделить область выживших»."),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        L.Rows = 4;
        float step = L.CaptHeight / L.Rows;
        L.RowStepFrac = step;
        L.RowHeightFrac = step * 0.89f;
        L.Normalize();

        // «Базовый» — эталон: сохранить в него нельзя. Сохранение уходит через SaveProfile
        // (там диалог «создать новый профиль»), чтобы не создавать профили автоматически.
        if (!_dirty && !LayoutProfiles.IsBase(_settings.ActiveLayout))
        {
            _apply();
            Close();
            return;
        }

        SaveProfile();
        if (_dirty)
            return; // пользователь отменил сохранение — не закрываем

        _settings.Save();
        _apply();
        Close();
    }

    private void CancelAndClose()
    {
        // Откат несохранённых правок: возвращаемся к последнему сохранённому состоянию профиля.
        // «Базовый» не перезаписываем — при отмене просто возвращаем его состояние в памяти.
        if (!LayoutProfiles.IsBase(_settings.ActiveLayout))
            LayoutProfiles.Save(_settings.ActiveLayout, _savedLayout.Clone());
        _settings.Layout = _savedLayout.Clone();
        // Непрозрачность/время показа — часть профиля: восстанавливаем из сохранённого профиля.
        _settings.Opacity = _settings.Layout.Opacity;
        _settings.ShowDurationMs = _settings.Layout.ShowDurationMs;
        _dirty = false;
        _settings.Save();
        _apply();
        Close();
    }

    /// <summary>
    /// «Отмена»: откатывает изменения текущего профиля к последнему сохранённому состоянию,
    /// НЕ закрывая редактор. История Undo/Redo очищается — состояние совпадает с сохранённым.
    /// </summary>
    private void RevertProfileChanges()
    {
        if (_profileCombo.SelectedItem is not string name || string.IsNullOrWhiteSpace(name))
            return;

        // Загружаем сохранённую версию активного профиля.
        var saved = LayoutProfiles.Load(name) ?? _savedLayout.Clone();
        _settings.Layout = saved.Clone();
        _settings.Layout.Normalize();
        _settings.ActiveLayout = name;
        // Непрозрачность/время показа — часть профиля: восстанавливаем из сохранённого профиля.
        _settings.Opacity = _settings.Layout.Opacity;
        _settings.ShowDurationMs = _settings.Layout.ShowDurationMs;
        _savedLayout = _settings.Layout.Clone();
        _dirty = false;
        _undoStack.Clear();
        _redoStack.Clear();
        RefreshUndoButtons();
        RefreshDirty();
        RefreshKillerInfo();
        RestoreZoneFromLayout();
        SelectItem(_selection);
        RefreshDisplayControls();
        // В ручном режиме после отката показываем только ручные зоны (авто-зоны скрыты),
        // режим не меняем — отменяем только значения до сохранённого профиля.
        // НО обязательно синхронизируем UI с L.ZoneMode из загруженного профиля:
        // иначе при откате с ZoneMode=0 кнопки и логика остаются «ручными»,
        // а экран (видимость блоков) — авто. SetZoneMode не вызываем напрямую:
        // он при пустом списке ручных зон создаёт заготовку и делает Touch() → _dirty=true.
        bool manual = _settings.Layout.ZoneMode == 1;
        if (_btnZoneAuto != null && _btnZoneManual != null)
        {
            _btnZoneAuto.BackColor = manual ? Theme.InputBg : Theme.Accent;
            _btnZoneAuto.ForeColor = manual ? Theme.Text : Color.White;
            _btnZoneManual.BackColor = manual ? Theme.Accent : Theme.InputBg;
            _btnZoneManual.ForeColor = manual ? Color.White : Theme.Text;
        }
        if (_autoZoneBlock != null)
            _autoZoneBlock.Visible = !manual;
        RebuildManualZonesPanel();
        _canvas.Invalidate();
        UpdateStatus(Loc.F("Профиль «{0}» возвращён к сохранённому.", name));
    }

    /// <summary>
    /// При закрытии с несохранёнными правками предлагаем сохранить, отменить закрытие
    /// или закрыть без сохранения.
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_dirty)
        {
            var r = MessageBox.Show(this,
                Loc.T("В профиле есть несохранённые изменения. Сохранить их перед закрытием?"),
                Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Yes)
                SaveAndClose();
            else if (r == DialogResult.No)
                CancelAndClose();
            else
                e.Cancel = true;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image?.Dispose();
            for (int i = 0; i < SlotCount; i++)
            {
                _slotImages[i]?.Dispose();
                _slotImages[i] = null;
            }
        }
        base.Dispose(disposing);
    }

    private static Label Section(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Theme.Section,
        ForeColor = Theme.Accent,
        Margin = new Padding(0, Theme.Sp4, 0, Theme.Sp2),
    };

    /// <summary>Подзаголовок внутри секции (например, «Появление» / «Исчезание»).</summary>
    private static Label GroupHeader(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI Semibold", 9f),
        ForeColor = Theme.Killer,
        Margin = new Padding(0, Theme.Sp3, 0, Theme.Sp1),
    };

    private static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(CardInner, 0),
        ForeColor = Theme.Dim,
        Font = Theme.Small,
        Margin = new Padding(0, Theme.Sp1, 0, 0),
    };

    private static TableLayoutPanel FieldRow(string label, Control input, int width = CardInner, int labelW = FieldLabelW)
    {
        if (input is NumericUpDown nud) FieldSkin.ApplyNumeric(nud);
        if (input is NeonCombo combo)
        {
            // NeonCombo рисует свою рамку — внешнюю рамку-панель не добавляем, иначе закругления двоятся.
            var quick = new TableLayoutPanel
            {
                AutoSize = false,
                Height = 34,
                Width = width,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, Theme.Sp2),
            };
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelW));
            quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            quick.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            quick.Controls.Add(new Label
            {
                Text = label,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Theme.Text,
                Margin = new Padding(0),
            }, 0, 0);
            // Поле списка занимает ровно ту же колонку, что и числовые поля:
            // отступ 12 (как у FieldSkin.Wrap) и растяжение на всю ширину ячейки.
            // Раньше combo стоял Dock=None со своей шириной (150/100) — левый край
            // был смещён на 12 px, а «Slide из:» был вдвое короче соседних полей.
            combo.Dock = DockStyle.Fill;
            combo.Margin = new Padding(12, 3, 0, 3);
            quick.Controls.Add(combo, 1, 0);
            return quick;
        }
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 34,
            Width = width,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, Theme.Sp2),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelW));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Text,
            Margin = new Padding(0),
        }, 0, 0);
        row.Controls.Add(FieldSkin.Wrap(input), 1, 0);
        return row;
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
    /// <summary>Скруглённая карточка-подложка для содержимого секции.</summary>
    private static Control NeonCard(Control c, int radius = 8)
    {
        c.BackColor = Theme.Card;
        c.Padding = new Padding(CardPad);
        c.Margin = new Padding(0, 0, 0, Theme.Sp3);
        c.Paint += (_, e) =>
        {
            if (c.Width <= 0 || c.Height <= 0) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Theme.FillRectExact(g, c.Parent?.BackColor ?? Theme.Bg, c.ClientRectangle);
            using var path = NeonButton.RoundPath(c.Width - 1, c.Height - 1, radius);
            using (var fill = new SolidBrush(Theme.Card))
                g.FillPath(fill, path);
            using var pen = new Pen(Theme.Line) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
            g.DrawPath(pen, path);
        };
        return c;
    }
    private static Button SmallButton(string text, bool primary = false)
    {
        var b = new NeonButton
        {
            Text = text,
            Height = 34,
            AutoSize = false,
            Width = primary ? 150 : 130,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Theme.Accent : Theme.InputBg,
            ForeColor = primary ? Color.White : Theme.Text,
            Margin = new Padding(0, 0, Theme.Sp2, Theme.Sp2),
            Cursor = Cursors.Hand,
        };
        return b;
    }

    /// <summary>Мини-диалог ввода имени профиля.</summary>
    private static class Prompt
    {
        public static string? Show(string caption, string title, string initial)
        {
            using var form = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(420, 130),
                BackColor = Theme.Bg,
                ForeColor = Theme.Text,
                Font = Theme.Font,
                MaximizeBox = false,
                MinimizeBox = false,
            };

            var label = new Label { Text = caption, AutoSize = true, Left = 16, Top = 14, ForeColor = Theme.Text };
            var box = new TextBox
            {
                Left = 16, Top = 42, Width = 388, Text = initial,
                BackColor = Theme.InputBg, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
            };
            var ok = new NeonButton
            {
                Text = Loc.T("Сохранить"), DialogResult = DialogResult.OK,
                Left = 200, Top = 84, Width = 120, Height = 32,
                FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White,
            };
            var cancel = new NeonButton
            {
                Text = Loc.T("Отмена"), DialogResult = DialogResult.Cancel,
                Left = 330, Top = 84, Width = 74, Height = 32,
                FlatStyle = FlatStyle.Flat, BackColor = Theme.InputBg, ForeColor = Theme.Text,
            };

            form.Controls.Add(label);
            form.Controls.Add(box);
            form.Controls.Add(ok);
            form.Controls.Add(cancel);
            form.AcceptButton = ok;
            form.CancelButton = cancel;

            return form.ShowDialog() == DialogResult.OK ? box.Text : null;
        }
    }
}

/// <summary>
/// NumericUpDown, который реагирует на колесо мыши только когда у него есть фокус.
/// Иначе прокрутка страницы колёсиком не меняет значение поля.
/// </summary>
public sealed class FocusWheel : NumericUpDown
{
    // Поле ведёт себя как в нормальном редакторе: текст сразу парсится в значение,
    // модель обновляется на каждый ввод, но сам текст при наборе НЕ переформатируется.
    // Нормализация (формат/округление) — только по Enter или уходу фокуса.
    private bool _fromText;
    private bool _typing;
    private decimal? _delta;

    /// <summary>Ввод со знаком (+500/-300) — дельта: применяется по Enter/уходу фокуса.</summary>
    public event Action<decimal>? DeltaCommit;

    /// <summary>Подтверждает незавершённый ввод и нормализует текст (Enter/уход фокуса).</summary>
    public void CommitEdit()
    {
        _typing = false;
        if (_delta is decimal d)
        {
            _delta = null;
            try
            {
                DeltaCommit?.Invoke(d);
            }
            finally
            {
                UserEdit = false;
                UpdateEditText();
            }
            return;
        }
        ValidateEditText();
        // NumericUpDown не переформатирует текст, пока взведён UserEdit
        // (а он взводится при любом изменении текста). Сбрасываем и нормализуем.
        UserEdit = false;
        UpdateEditText();
    }

    protected override void ValidateEditText()
    {
        // Пока идёт набор, ничего не валидируем и не клампим: иначе NumericUpDown
        // переписывает текст под рукой (например, «0» → «1» при минимуме 1).
        if (_typing)
            return;
        base.ValidateEditText();
    }

    protected override void OnLeave(EventArgs e)
    {
        CommitEdit();
        base.OnLeave(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter)
            CommitEdit();
    }

    protected override void UpdateEditText()
    {
        // Значение пришло из текста пользователя — не переписываем текст под рукой.
        if (_fromText)
            return;
        // Программное изменение (загрузка/масштаб) — обновляем текст, сбрасывая
        // режим набора и UserEdit: иначе текст остаётся старым, внутренняя
        // валидация возвращает значение назад (масштаб «прыгал» 200→100→200).
        _typing = false;
        UserEdit = false;
        base.UpdateEditText();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        // НЕ вызываем base: базовый NumericUpDown.OnTextChanged сам парсит текст
        // и клампит значение (переписывая его под рукой). Разбираем ввод сами.
        _typing = true;
        UserEdit = true;
        if (_fromText)
            return;

        // Явный знак (+500 / -300) — это дельта, а не абсолютное значение:
        // Value не трогаем (иначе сработал бы обычный ValueChanged с абсолютом).
        string signText = Text.TrimStart();
        if (signText.Length > 0 && (signText[0] == '+' || signText[0] == '-'))
        {
            if (decimal.TryParse(signText, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.CurrentCulture, out var dv))
                _delta = dv;
            return;
        }
        _delta = null;

        if (!decimal.TryParse(Text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var v))
            return;
        // Вне диапазона — не трогаем текст и не клампим на лету: значение применится
        // (и нормализуется) только по Enter/уходу фокуса, поэтому набор не ломается.
        if (v < Minimum || v > Maximum)
            return;
        if (v == Value)
            return;
        _fromText = true;
        try
        {
            Value = v; // ValueChanged → обработчик сразу пишет в модель
        }
        finally
        {
            _fromText = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A) // WM_MOUSEWHEEL
        {
            // Без фокуса числовое поле не меняет значение — прокручиваем панель.
            if (!Focused)
            {
                WheelForward.Forward(this, m);
                return;
            }
        }
        base.WndProc(ref m);
    }
}

/// <summary>
/// ComboBox, колесо мыши над которым НИКОГДА не меняет выбранное значение:
/// всегда прокручивается панель редактора (ползунки/списки не «задеваются» скроллом).
/// </summary>
public sealed class WheelBox : NeonCombo
{
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A)
        {
            WheelForward.Forward(this, m);
            return; // не трогаем значение
        }
        base.WndProc(ref m);
    }
}

/// <summary>Проброс WM_MOUSEWHEEL от дочернего контрола к контейнеру с автопрокруткой.</summary>
internal static class WheelForward
{
    private const int WM_MOUSEWHEEL = 0x020A;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Прокручивает ближайший контейнер с AutoScroll (если он есть).</summary>
    public static void Forward(Control c, Message m)
    {
        var parent = c.Parent;
        while (parent != null && !(parent is ScrollableControl { AutoScroll: true }))
            parent = parent.Parent;
        if (parent != null)
            SendMessage(parent.Handle, WM_MOUSEWHEEL, m.WParam, m.LParam);
    }
}
