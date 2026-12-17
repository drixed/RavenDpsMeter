namespace RavenDpsMeter.Core.Combat;

/// <summary>
/// Heaven stones by skill number. Russian names come from a list the user was given, made from a video of the game.
/// Each English name was matched on recordings against the skill
/// cards and balance tables of the official update notes: MP cost, cooldown, targets and effect. A name with "?"
/// fits what was seen but was not told apart from every other stone.
/// </summary>
public static class StoneNames
{
    private const ulong Common = 499_00000;

    private static readonly Dictionary<ulong, string> Names = new()
    {
        [Common + 136] = "Focus",               // 58 MP, 30 s, on oneself
        [Common + 141] = "Дыхание тёмного хлада",
        [Common + 144] = "Зов безумия",
        [Common + 156] = "Resistance Shield",   // shield of exactly 200 on the whole party
        [Common + 175] = "Выброс тьмы",
        [Common + 176] = "Magic Wind",          // 42 MP, 45 s, several targets
        [Common + 179] = "Blood Explosion?",    // 51 s, several targets; its MP cost was not found
        [Common + 182] = "Burning Impact",      // five targets and a 4 s burn; Burning Shock with its titan's soul
        [Common + 192] = "Боевое мастерство", // 20 s, on oneself
        [Common + 197] = "Lightning Spear",     // 32 MP, 37 s
        [Common + 320] = "Triple Nine Break 1", // 33 MP, 36 s after the third shot; each shot speeds up casting by 3 %
        [Common + 321] = "Triple Nine Break 2",
        [Common + 322] = "Triple Nine Break 3",
        [401_00014] = "Тяжёлая сеть из цепей",
        [405_00009] = "Очередь молний",
        [406_00012] = "Священный свет",
        [406_00014] = "Священный огонь",
    };

    /// <summary>499 are stones for every class; 401–406 are seen in the stone slots too, each with some classes only.</summary>
    public static bool IsStone(ulong number) => number / 100_000 is 499 or >= 401 and <= 406;

    public static string Of(ulong number) => Names.GetValueOrDefault(number)
        ?? (number / 100_000 == 499 ? $"Небесный камень {number % 100_000}" : $"Небесный камень {number / 100_000}-{number % 100_000}");
}
