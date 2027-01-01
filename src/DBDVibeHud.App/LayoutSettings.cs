using System.Drawing;

namespace DBDVibeHud.App;

/// <summary>Типы анимаций появления/исчезания.</summary>
public static class AnimKind
{
    public const int None = 0;
    public const int Fade = 1;
    public const int Slide = 2;
    public const int Pop = 3;
    public const int Zoom3D = 4;
    public const int Glitch = 5;
    public const int Stars = 6;
    public const int Sparks = 7;
    public const int Smoke = 8;
    // Новые (добавлены: вращение/импульс/блик/разворот/тряска).
    public const int Spin = 9;
    public const int Impulse = 10;
    public const int Shine = 11;
    public const int Flip = 12;
    public const int Shake = 13;

    public static readonly string[] Names =
    {
        "Нет (мгновенно)", "Fade", "Slide", "Pop", "Zoom 3D",
        "Glitch", "Звёзды", "Искры", "Дым",
        "Вращение", "Импульс", "Блик", "Разворот", "Тряска",
    };

    public static string Name(int kind) =>
        kind >= 0 && kind < Names.Length ? Names[kind] : Names[0];

    public static bool HasParticles(int kind) => kind is Stars or Sparks or Smoke;
}

/// <summary>Дополнительный эффект панели/области (применяется в композиции с основным AnimShow/AnimHide).</summary>
public sealed class PanelEffect
{
    /// <summary>Вид эффекта (AnimKind).</summary>
    public int Kind { get; set; } = AnimKind.None;

    /// <summary>Направление Slide (для Slide-эффекта).</summary>
    public string SlideFrom { get; set; } = "top";

    /// <summary>Сила эффекта: 0..100 (100 — максимально выраженный).</summary>
    public int Intensity { get; set; } = 100;

    /// <summary>Длительность фазы эффекта, мс (по умолчанию — как у панели).</summary>
    public int ShowDurationMs { get; set; } = 0;

    /// <summary>Скорость фазы эффекта: 0..100 (100 — мгновенно; по умолчанию — как у панели).</summary>
    public int ShowSpeed { get; set; } = 0;

    public PanelEffect Clone() => new()
    {
        Kind = Kind,
        SlideFrom = SlideFrom,
        Intensity = Intensity,
        ShowDurationMs = ShowDurationMs,
        ShowSpeed = ShowSpeed,
    };
}

/// <summary>Панель игрока (строка из Tab) и её вывод на экран.</summary>
public sealed class PanelConfig
{
    public string Name { get; set; } = "";

    /// <summary>Центр по X, в долях экрана.</summary>
    public float X { get; set; } = 0.5f;

    /// <summary>Центр по Y, в долях экрана.</summary>
    public float Y { get; set; } = 0.1f;

    public float Scale { get; set; } = 1f;

    /// <summary>Масштаб зоны захвата (кропа) — независим от Scale (масштаба вывода).</summary>
    public float CaptScale { get; set; } = 1f;

    /// <summary>Явная ширина вывода на экране, px (0 — автоматически по Scale).</summary>
    public int OutW { get; set; }

    /// <summary>Явная высота вывода на экране, px (0 — автоматически по Scale).</summary>
    public int OutH { get; set; }

    /// <summary>Ширина вывода в долях эталонной ширины профиля (0 — использовать OutW).</summary>
    public float OutWFrac { get; set; }

    /// <summary>Высота вывода в долях эталонной высоты профиля (0 — использовать OutH).</summary>
    public float OutHFrac { get; set; }

    public int OutPixelsW(int refW) => OutWFrac > 0 ? Math.Max(1, (int)Math.Round(OutWFrac * refW)) : OutW;
    public int OutPixelsH(int refH) => OutHFrac > 0 ? Math.Max(1, (int)Math.Round(OutHFrac * refH)) : OutH;

    public void SetOutPixels(int w, int h, int refW, int refH)
    {
        OutW = w;
        OutH = h;
        OutWFrac = refW > 0 && w > 0 ? (float)w / refW : 0f;
        OutHFrac = refH > 0 && h > 0 ? (float)h / refH : 0f;
    }

    /// <summary>Анимация появления (AnimKind); по умолчанию Slide — самая настраиваемая и стабильная.</summary>
    public int AnimShow { get; set; } = AnimKind.Slide;

    /// <summary>Анимация исчезания (AnimKind).</summary>
    public int AnimHide { get; set; } = AnimKind.Fade;

