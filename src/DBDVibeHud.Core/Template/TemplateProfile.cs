namespace DBDVibeHud.Core.Template;

/// <summary>
/// Шаблон вырезки полосы scoreboard (эталон 2560×1440 — см. docs/LAYOUT_SPEC.md).
/// Все координаты в долях экрана (0..1), чтобы переживать разные разрешения.
/// Экранное разрешение вычисляется из реального размера захваченного кадра.
///
/// Точные границы получены анализом эталона:
///  - портрет:            x 890..964
///  - перки (4 ромба):    x 1010..1250
///  - подношение:         x 1250..1310
///  - предмет:            x 1310..1400
///  - аддоны (2 шт.):     x 1400..1520
///  - контент строки:     y 341..450, шаг строк 130
/// </summary>
public sealed record TemplateProfile
{
    /// <summary>Левая граница полосы (портрет с запасом ~0).</summary>
    public float Left { get; init; } = 0.3477f;      // x≈890 на 2560
    /// <summary>Правая граница (конец аддонов с запасом).</summary>
    public float Right { get; init; } = 0.6000f;      // x≈1536 на 2560
    /// <summary>Верх первой строки (над верхом текста 322, с запасом).</summary>
    public float Top { get; init; } = 0.2208f;        // y≈318 на 1440
    /// <summary>Высота одной строки (текст 322..424 + запас).</summary>
    public float RowHeight { get; init; } = 0.0806f;  // 116 на 1440
    /// <summary>Вертикальный шаг строк.</summary>
    public float RowStep { get; init; } = 0.0903f;    // 130 на 1440
    /// <summary>Число строк выживших для показа.</summary>
    public int Rows { get; init; } = 4;

    /// <summary>Строит прямоугольник строки r в пикселях кадра w×h.</summary>
    public (int X, int Y, int W, int H) RowRect(int r, int w, int h)
    {
        int x = (int)(Left * w);
        int y = (int)((Top + RowStep * r) * h);
        int rw = Math.Max(1, (int)((Right - Left) * w));
        int rh = Math.Max(1, (int)(RowHeight * h));
        return (x, y, rw, rh);
    }
}