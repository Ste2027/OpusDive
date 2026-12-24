using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// Requests that start by themselves: "do work every morning at 9". Only the user makes them, in their own words to OpusDive:
/// what Claude reads on the screen never gets here. Kept in a text file Claude cannot reach.
/// </summary>
static partial class Schedule
{
    /// <summary>Days: 1 is Monday, 7 is Sunday. Handled: the last time that was run, skipped or asked about.</summary>
    public sealed record Job(string What, string Days, TimeSpan At, DateTime Handled);

    public const string FileName = "opusdive-schedule.json";
    static string PathOf => Path.Combine(Settings.Folder, FileName);
    static readonly object Lock = new();
    /// <summary>So long a start may be late, because the PC was in use. After that it is the user's choice.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromMinutes(30);

    static readonly string[] DaysIt = ["luned[iì]", "marted[iì]", "mercoled[iì]", "gioved[iì]", "venerd[iì]", "sabato", "domenica"],
        DaysEn = ["mondays?", "tuesdays?", "wednesdays?", "thursdays?", "fridays?", "saturdays?", "sundays?"];
    const string Day = @"(luned[iì]|marted[iì]|mercoled[iì]|gioved[iì]|venerd[iì]|sabato|domenica|mondays?|tuesdays?|wednesdays?|thursdays?|fridays?|saturdays?|sundays?)";
    const string Often = @"(?<often>(ogni|tutti i|tutte le|every|each)\s+(?<days>" + Day + @"((\s*,\s*|\s+e\s+|\s+and\s+)(ogni\s+|il\s+|la\s+|every\s+)?" + Day + @")*)|"
        + @"ogni (giorno feriale|giorno|mattina|mattino|pomeriggio|sera|notte|weekend|fine settimana)|tutti i giorni( feriali)?|tutte le (mattine|sere)|nei giorni feriali|nei (weekend|fine settimana)|"
        + @"every (day|morning|afternoon|evening|night|weekday|weekend)|(on )?weekdays|daily)";
    const string Number = @"\d{1,2}|una|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve";
    public const string Clock = @"(?<clock>(alle|all'|a l'|at)\s*(ore\s+)?(?<h>" + Number + @")(\s*[:.]\s*(?<m>\d{2})|\s+e\s+(?<half>mezza|mezzo|un quarto|tre quarti|\d{1,2}))?(\s*(?<part>di mattina|del mattino|di pomeriggio|del pomeriggio|di sera|della sera|a\.?m\.?|p\.?m\.?|in the morning|in the evening|in the afternoon))?|a mezzogiorno|at noon|a mezzanotte|at midnight)";
    [GeneratedRegex(@"^(" + Often + @"\s*,?\s*" + Clock + @"|" + Clock + @"\s*,?\s*(di\s+)?" + Often + @")\s*,?\s*(?<what>.+)$|^(?<what>.+?)\s*,?\s*(" + Often + @"\s*,?\s*" + Clock + @"|" + Clock + @"\s*,?\s*(di\s+)?" + Often + @")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();
    // A time inside a text to write, for an alarm or in a calendar is not a time to start.
    [GeneratedRegex("[\"“”«»:]\\s|\\b(che|that|dicendo|saying|sveglia|alarm|promemoria|reminder|evento|event|appuntamento|appointment|riunione|meeting|calendario|calendar)\\b|^(perch[eé]|cosa|quando|chi|dove|come|why|what|when|who|where|how|c'è|ci sono)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Told();
    [GeneratedRegex(@"^(quali|che|elenca|elencami|mostra|mostrami|dimmi|list|show|what|which)( (gli|i|le|miei|mie|sono|my|the|are|me))* (orari|programmazioni|routine a orario|schedules?|scheduled (tasks|routines))( .*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListWords();
    [GeneratedRegex(@"^(togli|elimina|cancella|annulla|rimuovi|remove|delete|cancel) ((?<all>(tutti )?gli orari|all( the| my)? schedules)|(l'orario|la programmazione|the schedule)( (di|del|della|per|of|for))? (?<n>.+))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DropWords();

    public static string Plain(string s) => s.Trim().Trim('"', '«', '»', '.', '!', '?', ' ');

    public static int Hour(string s) => int.TryParse(s, out int n) ? n : s.ToLowerInvariant() switch
    {
        "una" or "one" => 1, "due" or "two" => 2, "tre" or "three" => 3, "quattro" or "four" => 4, "cinque" or "five" => 5, "sei" or "six" => 6,
        "sette" or "seven" => 7, "otto" or "eight" => 8, "nove" or "nine" => 9, "dieci" or "ten" => 10, "undici" or "eleven" => 11, "dodici" or "twelve" => 12, _ => -1,
    };

    /// <summary>The time in a match of Clock.</summary>
    public static TimeSpan? Time(Match m, string often)
    {
        string clock = m.Groups["clock"].Value.ToLowerInvariant(), part = m.Groups["part"].Value.ToLowerInvariant();
        int h, min = 0;
        if (clock is "a mezzogiorno" or "at noon") h = 12;
        else if (clock is "a mezzanotte" or "at midnight") h = 0;
        else
        {
            h = Hour(m.Groups["h"].Value);
            if (m.Groups["m"].Success) min = int.Parse(m.Groups["m"].Value);
            else if (m.Groups["half"].Success) min = m.Groups["half"].Value.ToLowerInvariant() switch { "mezza" or "mezzo" => 30, "un quarto" => 15, "tre quarti" => 45, var d => int.Parse(d) };
            bool late = Regex.IsMatch(part + " " + often, @"pomeriggio|sera|sere|\bp\.?m|evening|afternoon"), dawn = Regex.IsMatch(part, @"\ba\.?m|mattin|morning");
            if (late && h < 12) h += 12; else if (dawn && h == 12) h = 0;
        }
        if (h is < 0 or > 23 || min > 59) return null;
        return new(h, min, 0);
    }

    /// <summary>"Do work every weekday at 9" as a job; null for anything else.</summary>
    public static Job? Parse(string request, DateTime now)
    {
        string s = Plain(request);
        if (Words().Match(s) is not { Success: true } m || s.Length > 300) return null;
        string what = Plain(m.Groups["what"].Value).Trim(','), often = m.Groups["often"].Value.ToLowerInvariant();
        if (what.Length < 2 || Told().IsMatch(what)) return null;
        if (Time(m, often) is not { } at) return null;
        string days = m.Groups["days"].Success ? string.Concat(Enumerable.Range(0, 7).Where(i => Regex.IsMatch(m.Groups["days"].Value, $@"\b({DaysIt[i]}|{DaysEn[i]})(?!\w)", RegexOptions.IgnoreCase)).Select(i => i + 1))
            : Regex.IsMatch(often, "ferial|weekday") ? "12345" : Regex.IsMatch(often, "weekend|fine settimana") ? "67" : "1234567";
        return new(what, days, at, now);
    }

    static List<Job> Load()
    {
        try { return File.Exists(PathOf) ? (JsonSerializer.Deserialize<List<Job>>(File.ReadAllText(PathOf)) ?? []).FindAll(j => j is { What: not null, Days: not null }) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }
    static void Keep(List<Job> all) => Settings.Replace(PathOf, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
    public static List<Job> All { get { lock (Lock) return Load(); } }

    static bool On(Job j, DateTime day) => j.Days.Contains((char)('0' + (day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek)));

    /// <summary>The start that is open now: today's, once its time has come and until it is handled.</summary>
    static DateTime? Open(Job j, DateTime now)
    {
        var at = now.Date + j.At;
        // A few minutes past midnight, yesterday's late start still counts.
        if (at > now && at.AddDays(-1) is var before && now - before <= Patience) at = before;
        return at <= now && On(j, at) && j.Handled < at ? at : null;
    }
    /// <summary>What should start now.</summary>
    /// <summary>Would this make, change or remove one? Changes nothing itself.</summary>
    public static bool Changes(string request, DateTime now) => Parse(request, now) != null || DropWords().IsMatch(Plain(request));

    public static Job? Due(DateTime now) => All.Where(j => Open(j, now) is { } at && now - at <= Patience).OrderBy(j => j.At).FirstOrDefault();
    /// <summary>What today's time passed by: the PC was off, locked or in use for too long.</summary>
    public static Job? Missed(DateTime now) => All.Where(j => Open(j, now) is { } at && now - at > Patience).OrderBy(j => j.At).FirstOrDefault();

    /// <summary>This start is dealt with, whether it ran or not.</summary>
    public static void Done(Job job, DateTime now)
    {
        lock (Lock) Keep([.. Load().Select(j => j.What == job.What && j.Days == job.Days && j.At == job.At ? j with { Handled = now } : j)]);
    }

    public static string Say(Job j)
    {
        string[] it = ["lunedì", "martedì", "mercoledì", "giovedì", "venerdì", "sabato", "domenica"], en = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
        string days = j.Days switch
        {
            "1234567" => Lang.T("ogni giorno", "every day"), "12345" => Lang.T("dal lunedì al venerdì", "Monday to Friday"), "67" => Lang.T("sabato e domenica", "Saturday and Sunday"),
            _ => Lang.T("ogni ", "every ") + string.Join(", ", j.Days.Select(d => Lang.T(it[d - '1'], en[d - '1']))),
        };
        return Lang.T($"{days} alle {j.At:hh\\:mm}", $"{days} at {j.At:hh\\:mm}");
    }

    /// <summary>Makes, lists and removes. Null when the request is about something else.</summary>
    public static string? Manage(string request, DateTime now)
    {
        string s = Plain(request);
        lock (Lock)
        {
            var all = Load();
            if (ListWords().IsMatch(s)) return all.Count == 0 ? Lang.T("Nessun orario. Per esempio: «fai lavoro ogni mattina alle 9».", "No schedules. For example: \"do work every morning at 9\".")
                : string.Join('\n', all.OrderBy(j => j.At).Select(j => $"«{j.What}»: {Say(j)}"));
            if (DropWords().Match(s) is { Success: true } d)
            {
                string name = Plain(d.Groups["n"].Value);
                var left = d.Groups["all"].Success ? [] : all.Where(j => !j.What.Contains(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (left.Count == all.Count) return Lang.T($"Non c'è un orario per «{name}».", $"There is no schedule for \"{name}\".");
                Keep(left);
                return Lang.T($"Tolto: {string.Join(", ", all.Except(left).Select(j => $"«{j.What}»"))}.", $"Removed: {string.Join(", ", all.Except(left).Select(j => $"\"{j.What}\""))}.");
            }
            if (Parse(request, now) is not { } job) return null;
            if (all.Count >= 30) return Lang.T("Ci sono già 30 orari: toglierne uno prima.", "There are 30 schedules already: remove one first.");
            all.RemoveAll(j => j.What.Equals(job.What, StringComparison.CurrentCultureIgnoreCase) && j.At == job.At);
            all.Add(job);
            Keep(all);
            return Lang.T($"Va bene: «{job.What}», {Say(job)}. Funziona quando OpusDive è acceso. Per toglierlo: «togli l'orario di {job.What}».",
                $"All right: \"{job.What}\", {Say(job)}. It works while OpusDive is running. To remove it: \"remove the schedule of {job.What}\".");
        }
    }
}
