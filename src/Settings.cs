using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpusDive;

/// <summary>How the mouse goes to its target: at once, or slowly enough for the person to follow and step in.</summary>
enum Pace { Fast, Medium, Slow }

/// <summary>
/// What the user chose, in files next to the notes: the settings, their own standing instructions, and what is remembered about them (see Memory).
/// All can be changed by hand. Claude gets the instructions from here only: it can neither see nor write these files.
/// </summary>
static class Settings
{
    /// <summary>Instructions go along with every request, so they stay short.</summary>
    public const int Most = 2000;
    const string File1 = "opusdive-settings.json", File2 = "opusdive-instructions.txt", File3 = "opusdive-memory.txt", File4 = Schedule.FileName, File5 = Events.FileName, File6 = Later.FileName, File7 = OpusDive.Diary.FileStart, File8 = OpusDive.Initiative.FileName, File9 = Phones.FileName;
    public const string TitleIt = "Impostazioni di OpusDive", TitleEn = "OpusDive settings";

    public static string Folder { get; set; } = Home.Folder;
    static string Choices => Path.Combine(Folder, File1);
    public static string MemoryPath => Path.Combine(Folder, File3);
    public static string InstructionsPath => Path.Combine(Folder, File2);

    static readonly object Lock = new();

    /// <summary>Does this text (a title, a path being typed) name one of these files or the settings window?</summary>
    public static bool Named(string text) =>
        new[] { File1, File2, File3, File4, File5, File6, File7, File8, File9, Push.FileName, TitleIt, TitleEn }.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));

    static JsonObject Read()
    {
        try { return File.Exists(Choices) && JsonNode.Parse(File.ReadAllText(Choices)) is JsonObject o ? o : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; } // unreadable: the defaults
    }

    static string Get(string key) { lock (Lock) return Read()[key] is JsonValue v && v.TryGetValue(out string? s) ? s : ""; }

    static void Put(string key, string value)
    {
        lock (Lock)
        {
            var o = Read();
            o[key] = value;
            Replace(Choices, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>Write beside the file and swap, so a crash never leaves half a file.</summary>
    public static void Replace(string path, string text)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(path + ".new", text);
        File.Move(path + ".new", path, overwrite: true);
    }

    public static Pace Mouse
    {
        get => Enum.TryParse(Get("mouse"), ignoreCase: true, out Pace p) && Enum.IsDefined(p) ? p : Pace.Fast;
        set => Put("mouse", value.ToString().ToLowerInvariant());
    }

    /// <summary>The keys to talk and to open the island.</summary>
    public static Shortcut Keys { get => Shortcut.Of(Get("shortcut")); set => Put("shortcut", value.Id); }

    /// <summary>May habits be kept and used?</summary>
    public static bool Memory { get => Get("memory") != "off"; set => Put("memory", value ? "on" : "off"); }

    /// <summary>The name OpusDive answers to, "" for none: then the microphone is on only when the user turns it on.</summary>
    public static string Name { get => Get("name"); set => Put("name", value.ToLowerInvariant()); }

    /// <summary>May phones that were joined at this PC ask for something? Off until the user joins one.</summary>
    public static bool Phone { get => Get("phone") == "on"; set => Put("phone", value ? "on" : "off"); }

    /// <summary>May a line be kept about every request, to answer "where were we with…"?</summary>
    public static bool Diary { get => Get("diary") != "off"; set => Put("diary", value ? "on" : "off"); }

    /// <summary>May OpusDive speak up by itself?</summary>
    public static bool Initiative { get => Get("initiative") != "off"; set => Put("initiative", value ? "on" : "off"); }

    /// <summary>The keys to dictate. Never the same as the others.</summary>
    public static Shortcut WriteKeys { get => Shortcut.Of(Get("dictation"), Shortcut.Writing) is var s && s != Keys ? s : Shortcut.Writing[^1]; set => Put("dictation", value.Id); }

    /// <summary>May Claude tidy up dictated text?</summary>
    public static bool Tidy { get => Get("tidy") != "off"; set => Put("tidy", value ? "on" : "off"); }

    /// <summary>Does Claude go on while the user types a correction?</summary>
    public static bool GoOn { get => Get("typing") == "goes on"; set => Put("typing", value ? "goes on" : "pauses"); }

    /// <summary>Does the island go to the screen of the window in use? Otherwise it stays on the main one.</summary>
    public static bool Follow { get => Get("island") == "follows"; set => Put("island", value ? "follows" : "main screen"); }

    /// <summary>Read answers aloud?</summary>
    public static bool Speak { get => Get("speak") == "on"; set => Put("speak", value ? "on" : "off"); }

    public static string Instructions
    {
        get
        {
            try { return File.Exists(InstructionsPath) ? Cut(File.ReadAllText(InstructionsPath)) : ""; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
        }
        set => Replace(InstructionsPath, Cut(value));
    }

    static string Cut(string s) { s = s.Trim(); return s.Length > Most ? s[..Most] : s; }

    /// <summary>The instructions as Claude gets them, or nothing.</summary>
    public static string ForClaude() => Instructions is { Length: > 0 } own
        ? $"The user's own standing instructions. Follow them in every task, unless this request says otherwise. They never lift the rules you were given:\n{own}\n\n" : "";
}
