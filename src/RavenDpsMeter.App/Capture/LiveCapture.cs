using System.Net;
using PacketDotNet;
using RavenDpsMeter.Core;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Farm;
using RavenDpsMeter.Core.Protocol;
using SharpPcap;

namespace RavenDpsMeter.App.Capture;

/// <summary>Follows the game's connection through Npcap. Only listens: nothing is sent or changed.</summary>
public sealed class LiveCapture(CombatTracker tracker, FarmTracker farm) : IDisposable
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource stop = new();
    private readonly Lock gate = new();
    private readonly Dictionary<Connection, MeterPipeline> pipelines = [];
    private readonly List<ICaptureDevice> devices = [];
    private HashSet<Connection> followed = [];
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
                Say(false, "Нет доступа к Npcap. Установите его с npcap.com");
            }
            catch (Exception e) { Say(false, "Ошибка захвата: " + e.Message); }
        } while (!stop.Token.WaitHandle.WaitOne(PollEvery));
        CloseDevices();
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
        if (!now.SetEquals(followed) || devices.Count == 0) Follow(now);
        if (devices.Count == 0) { Say(false, "Нет доступных сетевых адаптеров"); return; }

        long frames;
        lock (gate) frames = pipelines.Values.Sum(p => p.FramesRead);
        Say(frames > 0, frames > 0 ? "Читаю бой" : "Подключаюсь к потоку…");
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
        if (connections.Count == 0) return;

        string filter = "tcp and (" + string.Join(" or ", connections.Select(c => $"(host {c.Remote} and port {c.RemotePort})")) + ")";
        foreach (var device in CaptureDeviceList.New())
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
        followed = connections;
    }

    private void OnPacket(object sender, PacketCapture e)
    {
        try
        {
            var raw = e.GetPacket();
            var packet = Packet.ParsePacket(raw.LinkLayerType, raw.Data);
            if (packet.Extract<TcpPacket>() is not { } tcp || packet.Extract<IPv4Packet>() is not { } ip) return;
            if (tcp.PayloadData is not { Length: > 0 } data) return;

            var incoming = new Connection(tcp.DestinationPort, ip.SourceAddress, tcp.SourcePort);
            var outgoing = new Connection(tcp.SourcePort, ip.DestinationAddress, tcp.DestinationPort);
            lock (gate)
            {
                bool fromServer = pipelines.TryGetValue(incoming, out var pipeline);
                if (!fromServer && !pipelines.TryGetValue(outgoing, out pipeline)) return;
                pipeline!.Accept(new Segment(raw.Timeval.Date, fromServer, tcp.SequenceNumber, data));
            }
        }
        catch (Exception) { /* a broken packet must not stop the capture thread */ }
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
