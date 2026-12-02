using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Окно настроек в тёмном современном стиле: хоткеи, непрозрачность, масштаб,
/// длительность показа, скорость анимации, скрытие от записи, автоочистка буфера.
/// По «Сохранить» пишет настройки в AppSettings и применяет их.
/// </summary>
public sealed class SettingsForm : Form
{
    private sealed class Theme
    {
        public static readonly Color Bg = Color.FromArgb(23, 23, 31);
        public static readonly Color Card = Color.FromArgb(31, 31, 43);
        public static readonly Color CardBorder = Color.FromArgb(48, 48, 66);
        public static readonly Color Text = Color.FromArgb(236, 236, 244);
        public static readonly Color TextDim = Color.FromArgb(148, 148, 168);
        public static readonly Color Accent = Color.FromArgb(108, 140, 255);
        public static readonly Color InputBg = Color.FromArgb(38, 38, 52);
        public static readonly Color InputBorder = Color.FromArgb(58, 58, 80);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font FontDim = new("Segoe UI", 9f);
        public static readonly Font SectionFont = new("Segoe UI Semibold", 10f);
    }

    private readonly AppSettings _settings;
    private readonly Action _apply;

    private readonly TextBox _hotkeyShow = new();
    private readonly TextBox _hotkeyCapture = new();
    private readonly TrackBar _opacity = new();
    private readonly Label _opacityValue = new();
    private readonly NumericUpDown _scale = new();
    private readonly NumericUpDown _showDuration = new();
    private readonly TrackBar _animateSpeed = new();
    private readonly Label _animateSpeedValue = new();
    private readonly CheckBox _hideFromCapture = new();
    private readonly CheckBox _autoClearBuffer = new();

    public SettingsForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;

        Text = "Настройки DBD Perk HUD";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        ClientSize = new Size(480, 620);

