using RavenDpsMeter.Core.View;

namespace RavenDpsMeter.Tests;

public class AppearanceTests
{
    [Fact]
    public void A_broken_file_is_put_right()
    {
        var look = new Appearance
        {
            Theme = "pink", Accent = "red", Background = 0, Window = double.NaN, Scale = 9, Corners = -3, Font = " ",
            Tabs = ["Journal", "Journal", "Nope"], Hidden = ["Fight", "Farm", "Places", "Journal", "Defense"], Start = "Nope"
        }.Normalize();

        Assert.Equal(("dark", Appearance.DefaultAccent, Appearance.DefaultFont), (look.Theme, look.Accent, look.Font));
        Assert.Equal((0.05, 1.0, 1.6, 0), (look.Background, look.Window, look.Scale, look.Corners));
        Assert.Equal(["Journal", "Fight", "Farm", "Places", "Defense"], look.Tabs);
        Assert.Empty(look.Hidden); // every tab hidden would leave a window with no way back
        Assert.Equal("Journal", look.Start);
    }

    [Fact]
    public void The_last_shown_tab_cannot_be_hidden_and_the_start_tab_follows()
    {
        var look = new Appearance();
        Assert.True(look.Toggle("Fight"));
        Assert.Equal("Farm", look.Start);
        Assert.True(look.Toggle("Farm"));
        Assert.True(look.Toggle("Places"));
        Assert.True(look.Toggle("Journal"));
        Assert.False(look.Toggle("Defense"));
        Assert.Equal(["Defense"], look.Shown);
        Assert.True(look.Toggle("Fight"));
        Assert.Equal(["Fight", "Defense"], look.Shown);
    }

    [Fact]
    public void Tabs_move_but_not_past_the_ends()
    {
        var look = new Appearance();
        look.Move("Journal", -1);
        look.Move("Fight", -1);
        Assert.Equal(["Fight", "Farm", "Journal", "Places", "Defense"], look.Tabs);
    }

    [Theory]
    [InlineData("#58CBB5", true, 0x58CBB5u)]
    [InlineData("f80", true, 0xFF8800u)]
    [InlineData("#12345", false, 0u)]
    [InlineData("#GGHHII", false, 0u)]
    public void Colours_are_read_from_hex(string text, bool ok, uint rgb)
    {
        Assert.Equal(ok, Appearance.TryColor(text, out var read));
        Assert.Equal(rgb, read);
    }
}
