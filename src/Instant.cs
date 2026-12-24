using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>Everyday requests in Italian and English that need no model: they run in milliseconds.</summary>
static partial class Instant
{
    static readonly (Regex Pattern, string Line)[] Rules = [.. new (string, string)[]
    {
        (@"(scorri|vai|scroll)( in| un po'?)? ?(giù|giu|basso|sotto|down)", "scroll down 5"),
        (@"(scorri|vai|scroll)( in| un po'?)? ?(su|alto|sopra|up)", "scroll up 5"),
        (@"(torna|vai) indietro|indietro|go back|back", "key alt+left"),
        (@"(vai )?avanti|go forward|forward", "key alt+right"),
        (@"(apri )?(una )?nuova scheda|(open )?(a )?new tab", "key ctrl+t"),
        (@"chiudi (la |questa )?scheda|close (the |this )?tab", "key ctrl+w"),
        (@"(prossima scheda|scheda successiva|next tab)", "key ctrl+tab"),
        (@"(scheda precedente|previous tab)", "key ctrl+shift+tab"),
        (@"(ricarica|aggiorna)( la)?( pagina)?|(refresh|reload)( the)?( page)?", "key f5"),
        (@"copia|copy", "key ctrl+c"), (@"incolla|paste", "key ctrl+v"), (@"annulla|undo", "key ctrl+z"), (@"ripeti|redo", "key ctrl+y"),
        (@"salva|save", "key ctrl+s"), (@"seleziona tutto|select all", "key ctrl+a"),
        (@"(volume su|alza( il)? volume|volume up)", "key volumeup"), (@"(volume giù|volume giu|abbassa( il)? volume|volume down)", "key volumedown"),
        (@"(muto|silenzia|mute)", "key mute"), (@"(pausa|play|riproduci|pause)", "key playpause"),
        (@"(prossima|next) (canzone|traccia|song|track)", "key nexttrack"), (@"(canzone|traccia) precedente|previous (song|track)", "key prevtrack"),
        (@"(schermo intero|full ?screen)", "key f11"), (@"(mostra( il)? desktop|show( the)? desktop)", "key win+d"),
        (@"(invio|premi invio|press enter)", "key enter"),
        (@"(cancella|togli|pulisci|leva)( tutti)?( i| gli)? (disegni|disegno|segni|scritte)|(clear|wipe|remove)( all)?( the)? drawings?", "draw clear"),
    }.Select(r => (new Regex("^(" + r.Item1 + ")$", RegexOptions.IgnoreCase | RegexOptions.Compiled), r.Item2))];

