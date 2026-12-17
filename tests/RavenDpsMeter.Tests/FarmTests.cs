using RavenDpsMeter.Core;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Farm;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Tests;

public class FarmTests(ITestOutputHelper output)
{
    private const ulong Me = 0x0482000000000001;
    private static readonly DateTime T0 = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private readonly FarmTracker farm = new();

    // real messages; item instance ids are kept, they say nothing about the player
    private const string KillReward = "00000000000000000100017501000000000000" + "15afedaa00000000" + "c0270900" + "2b108c000000030000000e0000000100000000000000" + "01001a59530000000000" + "1e158c000000030000000e0000000100000000000000" + "000000";
    private const string PotionUsed = "0100610c0000600c000000000000cab33201fa2040010000af14012f050600000004000000010000000000000000000000000000000000000000000001010000";
    private const string Drop = "0000000000000100011de90c0000006e158b8f6d000100000000000000704eb06300000000ef0b67f600000000510301000000040000" + "00c90000000000000000000000000000000000000000000000";

    private static long Gold(string hex) => FarmParser.GoldGained(Convert.FromHexString(hex));

    private void Kill(double at, long gained = 100)
    {
        farm.OnMonsterDeath(T0.AddSeconds(at));
        farm.OnExperience(T0.AddSeconds(at), Me, gained);
    }

    [Fact]
    public void Only_gold_is_read_from_the_inventory()
    {
        Assert.Equal([373, 0, 0], [Gold(KillReward), Gold(PotionUsed), Gold(Drop)]);
    }

    [Fact]
    public void Truncated_messages_do_not_throw()
    {
        foreach (var hex in (string[])[KillReward, PotionUsed, Drop])
        {
            var full = Convert.FromHexString(hex);
            for (int n = 0; n < full.Length; n++) { FarmParser.GoldGained(full.AsSpan(0, n)); FarmParser.Experience(full.AsSpan(0, n)); }
        }
    }

    [Fact]
    public void Rates_leave_pauses_out()
    {
        Kill(0); Kill(60); Kill(60 + 600); Kill(60 + 600 + 60);
        var s = farm.Current(T0.AddSeconds(720))!;
        Assert.Equal((4, 400L, 120.0), (s.Kills, s.Experience, s.Seconds));
        Assert.Equal(12000, s.PerHour(s.Experience));
        Assert.Equal(150, farm.Current(T0.AddSeconds(750))!.Seconds);
        Assert.Equal(120, farm.Current(T0.AddSeconds(1000))!.Seconds);
        Assert.True(farm.IsPaused(T0.AddSeconds(1000)));
    }

    [Fact]
    public void Quest_reward_is_kept_out_of_the_rates()
    {
        Kill(0); Kill(5);
        farm.OnExperience(T0.AddSeconds(5), Me, 1_000_000);
        farm.OnExperience(T0.AddSeconds(30), Me, 90); // killed by something the meter did not see
        var s = farm.Current(T0.AddSeconds(30))!;
        Assert.Equal((3, 290L, 1_000_000L), (s.Kills, s.Experience, s.OtherExperience));
        Assert.Equal(1_000_290, farm.Gained);
    }

    [Fact]
    public void Gold_counts_only_while_farming()
    {
        farm.OnGold(T0.AddSeconds(-60), 5);
        farm.OnGold(T0.AddSeconds(-.1), 7);
        Kill(0);
        farm.OnGold(T0.AddSeconds(10), 3);
        farm.OnGold(T0.AddSeconds(500), 100);
        Assert.Equal(10, farm.Current(T0.AddSeconds(500))!.Gold);
    }

    [Fact]
    public void Another_place_break_or_character_starts_a_new_session()
    {
        farm.OnOwnPosition(1000, 1000); Kill(0); Kill(10);
        farm.OnOwnPosition(9000, 1000); Kill(20);
        Assert.Empty(farm.TakeFinished(T0.AddSeconds(20)));
        farm.OnOwnPosition(60000, 1000); Kill(30);
        var first = Assert.Single(farm.TakeFinished(T0.AddSeconds(30)));
        Assert.Equal((3, 20.0), (first.Kills, first.Seconds));
        Assert.Empty(farm.TakeFinished(T0.AddSeconds(1000)));
        Assert.Single(farm.TakeFinished(T0.AddSeconds(3000)));
        Kill(3630);
        farm.OnMonsterDeath(T0.AddSeconds(3640));
        farm.OnExperience(T0.AddSeconds(3640), Me + 1, 100);
        Assert.Single(farm.TakeFinished(T0.AddSeconds(3640)));
        farm.End();
        farm.End();
        Assert.Single(farm.TakeFinished(T0.AddSeconds(3640)));
    }

