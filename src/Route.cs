using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>A Claude model with the effort it runs at.</summary>
sealed record Tier(int Level, string Name, string Model, string Effort)
{
    /// <summary>Off: answer at once, without thinking first.</summary>
    public bool Think { get; init; } = Level > 0;
    public static readonly Tier[] All =
    [
        new(0, "Haiku", "claude-haiku-5-5", "low"),
        new(1, "Sonnet", "claude-sonnet-5-5", "medium"),
        new(2, "Opus", "claude-opus-5-5", "high"),
    ];
    public string Label => $"{Name} · {Effort}";
}

/// <summary>
/// Picks the model from the request, locally and at once: asking a model which model to use would cost a turn.
/// A wrong guess is repaired later, because the agent moves up a tier when a task turns out harder.
/// </summary>
static partial class Route
{
    [GeneratedRegex(@"^\s*/(haiku|sonnet|opus)\b\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Forced();
    [GeneratedRegex(@"\b(confront\w*|analizz\w*|riassum\w*|organizz\w*|riordin\w*|ricerc\w*|corregg\w*|traduc\w*|tabell\w*|excel|foglio di calcolo|formul\w*|compil\w*|modific\w*|prenot\w*|disegn\w*|dipin\w*|colora\w*|draw\w*|paint|sketch|mail|email|relazione|tema|articolo|compare|analy[sz]e|summari[sz]e|organi[sz]e|research|translate|spreadsheet|fill in)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Medium();
    [GeneratedRegex(@"\b(progett\w*|svilupp\w*|programm(a|are) (un|una|in)|debug\w*|codice|refactor\w*|approfondit\w*|strategi\w*|pianific\w*|ragion\w*|risolvi|dimostra|crea (un|una) (sito|gioco|programma|app|presentazione)|design|develop|write code|plan|solve|(disegn|dipin|draw|paint|sketch)\w*\b.*\b(3d|tridimensional\w*|realistic\w*|dettagliat\w*|detailed|ombre|shad(ed|ing)))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hard();
    [GeneratedRegex(@"\b(gioca\w*|(fai|facciamo|vinci) una partita|play (chess|against|(a|an|the|this|that|my|one|another|some) (\w+ ){0,2}(game|level|match|round)s?(?! (awards|trailer|soundtrack|music|video|theme))|geometry dash|dino\w*)|(supera|finisci|completa) (il|questo|un) livello|minecraft|snake|tetris|scacchi|solitario|geometry dash|flappy bird|pac-?man|2048)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Game();
    [GeneratedRegex(@"\b(avvis\w*|avvert\w*|notific\w*|segnala\w*|aspett\w*|attend\w*|finch[eé]|non appena|fino a quando|fammi sapere|dimmi quando (è|ha|hanno|sono|finisce|arriva|cambia|si)|tieni d'occhio|sorvegli\w*|monitora\w*|sveglia\w*|wait|until|as soon as|notify|alert me|let me know|keep an eye|tell me (when|once) (it|he|she|they)|tell me (when|once)\b.*\b(done|finished|ready|over|changes|arrives))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Waiting();
    /// <summary>The user wants something waited for, so a long watch is meant.</summary>
    public static bool IsWait(string request) => Waiting().IsMatch(request);

    /// <summary>A game takes many short turns, so the usual limits do not fit.</summary>
    public static bool IsGame(string request) => Game().IsMatch(request) && (!About().IsMatch(request) || Playing().IsMatch(request));

    // "Find the article about Geometry Dash" is reading, not playing.
    [GeneratedRegex(@"\b(articol\w*|articles?|wikipedia|notizi\w*|news|recension\w*|reviews?|prezzo|price|chi ha (creato|fatto|sviluppato)|who (made|created|developed))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex About();
    [GeneratedRegex(@"\b(gioca\w*|partit[ae]|livello|play|level|match)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Playing();

    /// <summary>The model that most requests get: started before the user asks.</summary>
    public static Tier Usual => Tier.All[1];

    /// <summary>Returns the tier, the request without a /model prefix, and whether the user chose the model.</summary>
    public static (Tier Tier, string Request, bool Forced) Pick(string request, bool game = false)
    {
        var f = Forced().Match(request);
        if (f.Success) return (Tier.All.First(t => t.Name.Equals(f.Groups[1].Value, StringComparison.OrdinalIgnoreCase)), request[f.Length..], true);
        int words = request.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        // Haiku is not the quick choice it looks like: measured on the same tasks it takes more turns than Sonnet, and now and then a wrong one.
        int level = Hard().IsMatch(request) || words > 60 && Medium().IsMatch(request) ? 2 : 1;
        game |= IsGame(request);
        // In a game a quick decision beats a deep one.
        return (level == 1 && game ? Tier.All[1] with { Effort = "low" } : Tier.All[level], request, false);
    }
}
