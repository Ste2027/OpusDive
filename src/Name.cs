using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// The name that OpusDive answers to. The microphone stays on, but only the first second and a half of a phrase is written down, on this PC, and
/// only to see whether it begins with the name. Everything else is dropped at once: it is not kept, not shown and never reaches Claude.
/// </summary>
static partial class Name
{
    /// <summary>What the speech model makes of each name. The first is how it is shown.</summary>
    static readonly (string Shown, string Heard)[] Known =
    [
        ("Jarvis", @"[jgy]i?[ae]r+[vb]i[sz]?|jar vis|jarvi['’]?s"),
        ("Opus", @"h?op+[uo]s+|o pus"),
        ("Claude", @"claude?|cloud|clod|klod"),
    ];
    public static IEnumerable<string> All => Known.Select(k => k.Shown);

    /// <summary>The name in use, "" when it is off.</summary>
    public static string Mine => All.FirstOrDefault(n => n.Equals(Settings.Name, StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>What was said after the name; "" for the name alone, null when the phrase does not begin with it.</summary>
    public static string? After(string heard, string name)
    {
        if (Known.FirstOrDefault(k => k.Shown == name).Heard is not { } sound) return null;
        var m = Regex.Match(heard.TrimStart(' ', '-', '"', '…', '.', '¿', '¡'), @"^((ehi|ehy|hey|ei|eh|e|oh|ok|okay|ciao|senti|ascolta|scusa|allora)[\s,.!]+)?(" + sound + @")(?![\p{L}\p{N}])(?<rest>.*)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
        if (!m.Success) return null;
        string rest = m.Groups["rest"].Value;
        // "Jarvis, apri Steam" is said to it, "Jarvis parla con accento inglese" about it. The speech model writes the pause after a name as a comma;
        // without one, only an order or a question counts.
        if (About().IsMatch(rest) || rest.Trim().Length > 0 && !",.!?:;".Contains(rest[0]) && !Order().IsMatch(rest)) return null;
        rest = rest.TrimStart(' ', ',', '.', '!', '?', ':', ';', '-', '…').Trim();
        return rest.Length == 0 ? "" : char.ToUpper(rest[0]) + rest[1..];
    }

    [GeneratedRegex(@"^\s*(magnum|dei\b|dive\b)|^\s*[,:]\s*(sonnet|haiku|fable|claude)\b|^\s*[.!?]\s*(è|era|ha|non è)\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex About();
    [GeneratedRegex(@"^\s*(per favore |please )?(apri\w*|chiudi\w*|cerca\w*|trova\w*|metti\w*|togli\w*|abbassa\w*|alza\w*|scrivi\w*|ferma\w*|basta|stop|dimmi|dammi|fammi|fai|vai|leggi\w*|avvia\w*|riavvia\w*|spegni\w*|accendi\w*|manda\w*|invia\w*|salva\w*|copia\w*|sposta\w*|elimina\w*|crea\w*|mostra\w*|traduci\w*|spiega\w*|correggi\w*|riassumi\w*|ricorda\w*|avvisa\w*|sveglia\w*|svegliami|gioca\w*|continua|riprendi\w*|annulla\w*|guarda\w*|controlla\w*|riproduci\w*|suona|segna\w*|che (ore|ora|tempo|giorno|cosa)|cosa|cos['’]|come (si|va|stai|faccio|posso)|dove|quando|quant[oaie]|quale?|perch[eé]|c['’]è|a che punto|puoi|mi (apri|leggi|cerchi|trovi|dici|fai|mostri)|open|close|find|search|look|start|stop|play|pause|turn|write|type|read|show|tell|what|where|when|how|who|why|can you|could you|remind|wake|continue|undo|send|save|copy|move|delete|translate|explain)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Order();

    [GeneratedRegex(@"^(ok |claude |opus )*((?<on>(ri)?attiva|(ri)?accendi|turn on|switch on)|(?<off>disattiva|spegni|turn off|switch off)) (il |la |the )?(nome|parola di attivazione|your name|name|wake word)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Switch();
    [GeneratedRegex(@"^(ok |claude |opus )*(chiamati|rispondi (al nome|a|se ti chiamo)|ti chiami|ti chiamerò|your name is|answer to( the name)?) (?<x>\w+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Call();

    /// <summary>Is this about the name itself? Changes nothing.</summary>
    public static bool Concerns(string request) => request.Trim().TrimEnd('.', '!', ' ').Replace(",", "") is var s && (Switch().IsMatch(s) || Call().IsMatch(s));

    /// <summary>"Call yourself Jarvis", "turn the name off". Null for anything else. The caller opens or closes the microphone.</summary>
    public static string? Manage(string request)
    {
        string s = request.Trim().TrimEnd('.', '!', ' ').Replace(",", "");
        if (Switch().Match(s) is { Success: true } m)
        {
            if (m.Groups["off"].Success) { Settings.Name = ""; return Lang.T("Va bene, non ascolto più il nome. Il microfono è spento.", "All right, I no longer listen for the name. The microphone is off."); }
            Settings.Name = Mine is { Length: > 0 } mine ? mine : All.First();
            return On();
        }
        if (Call().Match(s) is not { Success: true } c) return null;
        if (All.FirstOrDefault(n => After(c.Groups["x"].Value, n) != null) is not { } name)
            return Lang.T($"Riconosco solo questi nomi: {string.Join(", ", All)}.", $"I only recognize these names: {string.Join(", ", All)}.");
        Settings.Name = name;
        return On();
    }
    static string On() => Lang.T($"Di' «{Mine}, …» e ti ascolto. Il microfono resta acceso; quello che dici senza il nome resta su questo PC e viene buttato.",
        $"Say \"{Mine}, …\" and I listen. The microphone stays on; what you say without the name stays on this PC and is dropped.");
}
