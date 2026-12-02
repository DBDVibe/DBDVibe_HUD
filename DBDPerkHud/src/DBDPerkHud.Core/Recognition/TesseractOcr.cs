using System.Drawing;
using System.Drawing.Imaging;
using Tesseract;

namespace DBDPerkHud.Core.Recognition;

/// <summary>
/// Распознавание текста (RU/EN) через Tesseract. Используется для ников игроков,
/// имён персонажей и названия карты. Требует traineddata-файлы (eng + rus) в папке tessdata.
/// </summary>
public sealed class TesseractOcr : IDisposable
{
    private const string TessDataDir = "tessdata";
    private bool _loaded;
    private string _lastError = "";

    public bool IsLoaded => _loaded;
    public string LastError => _lastError;

    public TesseractOcr(string? dataDir = null)
    {
        try
        {
            string dir = dataDir ?? Path.Combine(AppContext.BaseDirectory, TessDataDir);
            if (!Directory.Exists(dir))
            {
                _lastError = $"Папка tessdata не найдена: {dir}";
                return;
            }
            bool hasEng = File.Exists(Path.Combine(dir, "eng.traineddata"));
            bool hasRus = File.Exists(Path.Combine(dir, "rus.traineddata"));
            if (!hasEng || !hasRus)
            {
                _lastError = "tessdata: нужны eng.traineddata и rus.traineddata";
                return;
            }
            _loaded = true;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
        }
    }

    /// <summary>Распознаёт текст в области кадра (BGRA top-down). Медленный, но надёжный.</summary>
    public string Recognize(byte[] bgra, int w, int h, TesseractOcrOptions? options = null)
    {
        if (!_loaded || bgra == null || w <= 0 || h <= 0 || bgra.Length < w * h * 4)
            return string.Empty;
        options ??= new TesseractOcrOptions();
        try
        {
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try { System.Runtime.InteropServices.Marshal.Copy(bgra, 0, data.Scan0, w * h * 4); }
            finally { bmp.UnlockBits(data); }

            using var png = new MemoryStream();
            bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            using var pix = Pix.LoadFromMemory(png.ToArray());
            using var engine = new TesseractEngine(Path.Combine(AppContext.BaseDirectory, TessDataDir),
                options.Languages, EngineMode.Default);
            using var page = engine.Process(pix, options.PageSegMode);
            return page.GetText().Trim();
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    public void Dispose()
    {
    }
}

/// <summary>Параметры OCR: языки и режим сегментации страницы.</summary>
public sealed class TesseractOcrOptions
{
    public string Languages { get; set; } = "eng+rus";
    public PageSegMode PageSegMode { get; set; } = PageSegMode.SingleLine;
}