namespace DBDVibeHud.App;

/// <summary>Стиль линии обводки рамки.</summary>
public static class BorderStyleKind
{
    public const int None = 0;
    public const int Solid = 1;
    public const int Dash = 2;
    public const int Dots = 3;
    public const int Double = 4;

    public static readonly string[] Names =
    {
        "Нет", "Сплошная", "Пунктир", "Точки", "Двойная",
    };

    public static string Name(int style) =>
        style >= 0 && style < Names.Length ? Names[style] : Names[0];
}

/// <summary>Способ наложения панели на фон.</summary>
public static class BlendKind
{
    public const int SourceOver = 0;   // поверх фона (обычное наложение)
    public const int Multiply = 1;     // умножение с фоном (затемнение)

    public static readonly string[] Names = { "Поверх", "Умножение" };

    public static string Name(int blend) =>
        blend >= 0 && blend < Names.Length ? Names[blend] : Names[0];
}

/// <summary>
/// Настройки «рамки» выводимого объекта: подложка, обводка, скругление, отступ, тень, наложение.
/// Дефолты воспроизводят текущий вид панелей (до появления настроек), чтобы ничего не изменилось.
/// </summary>
public sealed class FrameStyle
{
    // --- Подложка ---
    public bool BackdropEnabled { get; set; } = true;
    public int BackdropColorArgb { get; set; } = unchecked((int)0xFF08060A); // (150,8,6,10)
    public int BackdropAlpha { get; set; } = 150;

    // --- Отступ от содержимого (внутренний) ---
    public int Padding { get; set; } = 6;

    // --- Скругление углов (применяется к подложке и обводке) ---
    public int CornerRadius { get; set; } = 6;

    // --- Обводка (рамка) ---
    public bool BorderEnabled { get; set; }
    public int BorderStyle { get; set; } = BorderStyleKind.Solid;
    public int BorderWidth { get; set; } = 2;
    public int BorderColorArgb { get; set; } = unchecked((int)0xFFFFFFFF); // белый
    public int BorderAlpha { get; set; } = 180;
    /// <summary>Отступ рамки от края подложки (внешний, 0 = по краю подложки).</summary>
    public int BorderOutset { get; set; }

    // --- Тень ---
    public bool ShadowEnabled { get; set; }
    public int ShadowColorArgb { get; set; } = unchecked((int)0xFF000000); // чёрный
    public int ShadowAlpha { get; set; } = 100;
    public int ShadowOffsetX { get; set; } = 4;
    public int ShadowOffsetY { get; set; } = 4;
    public int ShadowBlur { get; set; } = 6;

    // --- Наложение ---
    public int Blend { get; set; } = BlendKind.SourceOver;

    public FrameStyle Clone() => new()
    {
        BackdropEnabled = BackdropEnabled,
        BackdropColorArgb = BackdropColorArgb,
        BackdropAlpha = BackdropAlpha,
        Padding = Padding,
        CornerRadius = CornerRadius,
        BorderEnabled = BorderEnabled,
        BorderStyle = BorderStyle,
        BorderWidth = BorderWidth,
        BorderColorArgb = BorderColorArgb,
        BorderAlpha = BorderAlpha,
        BorderOutset = BorderOutset,
        ShadowEnabled = ShadowEnabled,
        ShadowColorArgb = ShadowColorArgb,
        ShadowAlpha = ShadowAlpha,
        ShadowOffsetX = ShadowOffsetX,
        ShadowOffsetY = ShadowOffsetY,
        ShadowBlur = ShadowBlur,
        Blend = Blend,
    };

    public void Normalize()
    {
        BackdropEnabled = BackdropEnabled;
        BackdropAlpha = Math.Clamp(BackdropAlpha, 0, 255);
        Padding = Math.Clamp(Padding, 0, 200);
        CornerRadius = Math.Clamp(CornerRadius, 0, 300);
        BorderEnabled = BorderEnabled;
        BorderStyle = Math.Clamp(BorderStyle, 0, DBDVibeHud.App.BorderStyleKind.Names.Length - 1);
        BorderWidth = Math.Clamp(BorderWidth, 1, 60);
        BorderAlpha = Math.Clamp(BorderAlpha, 0, 255);
        BorderOutset = Math.Clamp(BorderOutset, 0, 200);
        ShadowEnabled = ShadowEnabled;
        ShadowAlpha = Math.Clamp(ShadowAlpha, 0, 255);
        ShadowOffsetX = Math.Clamp(ShadowOffsetX, -300, 300);
        ShadowOffsetY = Math.Clamp(ShadowOffsetY, -300, 300);
        ShadowBlur = Math.Clamp(ShadowBlur, 0, 200);
        Blend = Blend == BlendKind.Multiply ? BlendKind.Multiply : BlendKind.SourceOver;
    }

    /// <summary>Цвет подложки с учётом прозрачности.</summary>
    public System.Drawing.Color BackdropColor => System.Drawing.Color.FromArgb(BackdropAlpha, System.Drawing.Color.FromArgb(BackdropColorArgb));

    /// <summary>Цвет обводки с учётом прозрачности.</summary>
    public System.Drawing.Color BorderColor => System.Drawing.Color.FromArgb(BorderAlpha, System.Drawing.Color.FromArgb(BorderColorArgb));

    /// <summary>Цвет тени с учётом прозрачности.</summary>
    public System.Drawing.Color ShadowColor => System.Drawing.Color.FromArgb(ShadowAlpha, System.Drawing.Color.FromArgb(ShadowColorArgb));
}