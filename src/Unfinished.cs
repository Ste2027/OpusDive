using System.IO;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// The task that was broken off, by Esc, the plan's limit or a crash: "continue" takes it up again. One small text file in `logs`,
/// written after every step and gone when the task is done. Of typed text it keeps only the length.
/// </summary>
static partial class Unfinished
{
    public static string File { get; set; } = Path.Combine(Home.Folder, "logs", "unfinished.txt");
    static readonly TimeSpan Fresh = TimeSpan.FromDays(3);
    static readonly object Lock = new();
    static readonly List<string> Steps = [];
    static string _request = "";

    [GeneratedRegex(@"^(ok |va bene |dai |opus |claude )*(continua|riprendi|prosegui|finisci( quello che stavi facendo| il lavoro)?|ricomincia da dove (eri|ti eri) (rimasto|fermato)|continue|resume|go on|carry on)( pure| da dove (eri|ti eri) (rimasto|fermato)| il lavoro| quello che stavi facendo| (from )?where you (left off|stopped))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();
    public static bool Asks(string request) => Words().IsMatch(request.Trim().TrimEnd('.', '!', ' ').Replace(",", ""));

    /// <summary>A step without the words that were typed.</summary>
    internal static string Bare(string line)
    {
        var m = Regex.Match(line, "^(?<head>(type|set) \"[^\"]*\"(?= \")|(type|set) #\\d+|type|set)\\s+\"(?<text>.*)\"(?<tail>  # in .*)?$");
        return m.Success ? $"{m.Groups["head"].Value} ({m.Groups["text"].Length} characters){m.Groups["tail"].Value}" : line;
    }

    public static void Begin(string request, IEnumerable<string>? earlier = null)
    {
        lock (Lock) { _request = request.ReplaceLineEndings(" "); Steps.Clear(); if (earlier != null) Steps.AddRange(earlier); }
    }

    public static void Step(string line)
    {
        lock (Lock)
        {
            if (_request.Length == 0) return;
            Steps.Add(Bare(line));
            if (Steps.Count > 60) Steps.RemoveAt(0);
            Write("");
        }
    }

    /// <summary>The task is over. A finished one leaves nothing behind, one without a single step neither.</summary>
    public static void End(bool done, string why)
    {
        lock (Lock)
        {
            if (_request.Length == 0) return;
            if (done || Steps.Count == 0) Drop(); else Write(why);
            _request = "";
        }
    }

    static void Write(string why)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllLines(File, [DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), why.ReplaceLineEndings(" "), _request, .. Steps]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static void Drop() { try { System.IO.File.Delete(File); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// <summary>A task that broke off by itself: a crash, the plan's limit, an error. Null when the person stopped it, they know.</summary>
    public static (string Request, DateTime At)? Lost()
    {
        try
        {
            if (!System.IO.File.Exists(File) || System.IO.File.ReadAllLines(File) is not { Length: > 3 } l || !DateTime.TryParse(l[0], out var at) || DateTime.Now - at > Fresh) return null;
            return Regex.IsMatch(l[1], "utente|user|Esc|chiuso|closed", RegexOptions.IgnoreCase) ? null : (l[2], at);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The task to go on with, or null.</summary>
    public static (string Request, List<string> Steps, string Rule)? Last()
    {
        try
        {
            if (!System.IO.File.Exists(File) || System.IO.File.ReadAllLines(File) is not { Length: > 3 } l || !DateTime.TryParse(l[0], out var at) || DateTime.Now - at > Fresh) return null;
            var steps = l.Skip(3).ToList();
            return (l[2], steps, $"This task was broken off {(at.Date == DateTime.Today ? "" : $"on {at:dddd d MMMM} ")}at {at:HH:mm}{(l[1].Length > 0 ? $" ({l[1]})" : "")}, and the user now wants it finished. These steps ran then, the last one perhaps only by half:\n{string.Join('\n', steps)}\n"
                + "Do not start over. See first what is there and how far it got, go back to the right window, then do only what is missing. Whatever sends, buys, books, deletes or adds something must not happen twice: "
                + "when you cannot see whether it already happened, stop with done and say so.\n\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
