using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.Core.Recognition;

/// <summary>
/// Распознавание одной ячейки перка по белому рисунку внутри ромба.
/// Белая маска → удаление мелких компонент (штрихи уровня/шум) → letterbox → NCC по всем шаблонам.
/// Цвет и штрихи уровня не являются признаком перка.
/// </summary>
public sealed class PerkRecognizer
{
    private readonly IconGallery _gallery;
    private readonly float _threshold;
    private readonly float _margin;
    private readonly float _emptyStd;
    private readonly int _size;

    /// <summary>Радиус сглаживания бинарной маски перед NCC (в пикселях 64×64).</summary>
    public const int SmoothRadius = 2;

    public PerkRecognizer(IconGallery gallery, float threshold = 0.70f, float margin = 0.03f,
        float emptyStd = 6f, int size = 64)
    {
        _gallery = gallery;
        _threshold = threshold;
        _margin = margin;
        _emptyStd = emptyStd;
        _size = size;
    }

    public PerkCell Recognize(byte[] cellBgra, int w, int h)
    {
        if (cellBgra.Length < 16 || w <= 0 || h <= 0)
            return PerkCell.EmptyCell;

        byte[] silhouette = ExtractSilhouette(cellBgra, w, h);
        float std = ImageOps.StdDev(silhouette);
        if (std < _emptyStd)
            return PerkCell.EmptyCell;

        byte[] img = Smooth(Letterbox(silhouette, w, h, _size, _size), _size, SmoothRadius);

        var bestByPerk = new Dictionary<PerkId, float>();
        foreach (var t in _gallery.Templates)
        {
            if (t.Silhouette is null) continue;
            float s = ImageOps.Ncc(img, t.Silhouette, _size * _size);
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
    /// Белая маска рисунка: высокая яркость, низкая насыщенность. Цветной фон ромба и штрихи
    /// уровня отсекаются: фон насыщен, а мелкие штрихи удаляются фильтром компонент.
    /// </summary>
    public static byte[] ExtractSilhouette(byte[] bgra, int w, int h)
    {
        byte[] g = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, o = i * 4;
                byte b = bgra[o], gg = bgra[o + 1], r = bgra[o + 2];
                int sat = Math.Max(r, Math.Max(gg, b)) - Math.Min(r, Math.Min(gg, b));
                int lum = (b + gg + r) / 3;
                if (lum >= 120 && sat <= 80)
                    g[i] = 255;
            }
        }
        return FilterComponents(g, w, h, 0.10);
    }

    /// <summary>Удаляет связные компоненты меньше minRatio от самой крупной (штрихи уровня, шум).</summary>
    public static byte[] FilterComponents(byte[] mask, int w, int h, double minRatio)
    {
        int n = w * h;
        int[] label = new int[n];
        var areas = new List<int>();
        var stack = new Stack<int>();
        int next = 0;
        for (int i = 0; i < n; i++)
        {
            if (mask[i] == 0 || label[i] != 0) continue;
            next++;
            int area = 0;
            stack.Push(i);
            label[i] = next;
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                area++;
                int x = p % w, y = p / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        int q = ny * w + nx;
                        if (mask[q] != 0 && label[q] == 0) { label[q] = next; stack.Push(q); }
                    }
            }
            areas.Add(area);
        }
        if (areas.Count == 0) return mask;
        int max = areas.Max();
        int keep = Math.Max(1, (int)(max * minRatio));
        var outMask = new byte[n];
        for (int i = 0; i < n; i++)
            if (label[i] > 0 && areas[label[i] - 1] >= keep)
                outMask[i] = 255;
        return outMask;
    }

    /// <summary>
    /// Сглаживание бинарной маски усреднением в окне (2r+1)². Иконка в игре — 45–57 px,
    /// шаблон — 256 px: мелкие детали теряются, и жёсткое NCC по бинарной маске занижает
    /// совпадение. Сглаживание обеих сторон делает сравнение устойчивым к этому разрыву.
    /// </summary>
    public static byte[] Smooth(byte[] mask, int size, int radius)
    {
        if (radius <= 0 || mask.Length < size * size)
            return mask;
        byte[] outMask = new byte[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int sum = 0, n = 0;
                for (int dy = -radius; dy <= radius; dy++)
                {
                    int yy = y + dy;
                    if (yy < 0 || yy >= size) continue;
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int xx = x + dx;
                        if (xx < 0 || xx >= size) continue;
                        sum += mask[yy * size + xx];
                        n++;
                    }
                }
                outMask[y * size + x] = (byte)(sum / n);
            }
        }
        return outMask;
    }

    /// <summary>Letterbox: вписывает маску в центр outW×outH, сохраняя пропорции.</summary>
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
