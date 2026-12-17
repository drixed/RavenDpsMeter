namespace RavenDpsMeter.Core.Combat;

/// <summary>Class number = 100 + place in the game's own class list; the names are the official English ones.</summary>
public static class ClassNames
{
    private static readonly string[] Names =
        ["Vanguard", "Berserker", "Destroyer", "Night Ranger", "Elementalist", "Divine Caster", "Assassin", "Deathbringer", "Gunslinger", "Warlord"];

    public static string? Of(int classId) => classId is > 100 and <= 110 ? Names[classId - 101] : null;
}
