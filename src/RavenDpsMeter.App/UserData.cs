using RavenDpsMeter.Core.View;

namespace RavenDpsMeter.App;

/// <summary>Names given by hand and the window place, kept in user-data.json next to the program.</summary>
public sealed class UserData
{
    private const string File = "user-data.json";

    public Dictionary<string, string> Players { get; set; } = [];
    /// <summary>Names the game sent earlier: it sends them only when a player comes into view.</summary>
    public Dictionary<string, string> SeenNames { get; set; } = [];
    public Dictionary<string, string> Skills { get; set; } = [];
    public Dictionary<string, string> Classes { get; set; } = [];
    public int IdleSeconds { get; set; } = 15;
    /// <summary>Damage per minute instead of per second.</summary>
    public bool PerMinute { get; set; }
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Colours, fonts, tabs: the look of the window.</summary>
    public Appearance Look { get; set; } = new();
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 380;
    public double Height { get; set; } = 260;

    public static UserData Load()
    {
        var data = JsonFile.Load<UserData>(File);
        data.Look = (data.Look ?? new()).Normalize();
        return data;
    }
    public void Save() => JsonFile.Save(File, this);
}
