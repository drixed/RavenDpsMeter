namespace RavenDpsMeter.Core.Farm;

/// <summary>
/// The size of a level is not known from the messages. Two readings of the percent shown in the game and the
/// experience received in between give it.
/// </summary>
public sealed class LevelProgress
{
    private (double Percent, long Gained)? first, latest;

    public bool HasReading => latest is not null;

    public void Read(double percent, long gained)
    {
        // a smaller percent means a new level: start over
        if (first is null || latest is { } l && (percent < l.Percent || gained < l.Gained)) first = (percent, gained);
        latest = (percent, gained);
    }

    private double? PerPercent => first is { } a && latest is { } b && b.Percent > a.Percent && b.Gained > a.Gained
        ? (b.Gained - a.Gained) / (b.Percent - a.Percent) : null;

    public double? PercentNow(long gained) =>
        latest is not { } b ? null : PerPercent is { } size ? Math.Min(100, b.Percent + (gained - b.Gained) / size) : b.Percent;

    public TimeSpan? Left(long gained, double perHour) =>
        PerPercent is { } size && PercentNow(gained) is { } now && perHour > 0 && (100 - now) * size / perHour is var hours and < 100_000
            ? TimeSpan.FromHours(hours) : null;
}
