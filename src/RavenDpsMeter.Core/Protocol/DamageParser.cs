using System.Buffers.Binary;

namespace RavenDpsMeter.Core.Protocol;

public static class Opcodes
{
    public const ushort ClientAttack = 0x0706;
    public const ushort SkillAttack = 0x0707;
    public const ushort Experience = 0x0513;
    public const ushort Inventory = 0x0602;
    /// <summary>Actor id u64 and a code; code 2 came for nearly every monster that died, killed by anyone nearby.</summary>
    public const ushort ActorState = 0x0506;
}

public static class ActorId
{
    /// <summary>
    /// The first three bytes change with the place: 10 00 B0 in one recording, 10 03 E0 in another, 11 28 E0 in the Tower of
    /// Chaos. They look like one number of the place, so the first byte may grow past 11 in places not recorded yet.
    /// </summary>
    public static bool IsMonster(ulong id) => id >> 60 == 1 && (uint)id != 0;
    public static bool IsPlayer(ulong id) => id >> 56 == 0x04 && (id >> 48 & 0xFF) != 0;
    public static bool IsActor(ulong id) => IsMonster(id) || IsPlayer(id);
}

/// <param name="Kind">1 = the hit itself, 2 = a tick of damage over time, 15 = damage added to a hit.</param>
/// <param name="Amount">Lost health. Equal to the drop of health in all 625 recorded hits on players.</param>
/// <param name="Absorbed">Taken by the target's shield on top of that.</param>
public readonly record struct DamageRecord(ulong Source, byte Kind, uint Amount, uint Absorbed = 0);

public sealed record TargetHit(ulong Target, byte Flags, uint? Hp, uint? HpVersion, IReadOnlyList<DamageRecord> Damage)
{
    /// <summary>Bit 0x20: such hits are about twice as strong as the others of the same skill.</summary>
    public bool IsCritical => (Flags & 0x20) != 0;

    /// <summary>
    /// Low two bits: 0 = plain, 1 = strong hit (강타), 2 = double strong hit (이중 강타). On recordings 1 adds a fixed
    /// amount to the damage and 2 adds it twice, whether the hit is critical or not.
    /// </summary>
    public int Strength => Flags & 3;
}

/// <summary>An effect names its caster together with the caster's party; 0 = no party.</summary>
/// <param name="Until">Server time at which the effect ends.</param>
public readonly record struct PartyMark(ulong Player, ulong Party, ulong Until);

public sealed record AttackPacket(ulong Attacker, ulong Target, ulong SkillId, IReadOnlyList<TargetHit> Hits)
{
    public IReadOnlyList<PartyMark> Parties { get; init; } = [];

    /// <summary>
    /// Metres on the ground from the attacker to the target the skill was cast at; null for a cast on oneself or when the
    /// packet has no position of either. Coordinates are in centimetres, as in Unreal.
    /// </summary>
    public double? Distance { get; init; }
}

/// <summary>
/// Reads the attack broadcast (0x0707). Its actor blocks hold lists of effects of varying size that are not decoded,
/// so blocks are found by their shape (actor id, flags, three sane coordinates) and not by a fixed offset.
/// </summary>
public static class DamageParser
{
    private const int BlocksStart = 43;
    private const int BlockHead = 22;      // id 8, flags 1, position 12, heading 1
    private const int RecordSize = 17;     // id 8, kind 1, amount 4, absorbed 4
    private const int MaxRecords = 8;

    public static AttackPacket? Parse(ReadOnlySpan<byte> p)
    {
        if (p.Length < BlocksStart) return null;
        ulong attacker = U64(p, 0);
        if (!ActorId.IsActor(attacker)) return null;

        var starts = FindBlocks(p);
        var hits = new List<TargetHit>();
        for (int k = 0; k < starts.Count; k++)
        {
            int end = k + 1 < starts.Count ? starts[k + 1] : p.Length;
            var block = p[starts[k]..end];
            var damage = ReadDamage(block);
            if (damage.Count == 0) continue;

            uint? hp = null, version = null;
            if (block.Length >= 37 && block.Slice(22, 5).SequenceEqual((ReadOnlySpan<byte>)[0, 0, 1, 1, 0]))
            {
                hp = U32(block, 27);
                version = U32(block, 33);
            }
            hits.Add(new TargetHit(U64(block, 0), block[8], hp, version, damage));
        }
        ulong target = U64(p, 8);
        return new AttackPacket(attacker, target, U64(p, 20), hits) { Parties = FindParties(p), Distance = Distance(p, starts, attacker, target) };
    }

