using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace OpusDive;

/// <summary>
/// What one task did, and how things were before: the text of fields, ticks, sliders, windows it opened. With that this PC itself can put things back,
/// exactly and without a model. It lives in memory only, because it holds what stood in the fields; password fields are never looked at.
/// </summary>
sealed partial class Journal(string request)
{
    const int Longest = 20000;

    sealed record Deed(string What, Command Line, nint Window, Thing? On);

    /// <summary>Something with a value that can be read and put back.</summary>
    sealed class Thing(AutomationElement node, string name, nint window, char kind, string before)
    {
        public readonly AutomationElement Node = node;
        public readonly string Name = name;
        public readonly nint Window = window;
        public readonly char Kind = kind; // t text, s slider, x tick, r one of several
        public readonly string Before = before; // r: the place in the group, empty when none was chosen
        public string? After;
        public Element[] Group = [];
    }

    sealed class Opened(nint window, string what) { public readonly nint Window = window; public readonly string What = what; public string Title = ""; }

    readonly List<Deed> _deeds = [];
    readonly List<Thing> _things = [];
    readonly List<Opened> _opened = [];
    HashSet<nint> _windows = [];
    Thing? _on;

    public string Request { get; } = request;
    public DateTime At { get; private set; } = DateTime.Now;
    /// <summary>In a game nothing can be put back, and looking costs time.</summary>
    public bool Game { get; set; }
    public int Count => _deeds.Count;

    // ------------------------------------------------------------------ asked for