    [GeneratedRegex(@"^(apri|avvia|lancia|open|launch|start) (l'|il |la |lo |le |the )?(?<app>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex OpenApp();
    [GeneratedRegex(@"^((metti|imposta|porta|alza|abbassa|set|turn) )?((il|the) )?volume (al|a|to) (?<to>\d{1,3}|metà|meta|half|massimo|max|maximum|full|minimo|minimum) ?(%|per ?cento|percent)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Loudness();
    const string The = "(l'|il |lo |la |i |gli |le |the |di |del |dell'|dello |della |a |ad |al |allo |alla |of |for )*";
    [GeneratedRegex(@"^(metti|imposta|porta|alza|abbassa|set|turn( down| up)?) (il |the )?(volume |audio )?" + The + @"(?<app>.+?) (al|a|to|at) (?<to>\d{1,3}) ?(%|per ?cento|percent)?$|^(il |the )?volume " + The + @"(?<app>.+?) (al|a|to|at) (?<to>\d{1,3}) ?(%|per ?cento|percent)?$", RegexOptions.IgnoreCase)]
    private static partial Regex AppTo();
    [GeneratedRegex(@"^(?<down>abbassa|turn down|lower)( di)?( un po'?| a bit)? (il volume |l'audio |the volume )?" + The + @"(?<app>.+?)( un po'?| a bit)?$|^(alza|turn up|raise)( un po'?| a bit)? (il volume |l'audio |the volume )?" + The + @"(?<app>.+?)( un po'?| a bit)?$", RegexOptions.IgnoreCase)]
    private static partial Regex AppStep();
    [GeneratedRegex(@"^(?<on>togli il muto|smuta|riattiva( l'audio| il volume)?|riaccendi l'audio|unmute) " + The + @"(?<app>.+)$|^(muta|silenzia|zittisci|togli l'audio|spegni l'audio|mute) " + The + @"(?<app>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex AppMute();
    [GeneratedRegex(@"^(che|quale|qual è la|what|which) (canzone|brano|musica|traccia|song|track|music)( è| e'| sta suonando| c'è| is (this|it|playing))?( questa| adesso| ora| now)*$|^(cosa|che cosa) sta suonando( ora| adesso)?$|^what('s| is) playing( now)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Playing();
    [GeneratedRegex(@"^(?<stop>ferma|metti in pausa|pausa|stoppa|pause|stop)( la| the)? (musica|canzone|music|song)$|^(riprendi|fai ripartire|resume|play)( la| the)? (musica|canzone|music|song)$", RegexOptions.IgnoreCase)]
    private static partial Regex Music();

    /// <summary>Is this the name of a program? Only then "turn X down" is about sound. Replaced in the checks.</summary>
    internal static Func<string, bool> IsApp = name => AppSound.Get(name) != null || Apps.Match(name, exact: true) != null;

    /// <summary>One program's loudness and the music, without leaving the window in front.</summary>
    static string? Sounds(string s)
    {
        if (Playing().IsMatch(s)) return "song";
        if (Music().Match(s) is { Success: true } m) return m.Groups["stop"].Success ? "song pause" : "song play";
        string? Line(Match hit, string how)
        {
            string app = hit.Groups["app"].Value.Trim().Replace("\"", "");
            if (app.Length < 2 || Regex.IsMatch(app, "^(volume|audio|musica|music|tutto|everything|all|pc|computer)$", RegexOptions.IgnoreCase)) return null;
            try { return IsApp(app) ? $"volume {how} \"{app}\"" : null; } catch (System.Runtime.InteropServices.COMException) { return null; }
        }
        if (AppTo().Match(s) is { Success: true } to) return int.Parse(to.Groups["to"].Value) <= 100 ? Line(to, to.Groups["to"].Value) : null;
        if (AppMute().Match(s) is { Success: true } off) return Line(off, off.Groups["on"].Success ? "unmute" : "mute");
        if (AppStep().Match(s) is { Success: true } step) return Line(step, step.Groups["down"].Success ? "-20" : "+20");
        return null;
    }

    [GeneratedRegex(@"^(premi|press) (?<k>(ctrl|alt|shift|win)(\+\w+)+|f\d+|esc|tab)$", RegexOptions.IgnoreCase)]
    private static partial Regex PressKey();

    [GeneratedRegex(@"^(ok |no |dai |claude )*(fermati|fermo|ferma( tutto)?|stop|basta( così)?|smettila|annulla( tutto)?|lascia (stare|perdere)|cancel|halt)$", RegexOptions.IgnoreCase)]
    private static partial Regex StopWords();
    /// <summary>Said while Claude works, these end the task without asking the model.</summary>
    public static bool IsStop(string said) => StopWords().IsMatch(said.Replace(",", "").Trim().TrimEnd('.', '!', ' '));

    public static string? Match(string request)
    {
        string s = request.Trim().TrimEnd('.', '!', '?', ',').Trim();
        foreach (var (pattern, line) in Rules) if (pattern.IsMatch(s)) return line;
        if (Loudness().Match(s) is { Success: true } v)
        {
            string to = v.Groups["to"].Value.ToLowerInvariant();
            int level = to is "metà" or "meta" or "half" ? 50 : to is "massimo" or "max" or "full" or "maximum" ? 100 : to is "minimo" or "minimum" ? 5 : int.Parse(to);
            if (level <= 100) return $"volume {level}";
        }
        if (Sounds(s) is { } sound) return sound;
        var k = PressKey().Match(s);
        if (k.Success) return "key " + k.Groups["k"].Value;
        var m = OpenApp().Match(s);
        // Only an exact app name: "apri chrome e cerca gatti" belongs to the model.
        if (m.Success && Apps.Match(m.Groups["app"].Value, exact: true) is { } app) return $"open \"{app.Name.Replace("\"", "")}\"";
        return null;
    }
}
