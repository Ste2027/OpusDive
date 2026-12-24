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
        var k = PressKey().Match(s);
        if (k.Success) return "key " + k.Groups["k"].Value;
        var m = OpenApp().Match(s);
        // Only an exact app name: "apri chrome e cerca gatti" belongs to the model.
        if (m.Success && Apps.Match(m.Groups["app"].Value, exact: true) is { } app) return $"open \"{app.Name.Replace("\"", "")}\"";
        return null;
    }
}
