using System.Text.Json;
using DBDPerkHud.Core.Calibration;
using DBDPerkHud.Core.Imaging;
using DBDPerkHud.Core.Recognition;

namespace EvalHarness;

/// <summary>
/// Офлайн-оценка распознавания на наборе размеченных кадров.
///
/// Формат размеченных кадров (папка `data/eval`):
///   frame_0001.png      — BGRA-кадр scoreboard (любой размер)
///   frame_0001.json     — разметка:
///   {
///     "grid": { "x": 780, "y": 300, "w": 420, "h": 320, "rows": 4, "cols": 3 },
///     "portraits": { "x": 700, "y": 300, "w": 56, "h": 320 },
///     "expect": [ ["adrenaline","bond",""], ... ]   // 4 строки × 3 имени-иконки (""=пусто, "?"=unknown/не важно)
///   }
///
/// Запуск: EvalHarness --dir <папка> --icons <папка пака иконок> [--threshold 0.90] [--margin 0.05]
/// </summary>
static class Program
{
    static int Main(string[] args)
    {
        try
        {
            var opts = ParseArgs(args);
            if (opts.Dir is null || opts.Icons is null)
            {
                Console.WriteLine("Использование: EvalHarness --dir <папка кадров> --icons <папка иконок> "
                                + "[--threshold 0.90] [--margin 0.05] [--debug]");
                return 2;
            }

            if (opts.Debug)
            {
                DebugCells(opts.Icons, opts.Dir);
                return 0;
            }

            var gallery = new IconGallery();
            if (!gallery.LoadFromDirectory(opts.Icons))
            {
                Console.WriteLine("Не удалось загрузить пак иконок из " + opts.Icons);
                return 2;
            }
            Console.WriteLine($"Галерея: {gallery.Count} шаблонов (включая рендишены).");
            var recognizer = new PerkRecognizer(gallery, opts.Threshold, opts.Margin);

            var files = Directory.GetFiles(opts.Dir, "*.png")
                .Where(f => File.Exists(Path.ChangeExtension(f, ".json")))
                .OrderBy(f => f).ToArray();

            int totalCells = 0, known = 0, empty = 0, unknown = 0, wrong = 0, missingKnown = 0;
            var confusion = new List<(string Expected, string Got)>();

            foreach (var png in files)
            {
                var meta = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json"))).RootElement;
                var (bgra, w, h) = LoadPng(png);
                if (bgra is null)
                {
                    Console.WriteLine($"Не удалось прочитать кадр: {png}");
                    continue;
                }

                var profile = ProfileFromMeta(meta, w, h);
                var reader = new ScoreboardReader(profile, recognizer);
                var snap = reader.Read(bgra, w, h);
                if (snap is null)
                {
                    Console.WriteLine($"FAIL closed: {Path.GetFileName(png)} (сетка не подходит)");
                    continue;
                }

                var expect = meta.GetProperty("expect");
                for (int r = 0; r < snap.Rows.Length && r < expect.GetArrayLength(); r++)
                {
                    var row = snap.Rows[r];
                    for (int c = 0; c < row.Perks.Length; c++)
                    {
                        totalCells++;
                        string expected = c < expect[r].GetArrayLength() ? expect[r][c].GetString() ?? "" : "";
                        var cell = row.Perks[c];
                        string got = cell.State switch
                        {
                            CellState.Known => cell.Id.Id,
                            CellState.Empty => "",
                            _ => "?",
                        };

                        if (cell.State == CellState.Empty)
                        {
                            if (string.IsNullOrEmpty(expected)) empty++;
                            else { missingKnown++; confusion.Add((expected, got)); }
                        }
                        else if (cell.State == CellState.Unknown)
                        {
                            unknown++;
                            if (!string.IsNullOrEmpty(expected)) { missingKnown++; confusion.Add((expected, got)); }
                        }
                        else
                        {
                            known++;
                            if (!(string.Equals(got, expected, StringComparison.OrdinalIgnoreCase) || expected == "?"))
                            {
                                wrong++;
                                confusion.Add((expected, got));
                            }
                        }
                    }
                }
                Console.WriteLine($"OK: {Path.GetFileName(png)}");
            }

            Console.WriteLine();
            Console.WriteLine("=== Отчёт ===");
            Console.WriteLine($"Всего ячеек: {totalCells}");
            Console.WriteLine($"Known: {known}  Empty: {empty}  Unknown: {unknown}");
            int acceptedKnown = known + empty;
            double top1 = acceptedKnown == 0 ? 0 : (double)(acceptedKnown - wrong) / acceptedKnown * 100;
            double missingPct = totalCells == 0 ? 0 : (double)missingKnown / totalCells * 100;
            double wrongPct = acceptedKnown == 0 ? 0 : (double)wrong / acceptedKnown * 100;
            Console.WriteLine($"top-1 на принятых слотах: {top1:F2}%");
            Console.WriteLine($"missing (unknown/empty): {missingPct:F2}%  ({missingKnown})");
            Console.WriteLine($"ложное принятие (wrong): {wrongPct:F2}%  ({wrong})");
            if (confusion.Count > 0)
            {
                Console.WriteLine("Confusion (первые 20):");
                foreach (var (e, g) in confusion.Take(20))
                    Console.WriteLine($"  expected={e,-30} got={g}");
            }

            return wrong == 0 && top1 >= 99 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static (byte[]? Bgra, int W, int H) LoadPng(string path)
    {
        try
        {
            using var bmp = new System.Drawing.Bitmap(path);
            int w = bmp.Width, h = bmp.Height;
            var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                byte[] px = new byte[data.Stride * h];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
                byte[] tight = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    Array.Copy(px, y * data.Stride, tight, y * w * 4, w * 4);
                return (tight, w, h);
            }
            finally { bmp.UnlockBits(data); }
        }
        catch (Exception)
        {
            return (null, 0, 0);
        }
    }

    private static CalibrationProfile ProfileFromMeta(JsonElement meta, int w, int h)
    {
        var g = meta.GetProperty("grid");
        var p = meta.GetProperty("portraits");
        var profile = new CalibrationProfile
        {
            Id = $"{w}x{h}",
            ScreenWidth = w,
            ScreenHeight = h,
            Grid = new RectPx(g.GetProperty("x").GetInt32(), g.GetProperty("y").GetInt32(),
                              g.GetProperty("w").GetInt32(), g.GetProperty("h").GetInt32()),
            Portraits = new RectPx(p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(),
                                   p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32()),
            GridRows = g.TryGetProperty("rows", out var rs) ? rs.GetInt32() : 4,
            GridCols = g.TryGetProperty("cols", out var cs) ? cs.GetInt32() : 3,
        };
        // якорь не обязателен для ридера
        profile.Anchor = new RectPx(g.GetProperty("x").GetInt32() - 10, g.GetProperty("y").GetInt32() - 10, 20, 20);
        return profile;
    }

    private sealed record Options(string? Dir, string? Icons, float Threshold, float Margin, bool Debug);

    private static Options ParseArgs(string[] args)
    {
        string? dir = null, icons = null;
        float threshold = 0.60f, margin = 0.10f;
        bool debug = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--dir": dir = args[++i]; break;
                case "--icons": icons = args[++i]; break;
                case "--threshold": threshold = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                case "--margin": margin = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                case "--debug": debug = true; break;
            }
        }
        return new Options(dir, icons, threshold, margin, debug);
    }

    /// <summary>Отладочный запуск: NCC каждой ячейки против всех шаблонов (top-3 по score).</summary>
    private static void DebugCells(string iconsDir, string evalDir)
    {
        var gallery = new IconGallery();
        gallery.LoadFromDirectory(iconsDir);
        Console.WriteLine($"Галерея: {gallery.Count} шаблонов");
        var files = Directory.GetFiles(evalDir, "*.png").OrderBy(f => f).ToArray();
        foreach (var png in files)
        {
            var meta = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json"))).RootElement;
            var (bgra, w, h) = LoadPng(png);
            if (bgra is null) continue;
            var profile = ProfileFromMeta(meta, w, h);
            // вручную вырежем первую ячейку и сравним
            var grid = profile.Grid;
            double gw = (double)grid.W / profile.GridCols, gh = (double)grid.H / profile.GridRows;
            int r0 = 0, c0 = 0;
            int cx = grid.X + (int)(c0 * gw) + (int)(gw * 0.1);
            int cy = grid.Y + (int)(r0 * gh) + (int)(gh * 0.1);
            int cw = Math.Max(1, (int)(gw * 0.8)), chh = Math.Max(1, (int)(gh * 0.8));
            byte[] cell = CropBgra(bgra, w, h, cx, cy, cw, chh);
            byte[] gray = DBDPerkHud.Core.Imaging.ImageOps.ToGray(cell, cw, chh);
            float std = DBDPerkHud.Core.Imaging.ImageOps.StdDev(gray);
            Console.WriteLine($"frame={Path.GetFileName(png)} cell({r0},{c0}) size={cw}x{chh} std={std:F1}");
            var img = DBDPerkHud.Core.Imaging.ImageOps.ResizeGray(gray, cw, chh, 64, 64);
            img = DBDPerkHud.Core.Imaging.ImageOps.NormalizeContrast(img, 64, 64);
            ulong hash = DBDPerkHud.Core.Imaging.ImageOps.DHash64(img, 64, 64);
            var scores = gallery.Templates
                .Select(t => (t.Id.Id, DBDPerkHud.Core.Imaging.ImageOps.Hamming(hash, t.Hash),
                    DBDPerkHud.Core.Imaging.ImageOps.Ncc(img, t.Gray, 64 * 64)))
                .OrderByDescending(x => x.Item3)
                .Take(3);
            foreach (var s in scores)
                Console.WriteLine($"  {s.Item1,-20} hashDist={s.Item2,3} ncc={s.Item3:F3}");

            // Разбор кадра целиком через ридер (профиль полный)
            var recognizer = new PerkRecognizer(gallery, 0f, 0f);
            var reader = new ScoreboardReader(profile, recognizer);
            var snap = reader.Read(bgra, w, h);
            if (snap != null && snap.Rows.Length > 0 && snap.Rows[0].Perks.Length > 0)
                Console.WriteLine($"  reader()[0,0] => {snap.Rows[0].Perks[0].Id.Id} ({snap.Rows[0].Perks[0].State})");
            return;
        }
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