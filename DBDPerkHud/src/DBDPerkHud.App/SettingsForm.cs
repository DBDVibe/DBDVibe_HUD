using System.Drawing;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Настройки: раздел «Захват» (хоткеи + вход в редактор захвата), язык интерфейса,
/// поведение приложения. Отображение (прозрачность, длительность, скорость анимации)
/// перенесено в редактор захвата.
/// </summary>
public sealed class SettingsForm : Form
{
    private static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(28, 28, 36);
        public static readonly Color Card = Color.FromArgb(38, 38, 50);
        public static readonly Color Text = Color.FromArgb(235, 235, 242);
        public static readonly Color Dim = Color.FromArgb(160, 160, 180);
        public static readonly Color Accent = Color.FromArgb(110, 145, 255);
        public static readonly Color InputBg = Color.FromArgb(46, 46, 60);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 9f);
    }

    private readonly AppSettings _settings;
    private readonly Action _apply;
    private readonly Action? _openLayoutEditor;

    private readonly HotkeyBox _hotkeyCapture = new();
    private readonly HotkeyBox _hotkeyShow = new();
    private readonly Button _btnRu = new();
    private readonly Button _btnEn = new();
    private readonly CheckBox _startMinimized = new();
    private readonly CheckBox _hideFromCapture = new();
    private readonly CheckBox _autoClearBuffer = new();

    /// <summary>Окно просит переоткрыть себя (после смены языка).</summary>
    public bool ReopenRequested { get; private set; }

    public SettingsForm(AppSettings settings, Action apply, Action? openLayoutEditor = null)
    {
        _settings = settings;
        _apply = apply;
        _openLayoutEditor = openLayoutEditor;

        Text = Loc.T("Настройки DBD Perk HUD");
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        ClientSize = new Size(640, 760);
        AutoScroll = true;
        AutoScrollMargin = new Size(0, 24);

        Build();
    }

    private void Build()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            BackColor = Theme.Bg,
            Padding = new Padding(18, 14, 18, 14),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));

        root.Controls.Add(LogoAndIntro(), 0, 0);
        root.Controls.Add(Header(Loc.T("Захват")), 0, 1);
        root.Controls.Add(CaptureCard(), 0, 2);
        root.Controls.Add(Header(Loc.T("Язык / Language")), 0, 3);
        root.Controls.Add(LanguageCard(), 0, 4);
        root.Controls.Add(Header(Loc.T("Поведение")), 0, 5);
        root.Controls.Add(BehaviorCard(), 0, 6);
        root.Controls.Add(Footer(), 0, 7);

        // Прокручиваемый контейнер: если содержимое выше окна — появляется полоса прокрутки,
        // низ (кнопки «Сохранить»/«Отмена») не обрезается и не «пляшет».
        var scroller = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Bg,
        };
        var boxHost = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
        };
        boxHost.Controls.Add(root);
        scroller.Controls.Add(boxHost);

        Controls.Add(scroller);
    }

    /// <summary>
    /// Логотип по центру сверху окна и краткий текст о работе программы (инжект не используется —
    /// только захват экрана и вырезка по шаблону).
    /// </summary>
    private Control LogoAndIntro()
    {
        var box = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Width = 584,
            Height = 272,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Bg,
            Margin = new Padding(0, 0, 0, 6),
        };
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        box.RowStyles.Add(new RowStyle(SizeType.Absolute, 180));
        box.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));

        Bitmap logo;
        try
        {
            using var s = typeof(SettingsForm).Assembly
                .GetManifestResourceStream("DBDPerkHud.App.Resources.logo.png");
            logo = s == null ? new Bitmap(1, 1) : new Bitmap(s);
        }
        catch (Exception)
        {
            logo = new Bitmap(1, 1);
        }

        var pic = new PictureBox
        {
            Image = logo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Dock = DockStyle.Fill,
            Anchor = AnchorStyles.None,
            BackColor = Theme.Bg,
            Margin = new Padding(0),
        };
        box.Controls.Add(pic, 0, 0);

        var text = new Label
        {
            Text = Loc.T(
                "DBD Perk HUD — программа для показа перков и предметов с таблицы счёта (Tab).\n" +
                "Инжекты в игру не используются. Принцип работы: вы открываете таблицу счёта,\n" +
                "программа захватывает экран, вырезает по шаблону перки, предметы, подношения,\n" +
                "ники и имена, и показывает их сверху экрана по хоткею."),
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 8, 0),
        };
        box.Controls.Add(text, 0, 1);

        return box;
    }

    /// <summary>Хоткеи, текущий профиль и кнопка «Открыть редактор захвата…».</summary>
    private Control CaptureCard()
    {
        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);

        var card = Card(4, 44, 44, 30, 46);

        card.Controls.Add(LabelCell(Loc.T("Захват:")), 0, 0);
        card.Controls.Add(HotkeyCell(HotkeyRow(_hotkeyCapture)), 1, 0);
        card.Controls.Add(LabelCell(Loc.T("Показ:")), 0, 1);
        card.Controls.Add(HotkeyCell(HotkeyRow(_hotkeyShow)), 1, 1);

        var profile = new Label
        {
            Text = Loc.F("Текущий профиль: {0}", _settings.ActiveLayout),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            AutoSize = false,
            Margin = new Padding(0, 0, 8, 0),
        };
        card.Controls.Add(profile, 0, 2);
        card.SetColumnSpan(profile, 2);

        var btn = new Button
        {
            Text = Loc.T("Открыть Координатор…"),
            Width = 320,
            Height = 38,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.InputBg,
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 0, 0),
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 90);
        btn.Click += (_, _) => _openLayoutEditor?.Invoke();
        card.Controls.Add(btn, 0, 3);
        card.SetColumnSpan(btn, 2);

        return card;
    }

    /// <summary>
    /// Поле хоткея с кнопкой-крестиком сбоку: клик по кнопке очищает комбинацию.
    /// Поле и кнопка фиксированной высоты, ничего не растягивается и не «пляшет».
    /// </summary>
    private static TableLayoutPanel HotkeyRow(HotkeyBox box)
    {
        box.Dock = DockStyle.Fill;
        var clear = new Button
        {
            Text = "✕",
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
        var tooltip = new ToolTip { ShowAlways = true };
        tooltip.SetToolTip(clear, Loc.T("Очистить хоткей (Delete)"));
        clear.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 90);
        clear.Click += (_, _) => box.Clear();

        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Width = 190,
            Height = 32,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(box, 0, 0);
        row.Controls.Add(clear, 1, 0);
        return row;
    }

    /// <summary>
    /// Ячейка хоткея: поле фиксированной компактной ширины с крестиком рядом.
    /// </summary>
    private static Control HotkeyCell(TableLayoutPanel row)
    {
        row.Anchor = AnchorStyles.Left;
        return row;
    }

    private Control LanguageCard()
    {
        StyleLangButton(_btnRu, "Ru", active: !Loc.IsEn);
        _btnRu.Click += (_, _) => OnLanguageSelected("ru");
        StyleLangButton(_btnEn, "Eng", active: Loc.IsEn);
        _btnEn.Click += (_, _) => OnLanguageSelected("en");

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
            b.FlatAppearance.BorderColor = Theme.Accent;
            b.FlatAppearance.BorderSize = 2;
        }
        else
        {
            b.BackColor = Theme.InputBg;
            b.ForeColor = Theme.Text;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 90);
            b.FlatAppearance.BorderSize = 1;
        }
    }

    private void OnLanguageSelected(string lang)
    {
        if (string.Equals(lang, _settings.Language, StringComparison.OrdinalIgnoreCase))
            return;

        // Применяем введённое, переключаем язык и просим MainForm открыть окно заново.
        SaveValues();
        _settings.Language = lang;
        Loc.Lang = lang;
        _settings.Save();
        _apply();
        ReopenRequested = true;
        Close();
    }

    private void SaveValues()
    {
        _settings.HotkeyCapture = _hotkeyCapture.Combo;
        _settings.HotkeyShow = _hotkeyShow.Combo;
        _settings.StartMinimized = _startMinimized.Checked;
        _settings.HideFromCapture = _hideFromCapture.Checked;
        _settings.AutoClearBuffer = _autoClearBuffer.Checked;
        _settings.Save();
    }

    private void SaveAndClose()
    {
        SaveValues();
        _apply();
        Close();
    }

    private Control BehaviorCard()
    {
        StyleCheck(_startMinimized, Loc.T("Запускать свёрнутым в трей"), _settings.StartMinimized);
        StyleCheck(_hideFromCapture, Loc.T("Скрывать панель от записи (OBS, стрим)"), _settings.HideFromCapture);
        StyleCheck(_autoClearBuffer,
            Loc.T("Очищать снимок после показа (для повторного показа — снова F4)"), _settings.AutoClearBuffer);

        var card = Card(3, 34, 34, 34);
        card.Controls.Add(_startMinimized, 0, 0);
        card.SetColumnSpan(_startMinimized, 2);
        card.Controls.Add(_hideFromCapture, 0, 1);
        card.SetColumnSpan(_hideFromCapture, 2);
        card.Controls.Add(_autoClearBuffer, 0, 2);
        card.SetColumnSpan(_autoClearBuffer, 2);
        return card;
    }

    private static void StyleCheck(CheckBox check, string text, bool checkedValue)
    {
        check.Text = text;
        check.Checked = checkedValue;
        check.ForeColor = Theme.Text;
        check.BackColor = Theme.Card;
        check.AutoSize = true;
        check.FlatStyle = FlatStyle.Flat;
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
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows; i++)
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, i < heights.Length ? heights[i] : 44));
        return t;
    }

    private Control Footer()
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0, 14, 0, 0),
            BackColor = Theme.Bg,
        };

        var save = new Button
        {
            Text = Loc.T("Сохранить"),
            Width = 150,
            Height = 42,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 10, 0),
            Font = new Font("Segoe UI Semibold", 10f),
        };
        save.FlatAppearance.BorderColor = Theme.Accent;
        save.Click += (_, _) => SaveAndClose();

        var cancel = new Button
        {
            Text = Loc.T("Отмена"),
            Width = 120,
            Height = 42,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.InputBg,
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
        };
        cancel.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 90);
        cancel.Click += (_, _) => Close();

        row.Controls.Add(save);
        row.Controls.Add(cancel);
        return row;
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
}
