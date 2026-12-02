namespace DBDPerkHud.App;

/// <summary>Одна выводимая панель (строка игрока из Tab).</summary>
public sealed class PanelConfig
{
    /// <summary>Подпись: «Пользователь», «Игрок 2»…</summary>
    public string Name { get; set; } = "";

    /// <summary>Центр панели по X, в долях экрана (0..1).</summary>
    public float X { get; set; } = 0.5f;

    /// <summary>Центр панели по Y, в долях экрана (0..1).</summary>
    public float Y { get; set; } = 0.1f;

    /// <summary>Масштаб панели (1 = исходный размер).</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>0 = Fade, 1 = Slide, 2 = Pop.</summary>
    public int Animation { get; set; }

    /// <summary>Откуда выезжает Slide: top/bottom/left/right.</summary>
    public string SlideFrom { get; set; } = "top";

    /// <summary>Панель не выводится (например, «Пользователь»).</summary>
    public bool Hidden { get; set; }
}

/// <summary>
/// Раскладка: зона строк scoreboard на экране (в долях) и 4 панели —
/// «Пользователь» (по умолчанию скрыт) и игроки 2–4.
/// </summary>
public sealed class LayoutSettings
{
    public float CaptLeft { get; set; } = 0.3477f;
    public float CaptTop { get; set; } = 0.2208f;
    public float CaptWidth { get; set; } = 0.2523f;
    public float CaptHeight { get; set; } = 0.3611f;
    public float RowHeightFrac { get; set; } = 0.0806f;
    public float RowStepFrac { get; set; } = 0.0903f;
    public int Rows { get; set; } = 4;

    public List<PanelConfig> Panels { get; set; } = DefaultPanels();

    public static List<PanelConfig> DefaultPanels() => new()
    {
        new PanelConfig { Name = "Пользователь", X = 0.5f, Y = 0.10f, Hidden = true },
        new PanelConfig { Name = "Игрок 2", X = 0.5f, Y = 0.26f },
        new PanelConfig { Name = "Игрок 3", X = 0.5f, Y = 0.42f },
        new PanelConfig { Name = "Игрок 4", X = 0.5f, Y = 0.58f },
    };

    /// <summary>
    /// Приводит список панелей к 4 элементам: [Пользователь, Игрок 2, 3, 4].
    /// Старые конфиги (3 панели без «Пользователя») получают скрытого Пользователя первым.
    /// </summary>
    public void Normalize()
    {
        Panels ??= DefaultPanels();
        var defaults = DefaultPanels();

        if (Panels.Count == 3 && Panels.All(p => !p.Name.StartsWith("Пользователь", StringComparison.Ordinal)))
        {
            // старый формат: только игроки 2..4
            Panels.Insert(0, defaults[0]);
        }

        while (Panels.Count < 4)
            Panels.Add(defaults[Panels.Count]);
        if (Panels.Count > 4)
            Panels.RemoveRange(4, Panels.Count - 4);

        for (int i = 0; i < Panels.Count; i++)
        {
            var p = Panels[i];
            if (string.IsNullOrWhiteSpace(p.Name))
                p.Name = defaults[i].Name;
            p.X = Math.Clamp(p.X, 0f, 1f);
            p.Y = Math.Clamp(p.Y, 0f, 1f);
            p.Scale = Math.Clamp(p.Scale <= 0 ? 1f : p.Scale, 0.5f, 2f);
            p.Animation = Math.Clamp(p.Animation, 0, 2);
            if (p.SlideFrom is not ("top" or "bottom" or "left" or "right"))
                p.SlideFrom = "top";
        }

        // Первый (Пользователь) скрыт по умолчанию.
        if (Panels[0].Name.StartsWith("Пользователь", StringComparison.Ordinal) && Panels.Skip(1).All(p => p.Hidden))
            Panels[0].Hidden = true;
    }

    public LayoutSettings Clone() => new()
    {
        CaptLeft = CaptLeft, CaptTop = CaptTop,
        CaptWidth = CaptWidth, CaptHeight = CaptHeight,
        RowHeightFrac = RowHeightFrac, RowStepFrac = RowStepFrac,
        Rows = Rows,
        Panels = Panels.Select(p => new PanelConfig
        {
            Name = p.Name, X = p.X, Y = p.Y, Scale = p.Scale,
            Animation = p.Animation, SlideFrom = p.SlideFrom, Hidden = p.Hidden,
        }).ToList(),
    };
}