    /// <summary>Длительность появления, мс.</summary>
    public int ShowDurationMs { get; set; } = 400;

    /// <summary>Скорость появления: 0..100 (100 — мгновенно).</summary>
    public int ShowSpeed { get; set; } = 50;

    /// <summary>Длительность исчезания, мс.</summary>
    public int HideDurationMs { get; set; } = 400;

    /// <summary>Скорость исчезания: 0..100 (100 — мгновенно).</summary>
    public int HideSpeed { get; set; } = 50;

    public string SlideFrom { get; set; } = "top";

    /// <summary>Направление Slide при исчезании (в какую сторону «улетает» панель).</summary>
    public string HideSlideFrom { get; set; } = "top";

    /// <summary>Дополнительные эффекты появления (композиция с AnimShow).</summary>
    public List<PanelEffect> ShowExtras { get; set; } = new();

    /// <summary>Дополнительные эффекты исчезания (композиция с AnimHide).</summary>
    public List<PanelEffect> HideExtras { get; set; } = new();

    public bool Hidden { get; set; }

    /// <summary>Настройки рамки (подложка/обводка/скругление/тень) этого объекта.</summary>
    public FrameStyle Frame { get; set; } = new();

    /// <summary>Старое поле (единая анимация); используется только для миграции.</summary>
    public int Animation { get; set; }
}

/// <summary>Формы зоны захвата (AreaConfig.Shape).</summary>
public static class AreaShape
{
    public const int Rectangle = 0;
    public const int Rhombus = 1;      // ромб (45°)
    public const int Circle = 2;       // круг
    public const int Hexagon = 3;      // шестиугольник
    public const int Square = 4;       // квадрат (1:1)

    /// <summary>Отношение ширины к высоте правильного стоячего шестиугольника (√3/2).</summary>
    public const float HexRatio = 0.8660254f;

    /// <summary>Правильное отношение ширины к высоте формы; 0 — прямоугольник (любое).</summary>
    public static float Aspect(int shape) => shape switch
    {
        Rhombus or Circle or Square => 1f,
        Hexagon => HexRatio,
        _ => 0f,
    };

    /// <summary>Вписывает в rect центрированный прямоугольник с правильными пропорциями формы.
    /// Используется при переключении формы: зона подгоняется под новый вид (круг/квадрат/ромб —
    /// 1:1, гекс — 0.866×H), чтобы форма не искажалась исходным прямоугольником. Для Rectangle
    /// возвращает rect как есть. При ресайзе форма меняется свободно вместе с прямоугольником
    /// зоны (Shift сохраняет идеальные пропорции).</summary>
    public static RectangleF Fit(int shape, RectangleF rect)
    {
        float aspect = Aspect(shape);
        if (aspect <= 0f || rect.Width <= 0 || rect.Height <= 0)
            return rect;
        float h = Math.Min(rect.Height, rect.Width / aspect);
        float w = h * aspect;
        return new RectangleF(rect.X + (rect.Width - w) / 2f,
            rect.Y + (rect.Height - h) / 2f, w, h);
    }
}

/// <summary>Отдельная прямоугольная область снимка (например, подношение киллера).</summary>
public sealed class AreaConfig
{
    /// <summary>Форма области: AreaShape (0=прямоугольник, 1=ромб, 2=круг, 3=шестиугольник, 4=квадрат).</summary>
    public int Shape { get; set; }

    /// <summary>Имя области (для ручных зон; уникальное, редактируется пользователем).</summary>
    public string Name { get; set; } = "";

    /// <summary>Зона создана в режиме «Панели» (true) или в «Фигурах» (false). Зоны каждого
    /// режима видны и выводятся только в своём режиме — списки не смешиваются.</summary>
    public bool PanelMode { get; set; }

    /// <summary>Считывать и показывать область.</summary>
    public bool Enabled { get; set; }

    /// <summary>Показывать панель вывода этой зоны (независимо от захвата).</summary>
    public bool ShowOutput { get; set; } = true;

    // Зона на экране (доли). По умолчанию — компактный квадрат ~57×57 px на 2560×1440.
    public float CaptLeft { get; set; } = 0.62f;
    public float CaptTop { get; set; } = 0.2f;
    public float CaptWidth { get; set; } = 0.0223f;
    public float CaptHeight { get; set; } = 0.0396f;

    // Вывод на экран: центр по X/Y (доли) и масштаб.
    public float X { get; set; } = 0.92f;
    public float Y { get; set; } = 0.85f;
    public float Scale { get; set; } = 1f;

