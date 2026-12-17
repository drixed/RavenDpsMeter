namespace RavenDpsMeter.Core.Combat;

/// <summary>
/// Class skills in the order of the in-game skill list, which is the order of their numbers: checked on recordings of
/// Night Ranger, Divine Caster and Deathbringer (type, cooldown, crit rate, number of targets).
/// Sources: skill windows of the six launch classes (Inven, 2024-05-30) and the official update notes. Names the
/// English notes do not mention are transliterated back from Korean and may be spelled differently in the game.
/// Russian names come from a list the user was given, made from a video of the game; it also confirmed the order.
/// </summary>
public static class SkillNames
{
    /// <summary>Every class of that time got one heroic skill on 2025-07-30; number 18 is confirmed in the game for Deathbringer and Divine Caster.</summary>
    private const int SummerSkill = 18;

    /// <summary>
    /// The legendary skill is number 15: seen for Night Ranger, Divine Caster and Gunslinger, and the last of 15 for
    /// Assassin and Deathbringer. The launch classes have 13 skills before it, so what 14 is there is not known.
    /// </summary>
    private const string? Unknown = null;

    private static readonly Dictionary<int, string?[]> Lists = new()
    {
        [101] = ["Deadly Grab", "Rapid Slash", "Flashing Strike", "Defender Tactics", "Silent Kill", "Durable Armor", "Shield Charge",
            "Unbreakable", "Commander's Order", "Bloody Revenge", "Titan Blow", "Reflect Shield", "Fate of Titans", Unknown, "Guardian's Will"],
        [102] = ["Raging Bull", "Wild Slash", "Head Breaker", "Grappler", "Reforging Sword", "Heart of Beast", "Full Swing",
            "Blitz Walk", "Blood Taker", "Extreme Slayer", "Brutality", "Rising Slash", "Tempest", Unknown, "Furious Attack"],
        [103] = ["Deft Hunter", "Rapid Fire", "Pile Drive", "Focusing Target", "Carnage Party", "Decimator", "Double Pierce",
            "Sticky Shot", "Quick Draw", "Overcharge", "Pain Bomb", "Ground Shaker", "Shift Attack", Unknown, "Apocalypse"],
        [104] = ["First Blood", "Shadow Shot", "Trick Shot", "Hawk Eye", "Sharp Arrow", "Concentration", "Raven Eye",
            "Spiral Arrow", "Nimble Body", "Mortal Blow", "Raven Claw", "Deadly Combination", "Superior Hunter", Unknown, "Инстинкт хищника"],
        [105] = ["Elemental Focus", "Frost Bind", "Fire Bolt", "Rune Overlord", "Regenerate", "Sage's Sight", "Frozen Horn",
            "Lightning Shock", "Enchant Core", "Dissolve Armor", "Storm Calling", "Chain Lightning", "Blizzard Circle", Unknown, "Final Destruction"],
        [106] = ["Жертвоприношение", "Удар с небес", "Святой заряд", "Vision of Light", "Brave Saint", "Holy Blast", "Сияющий взрыв",
            "Молитва о спасении", "Divine React", "Сердце богини", "Наказание", "Армия богини", "День славы", Unknown, "Древняя слава"],
        [107] = ["Shadow Blade", "Shadow Thrust", "Blade Spin", "Phantom Rush", "Furious Dagger", "Shadow Step", "Phantom Bloodmark",
            "Dark Ambush", "Vein Strike", "Blood Carnival", "Death Axel", "Blood Burst", "Checkmate", "Midnight Reaper", "Illusion Blade"],
        [108] = ["Liston: Cut Off", "Spirit Spear", "Cannibal: Devour", "Soul Walker", "Phantom Rage", "Soul Recovery", "Disease Cloud",
            "Spine Burst", "Pandemic Strike", "Spirit Shield", "Ghost Frenzy", "Liston: Harvest", "Liston: Back Sting", "Final Requiem", "Hollow: Soul Link"],
        // The last two classes came with a summer-like skill already in the list, so numbers past 11 are mostly unknown.
        [109] = ["Fast Draw", "Run & Gun", "Crossfire", "Somersault", "Tactical Mastery", "Crimson Overlord", "Ace in the Hole",
            "Overkill", "Peacemaker", "Adrenaline", "Full Metal Jacket", Unknown, Unknown, Unknown, "Последний выживший"],
        [110] = ["Invert Smash", "Line Break", "Ground Sweep", "Executioner", "Pinpoint", "Spear Mastery", "Apprehend",
            "Savior", "Reckless Rush", "Wolfpack", "Battle Heart"],
    };

    private static readonly string[] Summer =
        ["Double Stagger Slam", "Crimson Spiral", "Danger Close", "Ebony Tusk", "Ultimate Element", "Люмен Пульс", "First Attacker", "Phasing Rush"];

    public static string? Of(int classId, int n)
    {
        if (n == SummerSkill && classId is > 100 and <= 108) return Summer[classId - 101] + (classId is 106 or 108 ? "" : "?");
        if (classId == 106 && n == SummerSkill + 1) return "Люмен Пульс (взрыв)";
        return Lists.TryGetValue(classId, out var list) && n >= 1 && n <= list.Length ? list[n - 1] : null;
    }
}