    [Fact]
    public void Places_are_recognised_and_summed()
    {
        FarmSession At(double x, string place, int kills, double seconds) => new() { X = x, Y = 5, Place = place, Kills = kills, Seconds = seconds, Gold = kills };
        List<FarmSession> known = [At(0, "Лес", 10, 60), At(100_000, "Место 1", 4, 60)];
        Assert.Equal("Лес", PlaceTotals.NameFor(At(5000, "", 1, 1), known));
        Assert.Equal("Место 1", PlaceTotals.NameFor(At(99_000, "", 1, 1), known));
        Assert.Equal("Место 2", PlaceTotals.NameFor(At(50_000, "", 1, 1), known));
        Assert.Equal("Место 2", PlaceTotals.NameFor(new FarmSession(), known));
        var forest = PlaceTotals.Sum([.. known, At(100, "Лес", 20, 120)]).Single(p => p.Place == "Лес");
        Assert.Equal((30, 180.0, 30L, 600.0), (forest.Kills, forest.Seconds, forest.Gold, forest.PerHour(forest.Kills)));
    }

    [Fact]
    public void Time_to_level_needs_two_readings()
    {
        var level = new LevelProgress();
        level.Read(40, 0);
        Assert.Null(level.Left(500, 1000));
        level.Read(50, 1000);
        Assert.Equal(60, level.PercentNow(2000));
        Assert.Equal(4, level.Left(2000, 1000)!.Value.TotalHours, 6);
        level.Read(1, 3000); // next level
        Assert.Null(level.Left(3000, 1000));
    }

    [Fact]
    public void Finished_fights_are_handed_over_once()
    {
        var tracker = new CombatTracker(TimeSpan.FromSeconds(15));
        AttackPacket Hit(uint damage) => new(Me, 0x1000B00000000005, 108000121, [new TargetHit(0x1000B00000000005, 0, null, null, [new DamageRecord(Me, 1, damage)])]);
        tracker.OnMe(Me);
        tracker.OnAttack(T0, Hit(100));
        tracker.OnAttack(T0.AddSeconds(10), Hit(300));
        Assert.Empty(tracker.TakeFinished(T0.AddSeconds(20)));
        var fight = Assert.Single(tracker.TakeFinished(T0.AddSeconds(60)));
        Assert.Equal((T0, 400L, 300L, true), (fight.Start, fight.Fight.TotalDamage, fight.Fight.Players[0].Skills[0].Biggest, fight.Fight.Players[0].IsMe));
        Assert.Empty(tracker.TakeFinished(T0.AddSeconds(61)));
        tracker.OnAttack(T0.AddSeconds(100), Hit(5));
        tracker.OnAttack(T0.AddSeconds(200), Hit(6)); // the pause was not noticed in time
        tracker.Reset(FightKind.Monsters);
        Assert.Equal([5L, 6L], tracker.TakeFinished(T0.AddSeconds(200)).Select(f => f.Fight.TotalDamage));
    }

    /// <summary>Counts taken from the recordings by a separate script.</summary>
    [Fact]
    public void Recorded_farming_adds_up()
    {
        var files = Environment.GetEnvironmentVariable("RAVEN_CAPTURES")?.Split(';', StringSplitOptions.RemoveEmptyEntries) ?? [];
        Assert.SkipWhen(files.Length == 0, "RAVEN_CAPTURES is not set");
        foreach (var file in files)
        {
            var tracker = new CombatTracker(TimeSpan.FromSeconds(15));
            var tracked = new FarmTracker();
            var pipeline = new MeterPipeline(tracker, tracked);
            DateTime end = default;
            foreach (var segment in CaptureFile.Read(file)) { pipeline.Accept(segment); end = segment.Time; }
            var fights = tracker.TakeFinished(end, all: true);
            Assert.Empty(tracked.TakeFinished(end));
            var s = tracked.Current(end)!;
            output.WriteLine($"{Path.GetFileName(file)}: kills {s.Kills}, exp {s.Experience} other {s.OtherExperience} = {tracked.Gained}, gold {s.Gold}, seconds {s.Seconds:F0}, at {s.X:F0} {s.Y:F0}, " +
                $"fights {string.Join(' ', fights.Select(f => $"{f.Fight.Duration.TotalSeconds:F0}s"))}");
            Assert.Equal(0, s.OtherExperience);
            Assert.True(s.Kills > 0 && s.Gold > 0);
            if (Path.GetFileName(file) is "a.bin" or "b.bin" or "c.bin") // the first place; monsters elsewhere give other gold
                Assert.InRange((double)s.Gold / s.Kills, 371, 374);
        }
    }
}