    /// <summary>Масштаб зоны захвата (кропа): во сколько раз увеличить кроп перед выводом.
    /// Независим от Scale (масштаба вывода).</summary>
    public float CaptScale { get; set; } = 1f;

    /// <summary>Явная ширина вывода, px (0 — авто).</summary>
    public int OutW { get; set; }

    /// <summary>Явная высота вывода, px (0 — авто).</summary>
    public int OutH { get; set; }

    /// <summary>Ширина вывода в долях эталонной ширины профиля (0 — использовать OutW).</summary>
    public float OutWFrac { get; set; }

    /// <summary>Высота вывода в долях эталонной высоты профиля (0 — использовать OutH).</summary>
    public float OutHFrac { get; set; }

    public int OutPixelsW(int refW) => OutWFrac > 0 ? Math.Max(1, (int)Math.Round(OutWFrac * refW)) : OutW;
    public int OutPixelsH(int refH) => OutHFrac > 0 ? Math.Max(1, (int)Math.Round(OutHFrac * refH)) : OutH;

    /// <summary>Задаёт размер вывода в px и запоминает его долей эталонного разрешения.</summary>
    public void SetOutPixels(int w, int h, int refW, int refH)
    {
        OutW = w;
        OutH = h;
        OutWFrac = refW > 0 && w > 0 ? (float)w / refW : 0f;
        OutHFrac = refH > 0 && h > 0 ? (float)h / refH : 0f;
    }

    public int AnimShow { get; set; } = AnimKind.Slide;
    public int AnimHide { get; set; } = AnimKind.Fade;

    /// <summary>Длительность появления, мс.</summary>
    public int ShowDurationMs { get; set; } = 400;

    /// <summary>Скорость появления: 0..100 (100 — мгновенно).</summary>
    public int ShowSpeed { get; set; } = 50;

    /// <summary>Длительность исчезания, мс.</summary>
    public int HideDurationMs { get; set; } = 400;

    /// <summary>Скорость исчезания: 0..100 (100 — мгновенно).</summary>
    public int HideSpeed { get; set; } = 50;

    /// <summary>Дополнительные эффекты появления (композиция с AnimShow).</summary>
    public List<PanelEffect> ShowExtras { get; set; } = new();

    /// <summary>Дополнительные эффекты исчезания (композиция с AnimHide).</summary>
    public List<PanelEffect> HideExtras { get; set; } = new();

    /// <summary>Направление Slide при появлении области.</summary>
    public string SlideFrom { get; set; } = "top";

    /// <summary>Направление Slide при исчезании области.</summary>
    public string HideSlideFrom { get; set; } = "top";

    /// <summary>Настройки рамки (подложка/обводка/скругление/тень) этой области.</summary>
    public FrameStyle Frame { get; set; } = new();

    public AreaConfig Clone() => new()
    {
        Shape = Shape,
        Name = Name,
        PanelMode = PanelMode,
        Enabled = Enabled,
        ShowOutput = ShowOutput,
        CaptLeft = CaptLeft, CaptTop = CaptTop, CaptWidth = CaptWidth, CaptHeight = CaptHeight,
        X = X, Y = Y, Scale = Scale, CaptScale = CaptScale, OutW = OutW, OutH = OutH,
        OutWFrac = OutWFrac, OutHFrac = OutHFrac,
        AnimShow = AnimShow, AnimHide = AnimHide,
        ShowDurationMs = ShowDurationMs, ShowSpeed = ShowSpeed,
        HideDurationMs = HideDurationMs, HideSpeed = HideSpeed,
        SlideFrom = SlideFrom, HideSlideFrom = HideSlideFrom,
        ShowExtras = ShowExtras.Select(e => e.Clone()).ToList(),
        HideExtras = HideExtras.Select(e => e.Clone()).ToList(),
        Frame = Frame.Clone(),
    };
}

/// <summary>
/// Раскладка: область всех выживших (4 строки Tab), 4 панели игроков
/// («Пользователь» скрыт по умолчанию) и отдельная область подношения киллера.
/// </summary>
public sealed class LayoutSettings
{
    // Область всех выживших (4 строки).
    public float CaptLeft { get; set; } = 0.3477f;
    public float CaptTop { get; set; } = 0.2208f;
    public float CaptWidth { get; set; } = 0.2523f;
    public float CaptHeight { get; set; } = 0.3611f;
    public float RowHeightFrac { get; set; } = 0.0806f;
    public float RowStepFrac { get; set; } = 0.0903f;
    public int Rows { get; set; } = 4;

