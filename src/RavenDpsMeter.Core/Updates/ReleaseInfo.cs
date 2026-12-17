using System.Security.Cryptography;
using System.Text.Json;

namespace RavenDpsMeter.Core.Updates;

public sealed record ReleaseAsset(string Name, string Url, long Size, string? Sha256);

/// <summary>A release as GitHub describes it at /repos/{owner}/{repo}/releases/latest.</summary>
public sealed record ReleaseInfo(Version Version, string Tag, string Notes, string Page, IReadOnlyList<ReleaseAsset> Assets)
{
    public const string ProgramName = "RavenDpsMeter.exe";

    public ReleaseAsset? Program => Find(ProgramName);
    /// <summary>A file with the hash, for a release whose assets GitHub gave no digest.</summary>
    public ReleaseAsset? HashFile => Find(ProgramName + ".sha256");

    private ReleaseAsset? Find(string name) => Assets.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public bool IsNewerThan(Version current) => Full(Version) > Full(current);

    /// <summary>Null for a draft, a pre-release or a tag that is not a version.</summary>
    public static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (Flag(root, "draft") || Flag(root, "prerelease")) return null;
        string tag = Str(root, "tag_name");
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
            {
                string digest = Str(a, "digest");
                assets.Add(new ReleaseAsset(Str(a, "name"), Str(a, "browser_download_url"),
                    a.TryGetProperty("size", out var size) && size.TryGetInt64(out long n) ? n : 0,
                    digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null));
            }
        return new ReleaseInfo(version, tag, Str(root, "body").Trim(), Str(root, "html_url"), assets);
    }

    /// <summary>The first word of a .sha256 file: "hash  name" or the hash alone.</summary>
    public static string? HashIn(string text)
    {
        string first = text.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return first.Length == 64 && first.All(Uri.IsHexDigit) ? first.ToLowerInvariant() : null;
    }

    public static string HashOf(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

    private static Version Full(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
}
