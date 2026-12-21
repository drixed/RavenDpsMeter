using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Defense;
using RavenDpsMeter.Core.Farm;
using RavenDpsMeter.Core.Journal;

namespace RavenDpsMeter.App;

/// <summary>Farming sessions, past fights and own records, kept in history.json next to the program.</summary>
public sealed class History
{
    private const string File = "history.json";
    private const int MaxFights = 500, MaxSessions = 3000;
    private const double MinFightSeconds = 10, MinRecordSeconds = 30, MinSessionSeconds = 60;
    private const int MinSessionKills = 10;

    public List<FarmSession> Farm { get; set; } = [];
    public List<FightRecord> Fights { get; set; } = [];
    /// <summary>Measurements of the defence, the latest last.</summary>
    public List<Probe> Probes { get; set; } = [];
    public const int MaxProbes = 100;

    // kept apart from the fights, which are dropped as the list grows
    public double BestDps { get; set; }
    public DateTime BestDpsTime { get; set; }
    public long BiggestHit { get; set; }
    public ulong BiggestHitSkill { get; set; }
    public DateTime BiggestHitTime { get; set; }

    public static History Load() => JsonFile.Load<History>(File);
    public void Save() => JsonFile.Save(File, this);

    /// <summary>Adds the session or replaces its earlier state. Short ones are left out: they compare nothing.</summary>
    public void Put(FarmSession session)
    {
        Farm.RemoveAll(s => s.Start == session.Start);
        if (session.Kills < MinSessionKills || session.Seconds < MinSessionSeconds) return;
        Farm.Add(session);
        if (Farm.Count > MaxSessions) Farm.RemoveRange(0, Farm.Count - MaxSessions);
    }

    public bool Add(FinishedFight finished, Func<PlayerRow, string> nameOf)
    {
        var fight = finished.Fight;
        bool changed = false;
        if (fight.Players.FirstOrDefault(p => p.IsMe && p.Damage > 0) is { } me)
        {
            var strongest = me.Skills.MaxBy(s => s.Biggest)!;
            if (strongest.Biggest > BiggestHit)
            {
                (BiggestHit, BiggestHitSkill, BiggestHitTime) = (strongest.Biggest, strongest.SkillId, finished.Start);
                changed = true;
            }
            // in a short fight one strong hit makes the DPS meaningless
            if (finished.Kind == FightKind.Monsters && fight.Duration.TotalSeconds >= MinRecordSeconds && me.Dps > BestDps)
            {
                (BestDps, BestDpsTime) = (me.Dps, finished.Start);
                changed = true;
            }
        }
        if (fight.Duration.TotalSeconds < MinFightSeconds) return changed;
        Fights.Add(FightRecord.From(finished, nameOf));
        if (Fights.Count > MaxFights) Fights.RemoveRange(0, Fights.Count - MaxFights);
        return true;
    }
}
