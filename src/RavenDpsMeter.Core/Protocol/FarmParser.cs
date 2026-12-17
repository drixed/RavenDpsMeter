using System.Buffers.Binary;

namespace RavenDpsMeter.Core.Protocol;

public readonly record struct ExperienceGain(ulong Player, ulong Gained);

/// <summary>Experience (0x0513) and inventory (0x0602) messages. Both are sent only to the player they concern.</summary>
public static class FarmParser
{
    /// <summary>The balance with this number grows by a few hundred with every kill, which fits gold.</summary>
    public const uint Gold = 600_000;

    /// <summary>Own id (8), total (8), gained (8).</summary>
    public static ExperienceGain? Experience(ReadOnlySpan<byte> p)
    {
        if (p.Length < 24) return null;
        ulong player = U64(p, 0);
        return ActorId.IsPlayer(player) ? new ExperienceGain(player, U64(p, 16)) : null;
    }

    /// <summary>
    /// The message is several lists of records and not all of them are known, so the gold record is found by its shape:
    /// 1, gained 8, balance 8, currency number 4.
    /// </summary>
    public static long GoldGained(ReadOnlySpan<byte> p)
    {
        long gold = 0;
        for (int i = 0; i + 21 <= p.Length; i++)
            if (p[i] == 1 && U32(p, i + 17) == Gold && U64(p, i + 1) is > 0 and var gained && gained <= U64(p, i + 9))
                gold += (long)gained;
        return gold;
    }

    private static ulong U64(ReadOnlySpan<byte> p, int at) => BinaryPrimitives.ReadUInt64LittleEndian(p[at..]);
    private static uint U32(ReadOnlySpan<byte> p, int at) => BinaryPrimitives.ReadUInt32LittleEndian(p[at..]);
}
