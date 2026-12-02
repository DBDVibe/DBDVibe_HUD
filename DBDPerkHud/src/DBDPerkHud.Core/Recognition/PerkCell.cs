namespace DBDPerkHud.Core.Recognition;

/// <summary>Идентификатор перка (ключ в манифесте пака).</summary>
public readonly record struct PerkId(string Id)
{
    public static PerkId Unknown { get; } = new("");
    public bool IsKnown => !string.IsNullOrEmpty(Id);
}

/// <summary>Состояние ячейки перка после распознавания.</summary>
public enum CellState
{
    Known,
    Empty,
    Unknown,
}

/// <summary>Результат распознавания одной ячейки.</summary>
public readonly record struct PerkCell(PerkId Id, CellState State, float Score, float Margin)
{
    public static PerkCell EmptyCell { get; } = new(PerkId.Unknown, CellState.Empty, 0f, 0f);
    public static PerkCell UnknownCell { get; } = new(PerkId.Unknown, CellState.Unknown, 0f, 0f);
}