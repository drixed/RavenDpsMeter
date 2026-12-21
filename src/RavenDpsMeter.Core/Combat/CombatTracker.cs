using RavenDpsMeter.Core.Defense;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Core.Combat;

/// <param name="Source">In received damage the player who dealt it; 0 for monsters and everywhere else.</param>
/// <param name="CritDamage">Damage of critical hits without a Bash; <paramref name="StrongDamage"/> of Bash and Double Bash hits that were not
/// critical, <paramref name="DoubleDamage"/> of the Double Bash among them; <paramref name="BothDamage"/> of critical hits with a Bash.</param>
/// <param name="Range">Metres from the attacker to the target, on average over <paramref name="Casts"/> casts; 0 if none was measured.</param>
public sealed record SkillRow(ulong SkillId, long Damage, int Hits, int Crits, double Share, long Biggest, int Strong, int DoubleStrong,
    long Absorbed, ulong Source, double Range = 0, double MaxRange = 0, int Casts = 0, double LastRange = 0,
    long CritDamage = 0, long StrongDamage = 0, long BothDamage = 0, long DoubleDamage = 0)
{
    /// <summary>Damage of hits neither critical nor strong.</summary>
    public long PlainDamage => Damage - CritDamage - StrongDamage - BothDamage;

    /// <summary>By kind of hit: plain, critical, Bash, Double Bash, critical with a Bash (see <see cref="KindStats.Of"/>).</summary>
    public IReadOnlyList<KindStats> ByKind { get; init; } = [];
    /// <summary>The last casts, the oldest first.</summary>
    public IReadOnlyList<SkillCast> Recent { get; init; } = [];
}

/// <param name="Damage">With ticks and added parts that came with hits of this kind; the hits counted are the hits themselves.</param>
public readonly record struct KindStats(long Damage, int Hits, long Biggest)
{
    public const int Count = 5;

    public double Average => Hits == 0 ? 0 : (double)Damage / Hits;

    /// <summary>0 plain, 1 critical, 2 Bash, 3 Double Bash, 4 critical with a Bash of either kind.</summary>
    public static int Of(bool critical, int strength) => critical ? strength > 0 ? 4 : 1 : strength switch { 1 => 2, 2 => 3, _ => 0 };
}

/// <summary>One cast: everything one attack packet did, on all its targets.</summary>
/// <param name="Hits">0 for a tick of damage over time.</param>
/// <param name="Bash">The strongest Bash among the hits: 0 none, 1 Bash, 2 Double Bash.</param>
public sealed record SkillCast(DateTime Time, long Damage, int Hits, bool Critical, int Bash, int Targets, double? Distance)
{
    public int Kind => KindStats.Of(Critical, Bash);
}
public sealed record PlayerRow(ulong Id, string? Name, int ClassId, bool IsMe, long Damage, int Hits, int Crits, double Dps, double Share,
    IReadOnlyList<SkillRow> Skills, IReadOnlyList<SkillRow> Taken, Side Side)
{
    /// <summary>All strong hits, the double ones among them.</summary>
    public int Strong => Skills.Sum(s => s.Strong);
    public int DoubleStrong => Skills.Sum(s => s.DoubleStrong);

    /// <summary>Health lost in the same fight; what the shield took is apart.</summary>
    public long TakenDamage => Taken.Sum(s => s.Damage);
    public long Absorbed => Taken.Sum(s => s.Absorbed);
    public long BiggestTaken => Taken.Count == 0 ? 0 : Taken.Max(s => s.Biggest);

    /// <summary>The time the player was hitting; <see cref="Dps"/> is counted over it. A pause counts for at most a few seconds.</summary>
    public TimeSpan ActiveTime { get; init; }
    /// <summary>The damage over the whole fight, pauses included.</summary>
    public double FightDps { get; init; }
}
/// <param name="Outsiders">How many players nearby who are not in the party dealt damage.</param>
public sealed record FightSnapshot(TimeSpan Duration, long TotalDamage, bool Active, IReadOnlyList<PlayerRow> Players, int Outsiders = 0)
{
    /// <summary>Only in fights between players. Counts what they dealt to the party and received from it, nothing else.</summary>
    public IReadOnlyList<PlayerRow> Opponents { get; init; } = [];
}

