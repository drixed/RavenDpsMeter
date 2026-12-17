using System.Buffers.Binary;
using System.Text;

namespace RavenDpsMeter.Core.Protocol;

/// <summary>
/// Finds player names in messages about actors coming into view (0x05xx). A player's entry is: id (8 bytes),
/// 8 bytes, position (3 floats), 28 bytes, then the name as u16 length + UTF-8.
/// </summary>
public static class NameParser
{
    private const int PositionAt = 16, NameAt = 56, MaxNameBytes = 48;
    private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    public static bool Carries(ushort opcode) => opcode >> 8 == 0x05;

    public static List<(ulong Id, string Name)> Parse(ReadOnlySpan<byte> p)
    {
        var found = new List<(ulong, string)>();
        for (int i = 0; i + NameAt + 2 < p.Length; i++)
        {
            ulong id = BinaryPrimitives.ReadUInt64LittleEndian(p[i..]);
            if (!ActorId.IsPlayer(id)) continue;
            int length = BinaryPrimitives.ReadUInt16LittleEndian(p[(i + NameAt)..]);
            if (length is < 2 or > MaxNameBytes || i + NameAt + 2 + length > p.Length) continue;
            if (!HasPosition(p[(i + PositionAt)..])) continue;
            if (ReadName(p.Slice(i + NameAt + 2, length)) is { } name) found.Add((id, name));
        }
        return found;
    }

    private static bool HasPosition(ReadOnlySpan<byte> p)
    {
        for (int k = 0; k < 3; k++)
            if (MathF.Abs(BinaryPrimitives.ReadSingleLittleEndian(p[(k * 4)..])) is not (> 1f and < 1e7f)) return false;
        return true;
    }

    private static string? ReadName(ReadOnlySpan<byte> bytes)
    {
        string name;
        try { name = Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { return null; }
        return name.Any(char.IsLetterOrDigit) && !name.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ? name : null;
    }
}