    /// <summary>Настройки рамки зоны «Область всех выживших» (общий стиль для 4 строк).</summary>
    public FrameStyle SurvivorsFrame { get; set; } = new();

    public List<PanelConfig> Panels { get; set; } = DefaultPanels();

    /// <summary>Непрозрачность панелей (0..1), привязана к профилю.</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>Сколько миллисекунд панель видна после показа (0 — не скрывать), привязано к профилю.</summary>
    public int ShowDurationMs { get; set; } = 5000;

    /// <summary>Непрозрачность в режиме «Авто» (null — как Opacity).</summary>
    public float? AutoOpacity { get; set; }

    /// <summary>Непрозрачность в режиме «Ручное» (null — как Opacity).</summary>
    public float? ManualOpacity { get; set; }

    /// <summary>Показ на экране в режиме «Авто», мс (null — как ShowDurationMs).</summary>
    public int? AutoShowDurationMs { get; set; }

    /// <summary>Показ на экране в режиме «Ручное», мс (null — как ShowDurationMs).</summary>
    public int? ManualShowDurationMs { get; set; }

    /// <summary>Действующая непрозрачность с учётом режима зоны (Авто/Ручное).</summary>
    public float EffectiveOpacity =>
        Math.Clamp((ZoneMode == 1 ? ManualOpacity : AutoOpacity) ?? Opacity, 0.05f, 1f);

    /// <summary>Действующее время показа с учётом режима зоны (0 — не скрывать).</summary>
    public int EffectiveShowDurationMs =>
        (ZoneMode == 1 ? ManualShowDurationMs : AutoShowDurationMs) ?? ShowDurationMs;

    /// <summary>Сколько раз подряд проигрывать HUD после одного запуска показа (1 = один раз).</summary>
    public int ShowRepeats { get; set; } = 1;

    /// <summary>Эталонное разрешение профиля: доли вывода считаются от него.</summary>
    public int RefW { get; set; } = 2560;
    public int RefH { get; set; } = 1440;

    /// <summary>Резкость вывода (unsharp mask), 0..100; 0 — выключено.</summary>
    public int Sharpness { get; set; } = 20;

    /// <summary>Ресемплер вывода: 0 — бикубик (GDI+), 1 — Lanczos.</summary>
    public int Resampler { get; set; }

    /// <summary>Метод резкости: 0 — unsharp mask, 1 — CAS (contrast adaptive).</summary>
    public int SharpMode { get; set; }

    /// <summary>Подношение киллера — отдельный квадрат снимка.</summary>
    public AreaConfig KillerOffering { get; set; } = new();

    /// <summary>Ваше подношение (выжившего) — отдельный квадрат снимка; по умолчанию выключено.</summary>
    public AreaConfig MyOffering { get; set; } = new() { Enabled = false };

    /// <summary>
    /// Карта (название локации на экране Tab). Захват — снизу по центру; показ — сверху у края.
    /// По умолчанию выключено.
    /// </summary>
    public AreaConfig MapZone { get; set; } = new()
    {
        Enabled = false,
        CaptLeft = 0.30f,
        CaptTop = 0.91f,
        CaptWidth = 0.20f,
        CaptHeight = 0.045f,
        X = 0.5f,
        Y = 0.07f,
        Scale = 1f,
    };

    /// <summary>Показывать ли рамку зоны «Область всех выживших» на канвасе редактора.</summary>
    public bool ShowSurvivorsZone { get; set; } = true;
    /// <summary>Показывать ли рамку зоны «Подношение киллера» на канвасе редактора.</summary>
    public bool ShowKillerZone { get; set; } = true;
    /// <summary>Показывать ли рамку зоны «Ваше подношение» на канвасе редактора.</summary>
    public bool ShowMyZone { get; set; } = true;
    /// <summary>Показывать ли рамку зоны «Карта» на канвасе редактора.</summary>
    public bool ShowMapZone { get; set; } = true;

    /// <summary>Режим зоны выживших: 0 — Авто (нарезка по строкам), 1 — Ручное (список ManualZones).</summary>
    public int ZoneMode { get; set; }

    /// <summary>Ручные зоны (при ZoneMode=1): каждая — свой кроп, имя, настройки вида/вывода.</summary>
    public List<AreaConfig> ManualZones { get; set; } = new();

    /// <summary>Одноразовая миграция выполнена: навязанная белая обводка снята с ручных зон.</summary>
    public bool FrameForcedBorderCleared { get; set; }

