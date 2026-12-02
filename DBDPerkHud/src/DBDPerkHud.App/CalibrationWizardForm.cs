using DBDPerkHud.Core.Calibration;
using DBDPerkHud.Core.Capture;
using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.App;

/// <summary>
/// Мастер калибровки: игрок в матче открывает Tab, нажимает хоткей; кадр замораживается,
/// пользователь мышью подгоняет три рамки (якорь, портреты, сетка). Snap находит сетку.
/// Кадр показывается через SizeMode.Zoom, координаты мыши пересчитываются в пиксели кадра
/// через фактический отображаемый прямоугольник (нет рассинхрона при ресайзе окна).
/// </summary>
public sealed class CalibrationWizardForm : Form
{
    private readonly ProfileStore _store;
    private readonly CalibrationProfile _profile;
    private readonly int _screenW, _screenH;
    private readonly string _monitorName;

    private PictureBox _canvas = new();
    private Button _btnSnap = new(), _btnSave = new(), _btnClose = new();
    private ComboBox _cbFrame = new();
    private StatusStrip _status = new();
    private ToolStripStatusLabel _statusLabel = new();

    private byte[]? _frameBgra;
    private int _frameW, _frameH;
    private bool _dragging;
    private int _dragHandle = -1;
    // Фактический прямоугольник, в который рисуется кадр внутри PictureBox (в экранных пикселях PictureBox).
    private Rectangle _imageRect;

    public CalibrationProfile? Result { get; private set; }

    private static readonly Color AnchorColor = Color.FromArgb(255, 80, 220, 80);
    private static readonly Color PortraitsColor = Color.FromArgb(255, 80, 160, 255);
    private static readonly Color GridColor = Color.FromArgb(255, 255, 200, 80);

    public CalibrationWizardForm(ProfileStore store, int screenW, int screenH, string monitorName)
    {
        _store = store;
        _screenW = screenW;
        _screenH = screenH;
        _monitorName = monitorName;
        _profile = store.FindFor(screenW, screenH, monitorName) ?? CalibrationProfile.Default(screenW, screenH, monitorName);

        Text = "Калибровка DBD Perk HUD";
        ClientSize = new Size(1024, 700);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimumSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterScreen;

        BuildUi();
        CaptureFrame();
    }

    private void BuildUi()
    {
        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(8, 6, 8, 2),
        };
        top.Controls.Add(_cbFrame);
        _cbFrame.Items.AddRange(new object[] { "Рамка: якорь (зелёная)", "Рамка: портреты (синяя)", "Рамка: сетка перков (жёлтая)" });
        _cbFrame.SelectedIndex = 0;
        _cbFrame.Width = 230;

        _btnSnap.Text = "Snap сетки";
        _btnSnap.Click += (_, _) => SnapGrid();
        top.Controls.Add(_btnSnap);

        _btnSave.Text = "Сохранить профиль";
        _btnSave.Click += (_, _) => SaveProfile();
        top.Controls.Add(_btnSave);

        _btnClose.Text = "Готово";
        _btnClose.Click += (_, _) => { Result = _profile; Close(); };
        top.Controls.Add(_btnClose);

        Controls.Add(top);

