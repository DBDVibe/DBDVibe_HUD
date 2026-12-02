using System.Text.Json;
using DBDPerkHud.Core.Imaging;

namespace DBDPerkHud.Core.Recognition;

/// <summary>Манифест пака иконок (структура из CONCEPT_V2).</summary>
public sealed class IconManifest
{
    public int Version { get; set; }
    public string GamePatch { get; set; } = "";
    public string Source { get; set; } = "";
    public string Sha256 { get; set; } = "";
    /// <summary>RSA-подпись (base64) строки Sha256 ключом автора пака. Необязательна.</summary>
    public string? Signature { get; set; }
    public List<PerkEntry> Perks { get; set; } = new();

    public sealed class PerkEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public string File { get; set; } = "";
        public string Hash { get; set; } = "";
    }
}

/// <summary>Шаблон перка для сравнения (grayscale, dHash, размер).</summary>
public sealed class PerkTemplate
{
    public required PerkId Id { get; init; }
    public required byte[] Gray { get; init; }
    public required int Size { get; init; }
    public required ulong Hash { get; init; }
    /// <summary>Бинарная маска силуэта (по альфе): 255 где непрозрачный пиксель символа, 0 где фон.</summary>
    public byte[]? Silhouette { get; init; }
}

/// <summary>
/// Галерея иконок из пака: загружает мастер-иконки 128×128 и генерирует рендишены
/// (1.0, 0.9, blur, яркость ±8%) в grayscale 64×64 для dHash+NCC.
/// </summary>
public sealed class IconGallery
{
    private readonly List<PerkTemplate> _templates = new();
    private readonly Dictionary<string, PerkId> _byName = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<PerkTemplate> Templates => _templates;
    public int Count => _templates.Count;

    /// <summary>
    /// Загружает пак из папки (icons/ + manifest.json). Формат: icons/&lt;id&gt;.png (128×128) + manifest.json.
    /// Поддерживает также простой вариант: все PNG в папке, id = имя файла без расширения.
    /// </summary>
    public bool LoadFromDirectory(string dir, string? manifestPath = null)
    {
        _templates.Clear();
        _byName.Clear();
        string manifestFile = manifestPath ?? Path.Combine(dir, "manifest.json");
        var entries = new List<IconManifest.PerkEntry>();
        try
        {
            if (File.Exists(manifestFile))
            {
                var manifest = JsonSerializer.Deserialize<IconManifest>(File.ReadAllText(manifestFile));
                if (manifest?.Perks != null)
                    entries = manifest.Perks;
            }
        }
        catch (Exception) { }

        if (entries.Count == 0)
        {
            // Fallback: все PNG в папке
            foreach (var f in Directory.Exists(dir) ? Directory.GetFiles(dir, "*.png") : Array.Empty<string>())
            {
                entries.Add(new IconManifest.PerkEntry { Id = Path.GetFileNameWithoutExtension(f), File = Path.GetFileName(f) });
            }
        }

        foreach (var e in entries)
        {
            string path = Path.Combine(dir, e.File);
            if (!File.Exists(path))
                continue;
            try
            {
                AddFromPng(path, new PerkId(e.Id), e.Name);
            }
            catch (Exception) { }
        }
        return _templates.Count > 0;
    }

    /// <summary>Добавляет один мастер-шаблон из PNG-файла.</summary>
    public void AddFromPng(string pngPath, PerkId id, string? name = null)
    {
        using var bmp = new System.Drawing.Bitmap(pngPath);
        AddFromBitmap(bmp, id, name);
    }

    /// <summary>Добавляет мастер-шаблон из Bitmap (RGBA→grayscale).</summary>
    public void AddFromBitmap(System.Drawing.Bitmap bmp, PerkId id, string? name = null)
    {
        int w = bmp.Width, h = bmp.Height;
        byte[] bgra = BitmapToBgra(bmp, w, h);
        byte[] gray = ImageOps.ToGray(bgra, w, h);

        // Бинарная маска белого рисунка: паковские иконки — белый символ на прозрачном фоне.
        // Цветной фон ромба в игре отсекается по насыщенности; штрихи — фильтром компонент.
        byte[] sil = new byte[w * h];
        for (int i = 0; i < w * h; i++)
        {
            int o = i * 4;
            byte b = bgra[o], g = bgra[o + 1], r = bgra[o + 2], a = bgra[o + 3];
            int lum = (b + g + r) / 3;
            int sat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            sil[i] = (a >= 32 && lum >= 120 && sat <= 80) ? (byte)255 : (byte)0;
        }
        sil = PerkRecognizer.FilterComponents(sil, w, h, 0.10);

        // Один шаблон на перк: бинарный силуэт не зависит от яркости/блюра.
        const int ts = 64;
        AddTemplate(gray, sil, w, h, 1.0f, 0f, +0f, ts, id);

        if (name != null)
            _byName[name] = id;
    }

