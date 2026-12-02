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
    private readonly ComboBox _language = new();
    private readonly CheckBox _startMinimized = new();
    private readonly CheckBox _hideFromCapture = new();
    private readonly CheckBox _autoClearBuffer = new();
    private bool _sync;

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
        ClientSize = new Size(620, 660);
        AutoScroll = true;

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

        root.Controls.Add(Header(Loc.T("Захват")), 0, 0);
        root.Controls.Add(CaptureCard(), 0, 1);
        root.Controls.Add(Header(Loc.T("Язык / Language")), 0, 2);
        root.Controls.Add(LanguageCard(), 0, 3);
        root.Controls.Add(Header(Loc.T("Поведение")), 0, 4);
        root.Controls.Add(BehaviorCard(), 0, 5);
        root.Controls.Add(Footer(), 0, 6);

        Controls.Add(root);
    }

    /// <summary>Хоткеи, текущий профиль и кнопка «Открыть редактор захвата…».</summary>
    private Control CaptureCard()
    {
        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);

        var card = Card(4, 44, 44, 30, 46);

        card.Controls.Add(LabelCell(Loc.T("Захват:")), 0, 0);
        card.Controls.Add(InputCell(_hotkeyCapture), 1, 0);
        card.Controls.Add(LabelCell(Loc.T("Показ:")), 0, 1);
        card.Controls.Add(InputCell(_hotkeyShow), 1, 1);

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
            Text = Loc.T("Открыть редактор захвата…"),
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

    private Control LanguageCard()
    {
        _sync = true;
        _language.Items.Clear();
        _language.Items.Add("Русский");
        _language.Items.Add("English");
        _language.DropDownStyle = ComboBoxStyle.DropDownList;
        _language.Width = 200;
        _language.BackColor = Theme.InputBg;
        _language.ForeColor = Theme.Text;
        _language.FlatStyle = FlatStyle.Flat;
        _language.SelectedIndex = Loc.IsEn ? 1 : 0;
        _sync = false;
        _language.SelectedIndexChanged += (_, _) => OnLanguageChanged();

        var card = Card(1, 44);
        card.Controls.Add(LabelCell(Loc.T("Интерфейс:")), 0, 0);
        card.Controls.Add(InputCell(_language), 1, 0);
        return card;
    }

    private Control BehaviorCard()
    {
        _startMinimized.Checked = _settings.StartMinimized;
        _startMinimized.Text = Loc.T("Запускать свёрнутым в трей");
        StyleCheck(_startMinimized);

        _hideFromCapture.Checked = _settings.HideFromCapture;
        _hideFromCapture.Text = Loc.T("Скрывать панель от записи (OBS, стрим)");
        StyleCheck(_hideFromCapture);

        _autoClearBuffer.Checked = _settings.AutoClearBuffer;
        _autoClearBuffer.Text = Loc.T("Очищать снимок после показа (для повторного показа — снова F4)");
        StyleCheck(_autoClearBuffer);

        var card = Card(3, 34, 34, 34);
        card.Controls.Add(_startMinimized, 0, 0);
        card.SetColumnSpan(_startMinimized, 2);
        card.Controls.Add(_hideFromCapture, 0, 1);
        card.SetColumnSpan(_hideFromCapture, 2);
        card.Controls.Add(_autoClearBuffer, 0, 2);
        card.SetColumnSpan(_autoClearBuffer, 2);
        return card;
    }

    private static void StyleCheck(CheckBox check)
    {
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

    private void OnLanguageChanged()
    {
        if (_sync)
            return;

        string lang = _language.SelectedIndex == 1 ? "en" : "ru";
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
}
