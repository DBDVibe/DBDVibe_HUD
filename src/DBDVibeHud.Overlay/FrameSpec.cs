using System.Drawing;

namespace DBDVibeHud.Overlay;

/// <summary>
/// Параметры отрисовки «рамки» панели (подложка + обводка + скругление + тень) для рендерера.
/// Отдельный от App.FrameStyle record, чтобы Overlay не зависел от App.
/// </summary>
public sealed record FrameSpec
{
    public bool BackdropEnabled = true;
    public Color BackdropColor = Color.FromArgb(150, 8, 6, 10);
    public int Padding = 6;
    public int CornerRadius = 6;

    public bool BorderEnabled;
    public int BorderStyle = 1;        // BorderStyleKind.Solid
    public int BorderWidth = 2;
    public Color BorderColor = Color.FromArgb(180, 255, 255, 255);
    public int BorderOutset;

    public bool ShadowEnabled;
    public Color ShadowColor = Color.FromArgb(100, 0, 0, 0);
    public int ShadowOffsetX = 4;
    public int ShadowOffsetY = 4;
    public int ShadowBlur = 6;

    public int Blend;                  // BlendKind.SourceOver / Multiply

    /// <summary>Форма рамки: 0 — прямоугольник (по умолчанию), 1..4 — ромб/круг/шестиугольник/квадрат.
    /// Для фигурных зон (ручные зоны с формой) рамка рисуется контуром фигуры, а не прямоугольником.</summary>
    public int Shape;

    public static FrameSpec Default => new();

    /// <summary>Дефолт reproduce текущий вид панели: подложка есть, обводки/тени нет.</summary>
    public static FrameSpec CurrentDefault() => new();
}