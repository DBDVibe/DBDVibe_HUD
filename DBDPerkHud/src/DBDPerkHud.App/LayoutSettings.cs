namespace DBDPerkHud.App;

/// <summary>Полные настройки одной выводимой панели (игроки 2..4).</summary>
public sealed class PanelConfig
{
    public float X { get; set; } = 0.5f;      // центр панели по X, в долях экрана
    public float Y { get; set; } = 0.1f;      // верх панели по Y, в долях экрана
    public float Scale { get; set; } = 1f;    // масштаб панели
    public int Animation { get; set; }        // 0=Fade, 1=Slide, 2=Pop
    public string SlideFrom { get; set; } = "top";
}

/// <summary>
/// Раскладка оверлея: регион вырезки строк scoreboard на экране (в долях) +
/// три панели (игроки 2, 3, 4). Заполняется в редакторе раскладки.
/// </summary>
public sealed class LayoutSettings
{
    // Регион захвата (где в игре лежит Tab-полоса из 4 строк), в долях экрана.
    public float CaptLeft { get; set; } = 0.3477f;
    public float CaptTop { get; set; } = 0.2208f;
    public float CaptWidth { get; set; } = 0.2523f;   // Right-Left: 0.6-0.3477
    public float CaptHeight { get; set; } = 0.3611f;  // 4 строки по 116 + шаги, до ~520px/1440
    public float RowHeightFrac { get; set; } = 0.0806f; // 116/1440
    public float RowStepFrac { get; set; } = 0.0903f;   // 130/1440
    public int Rows { get; set; } = 4;

    public List<PanelConfig> Panels { get; set; } = new()
    {
        new PanelConfig { X = 0.5f, Y = 0.06f },  // Игрок 2 — сверху по центру
        new PanelConfig { X = 0.5f, Y = 0.22f },
        new PanelConfig { X = 0.5f, Y = 0.38f },
    };
}