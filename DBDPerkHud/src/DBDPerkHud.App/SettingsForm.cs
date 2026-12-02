using System.Drawing;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Окно настроек: хоткеи, непрозрачность, масштаб, длительность показа, скорость анимации,
/// скрытие от записи, автоочистка буфера. Сохранение — кнопкой «Сохранить».
/// </summary>
public sealed class SettingsForm : Form
{
    private static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(23, 23, 31);
        public static readonly Color Card = Color.FromArgb(31, 31, 43);
        public static readonly Color Text = Color.FromArgb(236, 236, 244);
        public static readonly Color Dim = Color.FromArgb(150, 150, 170);
        public static readonly Color Accent = Color.FromArgb(108, 140, 255);
        public static readonly Color InputBg = Color.FromArgb(38, 38, 52);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 9f);
    }

    private readonly AppSettings _settings;
    private readonly Action _apply;

    private readonly HotkeyBox _hotkeyShow = new();
    private readonly HotkeyBox _hotkeyCapture = new();
    private readonly TrackBar _opacity = new();
    private readonly TrackBar _animateSpeed = new();
    private readonly NumericUpDown _scale = new();
    private readonly NumericUpDown _showDuration = new();
    private readonly CheckBox _hideFromCapture = new();
    private readonly CheckBox _autoClearBuffer = new();
    private readonly Label _opacityValue = new();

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
        ClientSize = new Size(500, 640);
        AutoScroll = true;

        Build();
    }

    private void Build()
    {
        var root = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(18, 14, 18, 14),
            BackColor = Theme.Bg,
        };

        root.Controls.Add(SectionLabel("Горячие клавиши"));
        root.Controls.Add(HotkeysCard());

        root.Controls.Add(SectionLabel("Отображение"));
        root.Controls.Add(DisplayCard());

        root.Controls.Add(SectionLabel("Запись и память"));
        root.Controls.Add(BehaviorCard());

        root.Controls.Add(Footer());

        Controls.Add(root);
    }

    private static Control SectionLabel(string text) => new Label
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI Semibold", 10.5f),
        ForeColor = Theme.Accent,
        Margin = new Padding(0, 12, 0, 6),
    };

    private Control HotkeysCard()
    {
        _hotkeyCapture.SetCombo(_settings.HotkeyCapture);
        _hotkeyShow.SetCombo(_settings.HotkeyShow);

        var p = Card();
        p.Controls.Add(Field("Захват (сейчас F4):", _hotkeyCapture, "Нажмите для записи новой комбинации (можно Ctrl/Alt/Shift + клавиша)"));
        p.Controls.Add(Field("Показ (сейчас F2):", _hotkeyShow, "Нажмите для записи новой комбинации (можно Ctrl/Alt/Shift + клавиша)"));
        return p;
    }

    private Control DisplayCard()
    {
        // Непрозрачность: 0 = прозрачно, 100 = полностью видно.
        _opacity.Minimum = 0;
        _opacity.Maximum = 100;
        _opacity.TickStyle = TickStyle.None;
        _opacity.Value = (int)Math.Clamp(_settings.Opacity * 100f, 0, 100);
        _opacity.ValueChanged += (_, _) => _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.Text = $"{_opacity.Value}%";
        _opacityValue.AutoSize = true;
        _opacityValue.ForeColor = Theme.Text;

        _scale.Minimum = 50;
        _scale.Maximum = 200;
        _scale.Increment = 5;
        _scale.Value = Math.Clamp((int)(_settings.Scale * 100), 50, 200);
        _scale.BackColor = Theme.InputBg;
        _scale.ForeColor = Theme.Text;

        _showDuration.Minimum = 0;
        _showDuration.Maximum = 600;
        _showDuration.Increment = 1;
        _showDuration.Value = Math.Clamp((_settings.ShowDurationMs + 999) / 1000, 0, 600);
        _showDuration.BackColor = Theme.InputBg;
        _showDuration.ForeColor = Theme.Text;

        // Скорость анимации: ползунок + подпись (100 = без анимации).
        _animateSpeed.Minimum = 0;
        _animateSpeed.Maximum = 100;
        _animateSpeed.TickStyle = TickStyle.None;
        _animateSpeed.Value = Math.Clamp(_settings.AnimateSpeed, 0, 100);
        _animateSpeed.BackColor = Theme.Card;
        _animateSpeed.ValueChanged += (_, _) => _animateSpeedHint.Text = SpeedText();
        _animateSpeedHint.Text = SpeedText();

        var p = Card();
        p.Controls.Add(SliderField("Непрозрачность (0 = прозрачно, 100 = видно):", _opacity, _opacityValue));
        p.Controls.Add(SliderField("Масштаб, %:", _scale, null));
        p.Controls.Add(new FlowLayoutPanel
        {
            AutoSize = true,
            Margin = new Padding(0, 6, 0, 4),
            Controls = { new Label { Text = "Длительность показа, сек (0 = всё время):", AutoSize = true, ForeColor = Theme.Text }, _showDuration },
        });
        p.Controls.Add(SliderField("Скорость анимации:", _animateSpeed, _animateSpeedHint));
        return p;
    }

    private readonly Label _animateSpeedHint = new() { AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Small };

    private string SpeedText() => _animateSpeed.Value >= 100
        ? "100% — без анимации"
        : $"{_animateSpeed.Value}%";

    private Control BehaviorCard()
    {
        _hideFromCapture.Checked = _settings.HideFromCapture;
        _hideFromCapture.Text = "Скрывать панель от записи (OBS и др.)";
        _hideFromCapture.ForeColor = Theme.Text;
        _hideFromCapture.BackColor = Theme.Card;
        _hideFromCapture.FlatStyle = FlatStyle.Flat;

        _autoClearBuffer.Checked = _settings.AutoClearBuffer;
        _autoClearBuffer.Text = "Очищать буфер после показа (F2 будет ждать новый F4)";
        _autoClearBuffer.ForeColor = Theme.Text;
        _autoClearBuffer.BackColor = Theme.Card;
        _autoClearBuffer.FlatStyle = FlatStyle.Flat;

        var p = Card();
        p.Controls.Add(_hideFromCapture);
        p.Controls.Add(_autoClearBuffer);
        return p;
    }

    private Control Footer()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 14, 0, 0),
            BackColor = Theme.Bg,
        };

        var btnSave = new Button
        {
            Text = "Сохранить",
            Width = 140,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 10, 0),
        };
        btnSave.FlatAppearance.BorderColor = Theme.Accent;
        btnSave.Click += (_, _) =>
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
        };

        var btnCancel = new Button
        {
            Text = "Отмена",
            Width = 110,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.InputBg,
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
        };
        btnCancel.FlatAppearance.BorderColor = Color.FromArgb(58, 58, 80);
        btnCancel.Click += (_, _) => Close();

        panel.Controls.Add(btnSave);
        panel.Controls.Add(btnCancel);
        return panel;
    }

    private Panel Card() => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new Padding(0, 0, 0, 8),
        Padding = new Padding(14, 12, 14, 12),
        BackColor = Theme.Card,
        BorderStyle = BorderStyle.FixedSingle,
    };

    private static Control Field(string label, Control input, string hint)
    {
        var wrap = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 4, 0, 4),
        };
        wrap.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 8, 8, 0),
        });
        wrap.Controls.Add(input);
        if (!string.IsNullOrEmpty(hint))
            wrap.Controls.Add(new Label
            {
                Text = hint,
                AutoSize = true,
                ForeColor = Theme.Dim,
                Font = Theme.Small,
                Margin = new Padding(0, 8, 0, 0),
            });
        return wrap;
    }

    private static Control SliderField(string label, Control slider, Control? value)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 4, 0, 4),
        };
        row.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 8, 10, 0),
        });
        if (slider is TrackBar tb)
        {
            tb.Width = 180;
            tb.Margin = new Padding(0, 6, 6, 0);
        }
        else
        {
            slider.Width = 120;
            slider.Margin = new Padding(0, 6, 6, 0);
        }
        row.Controls.Add(slider);
        if (value != null)
            row.Controls.Add(value);
        return row;
    }
}