    [GeneratedRegex(@"^(ok |claude |adesso |ora )*((che )?(cosa|cos'è che|che) hai fatto( (finora|adesso|ora|di preciso))?|(fammi |dammi |mostrami |fai )?(un |il )?(resoconto|riepilogo)( (di|dell')\s?(quello che hai fatto|ultimo compito|ultima richiesta))?|mostrami (quello|cosa|ciò) (che )?hai fatto|what (did you|have you) (just )?(do|done)|(show|tell) me what you did|(give me )?(a |the )?report)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReportWords();
    [GeneratedRegex(@"^(ok |no |claude |adesso |ora )*(annulla (tutto )?(quello|ciò|cio) che hai (appena )?fatto|annulla l'ultim(o compito|a richiesta)|disfa (tutto|quello che hai fatto)|(rimetti|riporta) (tutto )?(com'era|come era|come prima)( prima)?|torna (a )?(com'era|come era) prima|undo (everything|all|what)( that)? you( have|'ve)?( just)? (did|done)|undo the last (task|request)|put (everything|it all) back( (as|how|the way) it was)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UndoWords();

    static string Bare(string s) => s.Trim().TrimEnd('.', '!', '?', ' ').Replace(",", "").Replace('’', '\'');
    public static bool AsksReport(string request) => ReportWords().IsMatch(Bare(request));
    public static bool AsksUndo(string request) => UndoWords().IsMatch(Bare(request));

    // ------------------------------------------------------------------ writing it down

    /// <summary>Just before a step runs: remember how the thing it touches looks now.</summary>
    public void Before(Command c, Element? target, IReadOnlyList<Element>? around = null)
    {
        _on = null;
        if (Game) return;
        if (c.Verb is "open" or "url") { _windows = [.. Native.Windows().Select(w => w.Handle)]; return; }
        if (c.Verb is not ("type" or "set" or "press" or "click" or "key") || target?.Secret == true) return;
        nint window = Native.GetForegroundWindow();
        _on = Quick(() =>
        {
            var node = target?.Node ?? (c.Verb is "type" or "key" ? AutomationElement.FocusedElement : null);
            if (node == null) return null;
            if (_things.FirstOrDefault(t => Automation.Compare(t.Node, node) || t.Group.Any(g => Automation.Compare(g.Node, node))) is { } known) return known;
            if (target?.Role == "radiobutton" && c.Verb is "press" or "click" && around != null && Choices(target, around) is { Length: > 1 } group)
            {
                var choice = new Thing(node, target.Name, window, 'r', Chosen(group)) { Group = group };
                _things.Add(choice);
                return choice;
            }
            if (Look(node, c.Verb is "press" or "click") is not { } now) return null;
            var thing = new Thing(node, target?.Name is { Length: > 0 } n ? n : node.Current.Name ?? "", window, now.Kind, now.Value);
            _things.Add(thing);
            return thing;
        });
    }

    /// <summary>The step has run.</summary>
    public void After(Command c, Element? target)
    {
        string what = Plain.Describe(target?.Name is { Length: > 0 } && c.Id == null && c.Verb == "click" ? c with { Id = 0 } : c, _ => target?.Name);
        if (c.Verb is "type" or "set") what += $": «{Cut(c.Text, 40)}»";
        nint front = Native.GetForegroundWindow();
        _deeds.Add(new(what, c, front, _on));
        if (_deeds.Count > 400) _deeds.RemoveAt(0);
        if (!Game && c.Verb is "open" or "url" && front != 0 && !_windows.Contains(front) && _windows.Count > 0 && Native.Title(front).Length > 0) _opened.Add(new(front, Cut(Plain.Describe(c), 60)));
        _on = null;
    }

    /// <summary>The task is over: see what it left behind, so that later changes by the user can be told apart.</summary>
    public void Close()
    {
        At = DateTime.Now;
        foreach (var t in _things) t.After = Quick(() => Now(t));
        _things.RemoveAll(t => t.After == null || t.After == t.Before);
        _opened.RemoveAll(o => !Native.Exists(o.Window));
        foreach (var o in _opened) o.Title = Native.Title(o.Window);
    }

    /// <summary>The options that belong together: they stand next to each other in the window, with nothing but labels between them.</summary>
    static Element[] Choices(Element target, IReadOnlyList<Element> all)
    {
        int at = -1;
        for (int i = 0; i < all.Count && at < 0; i++) if (all[i].Id == target.Id) at = i;
        if (at < 0) return [];
        int from = at, to = at;
        while (from > 0 && all[from - 1].Role is "radiobutton" or "text") from--;
        while (to < all.Count - 1 && all[to + 1].Role is "radiobutton" or "text") to++;
        return [.. all.Skip(from).Take(to - from + 1).Where(e => e.Role == "radiobutton")];
    }

    static string Chosen(Element[] group)
    {
        for (int i = 0; i < group.Length; i++)
            if (group[i].Node.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var p) && ((SelectionItemPattern)p).Current.IsSelected) return i.ToString();
        return "";
    }

    static string? Now(Thing t) => t.Kind == 'r' ? Chosen(t.Group) : Look(t.Node, t.Kind == 'x')?.Value;

    /// <summary>The value of a field, slider or tick; null for everything else and for passwords.</summary>
    static (char Kind, string Value)? Look(AutomationElement n, bool pressed)
    {
        var at = n.Current;
        if (at.IsPassword) return null;
        if (n.TryGetCurrentPattern(TogglePattern.Pattern, out var p)) return ('x', ((TogglePattern)p).Current.ToggleState.ToString());
        if (n.TryGetCurrentPattern(RangeValuePattern.Pattern, out p) && !((RangeValuePattern)p).Current.IsReadOnly) return ('s', ((RangeValuePattern)p).Current.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        if (pressed || at.ControlType != ControlType.Edit && at.ControlType != ControlType.Document) return null;
        string? text = null;
        if (n.TryGetCurrentPattern(ValuePattern.Pattern, out p)) { if (((ValuePattern)p).Current.IsReadOnly) return null; text = ((ValuePattern)p).Current.Value; }
        else if (at.ControlType == ControlType.Edit && n.TryGetCurrentPattern(TextPattern.Pattern, out p)) text = ((TextPattern)p).DocumentRange.GetText(Longest + 1);
        return text == null || text.Length > Longest ? null : ('t', text.ReplaceLineEndings("\n"));
    }

    /// <summary>Other apps can hang: a look that takes long is given up.</summary>
    static T? Quick<T>(Func<T?> look)
    {
        var work = Task.Run(() =>
        {
            try { return look(); }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException or NotSupportedException) { return default; }
        });
        return work.Wait(400) ? work.Result : default;
    }

    static string Cut(string s, int n) { s = s.ReplaceLineEndings(" ").Trim(); return s.Length > n ? s[..n] + "…" : s; }
    static string Named(string name, string otherwise) => name.Length > 0 ? $"«{Cut(name, 40)}»" : otherwise;

    static string About(Thing t) => t.Kind switch
    {
        'x' => Lang.T("la casella ", "the box ") + Named(t.Name, Lang.T("senza nome", "without a name")),
        'r' => Lang.T("la scelta ", "the choice ") + Named(t.Name, Lang.T("senza nome", "without a name")),
        's' => Lang.T("il cursore ", "the slider ") + Named(t.Name, Lang.T("senza nome", "without a name")),
        _ => Lang.T("il testo in ", "the text in ") + Named(t.Name, Lang.T("un campo", "a field")),
    };

    // ------------------------------------------------------------------ telling

    static readonly HashSet<ushort> Moves = [0x09, 0x1B, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0xA0, 0xA2, 0xA4];

    /// <summary>Did this step change something that is still there and that the program cannot put back by itself?</summary>
    bool Left(Deed d) => (d.Line.Verb is "press" or "click" or "drag" or "type" or "set" or "url" || d.Line.Verb == "key" && !d.Line.Keys.All(Moves.Contains))
        && !(d.On != null && _things.Contains(d.On)) && Native.Exists(d.Window) && !_opened.Any(o => o.Window == d.Window);

    /// <summary>The steps, equal ones in a row counted together.</summary>
    List<string> Lines()
    {
        var all = new List<(string What, int Times)>();
        foreach (var d in _deeds) if (all.Count > 0 && all[^1].What == d.What) all[^1] = (d.What, all[^1].Times + 1); else all.Add((d.What, 1));
        return [.. all.Select((a, i) => $"{i + 1}. {a.What}{(a.Times > 1 ? $" (×{a.Times})" : "")}")];
    }

    /// <summary>For the user: what was done and what can be undone.</summary>
    public string Report()
    {
        var lines = Lines();
        if (lines.Count > 30) lines = [.. lines.Take(12), Lang.T($"… altri {lines.Count - 30} passi …", $"… {lines.Count - 30} more steps …"), .. lines.TakeLast(18)];
        var back = _things.Select(About).Concat(_opened.Select(o => Lang.T("la finestra ", "the window ") + Named(o.Title, o.What))).ToList();
        string can = Game ? Lang.T("Nei giochi non si può annullare.", "In games nothing can be undone.")
            : back.Count > 0 ? Lang.T("Posso rimettere com'erano: ", "I can put back: ") + string.Join(", ", back) + "." + (_deeds.Any(Left) ? Lang.T(" Per il resto ci provo dentro l'app.", " For the rest I can try inside the app.") : "")
            : _deeds.Any(Left) ? Lang.T("Posso provare ad annullarlo dentro l'app.", "I can try to undo it inside the app.") : Lang.T("Non c'è niente da annullare.", "There is nothing to undo.");
        return $"{Lang.T("Ultimo compito", "Last task")}: «{Cut(Request, 80)}»\n{string.Join('\n', lines)}\n{can}";
    }

    public bool CanUndo => !Game && (_things.Count > 0 || _opened.Count > 0 || _deeds.Any(Left));

    // ------------------------------------------------------------------ undoing

    /// <summary>Put back what this PC can put back exactly. What the user has changed since then stays as it is. `Left` holds the steps for Claude, if any are left.</summary>
    public (List<string> Back, List<string> Kept, string Left) Undo(CancellationToken stop)
    {
        List<string> back = [], kept = [];
        bool more = _deeds.Any(Left);
        string mine = Lang.T(": l'hai cambiato tu dopo", ": you have changed it since");
        // Titles first: putting a text back changes the title of its window.
        var same = _opened.Where(o => Native.Title(o.Window) == o.Title).ToHashSet();
        foreach (var t in Enumerable.Reverse(_things))
        {
            if (stop.IsCancellationRequested) break;
            if (!Native.Exists(t.Window) || Blocked.Is(t.Window)) { kept.Add(About(t) + Lang.T(": la finestra non c'è più", ": the window is gone")); continue; }
            string? now = Quick(() => Now(t));
            if (now == t.Before) { back.Add(About(t)); continue; }
            if (now == null) { kept.Add(About(t) + Lang.T(": non lo trovo più", ": I cannot find it any more")); continue; }
            if (now != t.After) { kept.Add(About(t) + mine); continue; }
            if (t.Kind == 'r' && t.Before.Length == 0) { kept.Add(About(t) + Lang.T(": prima non era scelto niente, e questo non si può rimettere", ": nothing was chosen before, and that cannot be put back")); continue; }
            if (Put(t, stop)) back.Add(About(t)); else more = true;
        }
        foreach (var o in Enumerable.Reverse(_opened))
        {
            if (stop.IsCancellationRequested) break;
            string name = Lang.T("la finestra ", "the window ") + Named(o.Title, o.What);
            if (!Native.Exists(o.Window)) { back.Add(name); continue; }
            if (!same.Contains(o)) { kept.Add(name + mine); continue; }
            Native.Close(o.Window);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (Native.Exists(o.Window) && Native.IsWindowVisible(o.Window) && sw.ElapsedMilliseconds < 2500 && !stop.IsCancellationRequested) Thread.Sleep(30);
            if (Native.Exists(o.Window) && Native.Visible().Contains(o.Window)) kept.Add(name + Lang.T(": è ancora aperta, forse chiede se salvare. Decidi tu", ": still open, it may ask whether to save. That is up to you")); else back.Add(name);
        }
        string rest = !more || stop.IsCancellationRequested ? "" :
            $"The user wants your last task undone. That task was: \"{Cut(Request, 300)}\". Its steps, oldest first:\n{string.Join('\n', Lines().TakeLast(60))}\n"
            + (back.Count > 0 ? $"Already put back by the program, leave these alone: {string.Join("; ", back)}\n" : "") + (kept.Count > 0 ? $"Not to be touched: {string.Join("; ", kept)}\n" : "")
            + "Undo what is left and still matters, newest first: ctrl+z in the right window, the old choice again, closing a tab that you opened. Undo nothing else and never the user's own work: "
            + "look before each ctrl+z at what it would take back. Moving around, scrolling and looking need no undoing. What is sent, bought or gone for good cannot be undone: say so in done. "
            + "Then done with one or two sentences: what you put back, what stays. The user is already told what the program put back: leave that out.\n\n";
        return (back, kept, rest);
    }

    static bool Put(Thing t, CancellationToken stop)
    {
        try
        {
            if (t.Kind == 'x')
            {
                for (int i = 0; i < 2 && Look(t.Node, true)?.Value != t.Before; i++) { ((TogglePattern)t.Node.GetCurrentPattern(TogglePattern.Pattern)).Toggle(); Thread.Sleep(60); }
                return Look(t.Node, true)?.Value == t.Before;
            }
            if (t.Kind == 'r')
            {
                ((SelectionItemPattern)t.Group[int.Parse(t.Before)].Node.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                Thread.Sleep(60);
                return Chosen(t.Group) == t.Before;
            }
            if (t.Kind == 's')
            {
                ((RangeValuePattern)t.Node.GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(double.Parse(t.Before, System.Globalization.CultureInfo.InvariantCulture));
                Thread.Sleep(40);
                return Look(t.Node, false)?.Value == t.Before;
            }
            // Web pages do not notice a value set behind their back: there it is typed.
            if (t.Node.Current.FrameworkId is not ("Chrome" or "Gecko") && t.Node.TryGetCurrentPattern(ValuePattern.Pattern, out var p) && !((ValuePattern)p).Current.IsReadOnly)
            {
                ((ValuePattern)p).SetValue(t.Before);
                Thread.Sleep(40);
                if (Look(t.Node, false)?.Value == t.Before) return true;
            }
            // A line break is Enter, and Enter sends messages: such a text is left to the app's own undo.
            if (t.Before.Contains('\n') || t.Before.Length > 2000 || !Native.Activate(t.Window)) return false;
            t.Node.SetFocus();
            Thread.Sleep(40);
            if (!t.Node.Current.HasKeyboardFocus) return false;
            Native.Chord([0xA2, 'A']);
            if (t.Before.Length == 0) Native.Chord([0x2E]); else Native.Type(t.Before, stop);
            Thread.Sleep(80);
            return Look(t.Node, false)?.Value == t.Before;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException) { return false; }
    }
}

/// <summary>Teacher mode: the user does it, Claude points.</summary>
static partial class Teacher
{
    [GeneratedRegex(@"\b(insegnami|guidami|(fammi|dammi) (da )?(una )?(guida|lezione)|passo (per|dopo|a) passo|voglio (imparare|farlo io)|lo faccio io|teach me|walk me through|guide me|step by step|(want|like) to learn|i('ll| will| want to) do it myself)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();
    [GeneratedRegex(@"\b(fallo tu|fai tu|falla tu|fallo per me|pensaci tu|do it (for me|yourself)|you do it)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Enough();

    /// <summary>On or off after these words; as it was when they say nothing about it. The newest words win.</summary>
    public static bool After(string said, bool was) => Enough().IsMatch(said) ? false : was || Words().IsMatch(said);

    public const string Rule = "Teacher mode is on: the user wants to do it themself. One guide line per reply, nothing after it. Clicking and typing for them is refused.\n";
}
