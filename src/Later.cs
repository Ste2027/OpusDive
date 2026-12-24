using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// Things for later, once: "in ten minutes remind me of the pizza", "shut down the PC in an hour", "timer of 5 minutes".
/// Made by the user's own words only, like the schedules, and kept in a text file Claude cannot reach.
/// </summary>
static partial class Later
{
    /// <summary>Remind: show the words. Otherwise the words are a request to start.</summary>
    public sealed record Job(string What, DateTime At, bool Remind);

    public const string FileName = "opusdive-later.json";
    static string PathOf => Path.Combine(Settings.Folder, FileName);
    static readonly object Lock = new();
    /// <summary>A request that is late by more than this is the user's choice.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromMinutes(5);

    const string N = @"\d{1,4}|un['’]|una|uno|un|an|a|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|quindici|venti|venticinque|trenta|quaranta|quarantacinque|cinquanta|sessanta|novanta|"
        + "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|twenty-five|thirty|forty|forty-five|fifty|sixty|ninety";
    const string U = @"second[oi]|minut[oi]|or[ae]|seconds?|minutes?|hours?|mins?|sec|h";
    const string Span = @"(?<span>mezz['’]?\s?ora|half an hour|(un )?quarto d['’]\s?ora|a quarter of an hour|(?<n>" + N + @")\s*(?<u>" + U + @")\b(\s+(e|and)\s+((?<half>mezz[ao]|a half)|(?<n2>" + N + @")\s*(?<u2>" + U + @")\b))?)";
    const string In = @"(?<in>tra|fra|in)\s+" + Span;
    const string Call = @"(?<call>ricordami|avvisami|avvertimi|svegliami|remind me|wake me( up)?|alert me)";
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^" + In + @"\s*,?\s+(?<what>.+)$", Loose)] private static partial Regex First();
    [GeneratedRegex(@"^" + Schedule.Clock + @"\s*,?\s+(?<what>.+)$", Loose)] private static partial Regex FirstClock();
    [GeneratedRegex(@"^" + Call + @"\s+(" + In + "|" + Schedule.Clock + @")(\s*,?\s*(di|che|to|that|of|about)?\s+(?<what>.+))?$", Loose)] private static partial Regex CallFirst();
    [GeneratedRegex(@"^" + Call + @"\s+(di|che|to|that|of|about)\s+(?<what>.+?)\s*,?\s+(" + In + "|" + Schedule.Clock + @")$", Loose)] private static partial Regex CallLast();
    // At the end only after a verb that starts something now: "book a taxi in an hour" and "write to Marco I arrive in ten minutes" mean another thing.
    [GeneratedRegex(@"^(?<what>(apri|chiudi|avvia|lancia|spegni|riavvia|sospendi|blocca|ferma|riproduci|abbassa|alza|salva|open|close|start|launch|shut|turn off|restart|lock|stop|play|pause|mute|save)\b.+?)\s*,?\s+" + In + "$", Loose)]
    private static partial Regex Last();
    [GeneratedRegex(@"^((metti|mettimi|fammi|imposta|fai partire|fai|avvia|set|start)\s+)?((un|il|a)\s+)?(timer\s+(di|da|per|for|of)?\s*" + Span + "|" + Span + @"\s+timer)(\s*,?\s*(e poi|e|and then|and)\s+(dimmi|avvisami|avvertimi|ricordami|tell me|remind me)\s*(che|di|that|to)?\s+(?<what>.+))?$", Loose)] private static partial Regex Timer();
    [GeneratedRegex("^" + Call + @"\s*(di|che|to|that|of|about)?\s*(?<what>.*)$", Loose)] private static partial Regex Called();
    [GeneratedRegex(@"^(quali|che|quanti|elenca|elencami|mostra|mostrami|dimmi|list|show|what|which)( (gli|i|le|miei|sono|my|the|are|me))* (promemoria|timer|reminders|timers)\b.{0,20}$", Loose)] private static partial Regex ListWords();
    [GeneratedRegex(@"^(togli|elimina|cancella|annulla|rimuovi|ferma|remove|delete|cancel|stop) ((?<all>(tutti )?(i (promemoria|timer))|all( the| my)? (reminders|timers))|(il promemoria|il timer|the reminder|the timer)( (di|del|della|per|of|for|to))?(?<n> .+)?)$", Loose)] private static partial Regex DropWords();

