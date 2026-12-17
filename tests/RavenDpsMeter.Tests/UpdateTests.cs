using RavenDpsMeter.Core.Updates;

namespace RavenDpsMeter.Tests;

public class UpdateTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static string Release(string tag, bool prerelease = false, string digest = "sha256:" + Hash) => $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},"body":" Что нового ",
         "html_url":"https://github.com/o/r/releases/tag/{{tag}}",
         "assets":[{"name":"RavenDpsMeter.exe","browser_download_url":"https://x/RavenDpsMeter.exe","size":789005,"digest":"{{digest}}"},
                   {"name":"RavenDpsMeter.zip","browser_download_url":"https://x/z","size":10}]}
        """;

    [Fact]
    public void A_release_is_read_with_its_program_and_hash()
    {
        var r = ReleaseInfo.Parse(Release("v1.2.3"))!;
        Assert.Equal((new Version(1, 2, 3), "Что нового"), (r.Version, r.Notes));
        Assert.Equal(("https://x/RavenDpsMeter.exe", 789005L, Hash), (r.Program!.Url, r.Program.Size, r.Program.Sha256));
        Assert.Null(r.HashFile);
    }

    [Theory]
    [InlineData("v1.0.1", "1.0.0.0", true)]
    [InlineData("v1.0.0", "1.0.0.0", false)]
    [InlineData("1.1", "1.0.9.0", true)]
    [InlineData("v0.9.9", "1.0.0.0", false)]
    public void Only_a_higher_version_is_new(string tag, string current, bool newer) =>
        Assert.Equal(newer, ReleaseInfo.Parse(Release(tag))!.IsNewerThan(Version.Parse(current)));

    [Fact]
    public void Pre_releases_and_odd_tags_are_skipped()
    {
        Assert.Null(ReleaseInfo.Parse(Release("v2.0.0", prerelease: true)));
        Assert.Null(ReleaseInfo.Parse(Release("latest")));
    }

    [Fact]
    public void A_missing_digest_leaves_the_hash_unknown() => Assert.Null(ReleaseInfo.Parse(Release("v1.0.1", digest: ""))!.Program!.Sha256);

    [Fact]
    public void A_hash_file_gives_its_first_word()
    {
        Assert.Equal(Hash, ReleaseInfo.HashIn(Hash.ToUpperInvariant() + "  RavenDpsMeter.exe\n"));
        Assert.Null(ReleaseInfo.HashIn("not a hash"));
        using var stream = new MemoryStream("abc"u8.ToArray());
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ReleaseInfo.HashOf(stream));
    }
}