public enum FightKind { Monsters, Players }

/// <summary>Players of one party in a fight among players nearby.</summary>
/// <param name="Known">False if the game sent no party for them. Party 0 with Known means they are in no party.</param>
/// <param name="Mine">Your own party. Without one you are among those in no party.</param>
public sealed record BrawlGroup(ulong Party, bool Known, bool Mine, IReadOnlyList<PlayerRow> Players);

/// <summary>Players nearby hitting each other, whether you take part or not; the groups are their parties.</summary>
public sealed record BrawlSnapshot(DateTime First, DateTime Last, bool Active, IReadOnlyList<BrawlGroup> Groups)
{
    public TimeSpan Duration => Last - First;
    public IEnumerable<PlayerRow> Players => Groups.SelectMany(g => g.Players);
    /// <summary>Who hit whom, the most damage first.</summary>
    public IReadOnlyList<BrawlHit> Hits { get; init; } = [];
}

/// <param name="Last">When the attacker last hit this target.</param>
public sealed record BrawlHit(ulong Attacker, ulong Target, long Damage, int Hits, DateTime Last);

/// <summary>An opponent exchanged damage with the party; an outsider is anyone else nearby.</summary>
public enum Side { Party, Opponent, Outsider }

public sealed record FinishedFight(DateTime Start, FightKind Kind, FightSnapshot Fight);

/// <summary>
/// Adds up what players deal and receive, fights with monsters apart from fights with players. The game sends the hits
/// of everyone around; only the own party and its opponents make up the fight, the others are counted aside.
/// </summary>
public sealed class CombatTracker(TimeSpan idleLimit)
{
    /// <summary>A fight ends after this long without damage; it can be changed while the meter runs.</summary>
    public TimeSpan IdleLimit { get; set; } = idleLimit;

    private sealed class SkillTotal
    {
        public long Damage, Biggest, Absorbed, CritDamage, StrongDamage, BothDamage, DoubleDamage;
        public int Hits, Crits, Strong, DoubleStrong;
        public double RangeSum, MaxRange, LastRange;
        public int Casts;
        public AttackPacket? Measured; // a packet with several targets or parts is one cast
        public readonly long[] KindDamage = new long[KindStats.Count], KindBiggest = new long[KindStats.Count];
        public readonly int[] KindHits = new int[KindStats.Count];
        public readonly List<Cast> Recent = [];
        public AttackPacket? CastOf;
    }
    private sealed class Cast
    {
        public DateTime Time;
        public long Damage;
        public int Hits;
        public bool Critical;
        public int Bash;
        public readonly HashSet<ulong> Targets = [];
        public double? Distance;
    }

    /// <summary>How many of the last casts of each skill are kept to be shown.</summary>
    public const int RecentKept = 20;
    private sealed class Fighter
    {
        public readonly Dictionary<(ulong Source, ulong Skill), SkillTotal> Dealt = [], Taken = [];
        public DateTime First, Last; // of the damage dealt
        public TimeSpan Active;      // between the hits, each pause cut to ActiveGap
        public bool WasInParty;      // stays in the fight after leaving the party
    }
    private sealed class Fight { public readonly Dictionary<ulong, Fighter> Players = []; public DateTime First, Last; public bool Kept; }
    private sealed class Brawl
    {
        public readonly Dictionary<ulong, Fighter> Players = [];
        public readonly Dictionary<(ulong Attacker, ulong Target), (long Damage, int Hits, DateTime Last)> Pairs = [];
        public DateTime First, Last;

        public void Count((ulong, ulong) pair, long damage, int hits, DateTime time)
        {
            var sum = Pairs.GetValueOrDefault(pair);
            Pairs[pair] = (sum.Damage + damage, sum.Hits + hits, time > sum.Last ? time : sum.Last);
        }
    }

    /// <summary>How many fights among players nearby are remembered, the running ones included.</summary>
    public const int BrawlsKept = 5;

    private static readonly TimeSpan EchoWindow = TimeSpan.FromSeconds(2);
    /// <summary>In the recordings a player who is fighting hits at least every 3 seconds; a longer pause is running or waiting.</summary>
    public static readonly TimeSpan ActiveGap = TimeSpan.FromSeconds(3);
    private const int EchoesToTrust = 2;

