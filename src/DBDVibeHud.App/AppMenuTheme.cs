using System.Drawing;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>Цвета контекстных меню в стилистике приложения: тёмный фон,
/// акцентная красная подсветка пункта вместо системной синей.</summary>
internal sealed class AppMenuColorTable : ProfessionalColorTable
{
    private static readonly Color Card = Color.FromArgb(20, 20, 28);
    private static readonly Color Accent = Color.FromArgb(226, 59, 59);
    private static readonly Color Line = Color.FromArgb(38, 38, 51);
    private static readonly Color Hover = Color.FromArgb(32, 32, 44);

    public override Color ToolStripDropDownBackground => Card;
    public override Color MenuItemSelected => Accent;
    public override Color MenuItemSelectedGradientBegin => Accent;
    public override Color MenuItemSelectedGradientEnd => Accent;
    public override Color MenuItemBorder => Accent;
    public override Color MenuBorder => Line;
    public override Color MenuItemPressedGradientBegin => Hover;
    public override Color MenuItemPressedGradientEnd => Hover;
    // Левая колонка под иконки больше не серая полоса — в цвет фона меню.
    public override Color ImageMarginGradientBegin => Card;
    public override Color ImageMarginGradientMiddle => Card;
    public override Color ImageMarginGradientEnd => Card;
    public override Color SeparatorDark => Line;
    public override Color SeparatorLight => Line;
}

/// <summary>Рендерер меню с цветами приложения.</summary>
internal sealed class AppMenuRenderer : ToolStripProfessionalRenderer
{
    public AppMenuRenderer() : base(new AppMenuColorTable())
    {
    }
}
