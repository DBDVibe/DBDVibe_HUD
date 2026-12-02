using System.Security.Cryptography;
using System.Text.Json;
using DBDPerkHud.Core.Recognition;

namespace DBDPerkHud.Icons;

/// <summary>
/// Валидация пака иконок: проверяет наличие файлов, SHA-256 каждого файла по манифесту
/// и суммарный хэш пака. Не доверяет манифесту вслепую.
/// </summary>
public static class IconPackVerifier
{
    /// <summary>Проверяет пак иконок в папке. Возвращает null, если всё в порядке; иначе текст ошибки.</summary>
    public static string? Verify(IconManifest manifest, string dir)
    {
        if (manifest.Perks.Count == 0)
            return "Манифест пуст (нет перков).";

        var hashes = new List<string>();
        foreach (var p in manifest.Perks)
        {
            if (string.IsNullOrEmpty(p.File))
                return $"Запись '{p.Id}' без имени файла.";
            string path = Path.Combine(dir, p.File);
            if (!File.Exists(path))
                return $"Файл отсутствует: {p.File}";
            string actual = Sha256File(path);
            if (!string.IsNullOrEmpty(p.Hash) && !string.Equals(actual, p.Hash, StringComparison.OrdinalIgnoreCase))
                return $"SHA-256 не совпал для {p.File}: ожидалось {p.Hash}, фактически {actual}.";
            hashes.Add(actual);
        }

        if (!string.IsNullOrEmpty(manifest.Sha256))
        {
            string pack = ComputePackHash(hashes.ToArray());
            if (!string.Equals(pack, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                return $"SHA-256 пака не совпал: ожидалось {manifest.Sha256}, фактически {pack}.";
        }
        return null;
    }

    /// <summary>
    /// Проверяет RSA-подпись манифеста (Signature подписывалась для значения Sha256).
    /// Возвращает true при совпадении или если манифест не подписан (Signature пуст).
    /// </summary>
    public static bool VerifySignature(IconManifest manifest, string publicKeyPem)
    {
        if (string.IsNullOrEmpty(manifest.Signature) || string.IsNullOrEmpty(publicKeyPem))
            return true; // не подписан — считаем «нет подписи», не ошибка
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);
            byte[] sig = Convert.FromBase64String(manifest.Signature);
            return rsa.VerifyData(System.Text.Encoding.UTF8.GetBytes(manifest.Sha256),
                sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Загружает манифест из папки (manifest.json). Возвращает null при ошибке.</summary>
    public static IconManifest? LoadManifest(string dir)
    {
        string path = Path.Combine(dir, "manifest.json");
        if (!File.Exists(path))
            return null;
        try
        {
            return JsonSerializer.Deserialize<IconManifest>(File.ReadAllText(path));
        }
        catch (Exception)
        {
            return null;
        }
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