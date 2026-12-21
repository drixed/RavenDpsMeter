using System.Globalization;

namespace RavenDpsMeter.Core.View;

/// <summary>How the meter window looks: everything the user can set on the settings tab, kept in user-data.json.</summary>
public sealed class Appearance
{
    public const string DefaultFont = "Segoe UI Variable Display, Segoe UI";
    public const string DefaultAccent = "#58CBB5";

    /// <summary>The tabs in the header, in their first order.</summary>
    public static readonly string[] AllTabs = ["Fight", "Farm", "Places", "Journal", "Defense"];
    public static readonly string[] Themes = ["dark", "black", "night", "warm", "forest"];

    public string Theme { get; set; } = "dark";
    public string Accent { get; set; } = DefaultAccent;
    /// <summary>From 0 to 1: how much the window background hides the game behind it.</summary>
    public double Background { get; set; } = 0.98;
    public double Cards { get; set; } = 1;
    /// <summary>The whole window, letters too.</summary>
    public double Window { get; set; } = 1;
    public string Font { get; set; } = DefaultFont;
    public double Scale { get; set; } = 1;
    public int Corners { get; set; } = 11;
    public bool Compact { get; set; }
    public bool Frame { get; set; } = true;
    public bool Topmost { get; set; } = true;
    public bool Status { get; set; } = true;
    public bool Icons { get; set; } = true;
    public bool Bars { get; set; } = true;
    public bool Modes { get; set; } = true;
    public List<string> Tabs { get; set; } = [.. AllTabs];
    public List<string> Hidden { get; set; } = [];
    public string Start { get; set; } = "Fight";

    public IEnumerable<string> Shown => Tabs.Where(t => !Hidden.Contains(t));

    /// <summary>Puts right what a hand-edited or older file got wrong.</summary>
    public Appearance Normalize()
    {
        if (!Themes.Contains(Theme)) Theme = "dark";
        if (!TryColor(Accent, out _)) Accent = DefaultAccent;
        if (string.IsNullOrWhiteSpace(Font)) Font = DefaultFont;
        Background = Fix(Background, 0.05, 1, 0.98);
        Cards = Fix(Cards, 0, 1, 1);
        Window = Fix(Window, 0.3, 1, 1);
        Scale = Fix(Scale, 0.7, 1.6, 1);
        Corners = Math.Clamp(Corners, 0, 20);
        Tabs = [.. (Tabs ?? []).Where(AllTabs.Contains).Distinct(), .. AllTabs.Except(Tabs ?? [])];
        Hidden = [.. (Hidden ?? []).Where(AllTabs.Contains).Distinct()];
        if (!Shown.Any()) Hidden.Clear(); // a window without tabs could not be got back
        if (!Shown.Contains(Start)) Start = Shown.First();
        return this;
    }

    /// <summary>Moves a tab left (-1) or right (+1) in the header.</summary>
    public void Move(string tab, int by)
    {
        int from = Tabs.IndexOf(tab), to = from + by;
        if (from < 0 || to < 0 || to >= Tabs.Count) return;
        (Tabs[from], Tabs[to]) = (Tabs[to], Tabs[from]);
    }

    /// <returns>false when the tab is the last one shown and stays.</returns>
    public bool Toggle(string tab)
    {
        if (Hidden.Remove(tab)) return true;
        if (Shown.Count() <= 1 || !AllTabs.Contains(tab)) return false;
        Hidden.Add(tab);
        if (Start == tab) Start = Shown.First();
        return true;
    }

    /// <summary>Reads #RGB or #RRGGBB, with or without the #.</summary>
    public static bool TryColor(string? text, out uint rgb)
    {
        rgb = 0;
        var hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}"));
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb);
    }

    private static double Fix(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