    private readonly Lock gate = new();
    private readonly Fight monsters = new(), players = new();
    private readonly List<(DateTime Time, ClientAttack Attack)> ownAttacks = [];
    private readonly Dictionary<ulong, int> echoes = [];
    private readonly Dictionary<ulong, string> names = [];
    private readonly Dictionary<ulong, int> classes = [];
    private readonly Dictionary<ulong, ulong> parties = [];
    private readonly HashSet<PartyMark> seenMarks = [];
    private readonly List<FinishedFight> finished = [];
    private readonly List<Brawl> brawls = [];

    public ulong? Me { get; private set; }

    /// <summary>Counts the hits on you while the user measures the defence.</summary>
    public DefenseMeter Defense { get; } = new();

    /// <summary>The skill the player used last, so that it can be recognised and named.</summary>
    public ulong? LastOwnSkill { get; private set; }

    private Fight Of(FightKind kind) => kind == FightKind.Monsters ? monsters : players;

    public void Reset(FightKind kind)
    {
        lock (gate) { Keep(Of(kind)); Of(kind).Players.Clear(); }
    }

    public void ResetBrawls()
    {
        lock (gate) brawls.Clear();
    }

    /// <summary>Fights that ended since the last call, each once. <paramref name="all"/> ends the running ones too.</summary>
    public List<FinishedFight> TakeFinished(DateTime now, bool all = false)
    {
        lock (gate)
        {
            foreach (var fight in (Fight[])[monsters, players])
                if (all || now - fight.Last > IdleLimit) Keep(fight);
            var list = finished.ToList();
            finished.Clear();
            return list;
        }
    }

    private void Keep(Fight fight)
    {
        if (fight.Kept || fight.Players.Count == 0) return;
        fight.Kept = true;
        if (Me is null) return; // you were not recognised, so it was not your fight: say, others fighting after a reconnect
        var sum = Sum(fight, false, false);
        if (sum.TotalDamage > 0 || sum.Opponents.Count > 0) finished.Add(new FinishedFight(fight.First, fight == monsters ? FightKind.Monsters : FightKind.Players, sum));
    }

    /// <summary>Names received so far, so that they can be kept between runs.</summary>
    public Dictionary<ulong, string> Names()
    {
        lock (gate) return new Dictionary<ulong, string>(names);
    }

    /// <summary>The party the game last sent for the player: 0 for none, null if it sent nothing.</summary>
    public ulong? PartyOf(ulong id)
    {
        lock (gate) return parties.TryGetValue(id, out ulong party) ? party : null;
    }

    public string? NameOf(ulong id)
    {
        lock (gate) return names.GetValueOrDefault(id);
    }

    /// <summary>Another connection can mean another character, so the player has to be recognised again.</summary>
    public void ForgetMe()
    {
        lock (gate) { Me = null; echoes.Clear(); ownAttacks.Clear(); parties.Clear(); seenMarks.Clear(); }
    }

    /// <summary>Some messages are sent only to the player they name, which is surer than comparing attacks.</summary>
    public void OnMe(ulong id)
    {
        lock (gate) Me = id;
    }

    public void OnName(ulong id, string name)
    {
        lock (gate) names[id] = name;
    }

    public void OnOwnAttack(DateTime time, ClientAttack attack)
    {
        lock (gate)
        {
            ownAttacks.RemoveAll(a => time - a.Time > EchoWindow);
            ownAttacks.Add((time, attack));
            LastOwnSkill = attack.SkillId;
        }
    }

