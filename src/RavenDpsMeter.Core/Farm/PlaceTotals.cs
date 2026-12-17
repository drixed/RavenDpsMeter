namespace RavenDpsMeter.Core.Farm;

/// <summary>Sessions are put together by place so that places can be compared.</summary>
public static class PlaceTotals
{
    /// <summary>The nearest known place, or a new "Место N".</summary>
    public static string NameFor(FarmSession session, IReadOnlyCollection<FarmSession> known)
    {
        if (session is { X: { } x, Y: { } y })
        {
            var near = known.Where(k => k.Place.Length > 0 && k.IsNear(x, y, FarmTracker.PlaceRadius))
                .MinBy(k => Math.Pow(k.X!.Value - x, 2) + Math.Pow(k.Y!.Value - y, 2));
            if (near is not null) return near.Place;
        }
        var used = known.Select(k => k.Place).ToHashSet();
        for (int n = 1; ; n++)
            if (!used.Contains($"Место {n}")) return $"Место {n}";
    }

    public static List<FarmSession> Sum(IEnumerable<FarmSession> sessions) =>
        sessions.GroupBy(s => s.Place).Select(g =>
        {
            var total = new FarmSession { Place = g.Key, Start = g.Max(s => s.Start) };
            foreach (var s in g)
            {
                total.Seconds += s.Seconds;
                total.Kills += s.Kills;
                total.Experience += s.Experience;
                total.OtherExperience += s.OtherExperience;
                total.Gold += s.Gold;
            }
            return total;
        }).ToList();
}
