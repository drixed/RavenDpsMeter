using System.IO;
using System.Net;
using Microsoft.Win32;
using PacketDotNet;
using RavenDpsMeter.Core;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Farm;
using RavenDpsMeter.Core.Protocol;
using SharpPcap;

namespace RavenDpsMeter.App.Capture;

/// <summary>Follows the game's connection through Npcap. Only listens: nothing is sent or changed.</summary>
/// <param name="windowsOnly">skip Npcap and read through Windows itself (the --windows switch)</param>
public sealed class LiveCapture(CombatTracker tracker, FarmTracker farm, bool windowsOnly = false) : IDisposable
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource stop = new();
    private readonly Lock gate = new();
    private readonly Dictionary<Connection, MeterPipeline> pipelines = [];
    private readonly List<ICaptureDevice> devices = [];
    private HashSet<Connection> followed = [];
    private WindowsCapture? windows;
    private string? npcapProblem;
    private Thread? thread;

    public string Status { get; private set; } = "Запуск…";
    public bool Ok { get; private set; }

    public void Start()
    {
        thread = new Thread(Loop) { IsBackground = true, Name = "Capture" };
        thread.Start();
    }

    private void Loop()
    {
        do
        {
            try { Poll(); }
            catch (Exception e) when (e is DllNotFoundException or TypeInitializationException or PcapException)
            {
                Say(false, NpcapProblem(e));
            }
            catch (Exception e) { Say(false, "Ошибка захвата: " + e.Message); }
        } while (!stop.Token.WaitHandle.WaitOne(PollEvery));
        CloseDevices();
        windows?.Dispose();
    }

    private void Poll()
    {
        var now = GameConnections.Find();
        if (now is null || now.Count == 0)
        {
            Follow([]);
            Say(false, now is null ? "Raven 2 не запущена" : "Жду подключения к серверу");
            return;
        }
        if (!now.SetEquals(followed) || devices.Count == 0 && windows is null) Follow(now);
        if (devices.Count == 0 && windows is null)
        {
            Say(false, windowsOnly ? WindowsCapture.IsAdmin ? "Windows не дала читать сеть" : "Для --windows запустите метр от имени администратора"
                : npcapProblem ?? "Нет доступных сетевых адаптеров");
            return;
        }

        long frames;
        lock (gate) frames = pipelines.Values.Sum(p => p.FramesRead);
        string way = windows is null ? "" : " через Windows";
        Say(frames > 0, frames > 0 ? "Читаю бой" + way : "Подключаюсь к потоку" + way + "…");
    }

    /// <summary>Why the capture library would not start, in words the user can act on.</summary>
    private static string NpcapProblem(Exception error)
    {
        string system = Environment.SystemDirectory;
        if (!File.Exists(Path.Combine(system, "Npcap", "wpcap.dll")) && !File.Exists(Path.Combine(system, "wpcap.dll")))
            return "Npcap не установлен. Установите его с npcap.com и перезапустите метр";
        // the installer box "Restrict Npcap driver's access to Administrators only"
        if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\npcap\Parameters", "AdminOnly", 0) is int and not 0
            && !WindowsCapture.IsAdmin)
            return "Npcap пускает только администратора: запустите метр от имени администратора";
        return "Npcap не отвечает: " + error.GetBaseException().Message + ". Переустановите Npcap";
    }

    private void Say(bool ok, string text) => (Ok, Status) = (ok, text);

    private void Follow(HashSet<Connection> connections)
    {
        if (connections.Count == 0 && followed.Count == 0) return;
        CloseDevices();
        followed = [];
        lock (gate)
        {
            foreach (var gone in pipelines.Keys.Except(connections).ToList()) pipelines.Remove(gone);
            foreach (var added in connections.Except(pipelines.Keys).ToList())
            {
                pipelines[added] = new MeterPipeline(tracker, farm);
                tracker.ForgetMe();
            }
        }
        if (connections.Count == 0) { windows?.Dispose(); windows = null; return; }

        if (windows is null && !windowsOnly) OpenNpcap(connections);
        // Windows' own capture sees all the traffic of the computer, so it is opened once and not refiltered.
        // Only on request for now: with the firewall on, Windows hides the server's packets from it.
        if (windowsOnly && windows is null) windows = WindowsCapture.Open(OnWindowsPacket);
        followed = connections;
    }

    private void OpenNpcap(HashSet<Connection> connections)
    {
        string filter = "tcp and (" + string.Join(" or ", connections.Select(c => $"(host {c.Remote} and port {c.RemotePort})")) + ")";
        CaptureDeviceList list;
        try { list = CaptureDeviceList.New(); }
        catch (Exception e) when (e is DllNotFoundException or TypeInitializationException or PcapException)
        {
            npcapProblem = NpcapProblem(e);
            return;
        }
        foreach (var device in list)
        {
            try
            {
                device.Open(new DeviceConfiguration { Mode = DeviceModes.None, ReadTimeout = 100, BufferSize = 8 * 1024 * 1024 });
                device.Filter = filter;
                device.OnPacketArrival += OnPacket;
                device.StartCapture();
                devices.Add(device);
            }
            catch (Exception) { try { device.Close(); } catch (Exception) { /* it was never open */ } }
        }
        npcapProblem = devices.Count == 0 ? "Npcap не открыл ни один сетевой адаптер" : null;
    }

    private void OnPacket(object sender, PacketCapture e)
    {
        try
        {
            var raw = e.GetPacket();
            Accept(raw.Timeval.Date, Packet.ParsePacket(raw.LinkLayerType, raw.Data));
        }
        catch (Exception) { /* a broken packet must not stop the capture thread */ }
    }

    /// <summary>A raw socket gives the IP packet itself, without the Ethernet frame around it.</summary>
    private void OnWindowsPacket(DateTime time, byte[] buffer, int length)
    {
        // TCP over IPv4 only (version 4, protocol 6): the rest of the computer's traffic is dropped before it is parsed
        if (length < 40 || buffer[0] >> 4 != 4 || buffer[9] != 6) return;
        try { Accept(time, new IPv4Packet(new PacketDotNet.Utils.ByteArraySegment(buffer[..length]))); }
        catch (Exception) { /* a broken packet must not stop the capture thread */ }
    }

    private void Accept(DateTime time, Packet packet)
    {
        if (packet.Extract<TcpPacket>() is not { } tcp || packet.Extract<IPv4Packet>() is not { } ip) return;
        if (tcp.PayloadData is not { Length: > 0 } data) return;

        var incoming = new Connection(tcp.DestinationPort, ip.SourceAddress, tcp.SourcePort);
        var outgoing = new Connection(tcp.SourcePort, ip.DestinationAddress, tcp.DestinationPort);
        lock (gate)
        {
            bool fromServer = pipelines.TryGetValue(incoming, out var pipeline);
            if (!fromServer && !pipelines.TryGetValue(outgoing, out pipeline)) return;
            pipeline!.Accept(new Segment(time, fromServer, tcp.SequenceNumber, data));
        }
    }

    private void CloseDevices()
    {
        foreach (var device in devices)
        {
            try { device.StopCapture(); } catch (Exception) { /* already stopped */ }
            try { device.Close(); } catch (Exception) { /* already closed */ }
        }
        devices.Clear();
    }

    public void Dispose()
    {
        stop.Cancel();
        thread?.Join(3000);
    }
}