    public void OnAttack(DateTime time, AttackPacket packet)
    {
        lock (gate)
        {
            FindMe(time, packet);
            Defense.Count(time, packet, Me);
            foreach (var mark in packet.Parties) Learn(mark);
            if (ClassOf(packet.SkillId) is var c and > 0 && ActorId.IsPlayer(packet.Attacker)) classes[packet.Attacker] = c;
            foreach (var hit in packet.Hits)
                foreach (var record in hit.Damage)
                {
                    if (record.Source == hit.Target || record is { Amount: 0, Absorbed: 0 }) continue;
                    bool byPlayer = ActorId.IsPlayer(record.Source);
                    bool toPlayer = ActorId.IsPlayer(hit.Target);
                    if (!byPlayer && !toPlayer) continue;
                    if (byPlayer && toPlayer)
                    {
                        var brawl = Brawling(time, record.Source, hit.Target);
                        if (record.Amount > 0) Deal(In(brawl.Players, record.Source), time, packet, record, hit);
                        Add(In(brawl.Players, hit.Target).Taken, (record.Source, packet.SkillId), record, hit, packet, time);
                        brawl.Count((record.Source, hit.Target), record.Amount, record.Kind == 1 ? 1 : 0, time);
                    }
                    var fight = byPlayer && toPlayer ? players : monsters;
                    if (!Enter(fight, time, byPlayer && Belongs(fight, record.Source) || toPlayer && Belongs(fight, hit.Target))) continue;

                    if (byPlayer && record.Amount > 0) Deal(Fighting(fight, record.Source), time, packet, record, hit);
                    if (toPlayer) Add(Fighting(fight, hit.Target).Taken, (byPlayer ? record.Source : 0, packet.SkillId), record, hit, packet, time);
                }
        }
    }

    /// <summary>An effect lasts and is repeated, so only one not seen before tells the party the caster is in now.</summary>
    private void Learn(PartyMark mark)
    {
        if (seenMarks.Count > 20_000) seenMarks.Clear();
        if (seenMarks.Add(mark)) parties[mark.Player] = mark.Party;
    }

    private bool InMyParty(ulong id) =>
        id == Me || Me is { } me && parties.GetValueOrDefault(me) is var mine and not 0 && parties.GetValueOrDefault(id) == mine;

    /// <summary>
    /// Against monsters everyone belongs to the party until it is known, so that the first hits are not lost. Among players
    /// nobody does until the meter knows who you are: the others may be opponents, or strangers fighting each other.
    /// </summary>
    private bool Belongs(Fight fight, ulong id) =>
        Me is not { } me ? fight == monsters : fight == monsters && !parties.ContainsKey(me) || InMyParty(id);

    /// <summary>Starts or goes on with the fight; false if none is running. Hits among outsiders neither start a fight nor make it last longer.</summary>
    private bool Enter(Fight fight, DateTime time, bool ours)
    {
        bool over = fight.Players.Count == 0 || time - fight.Last > IdleLimit;
        if (!ours) return !over;
        if (over) { Keep(fight); fight.Players.Clear(); (fight.First, fight.Last, fight.Kept) = (time, time, false); }
        if (time > fight.Last) fight.Last = time;
        return true;
    }

    private static void Deal(Fighter dealer, DateTime time, AttackPacket packet, DamageRecord record, TargetHit hit)
    {
        if (dealer.Dealt.Count == 0) dealer.First = dealer.Last = time;
        if (time > dealer.Last)
        {
            dealer.Active += time - dealer.Last < ActiveGap ? time - dealer.Last : ActiveGap;
            dealer.Last = time;
        }
        Add(dealer.Dealt, (0, packet.SkillId), record, hit, packet, time);
    }

    private static Fighter In(Dictionary<ulong, Fighter> fighters, ulong id)
    {
        if (!fighters.TryGetValue(id, out var fighter)) fighters[id] = fighter = new Fighter();
        return fighter;
    }

    /// <summary>
    /// The running fight either player is in. A hit between two fights makes them one: the players hitting each other
    /// are one fight, however many sides it has.
    /// </summary>
    private Brawl Brawling(DateTime time, ulong a, ulong b)
    {
        var joined = brawls.Where(x => time - x.Last <= IdleLimit && (x.Players.ContainsKey(a) || x.Players.ContainsKey(b))).ToList();
        Brawl brawl;
        if (joined.Count == 0)
        {
            brawls.Add(brawl = new Brawl { First = time, Last = time });
            while (brawls.Count > BrawlsKept) brawls.Remove(brawls.MinBy(x => x.Last)!);
        }
        else
        {
            brawl = joined[0];
            foreach (var other in joined.Skip(1))
            {
                foreach (var (id, from) in other.Players)
                {
                    var into = In(brawl.Players, id);
                    if (from.Dealt.Count > 0)
                    {
                        (into.First, into.Last) = into.Dealt.Count == 0 ? (from.First, from.Last)
                            : (from.First < into.First ? from.First : into.First, from.Last > into.Last ? from.Last : into.Last);
                        into.Active += from.Active;
                    }
                    foreach (var (how, total) in from.Dealt) Merge(into.Dealt, how, total);
                    foreach (var (how, total) in from.Taken) Merge(into.Taken, how, total);
                }
                foreach (var (pair, sum) in other.Pairs) brawl.Count(pair, sum.Damage, sum.Hits, sum.Last);
                if (other.First < brawl.First) brawl.First = other.First;
                if (other.Last > brawl.Last) brawl.Last = other.Last;
                brawls.Remove(other);
            }
        }
        if (time > brawl.Last) brawl.Last = time;
        return brawl;
    }

