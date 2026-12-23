using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// Decides which part of a sentence is safe to act on while the user is still talking. It is careful on purpose:
/// a clause counts only when two transcripts in a row agree on it and the next clause has begun, or when the user pauses.
/// </summary>
static partial class Phrase
{
    const int PauseMs = 600;

    [GeneratedRegex(@"^(apri|chiudi|avvia|lancia|cerca|trova|scrivi|metti|premi|clicca|schiaccia|vai|torna|copia|incolla|salva|manda|invia|rispondi|leggi|dimmi|fammi|fai|mostra|crea|seleziona|scorri|gioca|riproduci|alza|abbassa|togli|elimina|cancella|sposta|rinomina|scarica|traduci|riassumi|compila|aggiungi|controlla|guarda|disegna|indica|spiega|usa|passa|aumenta|riduci|attiva|disattiva|ferma|calcola|conta|prendi|imposta|cambia|chiama|registra|stampa|condividi|ingrandisci|continua|prova|installa|collega|accendi|spegni|ascolta|ripeti|verifica|ordina|chiedi|confronta|organizza)(mi|lo|la|li|le|ci|ne|gli|melo|mela)?$|^(open|close|start|launch|search|find|write|type|put|press|click|go|copy|paste|save|send|reply|read|tell|show|make|create|select|scroll|play|raise|lower|delete|remove|move|rename|download|translate|summari[sz]e|fill|add|check|look|draw|point|explain|use|switch|turn|stop|calculate|count|take|set|change|call|record|print|share|continue|try|install|listen|repeat|sort|ask|compare)$")]
    private static partial Regex Verb();
    [GeneratedRegex(@"^(e|ed|poi|quindi|dopo|infine|and|then|finally|also|anche)$")]
    private static partial Regex Joint();
    // After these a new step begins, whatever its verb is.
    [GeneratedRegex(@"^(poi|quindi|infine|then|finally)$")]
    private static partial Regex Step();
    [GeneratedRegex(@"\b(no|anzi|aspetta|scusa|cioè|volevo dire|errore|invece|wait|actually|sorry|i mean|instead|rather)\b")]
    private static partial Regex Doubt();
    // A pause after one of these is a pause for thought, not the end of a clause.
    [GeneratedRegex(@"^(e|ed|o|a|ad|al|alla|allo|ai|alle|il|lo|la|i|gli|le|un|uno|una|di|del|della|dello|dei|delle|da|dal|dalla|in|nel|nella|con|su|sul|sulla|per|tra|fra|che|se|poi|quindi|ehm|and|or|to|the|an|of|in|on|with|for|from|that|if|then|um|uh|my|mio|mia)$")]
    private static partial Regex Open();

    static string Norm(string word) => word.ToLowerInvariant().Trim('.', ',', ';', ':', '!', '?', '…', '"', '«', '»', '(', ')');
    static string[] Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    static string Plain(IEnumerable<string> words) => string.Join(' ', words.Select(Norm));

    public static int Count(string s) => Words(s).Length;
    /// <summary>The same words, whatever the punctuation.</summary>
    public static bool Same(string a, string b) => Plain(Words(a)) == Plain(Words(b));
    /// <summary>Did the user change their mind in the words that came after `before`?</summary>
    public static bool Turned(string before, string now) => Doubt().IsMatch(Plain(Words(now).Skip(Count(before))));
    /// <summary>Did the sentence end with "stop"?</summary>
    public static bool EndsInStop(string s) => Instant.IsStop(s.TrimEnd('.', '!', ' ').Split('.', ',', ';', '!')[^1]);

    /// <summary>Does a second thing to do follow, as in "I use Brave and open YouTube"?</summary>
    public static bool GoesOn(string s)
    {
        string[] w = Words(s);
        return Enumerable.Range(1, Math.Max(0, w.Length - 1)).Any(i => Verb().IsMatch(Norm(w[i])) && (Joint().IsMatch(Norm(w[i - 1])) || w[i - 1][^1] is ',' or '.' or ';'));
    }

    /// <summary>The part to act on now, or null. `before` and `now` are two transcripts in a row, `quietMs` is the silence at the end.</summary>
    public static string? Settled(string before, string now, int quietMs)
    {
        string[] a = Words(before), w = Words(now);
        int cut = 0;
        if (quietMs >= PauseMs) cut = w.Length > 0 && !Open().IsMatch(Norm(w[^1])) && !now.TrimEnd().EndsWith("...") && !now.TrimEnd().EndsWith('…') ? w.Length : 0;
        else
        {
            int same = 0;
            while (same < a.Length && same < w.Length && Norm(a[same]) == Norm(w[same])) same++;
            // The next clause has begun: a new verb after "and", "then" or a comma, or a new sentence. One word more proves that it goes on.
            for (int i = Math.Min(same, w.Length - 1) - 1; i > 0 && cut == 0; i--)
            {
                int head = i;
                while (head > 0 && Joint().IsMatch(Norm(w[head - 1]))) head--;
                bool verb = Verb().IsMatch(Norm(w[i])), stop = head > 0 && w[head - 1][^1] is '.' or '!' or '?';
                if (stop || w[head..i].Any(j => Step().IsMatch(Norm(j))) || verb && (head < i || w[i - 1][^1] is ',' or ';' or ':')) cut = head;
            }
        }
        var part = w[..cut];
        if (cut < 2 || cut < 3 && !part.Any(p => Verb().IsMatch(Norm(p)))) return null;
        if (cut < w.Length && !part.Any(p => Verb().IsMatch(Norm(p)))) return null;
        // "Open Chrome, no wait": neither what came just before nor after the doubt is certain.
        if (Doubt().IsMatch(Plain(w[cut..].Take(3))) || Doubt().IsMatch(Plain(part.TakeLast(3)))) return null;
        string text = string.Join(' ', part).TrimEnd(',', ';', ':');
        return text.Contains("routine", StringComparison.OrdinalIgnoreCase) ? null : text;
    }
}
