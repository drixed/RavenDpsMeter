using System.IO;
using System.Net;
using System.Security.Principal;
using Microsoft.Win32;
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
    private string? npcapProblem;
    private Thread? thread;
    private BinaryWriter? recording;

    /// <summary>The file the game's traffic is being written to, for a look at a place where the meter sees no damage.</summary>
    public string? RecordingPath { get; private set; }
    /// <summary>Why the last recording stopped by itself, say a full disk; null if it did not.</summary>
    public string? RecordingProblem { get; private set; }
    public long RecordedBytes { get; private set; }

    /// <exception cref="IOException">The file could not be made.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is closed to the meter.</exception>
    public void StartRecording(string path)
    {
        var file = new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read));
        lock (gate)
        {
            recording?.Dispose();
            (recording, RecordingPath, RecordingProblem, RecordedBytes) = (file, path, null, 0);
        }
    }

    /// <summary>Closes the file; gives its path, or null when nothing was being recorded.</summary>
    public string? StopRecording()
    {
        lock (gate)
        {
            string? path = RecordingPath;
            try { recording?.Dispose(); } catch (IOException) { /* what was written stays */ }
            (recording, RecordingPath) = (null, null);
            return path;
        }
    }

    private void Record(Segment segment)
    {
        if (recording is null) return;
        try
        {
            CaptureFile.Write(recording, segment);
            RecordedBytes += 17 + segment.Data.Length;
        }
        catch (IOException e)
        {
            RecordingProblem = e.Message;
            StopRecording();
        }
    }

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
        if (devices.Count == 0) { Say(false, npcapProblem ?? "Нет доступных сетевых адаптеров"); return; }

        long frames;
        lock (gate)
        {
            frames = pipelines.Values.Sum(p => p.FramesRead);
            // so that a recording cut short by a closed meter or a crash still holds most of the fight
            try { recording?.Flush(); } catch (IOException e) { RecordingProblem = e.Message; StopRecording(); }
        }
        Say(frames > 0, frames > 0 ? "Читаю бой" : "Подключаюсь к потоку…");
    }

    /// <summary>Why the capture library would not start, in words the user can act on.</summary>
    private static string NpcapProblem(Exception error)
    {
        string system = Environment.SystemDirectory;
        if (!File.Exists(Path.Combine(system, "Npcap", "wpcap.dll")) && !File.Exists(Path.Combine(system, "wpcap.dll")))
            return "Npcap не установлен. Установите его с npcap.com и перезапустите метр";
        // the installer box "Restrict Npcap driver's access to Administrators only"
        if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\npcap\Parameters", "AdminOnly", 0) is int and not 0
            && !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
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
        if (connections.Count == 0) return;

        OpenNpcap(connections);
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
            var segment = new Segment(time, fromServer, tcp.SequenceNumber, data);
            Record(segment);
            pipeline!.Accept(segment);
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
        StopRecording();
    }
}