    /// <summary>The fights among players nearby, the latest first.</summary>
    public List<BrawlSnapshot> Brawls(DateTime now)
    {
        lock (gate)
            return brawls.OrderByDescending(b => b.Last).Select(b =>
            {
                double seconds = Math.Max(1, (b.Last - b.First).TotalSeconds);
                var rows = Ranked(Rows(b.Players, Side.Party, seconds));
                ulong mine = Me is { } me ? parties.GetValueOrDefault(me) : 0;
                var groups = rows.GroupBy(p => parties.TryGetValue(p.Id, out ulong party) ? (Known: true, Party: party) : (Known: false, Party: 0ul))
                    .Select(g => new BrawlGroup(g.Key.Party, g.Key.Known, g.Key.Known && g.Key.Party != 0 && g.Key.Party == mine, g.ToList()))
                    .OrderByDescending(g => g.Mine).ThenBy(g => g.Party == 0).ThenBy(g => !g.Known).ThenByDescending(g => g.Players.Sum(p => p.Damage))
                    .ToList();
                return new BrawlSnapshot(b.First, b.Last, now - b.Last <= IdleLimit, groups)
                {
                    Hits = b.Pairs.Select(p => new BrawlHit(p.Key.Attacker, p.Key.Target, p.Value.Damage, p.Value.Hits, p.Value.Last))
                        .OrderByDescending(h => h.Damage).ToList()
                };
            }).ToList();
    }

    private Fighter Fighting(Fight fight, ulong id)
    {
        if (!fight.Players.TryGetValue(id, out var fighter)) fight.Players[id] = fighter = new Fighter();
        fighter.WasInParty |= InMyParty(id);
        return fighter;
    }

    private static void Add(Dictionary<(ulong Source, ulong Skill), SkillTotal> totals, (ulong Source, ulong Skill) how, DamageRecord record, TargetHit hit,
        AttackPacket packet, DateTime time)
    {
        if (!totals.TryGetValue(how, out var skill)) totals[how] = skill = new SkillTotal();
        if (!ReferenceEquals(skill.CastOf, packet))
        {
            skill.CastOf = packet;
            skill.Recent.Add(new Cast { Time = time, Distance = record.Source == packet.Attacker ? packet.Distance : null });
            if (skill.Recent.Count > RecentKept) skill.Recent.RemoveAt(0);
        }
        var cast = skill.Recent[^1];
        cast.Damage += record.Amount;
        // only a hit of the caster himself: a tick of damage over time is not a cast
        if (packet.Distance is { } distance && record.Kind == 1 && record.Source == packet.Attacker && !ReferenceEquals(skill.Measured, packet))
        {
            skill.Measured = packet;
            skill.RangeSum += distance;
            skill.MaxRange = Math.Max(skill.MaxRange, distance);
            skill.LastRange = distance;
            skill.Casts++;
        }
        skill.Damage += record.Amount;
        skill.Absorbed += record.Absorbed;
        skill.Biggest = Math.Max(skill.Biggest, record.Amount);
        // an added part or a tick goes with the kind of the hit it came with
        if (hit.IsCritical && hit.Strength > 0) skill.BothDamage += record.Amount;
        else if (hit.IsCritical) skill.CritDamage += record.Amount;
        else if (hit.Strength > 0) skill.StrongDamage += record.Amount;
        if (!hit.IsCritical && hit.Strength == 2) skill.DoubleDamage += record.Amount;
        int kind = KindStats.Of(hit.IsCritical, hit.Strength);
        skill.KindDamage[kind] += record.Amount;
        if (record.Kind != 1) return; // an added part is not a hit of its own
        skill.KindHits[kind]++;
        skill.KindBiggest[kind] = Math.Max(skill.KindBiggest[kind], record.Amount);
        cast.Hits++;
        cast.Critical |= hit.IsCritical;
        cast.Bash = Math.Max(cast.Bash, hit.Strength);
        cast.Targets.Add(hit.Target);
        skill.Hits++;
        if (hit.IsCritical) skill.Crits++;
        if (hit.Strength > 0) skill.Strong++;
        if (hit.Strength == 2) skill.DoubleStrong++;
    }

