using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// What was done and when, one line per request in a text file per month that the user can read, change and delete.
/// "Where were we with HOI4?" is answered from these lines by the PC itself. A project is nothing but words that are looked up,
/// so there is nothing to set up. It knows only what went through OpusDive, never what the person did alone.
/// </summary>
static partial class Diary
{
    public const string FileStart = "opusdive-diary-";
    const int Most = 5; // lines in an answer

    /// <summary>`About` is the window that was in front, or the project of a note.</summary>
    public sealed record Entry(DateTime At, string State, string About, string Request, string Result);

    public static string Done => Lang.T("fatto", "done");
    public static string Open => Lang.T("non finito", "not finished");
    public static string Undone => Lang.T("annullato", "undone");
    public static string Found => Lang.T("ricerca", "search");
    public static string Remark => Lang.T("nota", "note");

    static readonly object Lock = new();
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    static string PathOf(DateTime day) => Path.Combine(Settings.Folder, $"{FileStart}{day:yyyy-MM}.txt");

    static string Clean(string s, int most)
    {
        s = Regex.Replace(s.Replace('|', '/'), @"\s+", " ").Trim();
        return s.Length > most ? s[..most].TrimEnd() + "…" : s;
    }

    /// <summary>Keep one line. False when it may not be kept: the diary is off, or the line holds a secret or a private app.</summary>
    public static bool Keep(Entry e)
    {
        if (!Settings.Diary || e.About == "(private)" || Blocked.Named(e.Request) || Memory.Secret().IsMatch($"{e.Request} {e.Result} {e.About}")) return false;
        lock (Lock)
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                File.AppendAllText(PathOf(e.At), $"{e.At:yyyy-MM-dd HH:mm} | {e.State} | {Clean(e.About, 80)} | {Clean(e.Request, 200)} | {Clean(e.Result, 400)}\n");
                return true;
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return false; }
    }

    static List<string> Files()
    {
        try { return Directory.Exists(Settings.Folder) ? [.. Directory.GetFiles(Settings.Folder, FileStart + "*.txt").Order()] : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The last twelve months, oldest first. Lines the user has broken are skipped.</summary>
    public static List<Entry> All()
    {
        var all = new List<Entry>();
        lock (Lock)
            foreach (string f in Files().TakeLast(12))
                try
                {
                    foreach (string line in File.ReadLines(f))
                        if (line.Split(" | ") is { Length: >= 5 } p && DateTime.TryParseExact(p[0].Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                            all.Add(new(at, p[1], p[2].Trim(), p[3].Trim(), string.Join(" / ", p[4..]).Trim()));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return all;
    }

    // ---- which lines belong to a project

    static readonly HashSet<string> Small = ["il", "lo", "la", "i", "gli", "le", "l", "un", "una", "uno", "di", "del", "della", "dello", "dei", "delle", "d", "a", "al", "alla", "con", "su", "sul", "sulla", "per", "nel", "nella", "e", "mio", "mia", "miei", "mie", "nostro", "nostra",
        "progetto", "lavoro", "gioco", "the", "a", "an", "of", "on", "with", "my", "our", "project", "game", "work"];
    static readonly string[] Roman = ["", "", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x"];

    static string[] Words(string s) => [.. Notes.Slug(s).Split('-', StringSplitOptions.RemoveEmptyEntries).Select(w => Array.IndexOf(Roman, w) is > 1 and var n ? n.ToString() : w)];
    static string Stem(string w) => w.Length > 4 && "aeio".Contains(w[^1]) ? w[..^1] : w;

    /// <summary>Is this line about the project? "HOI4", "hoi 4" and "Hearts of Iron IV" are the same one.</summary>
    internal static bool About(string project, string line)
    {
        var all = Words(line);
        var want = Words(project).Where(w => !Small.Contains(w)).ToArray();
        if (want.Length == 0) return false;
        if (want.All(w => all.Any(x => char.IsDigit(w[0]) || w.Length < 4 ? x == w : x.StartsWith(Stem(w))))) return true;
        // Initials, only for what is written like a short name: three letters or more, in capitals or with a number.
        string Initials(IEnumerable<string> words) => string.Concat(words.Select(w => char.IsDigit(w[0]) ? w : w[..1]));
        string joined = string.Concat(want);
        if (joined.Length is >= 3 and <= 6 && (char.IsDigit(joined[^1]) || Regex.IsMatch(project, @"\b\p{Lu}{3,}")) && (all.Contains(joined) || Initials(all).Contains(joined))) return true;
        // The other way round: asked for by its long name, written down by its short one.
        string own = Initials(Words(project));
        return own.Length >= 3 && Words(project).Length >= 3 && all.Any(x => x == own || x.Length == own.Length + 1 && x.StartsWith(own) && char.IsDigit(x[^1]));
    }

    // ---- what the user can say

    const string Opening = @"^(ok |e |ma |claude |opus |allora )*";
    const string Day = @"(?<day>oggi|stamattina|ieri( sera| mattina)?|l['’]altro ieri|questa settimana|la settimana scorsa|settimana scorsa|(luned|marted|mercoled|gioved|venerd)[iì]|sabato|domenica|today|yesterday|this week|last week|(on )?(mon|tues|wednes|thurs|fri|satur|sun)day)";
    const string With = @"(con|su|sul|sullo|sulla|sui|sugli|sulle|per|di|del|dello|della|al|alla|nel|nella|with|on|in|of|for|about)";
    [GeneratedRegex(Opening + @"(a che punto (siamo|sono|ero|eravamo|è|e'|era)|dove (eravamo|ero|siamo|sono|ci eravamo|mi ero) (rimast[oaie]|arrivat[oaie]|fermat[oaie])|where (were|are|did) we( leave off| stop)?|how far (are|were|did) we( get)?)( " + With + @")? ?(?<x>.+)$", Loose)]
    private static partial Regex Where();
    [GeneratedRegex(Opening + @"(che )?(cosa |cos['’])?(abbiamo|ho) fatto( " + Day + @")?( " + With + @" ?(?<x>.+?))?( " + Day + @")?$|" + Opening + @"what (did|have) (we|i) (do|done)( " + Day + @")?( " + With + @" (?<x>.+?))?( " + Day + @")?$", Loose)]
    private static partial Regex What();
    [GeneratedRegex(Opening + @"(riprendiamo|torniamo (a|al|alla|su|sul|sulla))( il| la| lo)? (progetto|lavoro) (?<x>.+)$|" + Opening + @"let['’]?s (go back to|pick up) the (?<x>.+) project$", Loose)]
    private static partial Regex Again();
    [GeneratedRegex(@"^(ok |claude |opus )*(segna|scrivi|annota|aggiungi|metti|write|add|note)( questo| this)? (nel|sul|al|in the|to the|in my|to my) diar(io|y)( " + With + @" ?(?<x>[^:,]+?))?\s*(:|,| che | that )\s*(?<text>.+)$", Loose)]
    private static partial Regex Write();
    [GeneratedRegex(@"^(ok |claude |opus )*(cancella|elimina|svuota|delete|clear) (tutto )?(il |the |my )?(mio )?diar(io|y)( " + With + @" (?<x>.+))?$", Loose)]
    private static partial Regex Wipe();
    [GeneratedRegex(@"\b(consum[oi]|limit[ei]|piano claude|usage|quota)\b", Loose)] private static partial Regex Other();

    static string Plain(string s) => s.Trim().TrimEnd('.', '!', '?', ' ');

    public static bool Deletes(string request) => Wipe().IsMatch(Plain(request));

    /// <summary>The first words sound like the diary: when talking, wait for the whole sentence.</summary>
    public static bool Concerns(string request) => Regex.IsMatch(Plain(request), Opening + @"(a che punto|dove (eravamo|ero|siamo|ci eravamo|mi ero)|(che )?(cosa |cos['’])(abbiamo|ho) fatto|riprendiamo|torniamo|where (were|are|did) we|what (did|have) (we|i)|(segna|scrivi|annota|aggiungi|metti|cancella|elimina|svuota)( nel| sul| al| il| questo| tutto)*( mio)? diario)", Loose);

    static (DateTime From, DateTime To)? Span(string day, DateTime now)
    {
        if (day.Length == 0) return null;
        string d = Notes.Slug(day);
        DateTime today = now.Date, monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        if (d.StartsWith("oggi") || d == "today" || d.StartsWith("stamattina")) return (today, today.AddDays(1));
        if (d.StartsWith("l-altro")) return (today.AddDays(-2), today.AddDays(-1));
        if (d.StartsWith("ieri") || d == "yesterday") return (today.AddDays(-1), d.EndsWith("sera") ? today.AddHours(5) : today);
        if (d is "questa-settimana" or "this-week") return (monday, today.AddDays(1));
        if (d.Contains("scorsa") || d == "last-week") return (monday.AddDays(-7), monday);
        string[] it = ["domenica", "lunedi", "martedi", "mercoledi", "giovedi", "venerdi", "sabato"], en = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];
        string name = d.StartsWith("on-") ? d[3..] : d;
        int at = Math.Max(Array.IndexOf(it, name), Array.IndexOf(en, name));
        if (at < 0) return null;
        int back = ((int)today.DayOfWeek - at + 7) % 7;
        var then = today.AddDays(-(back == 0 ? 7 : back)); // on a Monday, "Monday" is the last one
        return (then, then.AddDays(1));
    }

    static string When(DateTime at, DateTime now)
    {
        int days = (now.Date - at.Date).Days;
        string day = days == 0 ? Lang.T("oggi", "today") : days == 1 ? Lang.T("ieri", "yesterday")
            : at.ToString(days < 7 ? "dddd" : at.Year == now.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.GetCultureInfo(Lang.It ? "it-IT" : "en-GB"));
        return Lang.T($"{day} alle {at:HH:mm}", $"{day} at {at:HH:mm}");
    }

    static string Short(string s, int most) => s.Length > most ? s[..most].TrimEnd() + "…" : s;
    static string Line(Entry e, DateTime now)
    {
        string what = e.State == Remark ? $"{Remark}: {Short(e.Request, 160)}" : $"{e.State}: «{Short(e.Request, 90)}»" + (e.Result.Length > 0 ? ". " + Short(e.Result, 140) : "");
        return $"{When(e.At, now)}, {what}";
    }

    /// <summary>
    /// Answers, notes and deletes. Null when the request is about something else. `Nothing` is set when it is a question about a project the diary
    /// does not know: "how far are we with the download?" may be about something on the screen, so Claude gets it.
    /// </summary>
    public static (bool Ok, string Text, string? Nothing)? Manage(string request, DateTime now, Func<string, bool> confirm)
    {
        string s = Plain(request);
        if (Write().Match(s) is { Success: true } w)
        {
            string text = w.Groups["text"].Value.Trim(), about = w.Groups["x"].Value.Trim();
            if (!Settings.Diary) return (false, Lang.T("Il diario è spento nelle impostazioni.", "The diary is off in the settings."), null);
            return Keep(new(now, Remark, about, text, "")) ? (true, Lang.T($"Segnato nel diario{(about.Length > 0 ? $" ({about})" : "")}: {text}.", $"Noted in the diary{(about.Length > 0 ? $" ({about})" : "")}: {text}."), null)
                : (false, Lang.T("Non l'ho segnato: sembra contenere un dato segreto.", "Not noted: it seems to hold a secret."), null);
        }
        if (Wipe().Match(s) is { Success: true } gone) return Delete(gone.Groups["x"].Value.Trim(), confirm);
        var m = Where().Match(s);
        if (!m.Success) m = Again().Match(s);
        bool list = !m.Success;
        if (list) m = What().Match(s);
        if (!m.Success) return null;
        string project = m.Groups["x"].Value.Trim(), day = m.Groups["day"].Value;
        if (Other().IsMatch(project) || list && project.Length == 0 && day.Length == 0) return null;
        var span = Span(day, now);
        var hits = All().Where(e => (span is not { } p || e.At >= p.From && e.At < p.To) && (project.Length == 0 || About(project, $"{e.Request} {e.About} {e.Result}"))).ToList();
        if (hits.Count == 0)
            return project.Length > 0 && span == null ? (false, "", project)
                : (true, Lang.T("Nel diario non c'è niente per quel giorno. Ci finisce solo quello che chiedi a OpusDive.", "The diary has nothing for that day. It holds only what you ask OpusDive for."), null);
        string head = project.Length > 0 && hits.Count > Most ? Lang.T($"{hits.Count} voci, le ultime {Most}:\n", $"{hits.Count} entries, the last {Most}:\n") : hits.Count > Most * 2 ? Lang.T($"{hits.Count} voci, le ultime {Most * 2}:\n", $"{hits.Count} entries, the last {Most * 2}:\n") : "";
        string body = string.Join('\n', hits.TakeLast(project.Length > 0 ? Most : Most * 2).Select(e => Line(e, now)));
        // What was left open is the point of the question, even when it is further back.
        var left = hits.Where(e => e.State == Open).LastOrDefault();
        bool solved = left != null && hits.Any(e => e.At >= left.At && e.State == Done && e.Request.Equals(left.Request, StringComparison.OrdinalIgnoreCase));
        string tail = !list && left != null && !solved ? Lang.T($"\nDa finire: «{Short(left.Request, 120)}».", $"\nStill open: \"{Short(left.Request, 120)}\".") : "";
        return (true, head + body + tail, null);
    }

    static (bool, string, string?) Delete(string project, Func<string, bool> confirm)
    {
        lock (Lock)
        {
            var files = Files();
            bool Out(string line) => project.Length == 0 || About(project, line);
            int count = files.Sum(f => File.ReadLines(f).Count(l => l.Trim().Length > 0 && Out(l)));
            if (count == 0) return (true, Lang.T("Nel diario non c'è niente da cancellare.", "There is nothing in the diary to delete."), null);
            string what = project.Length == 0 ? Lang.T($"Tutto il diario: {count} voci", $"The whole diary: {count} entries") : Lang.T($"{count} voci del diario su «{project}»", $"{count} diary entries about \"{project}\"");
            if (!confirm(what)) return (false, Lang.T("Non ho cancellato niente.", "Nothing was deleted."), null);
            foreach (string f in files)
                if (File.ReadLines(f).Where(l => l.Trim().Length > 0 && !Out(l)).ToList() is { Count: > 0 } rest) Settings.Replace(f, string.Join('\n', rest) + "\n");
                else File.Delete(f);
            return (true, Lang.T($"Cancellate {count} voci.", $"{count} entries deleted."), null);
        }
    }

    /// <summary>Something the user asks for at about the same time on three days of the last ten: worth a schedule.</summary>
    public static (string Request, TimeSpan At)? Habit(DateTime now, List<Entry> all)
    {
        foreach (var same in all.Where(e => e.State == Done && e.At > now.AddDays(-10) && e.Request.Length <= 120).GroupBy(e => Notes.Slug(e.Request)))
        {
            var days = same.GroupBy(e => e.At.Date).Select(d => d.First()).ToList();
            if (days.Count < 3) continue;
            var times = days.Select(e => e.At.TimeOfDay.TotalMinutes).Order().ToList();
            double middle = times[times.Count / 2];
            if (times.Count(t => Math.Abs(t - middle) <= 30) < 3) continue;
            return (days[^1].Request, TimeSpan.FromMinutes(Math.Round(middle / 5) * 5 % 1440));
        }
        return null;
    }
}
