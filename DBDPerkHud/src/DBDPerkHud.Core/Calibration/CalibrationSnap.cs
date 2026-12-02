using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.Core.Calibration;

/// <summary>
/// Поиск сетки по замороженному кадру: проекции краёв по X и Y, поиск полос,
/// snap-детекция ячеек (для мастера калибровки).
/// </summary>
public static class CalibrationSnap
{
    /// <summary>
    /// Пытается найти колонку из nRows одинаковых строк внутри roi grayscale-кадра.
    /// Возвращает список y-координат центров строк или null, если не удалось.
    /// </summary>
    public static int[]? FindRowBands(byte[] gray, int w, int h, RectPx roi, int nRows)
    {
        // Вертикальная проекция градиента в roi
        int[] profile = new int[roi.H];
        for (int y = 0; y < roi.H; y++)
        {
            long acc = 0;
            for (int x = 0; x < roi.W; x++)
            {
                int gx = x + roi.X, gy = y + roi.Y;
                int gv = gray[gy * w + gx];
                // разность с левым соседом — грубая мера краёв
                if (gx > 0)
                {
                    int diff = gv - gray[gy * w + gx - 1];
                    if (diff < 0) diff = -diff;
                    acc += diff;
                }
            }
            profile[y] = (int)(acc / roi.W);
        }

        List<int> bands = new();
        int thresh = profile.Max() / 3;
        bool inBand = false;
        int bandStart = 0, bandPeak = 0, bandPeakY = 0;
        for (int y = 0; y < roi.H; y++)
        {
            if (!inBand && profile[y] > thresh)
            {
                inBand = true; bandStart = y; bandPeak = profile[y]; bandPeakY = y;
            }
            else if (inBand)
            {
                if (profile[y] > bandPeak) { bandPeak = profile[y]; bandPeakY = y; }
                if (profile[y] < thresh || y == roi.H - 1)
                {
                    inBand = false;
                    // ширина полосы 6..60% от roi; центр — пик
                    int bandEnd = y;
                    int bw = bandEnd - bandStart;
                    if (bw >= 4 && bw <= roi.H * 0.6)
                        bands.Add(bandPeakY);
                }
            }
        }

        if (bands.Count < nRows)
            return null;
        // Берём nRows самых ярких полос, отсортированных по Y
        var centers = bands.OrderByDescending(b => profile[b]).Take(nRows)
            .OrderBy(b => b).ToArray();
        // Проверка равномерности: разброс шага
        if (centers.Length == nRows)
        {
            double step = (centers[^1] - centers[0]) / (double)(nRows - 1);
            if (step < 8) return null;
            double maxDev = centers.Select((c, i) => Math.Abs(c - (centers[0] + i * step))).Max();
            if (maxDev > step * 0.5) return null;
        }
        return centers;
    }

    /// <summary>
    /// Пытается найти сетку rows×cols внутри roi. Возвращает центры ячеек или null.
    /// </summary>
    public static (int[] Ys, int[] Xs)? FindGrid(byte[] gray, int w, int h, RectPx roi, int rows, int cols)
    {
        var ys = FindRowBands(gray, w, h, roi, rows);
        if (ys is null)
            return null;
        // Тот же поиск по X для колонок: берём горизонтальную проекцию внутри найденных строк
        int x0 = roi.X, x1 = roi.X + roi.W;
        int[] profile = new int[x1 - x0];
        for (int x = 0; x < profile.Length; x++)
        {
            long acc = 0;
            for (int y = 0; y < roi.H; y++)
            {
                int gx = x + x0, gy = y + roi.Y;
                int gv = gray[gy * w + gx];
                if (gy > 0)
                {
                    int diff = gv - gray[(gy - 1) * w + gx];
                    if (diff < 0) diff = -diff;
                    acc += diff;
                }
            }
            profile[x] = (int)(acc / roi.H);
        }
        List<int> colBands = new();
        int thresh = profile.Max() / 3;
        bool inBand = false; int bandStart = 0, peak = 0, peakX = 0;
        for (int x = 0; x < profile.Length; x++)
        {
            if (!inBand && profile[x] > thresh)
            {
                inBand = true; bandStart = x; peak = profile[x]; peakX = x;
            }
            else if (inBand)
            {
                if (profile[x] > peak) { peak = profile[x]; peakX = x; }
                if (profile[x] < thresh || x == profile.Length - 1)
                {
                    inBand = false;
                    int bw = x - bandStart;
                    if (bw >= 4 && bw <= roi.W * 0.4)
                        colBands.Add(peakX);
                }
            }
        }
        if (colBands.Count < cols || colBands.Count == 0)
            return null;
        var xs = colBands.OrderByDescending(c => profile[c]).Take(cols).OrderBy(c => c).ToArray();
        return (ys, xs);
    }

    /// <summary>Разбивает найденные центры на равномерную сетку (выравнивание по среднему шагу).</summary>
    public static (int[] Ys, int[] Xs) Regularize(int[] ys, int[] xs)
    {
        int rows = ys.Length, cols = xs.Length;
        int[] rys = new int[rows], rxs = new int[cols];
        if (rows > 1)
        {
            double step = (ys[^1] - ys[0]) / (double)(rows - 1);
            for (int i = 0; i < rows; i++) rys[i] = (int)Math.Round(ys[0] + i * step);
        }
        else rys[0] = ys[0];
        if (cols > 1)
        {
            double step = (xs[^1] - xs[0]) / (double)(cols - 1);
            for (int i = 0; i < cols; i++) rxs[i] = (int)Math.Round(xs[0] + i * step);
        }
        else rxs[0] = xs[0];
        return (rys, rxs);
    }
}