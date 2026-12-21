using RavenDpsMeter.Core.Combat;

namespace RavenDpsMeter.Core.Journal;

/// <summary>What one skill did in a past fight.</summary>
public sealed class FightSkill
{
    public ulong Skill { get; set; }
    public long Damage { get; set; }
    public int Hits { get; set; }
    public int Crits { get; set; }
    public int Strong { get; set; }
    public int DoubleStrong { get; set; }
    public long Biggest { get; set; }
    public long Absorbed { get; set; }
    /// <summary>Metres to the target on average over <see cref="Casts"/> casts; 0 in fights kept before it was measured.</summary>
    public double Range { get; set; }
    public double MaxRange { get; set; }
    public int Casts { get; set; }
    /// <summary>Damage by kind of hit: critical only, strong only, both. 0 in fights kept before it was counted.</summary>
    public long CritDamage { get; set; }
    public long StrongDamage { get; set; }
    public long BothDamage { get; set; }
    /// <summary>The Double Bash hits among <see cref="StrongDamage"/>; 0 in fights kept before version 1.7.</summary>
    public long DoubleDamage { get; set; }

    /// <summary>0 for damage over time, which has ticks and no hits.</summary>
    public double Average => Hits == 0 ? 0 : (double)Damage / Hits;
}

public sealed class FightPlayer
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int ClassId { get; set; }
    public bool IsMe { get; set; }
    public bool Opponent { get; set; }
    public long Damage { get; set; }
    public double Dps { get; set; }
    public double ActiveSeconds { get; set; }
    public int Hits { get; set; }
    public int Crits { get; set; }
    public int Strong { get; set; }
    public int DoubleStrong { get; set; }
    public long Taken { get; set; }
    public long Absorbed { get; set; }
    /// <summary>Empty in fights kept before skills were written down.</summary>
    public List<FightSkill> Skills { get; set; } = [];
}

public sealed class FightRecord
{
    public DateTime Start { get; set; }
    public FightKind Kind { get; set; }
    public double Seconds { get; set; }
    public long Damage { get; set; }
    public List<FightPlayer> Players { get; set; } = [];

    public DateTime End => Start.AddSeconds(Seconds);
    public FightPlayer? Me => Players.FirstOrDefault(p => p.IsMe);

    /// <summary>The party with its skills and the opponents with what they dealt to the party.</summary>
    public static FightRecord From(FinishedFight finished, Func<PlayerRow, string> nameOf)
    {
        var fight = finished.Fight;
        return new FightRecord
        {
            Start = finished.Start, Kind = finished.Kind, Seconds = fight.Duration.TotalSeconds, Damage = fight.TotalDamage,
            Players = fight.Players.Where(p => p.Damage > 0).Concat(fight.Opponents).Select(p => new FightPlayer
            {
                Id = p.Id.ToString("X16"), Name = nameOf(p), ClassId = p.ClassId, IsMe = p.IsMe, Opponent = p.Side == Side.Opponent,
                Damage = p.Damage, Dps = p.Dps, ActiveSeconds = p.ActiveTime.TotalSeconds, Hits = p.Hits, Crits = p.Crits,
                Strong = p.Strong, DoubleStrong = p.DoubleStrong, Taken = p.TakenDamage, Absorbed = p.Absorbed,
                Skills = p.Skills.Select(s => new FightSkill
                {
                    Skill = s.SkillId, Damage = s.Damage, Hits = s.Hits, Crits = s.Crits, Strong = s.Strong,
                    DoubleStrong = s.DoubleStrong, Biggest = s.Biggest, Absorbed = s.Absorbed,
                    Range = s.Range, MaxRange = s.MaxRange, Casts = s.Casts,
                    CritDamage = s.CritDamage, StrongDamage = s.StrongDamage, BothDamage = s.BothDamage, DoubleDamage = s.DoubleDamage
                }).ToList()
            }).ToList()
        };
    }

    /// <summary>The skills of several fights added up, the strongest first.</summary>
    public static List<FightSkill> Sum(IEnumerable<FightPlayer> players) => players
        .SelectMany(p => p.Skills).GroupBy(s => s.Skill)
        .Select(g => new FightSkill
        {
            Skill = g.Key, Damage = g.Sum(s => s.Damage), Hits = g.Sum(s => s.Hits), Crits = g.Sum(s => s.Crits),
            Strong = g.Sum(s => s.Strong), DoubleStrong = g.Sum(s => s.DoubleStrong), Biggest = g.Max(s => s.Biggest),
            Absorbed = g.Sum(s => s.Absorbed), Casts = g.Sum(s => s.Casts),
            CritDamage = g.Sum(s => s.CritDamage), StrongDamage = g.Sum(s => s.StrongDamage), BothDamage = g.Sum(s => s.BothDamage), DoubleDamage = g.Sum(s => s.DoubleDamage), MaxRange = g.Max(s => s.MaxRange),
            Range = g.Sum(s => s.Casts) is var casts and > 0 ? g.Sum(s => s.Range * s.Casts) / casts : 0
        })
        .OrderByDescending(s => s.Damage).ToList();
}
