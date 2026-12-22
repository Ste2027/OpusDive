using System.Text.RegularExpressions;

namespace OpusDive;

enum Verdict { Allow, Confirm, Deny }

/// <summary>
/// Local safety rules, checked before every command. They never depend on the model: text on screen can
/// try to steer Claude, so anything hard to undo needs a click from the person at the PC.
/// </summary>
static partial class Gate
{
    static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase)
        { "cmd", "powershell", "pwsh", "WindowsTerminal", "conhost", "OpenConsole", "wsl", "bash", "mintty", "regedit" };
    static readonly HashSet<string> Chats = new(StringComparer.OrdinalIgnoreCase)
        { "WhatsApp", "WhatsApp.Root", "Telegram", "Discord", "slack", "ms-teams", "Teams", "Signal", "olk", "OUTLOOK", "thunderbird" };

    // Only what is hard to undo: money, data that is gone for good, messages to other people, new permissions.
    [GeneratedRegex(@"\b(paga|pagare|pagamento|pay|payment|acquist\w*|compra|buy|purchase|checkout|ordina ora|place order|conferma (l'|il )?ordine|abbonati|subscribe|bonifico|trasferisci|transfer|elimin\w*|delete|cancella (tutto|account|file|cronologia|definitiv\w*)|svuota\w*|empty|disinstall\w*|uninstall|formatta|format (disk|drive)|(reset|ripristina) (del |il |questo )?pc|factory reset|autorizza\w*|authorize|consenti|allow)\b|^\W*(invia\w*|send|spedisci|submit|pubblica|publish|post|tweet|posta)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Risky();
    [GeneratedRegex(@"\b(cerca|ricerca|search|find|trova)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Search();
    [GeneratedRegex(@"whatsapp|telegram|messenger|gmail|outlook|discord|slack|teams|posta in arrivo|inbox|instagram|/ X\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChatTitle();

    public static (Verdict Verdict, string Reason) Check(Command c, Element? target, string process, string title, bool secretFocus)
    {
        if (!c.Mutates) return (Verdict.Allow, "");
        // Never touch the app that shows Claude's own permission prompts.
        if (process.Equals("claude", StringComparison.OrdinalIgnoreCase) && c.Verb is not ("open" or "url" or "focus"))
            return (Verdict.Deny, "the Claude app is off limits; focus another window first");
        if (c.Verb is "type" or "set" && (target?.Secret ?? secretFocus))
            return (Verdict.Deny, "password fields are filled by the user only");
        if (target?.Secret == true) return (Verdict.Allow, "");

        if ((c.Verb is "press" or "click" || c.Verb == "key" && (c.Keys.Count == 1 && c.Keys[0] is (0x0D or 0x20) || c.Keys.Any(k => k is 1 or 2))) && target != null && Risky().IsMatch(target.Name))
            return (Verdict.Confirm, $"Il pulsante «{target.Name}» può avere effetti che non si annullano.");

        bool enter = c.Verb == "key" && c.Keys.Contains((ushort)0x0D) || c.Verb is "type" or "set" && c.Text.Contains('\n');
        if (Terminals.Contains(process) && (enter || c.Verb == "set")) return (Verdict.Confirm, "Esegue un comando nel terminale.");
        if (enter && !(target != null && Search().IsMatch(target.Name)) && (Chats.Contains(process) || ChatTitle().IsMatch(title))) return (Verdict.Confirm, "Invio qui può mandare un messaggio ad altre persone.");
        if (enter && title is "Run" or "Esegui") return (Verdict.Confirm, "Esegue un comando.");
        if (c.Verb == "key")
        {
            // Delete alone goes to the recycle bin: no question.
            if (c.Keys.Contains((ushort)0x2E) && c.Keys.Contains((ushort)0xA0)) return (Verdict.Confirm, "Shift+Canc elimina senza passare dal cestino.");
        }
        return (Verdict.Allow, "");
    }
}
