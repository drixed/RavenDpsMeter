using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Tests;

public class CombatTests
{
    private const ulong Anna = 0x0482000000000001, Boris = 0x0483000000000002, Wolf = 0x1000B0000009BA6D;
    private static readonly DateTime T0 = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private readonly CombatTracker tracker = new(TimeSpan.FromSeconds(15));

    private static AttackPacket Attack(ulong who, ulong skill, uint damage, ulong target = Wolf, byte flags = 0x10, params DamageRecord[] added) =>
        new(who, target, skill, [new TargetHit(target, flags, null, null, [new DamageRecord(who, 1, damage), .. added])]);

    [Fact]
    public void Damage_is_split_by_the_kind_of_hit()
    {
        tracker.OnAttack(T0, Attack(Anna, 104000021, 100));                                        // plain
        tracker.OnAttack(T0, Attack(Anna, 104000021, 200, flags: 0x30));                           // critical
        tracker.OnAttack(T0, Attack(Anna, 104000021, 150, Wolf, 0x11, new DamageRecord(Anna, 15, 50))); // strong with an added part
        tracker.OnAttack(T0, Attack(Anna, 104000021, 400, flags: 0x32));                           // critical and double strong

        var skill = tracker.Snapshot(T0).Players.Single().Skills.Single();
        Assert.Equal((100L, 200L, 200L, 400L), (skill.PlainDamage, skill.CritDamage, skill.StrongDamage, skill.BothDamage));
        Assert.Equal([new(100, 1, 100), new(200, 1, 200), new(200, 1, 150), new(0, 0, 0), new(400, 1, 400)], skill.ByKind);
        Assert.Equal(4, skill.Recent.Count);
        Assert.Equal(new SkillCast(T0, 200, 1, false, 1, 1, null), skill.Recent[2]); // the added part belongs to its cast
        Assert.Equal(2, skill.Recent[3].Bash);

        tracker.OnAttack(T0, Attack(Anna, 104000021, 300, flags: 0x12)); // Double Bash
        skill = tracker.Snapshot(T0).Players.Single().Skills.Single();
        Assert.Equal((500L, 300L, new KindStats(300, 1, 300)), (skill.StrongDamage, skill.DoubleDamage, skill.ByKind[3]));
    }

    [Fact]
    public void A_cast_on_two_targets_is_one_cast_and_only_the_last_are_kept()
    {
        const ulong Bear = 0x1000B0000009BA70;
        tracker.OnAttack(T0, new AttackPacket(Anna, Wolf, 104000021,
            [new TargetHit(Wolf, 0x30, null, null, [new DamageRecord(Anna, 1, 100)]), new TargetHit(Bear, 0x10, null, null, [new DamageRecord(Anna, 1, 50)])]) { Distance = 5 });
        for (int i = 1; i <= CombatTracker.RecentKept; i++) tracker.OnAttack(T0.AddSeconds(i), Attack(Anna, 104000021, 10));

        var recent = tracker.Snapshot(T0.AddSeconds(30)).Players.Single().Skills.Single().Recent;
        Assert.Equal(CombatTracker.RecentKept, recent.Count);
        Assert.Equal(T0.AddSeconds(1), recent[0].Time);

        tracker.Reset(FightKind.Monsters);
        tracker.OnAttack(T0.AddSeconds(60), new AttackPacket(Anna, Wolf, 104000021,
            [new TargetHit(Wolf, 0x30, null, null, [new DamageRecord(Anna, 1, 100)]), new TargetHit(Bear, 0x10, null, null, [new DamageRecord(Anna, 1, 50)])]) { Distance = 5 });
        Assert.Equal(new SkillCast(T0.AddSeconds(60), 150, 2, true, 0, 2, 5), tracker.Snapshot(T0.AddSeconds(60)).Players.Single().Skills.Single().Recent.Single());
    }

