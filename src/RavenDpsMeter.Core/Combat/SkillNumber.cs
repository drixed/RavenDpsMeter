namespace RavenDpsMeter.Core.Combat;

/// <summary>
/// A skill id is a skill number followed by one digit. The client names skills without that digit, so it is taken
/// for the level and names are kept per number. Class skills are class * 100 000 + n; n from 90 is the plain attack,
/// which the server repeats without the client asking for it.
/// </summary>
public static class SkillNumber
{
    private const ulong FirstPlainAttack = 90;
    private const ulong Monsters = 200;

    public static ulong Of(ulong skillId) => skillId / 10;

    public static string DefaultName(ulong skillId)
    {
        if (skillId == 0) return "Урон со временем"; // ticks come in the victim's own packet, without a skill
        ulong number = Of(skillId);
        ulong n = number % 100_000;
        if (StoneNames.IsStone(number)) return StoneNames.Of(number);
        if (skillId / 1_000_000 == Monsters) // kind of monster * 100 + n
            return $"Монстр {n / 100}" + (n % 100 == FirstPlainAttack ? "" : $", скилл {n % 100}");
        int classId = CombatTracker.ClassOf(skillId);
        if (classId == 0) return $"Скилл {number}";
        return SkillNames.Of(classId, (int)n) is { } name ? name : n is >= FirstPlainAttack and < 100 ? $"Обычная атака {n - FirstPlainAttack + 1}" : $"Скилл №{n}";
    }
}
