using RavenDpsMeter.Core;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Tests;

/// <summary>Checks the parser against real recordings. Set RAVEN_CAPTURES to a ';' separated list of files to run it.</summary>
public class RecordedCaptureTests(ITestOutputHelper output)
{
    [Fact]
    public void Damage_explains_every_monster_hp_drop()
    {
        var files = Environment.GetEnvironmentVariable("RAVEN_CAPTURES")?.Split(';', StringSplitOptions.RemoveEmptyEntries) ?? [];
        Assert.SkipWhen(files.Length == 0, "RAVEN_CAPTURES is not set");
        foreach (var file in files)
        {
            var tracker = new CombatTracker(TimeSpan.FromHours(1));
            var pipeline = new MeterPipeline(tracker);
            var last = new Dictionary<ulong, (uint Hp, uint Version)>();
            int good = 0, wrong = 0, skipped = 0, added = 0;
            long unexplained = 0;
            pipeline.AttackSeen = attack =>
            {
                foreach (var hit in attack.Hits)
                {
                    if (!ActorId.IsMonster(hit.Target) || hit.Hp is not { } hp || hit.HpVersion is not { } version) continue;
                    long damage = hit.Damage.Sum(d => d.Amount);
                    added += hit.Damage.Count(d => d.Kind != 1);
                    if (last.TryGetValue(hit.Target, out var before))
                    {
                        bool match = before.Hp - damage == hp || hp == 0 && damage >= before.Hp;
                        if (match) good++;
                        else if (version == before.Version + 1 || version == before.Version + hit.Damage.Count)
                        {
                            wrong++;
                            output.WriteLine($"  wrong: {before.Hp} - {damage} != {hp} kinds {string.Join(',', hit.Damage.Select(d => d.Kind))}");
                        }
                        else { skipped++; unexplained += Math.Max(0, before.Hp - damage - hp); }
                    }
                    last[hit.Target] = (hp, version);
                }
            };
            DateTime end = default;
            int segments = 0;
            foreach (var segment in CaptureFile.Read(file)) { pipeline.Accept(segment); end = segment.Time; segments++; }
            var fight = tracker.Snapshot(end);
            Assert.Empty(tracker.Snapshot(end, FightKind.Players).Players); // these recordings hold no PvP
            output.WriteLine($"{Path.GetFileName(file)}: segments {segments}, frames {pipeline.FramesRead}, resyncs {pipeline.Resyncs}, " +
                $"good {good}, wrong {wrong}, hp changed elsewhere {skipped} (unexplained {unexplained} of {fight.TotalDamage}), added records {added}, me found {tracker.Me is not null}");
            foreach (var p in fight.Players)
                output.WriteLine($"  class {p.ClassId} named={p.Name is not null} me={p.IsMe} damage {p.Damage} dps {p.Dps:F0} hits {p.Hits} crits {p.Crits} strong {p.Strong} double {p.DoubleStrong} skills {p.Skills.Count}");
            foreach (var p in fight.Players)
                output.WriteLine($"  received: class {p.ClassId} me={p.IsMe} {p.TakenDamage} absorbed {p.Absorbed} hits {p.Taken.Sum(t => t.Hits)} max {p.BiggestTaken}");
            Assert.Equal((3, 0), (fight.Players.Count, fight.Outsiders)); // all three are in one party
            Assert.Equal(0, pipeline.Resyncs);
            Assert.Equal(0, wrong);
        }
    }

    [Fact]
    public void A_recording_made_by_the_meter_reads_back_the_same()
    {
        var written = new[]
        {
            new Segment(new DateTime(2026, 12, 22, 10, 5, 7, 250, DateTimeKind.Utc), true, 4_000_000_000, [1, 2, 3]),
            new Segment(new DateTime(2026, 12, 22, 10, 5, 8, 0, DateTimeKind.Utc), false, 17, [])
        };
        string path = Path.GetTempFileName();
        try
        {
            using (var writer = new BinaryWriter(File.Create(path)))
                foreach (var segment in written) CaptureFile.Write(writer, segment);
            var read = CaptureFile.Read(path).ToList();
            Assert.Equal(2, read.Count);
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(written[i].Time, read[i].Time, TimeSpan.FromMilliseconds(1));
                Assert.Equal(written[i].FromServer, read[i].FromServer);
                Assert.Equal(written[i].Seq, read[i].Seq);
                Assert.Equal(written[i].Data, read[i].Data);
            }
        }
        finally { File.Delete(path); }
    }
}
