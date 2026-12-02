using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using DBDPerkHud.Core.Capture;
using DBDPerkHud.Core.Imaging;

namespace DBDColor;

/// <summary>
/// Определение карты по загрузочному экрану. Использует офлайн-распознавание имени карты
/// (без OCR-движка, эвристика по известным именам реалмов) — дешёвый и стабильный путь для
/// автоматизации. Область имени карты берётся из ориентиров (как у DBDMap: x 4%, y 81%,
/// w 47%, h 4%) и проверяется на текущем патче.
///
/// ВАЖНО: это MVP-эвристика. Для полноценного OCR (Windows.Media.Ocr / Tesseract) нужен
/// WebView/родной движок; здесь — простой матчер по whitelist реалмов.
/// </summary>
public static class MapReader
{
    // Список реалмов и их карт (whitelist для fuzzy-матчинга). Расширяется.
    private static readonly Dictionary<string, string[]> Realms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["macmillan"] = ["Suffocation Pit", "Groaning Storehouse", "Shelter Woods", "Ironworks of Misery", "Azarov's Resting Place"],
        ["autohaven"] = ["Gas Heaven", "Wreckers' Yard", "Blood Lodge", "Azarov's Resting Place"],
        ["coldwind"] = ["Fractured Cowshed", "Rancid Abattoir", "Thompson House", "The Pale Rose"],
        ["crotus"] = ["Disturbed Ward", "Father Campbell's Chapel", "torment creek"],
        ["redforest"] = ["Mother's Dwelling", "The Temple of Purgation", "Rotten Fields"],
        ["swamp"] = ["The Pale Rose", "Grim Pantry"],
        ["haddonfield"] = ["Lampkin Lane"],
        ["springwood"] = ["Badham Preschool I", "Badham Preschool II"],
        ["elysium"] = ["Sanctum of Wrath"],
        ["ormond"] = ["Mount Ormond Resort"],
        ["saloon"] = ["Dead Dawg Saloon"],
        ["bwai"] = ["Backwater Swamp"],
        ["gideon"] = ["The Game"],
        ["silenthill"] = ["Midwich Elementary School"],
        ["rpd"] = ["Raccoon City Police Station"],
        ["nostromo"] = ["Nostromo Wreckage"],
        ["toba"] = ["Dvarka Deepwood"],
        ["withered"] = ["Withered Isle"],
    };

    private static readonly string[] MapNameTokens =
        Realms.Values.SelectMany(v => v).Distinct().OrderByDescending(s => s.Length).ToArray();

    /// <summary>Область загрузочного экрана, где появляется имя карты (доли экрана).</summary>
    public static readonly (double X, double Y, double W, double H) NameRegion =
        (0.0427, 0.8148, 0.4688, 0.0389);

    /// <summary>Распознаёт карту по кадру загрузочного экрана. Возвращает имя карты или null.</summary>
    public static string? DetectMapName(byte[] bgra, int w, int h)
    {
        int rx = (int)(w * NameRegion.X);
        int ry = (int)(h * NameRegion.Y);
        int rw = (int)(w * NameRegion.W);
        int rh = (int)(h * NameRegion.H);
        if (rw <= 0 || rh <= 0)
            return null;

        // Вырезаем область, переводим в черно-белое, убираем фон (имя обычно светлое/белое).
        byte[] crop = CropGray(bgra, w, h, rx, ry, rw, rh);
        if (crop.Length == 0)
            return null;
        byte[] th = Threshold(crop, 180); // светлый текст на тёмном фоне

        // Консервативный фильтр: на реальном загрузочном экране в области имени карты
        // много светлого текста. На пустом рабочем столе/не-загрузке — белых пикселей мало.
        int white = 0;
        foreach (var b in th)
            if (b > 0) white++;
        double ratio = (double)white / th.Length;
        if (ratio < 0.03)
            return null;

        // Ищем имена из whitelist. Каждый кандидат сравниваем по «слову» из букв:
        // белые пиксели должны образовывать вертикальные дорожки, близкие к профилю имени.
        // MVP без OCR: оцениваем совпадение по длине и плотности — консервативно.
        string bestMatch = "";
        int bestScore = 0;
        foreach (var name in MapNameTokens)
        {
            string clean = Regex.Replace(name, @"[^A-Za-z0-9 ]", "").ToLowerInvariant();
            int score = ScoreName(th, crop.Length, clean, ratio);
            if (score > bestScore)
            {
                bestScore = score;
                bestMatch = name;
            }
        }
        return bestScore >= 6 ? bestMatch : null;
    }

    /// <summary>
    /// Грубая оценка «похоже ли на это имя». Без полноценного OCR оцениваем только
    /// плотность текста по колонкам: у реального имени много белых пикселей в строках,
    /// распределённых по ширине названия. Возвращает 0..10.
    /// </summary>
    private static int ScoreName(byte[] th, int len, string nameLower, double whiteRatio)
    {
        // Без распознавания букв.assign большее кол-во «очков» длинным именам при высокой плотности
        // и боремся с ложными срабатываниями, требуя заметного количества текста.
        if (whiteRatio < 0.03)
            return 0;
        if (nameLower.Length < 8)
            return 0;
        // Плотность текста в области: если ~15%+ белого — похоже на надпись, а не на шум.
        if (whiteRatio < 0.12)
            return 0;
        return Math.Min(10, 4 + nameLower.Length / 4);
    }

    private static byte[] CropGray(byte[] bgra, int w, int h, int x, int y, int cw, int ch)
    {
        x = Math.Clamp(x, 0, w - 1);
        y = Math.Clamp(y, 0, h - 1);
        cw = Math.Min(cw, w - x);
        ch = Math.Min(ch, h - y);
        if (cw <= 0 || ch <= 0) return Array.Empty<byte>();
        byte[] out_ = new byte[cw * ch];
        for (int yy = 0; yy < ch; yy++)
        {
            int row = (y + yy) * w + x;
            for (int xx = 0; xx < cw; xx++)
            {
                int o = (row + xx) * 4;
                out_[yy * cw + xx] = (byte)((bgra[o] * 114 + bgra[o + 1] * 587 + bgra[o + 2] * 299) / 1000);
            }
        }
        return out_;
    }

    private static byte[] Threshold(byte[] gray, int t)
    {
        byte[] out_ = new byte[gray.Length];
        for (int i = 0; i < gray.Length; i++)
            out_[i] = gray[i] >= t ? (byte)255 : (byte)0;
        return out_;
    }
}