using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DBDPerkHud.App;

/// <summary>
/// Редактор раскладки: загружает изображение экрана (скриншот с открытым Tab или PNG-файл),
/// позволяет растянуть прямоугольник на зону 4 строк scoreboard, расставить 3 панели
/// (игроки 2..4), выбрать тип анимации и сохранить в настройки.
/// </summary>
public sealed class LayoutEditorForm : Form
{
    private sealed class Theme
    {
        public static readonly Color Bg = Color.FromArgb(23, 23, 31);
        public static readonly Color Card = Color.FromArgb(31, 31, 43);
        public static readonly Color CardBorder = Color.FromArgb(48, 48, 66);
        public static readonly Color Text = Color.FromArgb(236, 236, 244);
        public static readonly Color Dim = Color.FromArgb(148, 148, 168);
        public static readonly Color Accent = Color.FromArgb(108, 140, 255);
        public static readonly Color Danger = Color.FromArgb(255, 96, 96);
        public static readonly Color Ok = Color.FromArgb(96, 220, 148);
        public static readonly Font Font = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 9f);
    }

    private readonly AppSettings _settings;
    private readonly Action _apply;

    // Текущее изображение для редактирования.
    private Bitmap? _image;
    private float _zoom = 1f;
    private int _imgW, _imgH;

    // Регион захвата (в пикселях изображения).
    private Rectangle? _captureRect;
    private bool _drawingCapture;

    // Позиции панелей (в долях изображения = долях экрана).
    private readonly List<PanelConfig> _panels = new();
    private int _dragPanel = -1;
    private Point _dragStart;
    private PointF _dragPanelStart;

    private readonly PictureBox _canvas = new();
    private readonly ComboBox _sourceCombo = new();
    private readonly ComboBox _panelCombo = new();
    private readonly ComboBox _animCombo = new();
    private readonly ComboBox _slideCombo = new();
    private readonly Button _btnLoad = new();
    private readonly Button _btnCapture = new();
    private readonly Button _btnSave = new();
    private readonly Button _btnCancel = new();
    private readonly Label _hint = new();
    private readonly NumericUpDown _numRows = new();

    public LayoutEditorForm(AppSettings settings, Action apply)
    {
        _settings = settings;
        _apply = apply;

        Text = "Редактор раскладки";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1100, 760);
        MinimumSize = new Size(900, 600);

        _panels.Clear();
        foreach (var p in settings.Layout.Panels)
            _panels.Add(new PanelConfig
            {
                X = p.X,
                Y = p.Y,
                Scale = p.Scale,
                Animation = p.Animation,
                SlideFrom = p.SlideFrom,
            });
        _numRows.Value = Math.Clamp(settings.Layout.Rows, 1, 8);

        // Восстанавливаем сохранённый регион захвата (в долях → в пикселях после загрузки изображения).
        _savedCapture = new RectangleF(settings.Layout.CaptLeft, settings.Layout.CaptTop,
            settings.Layout.CaptWidth, settings.Layout.CaptHeight);

        Build();
        if (!string.IsNullOrEmpty(settings.LastLayoutPng) && File.Exists(settings.LastLayoutPng))
            LoadPngPath(settings.LastLayoutPng);
        else
            LoadScreenImage();
    }

    /// <summary>Сохранённый регион захвата в долях экрана (для восстановления после загрузки картинки).</summary>
    private readonly RectangleF _savedCapture;

    private void Build()
    {
        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(12, 10, 12, 6),
            BackColor = Theme.Bg,
        };

        _sourceCombo.Items.AddRange(new object[] { "Экран (захват)", "Файл PNG" });
        _sourceCombo.SelectedIndex = 0;
        _sourceCombo.Width = 150;
        _sourceCombo.BackColor = Theme.Card;
        _sourceCombo.ForeColor = Theme.Text;
        _sourceCombo.FlatStyle = FlatStyle.Flat;
        _sourceCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_sourceCombo.SelectedIndex == 0)
            {
                _btnLoad.Visible = false;
                _btnCapture.Visible = true;
            }
            else
            {
                _btnLoad.Visible = true;
                _btnCapture.Visible = false;
            }
        };

        _btnCapture.Text = "Снять экран";
        _btnCapture.Click += (_, _) => LoadScreenImage();
        _btnLoad.Text = "Открыть PNG…";
        _btnLoad.Visible = false;
        _btnLoad.Click += (_, _) => LoadPng();

        top.Controls.Add(new Label
        {
            Text = "Источник:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(0, 8, 6, 0),
        });
        top.Controls.Add(_sourceCombo);
        top.Controls.Add(_btnCapture);
        top.Controls.Add(_btnLoad);

        top.Controls.Add(new Label
        {
            Text = "Строк Tab:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(16, 8, 6, 0),
        });
        _numRows.Width = 60;
        _numRows.Minimum = 1;
        _numRows.Maximum = 8;
        _numRows.BackColor = Theme.Card;
        _numRows.ForeColor = Theme.Text;
        top.Controls.Add(_numRows);

        // Выбор активной панели и её анимации.
        top.Controls.Add(new Label
        {
            Text = "Панель:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(16, 8, 6, 0),
        });
        _panelCombo.Items.AddRange(new object[] { "Игрок 2", "Игрок 3", "Игрок 4" });
        _panelCombo.SelectedIndex = 0;
        _panelCombo.Width = 90;
        _panelCombo.BackColor = Theme.Card;
        _panelCombo.ForeColor = Theme.Text;
        _panelCombo.FlatStyle = FlatStyle.Flat;
        _panelCombo.SelectedIndexChanged += (_, _) => RefreshAnimCombo();
        top.Controls.Add(_panelCombo);

        top.Controls.Add(new Label
        {
            Text = "Анимация:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(12, 8, 6, 0),
        });
        _animCombo.Items.AddRange(new object[] { "Fade", "Slide", "Pop" });
        _animCombo.Width = 90;
        _animCombo.BackColor = Theme.Card;
        _animCombo.ForeColor = Theme.Text;
        _animCombo.FlatStyle = FlatStyle.Flat;
        _animCombo.SelectedIndexChanged += (_, _) =>
        {
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count && _animCombo.SelectedIndex >= 0)
            {
                _panels[idx].Animation = _animCombo.SelectedIndex;
                _canvas.Invalidate();
            }
        };
        top.Controls.Add(_animCombo);
        RefreshAnimCombo();

        // Направление Slide (только для анимации Slide).
        top.Controls.Add(new Label
        {
            Text = "Slide из:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(12, 8, 6, 0),
        });
        _slideCombo.Items.AddRange(new object[] { "сверху", "снизу", "слева", "справа" });
        _slideCombo.Width = 100;
        _slideCombo.BackColor = Theme.Card;
        _slideCombo.ForeColor = Theme.Text;
        _slideCombo.FlatStyle = FlatStyle.Flat;
        _slideCombo.SelectedIndexChanged += (_, _) =>
        {
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count)
            {
                _panels[idx].SlideFrom = _slideCombo.SelectedIndex switch
                {
                    1 => "bottom",
                    2 => "left",
                    3 => "right",
                    _ => "top",
                };
                _canvas.Invalidate();
            }
        };
        top.Controls.Add(_slideCombo);

        // Масштаб выбранной панели.
        top.Controls.Add(new Label
        {
            Text = "Масштаб:",
            AutoSize = true,
            ForeColor = Theme.Dim,
            Margin = new Padding(12, 8, 6, 0),
        });
        var scaleBox = new NumericUpDown
        {
            Width = 70,
            Minimum = 50,
            Maximum = 200,
            Increment = 5,
            Value = 100,
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
        };
        scaleBox.ValueChanged += (_, _) =>
        {
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count)
            {
                _panels[idx].Scale = (float)scaleBox.Value / 100f;
                _canvas.Invalidate();
            }
        };
        top.Controls.Add(scaleBox);

        // При смене панели обновляем комбобокс анимации, масштаб и направление Slide.
        var refreshPanel = () =>
        {
            RefreshAnimCombo();
            int idx = _panelCombo.SelectedIndex;
            if (idx >= 0 && idx < _panels.Count)
            {
                scaleBox.Value = Math.Clamp((decimal)(_panels[idx].Scale * 100), 50, 200);
                _slideCombo.SelectedIndex = _panels[idx].SlideFrom switch
                {
                    "bottom" => 1,
                    "left" => 2,
                    "right" => 3,
                    _ => 0,
                };
            }
        };
        _panelCombo.SelectedIndexChanged += (_, _) => refreshPanel();

        var hintPanel = new Panel { Dock = DockStyle.Bottom, Height = 84, BackColor = Theme.Bg };
        _hint.Text =
            "1) Растяните мышью прямоугольник вокруг 4 строк scoreboard (Таб).\n" +
            "2) Кликните левой кнопкой по панели игрока 2/3/4 и перетащите — так задаётся позиция на экране.\n" +
            "3) Для каждой панели выберите анимацию слева; масштаб и положение сохраняются автоматически.";
        _hint.Dock = DockStyle.Fill;
        _hint.ForeColor = Theme.Dim;
        _hint.Font = Theme.Small;
        _hint.Padding = new Padding(14, 8, 14, 6);
        hintPanel.Controls.Add(_hint);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Theme.Bg };
        _btnSave.Text = "Сохранить";
        _btnSave.BackColor = Theme.Accent;
        _btnSave.ForeColor = Color.White;
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.Height = 38;
        _btnSave.Width = 140;
        _btnSave.Click += (_, _) => SaveAndClose();
        _btnCancel.Text = "Отмена";
        _btnCancel.BackColor = Theme.Card;
        _btnCancel.ForeColor = Theme.Text;
        _btnCancel.FlatStyle = FlatStyle.Flat;
        _btnCancel.Height = 38;
        _btnCancel.Width = 120;
        _btnCancel.Click += (_, _) => Close();

        var footerFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Bg,
            Padding = new Padding(0, 10, 14, 0),
        };
        footerFlow.Controls.Add(_btnCancel);
        footerFlow.Controls.Add(_btnSave);
        bottom.Controls.Add(footerFlow);

        _canvas.Dock = DockStyle.Fill;
        _canvas.BackColor = Color.FromArgb(10, 10, 16);
        _canvas.SizeMode = PictureBoxSizeMode.Normal;
        _canvas.Paint += CanvasPaint;
        _canvas.MouseDown += CanvasMouseDown;
        _canvas.MouseMove += CanvasMouseMove;
        _canvas.MouseUp += CanvasMouseUp;

        Controls.Add(_canvas);
        Controls.Add(hintPanel);
        Controls.Add(bottom);
        Controls.Add(top);
    }

    private void LoadScreenImage()
    {
        try
        {
            int w = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            using var cap = new Core.Capture.ScreenCapture(0, 0, w, h, "DISPLAY");
            var frame = cap.Grab();
            if (frame == null)
            {
                MessageBox.Show(this, "Не удалось снять экран.", "Редактор раскладки",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetImage(frame, w, h);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Ошибка захвата: " + ex.Message, "Редактор раскладки",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void LoadPng()
    {
        var ofd = new OpenFileDialog
        {
            Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg|Все файлы|*.*",
            Title = "Открыть скриншот с открытым Tab",
            InitialDirectory = Path.GetDirectoryName(_settings.LastLayoutPng) ?? ""
        };
        try
        {
            if (!string.IsNullOrEmpty(_settings.LastLayoutPng) && File.Exists(_settings.LastLayoutPng))
                ofd.FileName = _settings.LastLayoutPng;
        }
        catch (Exception)
        {
            // не критично
        }
        if (ofd.ShowDialog(this) != DialogResult.OK)
            return;
        LoadPngPath(ofd.FileName);
    }

    private void LoadPngPath(string path)
    {
        try
        {
            using var bmp = new Bitmap(path);
            int w = bmp.Width, h = bmp.Height;
            byte[] f = BitsFromBitmap(bmp);
            SetImage(f, w, h);

            // Запоминаем путь, чтобы при следующем открытии редактора не выбирать заново.
            _settings.LastLayoutPng = path;
            _settings.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось открыть файл: " + ex.Message, "Редактор раскладки",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

        // Если есть сохранённый регион — восстанавливаем его в пикселях (в долях → px).
        if (_savedCapture.Width > 0.001f && _savedCapture.Height > 0.001f)
        {
            var rx = (int)(_savedCapture.X * w);
            var ry = (int)(_savedCapture.Y * h);
            var rw = Math.Max(1, (int)(_savedCapture.Width * w));
            var rh = Math.Max(1, (int)(_savedCapture.Height * h));
            _captureRect = new Rectangle(rx, ry, rw, rh);
        }

        // Подгоняем zoom под размер PictureBox.
        FitZoom();
        _canvas.Invalidate();
    }

    private void FitZoom()
    {
        if (_image == null || _canvas.ClientSize.Width <= 0 || _canvas.ClientSize.Height <= 0)
            return;
        float zw = (float)_canvas.ClientSize.Width / _imgW;
        float zh = (float)_canvas.ClientSize.Height / _imgH;
        _zoom = Math.Min(zw, zh);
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
    private PointF ToScreen(PointF p) => new(p.X * _zoom, p.Y * _zoom);

    private void CanvasPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.FromArgb(10, 10, 16));
        if (_image == null)
            return;

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(_image, 0, 0, (int)(_imgW * _zoom), (int)(_imgH * _zoom));

        // Регион захвата.
        if (_captureRect is { } cr)
        {
            var r = ToScreenRect(cr);
            using var pen = new Pen(Theme.Accent, 2f);
            g.DrawRectangle(pen, r);
            using var brush = new SolidBrush(Color.FromArgb(40, 108, 140, 255));
            g.FillRectangle(brush, r);
            using var font = new Font("Segoe UI", 9f);
            g.DrawString("Регион захвата (4 строки)", font, Brushes.White, r.X + 4, r.Y - 20);
        }

        // Панели игроков 2/3/4.
        for (int i = 0; i < _panels.Count; i++)
        {
            var p = _panels[i];
            float w = _imgW * 0.25f * p.Scale;   // грубая ширина превью
            float h = _imgH * 0.09f * p.Scale;
            float x = p.X * _imgW - w / 2f;
            float y = p.Y * _imgH - h / 2f;

            var sr = new RectangleF(x * _zoom, y * _zoom, w * _zoom, h * _zoom);

            // Рисуем реальный кроп строки из загруженного изображения (если есть регион захвата).
            if (_captureRect is { } cap && cap.Width > 10 && cap.Height > 10 && i + 1 < _settings.Layout.Rows)
            {
                int rowIdx = i + 1; // игроки 2/3/4 → строки 1/2/3
                int step = cap.Height / Math.Max(1, _settings.Layout.Rows);
                var srcRow = new Rectangle(cap.X, cap.Y + rowIdx * step, cap.Width, step);
                srcRow.Intersect(new Rectangle(0, 0, _imgW, _imgH));
                if (srcRow.Width > 2 && srcRow.Height > 2)
                {
                    using var clipped = new Bitmap(srcRow.Width, srcRow.Height,
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (var gClip = Graphics.FromImage(clipped))
                    {
                        var srcRect = new Rectangle(0, 0, srcRow.Width, srcRow.Height);
                        gClip.DrawImage(_image, srcRect, srcRow, GraphicsUnit.Pixel);
                    }
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(clipped, sr);
                    using var pen2 = new Pen(i == _dragPanel ? Theme.Ok : Theme.Accent, 2f);
                    g.DrawRectangle(pen2, sr.X, sr.Y, sr.Width, sr.Height);
                }
            }
            else
            {
                using var brush = new SolidBrush(Color.FromArgb(120, 60, 60, 90));
                g.FillRectangle(brush, sr);
                using var pen = new Pen(i == _dragPanel ? Theme.Ok : Theme.Accent, 2f);
                g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
            }

            string label = AnimationName(p.Animation);
            g.DrawString($"Игрок {i + 2} — {label}", new Font("Segoe UI", 9f),
                Brushes.White, sr.X + 4, sr.Y + 2);
        }
    }

    private string AnimationName(int anim) => anim switch
    {
        1 => "Slide",
        2 => "Pop",
        _ => "Fade",
    };

    private Rectangle ToScreenRect(Rectangle r) => new(
        (int)(r.X * _zoom), (int)(r.Y * _zoom),
        (int)(r.Width * _zoom), (int)(r.Height * _zoom));

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (_image == null)
            return;

        var imgPt = ToImage(e.Location);

        // Проверяем попадание в панель.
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
                _dragStart = e.Location;
                _dragPanelStart = new PointF(p.X, p.Y);
                _canvas.Cursor = Cursors.SizeAll;
                return;
            }
        }

        // Иначе начинаем рисовать регион захвата.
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
            float dx = cur.X - start.X;
            float dy = cur.Y - start.Y;
            p.X = Math.Clamp(_dragPanelStart.X + dx / _imgW, 0f, 1f);
            p.Y = Math.Clamp(_dragPanelStart.Y + dy / _imgH, 0f, 1f);
            _canvas.Invalidate();
            return;
        }

        if (_drawingCapture && _captureRect is { } cr)
        {
            var cur = ToImage(e.Location);
            int x = Math.Min(cr.X, (int)cur.X);
            int y = Math.Min(cr.Y, (int)cur.Y);
            int w = Math.Abs(cr.X - (int)cur.X);
            int h = Math.Abs(cr.Y - (int)cur.Y);
            _captureRect = new Rectangle(x, y, w, h);
            _canvas.Invalidate();
        }
    }

    private void CanvasMouseUp(object? sender, MouseEventArgs e)
    {
        _dragPanel = -1;
        _drawingCapture = false;
        _canvas.Cursor = Cursors.Default;
    }

    private void SaveAndClose()
    {
        if (_captureRect is not { } cr || cr.Width < 10 || cr.Height < 10)
        {
            MessageBox.Show(this, "Сначала растяните прямоугольник вокруг 4 строк scoreboard.",
                "Редактор раскладки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings.Layout.CaptLeft = (float)cr.X / _imgW;
        _settings.Layout.CaptTop = (float)cr.Y / _imgH;
        _settings.Layout.CaptWidth = (float)cr.Width / _imgW;
        _settings.Layout.CaptHeight = (float)cr.Height / _imgH;
        _settings.Layout.Rows = (int)_numRows.Value;

        // Шаг строк и высота строки выводим из обведённого региона:
        // обводится весь блок строк (верх первой — низ последней), поэтому
        // шаг ≈ высота региона / число строк, высота строки ≈ 0.89 от шага (как на эталоне).
        int rows = _settings.Layout.Rows;
        float stepFrac = rows > 1 ? _settings.Layout.CaptHeight / rows : _settings.Layout.CaptHeight;
        _settings.Layout.RowStepFrac = stepFrac;
        _settings.Layout.RowHeightFrac = stepFrac * 0.89f;

        _settings.Layout.Panels.Clear();
        foreach (var p in _panels)
            _settings.Layout.Panels.Add(p);

        _settings.Save();
        _apply();
        Close();
    }

    private void RefreshAnimCombo()
    {
        int idx = _panelCombo.SelectedIndex;
        if (idx >= 0 && idx < _panels.Count && _panels[idx].Animation is >= 0 and <= 2)
            _animCombo.SelectedIndex = _panels[idx].Animation;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _image?.Dispose();
        base.Dispose(disposing);
    }
}