using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// How much of the Claude plan is used up, as Claude Code reports it with its answers. Nothing is asked from anywhere else and nothing is stored:
/// what the tasks cost is kept in memory until the program ends.
/// </summary>
static partial class Usage
{
    public sealed record Window(double Share, DateTime Ends);
    /// <summary>What a task took: its cost by the price list, which is only good for comparing tasks. On a plan nothing is charged.</summary>
    sealed record Spent(string Request, double Cost);

    static readonly object Lock = new();
    static readonly List<Spent> Tasks = [];
    static readonly HashSet<DateTime> Warned = [];
    static double _cost;

    public static Window? Hours { get; private set; }
    public static Window? Week { get; private set; }
    public static DateTime At { get; private set; }

    [GeneratedRegex(@"^(ok |claude |ma |e )*((quanto|cosa) (ho|abbiamo) (gi[aà] )?(consumato|usato)( (del|di) (piano|claude|mio piano))?( oggi| finora)?|quanto (mi )?(resta|rimane|manca)( (del|di|al) (piano|limite|claude))|(mostra(mi)?|dimmi) (i |il )?(consum[oi]|uso del piano)|(i )?(miei )?consumi|a (che punto|quanto) (sono|siamo) (con i consumi|col piano|con il piano)|how much (of my plan |claude )?(have i used|did i use|is left)( of my plan| today)?|(show )?(my )?(plan )?usage)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();
    public static bool Asks(string request) => Words().IsMatch(request.Trim().TrimEnd('.', '!', '?', ' ').Replace(",", ""));

    /// <summary>One line of Claude Code. True when it carried the state of the plan.</summary>
    public static bool Note(string line)
    {
        if (!line.Contains("\"rate_limit_event\"")) return false;
        try
        {
            var all = JsonNode.Parse(line)?["rate_limit_info"]?["unifiedWindows"];
            Window? One(string name) => all?[name] is { } w && (double?)w["utilization"] is { } share && (long?)w["resetsAt"] is { } ends
                ? new(share, DateTimeOffset.FromUnixTimeSeconds(ends).LocalDateTime) : null;
            var (hours, week) = (One("five_hour"), One("seven_day"));
            if (hours == null && week == null) return false;
            lock (Lock) (Hours, Week, At) = (hours ?? Hours, week ?? Week, DateTime.Now);
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentOutOfRangeException) { return false; }
    }

    public static void Add(double cost) { lock (Lock) _cost += cost; }

    /// <summary>Work in the background: it must not count for the task that runs at the same time.</summary>
    public static void Apart(double cost)
    {
        lock (Lock) if (cost > 0) { Tasks.Add(new(Lang.T("lavoro in sottofondo", "background work"), cost)); if (Tasks.Count > 200) Tasks.RemoveAt(0); }
    }

    /// <summary>A task begins: what comes now is its cost.</summary>
    public static void Begin() { lock (Lock) _cost = 0; }

    public static void End(string request)
    {
        lock (Lock)
        {
            if (_cost <= 0) return;
            string name = request.ReplaceLineEndings(" ");
            Tasks.Add(new(name.Length > 60 ? name[..60] + "…" : name, _cost));
            if (Tasks.Count > 200) Tasks.RemoveAt(0);
            _cost = 0;
        }
    }

    static bool Over(Window w) => w.Ends <= DateTime.Now;
    /// <summary>Share of the five hours, 0 to 1. Unknown counts as nothing used.</summary>
    public static double Now => Hours is { } h && !Over(h) ? h.Share : 0;

    /// <summary>The fuller of the two windows, 0 to 1.</summary>
    public static double Most => Math.Max(Now, Week is { } w && !Over(w) ? w.Share : 0);

    static string When(DateTime t) => t.Date == DateTime.Today ? Lang.T($"alle {t:HH:mm}", $"at {t:HH:mm}") : Lang.T($"{t:dddd} alle {t:HH:mm}", $"on {t:dddd} at {t:HH:mm}");
    static string Line(string name, Window w) => Over(w) ? Lang.T($"{name}: appena ricominciata.", $"{name}: just started again.")
        : Lang.T($"{name}: {w.Share:0%} usato, si azzera {When(w.Ends)}.", $"{name}: {w.Share:0%} used, starts again {When(w.Ends)}.");

    public static string Report()
    {
        lock (Lock)
        {
            var lines = new List<string>();
            if (Hours is { } h) lines.Add(Line(Lang.T("5 ore", "5 hours"), h));
            if (Week is { } w) lines.Add(Line(Lang.T("Settimana", "Week"), w));
            if (lines.Count == 0) return Lang.T("Claude Code non ha ancora detto quanto piano è stato usato.", "Claude Code has not said yet how much of the plan is used.");
            double sum = Tasks.Sum(t => t.Cost);
            if (Tasks.Count > 1 && sum > 0)
                lines.Add(Lang.T("I compiti più pesanti da quando OpusDive è acceso: ", "The heaviest tasks since OpusDive started: ")
                    + string.Join(", ", Tasks.OrderByDescending(t => t.Cost).Take(3).Select(t => $"«{t.Request}» {t.Cost / sum:0%}")) + ".");
            return string.Join('\n', lines);
        }
    }

    /// <summary>A warning, once per window, when 80% is used up. Empty otherwise.</summary>
    public static string Warning()
    {
        lock (Lock)
        {
            var full = new[] { (Lang.T("nelle 5 ore", "of the five hours"), Hours), (Lang.T("nella settimana", "of the week"), Week) }
                .Where(x => x.Item2 is { Share: >= 0.8 } w && !Over(w) && Warned.Add(w.Ends)).Select(x => Lang.T($"{x.Item2!.Share:0%} {x.Item1}", $"{x.Item2!.Share:0%} {x.Item1}")).ToList();
            return full.Count == 0 ? "" : Lang.T($"Piano Claude: usato {string.Join(" e ", full)}.", $"Claude plan: {string.Join(" and ", full)} used.");
        }
    }

    /// <summary>For the tests: forget everything.</summary>
    public static void Clear() { lock (Lock) { (Hours, Week, At, _cost) = (null, null, default, 0); Tasks.Clear(); Warned.Clear(); } }
}
