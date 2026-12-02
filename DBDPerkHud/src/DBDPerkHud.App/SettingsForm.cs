namespace DBDPerkHud.App;

/// <summary>
/// Окно настроек: позиция панели, прозрачность, масштаб, чекбоксы, хоткеи.
/// По закрытии пишет настройки в AppSettings.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly Action _apply;

    private NumericUpDown _opacity = new();
    private NumericUpDown _scale = new();
    private NumericUpDown _panelX = new();
    private NumericUpDown _panelY = new();
    private CheckBox _showPortraits = new();
    private CheckBox _hideFromCapture = new();
    private CheckBox _autoStart = new();
    private TextBox _hotkeyCalibrate = new();
    private TextBox _hotkeyToggle = new();
    private TextBox _hotkeyClear = new();
    private TextBox _hotkeyShow = new();
    private NumericUpDown _showDuration = new();

    public SettingsForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;
        Text = "Настройки DBD Perk HUD";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(440, 420);

        Build();
    }

    private void Build()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 2,
            RowCount = 13,
            AutoSize = false,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        int r = 0;
        AddLabel(grid, r, "Позиция X (панель):"); _panelX.Minimum = 0; _panelX.Maximum = 4000; _panelX.Value = Math.Clamp(_settings.PanelX, 0, 4000); grid.Controls.Add(_panelX, 1, r); r++;
        AddLabel(grid, r, "Позиция Y (панель):"); _panelY.Minimum = 0; _panelY.Maximum = 4000; _panelY.Value = Math.Clamp(_settings.PanelY, 0, 4000); grid.Controls.Add(_panelY, 1, r); r++;
        AddLabel(grid, r, "Прозрачность, %:"); _opacity.Minimum = 20; _opacity.Maximum = 100; _opacity.Value = (int)(_settings.Opacity * 100); grid.Controls.Add(_opacity, 1, r); r++;
        AddLabel(grid, r, "Масштаб, ×0.75..1.5:"); _scale.DecimalPlaces = 1; _scale.Increment = 0.05m; _scale.Minimum = 0.75m; _scale.Maximum = 1.5m; _scale.Value = (decimal)_settings.Scale; grid.Controls.Add(_scale, 1, r); r++;
        AddLabel(grid, r, "Показывать портреты:"); _showPortraits.Checked = _settings.ShowPortraits; grid.Controls.Add(_showPortraits, 1, r); r++;
        AddLabel(grid, r, "Скрывать от записи/стрима:"); _hideFromCapture.Checked = _settings.HideFromCapture; grid.Controls.Add(_hideFromCapture, 1, r); r++;
        AddLabel(grid, r, "Автостарт:"); _autoStart.Checked = _settings.AutoStart; grid.Controls.Add(_autoStart, 1, r); r++;
        AddLabel(grid, r, "Хоткей калибровки:"); _hotkeyCalibrate.Text = _settings.HotkeyCalibrate; grid.Controls.Add(_hotkeyCalibrate, 1, r); r++;
        AddLabel(grid, r, "Хоткей показать/скрыть:"); _hotkeyToggle.Text = _settings.HotkeyToggle; grid.Controls.Add(_hotkeyToggle, 1, r); r++;
        AddLabel(grid, r, "Хоткей очистить:"); _hotkeyClear.Text = _settings.HotkeyClear; grid.Controls.Add(_hotkeyClear, 1, r); r++;
        AddLabel(grid, r, "Хоткей показать (F2):"); _hotkeyShow.Text = _settings.HotkeyShow; grid.Controls.Add(_hotkeyShow, 1, r); r++;
        AddLabel(grid, r, "Длит. показа, сек (0=всё время):"); _showDuration.Minimum = 0; _showDuration.Maximum = 120; _showDuration.Value = Math.Clamp((_settings.ShowDurationMs + 999) / 1000, 0, 120); grid.Controls.Add(_showDuration, 1, r); r++;

        var btnSave = new Button { Text = "Сохранить", Dock = DockStyle.Bottom, Height = 40 };
        btnSave.Click += (_, _) =>
        {
            _settings.PanelX = (int)_panelX.Value;
            _settings.PanelY = (int)_panelY.Value;
            _settings.PanelPositionSet = true;
            _settings.Opacity = (float)_opacity.Value / 100f;
            _settings.Scale = (float)_scale.Value;
            _settings.ShowPortraits = _showPortraits.Checked;
            _settings.HideFromCapture = _hideFromCapture.Checked;
            _settings.AutoStart = _autoStart.Checked;
            _settings.HotkeyCalibrate = _hotkeyCalibrate.Text.Trim();
            _settings.HotkeyToggle = _hotkeyToggle.Text.Trim();
            _settings.HotkeyClear = _hotkeyClear.Text.Trim();
            _settings.HotkeyShow = _hotkeyShow.Text.Trim();
            _settings.ShowDurationMs = (int)_showDuration.Value * 1000;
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