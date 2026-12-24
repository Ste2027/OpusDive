using System.Diagnostics;
using System.Text;
using System.Windows.Automation;

namespace OpusDive;

sealed record Element(int Id, string Role, string Name, string Value, bool Enabled, bool Secret, bool Text,
    Native.RECT Box, AutomationElement Node)
{
    public (int X, int Y) Center => ((Box.L + Box.R) / 2, (Box.T + Box.B) / 2);

    public string Line()
    {
        var sb = new StringBuilder();
        sb.Append('#').Append(Id).Append(' ').Append(Role);
        if (Name.Length > 0) sb.Append(" \"").Append(Name).Append('"');
        if (Secret) sb.Append(" (password)");
        else if (Value.Length > 0 && Value != Name) sb.Append(" = \"").Append(Value).Append('"');
        if (!Enabled) sb.Append(" (disabled)");
        return sb.ToString();
    }
}

sealed record Snapshot(nint Window, string Title, string Process, List<Element> Elements, bool Truncated, bool TimedOut, double Ms, bool Private = false)
{
    /// <summary>The same elements in the order of the window, which for a web page is the order of its text.</summary>
    public List<Element> Order { get; init; } = [];
}

/// <summary>
/// Reads the front window as numbered text elements. One cached UI Automation query fetches every
/// property at once, so a window costs one cross-process call instead of hundreds.
/// Numbers stay the same while a window lives, so later reads can report differences only.
/// </summary>
sealed class Ui
{
    /// <summary>Press the control of that automation id, which is the same in every language. False when it is not there.</summary>
    public static bool Invoke(nint window, string id)
    {
        try
        {
            if (AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id)) is not { } e || !e.Current.IsEnabled) return false;
            // A dialog that opens may hold the call for as long as it is open.
            Task.Run(() => ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke()).Wait(3000);
            return true;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or AggregateException or System.Runtime.InteropServices.COMException) { return false; }
    }

    const int MaxElements = 220, MaxText = 90;
    static readonly CacheRequest Cache = MakeCache();
    static readonly Condition Wanted = new AndCondition(
        new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
        new PropertyCondition(AutomationElement.IsControlElementProperty, true));
    static readonly HashSet<int> Actionable = [.. new[] {
        ControlType.Button, ControlType.CheckBox, ControlType.ComboBox, ControlType.Edit, ControlType.Hyperlink,
        ControlType.ListItem, ControlType.MenuItem, ControlType.RadioButton, ControlType.Slider, ControlType.Spinner,
        ControlType.SplitButton, ControlType.TabItem, ControlType.TreeItem, ControlType.DataItem, ControlType.Document,
    }.Select(c => c.Id)];

    // Every window keeps its numbers, and none is given twice: after a dialog, an old #115 must not be some other thing.
    readonly Dictionary<nint, Dictionary<string, int>> _numbers = [];
    Dictionary<string, int> _ids = [];
    readonly object _lock = new();
    nint _window;
    int _next = 1;
    Dictionary<int, string> _shown = [];
    string _shownTitle = "";

    public Snapshot? Last { get; private set; }

    static CacheRequest MakeCache()
    {
        var c = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.Full };
        foreach (var p in new[] {
            AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty,
            AutomationElement.IsEnabledProperty, AutomationElement.IsPasswordProperty, AutomationElement.RuntimeIdProperty,
            AutomationElement.IsKeyboardFocusableProperty, AutomationElement.AutomationIdProperty, AutomationElement.HelpTextProperty,
            ValuePattern.ValueProperty, TogglePattern.ToggleStateProperty, SelectionItemPattern.IsSelectedProperty })
            c.Add(p);
        return c;
    }

    static char Plain(char ch) => char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch == '"' ? '\'' : ch;

    static string Clean(object? v)
    {
        if (v is not string s || s.Length == 0) return "";
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (sb.Length >= MaxText) { sb.Append('…'); break; }
            sb.Append(Plain(ch));
        }
        return sb.ToString().Trim();
    }

    public Snapshot Read(nint window, int timeoutMs = 2500)
    {
        var sw = Stopwatch.StartNew();
        AutomationElementCollection? found = null;
        // Some apps answer UI Automation slowly or never. The read must not hang the agent.
        var work = Task.Run(() =>
        {
            using (Cache.Activate())
                return AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, Wanted);
        });
        bool timedOut = false;
        try { if (work.Wait(timeoutMs)) found = work.Result; else timedOut = true; }
        catch (AggregateException) { }

        lock (_lock)
        {
            if (window != _window) Enter(window);
            Native.GetWindowRect(window, out var frame);
            var acts = new List<Element>();
            var texts = new List<Element>();
            var order = new List<Element>();
            var seen = new Dictionary<int, Element>();
            if (found != null)
                foreach (AutomationElement node in found)
                {
                    Element? e;
                    // The window can change or close while it is being read: skip that element, keep the rest.
                    try { e = Convert(node, frame); }
                    catch (Exception x) when (x is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { continue; }
                    if (e != null && Single(e, seen) is { } one) { (one.Text ? texts : acts).Add(one); order.Add(one); }
                }
            // A button's own caption arrives again as a text child: drop the copy.
            var names = acts.Select(a => a.Name).Where(n => n.Length > 0).ToHashSet();
            texts.RemoveAll(t => names.Contains(t.Name));
            int total = acts.Count + texts.Count;
            var keep = acts.Take(MaxElements - 60).ToList();
            keep.AddRange(texts.Take(MaxElements - keep.Count));
            var kept = keep.Select(e => e.Id).ToHashSet();
            keep.Sort((a, b) => a.Id.CompareTo(b.Id));
            Last = new Snapshot(window, Clean(Native.Title(window)), Native.ProcessName(window), keep, keep.Count < total, timedOut, sw.Elapsed.TotalMilliseconds) { Order = [.. order.Where(e => kept.Contains(e.Id))] };
            return Last;
        }
    }

    /// <summary>A window of a blocked app: nothing of it is read, not even its title.</summary>
    public Snapshot Hide(nint window)
    {
        lock (_lock)
        {
            if (window != _window) Enter(window);
            return Last = new Snapshot(window, "private", "blocked", [], false, false, 0, Private: true);
        }
    }

    /// <summary>
    /// Some apps list one element twice, or give two elements the same identity, while their window changes. The copy is dropped (null),
    /// another element gets a number of its own: every number stands for one thing.
    /// </summary>
    internal Element? Single(Element e, Dictionary<int, Element> seen)
    {
        if (seen.TryAdd(e.Id, e)) return e;
        var first = seen[e.Id];
        if (first.Role == e.Role && first.Name == e.Name && first.Box.Equals(e.Box)) return null;
        string key = $"{e.Id}/{e.Role}|{e.Name}|{e.Box.L},{e.Box.T}";
        if (!_ids.TryGetValue(key, out int id)) _ids[key] = id = _next++;
        e = e with { Id = id };
        return seen.TryAdd(id, e) ? e : null;
    }

    /// <summary>"B7" or a column head such as "B", with nothing in it.</summary>
    internal static bool EmptyCell(string name, string value) => value is "" or "selected" && name.Length is > 0 and <= 10
        && name.TrimStart([.. Enumerable.Range('A', 26).Select(c => (char)c)]) is var row && row.Length < name.Length && name.Length - row.Length <= 3 && row.All(char.IsAsciiDigit);

    Element? Convert(AutomationElement node, Native.RECT frame)
    {
        object Get(AutomationProperty p) => node.GetCachedPropertyValue(p, true);
        if (Get(AutomationElement.ControlTypeProperty) is not ControlType type) return null;
        if (Get(AutomationElement.BoundingRectangleProperty) is not System.Windows.Rect r || r.IsEmpty || r.Width < 2 || r.Height < 2) return null;
        var box = new Native.RECT { L = (int)r.Left, T = (int)r.Top, R = (int)r.Right, B = (int)r.Bottom };
        int cx = (box.L + box.R) / 2, cy = (box.T + box.B) / 2;
        if (cx < frame.L || cx > frame.R || cy < frame.T || cy > frame.B) return null;
        bool actionable = Actionable.Contains(type.Id);
        string name = Clean(Get(AutomationElement.NameProperty));
        if (!actionable && type != ControlType.Text)
        {
            if (!(Get(AutomationElement.IsKeyboardFocusableProperty) is true) || name.Length == 0) return null;
            if (type == ControlType.Window || type == ControlType.Pane) return null;
            actionable = true;
        }
        if (!actionable && name.Length == 0) return null;
        bool secret = Get(AutomationElement.IsPasswordProperty) is true;
        if (name.Length == 0) name = Clean(Get(AutomationElement.HelpTextProperty));
        if (name.Length == 0) name = Clean(Get(AutomationElement.AutomationIdProperty));
        string value = secret ? "" : Clean(Get(ValuePattern.ValueProperty));
        if (Get(TogglePattern.ToggleStateProperty) is ToggleState t) value = t == ToggleState.On ? "on" : t == ToggleState.Off ? "off" : "mixed";
        else if (Get(SelectionItemPattern.IsSelectedProperty) is true) value = "selected";
        string role = type.ProgrammaticName["ControlType.".Length..].ToLowerInvariant();
        // A spreadsheet has hundreds of empty cells in view: they would push out the filled ones.
        if (type == ControlType.DataItem && EmptyCell(name, value)) return null;
        string key = Get(AutomationElement.RuntimeIdProperty) is int[] rid ? string.Join('.', rid) : $"{role}|{name}|{box.L},{box.T}";
        if (!_ids.TryGetValue(key, out int id)) _ids[key] = id = _next++;
        return new Element(id, role, name, value, Get(AutomationElement.IsEnabledProperty) is not false, secret, !actionable, box, node);
    }

    public Element? Find(int id) => Last?.Elements.FirstOrDefault(e => e.Id == id);

    /// <summary>First visible element whose name contains the text; exact names win.</summary>
    public Element? Find(string name)
    {
        var all = Last?.Elements.Where(e => e.Enabled && e.Name.Contains(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        return all?.OrderBy(e => e.Text).ThenBy(e => e.Name.Length).FirstOrDefault();
    }

    /// <summary>The same elements at the same places.</summary>
    public static bool Same(Snapshot a, Snapshot b) => a.Window == b.Window && a.Elements.Count == b.Elements.Count
        && a.Elements.Zip(b.Elements).All(p => p.First.Id == p.Second.Id && p.First.Box.T == p.Second.Box.T && p.First.Value == p.Second.Value);

    const int MaxBelow = 2500;
    Task<string?>? _reading;
    string? _below;

    /// <summary>
    /// Text of a web page outside the visible part, so that reading a page does not take a turn per screen.
    /// Empty: the page is at its end. Null: not a page, no answer in time, or nothing certain to say.
    /// </summary>
    string? Below(Snapshot s)
    {
        if (s.Private || !Native.IsBrowser(s.Process) || _reading is { IsCompleted: false }) return null; // a slow page gets one question at a time
        if (s.Elements.Where(e => e.Role == "document").MaxBy(e => (long)e.Box.W * e.Box.H) is not { } page) return null;
        // Buttons and fields often have names that are not in the text; the parts of the browser itself stand outside the page.
        var seen = s.Order.SkipWhile(e => e.Id != page.Id).Skip(1).Where(e => e.Name.Length > 0 && (e.Text || e.Role is "hyperlink" or "dataitem" or "listitem")
            && e.Center.X >= page.Box.L && e.Center.X <= page.Box.R && e.Center.Y >= page.Box.T && e.Center.Y <= page.Box.B).ToList();
        _reading = Task.Run(() => Hidden(page, seen));
        try { return _reading.Wait(300) && !Blocked.Is(s.Window) ? _reading.Result : null; }
        catch (AggregateException) { return null; }
    }

    /// <summary>
    /// GetVisibleRanges would say what is in view, but in Chromium its time grows with the square of the page: 15 s for a table of 800 rows,
    /// and the whole browser stands still meanwhile. The elements in view are known already, so their names do the same in a few milliseconds.
    /// </summary>
    static string? Hidden(Element page, List<Element> seen)
    {
        if (!page.Node.TryGetCurrentPattern(TextPattern.Pattern, out object p)) return null;
        var text = (TextPattern)p;
        const System.Windows.Automation.Text.TextPatternRangeEndpoint Start = System.Windows.Automation.Text.TextPatternRangeEndpoint.Start;
        const System.Windows.Automation.Text.TextPatternRangeEndpoint End = System.Windows.Automation.Text.TextPatternRangeEndpoint.End;
        System.Windows.Automation.Text.TextPatternRange? At(int i)
        {
            for (; i < seen.Count; i++)
                try { return text.RangeFromChild(seen[i].Node); }
                catch (Exception x) when (x is InvalidOperationException or ArgumentException or ElementNotAvailableException or System.Runtime.InteropServices.COMException) { }
            return null;
        }
        if (At(0) is not { } first) return null;
        var from = text.DocumentRange.Clone();
        from.MoveEndpointByRange(Start, first, Start);
        // A bar that stays in view stands at the top of the text, far before the part that is read now: begin behind that jump.
        bool Far(int i)
        {
            if (At(i) is not { } there) return true;
            var between = from.Clone();
            between.MoveEndpointByRange(End, there, Start);
            return between.GetText(8001).Length > 8000;
        }
        int low = 0, high = seen.Count - 1;
        if (high > 0 && Far(high))
        {
            while (high - low > 1) { int mid = (low + high) / 2; if (Far(mid)) high = mid; else low = mid; }
            // Only a few things before the jump are a bar; many are the page itself, with a foot that stays in view.
            if (high <= seen.Count / 2 && At(high) is { } behind) { from.MoveEndpointByRange(Start, behind, Start); seen = seen[high..]; }
        }
        string rest = Rest(from.GetText(20000), seen.Select(e => e.Name));
        if (rest.Length > 0) return rest.Length > MaxBelow ? rest[..MaxBelow] + "…" : rest;
        return page.Node.TryGetCurrentPattern(ScrollPattern.Pattern, out object bar) && ((ScrollPattern)bar).Current is var at && (!at.VerticallyScrollable || at.VerticalScrollPercent >= 99) ? "" : null;
    }

    /// <summary>What is left of a text without the parts in view. A fixed bar or a side column stands last in a page, so the end of what is seen is not the end of the page.</summary>
    public static string Rest(string all, IEnumerable<string> seen)
    {
        // The names were cleaned the same way, letter by letter.
        all = string.Concat(all.Select(Plain));
        var rest = new StringBuilder();
        int at = 0;
        void Keep(int to)
        {
            string piece = System.Text.RegularExpressions.Regex.Replace(all[at..to], @"[\s\uFFFC]+", " ").Trim();
            if (piece.Any(char.IsLetterOrDigit)) rest.Append(rest.Length > 0 ? " … " : "").Append(piece);
        }
        foreach (string name in seen)
        {
            string part = name.Trim();
            bool cut = part.EndsWith('…');
            if (cut) part = part.TrimEnd('…');
            if (part.Length == 0) continue;
            int i = Word(all, part, at, cut);
            // "5" or "Yes" stands everywhere: far away it is another one, and all between would count as not in view.
            if (i < 0 || part.Length < 12 && i - at > 200) continue;
            Keep(i);
            at = i + part.Length;
            while (cut && at > i && char.IsLetterOrDigit(all[at - 1])) at--; // the rest of a long text begins with a whole word
        }
        Keep(all.Length);
        return rest.ToString();
    }

    /// <summary>Where the text stands by itself, not within a longer word or number.</summary>
    static int Word(string all, string part, int at, bool cut)
    {
        for (int i = all.IndexOf(part, at, StringComparison.Ordinal); i >= 0; i = all.IndexOf(part, i + 1, StringComparison.Ordinal))
        {
            int end = i + part.Length;
            if ((i == 0 || !char.IsLetterOrDigit(all[i - 1]) || !char.IsLetterOrDigit(part[0])) && (cut || end == all.Length || !char.IsLetterOrDigit(all[end]) || !char.IsLetterOrDigit(part[^1]))) return i;
        }
        return -1;
    }

    /// <summary>Text for the model: the full list for a new window, afterwards only what changed.</summary>
    /// <summary>Fields that got a short text in this window, and the text.</summary>
    public List<(Element Field, string Text)> Typed { get; } = [];

    /// <summary>Something new just under or beside the field that begins with the typed text.</summary>
    internal static Element? Offered(Element field, string text, IEnumerable<Element> fresh) => fresh.Where(e => e.Id != field.Id && e.Role is not ("edit" or "document") && e.Name.Length < 120
        && e.Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) && e.Box.T >= field.Box.T - 8 && e.Box.T <= field.Box.B + 400 && e.Box.L >= field.Box.L - 60 && e.Box.L <= field.Box.R + 60).OrderBy(e => e.Name.Length).ThenBy(e => e.Box.T).FirstOrDefault();

    public string Describe(Snapshot s, bool full)
    {
        lock (_lock)
        {
            var now = s.Elements.ToDictionary(e => e.Id, e => e.Line());
            var sb = new StringBuilder();
            sb.Append("Window: \"").Append(s.Title).Append("\" (").Append(s.Process).Append(")\n");
            var fresh = now.Where(kv => !_shown.TryGetValue(kv.Key, out var old) || old != kv.Value).ToList();
            var gone = _shown.Keys.Where(k => !now.ContainsKey(k)).Order().ToList();
            if (full || _shown.Count == 0 || fresh.Count + gone.Count > now.Count * 2 / 3)
                foreach (var line in now.Values) sb.Append(line).Append('\n');
            else
            {
                if (fresh.Count == 0 && gone.Count == 0 && _shownTitle == s.Title) sb.Append("(no change)\n");
                foreach (var kv in fresh) sb.Append(_shown.ContainsKey(kv.Key) ? "~ " : "+ ").Append(kv.Value).Append('\n');
                if (gone.Count > 0) sb.Append("- gone: ").Append(string.Join(' ', gone.Select(g => "#" + g))).Append('\n');
            }
            // A field that offers something to choose often counts only what was chosen: without this, "Rome" was typed and the page booked from nowhere.
            foreach (var (field, text) in Typed)
                if (Offered(field, text, s.Elements.Where(e => fresh.Any(f => f.Key == e.Id))) is { } offer)
                    sb.Append($"(#{field.Id} offers a choice for what you typed: press #{offer.Id} \"{offer.Name}\" or the one that is meant; many pages take only a chosen one)\n");
            if (s.Private) sb.Append("(the user blocked this app: you can neither see nor use it. Go on in another window with open or focus, or end the task and say so)\n");
            else if (s.TimedOut) sb.Append("(this app did not answer UI Automation; write `see` for a screenshot)\n");
            else if (s.Elements.Count < 4) sb.Append("(few elements here; write `see` for a screenshot)\n");
            if (s.Truncated) sb.Append("(list cut; scroll or `see` for more)\n");
            string? below = Below(s);
            if (below != null && (full || below != _below)) sb.Append(below.Length == 0 ? "(the page is at its end)\n" : $"More text of this page, not in the list (scroll to use it): {below}\n");
            _below = below ?? _below;
            _shown = now;
            _shownTitle = s.Title;
            return sb.ToString();
        }
    }

    public void Forget() { lock (_lock) { _shown = []; _shownTitle = ""; _below = null; } }

    /// <summary>A new request: nobody knows the old numbers any more. Once they have grown long, they begin at 1 again.</summary>
    public void Restart()
    {
        lock (_lock)
        {
            Forget();
            Typed.Clear();
            if (_next < 1000) return;
            (_ids, _window, _next, Last) = ([], 0, 1, null);
            _numbers.Clear();
        }
    }

    void Enter(nint window)
    {
        (_window, _shown) = (window, []);
        Typed.Clear();
        if (_numbers.Count > 20) foreach (nint gone in _numbers.Keys.Where(w => !Native.Exists(w)).ToList()) _numbers.Remove(gone);
        if (!_numbers.TryGetValue(window, out var ids)) _numbers[window] = ids = [];
        _ids = ids;
    }
}
