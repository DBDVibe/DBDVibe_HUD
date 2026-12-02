using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Редактор раскладки: слева снимок экрана (по центру), справа профили и список 4 игроков.
/// Режимы мыши: обычный (выбор/перетаскивание панели, угловой маркер — масштаб)
/// и «зона захвата» (растягивание рамки вокруг строк Tab).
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
        public static readonly Color InputBg = Color.FromArgb(46, 46, 60);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 8.5f);
        public static readonly Font Section = new("Segoe UI Semibold", 10.5f);
    }

    private static string SourcePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDPerkHud", "layout_source.png");

    private readonly AppSettings _settings;
    private readonly Action _apply;

    private Bitmap? _image;
    private float _zoom = 1f;
    private PointF _offset;
    private int _imgW, _imgH;

    private Rectangle? _captureRect;
    private bool _zoneMode;
    private bool _drawingZone;

    private int _selected = 1;
    private int _dragMode; // 0 нет, 1 перемещение, 2 масштаб
    private Point _dragStart;
    private PointF _dragPanelStart;
    private float _dragScaleStart;
    private bool _sync;

    private readonly Panel _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 14, 20) };
    private readonly ComboBox _profileCombo = new();
    private readonly Button _btnZone = new();
    private readonly Label _status = new();
    private readonly CheckBox[] _showChecks = new CheckBox[4];
    private readonly ComboBox[] _anims = new ComboBox[4];
    private readonly NumericUpDown[] _scales = new NumericUpDown[4];
    private readonly Label[] _posLabels = new Label[4];

    public LayoutEditorForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;

        Text = "Редактор раскладки";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1280, 820);
        MinimumSize = new Size(1000, 700);

        _settings.Layout.Normalize();
        Build();
        LoadStartupImage();
    }

    // ------------------------------------------------------------------ разметка

    private void Build()
    {
        var side = new Panel
        {
            Dock = DockStyle.Right,
            Width = 380,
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

        stack.Controls.Add(Section("Снимок"));
        var srcRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        var btnCapture = SmallButton("Снять экран");
        btnCapture.Click += (_, _) => CaptureScreen();
        srcRow.Controls.Add(btnCapture);
        var btnOpen = SmallButton("Открыть PNG…");
        btnOpen.Click += (_, _) => OpenPng();
        srcRow.Controls.Add(btnOpen);
        stack.Controls.Add(srcRow);

        stack.Controls.Add(Section("Зона строк Tab"));
        var zoneRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        _btnZone.Text = "Выделить зону";
        _btnZone.Width = 160;
        _btnZone.Height = 34;
        _btnZone.FlatStyle = FlatStyle.Flat;
        _btnZone.BackColor = Theme.InputBg;
        _btnZone.ForeColor = Theme.Text;
        _btnZone.Cursor = Cursors.Hand;
        _btnZone.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 90);
        _btnZone.Click += (_, _) => ToggleZoneMode();
        zoneRow.Controls.Add(_btnZone);

        var btnResetZone = SmallButton("Сбросить");
        btnResetZone.Click += (_, _) =>
        {
            _captureRect = null;
            _canvas.Invalidate();
            UpdateStatus("Зона сброшена. Нажмите «Выделить зону».");
        };
        zoneRow.Controls.Add(btnResetZone);
        stack.Controls.Add(zoneRow);
        stack.Controls.Add(Hint("Нажмите «Выделить зону» и обведите рамкой строки игроков в открытом Tab."));

        stack.Controls.Add(Section("Игроки"));
        stack.Controls.Add(BuildPlayersList());

        _status.ForeColor = Theme.Dim;
        _status.Font = Theme.Small;
        _status.AutoSize = true;
        _status.MaximumSize = new Size(340, 0);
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
        SetStyleCard();

        Controls.Add(_canvas);
        Controls.Add(side);

        ReloadProfiles();
    }

    private void SetStyleCard()
    {
        _canvas.GetType().GetProperty("DoubleBuffered",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(_canvas, true);
    }

    private Control BuildPlayersList()
    {
        var list = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            BackColor = Theme.Card,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 4),
        };
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));

        var head = new Label
        {
            Text = "Игрок / анимация / масштаб",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Small,
        };
        list.Controls.Add(head, 0, 0);
        list.SetColumnSpan(head, 3);

        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var cfg = _settings.Layout.Panels[i];

            var check = new CheckBox
            {
                Text = cfg.Name,
                Checked = !cfg.Hidden,
                AutoSize = false,
                Width = 148,
                Height = 26,
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 6, 4, 0),
            };
            check.CheckedChanged += (_, _) =>
            {
                if (_sync) return;
                _settings.Layout.Panels[idx].Hidden = !check.Checked;
                _selected = idx;
                _canvas.Invalidate();
            };
            _showChecks[i] = check;
            list.Controls.Add(check, 0, i + 1);

            var anim = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 104,
                BackColor = Theme.InputBg,
                ForeColor = Theme.Text,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 6, 4, 0),
            };
            anim.Items.AddRange(new object[] { "Fade", "Slide", "Pop" });
            anim.SelectedIndex = Math.Clamp(cfg.Animation, 0, 2);
            anim.SelectedIndexChanged += (_, _) =>
            {
                if (_sync) return;
                _settings.Layout.Panels[idx].Animation = anim.SelectedIndex;
                _canvas.Invalidate();
            };
            _anims[i] = anim;
            list.Controls.Add(anim, 1, i + 1);

            var scale = new NumericUpDown
            {
                Minimum = 50,
                Maximum = 200,
                Increment = 5,
                Width = 74,
                BackColor = Theme.InputBg,
                ForeColor = Theme.Text,
                Value = Math.Clamp((decimal)(cfg.Scale * 100), 50, 200),
                Margin = new Padding(0, 6, 0, 0),
            };
            scale.ValueChanged += (_, _) =>
            {
                if (_sync) return;
                _settings.Layout.Panels[idx].Scale = (float)scale.Value / 100f;
                _canvas.Invalidate();
            };
            _scales[i] = scale;
            list.Controls.Add(scale, 2, i + 1);

            var pos = new Label
            {
                Text = PosText(cfg),
                AutoSize = true,
                ForeColor = Theme.Dim,
                Font = Theme.Small,
                Margin = new Padding(0, 0, 0, 4),
            };
            _posLabels[i] = pos;
            list.Controls.Add(pos, 0, i + 5); // ниже строки игрока
            list.SetColumnSpan(pos, 3);

            // переопределяем индексацию строк: 1 + i*2
        }

        // Перестроим строки по-человечески: строка на игрока + строка позиции.
        list.RowCount = 1 + 4 * 2;
        for (int i = 0; i < 4; i++)
        {
            var check = _showChecks[i];
            var anim = _anims[i];
            var scale = _scales[i];
            var pos = _posLabels[i];
            list.Controls.Remove(check);
            list.Controls.Remove(anim);
            list.Controls.Remove(scale);
            list.Controls.Remove(pos);
            list.Controls.Add(check, 0, 1 + i * 2);
            list.Controls.Add(anim, 1, 1 + i * 2);
            list.Controls.Add(scale, 2, 1 + i * 2);
            list.Controls.Add(pos, 0, 2 + i * 2);
            list.SetColumnSpan(pos, 3);
        }
        return list;
    }

    private static string PosText(PanelConfig cfg) =>
        $"позиция: X {cfg.X * 100:0}% · Y {cfg.Y * 100:0}%";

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
        MaximumSize = new Size(340, 0),
        ForeColor = Theme.Dim,
        Font = Theme.Small,
        Margin = new Padding(0, 2, 0, 4),
    };

    private static Button SmallButton(string text, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            Height = 34,
            AutoSize = false,
            Width = primary ? 150 : 140,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Theme.Accent : Theme.InputBg,
            ForeColor = primary ? Color.White : Theme.Text,
            Margin = new Padding(0, 0, 6, 4),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = primary ? Theme.Accent : Color.FromArgb(70, 70, 90);
        return b;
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

        ReplaceLayout(layout);
        _settings.ActiveLayout = name;
        _canvas.Invalidate();
        UpdateStatus($"Профиль «{name}» загружен.");
    }

    private void ReplaceLayout(LayoutSettings layout)
    {
        _settings.Layout = layout;
        _sync = true;
        for (int i = 0; i < 4; i++)
        {
            var cfg = _settings.Layout.Panels[i];
            _showChecks[i].Text = cfg.Name;
            _showChecks[i].Checked = !cfg.Hidden;
            _anims[i].SelectedIndex = Math.Clamp(cfg.Animation, 0, 2);
            _scales[i].Value = Math.Clamp((decimal)(cfg.Scale * 100), 50, 200);
            _posLabels[i].Text = PosText(cfg);
        }
        _sync = false;
        RestoreZoneFromLayout();
    }

    private void SaveAsProfile()
    {
        string? name = Prompt.Show("Название профиля", "Сохранить раскладку как", _settings.ActiveLayout);
        if (string.IsNullOrWhiteSpace(name))
            return;

        name = name.Trim();
        LayoutProfiles.Save(name, _settings.Layout.Clone());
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
        var res = MessageBox.Show(this, $"Удалить профиль «{name}»?", "Редактор раскладки",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (res != DialogResult.Yes)
            return;
        LayoutProfiles.Delete(name);
        _settings.ActiveLayout = LayoutProfiles.BaseName;
        ReloadProfiles();
        var baseLayout = LayoutProfiles.Load(LayoutProfiles.BaseName);
        if (baseLayout != null)
            ReplaceLayout(baseLayout);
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
        using var ofd = new OpenFileDialog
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
        var wasZone = _zoneMode;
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
            UpdateStatus("Экран снят. Нажмите «Выделить зону» и обведите строки игроков.");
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
            if (wasZone) { /* остаёмся в обычном режиме, чтобы случайно не нарисовать */ }
        }
    }

    private void LoadImageFile(string path)
    {
        try
        {
            using var bmp = new Bitmap(path);
            int w = bmp.Width, h = bmp.Height;
            SetImage(BitsFromBitmap(bmp), w, h);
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

        RestoreZoneFromLayout();
        FitZoom();
        _canvas.Invalidate();
    }

    private void RestoreZoneFromLayout()
    {
        var L = _settings.Layout;
        if (L.CaptWidth > 0.001f && L.CaptHeight > 0.001f && _imgW > 0)
        {
            _captureRect = new Rectangle(
                (int)(L.CaptLeft * _imgW), (int)(L.CaptTop * _imgH),
                Math.Max(1, (int)(L.CaptWidth * _imgW)),
                Math.Max(1, (int)(L.CaptHeight * _imgH)));
        }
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

    private (float W, float H) BasePanelSize()
    {
        if (_captureRect is { } cap && cap.Width > 10 && cap.Height > 10)
            return (cap.Width, cap.Height / Math.Max(1, _settings.Layout.Rows));
        return (_imgW * 0.25f, _imgH * 0.09f);
    }

    private RectangleF PanelRectImage(int i)
    {
        var cfg = _settings.Layout.Panels[i];
        var (bw, bh) = BasePanelSize();
        float w = bw * cfg.Scale;
        float h = bh * cfg.Scale;
        float cx = cfg.X * _imgW;
        float cy = cfg.Y * _imgH;
        return new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
    }

    private RectangleF ToCanvas(RectangleF r) => new(
        _offset.X + r.X * _zoom, _offset.Y + r.Y * _zoom,
        r.Width * _zoom, r.Height * _zoom);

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

        if (_captureRect is { } cr)
        {
            var r = new RectangleF(
                _offset.X + cr.X * _zoom, _offset.Y + cr.Y * _zoom,
                cr.Width * _zoom, cr.Height * _zoom);
            using var pen = new Pen(Theme.Warn, 2f) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            using var brush = new SolidBrush(Color.FromArgb(30, 255, 190, 90));
            g.FillRectangle(brush, r);
            using var font = new Font("Segoe UI", 9f);
            g.DrawString("Зона строк Tab", font, new SolidBrush(Theme.Warn), r.X + 4, Math.Max(0, r.Y - 18));
        }

        for (int i = 0; i < _settings.Layout.Panels.Count; i++)
        {
            var cfg = _settings.Layout.Panels[i];
            var imgRect = PanelRectImage(i);
            var sr = ToCanvas(imgRect);

            if (cfg.Hidden)
            {
                using var penH = new Pen(Color.FromArgb(120, 120, 140), 1f) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(penH, sr.X, sr.Y, sr.Width, sr.Height);
                using var fontH = new Font("Segoe UI", 8.5f);
                g.DrawString($"{cfg.Name} · скрыт", fontH,
                    new SolidBrush(Color.FromArgb(150, 150, 170)), sr.X + 4, sr.Y + 2);
                continue;
            }

            // Превью кропа строки игрока.
            if (_captureRect is { } cap && cap.Width > 10 && cap.Height > 10 && i < _settings.Layout.Rows)
            {
                int step = Math.Max(1, cap.Height / Math.Max(1, _settings.Layout.Rows));
                var srcRow = new Rectangle(cap.X, cap.Y + i * step, cap.Width, step);
                srcRow.Intersect(new Rectangle(0, 0, _imgW, _imgH));
                if (srcRow.Width > 2 && srcRow.Height > 2)
                {
                    using var clipped = new Bitmap(srcRow.Width, srcRow.Height,
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (var gc = Graphics.FromImage(clipped))
                        gc.DrawImage(_image, new Rectangle(0, 0, srcRow.Width, srcRow.Height),
                            srcRow, GraphicsUnit.Pixel);
                    g.DrawImage(clipped, sr);
                }
            }
            else
            {
                using var brush = new SolidBrush(Color.FromArgb(120, 60, 60, 90));
                g.FillRectangle(brush, sr);
            }

            bool sel = i == _selected;
            using var pen = new Pen(sel ? Theme.Ok : Theme.Accent, sel ? 2f : 1.5f);
            g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
            if (sel)
            {
                var h = HandleRect(sr);
                using var brushHandle = new SolidBrush(Theme.Ok);
                g.FillRectangle(brushHandle, h);
            }

            using var font = new Font("Segoe UI", 8.5f);
            g.DrawString($"{cfg.Name} · {AnimName(cfg.Animation)}",
                font, Brushes.White, sr.X + 4, sr.Y + 2);
        }
    }

    private static string AnimName(int a) => a switch
    {
        1 => "Slide", 2 => "Pop", _ => "Fade",
    };

    // ------------------------------------------------------------------ мышь

    private void ToggleZoneMode()
    {
        _zoneMode = !_zoneMode;
        _btnZone.BackColor = _zoneMode ? Theme.Warn : Theme.InputBg;
        _btnZone.ForeColor = _zoneMode ? Color.Black : Theme.Text;
        _btnZone.Text = _zoneMode ? "Обведите зону… (Esc)" : "Выделить зону";
        _canvas.Cursor = _zoneMode ? Cursors.Cross : Cursors.Default;
        UpdateStatus(_zoneMode
            ? "Режим зоны: зажмите и растяните рамку вокруг строк игроков."
            : "Обычный режим: тяните панель, угол — масштаб.");
    }

    private void CancelZoneMode(bool silent = false)
    {
        if (!_zoneMode)
            return;
        _zoneMode = false;
        _drawingZone = false;
        _btnZone.BackColor = Theme.InputBg;
        _btnZone.ForeColor = Theme.Text;
        _btnZone.Text = "Выделить зону";
        _canvas.Cursor = Cursors.Default;
        if (!silent)
            UpdateStatus("Режим зоны отменён.");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _zoneMode)
        {
            CancelZoneMode();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (_image == null || e.Button != MouseButtons.Left)
            return;

        if (_zoneMode)
        {
            _drawingZone = true;
            var p = ToImage(e.Location);
            _captureRect = new Rectangle((int)p.X, (int)p.Y, 1, 1);
            return;
        }

        // Выбор панели / маркер масштаба / перемещение.
        for (int i = 0; i < _settings.Layout.Panels.Count; i++)
        {
            var cfg = _settings.Layout.Panels[i];
            if (cfg.Hidden)
                continue;
            var sr = ToCanvas(PanelRectImage(i));
            var handle = HandleRect(sr);

            if (i == _selected && handle.Contains(e.Location))
            {
                _dragMode = 2;
                _dragStart = e.Location;
                _dragScaleStart = cfg.Scale;
                return;
            }
            if (sr.Contains(e.Location))
            {
                _selected = i;
                _dragMode = 1;
                _dragStart = e.Location;
                _dragPanelStart = new PointF(cfg.X, cfg.Y);
                _canvas.Cursor = Cursors.SizeAll;
                _canvas.Invalidate();
                return;
            }
        }

        _selected = -1;
        _canvas.Invalidate();
    }

    private void CanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (_image == null)
            return;

        if (_drawingZone && _captureRect is { } cr)
        {
            var p = ToImage(e.Location);
            int x = Math.Min(cr.X, (int)p.X);
            int y = Math.Min(cr.Y, (int)p.Y);
            _captureRect = new Rectangle(x, y,
                Math.Abs(cr.X - (int)p.X), Math.Abs(cr.Y - (int)p.Y));
            _canvas.Invalidate();
            return;
        }

        if (_dragMode == 1 && _selected >= 0)
        {
            var cfg = _settings.Layout.Panels[_selected];
            var start = ToImage(_dragStart);
            var cur = ToImage(e.Location);
            cfg.X = Math.Clamp(_dragPanelStart.X + (cur.X - start.X) / _imgW, 0f, 1f);
            cfg.Y = Math.Clamp(_dragPanelStart.Y + (cur.Y - start.Y) / _imgH, 0f, 1f);
            _posLabels[_selected].Text = PosText(cfg);
            _canvas.Invalidate();
            return;
        }

        if (_dragMode == 2 && _selected >= 0)
        {
            var cfg = _settings.Layout.Panels[_selected];
            var (bw, _) = BasePanelSize();
            float cur = ToImage(e.Location).X - (cfg.X * _imgW - bw * _dragScaleStart / 2f);
            float scale = Math.Clamp(cur / Math.Max(1f, bw), 0.5f, 2f);
            cfg.Scale = scale;
            _sync = true;
            _scales[_selected].Value = Math.Clamp((decimal)(scale * 100), 50, 200);
            _sync = false;
            _canvas.Invalidate();
            return;
        }

        // Курсор по контексту.
        if (_zoneMode)
        {
            _canvas.Cursor = Cursors.Cross;
            return;
        }

        Cursor want = Cursors.Default;
        for (int i = 0; i < _settings.Layout.Panels.Count; i++)
        {
            if (_settings.Layout.Panels[i].Hidden)
                continue;
            var sr = ToCanvas(PanelRectImage(i));
            if (i == _selected && HandleRect(sr).Contains(e.Location))
            {
                want = Cursors.SizeNWSE;
                break;
            }
            if (sr.Contains(e.Location))
            {
                want = Cursors.SizeAll;
                break;
            }
        }
        if (_canvas.Cursor != want)
            _canvas.Cursor = want;
    }

    private void CanvasMouseUp(object? sender, MouseEventArgs e)
    {
        if (_drawingZone)
        {
            _drawingZone = false;
            if (_captureRect is { } cr && cr.Width > 10 && cr.Height > 10)
            {
                CancelZoneMode(silent: true);
                UpdateStatus("Зона захвата задана. Проверьте панели и сохраните.");
            }
            else
            {
                _captureRect = null;
                UpdateStatus("Слишком маленькая зона — обведите ещё раз.");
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
        if (_captureRect is not { } cr || cr.Width < 10 || cr.Height < 10)
        {
            MessageBox.Show(this, "Сначала задайте зону: «Выделить зону» и обведите строки игроков.",
                "Редактор раскладки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var L = _settings.Layout;
        L.CaptLeft = (float)cr.X / _imgW;
        L.CaptTop = (float)cr.Y / _imgH;
        L.CaptWidth = (float)cr.Width / _imgW;
        L.CaptHeight = (float)cr.Height / _imgH;
        L.Rows = 4;

        float step = L.CaptHeight / L.Rows;
        L.RowStepFrac = step;
        L.RowHeightFrac = step * 0.89f;
        L.Normalize();

        // Сохраняем в активный профиль и в конфиг приложения.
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

            var label = new Label
            {
                Text = caption,
                AutoSize = true,
                Left = 16,
                Top = 14,
                ForeColor = Theme.Text,
            };

            var box = new TextBox
            {
                Left = 16,
                Top = 42,
                Width = 388,
                Text = initial,
                BackColor = Theme.InputBg,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
            };

            var ok = new Button
            {
                Text = "Сохранить",
                DialogResult = DialogResult.OK,
                Left = 200,
                Top = 84,
                Width = 120,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
            };
            ok.FlatAppearance.BorderColor = Theme.Accent;

            var cancel = new Button
            {
                Text = "Отмена",
                DialogResult = DialogResult.Cancel,
                Left = 330,
                Top = 84,
                Width = 74,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.InputBg,
                ForeColor = Theme.Text,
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