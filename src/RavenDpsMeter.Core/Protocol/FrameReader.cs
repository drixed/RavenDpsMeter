using System.Buffers.Binary;
using K4os.Compression.LZ4;

namespace RavenDpsMeter.Core.Protocol;

public readonly record struct Frame(ushort Opcode, byte[] Payload);

/// <summary>
/// Cuts the byte stream into messages.
/// Header: u16 length including the header, u16 opcode, u32. From the server the last field is the unpacked size
/// of an LZ4 block (0 = not packed); from the client it is a message counter.
/// </summary>
public sealed class FrameReader(bool fromServer)
{
    private const int Header = 8;
    private const int MaxUnpacked = 4 * 1024 * 1024;
    private byte[] buffer = [];

    /// <summary>How many times the stream stopped making sense and was picked up again at a later segment.</summary>
    public int Resyncs { get; private set; }

    public void Reset() => buffer = [];

    public List<Frame> Append(byte[] segment)
    {
        var frames = new List<Frame>();
        buffer = buffer.Length == 0 ? segment : [.. buffer, .. segment];
        int at = 0;
        while (buffer.Length - at >= Header)
        {
            var span = buffer.AsSpan(at);
            int length = BinaryPrimitives.ReadUInt16LittleEndian(span);
            ushort opcode = BinaryPrimitives.ReadUInt16LittleEndian(span[2..]);
            uint extra = BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
            if (!LooksValid(length, opcode, extra)) return Desync(frames);
            if (span.Length < length) break;

            byte[]? payload = span[Header..length].ToArray();
            if (fromServer && extra != 0) payload = Unpack(payload, (int)extra);
            if (payload is null) return Desync(frames);

            frames.Add(new Frame(opcode, payload));
            at += length;
        }
        if (at > 0) buffer = buffer[at..];
        return frames;
    }

    private bool LooksValid(int length, ushort opcode, uint extra) =>
        length >= Header && opcode != 0 && opcode < 0x6000 && (!fromServer || extra <= MaxUnpacked);

    /// <summary>Game messages nearly always start at a segment start, so dropping the buffer is enough to resume.</summary>
    private List<Frame> Desync(List<Frame> frames)
    {
        Resyncs++;
        buffer = [];
        return frames;
    }

    private static byte[]? Unpack(byte[] packed, int size)
    {
        var result = new byte[size];
        try { return LZ4Codec.Decode(packed, 0, packed.Length, result, 0, size) == size ? result : null; }
        catch (Exception) { return null; }
    }
}