    private void AddTemplate(byte[] gray, byte[] sil, int w, int h, float scale, float blurSigma, float brightness, int ts, PerkId id)
    {
        int sw = Math.Max(8, (int)(w * scale)), sh = Math.Max(8, (int)(h * scale));
        byte[] small = ImageOps.ResizeGray(gray, w, h, sw, sh);
        byte[] fitted = ImageOps.ResizeGray(small, sw, sh, ts, ts);
        if (brightness != 0)
        {
            for (int i = 0; i < fitted.Length; i++)
                fitted[i] = (byte)Math.Clamp(fitted[i] + (int)brightness, 0, 255);
        }
        if (blurSigma > 0)
            fitted = BoxBlur(fitted, ts, ts, (int)Math.Max(1, blurSigma));
        var norm = ImageOps.NormalizeContrast(fitted, ts, ts);
        // Бинарная маска силуэта в 64×64 (letterbox по осям), сглаженная так же, как ячейка.
        byte[] sil64 = PerkRecognizer.Smooth(LetterboxBinary(sil, w, h, ts, ts), ts, PerkRecognizer.SmoothRadius);
        _templates.Add(new PerkTemplate
        {
            Id = id,
            Gray = norm,
            Size = ts,
            Hash = ImageOps.DHash64(sil64, ts, ts),
            Silhouette = sil64,
        });
    }

    /// <summary>Приводит бинарную маску к ts×ts, сохраняя пропорции силуэта (letterbox) и центрируя.</summary>
    private static byte[] LetterboxBinary(byte[] sil, int w, int h, int ts, int _)
    {
        // Находим bbox непрозрачного (255).
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (sil[y * w + x] == 255)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        if (maxX < 0) return new byte[ts * ts];
        int bw = maxX - minX + 1, bh = maxY - minY + 1;
        double scale = Math.Min((double)(ts - 2) / bw, (double)(ts - 2) / bh);
        int dw = Math.Max(1, (int)(bw * scale)), dh = Math.Max(1, (int)(bh * scale));
        int ox = (ts - dw) / 2, oy = (ts - dh) / 2;
        byte[] out_ = new byte[ts * ts];
        for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                int sx = minX + (int)(x / (double)dw * bw);
                int sy = minY + (int)(y / (double)dh * bh);
                if (sx < 0 || sx >= w || sy < 0 || sy >= h) continue;
                out_[(oy + y) * ts + (ox + x)] = sil[sy * w + sx];
            }
        return out_;
    }

    private static byte[] BoxBlur(byte[] g, int w, int h, int r)
    {
        byte[] out_ = new byte[g.Length];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                long sum = 0; int n = 0;
                for (int dy = -r; dy <= r; dy++)
                {
                    int yy = y + dy;
                    if (yy < 0 || yy >= h) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx;
                        if (xx < 0 || xx >= w) continue;
                        sum += g[yy * w + xx]; n++;
                    }
                }
                out_[y * w + x] = (byte)(sum / n);
            }
        }
        return out_;
    }

    private static byte[] BitmapToBgra(System.Drawing.Bitmap bmp, int w, int h)
    {
        var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            byte[] px = new byte[data.Stride * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
            // Stride может быть шире w*4; выравниваем
            if (data.Stride == w * 4)
                return px;
            byte[] tight = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                Array.Copy(px, y * data.Stride, tight, y * w * 4, w * 4);
            return tight;
        }
        finally { bmp.UnlockBits(data); }
    }

    public PerkId? FindByName(string name)
    {
        _byName.TryGetValue(name, out var id);
        return id.IsKnown ? id : null;
    }
}