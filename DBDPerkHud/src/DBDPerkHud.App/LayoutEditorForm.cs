using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Редактор раскладки. Слева — снимок экрана/PNG, справа — панель настроек.
/// 1) Обведите мышью 4 строки Tab (зона захвата).
/// 2) Расставьте панели игроков 2–4, выберите анимацию и масштаб.
/// Снимок и зона сохраняются, при следующем открытии восстанавливаются.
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
        public static readonly Color InputBg = Color.FromArgb(46, 46, 60);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 9f);
        public static readonly Font Section = new("Segoe UI Semibold", 10.5f);
    }

    /// <summary>Где храним копию исходного снимка для повторного открытия.</summary>
    private static string SourcePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DBDPerkHud", "layout_source.png");

    private readonly AppSettings _settings;
    private readonly Action _apply;

    private Bitmap? _image;
    private float _zoom = 1f;
    private int _imgW, _imgH;

    private Rectangle? _captureRect;
    private bool _drawingCapture;

    private readonly List<PanelConfig> _panels = new();
    private int _dragPanel = -1;
    private Point _dragStart;
    private PointF _dragPanelStart;

    private readonly PictureBox _canvas = new();
    private readonly NumericUpDown _numRows = new();
    private readonly ComboBox _panelCombo = new();
    private readonly ComboBox _animCombo = new();
    private readonly ComboBox _slideCombo = new();
    private readonly NumericUpDown _scaleBox = new();
    private readonly Label _status = new();

    public LayoutEditorForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;

        Text = "Редактор раскладки";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1240, 800);
        MinimumSize = new Size(1000, 640);

        foreach (var p in settings.Layout.Panels)
            _panels.Add(new PanelConfig
            {
                X = p.X, Y = p.Y, Scale = p.Scale,
                Animation = p.Animation, SlideFrom = p.SlideFrom,
            });
        _numRows.Value = Math.Clamp(settings.Layout.Rows, 1, 8);

        Build();
        LoadInitialImage();
    }

    private void Build()
    {
        var side = new Panel
        {
            Dock = DockStyle.Right,
            Width = 330,
            BackColor = Theme.Bg,
            Padding = new Padding(14, 12, 14, 12),
            AutoScroll = true,
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Theme.Bg,
        };

        stack.Controls.Add(SectionLabel("Источник"));
        var srcRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        var btnCapture = SmallButton("Снять экран");
        btnCapture.Click += (_, _) => CaptureScreen();
        var btnOpen = SmallButton("Открыть PNG…");
        btnOpen.Click += (_, _) => OpenPng();
        srcRow.Controls.Add(btnCapture);
        srcRow.Controls.Add(btnOpen);
        stack.Controls.Add(srcRow);

        stack.Controls.Add(SectionLabel("Зона scoreboard"));
        var rowsRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        rowsRow.Controls.Add(new Label
        {
            Text = "Строк в Tab:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(0, 8, 6, 0),
        });
        _numRows.Width = 70;
        _numRows.Minimum = 1;
        _numRows.Maximum = 8;
        _numRows.BackColor = Theme.InputBg;
        _numRows.ForeColor = Theme.Text;
        rowsRow.Controls.Add(_numRows);
        stack.Controls.Add(rowsRow);

        stack.Controls.Add(Hint("Обведите мышью прямоугольник вокруг всех строк Tab. Зона запомнится."));
        var resetBtn = SmallButton("Сбросить зону");
        resetBtn.Click += (_, _) => { _captureRect = null; _canvas.Invalidate(); };
        stack.Controls.Add(resetBtn);

        stack.Controls.Add(SectionLabel("Панели игроков 2–4"));
        _panelCombo.Items.AddRange(new object[] { "Игрок 2", "Игрок 3", "Игрок 4" });
        _panelCombo.SelectedIndex = 0;
        _panelCombo.Width = 150;
        _panelCombo.BackColor = Theme.InputBg;
        _panelCombo.ForeColor = Theme.Text;
        _panelCombo.FlatStyle = FlatStyle.Flat;
        stack.Controls.Add(FieldRow("Панель:", _panelCombo));

        _animCombo.Items.AddRange(new object[] { "Fade", "Slide", "Pop" });
        _animCombo.Width = 150;
        _animCombo.BackColor = Theme.InputBg;
        _animCombo.ForeColor = Theme.Text;
        _animCombo.FlatStyle = FlatStyle.Flat;
        stack.Controls.Add(FieldRow("Анимация:", _animCombo));

        _slideCombo.Items.AddRange(new object[] { "сверху", "снизу", "слева", "справа" });
        _slideCombo.Width = 150;
        _slideCombo.BackColor = Theme.InputBg;
        _slideCombo.ForeColor = Theme.Text;
        _slideCombo.FlatStyle = FlatStyle.Flat;
        stack.Controls.Add(FieldRow("Slide из:", _slideCombo));

        _scaleBox.Minimum = 50;
        _scaleBox.Maximum = 200;
        _scaleBox.Increment = 5;
        _scaleBox.Value = 100;
        _scaleBox.Width = 80;
        _scaleBox.BackColor = Theme.InputBg;
        _scaleBox.ForeColor = Theme.Text;
        stack.Controls.Add(FieldRow("Масштаб, %:", _scaleBox));

        stack.Controls.Add(Hint("Перетаскивайте панели мышью по снимку — так задаётся позиция на экране."));

        _status.ForeColor = Theme.Dim;
        _status.Font = Theme.Small;
        _status.AutoSize = true;
        _status.MaximumSize = new Size(290, 0);
        stack.Controls.Add(_status);

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
        var save = SmallButton("Сохранить", primary: true);
        save.Click += (_, _) => SaveAndClose();
        var cancel = SmallButton("Отмена");
        cancel.Click += (_, _) => Close();
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        stack.Controls.Add(buttons);

        side.Controls.Add(stack);

        _canvas.Dock = DockStyle.Fill;
        _canvas.BackColor = Color.FromArgb(12, 12, 18);
        _canvas.SizeMode = PictureBoxSizeMode.Normal;
        _canvas.Paint += CanvasPaint;
        _canvas.MouseDown += CanvasMouseDown;
        _canvas.MouseMove += CanvasMouseMove;
        _canvas.MouseUp += CanvasMouseUp;

        Controls.Add(_canvas);
        Controls.Add(side);

        _panelCombo.SelectedIndexChanged += (_, _) => RefreshPanelFields();
        _animCombo.SelectedIndexChanged += (_, _) =>
        {
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count && _animCombo.SelectedIndex >= 0)
            {
                _panels[idx].Animation = _animCombo.SelectedIndex;
                _canvas.Invalidate();
            }
        };
        _slideCombo.SelectedIndexChanged += (_, _) =>
        {
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count)
            {
                _panels[idx].SlideFrom = _slideCombo.SelectedIndex switch
                {
                    1 => "bottom", 2 => "left", 3 => "right", _ => "top",
                };
            }
        };
        _scaleBox.ValueChanged += (_, _) =>
        {
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count)
            {
                _panels[idx].Scale = (float)_scaleBox.Value / 100f;
                _canvas.Invalidate();
            }
        };
        RefreshPanelFields();
    }

    private static Label SectionLabel(string text) => new()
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
        MaximumSize = new Size(290, 0),
        ForeColor = Theme.Dim,
        Font = Theme.Small,
        Margin = new Padding(0, 2, 0, 6),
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
            AutoSize = false,
            Height = 34,
            Width = primary ? 140 : 130,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Theme.Accent : Theme.InputBg,
            ForeColor = primary ? Color.White : Theme.Text,
            Margin = new Padding(0, 0, 8, 6),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = primary ? Theme.Accent : Color.FromArgb(70, 70, 90);
        return b;
    }

    private void LoadInitialImage()
    {
        if (File.Exists(SourcePath))
        {
            LoadImagePath(SourcePath, saveAsSource: false);
            _status.Text = "Загружен сохранённый снимок.";
            return;
        }
        if (!string.IsNullOrEmpty(_settings.LastLayoutPng) && File.Exists(_settings.LastLayoutPng))
        {
            LoadImagePath(_settings.LastLayoutPng, saveAsSource: true);
            _status.Text = "Загружен последний PNG.";
            return;
        }
        // Ничего не сохранено — показываем пустое поле без «сюрпризов» со скриншотом.
        _status.Text = "Нет снимка: нажмите «Снять экран» или «Открыть PNG…».";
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

        LoadImagePath(ofd.FileName, saveAsSource: true);
        _settings.LastLayoutPng = ofd.FileName;
        _settings.Save();
        _status.Text = "Снимок загружен.";
    }

    private void CaptureScreen()
    {
        // Прячем редактор, чтобы он не попал в кадр.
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
            _status.Text = "Экран снят. Обведите зону Tab.";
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

    private void LoadImagePath(string path, bool saveAsSource)
    {
        try
        {
            using var bmp = new Bitmap(path);
            int w = bmp.Width, h = bmp.Height;
            SetImage(BitsFromBitmap(bmp), w, h);
            if (saveAsSource)
                SaveSourceCopy();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось открыть файл: " + ex.Message, "Редактор раскладки",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Сохраняет текущий снимок в AppData, чтобы открывать редактор без выбора файла.</summary>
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

        // Восстанавливаем сохранённую зону захвата из конфига (в долях → в пикселях).
        var s = _settings.Layout;
        if (s.CaptWidth > 0.001f && s.CaptHeight > 0.001f)
        {
            _captureRect = new Rectangle(
                (int)(s.CaptLeft * w), (int)(s.CaptTop * h),
                Math.Max(1, (int)(s.CaptWidth * w)), Math.Max(1, (int)(s.CaptHeight * h)));
        }

        FitZoom();
        _canvas.Invalidate();
    }

    private void FitZoom()
    {
        if (_image == null || _canvas.ClientSize.Width <= 0 || _canvas.ClientSize.Height <= 0)
            return;
        float zw = (float)_canvas.ClientSize.Width / _imgW;
        float zh = (float)_canvas.ClientSize.Height / _imgH;
        _zoom = Math.Max(0.05f, Math.Min(zw, zh));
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

    private PointF ToImage(Point p) => new(p.X / _zoom, p.Y / _zoom);

    private void CanvasPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.FromArgb(12, 12, 18));

        if (_image == null)
        {
            using var f = new Font("Segoe UI", 12f);
            g.DrawString("Нажмите «Снять экран» или «Открыть PNG…»",
                f, new SolidBrush(Theme.Dim), 30, 30);
            return;
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(_image, 0, 0, (int)(_imgW * _zoom), (int)(_imgH * _zoom));

        if (_captureRect is { } cr)
        {
            var r = new Rectangle(
                (int)(cr.X * _zoom), (int)(cr.Y * _zoom),
                (int)(cr.Width * _zoom), (int)(cr.Height * _zoom));
            using var pen = new Pen(Theme.Accent, 2f);
            g.DrawRectangle(pen, r);
            using var brush = new SolidBrush(Color.FromArgb(40, 110, 145, 255));
            g.FillRectangle(brush, r);
            using var font = new Font("Segoe UI", 9f);
            g.DrawString("Зона захвата", font, Brushes.White, r.X + 4, Math.Max(0, r.Y - 18));
        }

        for (int i = 0; i < _panels.Count; i++)
        {
            var p = _panels[i];
            float w = _imgW * 0.25f * p.Scale;
            float h = _imgH * 0.09f * p.Scale;
            float x = p.X * _imgW - w / 2f;
            float y = p.Y * _imgH - h / 2f;
            var sr = new RectangleF(x * _zoom, y * _zoom, w * _zoom, h * _zoom);

            bool hasCrop = _captureRect is { } cap && cap.Width > 10 && cap.Height > 10
                           && i + 1 < Math.Max(2, (int)_numRows.Value);
            if (hasCrop)
            {
                var cap2 = _captureRect!.Value;
                int step = cap2.Height / Math.Max(1, (int)_numRows.Value);
                var srcRow = new Rectangle(cap2.X, cap2.Y + (i + 1) * step, cap2.Width, step);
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

            using var pen2 = new Pen(i == _dragPanel ? Theme.Ok : Theme.Accent, 2f);
            g.DrawRectangle(pen2, sr.X, sr.Y, sr.Width, sr.Height);
            g.DrawString($"Игрок {i + 2} · {AnimationName(p.Animation)}",
                new Font("Segoe UI", 9f), Brushes.White, sr.X + 4, sr.Y + 2);
        }
    }

    private static string AnimationName(int anim) => anim switch
    {
        1 => "Slide", 2 => "Pop", _ => "Fade",
    };

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (_image == null)
            return;
        var imgPt = ToImage(e.Location);

        for (int i = 0; i < _panels.Count; i++)
        {
            var p = _panels[i];
            float w = _imgW * 0.25f * p.Scale;
            float h = _imgH * 0.09f * p.Scale;
            float x = p.X * _imgW - w / 2f;
            float y = p.Y * _imgH - h / 2f;
            if (imgPt.X >= x && imgPt.X <= x + w && imgPt.Y >= y && imgPt.Y <= y + h)
            {
                _dragPanel = i;
                _panelCombo.SelectedIndex = i;
                _dragStart = e.Location;
                _dragPanelStart = new PointF(p.X, p.Y);
                _canvas.Cursor = Cursors.SizeAll;
                return;
            }
        }

        _drawingCapture = true;
        _captureRect = new Rectangle((int)imgPt.X, (int)imgPt.Y, 1, 1);
    }

    private void CanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (_image == null)
            return;

        if (_dragPanel >= 0 && _dragPanel < _panels.Count)
        {
            var p = _panels[_dragPanel];
            var start = ToImage(_dragStart);
            var cur = ToImage(e.Location);
            p.X = Math.Clamp(_dragPanelStart.X + (cur.X - start.X) / _imgW, 0f, 1f);
            p.Y = Math.Clamp(_dragPanelStart.Y + (cur.Y - start.Y) / _imgH, 0f, 1f);
            _canvas.Invalidate();
            return;
        }

        if (_drawingCapture && _captureRect is { } cr)
        {
            var cur = ToImage(e.Location);
            int x = Math.Min(cr.X, (int)cur.X);
            int y = Math.Min(cr.Y, (int)cur.Y);
            _captureRect = new Rectangle(x, y,
                Math.Abs(cr.X - (int)cur.X), Math.Abs(cr.Y - (int)cur.Y));
            _canvas.Invalidate();
        }
    }

    private void CanvasMouseUp(object? sender, MouseEventArgs e)
    {
        _dragPanel = -1;
        _drawingCapture = false;
        _canvas.Cursor = Cursors.Default;
    }

    private void RefreshPanelFields()
    {
        int idx = _panelCombo.SelectedIndex;
        if (idx < 0 || idx >= _panels.Count)
            return;
        _animCombo.SelectedIndex = _panels[idx].Animation is >= 0 and <= 2 ? _panels[idx].Animation : 0;
        _slideCombo.SelectedIndex = _panels[idx].SlideFrom switch
        {
            "bottom" => 1, "left" => 2, "right" => 3, _ => 0,
        };
        _scaleBox.Value = Math.Clamp((decimal)(_panels[idx].Scale * 100), 50, 200);
    }

    private void SaveAndClose()
    {
        if (_captureRect is not { } cr || cr.Width < 10 || cr.Height < 10)
        {
            MessageBox.Show(this, "Сначала обведите мышью зону строк Tab.", "Редактор раскладки",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var L = _settings.Layout;
        L.CaptLeft = (float)cr.X / _imgW;
        L.CaptTop = (float)cr.Y / _imgH;
        L.CaptWidth = (float)cr.Width / _imgW;
        L.CaptHeight = (float)cr.Height / _imgH;
        L.Rows = (int)_numRows.Value;

        int rows = Math.Max(1, L.Rows);
        float step = L.CaptHeight / rows;
        L.RowStepFrac = step;
        L.RowHeightFrac = step * 0.89f;

        L.Panels.Clear();
        foreach (var p in _panels)
            L.Panels.Add(p);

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
}