using System.Security.Cryptography;
using System.Text.Json;
using DBDPerkHud.Core.Recognition;

namespace IconPackBuilder;

/// <summary>
/// Сборщик пака иконок (офлайн). Берёт список PNG (128×128) из папки, копирует их в выходную
/// папку, генерирует manifest.json с именами/ролью и SHA-256 каждого файла, вычисляет hash пака
/// и (опционально) подписывает строку Sha256 закрытым RSA-ключом.
///
/// Использование:
///   IconPackBuilder --in <папка с PNG> --out <папка пака> [--version 1] [--source "community"]
///                    [--sign-key <PEM-файл закрытого ключа>] [--pub-out <выходной PEM публичного ключа>]
/// </summary>
static class Program
{
    static int Main(string[] args)
    {
        try
        {
            string? inDir = null, outDir = null, source = "community", signKey = null, pubOut = null;
            int version = 1;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--in": inDir = args[++i]; break;
                    case "--out": outDir = args[++i]; break;
                    case "--version": version = int.Parse(args[++i]); break;
                    case "--source": source = args[++i]; break;
                    case "--sign-key": signKey = args[++i]; break;
                    case "--pub-out": pubOut = args[++i]; break;
                }
            }
            if (inDir is null || outDir is null || !Directory.Exists(inDir))
            {
                Console.WriteLine("Использование: IconPackBuilder --in <папка с PNG> --out <папка пака> "
                                + "[--version 1] [--source \"community\"] [--sign-key <PEM>] [--pub-out <PEM>]");
                return 2;
            }

            Directory.CreateDirectory(outDir);
            var manifest = BuildManifest(inDir, outDir, version, source);

            if (signKey is not null)
            {
                try
                {
                    string pem = File.ReadAllText(signKey);
                    using var rsa = RSA.Create();
                    rsa.ImportFromPem(pem);
                    byte[] sig = rsa.SignData(System.Text.Encoding.UTF8.GetBytes(manifest.Sha256),
                        HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    manifest.Signature = Convert.ToBase64String(sig);
                    Console.WriteLine("Манифест подписан (RSA-SHA256).");
                    if (pubOut is not null)
                    {
                        string pubPem = rsa.ExportSubjectPublicKeyInfoPem();
                        File.WriteAllText(pubOut, pubPem);
                        Console.WriteLine("Публичный ключ сохранён: " + pubOut);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Не удалось подписать манифест: " + ex.Message);
                    return 1;
                }
            }

            var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
            string manifestPath = Path.Combine(outDir, "manifest.json");
            File.WriteAllText(manifestPath, json);

            // Самопроверка: собранный пак должен проходить валидацию.
            string? verError = DBDPerkHud.Icons.IconPackVerifier.Verify(manifest, outDir);
            if (verError is not null)
            {
                Console.Error.WriteLine("Собранный пак не прошёл проверку: " + verError);
                return 1;
            }

            Console.WriteLine("Пак собран: " + outDir);
            Console.WriteLine("Перков: " + manifest.Perks.Count + ", версия манифеста: " + manifest.Version);
            Console.WriteLine("SHA-256 пака: " + manifest.Sha256);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static IconManifest BuildManifest(string inDir, string outDir, int version, string source)
    {
        var manifest = new IconManifest
        {
            Version = version,
            GamePatch = "unknown",
            Source = source,
        };

        var files = Directory.GetFiles(inDir, "*.png").OrderBy(f => f).ToArray();
        foreach (var f in files)
        {
            string id = Path.GetFileNameWithoutExtension(f);
            string fileName = id + ".png";
            string dest = Path.Combine(outDir, fileName);
            File.Copy(f, dest, true);
            string hash = Sha256File(dest);
            manifest.Perks.Add(new IconManifest.PerkEntry
            {
                Id = id,
                Name = id,
                Role = GuessRole(id),
                File = fileName,
                Hash = hash,
            });
        }

        // Хэш пака — по содержимому файлов (по порядку).
        string packHash = ComputePackHash(manifest.Perks.Select(p => p.Hash).ToArray());
        manifest.Sha256 = packHash;
        return manifest;
    }

    private static string GuessRole(string id)
    {
        // Простая эвристика по известным ключевым словам имён файлов.
        var s = id.ToLowerInvariant();
        if (s.Contains("survivor") || s.Contains("perk"))
            return "survivor";
        if (s.Contains("killer"))
            return "killer";
        return "";
    }

    private static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    private static string ComputePackHash(string[] hashes)
    {
        using var sha = SHA256.Create();
        var joined = string.Join("", hashes);
        return Convert.ToHexString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(joined))).ToLowerInvariant();
    }
}