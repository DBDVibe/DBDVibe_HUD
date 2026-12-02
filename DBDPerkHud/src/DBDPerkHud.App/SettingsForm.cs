namespace DBDPerkHud.App;

/// <summary>
/// Окно настроек: хоткей показа, прозрачность, масштаб, длительность показа, скрытие от записи.
/// По закрытии пишет настройки в AppSettings.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly Action _apply;

    private TextBox _hotkeyShow = new();
    private TextBox _hotkeyCapture = new();
    private NumericUpDown _opacity = new();
    private NumericUpDown _scale = new();
    private NumericUpDown _showDuration = new();
    private CheckBox _hideFromCapture = new();

    public SettingsForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;
        Text = "Настройки DBD Perk HUD";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(420, 260);

        Build();
    }

    private void Build()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 2,
            RowCount = 5,
            AutoSize = false,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        int r = 0;
        AddLabel(grid, r, "Хоткей фиксации (F4):"); _hotkeyCapture.Text = _settings.HotkeyCapture; grid.Controls.Add(_hotkeyCapture, 1, r); r++;
        AddLabel(grid, r, "Хоткей показа (F2):"); _hotkeyShow.Text = _settings.HotkeyShow; grid.Controls.Add(_hotkeyShow, 1, r); r++;
        AddLabel(grid, r, "Прозрачность, %:"); _opacity.Minimum = 20; _opacity.Maximum = 100; _opacity.Value = (int)(_settings.Opacity * 100); grid.Controls.Add(_opacity, 1, r); r++;
        AddLabel(grid, r, "Масштаб, ×0.75..1.5:"); _scale.DecimalPlaces = 1; _scale.Increment = 0.05m; _scale.Minimum = 0.75m; _scale.Maximum = 1.5m; _scale.Value = (decimal)_settings.Scale; grid.Controls.Add(_scale, 1, r); r++;
        AddLabel(grid, r, "Длит. показа, сек (0=всё время):"); _showDuration.Minimum = 0; _showDuration.Maximum = 120; _showDuration.Value = Math.Clamp((_settings.ShowDurationMs + 999) / 1000, 0, 120); grid.Controls.Add(_showDuration, 1, r); r++;
        AddLabel(grid, r, "Скрывать от записи/стрима:"); _hideFromCapture.Checked = _settings.HideFromCapture; grid.Controls.Add(_hideFromCapture, 1, r); r++;

        var btnSave = new Button { Text = "Сохранить", Dock = DockStyle.Bottom, Height = 40 };
        btnSave.Click += (_, _) =>
        {
            _settings.HotkeyCapture = _hotkeyCapture.Text.Trim();
            _settings.HotkeyShow = _hotkeyShow.Text.Trim();
            _settings.Opacity = (float)_opacity.Value / 100f;
            _settings.Scale = (float)_scale.Value;
            _settings.ShowDurationMs = (int)_showDuration.Value * 1000;
            _settings.HideFromCapture = _hideFromCapture.Checked;
            _settings.Save();
            _apply();
            Close();
        };
        Controls.Add(btnSave);
        Controls.Add(grid);
    }

    private static void AddLabel(TableLayoutPanel grid, int row, string text)
    {
        var lbl = new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(2) };
        grid.Controls.Add(lbl, 0, row);
    }
}