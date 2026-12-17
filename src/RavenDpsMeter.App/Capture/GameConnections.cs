using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

namespace RavenDpsMeter.App.Capture;

public readonly record struct Connection(ushort LocalPort, IPAddress Remote, ushort RemotePort);

/// <summary>Asks Windows which TCP connections the game has. The game process itself is never opened or read.</summary>
public static class GameConnections
{
    private const string ProcessName = "R2Client-Win64-Shipping";
    private const int AfInet = 2, OwnerPidConnections = 4, Established = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct Row { public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort, Pid; }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

    /// <returns>null when the game is not running.</returns>
    public static HashSet<Connection>? Find()
    {
        var processes = Process.GetProcessesByName(ProcessName);
        var pids = processes.Select(p => (uint)p.Id).ToHashSet();
        foreach (var p in processes) p.Dispose();
        return pids.Count == 0 ? null : Read(pids);
    }

    private static HashSet<Connection> Read(HashSet<uint> pids)
    {
        var found = new HashSet<Connection>();
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, OwnerPidConnections, 0);
        size += 4096; // the table can grow between the two calls
        var memory = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(memory, ref size, false, AfInet, OwnerPidConnections, 0) != 0) return found;
            int count = Marshal.ReadInt32(memory), rowSize = Marshal.SizeOf<Row>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<Row>(memory + 4 + i * rowSize);
                ushort remotePort = Port(row.RemotePort);
                // 443 and 80 are the store, the launcher and crash reports; the game server uses a port of its own
                if (pids.Contains(row.Pid) && row.State == Established && remotePort is not (443 or 80))
                    found.Add(new Connection(Port(row.LocalPort), new IPAddress(row.RemoteAddr), remotePort));
            }
        }
        finally { Marshal.FreeHGlobal(memory); }
        return found;
    }

    private static ushort Port(uint networkOrder) => (ushort)((networkOrder & 0xFF) << 8 | networkOrder >> 8 & 0xFF);
}
