using DBDPerkHud.Core.Calibration;

namespace DBDPerkHud.Core.Recognition;

/// <summary>
/// Читает scoreboard из кадра по профилю калибровки.
/// Строгий порядок: портрет | 4 перка | подношение | предмет | 2 аддона.
/// Подношение/предмет/аддоны вырезаются как изображения и не распознаются галереей перков.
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

        int rows = _profile.GridRows;
        int cols = _profile.PerkCount > 0 ? _profile.PerkCount : _profile.GridCols;
        if (rows <= 0 || cols <= 0)
            return null;

        int stepX = _profile.PerkStepX > 0 ? _profile.PerkStepX : (int)Math.Round((double)grid.W / cols);
        int stepY = _profile.PerkStepY > 0 ? _profile.PerkStepY : (int)Math.Round((double)grid.H / rows);
        if (stepX <= 0 || stepY <= 0)
            return null;

        // Клетка перка — квадрат 57×57 при шаге 62; не растягиваем на весь шаг по Y.
        int cell = Math.Max(8, (int)Math.Round(stepX * 0.92));
        int inset = Math.Max(1, (int)Math.Round(cell * _cellInset));

        // Строгий порядок после перков: подношение (x≈1260), предмет (1326), 2 аддона (1402).
        int offeringX = _profile.OfferingBox.W > 0 ? _profile.OfferingBox.X : grid.X + (int)Math.Round(stepX * 4.10);
        int itemX = _profile.ItemBox.W > 0 ? _profile.ItemBox.X : grid.X + (int)Math.Round(stepX * 5.16);
        int addonX = _profile.AddonBox.W > 0 ? _profile.AddonBox.X : grid.X + (int)Math.Round(stepX * 6.39);
        int addonW = _profile.AddonBox.W > 0 ? _profile.AddonBox.W : cell * Math.Max(1, _profile.AddonCount);
        int addonCount = Math.Max(0, _profile.AddonCount);
        int addonCell = addonCount > 0 ? Math.Max(1, addonW / addonCount) : 0;

        var rowsOut = new SurvivorRow[rows];
        for (int r = 0; r < rows; r++)
        {
            int rowY = grid.Y + r * stepY;

            // Портрет: колонка расположена вертикально; не делим её ширину на число строк.
            byte[]? portrait = null;
            int portW = 0, portH = 0;
            try
            {
                int px = portraits.X + (int)(portraits.W * _portraitInset);
                int py = portraits.Y + r * stepY + (int)(stepY * _portraitInset);
                int pww = Math.Max(1, (int)(portraits.W * (1 - 2 * _portraitInset)));
                int phh = Math.Max(1, (int)(stepY * (1 - 2 * _portraitInset)));
                portrait = CropBgra(bgra, w, h, px, py, pww, phh);
                portW = pww; portH = phh;
            }
            catch (Exception) { }

            // 4 перка; пустой слот вернёт EmptyCell.
            var perks = new PerkCell[cols];
            for (int c = 0; c < cols; c++)
            {
                int cx = grid.X + c * stepX + inset;
                int cy = rowY + inset;
                int cw = Math.Max(1, cell - inset * 2);
                int ch = Math.Max(1, cell - inset * 2);
                var crop = CropBgra(bgra, w, h, cx, cy, cw, ch);
                perks[c] = _recognizer.Recognize(crop, cw, ch);
            }

            // Подношение.
            byte[]? offering = null;
            if (offeringX > 0)
            {
                var c = CropBgra(bgra, w, h, offeringX + inset, rowY + inset, cell - inset * 2, cell - inset * 2);
                if (c.Length > 0) offering = c;
            }

            // Предмет.
            byte[]? item = null;
            if (itemX > 0)
            {
                var c = CropBgra(bgra, w, h, itemX + inset, rowY + inset, cell - inset * 2, cell - inset * 2);
                if (c.Length > 0) item = c;
            }

            // 2 аддона в широком блоке.
            byte[]?[]? addons = addonCount > 0 ? new byte[]?[addonCount] : null;
            if (addons != null)
            {
                for (int i = 0; i < addonCount; i++)
                {
                    int ax = addonX + i * addonCell + inset;
                    var c = CropBgra(bgra, w, h, ax, rowY + inset, addonCell - inset * 2, cell - inset * 2);
                    if (c.Length > 0) addons[i] = c;
                }
            }

            rowsOut[r] = new SurvivorRow(portrait, portW, portH, perks,
                ItemBgra: item, AddonBgra: addons, OfferingBgra: offering);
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
