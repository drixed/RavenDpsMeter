namespace RavenDpsMeter.Core.Farm;

/// <summary>One stretch of farming in one place. Also the form in which it is kept on disk.</summary>
public sealed class FarmSession
{
    public DateTime Start { get; set; }
    public string Place { get; set; } = "";
    public double? X { get; set; }
    public double? Y { get; set; }
    /// <summary>Farming time without long pauses.</summary>
    public double Seconds { get; set; }
    public int Kills { get; set; }
    public long Experience { get; set; }
    /// <summary>Experience that did not come from a kill, such as a quest reward. Kept out of the hourly rates.</summary>
    public long OtherExperience { get; set; }
    public long Gold { get; set; }

    public FarmSession Copy() => (FarmSession)MemberwiseClone();

    public double PerHour(double amount) => Seconds < 1 ? 0 : amount * 3600 / Seconds;

    public bool IsNear(double x, double y, double radius) =>
        X is { } cx && Y is { } cy && Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) <= radius;
}
