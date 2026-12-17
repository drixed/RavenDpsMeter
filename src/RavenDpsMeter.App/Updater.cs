using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using RavenDpsMeter.Core.Updates;

namespace RavenDpsMeter.App;

/// <summary>New versions come from the releases of the project on GitHub; the program file is replaced in place.</summary>
internal static class Updater
{
    public const string Repo = "drixed/RavenDpsMeter";
    public const string Page = "https://github.com/" + Repo + "/releases";
    private const long MinSize = 100_000; // a page of an error is not a program

    // before the client, which names the version in its requests
    public static Version Current { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);

    private static readonly HttpClient Http = CreateClient();
    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Math.Max(0, Current.Build)}";

    private static string? Program => Environment.ProcessPath is { } path && Path.GetFileName(path).Equals(ReleaseInfo.ProgramName, StringComparison.OrdinalIgnoreCase) ? path : null;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RavenDpsMeter/" + CurrentText);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>The latest release, or null when there is none yet.</summary>
    public static async Task<ReleaseInfo?> Latest()
    {
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return ReleaseInfo.Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Downloads the program, checks its hash and puts it in place of the running one, which is kept as .old.</summary>
    public static async Task Install(ReleaseInfo release)
    {
        string exe = Program ?? throw new UpdateException("Обновление работает только у программы RavenDpsMeter.exe.");
        var asset = release.Program ?? throw new UpdateException("В релизе нет файла " + ReleaseInfo.ProgramName + ".");
        string? hash = asset.Sha256;
        if (hash is null && release.HashFile is { } file) hash = ReleaseInfo.HashIn(await Http.GetStringAsync(file.Url));
        if (hash is null) throw new UpdateException("В релизе нет контрольной суммы, ставить такой файл небезопасно.");

        string fresh = exe + ".new", old = exe + ".old";
        try
        {
            await using (var target = File.Create(fresh))
            await using (var source = await Http.GetStreamAsync(asset.Url))
                await source.CopyToAsync(target);
            await using (var check = File.OpenRead(fresh))
            {
                if (check.Length < MinSize) throw new UpdateException("Скачался не тот файл.");
                if (ReleaseInfo.HashOf(check) != hash) throw new UpdateException("Скачанный файл не совпал с контрольной суммой.");
            }
            File.Move(exe, old, overwrite: true); // a running program can be renamed, not overwritten
            try { File.Move(fresh, exe); }
            catch { File.Move(old, exe); throw; }
        }
        finally { try { File.Delete(fresh); } catch (IOException) { } }
    }

    public static void Restart()
    {
        if (Program is { } exe) Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false });
    }

    /// <summary>The copy left by the last update; it can be deleted once that program has closed.</summary>
    public static void CleanUp()
    {
        if (Program is not { } exe) return;
        try { File.Delete(exe + ".old"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}

internal sealed class UpdateException(string message) : Exception(message);
