using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Редактор раскладки. Слева — снимок (по центру), справа — профили, области и список игроков.
/// Клик — выбрать объект; стрелки — сдвиг на 1 px (Shift — 10 px); угол — масштаб/размер.
/// Области («все выжившие», «подношение киллера») выделяются отдельными кнопками.
/// </summary>
public sealed class LayoutEditorForm : Form
{
    private static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(28, 28, 36);
        public static readonly Color Card = Color.FromArgb(38, 38, 50);
        public static readonly Color Text = Color.FromArgb(235, 235, 242);
        public static readonly Color Dim = Color.FromArgb(160, 160, 180);
        public static readonly Color Accent = Color.FromArgb(110, 145, 255);
        public static readonly Color Ok = Color.FromArgb(96, 220, 148);
        public static readonly Color Warn = Color.FromArgb(255, 190, 90);
        public static readonly Color Killer = Color.FromArgb(210, 140, 255);
        public static readonly Color InputBg = Color.FromArgb(46, 46, 60);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 8.5f);
        public static readonly Font Section = new("Segoe UI Semibold", 10.5f);
    }

    private const int SelNone = -1;
    private const int SelKiller = 4;
    private const int SelSurvivorsZone = 5;
    private const int SelKillerZone = 6;

    private static string SourcePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDPerkHud", "layout_source.png");

    private readonly AppSettings _settings;
    private readonly Action _apply;

    private Bitmap? _image;
    private float _zoom = 1f;
    private PointF _offset;
    private int _imgW, _imgH;

    private int _selection = SelNone;
    private int _zoneTarget = -1;      // SelSurvivorsZone / SelKillerZone при рисовании
    private bool _drawingZone;
    private bool _zoneMode;
    private int _dragMode;             // 1 = перемещение, 2 = масштаб/размер
    private Point _dragStart;
    private PointF _dragPosStart;
    private Rectangle _dragRectStart;
    private float _dragScaleStart;
    private bool _sync;

    private readonly Panel _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 14, 20) };
    private readonly ComboBox _profileCombo = new();
    private readonly Button _btnZoneSurvivors = new();
    private readonly Button _btnZoneKiller = new();
    private readonly CheckBox[] _playerChecks = new CheckBox[4];
    private readonly CheckBox _killerShowCheck = new();
    private readonly ComboBox _animShow = new();
    private readonly ComboBox _animHide = new();
    private readonly ComboBox _slideCombo = new();
    private readonly NumericUpDown _scaleBox = new();
    private readonly Label _posLabel = new();
    private readonly Label _detailsTitle = new();
    private readonly Label _status = new();
    private readonly Label _killerInfo = new();

    public LayoutEditorForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;

        Text = "Редактор раскладки";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1320, 920);
        MinimumSize = new Size(1040, 720);

        _settings.Layout.Normalize();
        Build();
        LoadStartupImage();
    }

    private LayoutSettings L => _settings.Layout;

    // ------------------------------------------------------------------ разметка

    private void Build()
    {
        var side = new Panel
        {
            Dock = DockStyle.Right,
            Width = 400,
            BackColor = Theme.Bg,
            AutoScroll = true,
            Padding = new Padding(14, 12, 14, 12),
        };

        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
        };

        // Профиль.
        stack.Controls.Add(Section("Профиль"));
        var profRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        _profileCombo.Width = 170;
        _profileCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _profileCombo.BackColor = Theme.InputBg;
        _profileCombo.ForeColor = Theme.Text;
        _profileCombo.FlatStyle = FlatStyle.Flat;
        _profileCombo.SelectedIndexChanged += (_, _) => OnProfileChanged();
        profRow.Controls.Add(_profileCombo);
        var btnSaveAs = SmallButton("Сохранить как…");
        btnSaveAs.Click += (_, _) => SaveAsProfile();
        profRow.Controls.Add(btnSaveAs);
        var btnDelete = SmallButton("Удалить");
        btnDelete.Click += (_, _) => DeleteProfile();
        profRow.Controls.Add(btnDelete);
        stack.Controls.Add(profRow);

        // Снимок.
        stack.Controls.Add(Section("Снимок"));
        var srcRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        var btnCapture = SmallButton("Снять экран");
        btnCapture.Click += (_, _) => CaptureScreen();
        srcRow.Controls.Add(btnCapture);
        var btnOpen = SmallButton("Открыть PNG…");
        btnOpen.Click += (_, _) => OpenPng();
        srcRow.Controls.Add(btnOpen);
        stack.Controls.Add(srcRow);

        // Области.
        stack.Controls.Add(Section("Области снимка"));

        _btnZoneSurvivors.Text = "Выделить область выживших";
        StyleZoneButton(_btnZoneSurvivors, Theme.Warn);
        _btnZoneSurvivors.Click += (_, _) => ToggleZoneMode(SelSurvivorsZone);
        stack.Controls.Add(_btnZoneSurvivors);

        _btnZoneKiller.Text = "Выделить область подношения";
        StyleZoneButton(_btnZoneKiller, Theme.Killer);
        _btnZoneKiller.Click += (_, _) => ToggleZoneMode(SelKillerZone);
        stack.Controls.Add(_btnZoneKiller);

        _killerInfo.ForeColor = Theme.Dim;
        _killerInfo.Font = Theme.Small;
        _killerInfo.AutoSize = true;
        _killerInfo.MaximumSize = new Size(360, 0);
        stack.Controls.Add(_killerInfo);

        stack.Controls.Add(Hint("Клик по объекту — выбрать. Стрелки — сдвиг на 1 px (Shift — 10 px). " +
                                "Угловой маркер — масштаб панели или размер области."));

        // Объекты.
        stack.Controls.Add(Section("Объекты"));
        stack.Controls.Add(BuildObjectsList());

        // Детали выбранного.
        stack.Controls.Add(Section("Выбранный объект"));
        _detailsTitle.ForeColor = Theme.Text;
        _detailsTitle.AutoSize = true;
        _detailsTitle.Font = new Font("Segoe UI Semibold", 9.5f);
        stack.Controls.Add(_detailsTitle);

        _animShow.Items.AddRange(AnimKind.Names.Cast<object>().ToArray());
        _animShow.Width = 190;
        _animShow.BackColor = Theme.InputBg;
        _animShow.ForeColor = Theme.Text;
        _animShow.FlatStyle = FlatStyle.Flat;
        _animShow.SelectedIndexChanged += (_, _) => ApplyDetails();
        stack.Controls.Add(FieldRow("Появление:", _animShow));

        _animHide.Items.AddRange(AnimKind.Names.Cast<object>().ToArray());
        _animHide.Width = 190;
        _animHide.BackColor = Theme.InputBg;
        _animHide.ForeColor = Theme.Text;
        _animHide.FlatStyle = FlatStyle.Flat;
        _animHide.SelectedIndexChanged += (_, _) => ApplyDetails();
        stack.Controls.Add(FieldRow("Исчезание:", _animHide));

        _slideCombo.Items.AddRange(new object[] { "сверху", "снизу", "слева", "справа" });
        _slideCombo.Width = 130;
        _slideCombo.BackColor = Theme.InputBg;
        _slideCombo.ForeColor = Theme.Text;
        _slideCombo.FlatStyle = FlatStyle.Flat;
        _slideCombo.SelectedIndexChanged += (_, _) => ApplyDetails();
        stack.Controls.Add(FieldRow("Slide из:", _slideCombo));

        _scaleBox.Minimum = 50;
        _scaleBox.Maximum = 300;
        _scaleBox.Increment = 5;
        _scaleBox.Width = 90;
        _scaleBox.BackColor = Theme.InputBg;
        _scaleBox.ForeColor = Theme.Text;
        _scaleBox.ValueChanged += (_, _) => ApplyDetails();
        stack.Controls.Add(FieldRow("Масштаб, %:", _scaleBox));

        _posLabel.ForeColor = Theme.Dim;
        _posLabel.Font = Theme.Small;
        _posLabel.AutoSize = true;
        _posLabel.MaximumSize = new Size(360, 0);
        stack.Controls.Add(_posLabel);

        _status.ForeColor = Theme.Dim;
        _status.Font = Theme.Small;
        _status.AutoSize = true;
        _status.MaximumSize = new Size(360, 0);
        _status.Margin = new Padding(0, 8, 0, 0);
        stack.Controls.Add(_status);

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
        var save = SmallButton("Сохранить", primary: true);
        save.Width = 150;
        save.Height = 40;
        save.Click += (_, _) => SaveAndClose();
        buttons.Controls.Add(save);
        var cancel = SmallButton("Отмена");
        cancel.Width = 120;
        cancel.Height = 40;
        cancel.Click += (_, _) => Close();
        buttons.Controls.Add(cancel);
        stack.Controls.Add(buttons);

        side.Controls.Add(stack);

        _canvas.Paint += CanvasPaint;
        _canvas.MouseDown += CanvasMouseDown;
        _canvas.MouseMove += CanvasMouseMove;
        _canvas.MouseUp += CanvasMouseUp;
        _canvas.Resize += (_, _) => { FitZoom(); _canvas.Invalidate(); };
        _canvas.MouseClick += (_, e) => { if (e.Button == MouseButtons.Right) CancelZoneMode(); };
        TryEnableDoubleBuffer();

        Controls.Add(_canvas);
        Controls.Add(side);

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

    private Control BuildObjectsList()
    {
        var list = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Card,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 4),
        };

        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var cfg = L.Panels[i];
            var check = new CheckBox
            {
                Text = cfg.Name,
                Checked = !cfg.Hidden,
                AutoSize = true,
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 3, 0, 3),
            };
            check.CheckedChanged += (_, _) =>
            {
                if (_sync) return;
                L.Panels[idx].Hidden = !check.Checked;
                SelectItem(idx);
                _canvas.Invalidate();
            };
            check.MouseClick += (_, _) => SelectItem(idx);
            _playerChecks[i] = check;
            list.Controls.Add(check);
        }

        _killerShowCheck.Text = "Подношение киллера";
        _killerShowCheck.Checked = L.KillerOffering.Enabled;
        _killerShowCheck.AutoSize = true;
        _killerShowCheck.ForeColor = Theme.Killer;
        _killerShowCheck.BackColor = Theme.Card;
        _killerShowCheck.FlatStyle = FlatStyle.Flat;
        _killerShowCheck.Margin = new Padding(0, 3, 0, 3);
        _killerShowCheck.CheckedChanged += (_, _) =>
        {
            if (_sync) return;
            L.KillerOffering.Enabled = _killerShowCheck.Checked;
            SelectItem(SelKiller);
            RefreshKillerInfo();
            _canvas.Invalidate();
        };
        _killerShowCheck.MouseClick += (_, _) => SelectItem(SelKiller);
        list.Controls.Add(_killerShowCheck);

        return list;
    }

    private static void StyleZoneButton(Button b, Color accent)
    {
        b.Width = 340;
        b.Height = 36;
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = Theme.InputBg;
        b.ForeColor = Theme.Text;
        b.Cursor = Cursors.Hand;
        b.Margin = new Padding(0, 2, 0, 2);
        b.TextAlign = ContentAlignment.MiddleLeft;
        b.Padding = new Padding(10, 0, 0, 0);
        b.FlatAppearance.BorderColor = accent;
    }

    // ------------------------------------------------------------------ выбор и детали

    private void SelectItem(int item)
    {
        _selection = item;
        _sync = true;

        for (int i = 0; i < 4; i++)
            _playerChecks[i].BackColor = i == item ? Color.FromArgb(52, 52, 70) : Theme.Card;

        if (item == SelKiller)
        {
            _detailsTitle.Text = "Подношение киллера";
            var k = L.KillerOffering;
            _animShow.SelectedIndex = Math.Clamp(k.AnimShow, 0, AnimKind.Names.Length - 1);
            _animHide.SelectedIndex = Math.Clamp(k.AnimHide, 0, AnimKind.Names.Length - 1);
            _slideCombo.SelectedIndex = 0;
            _slideCombo.Enabled = false;
            _scaleBox.Value = Math.Clamp((decimal)(k.Scale * 100), 50, 300);
            _scaleBox.Enabled = true;
            _posLabel.Text = PosText(k.X, k.Y);
        }
        else if (item >= 0 && item < 4)
        {
            var p = L.Panels[item];
            _detailsTitle.Text = p.Name + (p.Hidden ? " (скрыт)" : "");
            _animShow.SelectedIndex = Math.Clamp(p.AnimShow, 0, AnimKind.Names.Length - 1);
            _animHide.SelectedIndex = Math.Clamp(p.AnimHide, 0, AnimKind.Names.Length - 1);
            _slideCombo.SelectedIndex = p.SlideFrom switch
            {
                "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
            };
            _slideCombo.Enabled = true;
            _scaleBox.Value = Math.Clamp((decimal)(p.Scale * 100), 50, 300);
            _scaleBox.Enabled = true;
            _posLabel.Text = PosText(p.X, p.Y);
        }
        else if (item == SelSurvivorsZone)
        {
            _detailsTitle.Text = "Область всех выживших";
            _slideCombo.Enabled = false;
            _scaleBox.Enabled = false;
            _posLabel.Text = ZoneText(L.CaptLeft, L.CaptTop, L.CaptWidth, L.CaptHeight);
        }
        else if (item == SelKillerZone)
        {
            _detailsTitle.Text = "Область подношения киллера";
            _slideCombo.Enabled = false;
            _scaleBox.Enabled = false;
            var k = L.KillerOffering;
            _posLabel.Text = ZoneText(k.CaptLeft, k.CaptTop, k.CaptWidth, k.CaptHeight);
        }
        else
        {
            _detailsTitle.Text = "ничего не выбрано";
            _posLabel.Text = "";
        }

        _sync = false;
        _canvas.Invalidate();
    }

    private void ApplyDetails()
    {
        if (_sync || _selection == SelNone || _selection == SelSurvivorsZone || _selection == SelKillerZone)
            return;

        int animShow = Math.Max(0, _animShow.SelectedIndex);
        int animHide = Math.Max(0, _animHide.SelectedIndex);
        string slide = _slideCombo.SelectedIndex switch
        {
            1 => "bottom", 2 => "left", 3 => "right", _ => "top",
        };
        float scale = (float)_scaleBox.Value / 100f;

        if (_selection == SelKiller)
        {
            var k = L.KillerOffering;
            k.AnimShow = animShow;
            k.AnimHide = animHide;
            k.Scale = scale;
        }
        else
        {
            var p = L.Panels[_selection];
            p.AnimShow = animShow;
            p.AnimHide = animHide;
            p.SlideFrom = slide;
            p.Scale = scale;
        }
        _canvas.Invalidate();
    }

    private string PosText(float x, float y) =>
        $"позиция: X {x * _imgW:0} px ({x * 100:0.0}%) · Y {y * _imgH:0} px ({y * 100:0.0}%)";

    private string ZoneText(float x, float y, float w, float h) =>
        $"зона: X {x * _imgW:0} px ({x * 100:0.0}%) · Y {y * _imgH:0} px ({y * 100:0.0}%) · " +
        $"{w * _imgW:0}×{h * _imgH:0} px";

    private void RefreshKillerInfo()
    {
        var k = L.KillerOffering;
        _killerInfo.Text = k.Enabled
            ? $"Включено: зона {k.CaptWidth * 100:0.0}% × {k.CaptHeight * 100:0.0}% экрана."
            : "Выключено: подношение не считывается.";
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

        _sync = true;
        for (int i = 0; i < 4; i++)
        {
            _playerChecks[i].Text = L.Panels[i].Name;
            _playerChecks[i].Checked = !L.Panels[i].Hidden;
        }
        _killerShowCheck.Checked = L.KillerOffering.Enabled;
        _sync = false;

        RefreshKillerInfo();
        RestoreZoneFromLayout();
        SelectItem(_selection);
        _canvas.Invalidate();
        UpdateStatus($"Профиль «{name}» загружен.");
    }

    private void SaveAsProfile()
    {
        string? name = Prompt.Show("Название профиля", "Сохранить раскладку как", _settings.ActiveLayout);
        if (string.IsNullOrWhiteSpace(name))
            return;

        name = name.Trim();
        LayoutProfiles.Save(name, L.Clone());
        _settings.ActiveLayout = name;
        ReloadProfiles();
        UpdateStatus($"Профиль «{name}» сохранён.");
    }

    private void DeleteProfile()
    {
        if (_profileCombo.SelectedItem is not string name)
            return;
        if (string.Equals(name, LayoutProfiles.BaseName, StringComparison.CurrentCultureIgnoreCase))
        {
            MessageBox.Show(this, "«Базовый» профиль удалить нельзя.", "Редактор раскладки",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, $"Удалить профиль «{name}»?", "Редактор раскладки",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        LayoutProfiles.Delete(name);
        _settings.ActiveLayout = LayoutProfiles.BaseName;
        ReloadProfiles();
        var baseLayout = LayoutProfiles.Load(LayoutProfiles.BaseName);
        if (baseLayout != null)
        {
            _settings.Layout = baseLayout;
            _settings.Layout.Normalize();
        }
        RestoreZoneFromLayout();
        SelectItem(_selection);
        _canvas.Invalidate();
    }

    // ------------------------------------------------------------------ снимок

    private void LoadStartupImage()
    {
        if (File.Exists(SourcePath))
        {
            LoadImageFile(SourcePath);
            UpdateStatus("Загружен сохранённый снимок.");
            return;
        }
        if (!string.IsNullOrEmpty(_settings.LastLayoutPng) && File.Exists(_settings.LastLayoutPng))
        {
            LoadImageFile(_settings.LastLayoutPng);
            UpdateStatus("Загружен последний PNG.");
            return;
        }
        UpdateStatus("Нет снимка: нажмите «Снять экран» или «Открыть PNG…».");
    }

    private void OpenPng()
    {
        var ofd = new OpenFileDialog
        {
            Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg|Все файлы|*.*",
            Title = "Открыть скриншот с открытым Tab",
        };
        if (!string.IsNullOrEmpty(_settings.LastLayoutPng) && File.Exists(_settings.LastLayoutPng))
            ofd.FileName = _settings.LastLayoutPng;

        if (ofd.ShowDialog(this) != DialogResult.OK)
            return;

        LoadImageFile(ofd.FileName);
        _settings.LastLayoutPng = ofd.FileName;
        _settings.Save();
        UpdateStatus("Снимок загружен.");
    }

    private void CaptureScreen()
    {
        CancelZoneMode(silent: true);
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
                MessageBox.Show("Не удалось снять экран.", "Редактор раскладки",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetImage(frame, w, h);
            SaveSourceCopy();
            UpdateStatus("Экран снят. Выделите область выживших и (при необходимости) подношения.");
        }
        catch (Exception ex)
        {
            MessageBox.Show("Ошибка захвата: " + ex.Message, "Редактор раскладки",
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
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось открыть файл: " + ex.Message, "Редактор раскладки",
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

    private (float W, float H) BasePanelSize(int item)
    {
        if (item == SelKiller)
        {
            var k = L.KillerOffering;
            return (Math.Max(6f, k.CaptWidth * _imgW), Math.Max(6f, k.CaptHeight * _imgH));
        }
        var zone = SurvivorsZoneImage();
        return (Math.Max(6f, zone.Width), Math.Max(6f, zone.Height / Math.Max(1, L.Rows)));
    }

    private RectangleF PanelRectImage(int item)
    {
        float scale;
        float x, y;
        if (item == SelKiller)
        {
            var k = L.KillerOffering;
            scale = k.Scale;
            x = k.X;
            y = k.Y;
        }
        else
        {
            var p = L.Panels[item];
            scale = p.Scale;
            x = p.X;
            y = p.Y;
        }

        var (bw, bh) = BasePanelSize(item);
        float w = bw * scale;
        float h = bh * scale;
        return new RectangleF(x * _imgW - w / 2f, y * _imgH - h / 2f, w, h);
    }

    private static RectangleF HandleRect(RectangleF canvasRect) => new(
        canvasRect.Right - 7, canvasRect.Bottom - 7, 14, 14);

    // ------------------------------------------------------------------ отрисовка

    private void CanvasPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.FromArgb(14, 14, 20));

        if (_image == null)
        {
            using var f = new Font("Segoe UI", 12f);
            g.DrawString("Нажмите «Снять экран» или «Открыть PNG…»",
                f, new SolidBrush(Theme.Dim), 30, 30);
            return;
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(_image, _offset.X, _offset.Y, _imgW * _zoom, _imgH * _zoom);

        // Области.
        DrawZone(g, SurvivorsZoneImage(), Theme.Warn, "Область всех выживших", _selection == SelSurvivorsZone);
        if (L.KillerOffering.Enabled || L.KillerOffering.CaptWidth > 0.001f)
            DrawZone(g, KillerZoneImage(), Theme.Killer, "Подношение киллера", _selection == SelKillerZone);

        // Панели игроков.
        for (int i = 0; i < 4; i++)
            DrawPanel(g, i);

        // Подношение киллера как объект вывода.
        if (L.KillerOffering.Enabled)
            DrawPanel(g, SelKiller);
    }

    private void DrawZone(Graphics g, RectangleF imgRect, Color color, string title, bool selected)
    {
        if (imgRect.Width < 1 || imgRect.Height < 1)
            return;
        var r = ToCanvas(imgRect);
        using var pen = new Pen(color, selected ? 2.4f : 1.6f) { DashStyle = DashStyle.Dash };
        g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        using var brush = new SolidBrush(Color.FromArgb(26, color));
        g.FillRectangle(brush, r);
        using var font = new Font("Segoe UI", 9f);
        g.DrawString(title, font, new SolidBrush(color), r.X + 4, Math.Max(0, r.Y - 18));
        if (selected)
        {
            var h = HandleRect(r);
            using var hb = new SolidBrush(color);
            g.FillRectangle(hb, h);
        }
    }

    private void DrawPanel(Graphics g, int item)
    {
        bool hidden = item == SelKiller ? !L.KillerOffering.Enabled : L.Panels[item].Hidden;
        string name = item == SelKiller ? "Подношение киллера" : L.Panels[item].Name;
        int animShow = item == SelKiller ? L.KillerOffering.AnimShow : L.Panels[item].AnimShow;

        var imgRect = PanelRectImage(item);
        var sr = ToCanvas(imgRect);

        if (hidden)
        {
            using var penH = new Pen(Color.FromArgb(110, 110, 130), 1f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(penH, sr.X, sr.Y, sr.Width, sr.Height);
            using var fontH = new Font("Segoe UI", 8.5f);
            g.DrawString($"{name} · скрыт", fontH,
                new SolidBrush(Color.FromArgb(150, 150, 170)), sr.X + 4, sr.Y + 2);
            return;
        }

        // Превью кропа.
        Bitmap? crop = TryCrop(item);
        if (crop != null)
        {
            using (crop)
                g.DrawImage(crop, sr);
        }
        else
        {
            using var brush = new SolidBrush(Color.FromArgb(120, 60, 60, 90));
            g.FillRectangle(brush, sr);
        }

        bool sel = _selection == item;
        using var pen = new Pen(sel ? Theme.Ok : Theme.Accent, sel ? 2f : 1.4f);
        g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
        if (sel)
        {
            var h = HandleRect(sr);
            using var hb = new SolidBrush(Theme.Ok);
            g.FillRectangle(hb, h);
        }

        using var font = new Font("Segoe UI", 8.5f);
        g.DrawString($"{name} · {AnimKind.Name(animShow)}",
            font, Brushes.White, sr.X + 4, sr.Y + 2);
    }

    private Bitmap? TryCrop(int item)
    {
        if (_image == null || _imgW <= 0 || _imgH <= 0)
            return null;

        Rectangle src;
        if (item == SelKiller)
        {
            var z = KillerZoneImage();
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

        var btn = target == SelKillerZone ? _btnZoneKiller : _btnZoneSurvivors;
        btn.Text = "Обведите область на снимке… (Esc)";
        btn.BackColor = target == SelKillerZone ? Theme.Killer : Theme.Warn;
        btn.ForeColor = Color.Black;
        _canvas.Cursor = Cursors.Cross;
        UpdateStatus("Режим области: зажмите и растяните рамку.");
    }

    private void CancelZoneMode(bool silent = false)
    {
        if (!_zoneMode && !_drawingZone)
            return;
        _zoneMode = false;
        _drawingZone = false;
        _zoneTarget = -1;

        _btnZoneSurvivors.Text = "Выделить область выживших";
        _btnZoneSurvivors.BackColor = Theme.InputBg;
        _btnZoneSurvivors.ForeColor = Theme.Text;

        _btnZoneKiller.Text = "Выделить область подношения";
        _btnZoneKiller.BackColor = Theme.InputBg;
        _btnZoneKiller.ForeColor = Theme.Text;

        _canvas.Cursor = Cursors.Default;
        if (!silent)
            UpdateStatus("Режим области отменён.");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _zoneMode)
        {
            CancelZoneMode();
            return true;
        }

        Keys key = keyData & Keys.KeyCode;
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

        if (_selection == SelSurvivorsZone)
        {
            L.CaptLeft = Math.Clamp(L.CaptLeft + fx, 0f, 1f);
            L.CaptTop = Math.Clamp(L.CaptTop + fy, 0f, 1f);
        }
        else if (_selection == SelKillerZone)
        {
            var k = L.KillerOffering;
            k.CaptLeft = Math.Clamp(k.CaptLeft + fx, 0f, 1f);
            k.CaptTop = Math.Clamp(k.CaptTop + fy, 0f, 1f);
        }
        else if (_selection == SelKiller)
        {
            var k = L.KillerOffering;
            k.X = Math.Clamp(k.X + fx, 0f, 1f);
            k.Y = Math.Clamp(k.Y + fy, 0f, 1f);
        }
        else
        {
            var p = L.Panels[_selection];
            p.X = Math.Clamp(p.X + fx, 0f, 1f);
            p.Y = Math.Clamp(p.Y + fy, 0f, 1f);
        }

        RefreshPositionLabel();
        _canvas.Invalidate();
        return true;
    }

    private void RefreshPositionLabel()
    {
        if (_selection == SelNone)
        {
            _posLabel.Text = "";
            return;
        }
        if (_selection == SelSurvivorsZone)
        {
            _posLabel.Text = ZoneText(L.CaptLeft, L.CaptTop, L.CaptWidth, L.CaptHeight);
            return;
        }
        if (_selection == SelKillerZone)
        {
            var k = L.KillerOffering;
            _posLabel.Text = ZoneText(k.CaptLeft, k.CaptTop, k.CaptWidth, k.CaptHeight);
            return;
        }
        if (_selection == SelKiller)
        {
            var k = L.KillerOffering;
            _posLabel.Text = PosText(k.X, k.Y);
            return;
        }
        var p = L.Panels[_selection];
        _posLabel.Text = PosText(p.X, p.Y);
    }

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (_image == null || e.Button != MouseButtons.Left)
            return;

        if (_zoneMode && _zoneTarget >= 0)
        {
            _drawingZone = true;
            var p = ToImage(e.Location);
            var rect = new Rectangle((int)p.X, (int)p.Y, 1, 1);
            SetZone(_zoneTarget, rect);
            return;
        }

        // Маркер выбранного объекта.
        if (_selection != SelNone)
        {
            var selRect = _selection == SelSurvivorsZone ? ToCanvas(SurvivorsZoneImage())
                : _selection == SelKillerZone ? ToCanvas(KillerZoneImage())
                : ToCanvas(PanelRectImage(_selection));
            if (_selection != SelSurvivorsZone && _selection != SelKillerZone
                && HandleRect(selRect).Contains(e.Location))
            {
                _dragMode = 2;
                _dragStart = e.Location;
                _dragScaleStart = _selection == SelKiller
                    ? L.KillerOffering.Scale
                    : L.Panels[_selection].Scale;
                return;
            }
        }

        // Панели (сверху зон).
        for (int i = 3; i >= 0; i--)
        {
            if (L.Panels[i].Hidden && _selection != i)
                continue;
            if (ToCanvas(PanelRectImage(i)).Contains(e.Location))
            {
                SelectItem(i);
                StartDragMove(e);
                return;
            }
        }
        if (L.KillerOffering.Enabled && ToCanvas(PanelRectImage(SelKiller)).Contains(e.Location))
        {
            SelectItem(SelKiller);
            StartDragMove(e);
            return;
        }

        // Зоны.
        if (ToCanvas(SurvivorsZoneImage()).Contains(e.Location))
        {
            SelectItem(SelSurvivorsZone);
            StartDragZone(e, SelSurvivorsZone);
            return;
        }
        if (ToCanvas(KillerZoneImage()).Contains(e.Location))
        {
            SelectItem(SelKillerZone);
            StartDragZone(e, SelKillerZone);
            return;
        }

        SelectItem(SelNone);
    }

    private void StartDragMove(MouseEventArgs e)
    {
        _dragMode = 1;
        _dragStart = e.Location;
        _dragPosStart = _selection == SelKiller
            ? new PointF(L.KillerOffering.X, L.KillerOffering.Y)
            : new PointF(L.Panels[_selection].X, L.Panels[_selection].Y);
        _canvas.Cursor = Cursors.SizeAll;
    }

    private void StartDragZone(MouseEventArgs e, int zone)
    {
        _dragMode = 3;
        _dragStart = e.Location;
        _dragRectStart = zone == SelSurvivorsZone
            ? Rectangle.Round(SurvivorsZoneImage())
            : Rectangle.Round(KillerZoneImage());
        _canvas.Cursor = Cursors.SizeAll;
    }

    private void SetZone(int zone, Rectangle imgRect)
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
        else
        {
            var k = L.KillerOffering;
            k.CaptLeft = l;
            k.CaptTop = t;
            k.CaptWidth = w;
            k.CaptHeight = h;
        }
        RefreshPositionLabel();
    }

    private void CanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (_image == null)
            return;

        if (_drawingZone && _zoneTarget >= 0)
        {
            var start = _zoneTarget == SelSurvivorsZone
                ? Rectangle.Round(SurvivorsZoneImage())
                : Rectangle.Round(KillerZoneImage());
            var (lx, ty, w, h) = ZoneStartValues;
            var cur = ToImage(e.Location);
            int x = Math.Min(lx, (int)cur.X);
            int y = Math.Min(ty, (int)cur.Y);
            var rect = new Rectangle(x, y, Math.Abs(lx - (int)cur.X), Math.Abs(ty - (int)cur.Y));
            SetZone(_zoneTarget, rect);
            _canvas.Invalidate();
            return;
        }

        if (_dragMode == 1 && _selection != SelNone)
        {
            var start = ToImage(_dragStart);
            var cur = ToImage(e.Location);
            float fx = (cur.X - start.X) / _imgW;
            float fy = (cur.Y - start.Y) / _imgH;

            if (_selection == SelKiller)
            {
                L.KillerOffering.X = Math.Clamp(_dragPosStart.X + fx, 0f, 1f);
                L.KillerOffering.Y = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f);
            }
            else
            {
                var p = L.Panels[_selection];
                p.X = Math.Clamp(_dragPosStart.X + fx, 0f, 1f);
                p.Y = Math.Clamp(_dragPosStart.Y + fy, 0f, 1f);
            }
            RefreshPositionLabel();
            _canvas.Invalidate();
            return;
        }

        if (_dragMode == 3 && _selection is SelSurvivorsZone or SelKillerZone)
        {
            var start = ToImage(_dragStart);
            var cur = ToImage(e.Location);
            int dx = (int)(cur.X - start.X);
            int dy = (int)(cur.Y - start.Y);

            var baseRect = _dragRectStart;
            int nx = Math.Clamp(baseRect.X + dx, 0, Math.Max(0, _imgW - baseRect.Width));
            int ny = Math.Clamp(baseRect.Y + dy, 0, Math.Max(0, _imgH - baseRect.Height));
            SetZone(_selection, new Rectangle(nx, ny, baseRect.Width, baseRect.Height));
            _canvas.Invalidate();
            return;
        }

        if (_dragMode == 2 && _selection is not (SelNone or SelSurvivorsZone or SelKillerZone))
        {
            var p = ToImage(e.Location);
            var rect = PanelRectImage(_selection);
            float baseW = BasePanelSize(_selection).W;
            float scale = Math.Clamp((p.X - rect.X) / Math.Max(1f, baseW), 0.5f, 3f);

            if (_selection == SelKiller)
                L.KillerOffering.Scale = scale;
            else
                L.Panels[_selection].Scale = scale;

            _sync = true;
            _scaleBox.Value = Math.Clamp((decimal)(scale * 100), 50, 300);
            _sync = false;
            _canvas.Invalidate();
            return;
        }

        // Курсор.
        if (_zoneMode)
        {
            _canvas.Cursor = Cursors.Cross;
            return;
        }

        Cursor want = Cursors.Default;
        for (int i = 0; i < 4; i++)
        {
            if (L.Panels[i].Hidden) continue;
            if (ToCanvas(PanelRectImage(i)).Contains(e.Location)) { want = Cursors.SizeAll; break; }
        }
        if (L.KillerOffering.Enabled && want == Cursors.Default
            && ToCanvas(PanelRectImage(SelKiller)).Contains(e.Location))
            want = Cursors.SizeAll;
        if (want == Cursors.Default
            && (ToCanvas(SurvivorsZoneImage()).Contains(e.Location)
                || ToCanvas(KillerZoneImage()).Contains(e.Location)))
            want = Cursors.Hand;

        if (_canvas.Cursor != want)
            _canvas.Cursor = want;
    }

    private (int X, int Y, int W, int H) ZoneStartValues
    {
        get
        {
            var r = _zoneTarget == SelKillerZone ? KillerZoneImage() : SurvivorsZoneImage();
            return ((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
        }
    }

    private void CanvasMouseUp(object? sender, MouseEventArgs e)
    {
        if (_drawingZone)
        {
            _drawingZone = false;
            var target = _zoneTarget;
            CancelZoneMode(silent: true);
            if (target >= 0)
            {
                SelectItem(target);
                var r = target == SelSurvivorsZone ? SurvivorsZoneImage() : KillerZoneImage();
                UpdateStatus(r.Width > 10 && r.Height > 10
                    ? "Область задана."
                    : "Слишком маленькая область — обведите ещё раз.");
            }
            _canvas.Invalidate();
        }
        _dragMode = 0;
        if (_canvas.Cursor == Cursors.SizeAll)
            _canvas.Cursor = Cursors.Default;
    }

    private void UpdateStatus(string text) => _status.Text = text;

    // ------------------------------------------------------------------ сохранение

    private void SaveAndClose()
    {
        if (L.CaptWidth < 0.01f || L.CaptHeight < 0.01f)
        {
            MessageBox.Show(this, "Сначала выделите область всех выживших: «Выделить область выживших».",
                "Редактор раскладки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        L.Rows = 4;
        float step = L.CaptHeight / L.Rows;
        L.RowStepFrac = step;
        L.RowHeightFrac = step * 0.89f;
        L.Normalize();

        string active = string.IsNullOrWhiteSpace(_settings.ActiveLayout)
            ? LayoutProfiles.BaseName
            : _settings.ActiveLayout;
        LayoutProfiles.Save(active, L.Clone());
        _settings.ActiveLayout = active;
        _settings.Save();

        _apply();
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _image?.Dispose();
        base.Dispose(disposing);
    }

    private static Label Section(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Theme.Section,
        ForeColor = Theme.Accent,
        Margin = new Padding(0, 12, 0, 6),
    };

    private static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(360, 0),
        ForeColor = Theme.Dim,
        Font = Theme.Small,
        Margin = new Padding(0, 2, 0, 4),
    };

    private static FlowLayoutPanel FieldRow(string label, Control input)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
        row.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            ForeColor = Theme.Text,
            Width = 100,
            Margin = new Padding(0, 6, 6, 0),
        });
        row.Controls.Add(input);
        return row;
    }

    private static Button SmallButton(string text, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            Height = 34,
            AutoSize = false,
            Width = primary ? 150 : 130,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Theme.Accent : Theme.InputBg,
            ForeColor = primary ? Color.White : Theme.Text,
            Margin = new Padding(0, 0, 6, 4),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = primary ? Theme.Accent : Color.FromArgb(70, 70, 90);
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
            var ok = new Button
            {
                Text = "Сохранить", DialogResult = DialogResult.OK,
                Left = 200, Top = 84, Width = 120, Height = 32,
                FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White,
            };
            ok.FlatAppearance.BorderColor = Theme.Accent;
            var cancel = new Button
            {
                Text = "Отмена", DialogResult = DialogResult.Cancel,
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