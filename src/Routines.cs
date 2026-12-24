using System.IO;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// Requests saved under a name: "save this as work", later "do work". A routine keeps the request and the steps that worked,
/// so Claude can follow them again without searching. Plain text files in `routines`, for the user to read, change or delete.
/// </summary>
static partial class Routines
{
    public static string Folder { get; set; } = Path.Combine(Home.Folder, "routines");

    [GeneratedRegex(@"^(salva|memorizza)(lo|la)?( (questo|questa|quest'ultima|quello che hai fatto|tutto questo))?( (nella|come) routine| come)( chiamat[ao]| di nome)? (?<n>.+)$|^save (this|that|it)( as)?( (a )?routine)?( called| named| as)? (?<n>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SaveWords();
    [GeneratedRegex(@"^(fai|fammi|esegui|avvia|lancia|ripeti|parti con|do|run|start|launch)( (la|il|lo|the|my))?( routine)? (?<n>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RunWords();
    [GeneratedRegex(@"^(elimina|cancella|dimentica|togli|delete|forget|remove) (la |the |my )?routine (?<n>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DropWords();
    [GeneratedRegex(@"^(quali|che|elenca|elencami|mostra|mostrami|list|show|what|which)( (le|mie|sono|my|the|are))* routines?( .*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListWords();
    // "Save this as PDF" is about a file.
    [GeneratedRegex(@"\.\w{2,5}$|\b(pdf|docx?|word|txt|testo|text|png|jpe?g|immagine|image|csv|excel|xlsx|bozza|draft|modello|template|preferit\w*|favou?rites?|segnalibro|bookmark|sfondo|wallpaper|file|copia|copy)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileWords();

    static string Plain(string s) => s.Trim().Trim('"', '\'', '«', '»', '.', '!', '?', ' ');

    static string? PathOf(string name)
    {
        // "Do the work" and "do work" are the same routine.
        string file = Regex.Replace(Notes.Slug(name), "^(il|lo|la|the|my)-(?=.)", "");
        return file.Length is 0 or > 60 ? null : Path.Combine(Folder, file + ".txt");
    }

    /// <summary>Name to save the last request under, when that is what the user asks.</summary>
    public static string? SaveAs(string request) =>
        SaveWords().Match(Plain(request)) is { Success: true } m && Plain(m.Groups["n"].Value) is { Length: > 0 and <= 40 } n && !FileWords().IsMatch(n) && PathOf(n) != null ? n : null;

    public static void Save(string name, string request, IEnumerable<string> steps)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(PathOf(name)!, [request.ReplaceLineEndings(" "), .. steps]);
    }

    /// <summary>The saved request and its steps, when the user names a routine that exists: "do work", or just "work".</summary>
    public static (string Request, string Steps)? Find(string request)
    {
        string s = Plain(request);
        foreach (string name in new[] { s, RunWords().Match(s) is { Success: true } m ? m.Groups["n"].Value : "" })
            if (PathOf(name) is { } path && File.Exists(path) && File.ReadAllLines(path) is { Length: > 0 } lines && lines[0].Trim().Length > 0)
                return (lines[0], string.Join('\n', lines.Skip(1)));
        // "Do invoice for Rossi": only a routine in which something changes each time takes more words.
        if (RunWords().Match(s) is { Success: true } more)
        {
            string[] words = more.Groups["n"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int n = words.Length - 1; n > 0; n--)
                if (PathOf(string.Join(' ', words.Take(n)).TrimEnd(',', ':')) is { } path && File.Exists(path) && File.ReadAllLines(path) is { Length: > 1 } lines && Observe.Varies(string.Join('\n', lines.Skip(1))))
                    return ($"{lines[0]} This time: {string.Join(' ', words.Skip(n))}", string.Join('\n', lines.Skip(1)));
        }
        return null;
    }

    public static List<string> Names => Directory.Exists(Folder) ? [.. Directory.EnumerateFiles(Folder, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()] : [];

    /// <summary>Would this make, change or remove one? Changes nothing itself.</summary>
    public static bool Changes(string request) => SaveAs(request) != null || DropWords().IsMatch(Plain(request));

    /// <summary>Answers to "which routines are there" and "delete the routine X"; null for anything else.</summary>
    public static string? Manage(string request)
    {
        string s = Plain(request);
        if (ListWords().IsMatch(s)) return Names is { Count: > 0 } n ? "Routine: " + string.Join(", ", n) : Lang.T("Nessuna routine salvata. Dopo una richiesta riuscita di': «salva questo come …».", "No saved routines. After a request that worked, say: \"save this as …\".");
        var m = DropWords().Match(s);
        if (!m.Success || PathOf(m.Groups["n"].Value) is not { } path) return null;
        if (!File.Exists(path)) return Lang.T($"Non c'è una routine «{m.Groups["n"].Value}».", $"There is no routine \"{m.Groups["n"].Value}\".");
        File.Delete(path);
        return Lang.T($"Routine «{m.Groups["n"].Value}» eliminata.", $"Routine \"{m.Groups["n"].Value}\" deleted.");
    }
}