    /// <summary>The server repeats our own attack with our id in it: same skill, same target, moments later.</summary>
    private void FindMe(DateTime time, AttackPacket packet)
    {
        if (Me is not null || !ActorId.IsPlayer(packet.Attacker)) return;
        int i = ownAttacks.FindIndex(a => a.Attack.SkillId == packet.SkillId && a.Attack.Target == packet.Target
                                          && (time - a.Time).Duration() <= EchoWindow);
        if (i < 0) return;
        ownAttacks.RemoveAt(i);
        int seen = echoes[packet.Attacker] = echoes.GetValueOrDefault(packet.Attacker) + 1;
        if (seen >= EchoesToTrust && echoes.All(e => e.Key == packet.Attacker || e.Value * 2 <= seen)) Me = packet.Attacker;
    }

    /// <summary>Class skills are numbered class * 1 000 000 + n, classes start at 101.</summary>
    public static int ClassOf(ulong skillId) => skillId / 1_000_000 is var c and > 100 and < 200 ? (int)c : 0;

    /// <param name="everyone">Shows the players who are not in the party too.</param>
    public FightSnapshot Snapshot(DateTime now, FightKind kind = FightKind.Monsters, bool everyone = false)
    {
        lock (gate)
        {
            var fight = Of(kind);
            return Sum(fight, now - fight.Last <= IdleLimit, everyone);
        }
    }

    private FightSnapshot Sum(Fight fight, bool active, bool everyone)
    {
        var party = fight.Players.Where(p => p.Value.WasInParty || Belongs(fight, p.Key)).ToDictionary();
        var others = fight.Players.Where(p => !party.ContainsKey(p.Key)).ToDictionary();
        if (fight == monsters) return Sum(fight, active, everyone, party, others, []);

        // what an opponent did to the party is what the party received from them
        var opponents = new Dictionary<ulong, Fighter>();
        foreach (var (id, other) in others)
        {
            var against = new Fighter();
            foreach (var victim in party.Values)
                foreach (var (how, total) in victim.Taken)
                    if (how.Source == id) Merge(against.Dealt, (0, how.Skill), total);
            foreach (var (how, total) in other.Taken)
                if (party.ContainsKey(how.Source)) Merge(against.Taken, how, total);
            if (against.Dealt.Count + against.Taken.Count > 0) opponents[id] = against;
        }
        foreach (ulong id in opponents.Keys) others.Remove(id);
        return Sum(fight, active, everyone, party, others, opponents);
    }

    private FightSnapshot Sum(Fight fight, bool active, bool everyone, Dictionary<ulong, Fighter> party, Dictionary<ulong, Fighter> others,
        Dictionary<ulong, Fighter> opponents)
    {
        int outsiders = others.Values.Count(p => p.Dealt.Count > 0);
        // outsiders do not change the time, so the DPS stays the same whether they are shown or not
        var dealers = party.Values.Where(p => p.Dealt.Count > 0).ToList();
        var duration = fight.Players.Count == 0 ? TimeSpan.Zero : dealers.Count == 0 ? fight.Last - fight.First
            : dealers.Max(p => p.Last) - dealers.Min(p => p.First);
        double seconds = Math.Max(1, duration.TotalSeconds);

        var rows = Rows(party, Side.Party, seconds);
        if (everyone) rows.AddRange(Rows(others, Side.Outsider, seconds));
        rows = Ranked(rows);
        if (rows.Count == 0) return new FightSnapshot(TimeSpan.Zero, 0, false, [], outsiders);
        return new FightSnapshot(duration, rows.Sum(p => p.Damage), active, rows, outsiders) { Opponents = Ranked(Rows(opponents, Side.Opponent, seconds)) };
    }

