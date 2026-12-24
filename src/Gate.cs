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
    /// <summary>The start menu and its search.</summary>
    public static readonly HashSet<string> Menus = new(StringComparer.OrdinalIgnoreCase) { "SearchHost", "SearchApp", "StartMenuExperienceHost", "SearchUI" };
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

    [GeneratedRegex(@"^(annulla|cancel|chiudi|close|sfoglia\W*|browse\W*|riduci a icona|minimi[sz]e)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Leaves();
    [GeneratedRegex(@"indirizz|address", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();
    [GeneratedRegex(@"^(apri|open|esegui|run|installa|install)\b(?!.*(nuov|new|percorso|location|terminal))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opens();
    static bool Field(Element e) => e.Role is "edit" or "document" or "combobox";
    static string Short(string s) => s.Length > 80 ? s[..80] + "…" : s;

    public static (Verdict Verdict, string Reason) Check(Command c, Element? target, string process, string title, bool secretFocus, Func<string, bool>? starts = null)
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
        // The Run dialog starts what is typed there, whichever way it is confirmed.
        if (title is "Run" or "Esegui" && (enter || c.Verb is "press" or "click" && !(target != null && (Field(target) || Leaves().IsMatch(target.Name))) || c.Verb == "key" && c.Keys.Contains((ushort)0x20) && !(target != null && Field(target))))
            return (Verdict.Confirm, Lang.T("Esegue un comando.", "Runs a command."));
        bool explorer = process.Equals("explorer", StringComparison.OrdinalIgnoreCase), menu = Menus.Contains(process);
        if (enter && (explorer || menu) && (c.Verb is "type" or "set" ? c.Text.Split('\n')[0] : target != null && Field(target) ? target.Value : "").Trim() is var line && (line.Length > 0 || target != null && Field(target)))
        {
            bool address = explorer && target != null && Address().IsMatch(target.Name);
            if (!System.IO.Directory.Exists(line) && (address || Explorer.Command(line, alone: explorer))) return (Verdict.Confirm, Lang.T($"Avvia «{Short(line)}».", $"Starts \"{Short(line)}\"."));
        }
        // Opening a program from a folder. A single click only selects.
        // Enter with the focus on the list itself goes for what is selected there.
        if (explorer && enter && c.Verb == "key" && (target?.Role) is null or "list" or "datagrid" or "pane" or "window" && starts?.Invoke("") == true) return (Verdict.Confirm, Lang.T("Avvia un programma.", "Starts a program."));
        if (explorer && target != null && !Field(target))
        {
            bool item = target.Role is "listitem" or "dataitem", opens = c.Verb == "press" || c.Verb == "click" && c.Button == "left" && c.Count > 1 || enter;
            if (item && opens && (starts ?? Explorer.Program)(target.Name) || c.Verb is "press" or "click" && target.Role == "menuitem" && Opens().IsMatch(target.Name) && starts?.Invoke("") == true)
                return (Verdict.Confirm, Lang.T($"Avvia un programma: «{Short(item ? target.Name : "")}».".Replace(": «»", ""), $"Starts a program: \"{Short(item ? target.Name : "")}\".".Replace(": \"\"", "")));
        }
        // A finished download in the browser: its button starts it.
        if (c.Verb is "press" or "click" && target is { Role: "button" or "splitbutton" } && Native.IsBrowser(process) && Explorer.Mentions(target.Name)) return (Verdict.Confirm, Lang.T($"Può avviare «{Short(target.Name)}».", $"May start \"{Short(target.Name)}\"."));
        if (c.Verb == "key")
        {
            // Delete alone goes to the recycle bin: no question.
            if (c.Keys.Contains((ushort)0x2E) && c.Keys.Contains((ushort)0xA0)) return (Verdict.Confirm, Lang.T("Shift+Canc elimina senza passare dal cestino.", "Shift+Delete skips the recycle bin."));
        }
        return (Verdict.Allow, "");
    }
}
