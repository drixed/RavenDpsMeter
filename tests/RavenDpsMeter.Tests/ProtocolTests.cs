using System.Buffers.Binary;
using K4os.Compression.LZ4;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Tests;

public class ProtocolTests
{
    private static AttackPacket Parse(string hex) => DamageParser.Parse(Convert.FromHexString(hex))!;

    [Theory]
    [InlineData(Packets.TwoTargets, 1.89)]
    [InlineData(Packets.AddedDamage, 4.30)]
    [InlineData(Packets.Critical, 2.57)]
    [InlineData(Packets.MonsterHitsPlayer, 1.89)] // the monster stands where the player hit it
    public void Distance_is_metres_from_the_attacker_to_the_target(string hex, double metres) =>
        Assert.Equal(metres, Parse(hex).Distance!.Value, 2);

    [Fact]
    public void The_boss_of_the_Tower_of_Chaos_is_a_monster()
    {
        const ulong boss = 0x1128E00000000001, player = 0x0482000000000001;
        Assert.True(ActorId.IsMonster(boss));
        var hit = Assert.Single(Parse(Packets.TowerBoss).Hits, h => h.Target == boss);
        Assert.Equal(new DamageRecord(player, 1, 5831), Assert.Single(hit.Damage));
    }

    [Fact]
    public void Distance_is_unknown_without_a_target() => Assert.Null(Parse(Packets.NoDamage).Distance);

