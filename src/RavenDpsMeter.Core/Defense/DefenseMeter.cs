using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.Core.Defense;

/// <summary>What one attack of one source did to you during a measurement.</summary>
public sealed class ProbeSource
{
    public ulong Skill { get; set; }
    /// <summary>The player who hit you, as hex; empty for monsters, whose attacks are told apart by the skill.</summary>
    public string Attacker { get; set; } = "";
    public int Hits { get; set; }
    public int Crits { get; set; }
    public int Strong { get; set; }
    public int DoubleStrong { get; set; }
    public long Damage { get; set; }
    public long Absorbed { get; set; }
    /// <summary>The biggest single hit, with what the shield took; 0 in measurements kept before version 1.9.</summary>
    public long Biggest { get; set; }

    /// <summary>Hits neither critical nor strong, with what the shield took: the plain measure of armour.</summary>
    public int Plain { get; set; }
    public double PlainSum { get; set; }
    public double PlainSquares { get; set; }

    public double PlainAverage => Plain == 0 ? 0 : PlainSum / Plain;

    /// <summary>How much one plain hit differs from another (standard deviation).</summary>
    public double PlainSpread => Plain < 2 ? 0 : Math.Sqrt(Math.Max(0, (PlainSquares - PlainSum * PlainSum / Plain) / (Plain - 1)));

    public (ulong Skill, string Attacker) Key => (Skill, Attacker);
}

/// <summary>Damage received between Start and Stop, by source, under a name the user gives (say, "without the stone").</summary>
public sealed class Probe
{
    public string Name { get; set; } = "";
    public DateTime Start { get; set; }
    public double Seconds { get; set; }
    public List<ProbeSource> Sources { get; set; } = [];

    public int Hits => Sources.Sum(s => s.Hits);
    public int Plain => Sources.Sum(s => s.Plain);
}

/// <param name="Change">Relative change of the plain hit from the first measurement to the second: -0.05 is 5 % less damage.</param>
/// <param name="Error">Two standard errors of <paramref name="Change"/>: a change smaller than this may be chance.</param>
public readonly record struct Difference(double Change, double Error)
{
    public bool Sure => Math.Abs(Change) > Error;
}

public sealed record SourceComparison(ProbeSource Before, ProbeSource After, Difference Plain);

/// <param name="Overall">The plain hit over all sources found in both, each weighed by how surely it is known.</param>
public sealed record ProbeComparison(Probe Before, Probe After, IReadOnlyList<SourceComparison> Sources, Difference? Overall);

/// <summary>Counts the hits on you while a measurement runs. The tracker feeds it every attack.</summary>
public sealed class DefenseMeter
{
    /// <summary>Fewer plain hits from a source say nothing about it: one hit differs from the next by a lot.</summary>
    public const int MinPlainHits = 5;

    private readonly Lock gate = new();
    private Probe? current;
    private readonly Dictionary<(ulong, string), ProbeSource> sources = [];
    private DateTime last;

    public bool Running { get { lock (gate) return current is not null; } }

    public void Start(DateTime now, string name)
    {
        lock (gate)
        {
            current = new Probe { Name = name, Start = now };
            sources.Clear();
            last = now;
        }
    }

    /// <summary>The measurement so far, or null when none runs.</summary>
    public Probe? Current(DateTime now)
    {
        lock (gate) return current is null ? null : Copy(now);
    }

    /// <summary>Ends the measurement and gives it back; null when none ran.</summary>
    public Probe? Stop(DateTime now)
    {
        lock (gate)
        {
            if (current is null) return null;
            var probe = Copy(now);
            current = null;
            sources.Clear();
            return probe;
        }
    }

    private Probe Copy(DateTime now)
    {
        if (now > last) last = now;
        return new Probe
        {
            Name = current!.Name, Start = current.Start, Seconds = (last - current.Start).TotalSeconds,
            Sources = sources.Values.OrderByDescending(s => s.Hits).Select(s => new ProbeSource
            {
                Skill = s.Skill, Attacker = s.Attacker, Hits = s.Hits, Crits = s.Crits, Strong = s.Strong, DoubleStrong = s.DoubleStrong,
                Damage = s.Damage, Absorbed = s.Absorbed, Biggest = s.Biggest, Plain = s.Plain, PlainSum = s.PlainSum, PlainSquares = s.PlainSquares
            }).ToList()
        };
    }

    public void Count(DateTime time, AttackPacket packet, ulong? me)
    {
        if (me is not { } you) return;
        lock (gate)
        {
            if (current is null) return;
            if (time > last) last = time;
            foreach (var hit in packet.Hits)
            {
                if (hit.Target != you) continue;
                foreach (var record in hit.Damage)
                {
                    if (record.Source == you || record is { Amount: 0, Absorbed: 0 }) continue;
                    string attacker = ActorId.IsPlayer(record.Source) ? record.Source.ToString("X16") : "";
                    if (!sources.TryGetValue((packet.SkillId, attacker), out var source))
                        sources[(packet.SkillId, attacker)] = source = new ProbeSource { Skill = packet.SkillId, Attacker = attacker };
                    source.Damage += record.Amount;
                    source.Absorbed += record.Absorbed;
                    if (record.Kind != 1) continue; // a tick or an added part is not a hit of its own
                    source.Hits++;
                    source.Biggest = Math.Max(source.Biggest, record.Amount + record.Absorbed);
                    if (hit.IsCritical) source.Crits++;
                    if (hit.Strength > 0) source.Strong++;
                    if (hit.Strength == 2) source.DoubleStrong++;
                    if (hit.IsCritical || hit.Strength > 0) continue;
                    double whole = record.Amount + record.Absorbed;
                    source.Plain++;
                    source.PlainSum += whole;
                    source.PlainSquares += whole * whole;
                }
            }
        }
    }

    /// <summary>What changed from <paramref name="before"/> to <paramref name="after"/> for the sources both measured well enough.</summary>
    public static ProbeComparison Compare(Probe before, Probe after)
    {
        var later = after.Sources.ToDictionary(s => s.Key);
        var pairs = new List<SourceComparison>();
        double weights = 0, sum = 0;
        foreach (var a in before.Sources)
        {
            if (!later.TryGetValue(a.Key, out var b) || a.Plain < MinPlainHits || b.Plain < MinPlainHits || a.PlainAverage <= 0) continue;
            double change = b.PlainAverage / a.PlainAverage - 1;
            // the error of a ratio of two averages, both measured with their own spread
            double error = (1 + change) * Math.Sqrt(Squared(a.PlainSpread / a.PlainAverage) / a.Plain + Squared(b.PlainSpread / Math.Max(1, b.PlainAverage)) / b.Plain);
            pairs.Add(new SourceComparison(a, b, new Difference(change, 2 * error)));
            double weight = 1 / Squared(Math.Max(error, 0.002));
            (weights, sum) = (weights + weight, sum + weight * change);
        }
        Difference? overall = pairs.Count == 0 ? null : new Difference(sum / weights, 2 / Math.Sqrt(weights));
        return new ProbeComparison(before, after, pairs.OrderByDescending(p => Math.Min(p.Before.Plain, p.After.Plain)).ToList(), overall);
    }

    private static double Squared(double x) => x * x;
}