    /// <summary>Нормализует Frame у MapZone и SurvivorsFrame.</summary>
    private void NormalizeFrames()
    {
        MapZone.Frame ??= new FrameStyle();
        MapZone.Frame.Normalize();
        SurvivorsFrame ??= new FrameStyle();
        SurvivorsFrame.Normalize();
    }

    /// <summary>Индекс константы режима: ручная зона с данным индексом (или null).</summary>
    public AreaConfig? ManualZoneAt(int manualIndex)
    {
        int i = manualIndex;
        return ManualZones != null && i >= 0 && i < ManualZones.Count ? ManualZones[i] : null;
    }

    /// <summary>Есть ли в раскладке хотя бы одна ручная зона «Фигур» (PanelMode=false).</summary>
    public bool HasFigureZone => ManualZones != null && ManualZones.Any(z => !z.PanelMode);

    /// <summary>Новая ручная зона со стандартной геометрией (как кнопка «+ Создать зону»).</summary>
    public static AreaConfig NewManualZone(int number, bool panelMode) => new()
    {
        Name = Loc.T("Зона") + " " + number,
        PanelMode = panelMode,
        Enabled = true,
        ShowOutput = true,
        CaptLeft = 0.4f,
        CaptTop = 0.4f,
        CaptWidth = 0.2f,
        CaptHeight = 0.12f,
        X = 0.62f,
        Y = 0.5f,
        Scale = 1f,
        AnimShow = AnimKind.Slide,
        AnimHide = AnimKind.Fade,
        Frame = new FrameStyle { BackdropEnabled = false },
    };

    /// <summary>Добавляет заготовку зоны, если выбран ручной режим «Фигуры», а зон «Фигур» нет.
    /// Иначе профиль в «Фигурах» пустой: на холсте и при воспроизведении ничего нет.
    /// Возвращает true, если зона добавлена.</summary>
    public bool EnsureFigureZone()
    {
        if (ZoneMode != 1 || HasFigureZone)
            return false;
        ManualZones ??= new List<AreaConfig>();
        ManualZones.Add(NewManualZone(ManualZones.Count + 1, panelMode: false));
        return true;
    }

    public static List<PanelConfig> DefaultPanels() => new()
    {
        new PanelConfig { Name = "Игрок 1", X = 0.5f, Y = 0.10f, Hidden = true },
        new PanelConfig { Name = "Игрок 2", X = 0.5f, Y = 0.26f },
        new PanelConfig { Name = "Игрок 3", X = 0.5f, Y = 0.42f },
        new PanelConfig { Name = "Игрок 4", X = 0.5f, Y = 0.58f },
    };