    static int Count(string s) => int.TryParse(s, out int n) ? n : s.ToLowerInvariant().TrimEnd('\'', '’') switch
    {
        "un" or "una" or "uno" or "a" or "an" => 1, "quindici" or "fifteen" => 15, "venti" or "twenty" => 20, "venticinque" or "twenty-five" => 25, "trenta" or "thirty" => 30, "quaranta" or "forty" => 40,
        "quarantacinque" or "forty-five" => 45, "cinquanta" or "fifty" => 50, "sessanta" or "sixty" => 60, "novanta" or "ninety" => 90, var w => Schedule.Hour(w),
    };
    static int Size(string unit) => char.ToLowerInvariant(unit[0]) switch { 's' => 1, 'm' => 60, _ => 3600 };

    static TimeSpan? Length(Match m)
    {
        string s = m.Groups["span"].Value.ToLowerInvariant();
        // "In un'ora" is how long something takes, "in an hour" is when.
        if (m.Groups["in"].Value.Equals("in", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(s, @"second[oi]\b|minut[oi]\b|\bor[ae]\b|['’]\s?or[ae]|mezz")) return null;
        if (Regex.IsMatch(s, "^(mezz|half an)")) return TimeSpan.FromMinutes(30);
        if (Regex.IsMatch(s, "quarto d|quarter")) return TimeSpan.FromMinutes(15);
        int unit = Size(m.Groups["u"].Value), all = Count(m.Groups["n"].Value) * unit;
        if (m.Groups["half"].Success) all += unit / 2;
        else if (m.Groups["n2"].Success) all += Count(m.Groups["n2"].Value) * Size(m.Groups["u2"].Value);
        return all is > 0 and <= 86400 * 2 ? TimeSpan.FromSeconds(all) : null;
    }

    static DateTime? When(Match m, DateTime now)
    {
        if (m.Groups["span"].Success) return Length(m) is { } l ? now + l : null;
        if (Schedule.Time(m, "") is not { } t) return null;
        var at = now.Date + t;
        if (at <= now) at = at.AddDays(1);
        // "At three", said at noon, is the afternoon.
        if (m.Groups["h"].Value is { Length: > 0 } h && h[0] != '0' && !m.Groups["part"].Success && t.Hours is >= 1 and < 12 && at.AddHours(-12) > now) at = at.AddHours(-12);
        else if (m.Groups["h"].Value is { Length: > 0 } g && g[0] != '0' && !m.Groups["part"].Success && t.Hours is >= 1 and < 12 && now.Date + t + TimeSpan.FromHours(12) is var late && late > now && late < at) at = late;
        return at;
    }

    /// <summary>The request as a thing for later; null for anything else.</summary>
    public static Job? Parse(string request, DateTime now)
    {
        string s = Schedule.Plain(request);
        if (s.Length > 300) return null;
        if (Timer().Match(s) is { Success: true } t) return Length(t) is { } l ? new(Schedule.Plain(t.Groups["what"].Value), now + l, true) : null;
        var m = CallLast().Match(s);
        if (!m.Success) m = CallFirst().Match(s);
        if (m.Success) return When(m, now) is { } at ? new(Schedule.Plain(m.Groups["what"].Value), at, true) : null;
        m = First().Match(s);
        if (!m.Success) m = FirstClock().Match(s);
        if (!m.Success) m = Last().Match(s);
        if (!m.Success || When(m, now) is not { } then) return null;
        string what = Schedule.Plain(m.Groups["what"].Value);
        if (Called().Match(what) is { Success: true } c) return new(Schedule.Plain(c.Groups["what"].Value), then, true);
        // Under a minute Claude counts down on the screen instead.
        return what.Length < 2 || Schedule.Told().IsMatch(what) || then - now < TimeSpan.FromSeconds(60) ? null : new(what, then, false);
    }

    [GeneratedRegex(@"^((?<off>spegni|arresta|shut ?down|turn off)|(?<again>riavvia|restart|reboot))( (il|lo|the|my|mio))*( (pc|computer|sistema|system))( down| off)?$|^shut (the |my )?(pc|computer) down$", Loose)] private static partial Regex Power();
    /// <summary>
    /// Turning the PC off at the time the user chose, when nobody is there to say yes to Claude. Null for any other request.
    /// The time is 0 on purpose: with a longer one Windows closes programs by force, and unsaved work is lost.
    /// </summary>
    public static string? Shutdown(string what) => Power().Match(what) is { Success: true } m ? m.Groups["again"].Success ? "/r /t 0" : "/s /t 0" : null;

    static List<Job> Load()
    {
        try { return File.Exists(PathOf) ? (JsonSerializer.Deserialize<List<Job>>(File.ReadAllText(PathOf)) ?? []).FindAll(j => j is { What: not null }) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }
    static void Keep(List<Job> all) => Settings.Replace(PathOf, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
    public static List<Job> All { get { lock (Lock) return Load(); } }

    /// <summary>Would this start something later, or remove a reminder? A reminder itself does no harm.</summary>
    public static bool Changes(string request, DateTime now) => Parse(request, now) is { Remind: false } || DropWords().IsMatch(Schedule.Plain(request));

    public static Job? Due(DateTime now) => All.Where(j => j.At <= now).OrderBy(j => j.At).FirstOrDefault();
    public static void Done(Job job) { lock (Lock) { var all = Load(); all.Remove(job); Keep(all); } }

    /// <summary>What the island shows when the time has come.</summary>
    public static string Words(Job j, DateTime now) => (j.What.Length == 0 ? Lang.T("Tempo scaduto!", "Time is up!") : Lang.T($"Promemoria: {j.What}", $"Reminder: {j.What}"))
        + (now - j.At > TimeSpan.FromMinutes(2) ? Lang.T($" (era per le {j.At:HH:mm})", $" (it was due at {j.At:HH:mm})") : "");

    static string At(DateTime at, DateTime now) => (at - now < TimeSpan.FromMinutes(3) ? at.ToString("HH:mm:ss") : at.ToString("HH:mm")) + (at.Date > now.Date ? Lang.T(" di domani", " tomorrow") : "");
    static string Name(Job j) => j.What.Length == 0 ? "timer" : $"«{j.What}»";

    /// <summary>Makes, lists and removes. Null when the request is about something else.</summary>
    public static string? Manage(string request, DateTime now)
    {
        string s = Schedule.Plain(request);
        lock (Lock)
        {
            var all = Load();
            if (ListWords().IsMatch(s)) return all.Count == 0 ? Lang.T("Nessun promemoria e nessun timer.", "No reminders and no timers.") : string.Join('\n', all.OrderBy(j => j.At).Select(j => $"{Name(j)}: {At(j.At, now)}"));
            if (DropWords().Match(s) is { Success: true } d)
            {
                string name = Schedule.Plain(d.Groups["n"].Value);
                bool timers = s.Contains("timer", StringComparison.OrdinalIgnoreCase);
                var gone = all.Where(j => d.Groups["all"].Success ? timers == (j.What.Length == 0) : name.Length > 0 ? j.What.Contains(name, StringComparison.CurrentCultureIgnoreCase) : timers == (j.What.Length == 0)).ToList();
                if (gone.Count == 0) return Lang.T("Non c'è niente da togliere.", "There is nothing to remove.");
                Keep([.. all.Except(gone)]);
                return Lang.T($"Tolto: {string.Join(", ", gone.Select(Name))}.", $"Removed: {string.Join(", ", gone.Select(Name))}.");
            }
            if (Parse(request, now) is not { } job) return null;
            if (all.Count >= 30) return Lang.T("Ce ne sono già 30: toglierne uno prima.", "There are 30 already: remove one first.");
            all.Add(job);
            Keep(all);
            string when = At(job.At, now);
            return job.What.Length == 0 ? Lang.T($"Timer: finisce alle {when}.", $"Timer: it ends at {when}.")
                : job.Remind ? Lang.T($"Te lo ricordo alle {when}: {job.What}.", $"I will remind you at {when}: {job.What}.")
                : Lang.T($"Va bene: «{job.What}» alle {when}. Per toglierlo: «togli il promemoria {job.What}».", $"All right: \"{job.What}\" at {when}. To remove it: \"remove the reminder {job.What}\".");
        }
    }
}