    private static byte[] MakeFrame(ushort opcode, byte[] payload, bool pack = false)
    {
        byte[] body = payload;
        if (pack)
        {
            body = new byte[LZ4Codec.MaximumOutputSize(payload.Length)];
            body = body[..LZ4Codec.Encode(payload, 0, payload.Length, body, 0, body.Length)];
        }
        var frame = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, (ushort)frame.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), opcode);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(4), pack ? (uint)payload.Length : 0);
        body.CopyTo(frame, 8);
        return frame;
    }

    [Fact]
    public void Each_target_gets_only_its_own_damage()
    {
        var packet = Parse(Packets.TwoTargets);
        Assert.Equal(2, packet.Hits.Count);
        Assert.Equal(1693u, Assert.Single(packet.Hits[0].Damage).Amount);
        Assert.Equal(43636u, packet.Hits[0].Hp);
        Assert.Equal(38209u, packet.Hits[1].Hp);
        Assert.Equal(1316u, Assert.Single(packet.Hits[1].Damage).Amount);
    }

    [Fact]
    public void Added_damage_is_read_next_to_the_hit()
    {
        var hit = Assert.Single(Parse(Packets.AddedDamage).Hits, h => h.Hp == 10929);
        Assert.Equal([(1, 25112u), (15, 2057u)], hit.Damage.Select(d => ((int)d.Kind, d.Amount)));
        Assert.Equal(38098u - 25112 - 2057, hit.Hp);
    }

    [Fact]
    public void Critical_flag_is_read()
    {
        Assert.True(Assert.Single(Parse(Packets.Critical).Hits).IsCritical);
        Assert.All(Parse(Packets.TwoTargets).Hits, h => Assert.False(h.IsCritical));
    }

    [Fact]
    public void Monster_attack_names_the_monster_as_source()
    {
        var packet = Parse(Packets.MonsterHitsPlayer);
        Assert.True(ActorId.IsMonster(packet.Attacker));
        var hit = Assert.Single(packet.Hits);
        Assert.True(ActorId.IsPlayer(hit.Target));
        Assert.Equal(225u, Assert.Single(hit.Damage).Amount);
    }

    private static byte[] PlayerEntry(byte[] name, float x = 85355)
    {
        byte[] head = new byte[56];
        BinaryPrimitives.WriteUInt64LittleEndian(head, 0x0482000000000001);
        foreach (int at in (int[])[16, 20, 24]) BinaryPrimitives.WriteSingleLittleEndian(head.AsSpan(at), x);
        return [9, 9, 9, .. head, (byte)name.Length, 0, .. name, 0x32, 0xE0];
    }

    [Theory]
    [InlineData("Panos")]
    [InlineData("乂丶Wolf丶乂")]
    [InlineData("Ворон")]
    public void Player_names_are_found(string name) =>
        Assert.Equal([(0x0482000000000001ul, name)], NameParser.Parse(PlayerEntry(System.Text.Encoding.UTF8.GetBytes(name))));

    [Fact]
    public void Things_that_only_resemble_names_are_skipped()
    {
        Assert.Empty(NameParser.Parse(PlayerEntry([0xFF, 0xFE, 0x41])));
        Assert.Empty(NameParser.Parse(PlayerEntry([0x41, 0x00, 0x42])));
        Assert.Empty(NameParser.Parse(PlayerEntry([0x41, 0x42, 0x43], x: 0)));
    }

    /// <summary>No real PvP packet was recorded yet: this is the monster's attack with a player put in its place.</summary>
    [Fact]
    public void Player_attack_on_a_player_is_read()
    {
        var packet = Parse(Packets.MonsterHitsPlayer.Replace("6dba090000b00010", "0300000000008204"));
        var hit = Assert.Single(packet.Hits);
        Assert.True(ActorId.IsPlayer(hit.Target));
        Assert.Equal(new DamageRecord(0x0482000000000003, 1, 225, 75), Assert.Single(hit.Damage));
    }

    [Fact]
    public void Cast_without_damage_has_no_hits() => Assert.Empty(Parse(Packets.NoDamage).Hits);

    [Fact]
    public void Truncated_packets_do_not_throw()
    {
        var full = Convert.FromHexString(Packets.AddedDamage);
        for (int n = 0; n < full.Length; n++) DamageParser.Parse(full.AsSpan(0, n));
    }

    [Fact]
    public void Frames_are_cut_and_unpacked_across_any_split()
    {
        var payload = Enumerable.Range(0, 300).Select(i => (byte)(i / 10)).ToArray();
        byte[] stream = [.. MakeFrame(0x0707, payload, pack: true), .. MakeFrame(0x040b, [1, 2, 3])];
        for (int cut = 1; cut < stream.Length; cut++)
        {
            var reader = new FrameReader(fromServer: true);
            List<Frame> frames = [.. reader.Append(stream[..cut]), .. reader.Append(stream[cut..])];
            Assert.Equal([0x0707, 0x040b], frames.Select(f => (int)f.Opcode));
            Assert.Equal(payload, frames[0].Payload);
        }
    }

    [Fact]
    public void Reader_recovers_after_garbage()
    {
        var reader = new FrameReader(fromServer: true);
        Assert.Empty(reader.Append([3, 0, 1, 1, 0, 0, 0, 0, 9, 9]));
        Assert.Equal(1, reader.Resyncs);
        Assert.Single(reader.Append(MakeFrame(0x0707, [1])));
    }

    [Fact]
    public void Segments_are_ordered_and_duplicates_dropped_over_the_sequence_wrap()
    {
        var tcp = new TcpReassembler();
        uint start = uint.MaxValue - 1;
        List<byte[]> got = [.. tcp.Accept(start, [1, 2], out _), .. tcp.Accept(start + 4, [5], out _)];
        got.AddRange(tcp.Accept(start, [1, 2], out _));
        got.AddRange(tcp.Accept(start + 1, [2, 3, 4], out _));
        Assert.Equal([1, 2, 3, 4, 5], got.SelectMany(x => x));
    }

    [Fact]
    public void Lost_segment_does_not_stall_the_stream_forever()
    {
        var tcp = new TcpReassembler();
        tcp.Accept(0, [1], out _);
        bool lost = false;
        int bytes = 0;
        for (uint i = 0; i < 300; i++)
        {
            bytes += tcp.Accept(10 + i, [7], out bool l).Sum(c => c.Length);
            lost |= l;
        }
        Assert.True(lost);
        Assert.Equal(300, bytes);
    }

    [Theory]
    [InlineData(0x1000B00000071271, true)]  // the first recordings
    [InlineData(0x1003E0000002491E, true)]  // another place
    [InlineData(0x0482000000000001, false)] // a player
    [InlineData(0x1003E00000000000, false)]
    public void Monster_ids_change_with_the_place(ulong id, bool monster) => Assert.Equal(monster, ActorId.IsMonster(id));
}
