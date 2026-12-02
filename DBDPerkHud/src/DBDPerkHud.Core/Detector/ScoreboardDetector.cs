using DBDPerkHud.Core.Calibration;
using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.Core.Detector;

/// <summary>
/// Детектор открытого scoreboard: NCC якоря на даунскейле + плотность краёв в ячейках сетки
/// + гистерезис (два кадра подряд). Дешёвый, без Canny.
/// </summary>
public sealed class ScoreboardDetector
{
    private readonly CalibrationProfile _profile;
    private readonly float _anchorThreshold;
    private readonly float _cellThreshold;
    private readonly int _minCells;
    private int _consecutive;

    public ScoreboardDetector(CalibrationProfile profile,
        float anchorThreshold = 0.85f, float cellThreshold = 0.35f, int minCells = 10)
    {
        _profile = profile;
        _anchorThreshold = anchorThreshold;
        _cellThreshold = cellThreshold;
        _minCells = minCells;
    }

    /// <summary>
    /// Анализирует кадр (BGRA) и возвращает true, если scoreboard уверенно открыт
    /// (с гистерезисом: два кадра подряд). Также сообщает причину.
    /// </summary>
    public DetectionResult Check(byte[] bgra, int w, int h)
    {
        var gray = ImageOps.ToGray(bgra, w, h);
        bool anchorOk = CheckAnchor(gray, w, h);
        int edgeCells = CountIconCells(gray, w, h);
        bool cellsOk = edgeCells >= _minCells;
        // Открытие Tab определяется наличием иконок в сетке. Якорь — только диагностика
        // (внутренний NCC-шаблон), юзеру настраивать его вручную не нужно.
        bool open = cellsOk;
        _consecutive = open ? _consecutive + 1 : 0;
        return new DetectionResult(
            IsOpen: _consecutive >= 2,
            AnchorOk: anchorOk,
            EdgeCells: edgeCells,
            RequiredCells: _minCells);
    }

    public void Reset() => _consecutive = 0;

    private bool CheckAnchor(byte[] gray, int w, int h)
    {
        var a = _profile.Anchor;
        if (a.W <= 0 || a.H <= 0) return false;
        byte[] anchor = CropGray(gray, w, h, a.X, a.Y, a.W, a.H);
        if (anchor.Length < 16 * 16) return false;

        // даунскейл якоря для шаблона — кэшируем на лету (маленький)
        const int ds = 48;
        var anchorSmall = ImageOps.ResizeGray(anchor, a.W, a.H, ds, ds);

        // окно поиска: вокруг якоря ±32px
        int sw = Math.Min(w, a.W + 64);
        int sh = Math.Min(h, a.H + 64);
        int sx = Math.Clamp(a.X - 32, 0, Math.Max(0, w - sw));
        int sy = Math.Clamp(a.Y - 32, 0, Math.Max(0, h - sh));
        byte[] search = CropGray(gray, w, h, sx, sy, sw, sh);
        var searchSmall = ImageOps.ResizeGray(search, sw, sh, ds, ds);
        return ImageOps.Ncc(anchorSmall, searchSmall, ds * ds) >= _anchorThreshold;
    }

    private int CountIconCells(byte[] gray, int w, int h)
    {
        var g = _profile.Grid;
        if (g.W <= 0 || g.H <= 0) return 0;
        int rows = _profile.GridRows, cols = _profile.GridCols;
        double rw = (double)g.W / cols, rh = (double)g.H / rows;
        int count = 0;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int cx = g.X + (int)(c * rw) + (int)(rw * 0.1);
                int cy = g.Y + (int)(r * rh) + (int)(rh * 0.1);
                int cw = Math.Max(1, (int)(rw * 0.8));
                int chh = Math.Max(1, (int)(rh * 0.8));
                var cell = CropGray(gray, w, h, cx, cy, cw, chh);
                if (cell.Length == 0) continue;
                float std = ImageOps.StdDev(cell);
                // иконка обычно заметно «кудрявее» фона: std по серому >= порога
                if (std >= _cellThreshold * 255 * 0.05) count++;
            }
        }
        return count;
    }

    private static byte[] CropGray(byte[] gray, int w, int h, int x, int y, int cw, int ch)
    {
        x = Math.Clamp(x, 0, w - 1);
        y = Math.Clamp(y, 0, h - 1);
        cw = Math.Min(cw, w - x);
        ch = Math.Min(ch, h - y);
        if (cw <= 0 || ch <= 0) return Array.Empty<byte>();
        byte[] crop = new byte[cw * ch];
        for (int yy = 0; yy < ch; yy++)
            Array.Copy(gray, (y + yy) * w + x, crop, yy * cw, cw);
        return crop;
    }
}

public readonly record struct DetectionResult(bool IsOpen, bool AnchorOk, int EdgeCells, int RequiredCells);