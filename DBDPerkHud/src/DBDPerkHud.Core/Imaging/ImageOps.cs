namespace DBDPerkHud.Core.Imaging;

/// <summary>Базовые операции над изображениями BGRA (без внешних зависимостей, чистый C#).</summary>
public static class ImageOps
{
    /// <summary>Усредняет BGRA-байты в один канал (grayscale 0..255).</summary>
    public static byte[] ToGray(byte[] bgra, int w, int h)
    {
        byte[] g = new byte[w * h];
        for (int i = 0; i < w * h; i++)
        {
            int o = i * 4;
            g[i] = (byte)((bgra[o] * 114 + bgra[o + 1] * 587 + bgra[o + 2] * 299) / 1000);
        }
        return g;
    }

    /// <summary>Билинейное уменьшение grayscale в outW×outH (для даунскейла и шаблонов).</summary>
    public static byte[] ResizeGray(byte[] src, int srcW, int srcH, int outW, int outH)
    {
        if (srcW == outW && srcH == outH)
            return (byte[])src.Clone();
        byte[] dst = new byte[outW * outH];
        float sx = (float)(srcW - 1) / outW, sy = (float)(srcH - 1) / outH;
        for (int y = 0; y < outH; y++)
        {
            float fy = y * sy;
            int y0 = (int)fy, y1 = Math.Min(y0 + 1, srcH - 1);
            float wy1 = fy - y0, wy0 = 1f - wy1;
            for (int x = 0; x < outW; x++)
            {
                float fx = x * sx;
                int x0 = (int)fx, x1 = Math.Min(x0 + 1, srcW - 1);
                float wx1 = fx - x0, wx0 = 1f - wx1;
                float v =
                    src[y0 * srcW + x0] * wy0 * wx0 +
                    src[y0 * srcW + x1] * wy0 * wx1 +
                    src[y1 * srcW + x0] * wy1 * wx0 +
                    src[y1 * srcW + x1] * wy1 * wx1;
                dst[y * outW + x] = (byte)Math.Round(v);
            }
        }
        return dst;
    }

    /// <summary>Выравнивание гистограммы (normalize к среднему/дисперсии) для устойчивости к цветокоррекции.</summary>
    public static byte[] NormalizeContrast(byte[] g, int w, int h)
    {
        // дешёвая нормализация: растянуть диапазон 5..95 процентиля к 0..255
        var sorted = new byte[g.Length];
        Array.Copy(g, sorted, g.Length);
        Array.Sort(sorted);
        int loIdx = Math.Max(0, (int)(sorted.Length * 0.02));
        int hiIdx = Math.Min(sorted.Length - 1, (int)(sorted.Length * 0.98));
        byte lo = sorted[loIdx], hi = sorted[hiIdx];
        if (hi - lo < 16)
            return (byte[])g.Clone();
        byte[] out_ = new byte[g.Length];
        float k = 255f / (hi - lo);
        for (int i = 0; i < g.Length; i++)
        {
            int v = (int)((g[i] - lo) * k);
            out_[i] = (byte)Math.Clamp(v, 0, 255);
        }
        return out_;
    }

    public static float Mean(byte[] g)
    {
        long sum = 0;
        foreach (byte b in g) sum += b;
        return (float)sum / g.Length;
    }

    /// <summary>Normalized Cross-Correlation двух grayscale массивов одинакового размера.</summary>
    public static float Ncc(byte[] a, byte[] b, int len)
    {
        double ma = 0, mb = 0;
        for (int i = 0; i < len; i++) { ma += a[i]; mb += b[i]; }
        ma /= len; mb /= len;
        double num = 0, da = 0, db = 0;
        for (int i = 0; i < len; i++)
        {
            double aa = a[i] - ma, bb = b[i] - mb;
            num += aa * bb; da += aa * aa; db += bb * bb;
        }
        double denom = Math.Sqrt(da * db);
        if (denom < 1e-9) return 0f;
        return (float)(num / denom);
    }

    /// <summary>
    /// dHash 64 бита: сжимаем до 9×8 и сравниваем горизонтальных соседей по всему изображению.
    /// Полноценный 64-битный хэш (покрывает всю картинку — прежняя реализация заполняла
    /// только первую половину бит и теряла различающую способность).
    /// </summary>
    public static ulong DHash64(byte[] g, int w, int h)
    {
        const int rows = 8, cols = 9;      // 8×9 = 64 бита (сравнения по горизонтали)
        var small = ResizeGray(g, w, h, cols, rows);
        ulong hash = 0;
        int bit = 0;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols - 1; x++)
            {
                if (small[y * cols + x] > small[y * cols + x + 1])
                    hash |= (1UL << bit);
                bit++;
            }
        }
        return hash;
    }

    public static int Hamming(ulong a, ulong b)
    {
        ulong x = a ^ b;
        int c = 0;
        while (x != 0) { c += (int)(x & 1); x >>= 1; }
        return c;
    }

    public static float StdDev(byte[] g)
    {
        float m = Mean(g);
        double s = 0;
        foreach (byte b in g) { double d = b - m; s += d * d; }
        return (float)Math.Sqrt(s / g.Length);
    }
}