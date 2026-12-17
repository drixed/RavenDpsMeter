using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace RavenDpsMeter.App;

/// <summary>Files kept next to the program.</summary>
internal static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, name);

    public static T Load<T>(string name) where T : new()
    {
        string path = PathOf(name);
        if (!File.Exists(path)) return new T();
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new T(); }
        catch (JsonException)
        {
            File.Copy(path, path + ".broken", overwrite: true); // keep what the user typed or collected
            return new T();
        }
    }

    public static void Save<T>(string name, T value)
    {
        string path = PathOf(name);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value, Options));
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
