using System.Buffers.Binary;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Farm;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Core;

/// <summary>Raw segments of one game connection in, combat totals out.</summary>
public sealed class MeterPipeline(CombatTracker tracker, FarmTracker? farm = null)
{
    private sealed class Direction(bool fromServer)
    {
        public readonly TcpReassembler Tcp = new();
        public readonly FrameReader Frames = new(fromServer);
    }

    private readonly Direction server = new(true), client = new(false);

    public long FramesRead { get; private set; }
    public int Resyncs => server.Frames.Resyncs;

    /// <summary>Set by the replay check to see every attack; not used by the window.</summary>
    public Action<AttackPacket>? AttackSeen { get; set; }

    public void Accept(Segment segment)
    {
        var direction = segment.FromServer ? server : client;
        var chunks = direction.Tcp.Accept(segment.Seq, segment.Data, out bool lost);
        if (lost) direction.Frames.Reset();
        foreach (var chunk in chunks)
            foreach (var frame in direction.Frames.Append(chunk))
                Handle(segment, frame);
    }

    private void Handle(Segment segment, Frame frame)
    {
        if (segment.FromServer) FramesRead++;
        if (segment.FromServer && frame.Opcode == Opcodes.SkillAttack && DamageParser.Parse(frame.Payload) is { } attack)
        {
            AttackSeen?.Invoke(attack);
            tracker.OnAttack(segment.Time, attack);
            foreach (var hit in attack.Hits)
                if (hit.Hp == 0 && ActorId.IsMonster(hit.Target)) farm?.OnMonsterDeath(segment.Time, hit.Target);
        }
        // in some places the hits carry no health, then this is the only sign of a death
        else if (segment.FromServer && frame.Opcode == Opcodes.ActorState && frame.Payload.Length >= 9 && frame.Payload[8] == 2
                 && BinaryPrimitives.ReadUInt64LittleEndian(frame.Payload) is var gone && ActorId.IsMonster(gone))
            farm?.OnMonsterDeath(segment.Time, gone);
        else if (segment.FromServer && frame.Opcode == Opcodes.Experience && FarmParser.Experience(frame.Payload) is { } experience)
        {
            tracker.OnMe(experience.Player);
            farm?.OnExperience(segment.Time, experience.Player, (long)experience.Gained);
        }
        else if (segment.FromServer && frame.Opcode == Opcodes.Inventory)
            farm?.OnGold(segment.Time, FarmParser.GoldGained(frame.Payload));
        else if (segment.FromServer && NameParser.Carries(frame.Opcode))
            foreach (var (id, name) in NameParser.Parse(frame.Payload)) tracker.OnName(id, name);
        else if (!segment.FromServer && frame.Opcode == Opcodes.ClientAttack && ClientAttack.Parse(frame.Payload) is { } own)
        {
            tracker.OnOwnAttack(segment.Time, own);
            if (own.X != 0) farm?.OnOwnPosition(own.X, own.Y);
        }
    }
}
