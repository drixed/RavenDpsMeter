using System.Buffers.Binary;

namespace RavenDpsMeter.Core.Protocol;

/// <summary>The player's own attack request. It carries no id of the player, only the skill, the target and where the player stands.</summary>
public readonly record struct ClientAttack(ulong SkillId, ulong Target, float X = 0, float Y = 0)
{
    public static ClientAttack? Parse(ReadOnlySpan<byte> p)
    {
        if (p.Length < 30) return null;
        return new ClientAttack(BinaryPrimitives.ReadUInt64LittleEndian(p), BinaryPrimitives.ReadUInt64LittleEndian(p[22..]),
            p.Length < 38 ? 0 : BinaryPrimitives.ReadSingleLittleEndian(p[30..]), p.Length < 38 ? 0 : BinaryPrimitives.ReadSingleLittleEndian(p[34..]));
    }
}