    /// <summary>Приводит конфиг к актуальному виду (4 панели, миграция старых анимаций).</summary>
    public void Normalize()
    {
        Panels ??= DefaultPanels();
        var defaults = DefaultPanels();
        Opacity = Math.Clamp(Opacity <= 0 ? 1f : Opacity, 0.05f, 1f);
        ShowDurationMs = Math.Clamp(ShowDurationMs, 0, 600000);
        if (AutoOpacity is float ao) AutoOpacity = Math.Clamp(ao, 0.05f, 1f);
        if (ManualOpacity is float mo) ManualOpacity = Math.Clamp(mo, 0.05f, 1f);
        if (AutoShowDurationMs is int av) AutoShowDurationMs = Math.Clamp(av, 0, 600000);
        if (ManualShowDurationMs is int mv) ManualShowDurationMs = Math.Clamp(mv, 0, 600000);

        if (Panels.Count == 3 && Panels.All(p => !p.Name.StartsWith("Пользователь", StringComparison.Ordinal)))
            Panels.Insert(0, defaults[0]);

        while (Panels.Count < 4)
            Panels.Add(defaults[Panels.Count]);
        if (Panels.Count > 4)
            Panels.RemoveRange(4, Panels.Count - 4);

        for (int i = 0; i < Panels.Count; i++)
        {
            var p = Panels[i];
            if (string.IsNullOrWhiteSpace(p.Name))
                p.Name = defaults[i].Name;

            // Миграция старого единого поля Animation (0=Fade,1=Slide,2=Pop).
            if (p.Animation != 0)
            {
                int mapped = p.Animation switch
                {
                    1 => AnimKind.Slide,
                    2 => AnimKind.Pop,
                    _ => AnimKind.Fade,
                };
                if (p.AnimShow == AnimKind.Fade && p.AnimHide == AnimKind.Fade)
                {
                    p.AnimShow = mapped;
                    p.AnimHide = mapped;
                }
                p.Animation = 0;
            }

            p.X = Math.Clamp(p.X, 0f, 1f);
            p.Y = Math.Clamp(p.Y, 0f, 1f);
            p.Scale = Math.Clamp(p.Scale <= 0 ? 1f : p.Scale, 0.5f, 2f);
            p.OutW = Math.Clamp(p.OutW, 0, 4000);
            p.OutH = Math.Clamp(p.OutH, 0, 4000);
            p.AnimShow = Math.Clamp(p.AnimShow, 0, AnimKind.Names.Length - 1);
            p.AnimHide = Math.Clamp(p.AnimHide, 0, AnimKind.Names.Length - 1);
            p.ShowDurationMs = Math.Clamp(p.ShowDurationMs, 0, 5000);
            p.HideDurationMs = Math.Clamp(p.HideDurationMs, 0, 5000);
            p.ShowSpeed = Math.Clamp(p.ShowSpeed, 0, 100);
            p.HideSpeed = Math.Clamp(p.HideSpeed, 0, 100);
            if (p.SlideFrom is not ("top" or "bottom" or "left" or "right"))
                p.SlideFrom = "top";
            if (string.IsNullOrWhiteSpace(p.HideSlideFrom)
                || p.HideSlideFrom is not ("top" or "bottom" or "left" or "right"))
                p.HideSlideFrom = p.SlideFrom;
            p.ShowExtras ??= new List<PanelEffect>();
            p.HideExtras ??= new List<PanelEffect>();
            p.Frame ??= new FrameStyle();
            p.Frame.Normalize();
            foreach (var e in p.ShowExtras.Concat(p.HideExtras))
            {
                e.Kind = Math.Clamp(e.Kind, 0, AnimKind.Names.Length - 1);
                if (e.SlideFrom is not ("top" or "bottom" or "left" or "right"))
                    e.SlideFrom = "top";
            }
        }

        KillerOffering ??= new AreaConfig();
        var k = KillerOffering;

        // Миграция старого дефолта 8%×8% (гигантский квадрат) → компактное подношение.
        if (Math.Abs(k.CaptWidth - 0.08f) < 0.0005f && Math.Abs(k.CaptHeight - 0.08f) < 0.0005f)
        {
            k.CaptWidth = 0.0223f;
            k.CaptHeight = 0.0396f;
        }

        k.CaptLeft = Math.Clamp(k.CaptLeft, 0f, 1f);
        k.CaptTop = Math.Clamp(k.CaptTop, 0f, 1f);
        k.CaptWidth = Math.Clamp(k.CaptWidth, 0.005f, 1f);
        k.CaptHeight = Math.Clamp(k.CaptHeight, 0.005f, 1f);
        k.X = Math.Clamp(k.X, 0f, 1f);
        k.Y = Math.Clamp(k.Y, 0f, 1f);
        k.Scale = Math.Clamp(k.Scale <= 0 ? 1f : k.Scale, 0.5f, 3f);
        k.CaptScale = Math.Clamp(k.CaptScale <= 0 ? 1f : k.CaptScale, 0.25f, 4f);
        k.OutW = Math.Clamp(k.OutW, 0, 4000);
        k.OutH = Math.Clamp(k.OutH, 0, 4000);
        k.AnimShow = Math.Clamp(k.AnimShow, 0, AnimKind.Names.Length - 1);
        k.AnimHide = Math.Clamp(k.AnimHide, 0, AnimKind.Names.Length - 1);
        k.ShowDurationMs = Math.Clamp(k.ShowDurationMs, 0, 5000);
        k.HideDurationMs = Math.Clamp(k.HideDurationMs, 0, 5000);
        k.ShowSpeed = Math.Clamp(k.ShowSpeed, 0, 100);
        k.HideSpeed = Math.Clamp(k.HideSpeed, 0, 100);
        k.Frame ??= new FrameStyle();
        k.Frame.Normalize();

        // Третья область «Ваше подношение»: включается пользователем, клонируем настройки килера.
        MyOffering ??= new AreaConfig { Enabled = false };
        var m = MyOffering;
        if (m.CaptWidth <= 0.001f && m.CaptHeight <= 0.001f)
        {
            m.CaptLeft = k.CaptLeft;
            m.CaptTop = k.CaptTop;
            m.CaptWidth = k.CaptWidth;
            m.CaptHeight = k.CaptHeight;
            m.X = k.X;
            m.Y = k.Y - 0.12f;
            m.Scale = k.Scale;
            m.CaptScale = k.CaptScale;
            m.OutW = k.OutW;
            m.OutH = k.OutH;
            m.AnimShow = k.AnimShow;
            m.AnimHide = k.AnimHide;
            m.ShowDurationMs = k.ShowDurationMs;
            m.ShowSpeed = k.ShowSpeed;
            m.HideDurationMs = k.HideDurationMs;
            m.HideSpeed = k.HideSpeed;
        }
        m.CaptLeft = Math.Clamp(m.CaptLeft, 0f, 1f);
        m.CaptTop = Math.Clamp(m.CaptTop, 0f, 1f);
        m.CaptWidth = Math.Clamp(m.CaptWidth, 0.005f, 1f);
        m.CaptHeight = Math.Clamp(m.CaptHeight, 0.005f, 1f);
        m.X = Math.Clamp(m.X, 0f, 1f);
        m.Y = Math.Clamp(m.Y, 0f, 1f);
        m.Scale = Math.Clamp(m.Scale <= 0 ? 1f : m.Scale, 0.5f, 3f);
        m.CaptScale = Math.Clamp(m.CaptScale <= 0 ? 1f : m.CaptScale, 0.25f, 4f);
        m.OutW = Math.Clamp(m.OutW, 0, 4000);
        m.OutH = Math.Clamp(m.OutH, 0, 4000);
        m.AnimShow = Math.Clamp(m.AnimShow, 0, AnimKind.Names.Length - 1);
        m.AnimHide = Math.Clamp(m.AnimHide, 0, AnimKind.Names.Length - 1);
        m.ShowDurationMs = Math.Clamp(m.ShowDurationMs, 0, 5000);
        m.HideDurationMs = Math.Clamp(m.HideDurationMs, 0, 5000);
        m.ShowSpeed = Math.Clamp(m.ShowSpeed, 0, 100);
        m.HideSpeed = Math.Clamp(m.HideSpeed, 0, 100);
        m.Frame ??= new FrameStyle();
        m.Frame.Normalize();

        if (Panels[0].Name.StartsWith("Пользователь", StringComparison.Ordinal) && Panels.Skip(1).All(p => p.Hidden))
            Panels[0].Hidden = true;

        // «Пользователь» → «Игрок 1» (единое именование панелей).
        if (Panels.Count > 0 && Panels[0].Name.StartsWith("Пользователь", StringComparison.Ordinal))
            Panels[0].Name = "Игрок 1";

        ZoneMode = ZoneMode == 1 ? 1 : 0;
        ManualZones ??= new List<AreaConfig>();
        foreach (var z in ManualZones)
        {
            z.Enabled = true;
            z.CaptLeft = Math.Clamp(z.CaptLeft, 0f, 1f);
            z.CaptTop = Math.Clamp(z.CaptTop, 0f, 1f);
            z.CaptWidth = Math.Clamp(z.CaptWidth, 0.005f, 1f);
            z.CaptHeight = Math.Clamp(z.CaptHeight, 0.005f, 1f);
            z.X = Math.Clamp(z.X, 0f, 1f);
            z.Y = Math.Clamp(z.Y, 0f, 1f);
            z.Scale = Math.Clamp(z.Scale <= 0 ? 1f : z.Scale, 0.5f, 3f);
            z.CaptScale = Math.Clamp(z.CaptScale <= 0 ? 1f : z.CaptScale, 0.25f, 4f);
            z.OutW = Math.Clamp(z.OutW, 0, 4000);
            z.OutH = Math.Clamp(z.OutH, 0, 4000);
            if (string.IsNullOrWhiteSpace(z.Name))
                z.Name = "Зона";
            z.Frame ??= new FrameStyle();
            z.Frame.Normalize();
            // Миграция: ручные зоны, созданные до появления стиля рамки, не имели
            // BorderEnabled — включаем его, чтобы в редакторе и рантайме вывод
            // показывал обводку так же, как зоны, созданные сейчас.
            // BorderEnabled НЕ форсируем: иначе у каждой ручной зоны появляется
            // лишняя белая обводка поверх обычного контура, а выключенная
            // пользователем рамка снова включается при каждом Normalize.

        }

        // Одноразово снимаем белую обводку, которую раньше принудительно включали всем
        // ручным зонам (ровно дефолтный стиль: белая, сплошная, 2px, alpha 180).
        // Явно настроенные пользователем рамки (другой цвет/толщина/стиль) не трогаем.
        if (!FrameForcedBorderCleared)
        {
            foreach (var z in ManualZones)
            {
                var f = z.Frame ??= new FrameStyle();
                if (f.BorderEnabled
                    && f.BorderStyle == BorderStyleKind.Solid
                    && f.BorderWidth == 2
                    && f.BorderColorArgb == unchecked((int)0xFFFFFFFF)
                    && f.BorderAlpha == 180
                    && f.BorderOutset == 0
                    && !f.ShadowEnabled)
                    f.BorderEnabled = false;
            }
            FrameForcedBorderCleared = true;
        }

        RefW = RefW <= 0 ? 2560 : RefW;
        RefH = RefH <= 0 ? 1440 : RefH;
        Sharpness = Math.Clamp(Sharpness, 0, 100);
        Resampler = Resampler == 1 ? 1 : 0;
        SharpMode = SharpMode == 1 ? 1 : 0;
        foreach (var a in ManualZones) MigrateOut(a);
        MigrateOut(KillerOffering);
        MigrateOut(MyOffering);
        MigrateOut(MapZone);
        foreach (var p in Panels) MigrateOut(p);

        NormalizeFrames();
    }

