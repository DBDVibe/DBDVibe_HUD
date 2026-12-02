using DBDPerkHud.Core.Calibration;
using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.Core.Recognition;

/// <summary>
/// Читает scoreboard из кадра по профилю калибровки: вырезает портреты и ячейки перков
/// (4 строки × 3 перка) и распознаёт иконки через PerkRecognizer.
/// </summary>
public sealed class ScoreboardReader
{
    private readonly CalibrationProfile _profile;
    private readonly PerkRecognizer _recognizer;
    private readonly float _portraitInset;
    private readonly float _cellInset;

    public ScoreboardReader(CalibrationProfile profile, PerkRecognizer recognizer,
        float portraitInset = 0.1f, float cellInset = 0.1f)
    {
        _profile = profile;
        _recognizer = recognizer;
        _portraitInset = portraitInset;
        _cellInset = cellInset;
    }

    /// <summary>Читает снимок из BGRA-кадра. Возвращает null, если сетка не подходит (fail closed).</summary>
    public MatchSnapshot? Read(byte[] bgra, int w, int h, DateTimeOffset? takenAt = null, string? mapName = null)
    {
        var grid = _profile.Grid;
        var portraits = _profile.Portraits;
        if (grid.W <= 0 || grid.H <= 0 || portraits.W <= 0 || portraits.H <= 0)
            return null;
        int rows = _profile.GridRows, cols = _profile.PerkCount > 0 ? _profile.PerkCount : _profile.GridCols;
        if (rows == 0 || cols == 0)
            return null;

        // Шаг перков: если задан PerkStep — используем его, иначе равномерно по Grid.
        int stepX = _profile.PerkStepX > 0 ? _profile.PerkStepX : (int)Math.Round((double)grid.W / cols);
        int stepY = _profile.PerkStepY > 0 ? _profile.PerkStepY : (int)Math.Round((double)grid.H / rows);
        // Размер ячейки перка: обычно равен шагу (ромб сидит в шаге), либо 80% шага как раньше.
        double gw = Math.Max(1, stepX);
        double gh = Math.Max(1, stepY);
        double pw = (double)portraits.W / rows;
        var rowsOut = new SurvivorRow[rows];

        for (int r = 0; r < rows; r++)
        {
            // Портрет
            byte[]? portrait = null;
            int portW = 0, portH = 0;
            try
            {
                int px = portraits.X + (int)(r * pw) + (int)(pw * _portraitInset);
                int py = portraits.Y + (int)(r * stepY) + (int)(stepY * _portraitInset);
                int pww = Math.Max(1, (int)(pw * (1 - 2 * _portraitInset)));
                int phh = Math.Max(1, (int)(stepY * (1 - 2 * _portraitInset)));
                portrait = CropBgra(bgra, w, h, px, py, pww, phh);
                portW = pww; portH = phh;
            }
            catch (Exception) { }

            var perks = new PerkCell[cols];
            for (int c = 0; c < cols; c++)
            {
                int cx = grid.X + (int)(c * stepX) + (int)(stepX * _cellInset);
                int cy = grid.Y + (int)(r * stepY) + (int)(stepY * _cellInset);
                int cww = Math.Max(1, (int)(stepX * (1 - 2 * _cellInset)));
                int chh = Math.Max(1, (int)(stepY * (1 - 2 * _cellInset)));
                var cell = CropBgra(bgra, w, h, cx, cy, cww, chh);
                perks[c] = _recognizer.Recognize(cell, cww, chh);
            }

            // Предмет + аддоны (горизонтальный набор в строке r).
            PerkCell? item = null;
            var addons = new PerkCell[_profile.AddonCount];
            if (_profile.ItemBox.W > 0 && _profile.AddonCount > 0)
            {
                int total = 1 + _profile.AddonCount;
                double iw = (double)_profile.ItemBox.W / total;
                for (int i = 0; i < total; i++)
                {
                    int ix = _profile.ItemBox.X + (int)(i * iw) + (int)(iw * _cellInset);
                    int iy = _profile.ItemBox.Y + (int)(r * stepY) + (int)(stepY * _cellInset);
                    int iwW = Math.Max(1, (int)(iw * (1 - 2 * _cellInset)));
                    int iwH = Math.Max(1, (int)(stepY * (1 - 2 * _cellInset)));
                    var cell = CropBgra(bgra, w, h, ix, iy, iwW, iwH);
                    var rec = _recognizer.Recognize(cell, iwW, iwH);
                    if (i == 0) item = rec;
                    else addons[i - 1] = rec;
                }
            }

            // Подношение.
            PerkCell? offering = null;
            if (_profile.OfferingBox.W > 0)
            {
                int ox = _profile.OfferingBox.X + (int)(_profile.OfferingBox.W * _cellInset);
                int oy = _profile.OfferingBox.Y + (int)(r * stepY) + (int)(stepY * _cellInset);
                int owW = Math.Max(1, (int)(_profile.OfferingBox.W * (1 - 2 * _cellInset)));
                int owH = Math.Max(1, (int)(stepY * (1 - 2 * _cellInset)));
                var cell = CropBgra(bgra, w, h, ox, oy, owW, owH);
                offering = _recognizer.Recognize(cell, owW, owH);
            }

            rowsOut[r] = new SurvivorRow(portrait, portW, portH, perks, Item: item, Addons: addons, Offering: offering);
        }

        return new MatchSnapshot(takenAt ?? DateTimeOffset.Now, rowsOut, _profile, mapName);
    }

    private static byte[] CropBgra(byte[] bgra, int w, int h, int x, int y, int cw, int ch)
    {
        x = Math.Clamp(x, 0, w - 1);
        y = Math.Clamp(y, 0, h - 1);
        cw = Math.Min(cw, w - x);
        ch = Math.Min(ch, h - y);
        if (cw <= 0 || ch <= 0) return Array.Empty<byte>();
        byte[] crop = new byte[cw * ch * 4];
        for (int yy = 0; yy < ch; yy++)
            Array.Copy(bgra, (y + yy) * w * 4 + x * 4, crop, yy * cw * 4, cw * 4);
        return crop;
    }
}