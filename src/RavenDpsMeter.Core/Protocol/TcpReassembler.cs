namespace RavenDpsMeter.Core.Protocol;

/// <summary>Puts the segments of one TCP direction back in order and drops resends and duplicates.</summary>
public sealed class TcpReassembler
{
    private const int MaxPending = 256;
    private readonly Dictionary<uint, byte[]> pending = [];
    private uint? next;

    /// <summary>Returns the bytes that became readable. <paramref name="lost"/> is true when a hole was given up on.</summary>
    public List<byte[]> Accept(uint seq, byte[] data, out bool lost)
    {
        lost = false;
        var ready = new List<byte[]>();
        if (data.Length == 0) return ready;
        next ??= seq;

        if (!pending.TryGetValue(seq, out var old) || old.Length < data.Length) pending[seq] = data;
        Drain(ready);

        if (pending.Count > MaxPending)
        {
            lost = true;
            uint from = next.Value;
            next = pending.Keys.MinBy(s => s - from);
            Drain(ready);
        }
        return ready;
    }

    private void Drain(List<byte[]> ready)
    {
        bool moved = true;
        while (moved)
        {
            moved = false;
            foreach (var (seq, data) in pending.OrderBy(p => (int)(p.Key - next!.Value)).ToList())
            {
                int offset = (int)(next!.Value - seq); // signed difference survives the 2^32 wrap
                if (offset < 0) break;
                pending.Remove(seq);
                if (offset >= data.Length) continue;
                ready.Add(offset == 0 ? data : data[offset..]);
                next = seq + (uint)data.Length;
                moved = true;
            }
        }
    }
}
