using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;

namespace DBDVibeHud.App;

/// <summary>Цветные эмодзи-картинки кнопок: PNG лежат в Resources/Emoji и вшиты в сборку.
/// TextRenderer в WinForms умеет рисовать только монохромные глифы, поэтому иконки — изображения.</summary>
public static class Emoji
{
    private static readonly ConcurrentDictionary<string, Image?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Image? Get(string name, int size = 24)
    {
        return Cache.GetOrAdd(name + "@" + size, key =>
        {
            string resource = "emoji." + name + ".png";
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (stream == null)
                return null;
            using var source = new Bitmap(stream);
            var scaled = new Bitmap(size, size);
            using (var g = Graphics.FromImage(scaled))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(source, 0, 0, size, size);
            }
            return scaled;
        });
    }

    /// <summary>Ставит эмодзи-картинку кнопке вместо текстового глифа.</summary>
    public static void Apply(Button button, string name, int size = 20)
    {
        var image = Get(name, size);
        if (image == null)
            return;
        button.Text = string.Empty;
        button.Image = image;
        button.TextAlign = ContentAlignment.MiddleCenter;
    }
}
