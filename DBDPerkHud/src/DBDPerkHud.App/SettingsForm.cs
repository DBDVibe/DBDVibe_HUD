using System.Drawing;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Настройки: хоткеи, отображение, запись и память.
/// Вёрстка — жёсткий TableLayoutPanel с фиксированными высотами строк,
/// чтобы все поля гарантированно были видны (без схлопывания AutoSize-панелей).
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
    private readonly TrackBar _opacity = new();
    private readonly Label _opacityValue = new();
    private readonly NumericUpDown _scale = new();
    private readonly NumericUpDown _showDuration = new();
    private readonly TrackBar _animateSpeed = new();
    private readonly Label _animateSpeedValue = new();
    private readonly CheckBox _hideFromCapture = new();
    private readonly CheckBox _autoClearBuffer = new();

    public SettingsForm(AppSettings settings, Action apply, Action? openLayoutEditor = null)
    {
        _settings = settings;
        _apply = apply;
        _openLayoutEditor = openLayoutEditor;

        Text = "Настройки DBD Perk HUD";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        ClientSize = new Size(620, 870);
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

        root.Controls.Add(Header("Горячие клавиши"), 0, 0);
        root.Controls.Add(HotkeysCard(), 0, 1);
        root.Controls.Add(Header("Раскладка панелей"), 0, 2);
        root.Controls.Add(LayoutCard(), 0, 3);
        root.Controls.Add(Header("Отображение"), 0, 4);
        root.Controls.Add(DisplayCard(), 0, 5);
        root.Controls.Add(Header("Запись и память"), 0, 6);
        root.Controls.Add(BehaviorCard(), 0, 7);
        root.Controls.Add(Footer(), 0, 8);

        Controls.Add(root);
    }

    /// <summary>Кнопка перехода в редактор раскладки + текущий профиль.</summary>
    private Control LayoutCard()
    {
        var card = Card(2, 34, 46);

        var profile = new Label
        {
            Text = $"Текущий профиль: {_settings.ActiveLayout}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
            AutoSize = false,
            Margin = new Padding(0, 0, 8, 0),
        };
        card.Controls.Add(profile, 0, 0);
        card.SetColumnSpan(profile, 2);

        var btn = new Button
        {
            Text = "Открыть редактор раскладки…",
            Width = 300,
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
        card.Controls.Add(btn, 0, 1);
        card.SetColumnSpan(btn, 2);

        return card;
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

    private Control HotkeysCard()
    {
        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);

        var card = Card(2, 48, 48);
        card.Controls.Add(LabelCell("Захват:"), 0, 0);
        card.Controls.Add(InputCell(_hotkeyCapture), 1, 0);
        card.Controls.Add(LabelCell("Показ:"), 0, 1);
        card.Controls.Add(InputCell(_hotkeyShow), 1, 1);
        return card;
    }

    private Control DisplayCard()
    {
        _opacity.Minimum = 0;
        _opacity.Maximum = 100;
        _opacity.TickStyle = TickStyle.None;
        _opacity.AutoSize = false;
        _opacity.Height = 28;
        _opacity.Width = 220;
        _opacity.Value = (int)Math.Clamp(_settings.Opacity * 100f, 0, 100);
        _opacity.BackColor = Theme.Card;
        _opacity.ValueChanged += (_, _) => _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.AutoSize = false;
        _opacityValue.Width = 56;
        _opacityValue.Height = 28;
        _opacityValue.ForeColor = Theme.Text;
        _opacityValue.TextAlign = ContentAlignment.MiddleLeft;

        _scale.Minimum = 50;
        _scale.Maximum = 200;
        _scale.Increment = 5;
        _scale.AutoSize = false;
        _scale.Width = 90;
        _scale.Height = 30;
        _scale.Value = Math.Clamp((int)(_settings.Scale * 100), 50, 200);
        _scale.BackColor = Theme.InputBg;
        _scale.ForeColor = Theme.Text;

        _showDuration.Minimum = 0;
        _showDuration.Maximum = 600;
        _showDuration.AutoSize = false;
        _showDuration.Width = 90;
        _showDuration.Height = 30;
        _showDuration.Value = Math.Clamp((_settings.ShowDurationMs + 999) / 1000, 0, 600);
        _showDuration.BackColor = Theme.InputBg;
        _showDuration.ForeColor = Theme.Text;

        _animateSpeed.Minimum = 0;
        _animateSpeed.Maximum = 100;
        _animateSpeed.TickStyle = TickStyle.None;
        _animateSpeed.AutoSize = false;
        _animateSpeed.Height = 28;
        _animateSpeed.Width = 220;
        _animateSpeed.Value = Math.Clamp(_settings.AnimateSpeed, 0, 100);
        _animateSpeed.BackColor = Theme.Card;
        _animateSpeed.ValueChanged += (_, _) => _animateSpeedValue.Text = SpeedText();
        _animateSpeedValue.Text = SpeedText();
        _animateSpeedValue.AutoSize = false;
        _animateSpeedValue.Width = 180;
        _animateSpeedValue.Height = 28;
        _animateSpeedValue.ForeColor = Theme.Dim;
        _animateSpeedValue.Font = Theme.Small;
        _animateSpeedValue.TextAlign = ContentAlignment.MiddleLeft;

        var card = Card(4, 46, 46, 46, 46);
        card.Controls.Add(LabelCell("Непрозрачность (0 = прозрачно):"), 0, 0);
        card.Controls.Add(SliderCell(_opacity, _opacityValue), 1, 0);

        card.Controls.Add(LabelCell("Масштаб панелей, %:"), 0, 1);
        card.Controls.Add(NumCell(_scale, " %"), 1, 1);

        card.Controls.Add(LabelCell("Показ на экране, сек (0 = всегда):"), 0, 2);
        card.Controls.Add(NumCell(_showDuration, " с"), 1, 2);

        card.Controls.Add(LabelCell("Скорость анимации:"), 0, 3);
        card.Controls.Add(SliderCell(_animateSpeed, _animateSpeedValue), 1, 3);
        return card;
    }

    private string SpeedText()
    {
        int v = _animateSpeed.Value;
        if (v >= 100) return "100% — без анимации";
        if (v >= 60) return $"{v}% — быстрая";
        if (v >= 30) return $"{v}% — средняя";
        return $"{v}% — медленная";
    }

    private Control BehaviorCard()
    {
        _hideFromCapture.Checked = _settings.HideFromCapture;
        _hideFromCapture.Text = "Скрывать панель от записи (OBS, стрим)";
        _hideFromCapture.ForeColor = Theme.Text;
        _hideFromCapture.BackColor = Theme.Card;
        _hideFromCapture.AutoSize = true;
        _hideFromCapture.FlatStyle = FlatStyle.Flat;

        _autoClearBuffer.Checked = _settings.AutoClearBuffer;
        _autoClearBuffer.Text = "Очищать снимок после показа (для повторного показа — снова F4)";
        _autoClearBuffer.ForeColor = Theme.Text;
        _autoClearBuffer.BackColor = Theme.Card;
        _autoClearBuffer.AutoSize = true;
        _autoClearBuffer.FlatStyle = FlatStyle.Flat;

        var card = Card(2, 34, 34);
        card.Controls.Add(_hideFromCapture, 0, 0);
        card.SetColumnSpan(_hideFromCapture, 2);
        card.Controls.Add(_autoClearBuffer, 0, 1);
        card.SetColumnSpan(_autoClearBuffer, 2);
        return card;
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
            Text = "Сохранить",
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
            Text = "Отмена",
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

    private static Control SliderCell(TrackBar bar, Label value)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Margin = new Padding(0) };
        bar.Left = 0;
        bar.Top = 8;
        value.Left = bar.Width + 8;
        value.Top = 8;
        host.Controls.Add(bar);
        host.Controls.Add(value);
        return host;
    }

    private static Control NumCell(NumericUpDown num, string suffix)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Margin = new Padding(0) };
        num.Left = 0;
        num.Top = 7;
        var lbl = new Label
        {
            Text = suffix.Trim(),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Left = num.Width + 8,
            Top = 12,
        };
        host.Controls.Add(num);
        host.Controls.Add(lbl);
        return host;
    }

    private void SaveAndClose()
    {
        _settings.HotkeyCapture = _hotkeyCapture.Combo;
        _settings.HotkeyShow = _hotkeyShow.Combo;
        _settings.Opacity = (float)_opacity.Value / 100f;
        _settings.Scale = (float)_scale.Value / 100f;
        _settings.ShowDurationMs = (int)_showDuration.Value * 1000;
        _settings.AnimateSpeed = _animateSpeed.Value;
        _settings.HideFromCapture = _hideFromCapture.Checked;
        _settings.AutoClearBuffer = _autoClearBuffer.Checked;
        _settings.Save();
        _apply();
        Close();
    }
}