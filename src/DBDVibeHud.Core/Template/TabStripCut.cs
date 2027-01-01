using DBDVibeHud.Core.Template;

namespace DBDVibeHud.Core.Template;

/// <summary>
/// Вырезает из кадра полосы строк scoreboard по шаблону (без распознавания).
/// Каждая строка — сырой кроп: портрет + зона ника/имени + 4 перка + подношение + предмет + 2 аддона.
/// </summary>
public sealed class TabStripCut
{
    private readonly TemplateProfile _profile;

    public TabStripCut(TemplateProfile profile)
    {
        _profile = profile;
    }

    /// <summary>Одна вырезанная строка (BGRA top-down).</summary>
    public sealed record RowCut(byte[] Bgra, int W, int H);

    /// <summary>
    /// Вырезает Rows строк из кадра. Возвращает null, если кадр невалиден.
    /// </summary>
    public IReadOnlyList<RowCut>? Cut(byte[] frame, int w, int h)
    {
        if (frame == null || w <= 0 || h <= 0 || frame.Length < w * h * 4)
            return null;

        var rows = new List<RowCut>(_profile.Rows);
        for (int r = 0; r < _profile.Rows; r++)
        {
            var (x, y, rw, rh) = _profile.RowRect(r, w, h);
            var crop = Crop(frame, w, h, x, y, rw, rh);
            if (crop is null)
                return null;
            rows.Add(new RowCut(crop, rw, rh));
        }
        return rows;
    }

    private static byte[]? Crop(byte[] bgra, int w, int h, int x, int y, int cw, int ch)
    {
        if (x < 0 || y < 0 || x + cw > w || y + ch > h || cw <= 0 || ch <= 0)
            return null;
        byte[] crop = new byte[cw * ch * 4];
        for (int yy = 0; yy < ch; yy++)
            Array.Copy(bgra, (y + yy) * w * 4 + x * 4, crop, yy * cw * 4, cw * 4);
        return crop;
    }
}