        Build();
    }

    private void Build()
    {
        var controls = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(16, 14, 16, 14),
            BackColor = Theme.Bg,
        };

        controls.Controls.Add(MakeSectionLabel("Горячие клавиши"));
        controls.Controls.Add(MakeHotkeysCard());

        controls.Controls.Add(MakeSectionLabel("Отображение"));
        controls.Controls.Add(MakeDisplayCard());

        controls.Controls.Add(MakeSectionLabel("Съёмка / буфер"));
        controls.Controls.Add(MakeCaptureCard());

        var footer = MakeFooter();
        controls.Controls.Add(footer);

        // Кнопки поверх скролла — фиксируем внизу.
        Controls.Add(controls);
        Controls.Add(footer);
        footer.BringToFront();
        footer.Dock = DockStyle.Bottom;
        controls.Padding = new Padding(16, 14, 16, 74);
    }

    private static Label MakeSectionLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Theme.SectionFont,
        ForeColor = Theme.Accent,
        Margin = new Padding(0, 10, 0, 4),
        Padding = new Padding(0),
    };

    private Panel MakeCard()
    {
        return new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 6),
            Padding = new Padding(14, 12, 14, 12),
            BackColor = Theme.Card,
        };
    }

    private Panel MakeHotkeysCard()
    {
        var card = MakeCard();
        card.BorderStyle = BorderStyle.FixedSingle;

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            BackColor = Theme.Card,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));

        _hotkeyCapture.Text = _settings.HotkeyCapture;
        _hotkeyShow.Text = _settings.HotkeyShow;

        layout.Controls.Add(MakeFieldLabel("Захват (F4):"), 0, 0);
        layout.Controls.Add(MakeTextBox(_hotkeyCapture), 1, 0);
        layout.Controls.Add(MakeFieldLabel("Показ (F2):"), 0, 1);
        layout.Controls.Add(MakeTextBox(_hotkeyShow), 1, 1);

        card.Controls.Add(layout);
        return card;
    }

    private Panel MakeDisplayCard()
    {
        var card = MakeCard();
        card.BorderStyle = BorderStyle.FixedSingle;

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            BackColor = Theme.Card,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        // Непрозрачность: 0 = прозрачно, 100 = полностью видно.
        _opacity.Minimum = 0;
        _opacity.Maximum = 100;
        _opacity.TickStyle = TickStyle.None;
        _opacity.Value = (int)Math.Clamp(_settings.Opacity * 100f, 0, 100);
        _opacity.BackColor = Theme.Card;
        _opacity.Height = 28;
        _opacity.ValueChanged += (_, _) => _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.AutoSize = true;
        _opacityValue.ForeColor = Theme.Text;
        _opacityValue.TextAlign = ContentAlignment.MiddleLeft;

        _scale.Minimum = 50;
        _scale.Maximum = 200;
        _scale.Increment = 5;
        _scale.DecimalPlaces = 0;
        _scale.Value = Math.Clamp((int)(_settings.Scale * 100), 50, 200);
        _scale.BackColor = Theme.InputBg;
        _scale.ForeColor = Theme.Text;

        _showDuration.Minimum = 0;
        _showDuration.Maximum = 600;
        _showDuration.Increment = 1;
        _showDuration.Value = Math.Clamp((_settings.ShowDurationMs + 999) / 1000, 0, 600);
        _showDuration.BackColor = Theme.InputBg;
        _showDuration.ForeColor = Theme.Text;

        _animateSpeed.Minimum = 0;
        _animateSpeed.Maximum = 100;
        _animateSpeed.TickStyle = TickStyle.None;
        _animateSpeed.Value = Math.Clamp(_settings.AnimateSpeed, 0, 100);
        _animateSpeed.BackColor = Theme.Card;
        _animateSpeed.Height = 28;
        _animateSpeed.ValueChanged += (_, _) => _animateSpeedValue.Text = $"{_animateSpeed.Value}% (100% — без анимации)";
        _animateSpeedValue.Text = $"{_animateSpeed.Value}% (100% — без анимации)";
        _animateSpeedValue.AutoSize = true;
        _animateSpeedValue.ForeColor = Theme.TextDim;
        _animateSpeedValue.Font = Theme.FontDim;
        _animateSpeedValue.TextAlign = ContentAlignment.MiddleLeft;

        int r = 0;
        layout.Controls.Add(MakeFieldLabel("Непрозрачность:"), 0, r);
        layout.Controls.Add(MakeSliderRow(_opacity, _opacityValue), 1, r); r++;
        layout.Controls.Add(MakeFieldLabel("Масштаб, %:"), 0, r);
        layout.Controls.Add(MakeInput(_scale), 1, r); r++;
        layout.Controls.Add(MakeFieldLabel("Длит. показа, сек (0=всё время):"), 0, r);
        layout.Controls.Add(MakeInput(_showDuration), 1, r); r++;
        layout.Controls.Add(MakeFieldLabel("Скорость анимации:"), 0, r);
        layout.Controls.Add(MakeSliderRow(_animateSpeed, _animateSpeedValue), 1, r); r++;

        card.Controls.Add(layout);
        return card;
    }

    private Panel MakeCaptureCard()
    {
        var card = MakeCard();
        card.BorderStyle = BorderStyle.FixedSingle;

        _hideFromCapture.Checked = _settings.HideFromCapture;
        _hideFromCapture.Text = "Скрывать панель от записи/стрима";
        _hideFromCapture.ForeColor = Theme.Text;
        _hideFromCapture.BackColor = Theme.Card;
        _hideFromCapture.FlatStyle = FlatStyle.Flat;
        _hideFromCapture.UseVisualStyleBackColor = false;

        _autoClearBuffer.Checked = _settings.AutoClearBuffer;
        _autoClearBuffer.Text = "Очищать буфер после автоскрытия (F2 повторит только новый F4)";
        _autoClearBuffer.ForeColor = Theme.Text;
        _autoClearBuffer.BackColor = Theme.Card;
        _autoClearBuffer.FlatStyle = FlatStyle.Flat;
        _autoClearBuffer.UseVisualStyleBackColor = false;

        var layout = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            BackColor = Theme.Card,
        };
        layout.Controls.Add(_hideFromCapture);
        layout.Controls.Add(_autoClearBuffer);
        card.Controls.Add(layout);
        return card;
    }

    private Panel MakeFooter()
    {
        var footer = new Panel
        {
            Height = 64,
            Padding = new Padding(16, 12, 16, 12),
            BackColor = Theme.Bg,
        };

        var btnSave = MakeButton("Сохранить", isPrimary: true);
        btnSave.TextAlign = ContentAlignment.MiddleCenter;
        btnSave.Height = 40;
        btnSave.Width = 140;
        btnSave.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btnSave.Left = ClientSize.Width - btnSave.Width - 16;
        btnSave.Top = 12;
        btnSave.Click += (_, _) =>
        {
            _settings.HotkeyCapture = _hotkeyCapture.Text.Trim();
            _settings.HotkeyShow = _hotkeyShow.Text.Trim();
            _settings.Opacity = (float)_opacity.Value / 100f;
            _settings.Scale = (float)_scale.Value / 100f;
            _settings.ShowDurationMs = (int)_showDuration.Value * 1000;
            _settings.AnimateSpeed = _animateSpeed.Value;
            _settings.HideFromCapture = _hideFromCapture.Checked;
            _settings.AutoClearBuffer = _autoClearBuffer.Checked;
            _settings.Save();
            _apply();
            Close();
        };

        var btnCancel = MakeButton("Отмена", isPrimary: false);
        btnCancel.Height = 40;
        btnCancel.Width = 110;
        btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btnCancel.Left = btnSave.Left - btnCancel.Width - 10;
        btnCancel.Top = 12;
        btnCancel.Click += (_, _) => Close();

        footer.Controls.Add(btnSave);
        footer.Controls.Add(btnCancel);
        return footer;
    }

    private static Button MakeButton(string text, bool isPrimary)
    {
        var btn = new Button
        {
            Text = text,
            Font = Theme.Font,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
        };
        if (isPrimary)
        {
            btn.BackColor = Theme.Accent;
            btn.ForeColor = Color.White;
            btn.FlatAppearance.BorderColor = Theme.Accent;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(130, 158, 255);
        }
        else
        {
            btn.BackColor = Theme.InputBg;
            btn.ForeColor = Theme.Text;
            btn.FlatAppearance.BorderColor = Theme.InputBorder;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 48, 66);
        }
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }

    private static Label MakeFieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Text,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(0, 6, 0, 0),
        Margin = new Padding(0, 0, 8, 6),
    };

    private static TextBox MakeTextBox(TextBox box)
    {
        box.BackColor = Theme.InputBg;
        box.ForeColor = Theme.Text;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.Font = Theme.Font;
        box.Height = 30;
        box.Margin = new Padding(0, 2, 0, 8);
        return box;
    }

    private static NumericUpDown MakeInput(NumericUpDown box)
    {
        box.BackColor = Theme.InputBg;
        box.ForeColor = Theme.Text;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.Font = Theme.Font;
        box.Width = 130;
        box.Height = 30;
        box.Margin = new Padding(0, 2, 0, 8);
        box.TextAlign = HorizontalAlignment.Left;
        return box;
    }

    private static Panel MakeSliderRow(TrackBar bar, Label value)
    {
        var row = new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Card,
        };
        bar.Dock = DockStyle.Right;
        bar.Width = 150;
        bar.Margin = new Padding(0, 4, 0, 0);
        value.Dock = DockStyle.Left;
        value.Margin = new Padding(6, 6, 6, 0);
        row.Controls.Add(bar);
        row.Controls.Add(value);
        return row;
    }
}