    /// <summary>Старые профили: размер в px → доля эталонного разрешения (миграция).</summary>
    private void MigrateOut(AreaConfig a)
    {
        if (a == null) return;
        if (a.OutWFrac <= 0 && a.OutW > 0) a.OutWFrac = (float)a.OutW / RefW;
        if (a.OutHFrac <= 0 && a.OutH > 0) a.OutHFrac = (float)a.OutH / RefH;
    }

    private void MigrateOut(PanelConfig p)
    {
        if (p == null) return;
        if (p.OutWFrac <= 0 && p.OutW > 0) p.OutWFrac = (float)p.OutW / RefW;
        if (p.OutHFrac <= 0 && p.OutH > 0) p.OutHFrac = (float)p.OutH / RefH;
    }

    public LayoutSettings Clone() => new()
    {
        CaptLeft = CaptLeft, CaptTop = CaptTop,
        CaptWidth = CaptWidth, CaptHeight = CaptHeight,
        RowHeightFrac = RowHeightFrac, RowStepFrac = RowStepFrac,
        Rows = Rows,
        SurvivorsFrame = SurvivorsFrame?.Clone() ?? new FrameStyle(),
        Opacity = Opacity, ShowDurationMs = ShowDurationMs,
        AutoOpacity = AutoOpacity, ManualOpacity = ManualOpacity,
        AutoShowDurationMs = AutoShowDurationMs, ManualShowDurationMs = ManualShowDurationMs,
        RefW = RefW, RefH = RefH, Sharpness = Sharpness, Resampler = Resampler, SharpMode = SharpMode,
        ShowRepeats = ShowRepeats,
        ZoneMode = ZoneMode,
        FrameForcedBorderCleared = FrameForcedBorderCleared,
        ManualZones = ManualZones?.Select(z => z.Clone()).ToList() ?? new List<AreaConfig>(),
        KillerOffering = KillerOffering.Clone(),
        MyOffering = MyOffering.Clone(),
        MapZone = MapZone.Clone(),
        ShowSurvivorsZone = ShowSurvivorsZone,
        ShowKillerZone = ShowKillerZone,
        ShowMyZone = ShowMyZone,
        ShowMapZone = ShowMapZone,
        Panels = Panels.Select(p => new PanelConfig
        {
            Name = p.Name, X = p.X, Y = p.Y, Scale = p.Scale, CaptScale = p.CaptScale,
            OutW = p.OutW, OutH = p.OutH, OutWFrac = p.OutWFrac, OutHFrac = p.OutHFrac,
            AnimShow = p.AnimShow, AnimHide = p.AnimHide,
            ShowDurationMs = p.ShowDurationMs, ShowSpeed = p.ShowSpeed,
            HideDurationMs = p.HideDurationMs, HideSpeed = p.HideSpeed,
            SlideFrom = p.SlideFrom, Hidden = p.Hidden,
            HideSlideFrom = p.HideSlideFrom,
            Frame = p.Frame?.Clone() ?? new FrameStyle(),
            ShowExtras = p.ShowExtras.Select(e => e.Clone()).ToList(),
            HideExtras = p.HideExtras.Select(e => e.Clone()).ToList(),
        }).ToList(),
    };
}