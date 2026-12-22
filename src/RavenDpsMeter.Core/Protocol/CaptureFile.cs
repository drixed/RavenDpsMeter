namespace RavenDpsMeter.Core.Protocol;

public readonly record struct Segment(DateTime Time, bool FromServer, uint Seq, byte[] Data);

/// <summary>Raw TCP segments on disk: f64 unix time, u8 direction, u32 sequence number, u32 length, bytes.</summary>
public static class CaptureFile
{
    public static IEnumerable<Segment> Read(string path)
    {
        using var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        while (reader.BaseStream.Length - reader.BaseStream.Position >= 17)
        {
            var time = DateTime.UnixEpoch.AddSeconds(reader.ReadDouble());
            bool fromServer = reader.ReadByte() == 1;
            uint seq = reader.ReadUInt32();
            int length = (int)reader.ReadUInt32();
            var data = reader.ReadBytes(length);
            if (data.Length == length) yield return new Segment(time, fromServer, seq, data);
        }
    }

    /// <summary>Appends one segment in the format <see cref="Read"/> reads.</summary>
    public static void Write(BinaryWriter writer, Segment segment)
    {
        writer.Write((segment.Time.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds);
        writer.Write((byte)(segment.FromServer ? 1 : 0));
        writer.Write(segment.Seq);
        writer.Write((uint)segment.Data.Length);
        writer.Write(segment.Data);
    }
}