        _canvas = new PictureBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Black,
            SizeMode = PictureBoxSizeMode.Zoom,
        };
        _canvas.MouseDown += OnMouseDown;
        _canvas.MouseMove += OnMouseMove;
        _canvas.MouseUp += OnMouseUp;
        _canvas.Paint += OnPaint;
        _canvas.Resize += (_, _) => UpdateImageRect();
        Controls.Add(_canvas);
        Controls.SetChildIndex(_canvas, 0);

        _status.Items.Add(_statusLabel);
        Controls.Add(_status);
    }

    private void CaptureFrame()
    {
        try
        {
            var capture = new ScreenCapture(0, 0, _screenW, _screenH, _monitorName);
            var bgra = capture.Grab();
            capture.Dispose();
            if (bgra == null)
            {
                _statusLabel.Text = "Не удалось снять кадр";
                return;
            }
            _frameBgra = bgra;
            _frameW = _screenW;
            _frameH = _screenH;
            RefreshCanvas();
            _statusLabel.Text = "Откройте Tab В МАТЧЕ, затем хоткей. Жёлтая рамка — 4 перка союзников (4 слота, пустые допустимы), "
                + "синяя — столбец портретов, зелёная — якорь (верхние вкладки). Порядок: 4 перка → подношение → предмет → 2 аддона.";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "Ошибка захвата: " + ex.Message;
        }
    }

    private void RefreshCanvas()
    {
        if (_frameBgra == null) return;
        var bmp = new Bitmap(_frameW, _frameH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, _frameW, _frameH),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(_frameBgra, 0, data.Scan0, _frameBgra.Length);
        bmp.UnlockBits(data);
        _canvas.Image?.Dispose();
        _canvas.Image = bmp;
        UpdateImageRect();
        _canvas.Invalidate();
    }

    /// <summary>Рассчитывает прямоугольник, в который PictureBox.Zoom рисует кадр.</summary>
    private void UpdateImageRect()
    {
        if (_frameW <= 0 || _frameH <= 0) { _imageRect = Rectangle.Empty; return; }
        var cs = _canvas.ClientSize;
        if (cs.Width <= 0 || cs.Height <= 0) { _imageRect = Rectangle.Empty; return; }
        double scale = Math.Min((double)cs.Width / _frameW, (double)cs.Height / _frameH);
        int w = (int)(_frameW * scale);
        int h = (int)(_frameH * scale);
        int x = (cs.Width - w) / 2;
        int y = (cs.Height - h) / 2;
        _imageRect = new Rectangle(x, y, w, h);
    }

    /// <summary>Координата внутри кадра (в пикселях кадра) из координат мыши PictureBox.</summary>
    private Point ScreenToFrame(Point screen)
    {
        if (_imageRect.Width <= 0 || _imageRect.Height <= 0)
            return ScreenToFrameFallback(screen);
        double fx = (double)(screen.X - _imageRect.X) / _imageRect.Width * _frameW;
        double fy = (double)(screen.Y - _imageRect.Y) / _imageRect.Height * _frameH;
        return new Point((int)fx, (int)fy);
    }

    /// <summary>Обратное: пиксель кадра -> координата внутри PictureBox.</summary>
    private Point FrameToScreen(Point p)
    {
        if (_imageRect.Width <= 0 || _imageRect.Height <= 0)
            return p;
        int sx = _imageRect.X + (int)((double)p.X / _frameW * _imageRect.Width);
        int sy = _imageRect.Y + (int)((double)p.Y / _frameH * _imageRect.Height);
        return new Point(sx, sy);
    }

    private Point ScreenToFrameFallback(Point screen)
    {
        double scaleX = _frameW <= 0 ? 1 : (double)_frameW / _canvas.ClientSize.Width;
        double scaleY = _frameH <= 0 ? 1 : (double)_frameH / _canvas.ClientSize.Height;
        return new Point((int)(screen.X * (scaleX > 0 ? scaleX : 1)), (int)(screen.Y * (scaleY > 0 ? scaleY : 1)));
    }

    private RectPx ActiveRect => _cbFrame.SelectedIndex switch
    {
        1 => _profile.Portraits,
        2 => _profile.Grid,
        _ => _profile.Anchor,
    };

    private void SetActiveRect(RectPx r)
    {
        switch (_cbFrame.SelectedIndex)
        {
            case 1: _profile.Portraits = r; break;
            case 2: _profile.Grid = r; break;
            default: _profile.Anchor = r; break;
        }
        _canvas.Invalidate();
    }

    // ---------------------------------------------------------------- мышь

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (_frameBgra == null) return;
        var p = ScreenToFrame(e.Location);
        var r = ActiveRect;
        _dragHandle = HitTestRect(p, r);
        if (_dragHandle >= 0)
            _dragging = true;
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging || _frameBgra == null) return;
        var p = ScreenToFrame(e.Location);
        var r = ActiveRect;
        switch (_dragHandle)
        {
            case 0: r = new RectPx(p.X, p.Y, r.W, r.H); break;
            case 1: r = new RectPx(r.X, p.Y, Math.Max(4, p.X - r.X), r.H); break;
            case 2: r = new RectPx(r.X, r.Y, Math.Max(4, p.X - r.X), Math.Max(4, p.Y - r.Y)); break;
            case 3: r = new RectPx(p.X, r.Y, Math.Max(4, r.X + r.W - p.X), Math.Max(4, p.Y - r.Y)); break;
            case 4: r = new RectPx(p.X - r.W / 2, p.Y - r.H / 2, r.W, r.H); break;
        }
        SetActiveRect(r);
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        _dragging = false;
        _dragHandle = -1;
    }

    private int HitTestRect(Point p, RectPx r)
    {
        const int tol = 10;
        if (Math.Abs(p.X - r.X) <= tol && Math.Abs(p.Y - r.Y) <= tol) return 0;
        if (Math.Abs(p.X - (r.X + r.W)) <= tol && Math.Abs(p.Y - r.Y) <= tol) return 1;
        if (Math.Abs(p.X - (r.X + r.W)) <= tol && Math.Abs(p.Y - (r.Y + r.H)) <= tol) return 2;
        if (Math.Abs(p.X - r.X) <= tol && Math.Abs(p.Y - (r.Y + r.H)) <= tol) return 3;
        if (p.X >= r.X && p.X <= r.X + r.W && p.Y >= r.Y && p.Y <= r.Y + r.H) return 4;
        return -1;
    }

    // ---------------------------------------------------------------- рисование

    private void OnPaint(object? sender, PaintEventArgs e)
    {
        if (_frameBgra == null) return;
        var g = e.Graphics;
        DrawRect(g, _profile.Anchor, AnchorColor, "якорь");
        DrawRect(g, _profile.Portraits, PortraitsColor, "портреты");
        DrawRect(g, _profile.Grid, GridColor, "сетка");
        if (_cbFrame.SelectedIndex == 0) Highlight(g, _profile.Anchor, AnchorColor);
        if (_cbFrame.SelectedIndex == 1) Highlight(g, _profile.Portraits, PortraitsColor);
        if (_cbFrame.SelectedIndex == 2) Highlight(g, _profile.Grid, GridColor);
    }

    private void DrawRect(Graphics g, RectPx r, Color c, string label)
    {
        if (_frameW <= 0 || _frameH <= 0) return;
        var p1 = FrameToScreen(new Point(r.X, r.Y));
        var p2 = FrameToScreen(new Point(r.X + r.W, r.Y + r.H));
        // подпись — выше рамки, но не за пределами картинки
        int labelY = p1.Y - 16;
        if (labelY < _imageRect.Y) labelY = p1.Y + 4;
        using var pen = new Pen(c, 2);
        g.DrawRectangle(pen, p1.X, p1.Y, p2.X - p1.X, p2.Y - p1.Y);
        using var font = new Font("Segoe UI", 8);
        g.DrawString(label, font, new SolidBrush(c), p1.X + 2, labelY);
    }

    private void Highlight(Graphics g, RectPx r, Color c)
    {
        var p1 = FrameToScreen(new Point(r.X - 3, r.Y - 3));
        var p2 = FrameToScreen(new Point(r.X + r.W + 3, r.Y + r.H + 3));
        using var pen = new Pen(Color.White, 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        g.DrawRectangle(pen, p1.X, p1.Y, p2.X - p1.X, p2.Y - p1.Y);
    }

    // ---------------------------------------------------------------- snap

    private void SnapGrid()
    {
        if (_frameBgra == null) return;
        var gray = ImageOps.ToGray(_frameBgra, _frameW, _frameH);
        int rows = _profile.GridRows, cols = _profile.GridCols;
        var found = CalibrationSnap.FindGrid(gray, _frameW, _frameH, _profile.Grid, rows, cols);
        if (found == null)
        {
            _statusLabel.Text = "Snap не нашёл сетку. Уточните рамку \"сетка\" вручную.";
            return;
        }
        var (ys, xs) = CalibrationSnap.Regularize(found.Value.Ys, found.Value.Xs);
        int cellW = xs.Length > 1 ? xs[1] - xs[0] : 70;
        int cellH = ys.Length > 1 ? ys[1] - ys[0] : 70;
        int pad = (int)(Math.Min(cellW, cellH) * 0.25);
        int x0 = xs[0] - pad, y0 = ys[0] - pad;
        _profile.Grid = new RectPx(x0, y0,
            xs.Length > 1 ? (xs[^1] - xs[0] + pad * 2) : (cellW + pad * 2),
            ys.Length > 1 ? (ys[^1] - ys[0] + pad * 2) : (cellH + pad * 2));
        _canvas.Invalidate();
        _statusLabel.Text = "Сетка найдена: " + _profile.Grid;
    }

    private void SaveProfile()
    {
        if (_frameBgra != null)
        {
            _profile.ScreenWidth = _frameW;
            _profile.ScreenHeight = _frameH;
            _profile.Monitor = _monitorName;
            _profile.Id = $"{_frameW}x{_frameH}";
        }
        _store.Upsert(_profile);
        Result = _profile;
        _statusLabel.Text = "Профиль сохранён.";
    }
}