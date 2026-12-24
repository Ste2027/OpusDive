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

    [GeneratedRegex(@"\b(invia\w*|send|pubblica\w*|publish|posta|post|rispondi|reply|tweet|condividi|share)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sending();
    /// <summary>A button that sends what stands in a field.</summary>
    public static bool Sends(string name) => Sending().IsMatch(name);

    public static (Verdict Verdict, string Reason) Check(Command c, Element? target, string process, string title, bool secretFocus)
    {
        // Sound and the list of files touch no window, so it does not matter which one is in front.
        if (!c.Mutates || c.Verb is "volume" or "song" or "files" or "reveal") return (Verdict.Allow, "");
        // Apps the user put on the list. Leaving them is allowed.
        if (c.Verb is "open" or "url" or "focus" ? Blocked.Named(c.Text) : Blocked.Is(process, title))
            return (Verdict.Deny, "the user blocked this app; do not try another way in");
        // A name typed into a save dialog would replace the file.
        if (c.Verb is "type" or "set" && Blocked.Own(c.Text))
            return (Verdict.Deny, "the user's own settings are changed by the user only");
        // Never touch the app that shows Claude's own permission prompts.
        if (process.Equals("claude", StringComparison.OrdinalIgnoreCase) && c.Verb is not ("open" or "url" or "focus"))
            return (Verdict.Deny, "the Claude app is off limits; focus another window first");
        if (c.Verb is "type" or "set" && (target?.Secret ?? secretFocus))
            return (Verdict.Deny, "password fields are filled by the user only");
        if (target?.Secret == true) return (Verdict.Allow, "");

        if ((c.Verb is "press" or "click" || c.Verb == "key" && (c.Keys.Count == 1 && c.Keys[0] is (0x0D or 0x20) || c.Keys.Any(k => k is 1 or 2))) && target != null && Risky().IsMatch(target.Name))
            return (Verdict.Confirm, Lang.T($"Il pulsante «{target.Name}» può avere effetti che non si annullano.", $"The button \"{target.Name}\" may do something that cannot be undone."));

        bool enter = c.Verb == "key" && c.Keys.Contains((ushort)0x0D) || c.Verb is "type" or "set" && c.Text.Contains('\n');
        if (Terminals.Contains(process) && (enter || c.Verb == "set")) return (Verdict.Confirm, Lang.T("Esegue un comando nel terminale.", "Runs a command in the terminal."));
        if (enter && !(target != null && Search().IsMatch(target.Name)) && (Chats.Contains(process) || ChatTitle().IsMatch(title))) return (Verdict.Confirm, Lang.T("Invio qui può mandare un messaggio ad altre persone.", "Enter here may send a message to other people."));
        if (enter && title is "Run" or "Esegui") return (Verdict.Confirm, Lang.T("Esegue un comando.", "Runs a command."));
        if (c.Verb == "key")
        {
            // Delete alone goes to the recycle bin: no question.
            if (c.Keys.Contains((ushort)0x2E) && c.Keys.Contains((ushort)0xA0)) return (Verdict.Confirm, Lang.T("Shift+Canc elimina senza passare dal cestino.", "Shift+Delete skips the recycle bin."));
        }
        return (Verdict.Allow, "");
    }
}
