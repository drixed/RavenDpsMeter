using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;

namespace RavenDpsMeter.App.Capture;

/// <summary>
/// Windows' own packet capture, for when Npcap is missing or broken: a raw socket that receives every IPv4 packet of a
/// network adapter (SIO_RCVALL). Only listens. Windows allows it only to a program run as administrator.
/// </summary>
internal sealed class WindowsCapture : IDisposable
{
    private readonly List<Socket> sockets = [];
    private readonly Action<DateTime, byte[], int> onPacket;

    private WindowsCapture(Action<DateTime, byte[], int> onPacket) => this.onPacket = onPacket;

    public static bool IsAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <returns>null when no adapter could be opened.</returns>
    public static WindowsCapture? Open(Action<DateTime, byte[], int> onPacket)
    {
        if (!IsAdmin) return null;
        var capture = new WindowsCapture(onPacket);
        foreach (var address in LocalAddresses())
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Raw, ProtocolType.IP);
            try
            {
                socket.ReceiveBufferSize = 8 * 1024 * 1024;
                socket.Bind(new IPEndPoint(address, 0));
                socket.IOControl(IOControlCode.ReceiveAll, BitConverter.GetBytes(1), null);
                capture.sockets.Add(socket);
            }
            catch (SocketException) { socket.Dispose(); }
        }
        if (capture.sockets.Count == 0) return null;
        foreach (var socket in capture.sockets)
            new Thread(() => capture.Read(socket)) { IsBackground = true, Name = "Windows capture " + socket.LocalEndPoint }.Start();
        return capture;
    }

    private static IEnumerable<IPAddress> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Distinct();

    private void Read(Socket socket)
    {
        var buffer = new byte[65536];
        int errors = 0;
        while (true)
        {
            int length;
            try { length = socket.Receive(buffer); errors = 0; }
            catch (SocketException) { if (socket.SafeHandle.IsClosed || ++errors > 100) return; continue; }
            catch (ObjectDisposedException) { return; }
            if (length > 0) onPacket(DateTime.UtcNow, buffer, length);
        }
    }

    public void Dispose()
    {
        foreach (var socket in sockets) socket.Dispose();
        sockets.Clear();
    }
}