    private List<PlayerRow> Rows(Dictionary<ulong, Fighter> fighters, Side side, double seconds) => fighters.Select(p =>
        {
            var skills = Skills(p.Value.Dealt);
            long damage = skills.Sum(s => s.Damage);
            // a few hits in a moment would make a huge DPS: the time is at least a pause long, if the fight is
            double active = Math.Max(1, Math.Max(p.Value.Active.TotalSeconds, Math.Min(seconds, ActiveGap.TotalSeconds)));
            return new PlayerRow(p.Key, names.GetValueOrDefault(p.Key), classes.GetValueOrDefault(p.Key), p.Key == Me, damage, skills.Sum(s => s.Hits),
                skills.Sum(s => s.Crits), damage / active, 0, skills, Skills(p.Value.Taken), side) { ActiveTime = p.Value.Active, FightDps = damage / seconds };
        }).ToList();

    private static List<PlayerRow> Ranked(List<PlayerRow> rows)
    {
        double total = Math.Max(1, rows.Sum(p => p.Damage));
        return rows.OrderByDescending(p => p.Damage).ThenByDescending(p => p.TakenDamage).Select(p => p with { Share = p.Damage / total }).ToList();
    }

    private static void Merge(Dictionary<(ulong Source, ulong Skill), SkillTotal> totals, (ulong Source, ulong Skill) how, SkillTotal add)
    {
        if (!totals.TryGetValue(how, out var sum)) totals[how] = sum = new SkillTotal();
        sum.Damage += add.Damage;
        sum.Absorbed += add.Absorbed;
        sum.Biggest = Math.Max(sum.Biggest, add.Biggest);
        sum.Hits += add.Hits;
        sum.Crits += add.Crits;
        sum.Strong += add.Strong;
        sum.DoubleStrong += add.DoubleStrong;
        sum.CritDamage += add.CritDamage;
        sum.StrongDamage += add.StrongDamage;
        sum.BothDamage += add.BothDamage;
        sum.DoubleDamage += add.DoubleDamage;
        sum.RangeSum += add.RangeSum;
        sum.MaxRange = Math.Max(sum.MaxRange, add.MaxRange);
        sum.Casts += add.Casts;
        if (add.Casts > 0) sum.LastRange = add.LastRange;
        for (int k = 0; k < KindStats.Count; k++)
        {
            sum.KindDamage[k] += add.KindDamage[k];
            sum.KindHits[k] += add.KindHits[k];
            sum.KindBiggest[k] = Math.Max(sum.KindBiggest[k], add.KindBiggest[k]);
        }
        var recent = sum.Recent.Concat(add.Recent).OrderBy(c => c.Time).TakeLast(RecentKept).ToList();
        sum.Recent.Clear();
        sum.Recent.AddRange(recent);
    }

    private static List<SkillRow> Skills(Dictionary<(ulong Source, ulong Skill), SkillTotal> totals)
    {
        double damage = Math.Max(1, totals.Values.Sum(s => s.Damage));
        return totals.OrderByDescending(s => s.Value.Damage)
            .Select(s => new SkillRow(s.Key.Skill, s.Value.Damage, s.Value.Hits, s.Value.Crits, s.Value.Damage / damage, s.Value.Biggest,
                s.Value.Strong, s.Value.DoubleStrong, s.Value.Absorbed, s.Key.Source,
                s.Value.Casts == 0 ? 0 : s.Value.RangeSum / s.Value.Casts, s.Value.MaxRange, s.Value.Casts, s.Value.LastRange,
                s.Value.CritDamage, s.Value.StrongDamage, s.Value.BothDamage, s.Value.DoubleDamage)
            {
                ByKind = [.. Enumerable.Range(0, KindStats.Count).Select(k => new KindStats(s.Value.KindDamage[k], s.Value.KindHits[k], s.Value.KindBiggest[k]))],
                Recent = [.. s.Value.Recent.Select(c => new SkillCast(c.Time, c.Damage, c.Hits, c.Critical, c.Bash, c.Targets.Count, c.Distance))]
            }).ToList();
    }
}
