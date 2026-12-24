using System.IO;
using System.Text;
using System.Text.Json;

namespace OpusDive;

/// <summary>
/// The small files with what the user chose and asked for. A damaged or busy file never counts as empty: the last good text
/// comes from memory or from the copy beside it, and a damaged file is put aside before anything new is written.
/// </summary>
static class Store
{
    static readonly object Lock = new();
    static readonly Dictionary<string, string> Good = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Bad = new(StringComparer.OrdinalIgnoreCase);
    static string Copy(string path) => path + ".bak";
    static readonly JsonSerializerOptions Neat = new() { WriteIndented = true };

    /// <summary>What the file holds, or null when there is none. `parse` gives null or throws when the text makes no sense.</summary>
    public static T? Load<T>(string path, Func<string, T?> parse) where T : class
    {
        lock (Lock)
        {
            if (!File.Exists(path))
            {
                // Deleted by hand means forgotten, the copy too.
                Good.Remove(path); Bad.Remove(path);
                try { File.Delete(Copy(path)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return null;
            }
            if (Text(path) is { } now && Try(now, parse) is { } fine) { Good[path] = now; Bad.Remove(path); return fine; }
            Bad.Add(path);
            if (Good.TryGetValue(path, out string? had) && Try(had, parse) is { } kept) return kept;
            if (Text(Copy(path)) is { } spare && Try(spare, parse) is { } saved) { Good[path] = spare; return saved; }
            return null;
        }
    }

    public static List<T> List<T>(string path, Predicate<T> whole) => Load(path, s => JsonSerializer.Deserialize<List<T>>(s))?.FindAll(x => x is not null && whole(x)) ?? [];
    public static void Save<T>(string path, T what) => Save(path, JsonSerializer.Serialize(what, Neat));

    /// <summary>Plain text of the user. Half a file after a crash is full of zeros.</summary>
    public static string Words(string path) => Load(path, s => s) ?? "";

    public static void Save(string path, string text)
    {
        lock (Lock)
        {
            if (Bad.Contains(path) && File.Exists(path)) Again(() => File.Move(path, path + ".damaged", overwrite: true));
            Again(() => Settings.Replace(path, text));
            (Good[path], _) = (text, Bad.Remove(path));
            // The same text once more, so that what was removed is gone from here as well.
            try { Settings.Replace(Copy(path), text); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    static T? Try<T>(string text, Func<string, T?> parse) where T : class
    {
        if (text.Contains('\0')) return null;
        try { return parse(text); } catch (JsonException) { return null; }
    }

    static string? Text(string path)
    {
        for (int i = 0; ; i++)
            try
            {
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var r = new StreamReader(f, Encoding.UTF8);
                return r.ReadToEnd();
            }
            catch (FileNotFoundException) { return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i >= 3) return null; Thread.Sleep(15); }
    }

    /// <summary>Another program may hold the file for a moment: a virus scanner, a backup.</summary>
    static void Again(Action write)
    {
        for (int i = 0; ; i++)
            try { write(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 8) { Thread.Sleep(15 + i * 10); }
    }
}