    [Fact]
    public void Range_counts_each_cast_once_and_no_ticks()
    {
        const ulong Bear = 0x1000B0000009BA70;
        // one cast hitting two monsters, then a tick of damage over time far away, then a closer cast
        tracker.OnAttack(T0, new AttackPacket(Anna, Wolf, 104000021,
            [new TargetHit(Wolf, 0x10, null, null, [new DamageRecord(Anna, 1, 100)]), new TargetHit(Bear, 0x10, null, null, [new DamageRecord(Anna, 1, 100)])]) { Distance = 8 });
        tracker.OnAttack(T0.AddSeconds(1), new AttackPacket(Anna, Wolf, 104000021,
            [new TargetHit(Wolf, 0x10, null, null, [new DamageRecord(Anna, 2, 10)])]) { Distance = 30 });
        tracker.OnAttack(T0.AddSeconds(2), Attack(Anna, 104000021, 100) with { Distance = 4 });

        var skill = tracker.Snapshot(T0.AddSeconds(2)).Players.Single().Skills.Single();
        Assert.Equal((2, 6.0, 8.0, 4.0), (skill.Casts, skill.Range, skill.MaxRange, skill.LastRange));
    }

    [Fact]
    public void Opponent_range_is_how_far_they_hit_the_party_from()
    {
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Attack(Anna, 103000021, 500, target: Boris) with { Distance = 3 });
        tracker.OnAttack(T0.AddSeconds(1), Attack(Boris, 103000021, 400, target: Anna) with { Distance = 7 });

