using DBDPerkHud.Core.Calibration;

namespace DBDPerkHud.Core.Recognition;

/// <summary>Одна строка scoreboard: портрет, ники/имя персонажа, перки, предмет, аддоны, подношение.</summary>
public sealed record SurvivorRow(
    byte[]? PortraitBgra,
    int PortraitW,
    int PortraitH,
    PerkCell[] Perks,
    string? Nickname = null,
    string? CharacterName = null,
    PerkCell? Item = null,
    PerkCell[]? Addons = null,
    PerkCell? Offering = null,
    byte[]? ItemBgra = null,
    byte[]?[]? AddonBgra = null,
    byte[]? OfferingBgra = null);

/// <summary>Полный снимок матча: строки выживших + данные карты.</summary>
public sealed record MatchSnapshot(
    DateTimeOffset TakenAt,
    SurvivorRow[] Rows,
    CalibrationProfile Profile,
    string? MapName = null);