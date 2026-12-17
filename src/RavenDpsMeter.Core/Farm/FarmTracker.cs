namespace RavenDpsMeter.Core.Farm;

/// <summary>Adds up what farming brings. A session starts with a kill and ends after a long break or in another place.</summary>
public sealed class FarmTracker
{
    /// <summary>A longer gap between kills is a pause and does not count as farming time.</summary>
    public static readonly TimeSpan PauseAfter = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan EndAfter = TimeSpan.FromMinutes(30);
    /// <summary>Game units; 100 is about a metre. On recordings one spot was up to 9 000 from its centre.</summary>
    public const double PlaceRadius = 15_000;

    private static readonly TimeSpan DeathWindow = TimeSpan.FromSeconds(2);

    private readonly Lock gate = new();
    private readonly List<DateTime> deaths = [];
    private readonly Dictionary<ulong, DateTime> dead = []; // a monster's death can come in two messages
    private readonly Queue<FarmSession> finished = [];
    private FarmSession? session;
    private DateTime last;
    private double farmed;                 // seconds up to the last kill
    private int positions;
    private (double X, double Y)? here;
    private long biggestKill;
    private ulong player;
    private readonly List<(DateTime Time, long Gold)> early = [];

    /// <summary>All experience received since the start, for measuring the size of a level.</summary>
    public long Gained { get; private set; }

    public void OnOwnPosition(double x, double y)
    {
        lock (gate) here = (x, y);
    }

    public void OnMonsterDeath(DateTime time, ulong monster = 0)
    {
        lock (gate)
        {
            deaths.RemoveAll(d => time - d > DeathWindow);
            foreach (var old in dead.Where(d => time - d.Value > DeathWindow).Select(d => d.Key).ToList()) dead.Remove(old);
            if (monster != 0 && !dead.TryAdd(monster, time)) return;
            deaths.Add(time);
        }
    }

    public void OnExperience(DateTime time, ulong who, long gained)
    {
        if (gained <= 0) return;
        lock (gate)
        {
            if (who != player)
            {
                Finish(); // another character
                (player, biggestKill) = (who, 0);
            }
            Gained += gained;
            // each death explains one reward; a reward without a death passes as a kill only if it is as small as one
            int death = deaths.FindIndex(d => (time - d).Duration() <= DeathWindow);
            if (death >= 0)
            {
                deaths.RemoveAt(death);
                biggestKill = Math.Max(biggestKill, gained);
            }
            else if (gained > biggestKill)
            {
                if (session is not null) session.OtherExperience += gained;
                return;
            }
            Kill(time, gained);
        }
    }

    private void Kill(DateTime time, long gained)
    {
        if (session is not null && (time - last > EndAfter || here is { } p && session.X is not null && !session.IsNear(p.X, p.Y, PlaceRadius)))
            Finish();
        if (session is null)
        {
            session = new FarmSession { Start = time };
            (farmed, positions) = (0, 0);
        }
        else if (time - last is var gap && gap > TimeSpan.Zero && gap <= PauseAfter) farmed += gap.TotalSeconds;

        last = time;
        session.Kills++;
        session.Experience += gained;
        session.Gold += early.Where(e => time - e.Time <= DeathWindow).Sum(e => e.Gold);
        early.Clear();
        if (here is not { } spot) return;
        positions++;
        session.X = (session.X ?? 0) + (spot.X - (session.X ?? 0)) / positions;
        session.Y = (session.Y ?? 0) + (spot.Y - (session.Y ?? 0)) / positions;
    }

    public void OnGold(DateTime time, long gold)
    {
        if (gold <= 0) return;
        lock (gate)
        {
            if (session is not null && time - last <= PauseAfter) { session.Gold += gold; return; }
            // trade in town is not farming, but the gold of the first kill comes just before its experience
            early.RemoveAll(e => time - e.Time > DeathWindow);
            early.Add((time, gold));
        }
    }

    /// <summary>The session as it is now: the time runs on until the next kill or until it turns into a pause.</summary>
    public FarmSession? Current(DateTime now)
    {
        lock (gate)
        {
            if (session is not null && now - last > EndAfter) Finish();
            if (session is null) return null;
            var copy = session.Copy();
            copy.Seconds = farmed + (now - last is var gap && gap > TimeSpan.Zero && gap <= PauseAfter ? gap.TotalSeconds : 0);
            return copy;
        }
    }

    public bool IsPaused(DateTime now)
    {
        lock (gate) return session is not null && now - last > PauseAfter;
    }

    public void End()
    {
        lock (gate) Finish();
    }

    private void Finish()
    {
        if (session is null) return;
        session.Seconds = farmed;
        finished.Enqueue(session);
        session = null;
    }

    /// <summary>Sessions that ended since the last call, each once.</summary>
    public List<FarmSession> TakeFinished(DateTime now)
    {
        lock (gate)
        {
            if (now - last > EndAfter) Finish();
            var list = finished.ToList();
            finished.Clear();
            return list;
        }
    }
}
