using System.Text.Json.Serialization;

namespace DBDPerkHud.Core.Calibration;

/// <summary>Прямоугольная область в пикселях.</summary>
public readonly record struct RectPx(int X, int Y, int W, int H);

/// <summary>
/// Профиль калибровки под (монитор, разрешение, UI scale). Хранит тройку рамок:
/// якорь, колонка портретов, сетка перков.
/// </summary>
public sealed class CalibrationProfile
{
    public string Id { get; set; } = "default";
    public string Monitor { get; set; } = "";
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }
    public float Scale { get; set; } = 1f;

    public RectPx Anchor { get; set; }
    public RectPx Portraits { get; set; }
    public RectPx Grid { get; set; }

    // Области расширенного scoreboard: ники, предмет/аддоны, подношение, карта.
    public RectPx Nicknames { get; set; }
    public RectPx ItemBox { get; set; }
    public RectPx OfferingBox { get; set; }
    public RectPx MapBox { get; set; }
    public int ItemCount { get; set; } = 1;       // предмет + (сколько слотов под аддоны)
    public int AddonCount { get; set; } = 2;

    public int GridRows { get; set; } = 4;
    public int GridCols { get; set; } = 3;

    // Шаг перков в ряду (горизонтальный) и между рядами игроков (вертикальный), в пикселях.
    // Если PerkStepX/PerkStepY == 0 — вычисляются из Grid (обычная равномерная сетка).
    public int PerkStepX { get; set; }
    public int PerkStepY { get; set; }
    /// <summary>Число перков в ряду у каждого игрока (ромбов). По умолчанию равно GridCols.</summary>
    public int PerkCount { get; set; }

    [JsonIgnore]
    public RectPx Roi
    {
        get
        {
            int x = Math.Min(Anchor.X, Math.Min(Portraits.X, Grid.X));
            int y = Math.Min(Anchor.Y, Math.Min(Portraits.Y, Grid.Y));
            int x2 = Math.Max(Anchor.X + Anchor.W, Math.Max(Portraits.X + Portraits.W, Grid.X + Grid.W));
            int y2 = Math.Max(Anchor.Y + Anchor.H, Math.Max(Portraits.Y + Portraits.H, Grid.Y + Grid.H));
            return new RectPx(x, y, x2 - x, y2 - y);
        }
    }

    public static CalibrationProfile Default(int screenW, int screenH, string monitor)
    {
        return new CalibrationProfile
        {
            Id = $"{screenW}x{screenH}",
            Monitor = monitor,
            ScreenWidth = screenW,
            ScreenHeight = screenH,
            // Ориентировочные значения для 16:9, уточняются калибровкой.
            Anchor = new RectPx(screenW * 38 / 100, screenH * 15 / 100, 48, 48),
            Portraits = new RectPx(screenW * 27 / 100, screenH * 21 / 100, 56, 320),
            Grid = new RectPx(screenW * 31 / 100, screenH * 21 / 100, 420, 320),
        };
    }
}