        var fight = tracker.Snapshot(T0.AddSeconds(1), FightKind.Players);
        Assert.Equal(3, fight.Players.Single(p => p.IsMe).Skills.Single().MaxRange);
        Assert.Equal(7, fight.Opponents.Single().Skills.Single().MaxRange);
    }

    [Theory]
    [InlineData(108000121, "Liston: Harvest")]
    [InlineData(108000123, "Liston: Harvest")]
    [InlineData(104000021, "Shadow Shot")]
    [InlineData(104000141, "Скилл №14")]
    [InlineData(0x0632ea97, "Инстинкт хищника")]
    [InlineData(0x06516f17, "Древняя слава")]
    [InlineData(0x06516e95, "Удар с небес")]
    [InlineData(0x06516f3f, "Люмен Пульс (взрыв)")]
    [InlineData(0x067f35d7, "Последний выживший")]
    [InlineData(101000151, "Guardian's Will")]
    [InlineData(108000151, "Hollow: Soul Link")]
    [InlineData(0x1dbe2a41, "Боевое мастерство")]
    [InlineData(0x1833120d, "Священный огонь")]
    [InlineData(0x17e6c6cd, "Тяжёлая сеть из цепей")]
    [InlineData(104000181, "Ebony Tusk?")]
    [InlineData(108000181, "Phasing Rush")]
    [InlineData(106000131, "День славы")]
    [InlineData(110000021, "Line Break")]
    [InlineData(110000181, "Скилл №18")]
    [InlineData(104000901, "Обычная атака 1")]
    [InlineData(108000911, "Обычная атака 2")]
    [InlineData(499001821, "Burning Impact")]
    [InlineData(499001361, "Focus")]
    [InlineData(499003221, "Triple Nine Break 3")]
    [InlineData(499001791, "Blood Explosion?")]
    [InlineData(499001611, "Небесный камень 161")]
    [InlineData(0, "Урон со временем")]
    [InlineData(405000041, "Небесный камень 405-4")]
    [InlineData(365301011, "Скилл 36530101")]
    [InlineData(200013901, "Монстр 13")]
    [InlineData(200228021, "Монстр 228, скилл 2")]
    public void Default_skill_names(ulong id, string name) => Assert.Equal(name, SkillNumber.DefaultName(id));

    [Theory]
    [InlineData(101, "Vanguard")]
    [InlineData(108, "Deathbringer")]
    [InlineData(110, "Warlord")]
    [InlineData(111, null)]
    [InlineData(0, null)]
    public void Class_names(int id, string? name) => Assert.Equal(name, ClassNames.Of(id));

    [Fact]
    public void Skill_name_survives_a_new_level() => Assert.Equal(SkillNumber.Of(108000121), SkillNumber.Of(108000122));

    [Fact]
    public void Totals_shares_and_dps()
    {
        tracker.OnAttack(T0, Attack(Anna, 108001935, 3000));
        tracker.OnAttack(T0.AddSeconds(10), Attack(Boris, 104000901, 1000, flags: 0x30));
        var fight = tracker.Snapshot(T0.AddSeconds(11));
        Assert.Equal(TimeSpan.FromSeconds(10), fight.Duration);
        Assert.Equal([Anna, Boris], fight.Players.Select(p => p.Id));
        Assert.Equal((300.0, 0.75, 108, 0), (fight.Players[0].FightDps, fight.Players[0].Share, fight.Players[0].ClassId, fight.Players[0].Crits));
        Assert.Equal(1, fight.Players[1].Crits);
    }

    [Fact]
    public void Strangers_fighting_each_other_are_not_your_fight()
    {
        tracker.OnAttack(T0, Attack(Anna, 103000021, 500, target: Boris));
        tracker.OnAttack(T0.AddSeconds(1), Attack(Boris, 103000021, 400, target: Anna));
        tracker.OnAttack(T0.AddSeconds(1), Attack(Anna, 103000021, 300));
        Assert.Empty(tracker.Snapshot(T0.AddSeconds(2), FightKind.Players).Players);
        Assert.Single(tracker.Snapshot(T0.AddSeconds(2)).Players); // monsters: the first hits count before you are known
        Assert.Empty(tracker.TakeFinished(T0.AddSeconds(60))); // but nothing goes to the journal
    }

    [Fact]
    public void Fights_nearby_are_sorted_into_parties()
    {
        const ulong Vera = Anna + 7, Gleb = Anna + 8, Dima = Anna + 9, Red = 0x0502007F000000A1, Blue = 0x0502007F000000B2;
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Marked(Boris, 1, Red));
        tracker.OnAttack(T0, Marked(Vera, 1, Red));
        tracker.OnAttack(T0, Marked(Gleb, 1, Blue));
        tracker.OnAttack(T0.AddSeconds(1), Attack(Boris, 103000021, 500, target: Gleb));
        tracker.OnAttack(T0.AddSeconds(2), Attack(Gleb, 103000021, 300, target: Boris));
        tracker.OnAttack(T0.AddSeconds(2), Attack(Dima, 107000021, 200, target: Vera)); // a fight of its own for now
        Assert.Equal(2, tracker.Brawls(T0.AddSeconds(3)).Count);

        tracker.OnAttack(T0.AddSeconds(3), Attack(Vera, 103000021, 400, target: Gleb)); // Vera joins: one fight now
        var brawl = tracker.Brawls(T0.AddSeconds(4)).Single();
        Assert.Equal(TimeSpan.FromSeconds(2), brawl.Duration);
        Assert.Equal([(Red, true, 900L), (Blue, true, 300L), (0ul, false, 200L)], brawl.Groups.Select(g => (g.Party, g.Known, g.Players.Sum(p => p.Damage))));
        Assert.Equal([Boris, Vera], brawl.Groups[0].Players.Select(p => p.Id));
        Assert.Equal((900L, 300L), (brawl.Players.Single(p => p.Id == Gleb).TakenDamage, brawl.Players.Single(p => p.Id == Gleb).Damage));
        Assert.Equal([(Boris, Gleb, 500L), (Vera, Gleb, 400L), (Gleb, Boris, 300L), (Dima, Vera, 200L)],
            brawl.Hits.Select(h => (h.Attacker, h.Target, h.Damage)));
        Assert.Empty(tracker.Snapshot(T0.AddSeconds(4), FightKind.Players).Players); // you were not in it

        for (int i = 0; i < CombatTracker.BrawlsKept + 2; i++)
            tracker.OnAttack(T0.AddSeconds(100 + i * 30), Attack(Dima + 10 + (ulong)i, 103000021, 1, target: Dima + 20 + (ulong)i));
        Assert.Equal(CombatTracker.BrawlsKept, tracker.Brawls(T0.AddSeconds(400)).Count);
        Assert.False(tracker.Brawls(T0.AddSeconds(400))[0].Active);
    }

    [Fact]
    public void Dps_counts_a_pause_for_three_seconds()
    {
        foreach (int second in new[] { 0, 1, 2, 12, 13 }) tracker.OnAttack(T0.AddSeconds(second), Attack(Anna, 108001935, 600));
        var anna = tracker.Snapshot(T0.AddSeconds(14)).Players.Single();
        Assert.Equal(TimeSpan.FromSeconds(6), anna.ActiveTime); // 1 + 1 + 3 of the 10 second pause + 1
        Assert.Equal((500.0, 3000 / 13.0), (anna.Dps, anna.FightDps));
    }

    [Fact]
    public void A_few_quick_hits_count_for_three_seconds()
    {
        tracker.OnAttack(T0, Attack(Anna, 108001935, 100));
        tracker.OnAttack(T0.AddSeconds(10), Attack(Anna, 108001935, 100));
        for (int i = 0; i < 3; i++) tracker.OnAttack(T0.AddSeconds(5 + i * 0.1), Attack(Boris, 105000011, 3000));
        var boris = tracker.Snapshot(T0.AddSeconds(11)).Players.Single(p => p.Id == Boris);
        Assert.Equal(3000.0, boris.Dps); // 9 000 over 3 seconds, not over 0.2
    }

    [Fact]
    public void Added_damage_counts_but_is_not_a_hit()
    {
        tracker.OnAttack(T0, Attack(Anna, 1, 25112, added: new DamageRecord(Anna, 15, 2057)));
        var player = Assert.Single(tracker.Snapshot(T0).Players);
        Assert.Equal((27169L, 1), (player.Damage, player.Hits));
    }

    [Fact]
    public void Strong_hits_are_counted_apart_from_criticals()
    {
        foreach (byte flags in (byte[])[0x10, 0x11, 0x12, 0x30, 0x31]) tracker.OnAttack(T0, Attack(Anna, 1, 100, flags: flags));
        var player = Assert.Single(tracker.Snapshot(T0).Players);
        Assert.Equal((5, 2, 3, 1), (player.Hits, player.Crits, player.Strong, player.DoubleStrong));
    }

    [Fact]
    public void Damage_between_players_is_a_fight_of_its_own()
    {
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Attack(Wolf, 5, 100, target: Anna));
        tracker.OnAttack(T0, Attack(Anna, 5, 50, target: Anna));
        Assert.Equal((0L, 100L), (tracker.Snapshot(T0).TotalDamage, tracker.Snapshot(T0).Players[0].TakenDamage));
        Assert.Empty(tracker.Snapshot(T0, FightKind.Players).Players);

        tracker.OnAttack(T0, Attack(Anna, 5, 100, target: Boris));
        tracker.OnAttack(T0, Attack(Anna, 5, 7));
        Assert.Equal(100, tracker.Snapshot(T0, FightKind.Players).TotalDamage);
        Assert.Equal(7, tracker.Snapshot(T0).TotalDamage);

        tracker.Reset(FightKind.Players);
        Assert.Empty(tracker.Snapshot(T0, FightKind.Players).Players);
        Assert.Equal(7, tracker.Snapshot(T0).TotalDamage);
    }

    [Fact]
    public void Received_damage_is_counted_for_the_victim()
    {
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Attack(Anna, 108000121, 500));
        tracker.OnAttack(T0, new(Wolf, Anna, 200013901, [new TargetHit(Anna, 0x10, null, null, [new DamageRecord(Wolf, 1, 184, 61)])]));
        tracker.OnAttack(T0.AddSeconds(1), new(Wolf + 1, Anna, 200013901, [new TargetHit(Anna, 0x10, null, null, [new DamageRecord(Wolf + 1, 1, 0, 50)])]));
        tracker.OnAttack(T0.AddSeconds(2), Attack(Boris, 104000021, 300, target: Anna));
        var anna = tracker.Snapshot(T0).Players.Single(p => p.Id == Anna);
        Assert.Equal((108, 500L, 184L, 111L, 184L), (anna.ClassId, anna.Damage, anna.TakenDamage, anna.Absorbed, anna.BiggestTaken));
        Assert.Equal((0ul, 200013901ul, 2), (anna.Taken[0].Source, anna.Taken[0].SkillId, anna.Taken[0].Hits));

        anna = tracker.Snapshot(T0, FightKind.Players).Players.Single(p => p.Id == Anna);
        Assert.Equal((0L, 300L), (anna.Damage, anna.TakenDamage));
        Assert.Equal((Boris, 104000021ul), (anna.Taken[0].Source, anna.Taken[0].SkillId));
    }

    [Fact]
    public void Only_receiving_damage_is_shown_but_not_kept()
    {
        tracker.OnAttack(T0, new(Wolf, Anna, 5, [new TargetHit(Anna, 0x10, null, null, [new DamageRecord(Wolf, 1, 0, 50)])]));
        var anna = Assert.Single(tracker.Snapshot(T0).Players);
        Assert.Equal((0.0, 0.0, 50L), (anna.Share, anna.Taken[0].Share, anna.Absorbed));
        Assert.Empty(tracker.TakeFinished(T0, all: true));
    }

    private const ulong Party = 0x0502007F00000065;

    private static AttackPacket Marked(ulong who, uint damage, ulong party, ulong until = 1) =>
        Attack(who, 104000021, damage) with { Parties = [new PartyMark(who, party, until)] };

    [Fact]
    public void Players_outside_the_party_are_left_out_and_do_not_stretch_the_fight()
    {
        const ulong stranger = Boris + 1;
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Marked(Anna, 100, Party));
        tracker.OnAttack(T0.AddSeconds(1), Marked(Boris, 60, Party));
        tracker.OnAttack(T0.AddSeconds(2), Marked(stranger, 1000, 0));
        tracker.OnAttack(T0.AddSeconds(2), Attack(Anna, 104000021, 100));
        tracker.OnAttack(T0.AddSeconds(8), Attack(stranger, 104000021, 1000));

        var fight = tracker.Snapshot(T0.AddSeconds(8));
        Assert.Equal([Anna, Boris], fight.Players.Select(p => p.Id));
        Assert.Equal((260L, 2.0, 1), (fight.TotalDamage, fight.Duration.TotalSeconds, fight.Outsiders));

        var all = tracker.Snapshot(T0.AddSeconds(8), everyone: true);
        Assert.Equal([(stranger, Side.Outsider), (Anna, Side.Party), (Boris, Side.Party)], all.Players.Select(p => (p.Id, p.Side)));
        Assert.Equal(100.0, all.Players[1].Dps);

        tracker.OnAttack(T0.AddSeconds(60), Attack(stranger, 104000021, 1000));
        Assert.Equal(260, tracker.Snapshot(T0.AddSeconds(60)).TotalDamage);
    }

    private static AttackPacket Hit(ulong who, ulong target, uint damage, ulong party, uint absorbed = 0) =>
        new(who, target, 104000021, [new TargetHit(target, 0x10, null, null, [new DamageRecord(who, 1, damage, absorbed)])])
            { Parties = [new PartyMark(who, party, 1)] };

    [Fact]
    public void Fight_between_players_is_split_into_party_opponents_and_outsiders()
    {
        const ulong enemy = Boris + 1, healer = Boris + 2, stranger = Boris + 3, victim = Boris + 4;
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Hit(stranger, victim, 999, 0)); // before the own fight: no fight starts
        Assert.Empty(tracker.Snapshot(T0, FightKind.Players).Players);

        tracker.OnAttack(T0.AddSeconds(1), Hit(Anna, enemy, 100, Party));
        tracker.OnAttack(T0.AddSeconds(2), Hit(Boris, healer, 50, Party));
        tracker.OnAttack(T0.AddSeconds(3), Hit(enemy, Anna, 70, 0x05000000000000AA, absorbed: 5));
        tracker.OnAttack(T0.AddSeconds(3), Hit(enemy, Boris, 30, 0x05000000000000AA));
        tracker.OnAttack(T0.AddSeconds(3), Hit(enemy, victim, 4000, 0x05000000000000AA)); // not against the party
        tracker.OnAttack(T0.AddSeconds(4), Hit(stranger, enemy, 500, 0));                 // not from the party
        tracker.OnAttack(T0.AddSeconds(5), Hit(Anna, enemy, 100, Party));
        tracker.OnAttack(T0.AddSeconds(14), Hit(stranger, victim, 999, 0));

        var fight = tracker.Snapshot(T0.AddSeconds(14), FightKind.Players);
        Assert.Equal([(Anna, 200L, 70L), (Boris, 50L, 30L)], fight.Players.Select(p => (p.Id, p.Damage, p.TakenDamage)));
        Assert.Equal([(enemy, 100L, 200L), (healer, 0L, 50L)], fight.Opponents.Select(p => (p.Id, p.Damage, p.TakenDamage)));
        Assert.All(fight.Opponents, p => Assert.Equal(Side.Opponent, p.Side));
        Assert.Equal((2, Anna), (fight.Opponents[0].Skills[0].Hits, fight.Opponents[0].Taken[0].Source));
        Assert.Equal((250L, 4.0, 1), (fight.TotalDamage, fight.Duration.TotalSeconds, fight.Outsiders));
        Assert.False(tracker.Snapshot(T0.AddSeconds(21), FightKind.Players).Active); // strangers do not keep it going

        Assert.Equal(3, tracker.Snapshot(T0.AddSeconds(14), FightKind.Players, everyone: true).Players.Count(p => p.Damage > 0));
        Assert.Empty(tracker.Snapshot(T0.AddSeconds(14)).Players);
    }

    [Fact]
    public void Being_killed_without_hitting_back_is_kept()
    {
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Hit(Boris, Anna, 70, 0));
        tracker.OnAttack(T0.AddSeconds(12), Hit(Boris, Anna, 70, 0));
        var fight = Assert.Single(tracker.TakeFinished(T0.AddSeconds(60))).Fight;
        Assert.Equal((0L, 12.0, 140L), (fight.TotalDamage, fight.Duration.TotalSeconds, Assert.Single(fight.Opponents).Damage));
    }

    [Fact]
    public void Leaving_the_party_keeps_the_running_fight_and_an_old_effect_does_not_bring_it_back()
    {
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Marked(Anna, 100, Party, 1));
        tracker.OnAttack(T0, Marked(Boris, 60, Party, 1));
        tracker.OnAttack(T0.AddSeconds(1), Marked(Anna, 100, 0, 2));
        tracker.OnAttack(T0.AddSeconds(1), Marked(Anna, 100, Party, 1));
        Assert.Equal(2, tracker.Snapshot(T0.AddSeconds(1)).Players.Count);

        tracker.OnAttack(T0.AddSeconds(90), Attack(Anna, 104000021, 5));
        tracker.OnAttack(T0.AddSeconds(90), Attack(Boris, 104000021, 5));
        Assert.Equal(Anna, Assert.Single(tracker.Snapshot(T0.AddSeconds(90)).Players).Id);
    }

    [Fact]
    public void Fight_stays_visible_when_idle_and_restarts_on_the_next_hit()
    {
        tracker.OnAttack(T0, Attack(Anna, 1, 100));
        var idle = tracker.Snapshot(T0.AddSeconds(60));
        Assert.False(idle.Active);
        Assert.Equal(100, idle.TotalDamage);
        tracker.OnAttack(T0.AddSeconds(60), Attack(Anna, 1, 7));
        Assert.Equal(7, tracker.Snapshot(T0.AddSeconds(60)).TotalDamage);
    }

    [Fact]
    public void Own_character_is_found_by_the_echo_of_own_attacks()
    {
        for (int i = 0; i < 2; i++)
        {
            var t = T0.AddSeconds(i * 3);
            tracker.OnOwnAttack(t, new ClientAttack(108001935, Wolf));
            tracker.OnAttack(t.AddSeconds(.1), Attack(Boris, 104000901, 10));
            tracker.OnAttack(t.AddSeconds(.2), Attack(Anna, 108001935, 10));
        }
        Assert.Equal(Anna, tracker.Me);
        Assert.Equal(108001935ul, tracker.LastOwnSkill);
        tracker.ForgetMe();
        Assert.Null(tracker.Me);
    }

    [Fact]
    public void The_journal_keeps_every_skill_and_adds_them_up_over_fights()
    {
        tracker.OnMe(Anna);
        tracker.OnAttack(T0, Attack(Anna, 108001935, 100));
        tracker.OnAttack(T0.AddSeconds(1), Attack(Anna, 108001935, 300, flags: 0x30));
        tracker.OnAttack(T0.AddSeconds(2), Attack(Anna, 108002001, 50));
        var first = RavenDpsMeter.Core.Journal.FightRecord.From(Assert.Single(tracker.TakeFinished(T0.AddSeconds(60))), p => "Анна");
        var me = first.Me!;
        Assert.Equal(("Анна", 450L, 3, 1), (me.Name, me.Damage, me.Hits, me.Crits));
        Assert.Equal([(108001935UL, 400L, 2, 300L), (108002001UL, 50L, 1, 50L)], me.Skills.Select(s => (s.Skill, s.Damage, s.Hits, s.Biggest)));
        Assert.Equal(200, me.Skills[0].Average);
        Assert.Equal(0, new RavenDpsMeter.Core.Journal.FightSkill { Damage = 70 }.Average); // ticks only

        tracker.OnAttack(T0.AddSeconds(100), Attack(Anna, 108002001, 1000));
        var second = RavenDpsMeter.Core.Journal.FightRecord.From(Assert.Single(tracker.TakeFinished(T0.AddSeconds(200))), p => "Анна");
        var sum = RavenDpsMeter.Core.Journal.FightRecord.Sum([me, second.Me!]);
        Assert.Equal([(108002001UL, 1050L, 2), (108001935UL, 400L, 2)], sum.Select(s => (s.Skill, s.Damage, s.Hits)));
    }
}
