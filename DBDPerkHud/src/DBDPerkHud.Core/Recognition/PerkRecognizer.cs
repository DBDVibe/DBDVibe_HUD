using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.Core.Recognition;

/// <summary>
/// Распознавание одной ячейки перка: dHash → shortlist top-16 → NCC → порог + margin.
/// </summary>
public sealed class PerkRecognizer
{
    private readonly IconGallery _gallery;
    private readonly float _threshold;
    private readonly float _margin;
    private readonly float _emptyStd;   // ниже — считаем «пусто»
    private readonly int _size;         // размер входного кропа (нормализуем к нему)

    public PerkRecognizer(IconGallery gallery, float threshold = 0.90f, float margin = 0.05f,
        float emptyStd = 6f, int size = 64)
    {
        _gallery = gallery;
        _threshold = threshold;
        _margin = margin;
        _emptyStd = emptyStd;
        _size = size;
    }

    /// <summary>
    /// Распознаёт ячейку. cell — BGRA-байты кропа (w×h×4).
    /// </summary>
    public PerkCell Recognize(byte[] cellBgra, int w, int h)
    {
        if (cellBgra.Length < 16 || w <= 0 || h <= 0)
            return PerkCell.EmptyCell;

        // Извлекаем бинарный белый силуэт перка из панели (убирает цветной фон/уровень ромба).
        byte[] silhouette = ExtractSilhouette(cellBgra, w, h);
        float std = ImageOps.StdDev(silhouette);
        if (std < _emptyStd)
            return PerkCell.EmptyCell;

        // Letterbox-нормализация силуэта к фиксированному размеру (сохраняет пропорции).
        byte[] img = Letterbox(silhouette, w, h, _size, _size);
        ulong hash = ImageOps.DHash64(img, _size, _size);

        var candidates = _gallery.Templates
            .Where(t => t.Silhouette != null)
            .Select(t => (t, d: ImageOps.Hamming(hash, t.Hash)))
            .OrderBy(x => x.d)
            .Take(128);

        var bestByPerk = new Dictionary<PerkId, float>();
        foreach (var (t, _) in candidates)
        {
            float s = ImageOps.Ncc(img, t.Silhouette!, _size * _size);
            if (!bestByPerk.TryGetValue(t.Id, out float cur) || s > cur)
                bestByPerk[t.Id] = s;
        }

        var ranked = bestByPerk.OrderByDescending(kv => kv.Value).ToArray();
        float best = ranked.Length > 0 ? ranked[0].Value : -1f;
        PerkId bestId = ranked.Length > 0 ? ranked[0].Key : PerkId.Unknown;
        float second = ranked.Length > 1 ? ranked[1].Value : -1f;

        float margin = best - second;
        if (best >= _threshold && margin >= _margin && bestId.IsKnown)
            return new PerkCell(bestId, CellState.Known, best, margin);
        return PerkCell.UnknownCell;
    }

    /// <summary>
    /// Извлекает бинарный силуэт перка из панели. Белый символ перка лежит в центральной части
    /// ромба; штрихи уровня — в правом верхнем углу. Исключаем зону штрихов (верхний правый угол),
    /// чтобы уровень/рамка не попали в силуэт. Центр символа оставляем полностью.
    /// </summary>
    public static byte[] ExtractSilhouette(byte[] bgra, int w, int h)
    {
        byte[] g = new byte[w * h];
        // Зона штрихов уровня: верхние 45% высоты И правые 55% ширины (угол справа сверху).
        int yStroke = (int)(h * 0.55);
        int xStroke = (int)(w * 0.45);  // левее этого штрихов нет
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, o = i * 4;
                // пропускаем зону штрихов (правый верхний угол)
                if (x >= xStroke && y < yStroke)
                    continue;
                byte b = bgra[o], gg = bgra[o + 1], r = bgra[o + 2];
                int sat = Math.Max(r, Math.Max(gg, b)) - Math.Min(r, Math.Min(gg, b));
                int lum = (b + gg + r) / 3;
                bool isWhite = lum > 135 && sat < 75;
                g[i] = isWhite ? (byte)255 : (byte)0;
            }
        }
        return g;
    }

    /// <summary>Letterbox: вписывает силуэт в центр outW×outH, сохраняя пропорции.</summary>
    public static byte[] Letterbox(byte[] src, int sw, int sh, int outW, int outH)
    {
        int minX = sw, minY = sh, maxX = -1, maxY = -1;
        for (int y = 0; y < sh; y++)
            for (int x = 0; x < sw; x++)
                if (src[y * sw + x] == 255)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        if (maxX < 0) return new byte[outW * outH];
        int bw = maxX - minX + 1, bh = maxY - minY + 1;
        double scale = Math.Min((double)(outW - 2) / bw, (double)(outH - 2) / bh);
        int dw = Math.Max(1, (int)(bw * scale)), dh = Math.Max(1, (int)(bh * scale));
        int ox = (outW - dw) / 2, oy = (outH - dh) / 2;
        byte[] out_ = new byte[outW * outH];
        for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                int sx = minX + (int)(x / (double)dw * bw);
                int sy = minY + (int)(y / (double)dh * bh);
                if (sx < 0 || sx >= sw || sy < 0 || sy >= sh) continue;
                out_[(oy + y) * outW + (ox + x)] = src[sy * sw + sx];
            }
        return out_;
    }
}