    /// <summary>On recordings the attacker's own block comes first, and the target's is there in three packets of four.</summary>
    private static double? Distance(ReadOnlySpan<byte> p, List<int> starts, ulong attacker, ulong target)
    {
        if (target == attacker || !ActorId.IsActor(target)) return null;
        (float X, float Y)? from = null, to = null;
        foreach (int at in starts)
        {
            ulong id = U64(p, at);
            var spot = (BinaryPrimitives.ReadSingleLittleEndian(p[(at + 9)..]), BinaryPrimitives.ReadSingleLittleEndian(p[(at + 13)..]));
            if (id == attacker) from ??= spot;
            else if (id == target) to ??= spot;
        }
        if (from is not { } a || to is not { } b) return null;
        return Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2)) / 100;
    }

    /// <summary>
    /// Part of an effect: 1, caster u64, party u64, end u64, stacks u32. On recordings all three members of a party carry
    /// the same number, and it became 0 for the player who left.
    /// </summary>
    private static List<PartyMark> FindParties(ReadOnlySpan<byte> p)
    {
        var found = new List<PartyMark>();
        for (int i = BlocksStart; i + 29 <= p.Length; i++)
        {
            if (p[i] != 1 || !ActorId.IsPlayer(U64(p, i + 1))) continue;
            ulong party = U64(p, i + 9), until = U64(p, i + 17);
            if (party != 0 && party >> 56 != 5 || until is 0 or >= 1UL << 40 || U32(p, i + 25) is 0 or > 1000) continue;
            found.Add(new PartyMark(U64(p, i + 1), party, until));
            i += 28;
        }
        return found;
    }

    private static List<int> FindBlocks(ReadOnlySpan<byte> p)
    {
        var starts = new List<int>();
        for (int i = BlocksStart; i + BlockHead <= p.Length;)
        {
            if (ActorId.IsActor(U64(p, i)) && IsCoordinate(p, i + 9) && IsCoordinate(p, i + 13) && IsCoordinate(p, i + 17))
            {
                starts.Add(i);
                i += BlockHead;
            }
            else i++;
        }
        return starts;
    }

    private static bool IsCoordinate(ReadOnlySpan<byte> p, int at)
    {
        float v = MathF.Abs(BinaryPrimitives.ReadSingleLittleEndian(p[at..]));
        return v is > 1f and < 1e7f;
    }

    /// <summary>The damage list is a u16 count followed by records; every record has to look right for a match.</summary>
    private static List<DamageRecord> ReadDamage(ReadOnlySpan<byte> block)
    {
        for (int i = BlockHead; i + 2 + RecordSize <= block.Length; i++)
        {
            int count = BinaryPrimitives.ReadUInt16LittleEndian(block[i..]);
            if (count is 0 or > MaxRecords || i + 2 + count * RecordSize > block.Length) continue;

            var records = new List<DamageRecord>(count);
            for (int r = 0; r < count; r++)
            {
                int at = i + 2 + r * RecordSize;
                ulong source = U64(block, at);
                byte kind = block[at + 8];
                if (!ActorId.IsActor(source) || kind is 0 or > 0x1F) break;
                records.Add(new DamageRecord(source, kind, U32(block, at + 9), U32(block, at + 13)));
            }
            if (records.Count == count) return records;
        }
        return [];
    }

    private static ulong U64(ReadOnlySpan<byte> p, int at) => BinaryPrimitives.ReadUInt64LittleEndian(p[at..]);
    private static uint U32(ReadOnlySpan<byte> p, int at) => BinaryPrimitives.ReadUInt32LittleEndian(p[at..]);
}
