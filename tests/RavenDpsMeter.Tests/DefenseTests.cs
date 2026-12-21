using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Defense;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Tests;

public class DefenseTests
{
    private const ulong Me = 0x0482000000000001, Rival = 0x0483000000000002, Wolf = 0x1000B0000009BA6D;
    private const ulong Bite = 0x1000000, Slash = 103000021;
    private static readonly DateTime T0 = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    private static AttackPacket Hit(ulong from, ulong skill, uint amount, byte flags = 0x10, uint absorbed = 0, byte kind = 1) =>
        new(from, Me, skill, [new TargetHit(Me, flags, null, null, [new DamageRecord(from, kind, amount, absorbed)])]);

    [Fact]
    public void Only_hits_on_you_during_the_measurement_count()
    {
        var meter = new DefenseMeter();
        meter.Count(T0, Hit(Wolf, Bite, 100), Me); // before the start
        meter.Start(T0, "без камня");
        meter.Count(T0.AddSeconds(1), Hit(Wolf, Bite, 100), Me);
        meter.Count(T0.AddSeconds(2), Hit(Wolf, Bite, 300, flags: 0x30), Me);   // critical: not plain
        meter.Count(T0.AddSeconds(3), Hit(Wolf, Bite, 150, flags: 0x11), Me);   // strong: not plain
        meter.Count(T0.AddSeconds(4), Hit(Wolf, Bite, 60, absorbed: 40), Me);   // the shield took part of it
        meter.Count(T0.AddSeconds(5), Hit(Wolf, Bite, 20, kind: 2), Me);        // a tick is no hit
        meter.Count(T0.AddSeconds(6), Hit(Rival, Slash, 500), Me);
        meter.Count(T0.AddSeconds(7), new AttackPacket(Me, Wolf, Slash, [new TargetHit(Wolf, 0x10, null, null, [new DamageRecord(Me, 1, 999)])]), Me);
        var probe = meter.Stop(T0.AddSeconds(8))!;

        Assert.False(meter.Running);
        Assert.Equal(("без камня", 8.0), (probe.Name, probe.Seconds));
        var bite = probe.Sources.Single(s => s.Skill == Bite);
        Assert.Equal((4, 1, 1, 630L, 40L), (bite.Hits, bite.Crits, bite.Strong, bite.Damage, bite.Absorbed));
        Assert.Equal((2, 100.0, 0.0), (bite.Plain, bite.PlainAverage, bite.PlainSpread));
        Assert.Equal(Rival.ToString("X16"), probe.Sources.Single(s => s.Skill == Slash).Attacker);
        Assert.Equal(300, bite.Biggest); // the tick of 20 and the shielded 60+40 are smaller
    }

    [Fact]
    public void The_tracker_feeds_the_meter_once_it_knows_you()
    {
        var tracker = new CombatTracker(TimeSpan.FromSeconds(15));
        tracker.Defense.Start(T0, "a");
        tracker.OnAttack(T0, Hit(Wolf, Bite, 100)); // you are not known yet
        tracker.OnMe(Me);
        tracker.OnAttack(T0.AddSeconds(1), Hit(Wolf, Bite, 100));
        Assert.Equal(1, tracker.Defense.Stop(T0.AddSeconds(2))!.Hits);
    }

    private static Probe Measured(string name, ulong skill, params double[] hits)
    {
        var meter = new DefenseMeter();
        meter.Start(T0, name);
        foreach (double h in hits) meter.Count(T0, Hit(Wolf, skill, (uint)h), Me);
        return meter.Stop(T0)!;
    }

    [Fact]
    public void A_clear_drop_is_sure_and_noise_is_not()
    {
        var before = Measured("без", Bite, 1000, 1040, 960, 1020, 980, 1010, 990, 1000);
        var after = Measured("с", Bite, 900, 940, 860, 920, 880, 910, 890, 900);
        var clear = DefenseMeter.Compare(before, after);
        Assert.Equal(-0.10, clear.Overall!.Value.Change, 3);
        Assert.True(clear.Overall.Value.Sure);

        var noisy = DefenseMeter.Compare(Measured("1", Bite, 600, 1400, 800, 1200, 1000), Measured("2", Bite, 1300, 700, 1100, 900, 950));
        Assert.False(noisy.Overall!.Value.Sure);
    }

    [Fact]
    public void Sources_met_in_one_measurement_only_or_too_rarely_are_left_out()
    {
        var comparison = DefenseMeter.Compare(Measured("a", Bite, 100, 100, 100, 100, 100), Measured("b", Slash, 100, 100, 100, 100, 100));
        Assert.Empty(comparison.Sources);
        Assert.Null(comparison.Overall);
        Assert.Empty(DefenseMeter.Compare(Measured("a", Bite, 100, 100), Measured("b", Bite, 90, 90)).Sources);
    }
}
