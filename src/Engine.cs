using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

namespace OpusDive;

/// <summary>What the engine needs from the person at the PC. The WPF host implements it.</summary>
interface IHuman
{
    /// <summary>Ask for a yes. No answer means no.</summary>
    bool Confirm(string action, string reason, CancellationToken ct);
    void Pointer(int x, int y);
    void Status(string text);
    void Say(string text);
    void Draw(Sketch s) { }
    /// <summary>The user is being watched: the red sign.</summary>
    void Watching(bool on) { }
    /// <summary>Name of the model at work.</summary>
    void Model(string name) { }
}

sealed record StepResult(string Line, bool Ok, string Note, double Ms);

/// <summary>Runs command lines against the desktop: check, act, wait for the reaction, read again.</summary>
sealed class Engine(IHuman human)
{
    public readonly Ui Ui = new();
    /// <summary>The task was asked for from a phone, so nobody may be at the PC.</summary>
    public bool Far { get; set; }
    public IHuman Human => human;
    readonly object _stopLock = new();
    CancellationTokenSource _stop = new();
    Shot? _shot;
    readonly Watcher _watch = new();
    bool _marked, _launched, _restless;
    volatile bool _acting;
    long _stoppedAt, _batchEnd;

    public bool Acting => _acting;
    /// <summary>Games read the keyboard once per frame: a tap must last longer than a frame.</summary>
    public bool Game
    {
        get => _game;
        set
        {
            _game = value;
            if (value) _eye ??= new Eye(); else Rest();
        }
    }
    bool _game;
    Eye? _eye; // follows moving things while a game runs
    /// <summary>The things that move now, in words, for a game.</summary>
    public string Moving() => _eye?.Look() ?? "";
    /// <summary>The task is over: nobody needs to look any more.</summary>
    public void Rest() { _eye?.Dispose(); _eye = null; }
    public string? StopReason { get; private set; }
    /// <summary>True while the user is in the middle of a sentence. Risky actions wait for its end.</summary>
    public Func<bool> Talking { get; set; } = () => false;
    public const string Later = "the user is still talking: this action has to wait for the end of the sentence";
    public CancellationToken Token { get { lock (_stopLock) return _stop.Token; } }

    /// <summary>Stop everything now. Called from the keyboard hook and the Stop button.</summary>
    public void Stop(string reason)
    {
        lock (_stopLock) { if (_stop.IsCancellationRequested) return; StopReason = reason; _stoppedAt = Environment.TickCount64; _stop.Cancel(); }
    }

    public void Reset() { lock (_stopLock) { _stop = new(); StopReason = null; _talk = _yield = false; Fresh(); if (_paused) { _talk = true; Hold(); } } }

    readonly ManualResetEventSlim _go = new(true);
    CancellationTokenSource _brief = new(), _hands = new();
    bool _paused, _talk, _yield; // paused: asked for by speech, also between two tasks
    long _touched;

    void Fresh()
    {
        _brief = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _hands = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _go.Set();
    }
    void Hold() { _go.Reset(); _brief.Cancel(); }

    // ---- danger in a game
    string? _danger;
    /// <summary>Called when the running moves were broken off because of a danger.</summary>
    public Action? Alarmed { get; set; }
    /// <summary>Something in the game went wrong: let go of the keys now. The task goes on with a new look.</summary>
    public void Alarm(string what)
    {
        lock (_stopLock)
        {
            if (_stop.IsCancellationRequested || !_go.IsSet) return;
            _danger = what;
            _brief.Cancel();
            Fresh();
        }
        Alarmed?.Invoke();
    }
    public string? TakeDanger() => Interlocked.Exchange(ref _danger, null);

    /// <summary>For waits and held keys: ends at a stop and also when the user starts to talk.</summary>
    CancellationToken Brief { get { lock (_stopLock) return _brief.Token; } }

    /// <summary>The user starts to talk: finish the step that is running, release held keys, start nothing new.</summary>
    public void Pause() { lock (_stopLock) { _paused = _talk = true; Hold(); } }

    public void Resume()
    {
        lock (_stopLock)
        {
            _paused = _talk = false;
            if (!_go.IsSet && !_yield) Fresh();
        }
    }

    // ---- the user takes the mouse
    /// <summary>For drags: ends at a stop and when the user takes the mouse, but not when they only talk.</summary>
    CancellationToken Hands { get { lock (_stopLock) return _hands.Token; } }
    /// <summary>Set while a task runs that can look again and go on. Without it, taking the mouse is a stop.</summary>
    public Action? Yielded { get; set; }
    /// <summary>How long the user must leave mouse and keyboard alone before the task goes on, and when to give it up.</summary>
    public int QuietMs { get; set; } = 2500;
    public int GiveUpMs { get; set; } = 120000;

    /// <summary>Writes down what the running task does; null when nobody will ask.</summary>
    public Journal? Book { get; set; }
    /// <summary>The user wants to do it themself: point, do not act.</summary>
    public bool Teaching { get; set; }

    /// <summary>The user's own words in this task: only they may go into the memory.</summary>
    public Func<string> Said { get; set; } = () => "";

    /// <summary>The user did something with the real mouse or keyboard.</summary>
    public void Touch() => Volatile.Write(ref _touched, Environment.TickCount64);
    /// <summary>For how long the person has not touched mouse or keyboard, in ms.</summary>
    public long Untouched => Environment.TickCount64 - Volatile.Read(ref _touched);

    /// <summary>The user takes the mouse: let go of everything at once, wait until they are done, then go on.</summary>
    public void Yield(string reason)
    {
        if (Yielded is not { } tell) { Stop(reason); return; }
        lock (_stopLock)
        {
            if (_yield || _stop.IsCancellationRequested) return;
            _yield = true;
            Touch();
            Hold();
            _hands.Cancel();
        }
        var token = Token;
        long since = Environment.TickCount64;
        _ = Task.Run(async () =>
        {
            tell();
            for (int round = 0; !token.IsCancellationRequested; round++)
            {
                if (round < 2) human.Status(Lang.T("Hai il mouse tu: continuo quando lo lasci (Esc per fermare)", "You have the mouse: I go on when you let go (Esc to stop)")); // twice: the step that ran may have written its own line
                await Task.Delay(Math.Min(200, QuietMs));
                long now = Environment.TickCount64;
                if (now - Volatile.Read(ref _touched) >= QuietMs)
                {
                    lock (_stopLock) { if (token != _stop.Token) return; _yield = false; if (!_talk) Fresh(); }
                    return;
                }
                if (now - since > GiveUpMs) { Stop(reason); return; }
            }
        });
    }

    /// <summary>Hold here while the user talks. A stop ends the wait.</summary>
    public void WaitGo() { try { _go.Wait(Token); } catch (OperationCanceledException) { } }

    public Snapshot Read()
    {
        nint w = Native.GetForegroundWindow();
        // Just read twice with the same result: a third time tells nothing new.
        bool known = Environment.TickCount64 - _fresh < 60 && Ui.Last?.Window == w;
        _fresh = 0;
        if (known && !Blocked.Is(w)) return Ui.Last!;
        return Blocked.Is(w) ? Ui.Hide(w) : Ui.Read(w);
    }

    /// <summary>
    /// `film`: with the last moments under it, when things move but this PC cannot follow them, for example because the whole picture scrolls.
    /// Measured: which of three blocks arrives last, right 25 times of 25 instead of 0. Where the PC does follow them it adds nothing and costs half a second.
    /// </summary>
    public Shot Screenshot(bool film = false)
    {
        Motions = film ? Moving() : "";
        var small = film && _eye != null && Motions.Length == 0 ? _eye.Recent() : ([], []);
        _shot = Screen.Capture(Native.MonitorOf(Native.GetForegroundWindow()), film: small.Px);
        Earlier = _shot.Film ? Film.Describe(_shot.Height, small.Ago) : "";
        return _shot;
    }
    /// <summary>In Office ctrl+s saves only in some languages: in Italian it underlines. The Save button works in all of them, also while a side pane of Excel swallows the keys; Shift+F12 is the second choice.</summary>
    public static bool Saves(IReadOnlyList<ushort> keys, string app) =>
        keys is [0xA2, 'S'] && app.ToUpperInvariant() is "EXCEL" or "WINWORD" or "POWERPNT";

    /// <summary>What a look through a video brought, until Claude has got it.</summary>
    public Video.Sheet? Studied { get; set; }
    /// <summary>The moving things in the last screenshot for a game, in words.</summary>
    public string Motions { get; private set; } = "";
    /// <summary>What stands under the last screenshot, in words.</summary>
    public string Earlier { get; private set; } = "";

    /// <summary>Remember the screen before the first action since the last wait.</summary>
    void Mark()
    {
        if (_marked) return;
        _watch.Mark(Native.FrontArea());
        _marked = true;
    }

    /// <summary>Wait until the screen has reacted to what ran and holds still.</summary>
    bool _scrolled;
    long _fresh; // when a settled reading was made, for the next one who asks
    const int Told = 560; // ms after a scroll until a browser has told the new places
    const int Heavy = 150; // ms: such a page also tells late what a click did

    public double Settle()
    {
        _marked = false;
        var sw = Stopwatch.StartNew();
        if (_launched) { WaitReady(); _launched = _restless = false; }
        // Games, videos and spinners never hold still: after one full wait, stop waiting for quiet until it comes back.
        int max = _restless ? 250 : 900;
        double took = _watch.Settle(Token, maxMs: max, area: Native.FrontArea);
        _restless = took >= max;
        // Measured in Brave: after a scroll the new places arrive all at once 520 to 565 ms later, on every page, and until then the list holds the old
        // rows (one row more after 46 ms means nothing). So wait for that moment, then read until two readings are the same. A long page needs longer.
        if ((_scrolled || Ui.Last?.Ms > Heavy) && !Game && Ui.Last is { TimedOut: false, Private: false } old && Native.IsBrowser(old.Process))
        {
            if (_scrolled && sw.ElapsedMilliseconds < Told) Token.WaitHandle.WaitOne((int)(Told - sw.ElapsedMilliseconds));
            var seen = old;
            bool changed = false;
            for (double none = (_scrolled ? Told + 60 : 350) + old.Ms; sw.ElapsedMilliseconds < 2000 && !Token.IsCancellationRequested; Token.WaitHandle.WaitOne(30))
            {
                var now = Read();
                if (now.TimedOut || now.Window != old.Window) break;
                if ((changed || sw.ElapsedMilliseconds > none) && Ui.Same(seen, now)) { _fresh = Environment.TickCount64; break; }
                changed |= !Ui.Same(old, now);
                seen = now;
            }
        }
        // File Explorer shows what was pasted a moment later. An unchanged list looks like a failure, and Claude did it all again.
        if (_pasted is { } bare && !Game)
        {
            var seen = bare;
            for (var late = Stopwatch.StartNew(); late.ElapsedMilliseconds < 1800 && !Token.IsCancellationRequested && Native.GetForegroundWindow() == bare.Window; Token.WaitHandle.WaitOne(60))
            {
                var now = Read();
                if (!Ui.Same(bare, now) && Ui.Same(seen, now)) break; // changed, and complete
                seen = now;
            }
        }
        _pasted = null;
        _scrolled = false;
        return sw.Elapsed.TotalMilliseconds;
    }

    public StepResult Run(Command c)
    {
        var sw = Stopwatch.StartNew();
        StepResult End(bool ok, string note)
        {
            Log(c, ok, sw.Elapsed.TotalMilliseconds);
            return new(c.Raw, ok, note, sw.Elapsed.TotalMilliseconds);
        }
        if (Token.IsCancellationRequested) return End(false, StopReason ?? "stopped");
        try
        {
            Element? target = null;
            if (_launched && c.Mutates) { WaitReady(); _launched = false; }
            if (_opening && c.Mutates && !Game && (c.Verb is "type" or "set" || _entered))
            {
                // A new tab or a dialog that is still being drawn swallows letters: "sable flint number 1" arrived as "sable 1".
                _watch.Settle(Hands, reactMs: _entered ? 350 : 200, quietMs: 60, maxMs: _entered ? 900 : 700, area: Native.FrontArea);
                _marked = false;
            }
            // In File Explorer, Enter or a double click goes to another folder, and keys sent at once still act on the old one.
            if (c.Mutates)
            {
                bool files = !Game && Native.ProcessName(Native.GetForegroundWindow()).Equals("explorer", StringComparison.OrdinalIgnoreCase);
                if (files && !Token.IsCancellationRequested && c.Verb == "key" && c.Keys is [0x11 or 0xA2, 'V']) _pasted = _entered || Ui.Last?.Window != Native.GetForegroundWindow() ? Read() : Ui.Last;
                _entered = files && Moves(c);
            }
            if (c.Mutates) _opening = _entered || c.Verb == "key" && Opens(c.Keys);
            if (c.Id is int id)
            {
                target = Ui.Find(id);
                if (target == null) return End(false, $"#{id} is not in the current list");
                if (Native.GetForegroundWindow() != Ui.Last!.Window) return End(false, "another window is in front now");
                target = Refresh(target, out string stale);
                if (target == null) return End(false, stale);
                if (!target.Enabled) return End(false, "the element is disabled");
            }
            else if (c.HasPoint && c.Verb == "click" && _shot != null)
            {
                var (px, py) = _shot.ToScreen(c.X, c.Y);
                target = Ui.Last?.Elements.Where(e => px >= e.Box.L && px < e.Box.R && py >= e.Box.T && py < e.Box.B)
                    .OrderBy(e => (long)e.Box.W * e.Box.H).FirstOrDefault();
            }

            if (Teaching && c.Mutates && c.Verb is not ("open" or "url" or "focus" or "scroll")) return End(false, "teacher mode: the user does this themself, point at it with guide");
            (int X, int Y)? goal = null;
            if (c.Mover > 0 && (goal = _eye?.Aim(c.Mover)) == null) return End(false, _eye == null ? "moving things are followed in games only" : $"m{c.Mover} has stopped or is gone");
            bool buttons = c.Verb == "key" && c.Keys.Any(k => k is 1 or 2);
            if ((buttons || c.Verb is "turn" or "aim" or "craft" or "snake" or "dash" or "when" or "react") && !Game) return End(false, "only for games; use click");
            // Name what a bare click or Enter would hit, so the safety rules see it too.
            if (target == null && c.Verb == "click") { var (hx, hy) = goal ?? Point(c.X, c.Y); target = Probe(() => AutomationElement.FromPoint(new System.Windows.Point(hx, hy))); }
            Element? judged = target ?? (c.Verb == "key" && c.Keys.Count == 1 && c.Keys[0] is (0x0D or 0x20) || c.Verb == "type" && c.Text.Contains('\n') && Native.ProcessName(Native.GetForegroundWindow()).Equals("explorer", StringComparison.OrdinalIgnoreCase) ? Probe(() => AutomationElement.FocusedElement) : null);

            nint front = Native.GetForegroundWindow(), hit = front;
            // A click lands in the window under the point, which may not be the front one: judge that window.
            if (buttons) { var (cx, cy) = Native.Cursor(); judged = Probe(() => AutomationElement.FromPoint(new System.Windows.Point(cx, cy))); hit = Native.WindowAt(cx, cy); }
            else if (c.HasPoint && _shot != null && (c.Verb is "click" or "drag" or "scroll")) { var (cx, cy) = Point(c.X, c.Y); hit = Native.WindowAt(cx, cy); }
            if (goal is { } g) hit = Native.WindowAt(g.X, g.Y);
            if (hit == 0) hit = front;
            var seen = c;
            string lands = Native.ProcessName(hit);
            if (judged != null && (lands.Equals("explorer", StringComparison.OrdinalIgnoreCase) || Gate.Menus.Contains(lands) || Native.IsBrowser(lands))) judged = Explorer.Known(judged);
            if (c.Verb == "click" && judged != null && lands.Equals("explorer", StringComparison.OrdinalIgnoreCase))
            {
                // Two clicks in a row open like a double one.
                if (c.Count == 1 && c.Button == "left" && Environment.TickCount64 - _clicked < 1000) seen = c with { Count = 2 };
                if (seen.Count > 1) judged = Explorer.Row(judged);
            }
            if (c.Verb == "click") _clicked = Environment.TickCount64;
            var (verdict, reason) = Gate.Check(seen, judged, Native.ProcessName(hit), Native.Title(hit),
                c.Verb == "type" && target == null && FocusIsSecret(), name => Explorer.Starts(name, hit));
            if (verdict == Verdict.Deny) return End(false, "refused: " + reason);
            if (verdict == Verdict.Confirm)
            {
                if (Talking()) return End(false, Later);
                // The person must see what goes out and where. What they approved is what runs: anything else is asked about again.
                string where = Proof.Calm(Native.Title(hit));
                bool goes = c.Verb == "type" && target == null || c.Verb == "key" || target != null && c.Verb is "press" or "click" && Gate.Sends(target.Name);
                var draft = goes ? Proof.Draft() : ("", null);
                if (!human.Confirm(Question(c, judged?.Name, where, goes, draft), reason, Token)) return End(false, "the user said no");
                if (!Native.Activate(front)) return End(false, "the window went away while asking");
                if (Proof.Calm(Native.Title(hit)) != where) return End(false, "the window changed while the user was asked, so nothing was sent: look again");
                if (draft.Text != null)
                {
                    bool same = false;
                    for (int i = 0; i < 12 && !(same = Proof.Draft().Text == draft.Text); i++) Token.WaitHandle.WaitOne(40); // the field takes a moment to get the keyboard back
                    if (!same) return End(false, "the text in the field changed while the user was asked, so nothing was sent: look again");
                }
            }

            // Nothing done here opened another program, and yet one is in front: what is typed now would go there.
            if (c.Verb == "type" && target == null && !Game && _verbBefore is "type" or "set" && _frontBefore != 0 && front != _frontBefore && Native.IsWindowVisible(_frontBefore) && Native.ProcessName(front) != Native.ProcessName(_frontBefore))
                return End(false, $"another program came to the front (\"{(Blocked.Is(front) ? "" : Native.Title(front))}\"), so nothing was typed: focus the right window first");
            if (c.Mutates) (_frontBefore, _verbBefore) = (c.Verb is "open" or "url" or "focus" || c.Verb == "key" && c.Keys.Any(k => k is 0x5B or 0x12 or 0xA4) ? 0 : front, c.Verb);
            if (c.Mutates) Mark();
            if (Game && Minecraft.Before(c)) return End(true, "");
            if (Game && c.Mutates) (_beforeMove, _lastMove, _dull) = (Small(), c.Raw.Length > 60 ? c.Raw[..60] : c.Raw, "");
            _acting = c.Mutates && c.Verb is not ("open" or "url"); // waiting for an app is no reason to stop when the mouse moves
            if (Game && c.Verb == "key" && c.Count > IdleMs && c.Keys.Any(k => k is not (0xA0 or 0xA2 or 0xA4)) && c.Raw != _idle)
            {
                if (HoldWatched(c)) { _idle = ""; return End(true, Cut(true)); }
                _idle = c.Raw; // asked for once more, it runs in full: some games show nothing while a key is held
                return End(false, $"nothing on the screen changed, so it was let go after {IdleMs} ms: wrong place, wrong direction or blocked");
            }
            _idle = "";
            if (c.Mutates) Book?.Before(c, target, Ui.Last?.Elements);
            string note = Do(c, target);
            _launched = c.Verb is "open" or "url";
            _scrolled = c.Verb == "scroll" || c.Verb == "key" && Scrolls(c.Keys);
            if (c.Mutates) Book?.After(c, target);
            if (!Game && target != null && !target.Secret)
                if (c.Verb is "type" or "set") { Ui.Typed.RemoveAll(t => t.Field.Id == target.Id); if (c.Text.Trim() is { Length: >= 2 and <= 60 } word && !word.Contains('\n') && Ui.Typed.Count < 20) Ui.Typed.Add((target, word)); }
                else if (c.Verb is "press" or "click") Ui.Typed.RemoveAll(t => target.Name.StartsWith(t.Text, StringComparison.CurrentCultureIgnoreCase));
            return End(true, note);
        }
        catch (ElementNotAvailableException) { return End(false, "the element is gone"); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException or System.Runtime.InteropServices.COMException)
        {
            return End(false, e.Message);
        }
        finally { _acting = false; }
    }

    /// <summary>What the person is asked: the step, the window, the field and the words that go out.</summary>
    internal static string Question(Command c, string? on, string window, bool goes, (string Field, string? Text) draft)
    {
        var q = new System.Text.StringBuilder(Plain.Describe(c, _ => on));
        if (window.Length > 0) q.Append(Lang.T("\nFinestra: ", "\nWindow: ")).Append(window.Length > 90 ? window[..90] + "…" : window);
        if (goes && draft.Field.Length > 0) q.Append(Lang.T("\nCampo: ", "\nField: ")).Append(draft.Field.Length > 90 ? draft.Field[..90] + "…" : draft.Field);
        string? text = c.Verb == "set" ? c.Text : c.Verb == "type" ? draft.Text + c.Text : draft.Text;
        if (!string.IsNullOrWhiteSpace(text)) q.Append(Lang.T("\nTesto: ", "\nText: ")).Append('«').Append(text.Trim()).Append('»');
        else if (goes && text == null) q.Append(Lang.T("\nIl testo non si può leggere da qui: controllalo nella finestra.", "\nThe text cannot be read from here: check it in the window."));
        return q.ToString();
    }

    /// <summary>A new window shows up before it accepts keys: wait until its content is there and stops growing.</summary>
    void WaitReady(int maxMs = 2500)
    {
        int last = -1;
        for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < maxMs && !Token.IsCancellationRequested; Token.WaitHandle.WaitOne(40))
        {
            int n = Read().Elements.Count;
            if (n >= 6 && n == last) return;
            last = n;
        }
    }

    static Element? Probe(Func<AutomationElement?> find)
    {
        try
        {
            if (find() is not { } node) return null;
            var n = node.Current;
            return new Element(0, "element", n.Name ?? "", "", true, n.IsPassword, false, default, node);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    long _clicked; // when the last click was asked for

    static bool FocusIsSecret()
    {
        try { return AutomationElement.FocusedElement?.Current.IsPassword == true; } catch { return false; }
    }

    /// <summary>Re-read a target right before acting: a list that moved must not get a click meant for another row.</summary>
    static Element? Refresh(Element e, out string why)
    {
        why = "";
        var now = e.Node.Current;
        var r = now.BoundingRectangle;
        if (r.IsEmpty) { why = "the element is no longer visible"; return null; }
        string name = now.Name ?? "";
        if (e.Role != "edit" && e.Role != "document" && name.Length > 0 && e.Name.Length > 0)
        {
            string head = e.Name.TrimEnd('…');
            head = head[..Math.Min(head.Length, 20)].Replace('\'', '"');
            if (!name.Replace('\'', '"').Contains(head, StringComparison.Ordinal) && name.All(ch => !char.IsControl(ch)) && e.Name != now.HelpText && e.Name != now.AutomationId)
            { why = $"#{e.Id} changed to \"{name[..Math.Min(name.Length, 60)]}\""; return null; }
        }
        return e with { Name = name.Length > 0 ? name : e.Name, Enabled = now.IsEnabled, Secret = now.IsPassword, Box = new Native.RECT { L = (int)r.Left, T = (int)r.Top, R = (int)r.Right, B = (int)r.Bottom } };
    }

    /// <summary>Loudness of one program and the music: needs no window, so it also runs beside a task. Null for any other command.</summary>
    public static string? Sounds(Command c) => c.Verb == "song" ? AppSound.Song(c.Kind) : c.Verb == "volume" && c.Text.Length > 0 ? AppSound.Set(c.Text, c.Kind) : null;

    string Do(Command c, Element? t)
    {
        switch (c.Verb)
        {
            case "press": return Press(t!);
            case "click" when c.Mover > 0:
                // Aim anew at the very last moment; the checks before took time.
                if (_eye?.Aim(c.Mover) is not { } spot) throw new InvalidOperationException($"m{c.Mover} has stopped or is gone");
                if (Native.WindowAt(spot.X, spot.Y) is var under && under != Native.GetForegroundWindow()) throw new InvalidOperationException($"m{c.Mover} is not over the window in front");
                if (c.Button == "left" && c.Count == 1) Native.Tap(spot.X, spot.Y); else Native.Click(spot.X, spot.Y, c.Button, c.Count);
                human.Pointer(spot.X, spot.Y);
                return "";
            case "click":
                var (x, y) = t != null && !c.HasPoint ? t.Center : Point(c.X, c.Y);
                Aim(x, y);
                Native.Click(x, y, c.Button, c.Count, c.Held);
                return "";
            case "drag":
                var way = new List<(int X, int Y)>();
                for (int i = 0; i + 1 < c.Points.Count; i += 2) way.Add(Point(c.Points[i], c.Points[i + 1]));
                Aim(way[0].X, way[0].Y);
                human.Pointer(way[^1].X, way[^1].Y);
                Native.Drag(c.Kind switch { "smooth" => Curve(way), "oval" => Oval(way[0], way[1]), _ => way }, Hands);
                return "";
            case "type":
                if (t != null) { Aim(t.Center.X, t.Center.Y); FocusOn(t); }
                nint into = Native.GetForegroundWindow();
                bool sends = c.Text.EndsWith('\n'); // Enter may close the window or empty the field
                bool field = Game || !sends || Proof.Field(0) != null;
                Native.Type(c.Text, Hands);
                if (Hands.IsCancellationRequested) return "cut short: the user took the mouse, check how much of the text is there";
                if (Game) return "";
                if (sends) { if (!field) Doubtful("It cannot be told whether the text went into a field"); return ""; }
                if (Native.GetForegroundWindow() is var after && after != into)
                    throw new InvalidOperationException($"another window came to the front while typing (\"{(Blocked.Is(after) ? "" : Native.Title(after))}\"): look where the text went and put it right");
                string wrong = Misread(c.Text);
                if (wrong == Unread) { Doubtful("It cannot be told whether the typed text arrived"); return ""; }
                if (wrong != Holes) return wrong.Length > 0 ? Doubtful(wrong) : "";
                // Nothing but a part of this text is in the field: write it again. Not with a line break, which may send something.
                if (!c.Text.Contains('\n') && !Hands.IsCancellationRequested)
                {
                    Hands.WaitHandle.WaitOne(150);
                    Native.Chord([0xA2, 'A']);
                    Native.Type(c.Text, Hands);
                    if ((wrong = Misread(c.Text)) != Holes) return wrong is "" or Unread ? "" : Doubtful(wrong);
                }
                return Doubtful("letters are missing in the field, check it");
            case "set": return Set(t!, c.Text);
            case "key" when Saves(c.Keys, Native.ProcessName(Native.GetForegroundWindow())): if (!Ui.Invoke(Native.GetForegroundWindow(), "FileSave")) Native.Chord([0xA0, 0x7B]); return "";
            case "key": if (c.Count > 1 || Game) Native.Hold(c.Keys, Math.Max(c.Count, 40), Brief); else Native.Chord(c.Keys); return Cut(c.Count > 1);
            case "snake":
                var (p1, p2) = (Point(c.X, c.Y), Point(c.X2, c.Y2));
                return Alone(() => Snake.Play(new Native.RECT { L = p1.X, T = p1.Y, R = p2.X, B = p2.Y }, c.Cols, c.Rows, Brief));
            case "when":
                if (_ran) { _rules.Clear(); _ran = false; }
                if (_rules.Count >= 12) throw new InvalidOperationException("no more than 12 rules");
                var (z1, z2) = (Point(c.X, c.Y), Point(c.X2, c.Y2));
                if (z2.X - z1.X < 4 || z2.Y - z1.Y < 4) throw new InvalidOperationException("the zone is too small");
                _rules.Add(new(new() { L = z1.X, T = z1.Y, R = z2.X, B = z2.Y }, c.Kind, c.Cols, c.Color, c.Button, c.Keys.FirstOrDefault(), c.Rows));
                return "";
            case "react":
                if (_rules.Count == 0) throw new InvalidOperationException("write the rules first, with when");
                foreach (var r in _rules) Judge(r);
                _ran = true;
                if (c.Keys.Count > 0) Judge(_rules[0] with { Act = "key", Key = c.Keys[0] });
                string did = Alone(() => Reflexes.Play(_rules, c.Count * 1000, c.Cols > 0 ? c.Cols * 1000 : c.Keys.Count > 0 ? 1500 : 2500, Brief, c.Keys.FirstOrDefault(), human.Status));
                return Cut(true) is { Length: > 0 } stop ? $"{stop}. {did}" : did;
            case "dash": return Alone(() => DashScreen.Play(c.Text, c.Kind == "play", human.Status, Brief));
            case "turn": Native.Turn(c.X, c.Y, Brief); return Cut(true);
            case "aim": if (!Minecraft.Is(Native.Title(Native.GetForegroundWindow()))) throw new InvalidOperationException("aim knows Minecraft only: use turn"); Minecraft.Aim(c.X, c.Y, Brief); return Cut(true);
            case "craft": return Minecraft.Craft(c.Text, c.Count, Brief);
            case "plan": return "";
            case "scroll":
                var (sx, sy) = t != null ? t.Center : c.HasPoint ? Point(c.X, c.Y) : WindowCenter();
                Native.Wheel(sx, sy, c.Count);
                return "";
            case "open": return Open(c.Text);
            case "url": return Here(c.Text) ? "opened in the browser in front" : Launch(() => Apps.Browse(c.Text), "browser");
            case "focus":
                var w = Native.Windows().FirstOrDefault(v => v.Title.Contains(c.Text, StringComparison.CurrentCultureIgnoreCase));
                if (w.Handle == 0) throw new InvalidOperationException("no window with that title. Open: " + string.Join(" | ", Native.Windows().Where(v => !Blocked.Is(v.Handle)).Take(12).Select(v => v.Title)));
                if (Blocked.Is(w.Handle)) throw new InvalidOperationException("refused: the user blocked this app");
                return Native.Activate(w.Handle) ? "" : throw new InvalidOperationException("Windows kept another window in front");
            case "wait":
                if (Game && c.Text.Length == 0 && c.Count > RestMs)
                {
                    bool again = _dull == c.Raw;
                    string rest = AwaitRest(Small, _beforeMove, c.Count, again, Brief);
                    _beforeMove = null;
                    _dull = rest == Still ? c.Raw : "";
                    if (Cut(true) is { Length: > 0 } cutShort) return cutShort;
                    return rest != Still ? rest : (_lastMove.Length > 0 ? $"nothing on the screen has changed since {_lastMove}: it missed or does nothing there. " : "")
                        + "The game stands still, so it is most likely waiting for you: act, do not wait. Only if someone else really has to move first, write the same wait once more.";
                }
                if (c.Text.Length == 0) { Brief.WaitHandle.WaitOne(c.Count); return Cut(true); }
                for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < 8000 && !Brief.IsCancellationRequested;)
                {
                    if (Read() is var s && (s.Title.Contains(c.Text, StringComparison.CurrentCultureIgnoreCase) || Ui.Find(c.Text) != null)) return "";
                    Brief.WaitHandle.WaitOne(40);
                }
                if (Cut(true) is { Length: > 0 } cut) return cut;
                throw new TimeoutException("the text did not appear within 8 s");
            case "volume" or "song" when Sounds(c) is { } heard: return heard;
            case "volume": int was = Sound.Level; Sound.Level = c.Count; return $"it was {was}";
            case "files": var hits = FileFinder.Search(FileFinder.Of(c.Text, DateTime.Now).Query, 8); return hits.Count == 0 ? "nothing found" : "found:\n" + FileFinder.List(hits);
            case "reveal": string marked = ""; Launch(() => marked = FileFinder.Reveal(c.Count), "the folder"); return marked;
            case "countdown": return Countdown(c.Count);
            case "study":
                if (_launched) { WaitReady(); _launched = false; }
                nint film = Native.GetForegroundWindow();
                if (Blocked.Is(film)) throw new InvalidOperationException("refused: the user blocked this app");
                Studied = Video.Study(film, c.Points.Count == 2 ? c.Points[0] : null, c.Points.Count == 2 ? c.Points[1] : null, human.Status, (x, y) => { Native.Click(x, y); }, Brief);
                return "";
            case "watch": return Watch(c);
            case "draw": human.Draw(Outline(c, t)); return "";
            case "guide": return Guide(c, t);
            case "say": human.Say(c.Text); return "";
            case "remember":
                if (Far) return "not kept: a request from the phone changes nothing in the memory";
                if (Memory.Notice(c.Text, Said()) is { Length: > 0 } why) return "not kept: " + why;
                human.Say(Lang.T("Ricordo: ", "I will remember: ") + c.Text);
                return "";
            case "note": Notes.Add(c.Topic, c.Text); return "";
            default: return "";
        }
    }

    readonly List<Rule> _rules = [];
    bool _ran; // the rules stay for another try; a new `when` after that starts a new set

    /// <summary>Nobody is asked while reflexes run, so what they could hit is checked before.</summary>
    static void Judge(Rule r)
    {
        nint front = Native.GetForegroundWindow();
        var hits = new List<(int X, int Y)>();
        if (r.Act == "click") for (int i = 0; i < 25; i++) hits.Add((r.Zone.L + r.Zone.W * (i % 5 * 2 + 1) / 10, r.Zone.T + r.Zone.H * (i / 5 * 2 + 1) / 10));
        var c = r.Act == "click" ? new Command("click", "") : new Command("key", "") { Keys = [r.Key] };
        if (r.Key is 1 or 2) hits.Add(Native.Cursor());
        var found = hits.Select(p => Probe(() => AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y)))).ToList();
        if (hits.Count == 0) found.Add(Probe(() => AutomationElement.FocusedElement));
        foreach (var e in found)
            if (Gate.Check(c, e, Native.ProcessName(front), Native.Title(front), false) is { Verdict: not Verdict.Allow } no) throw new InvalidOperationException("refused: " + no.Reason);
        if (hits.Count == 0 && FocusIsSecret()) throw new InvalidOperationException("refused: a password field has the focus");
    }

    string Cut(bool timed) => timed && Brief.IsCancellationRequested && !Token.IsCancellationRequested ? _yield ? "cut short: the user took the mouse" : "cut short: the user started to talk" : "";

    (int X, int Y) Point(int x, int y)
    {
        if (_shot == null) throw new InvalidOperationException("take a screenshot with `see` before using X Y");
        if (x < 0 || y < 0 || x >= _shot.Width || y >= _shot.Height) throw new InvalidOperationException($"outside the {_shot.Width}x{_shot.Height} screenshot");
        return _shot.ToScreen(x, y);
    }

    static List<(int X, int Y)> Oval((int X, int Y) a, (int X, int Y) b)
    {
        double cx = (a.X + b.X) / 2.0, cy = (a.Y + b.Y) / 2.0, rx = Math.Abs(b.X - a.X) / 2.0, ry = Math.Abs(b.Y - a.Y) / 2.0;
        int n = Math.Clamp((int)(rx + ry) / 3, 16, 160);
        // A little more than one turn, so that a fill finds no gap.
        return [.. Enumerable.Range(0, n + 2).Select(i => ((int)Math.Round(cx + rx * Math.Cos(i * Math.Tau / n)), (int)Math.Round(cy + ry * Math.Sin(i * Math.Tau / n))))];
    }

    /// <summary>A soft curve through the points (Catmull-Rom). When the last point equals the first, the curve closes without a corner.</summary>
    static List<(int X, int Y)> Curve(List<(int X, int Y)> p)
    {
        if (p.Count < 3) return p;
        bool ring = p[0] == p[^1];
        var q = new List<(int X, int Y)> { p[0] };
        (int X, int Y) At(int i) => i < 0 ? ring ? p[^2] : p[0] : i >= p.Count ? ring ? p[1] : p[^1] : p[i];
        for (int i = 0; i + 1 < p.Count; i++)
        {
            var (a, b, c, d) = (At(i - 1), At(i), At(i + 1), At(i + 2));
            int n = Math.Clamp((int)Math.Sqrt(Math.Pow(c.X - b.X, 2) + Math.Pow(c.Y - b.Y, 2)) / 6, 1, 60);
            for (int k = 1; k <= n; k++)
            {
                double t = (double)k / n;
                double One(double w, double x, double y, double z) => 0.5 * (2 * x + (y - w) * t + (2 * w - 5 * x + 4 * y - z) * t * t + (3 * x - w - 3 * y + z) * t * t * t);
                q.Add(((int)Math.Round(One(a.X, b.X, c.X, d.X)), (int)Math.Round(One(a.Y, b.Y, c.Y, d.Y))));
            }
        }
        return q;
    }

    /// <summary>A drawing in screen pixels. For an element, an arrow comes from the side that has room.</summary>
    Sketch Outline(Command c, Element? t)
    {
        List<(int X, int Y)> p = [];
        if (t != null)
        {
            var b = t.Box;
            var m = Native.MonitorAt(t.Center.X, t.Center.Y);
            if (t.Center.X < m.L || t.Center.X >= m.R || t.Center.Y < m.T || t.Center.Y >= m.B) throw new InvalidOperationException("the element is off the screen: scroll to it first");
            bool below = b.B + 170 < m.B;
            int side = t.Center.X + 160 < m.R ? 90 : -90;
            p = c.Kind switch
            {
                "arrow" => [(t.Center.X + side, below ? b.B + 100 : b.T - 100), (t.Center.X, below ? b.B + 4 : b.T - 4)],
                "text" => [(b.L, b.B + 6)],
                _ => [(b.L, b.T), (b.R, b.B)],
            };
        }
        else for (int i = 0; i + 1 < c.Points.Count; i += 2) p.Add(Point(c.Points[i], c.Points[i + 1]));
        return new(c.Kind, p, c.Text, c.Color);
    }

    const int IdleMs = 900;
    string _idle = "";

    /// <summary>Hold keys and watch the game: a move without any effect is given up early instead of wasting its whole time. False when nothing moved.</summary>
    bool HoldWatched(Command c)
    {
        // Real pixels: in a scaled picture a thin moving line disappears, and a walk over an empty field would look like standing still.
        var area = Native.FrontInside();
        int w = area.W, h = area.H;
        byte[] before = Screen.Grab(area, w, h, smooth: false);
        using var give = CancellationTokenSource.CreateLinkedTokenSource(Brief);
        var hold = Task.Run(() => Native.Hold(c.Keys, c.Count, give.Token));
        bool moved = false;
        for (var sw = Stopwatch.StartNew(); !moved && sw.ElapsedMilliseconds < IdleMs && !hold.IsCompleted; hold.Wait(60)) moved = Moved(before, Screen.Grab(area, w, h, smooth: false));
        if (!moved && !Brief.IsCancellationRequested) give.Cancel();
        hold.Wait();
        return moved || Brief.IsCancellationRequested;
    }

    public const int RestMs = 1200;
    public const string Still = "still";
    byte[]? _beforeMove;
    string _lastMove = "", _dull = "";

    /// <summary>A small picture of the front window, averaged so that film grain and tiny flicker vanish.</summary>
    static byte[] Small() => Screen.Grab(Native.FrontInside(), 320, 180, smooth: true);

    /// <summary>
    /// Waits in a game for as long as something moves, at most maxMs: nobody can know beforehand how long an animation or the other player takes.
    /// Returns Still when nothing has moved at all since the last action; a patient wait (asked for once more) then goes on until something does.
    /// </summary>
    public static string AwaitRest(Func<byte[]> look, byte[]? before, int maxMs, bool patient, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        byte[] last = look();
        bool moved = before != null && Stirred(before, last);
        double since = 0;
        while (sw.ElapsedMilliseconds < maxMs && !ct.WaitHandle.WaitOne(80))
        {
            byte[] now = look();
            double t = sw.Elapsed.TotalMilliseconds;
            // Always against the picture of the last change, so that slow movement adds up.
            if (Stirred(last, now)) { (moved, since, last) = (true, t, now); continue; }
            if (t - since < RestMs) continue;
            if (moved) return $"the picture came to rest after {since / 1000:0.0} s, so the wait ended there";
            if (!patient) return Still;
        }
        return moved || patient || ct.IsCancellationRequested ? "" : Still;
    }

    /// <summary>More than one point in 700 has clearly changed. A still game stays below that, a moving hand or chess piece is above.</summary>
    static bool Stirred(byte[] a, byte[] b)
    {
        int n = 0, need = a.Length / 4 / 700;
        for (int i = 0; i + 3 < a.Length; i += 4) if (Math.Abs(a[i] + a[i + 1] + a[i + 2] - b[i] - b[i + 1] - b[i + 2]) > 72 && ++n > need) return true;
        return false;
    }

    public static bool Moved(byte[] a, byte[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i++) if ((i & 3) != 3 && Math.Abs(a[i] - b[i]) > 8 && ++n > 30) return true;
        return false;
    }

    /// <summary>
    /// Read a typed text back. A key of the user, or an app that swallows input, can spoil it unseen. Empty when it is right or cannot be read.
    /// This also waits until the app has taken the last key: a button pressed at once can overtake it, because that does not go through the keyboard.
    /// </summary>
    static string Misread(string text, bool whole = false)
    {
        static string Flat(string s) => string.Concat(s.Where(ch => !char.IsWhiteSpace(ch)));
        string want = Flat(text), have = "";
        if (want.Length == 0) return "";
        for (int i = 0; i < 6; i++)
        {
            if (Proof.Field(text.Length) is not { } field) return Unread;
            if (!whole && Proof.Holds(field, text)) return "";
            have = Flat(field);
            if (whole && have == want) return "";
            Thread.Sleep(i == 0 ? 10 : 50); // the app may still be working through the keys
        }
        if (whole && have.Length > 0) return $"the field now shows \"{(have.Length > 60 ? have[..60] + "…" : have)}\"";
        if (want.Length >= 4 && have.Length > 0 && have.Length < want.Length && Part(have, want)) return Holes;
        // Fields that show something quite different (formatting, completion) are not typing errors.
        if (have.Length < want.Length / 2 || want.Length < 8) return Unread;
        int at = 0; while (at < have.Length && at < want.Length && have[at] == want[at]) at++;
        return at == 0 ? Unread : $"check the field: from character {at + 1} on (spaces not counted) it does not hold what you typed";
    }

    const string Holes = "holes";
    /// <summary>Nobody can tell whether the text arrived. No error, but Claude has to look before it says done.</summary>
    const string Unread = "unread";

    /// <summary>What Claude has not seen yet and must not call done.</summary>
    readonly List<string> _doubts = [];
    nint _frontBefore; string _verbBefore = "";

    string Doubtful(string what) { lock (_doubts) if (_doubts.Count < 6) _doubts.Add(what); return what; }

    /// <summary>Claude is about to see the screen as it is now: older doubts are over.</summary>
    public void Seen() { lock (_doubts) _doubts.Clear(); (_frontBefore, _verbBefore) = (0, ""); }

    /// <summary>Why "done" may be wrong, or "" when nothing speaks against it.</summary>
    public string Doubt()
    {
        nint now = Native.GetForegroundWindow();
        string late = !Blocked.Is(now) && Proof.Intruder(_frontBefore, now, Native.GetWindow(now, 4), Native.ProcessName(now) == Native.ProcessName(_frontBefore), Native.IsWindowVisible(_frontBefore) && !Native.IsIconic(_frontBefore))
            ? $"The window \"{Native.Title(now)}\" has come to the front. " : "";
        lock (_doubts) return late + string.Concat(_doubts.Select(d => d + ". "));
    }
    /// <summary>All of `have` stands in `want` in the same order, beginning with the same letter: the rest got lost.</summary>
    internal static bool Part(string have, string want)
    {
        if (have[0] != want[0]) return false;
        int at = 0;
        foreach (char ch in want) if (at < have.Length && have[at] == ch) at++;
        return at == have.Length;
    }

    /// <summary>In File Explorer: this may go to another folder.</summary>
    /// <summary>Page up and down, home, end and the space bar move a page, also together with ctrl.</summary>
    internal static bool Scrolls(IReadOnlyList<ushort> keys) => keys.Count > 0 && keys[^1] is (>= 0x21 and <= 0x24) or 0x20;
    static bool Moves(Command c) => c.Verb == "key" ? c.Keys is [0x0D] or [0x12 or 0xA4, >= 0x25 and <= 0x28] : c.Verb == "press" || c.Verb == "click" && c.Count == 2;
    Snapshot? _pasted; // the list before a paste
    bool _entered;
    bool _opening; // the last keys may have opened a tab, a dialog or a menu
    /// <summary>Shortcuts after which something new gets the letters. Not those that work inside the text.</summary>
    internal static bool Opens(IReadOnlyList<ushort> keys) => keys.Count > 1 && keys.Any(k => k is 0x11 or 0xA2 or 0xA3 or 0x12 or 0xA4 or 0x5B or 0x5C) && keys[^1] is not ('A' or 'C' or 'V' or 'X' or 'Z' or 'Y' or (>= 0x21 and <= 0x28) or 0x08 or 0x2E)
        || keys.Count == 1 && keys[0] is 0x5B or 0x5C or >= 0x70 and <= 0x7B;

    static (int, int) WindowCenter()
    {
        Native.GetWindowRect(Native.GetForegroundWindow(), out var r);
        return ((r.L + r.R) / 2, (r.T + r.B) / 2);
    }

    /// <summary>Show where the next action goes. With a slower mouse the pointer travels there, so the person can follow and step in.</summary>
    void Aim(int x, int y)
    {
        int ms = Game ? 0 : Settings.Mouse switch { Pace.Medium => 250, Pace.Slow => 650, _ => 0 };
        if (ms > 0)
        {
            var hands = Hands;
            Native.Glide(x, y, ms, hands);
            if (hands.IsCancellationRequested) throw new InvalidOperationException("not done: the user took the mouse on the way there");
        }
        human.Pointer(x, y);
    }

    /// <summary>The players that watch the screen themselves get it for themselves: a second watcher would cost them milliseconds.</summary>
    string Alone(Func<string> play)
    {
        Rest();
        try { return play(); }
        finally { if (Game) _eye ??= new Eye(); }
    }

    /// <summary>How long one `watch` may take, in seconds. Inside Claude a call that lasts too long is given up by the caller.</summary>
    public int Patience { get; set; } = 14400;

    /// <summary>Look at the front window eight times a second until something in it changes. The user may go on working meanwhile.</summary>
    /// <summary>Does the picture change from each look to the next, for most of a second?</summary>
    bool Restless()
    {
        var was = Small();
        for (int i = 0; i < 4; i++)
        {
            if (Brief.WaitHandle.WaitOne(200)) return false;
            var now = Small();
            if (!Stirred(was, now)) return false;
            was = now;
        }
        return true;
    }

    /// <summary>Big numbers in the middle of the screen. The user may go on working meanwhile: only Esc or a new request ends it.</summary>
    string Countdown(int seconds)
    {
        void Show(string number)
        {
            var m = Native.MonitorOf(Native.GetForegroundWindow());
            // A long wait must not cover the middle of the screen: only its last ten seconds are large.
            bool large = number.Length < 3 && int.TryParse(number, out int n) && (n <= 10 || seconds <= 30);
            human.Draw(large || number.Length == 0 ? new("count", [(m.L + m.W / 2, m.T + m.H / 2)], number, "") : new("count", [(m.L + m.W - 110, m.T + 90)], number, "small"));
        }
        var sw = Stopwatch.StartNew();
        try
        {
            for (int shown = -1; sw.ElapsedMilliseconds < seconds * 1000L; Token.WaitHandle.WaitOne(20))
            {
                if (Token.IsCancellationRequested) return "stopped";
                if (_talk) return "cut short: the user started to talk";
                int left = seconds - (int)(sw.ElapsedMilliseconds / 1000);
                if (left == shown) continue;
                shown = left;
                Show(left < 60 ? $"{left}" : $"{left / 60}:{left % 60:00}");
            }
            return "";
        }
        finally { Show(""); }
    }

    string Watch(Command c)
    {
        if (_launched) { WaitReady(); _launched = false; }
        nint window = Native.GetForegroundWindow();
        if (window == 0 || Blocked.Is(window)) throw new InvalidOperationException("refused: the user blocked this app");
        string title = Native.Title(window);
        // What moves all the time is soon taken for scenery, and Claude would sleep through the game.
        if (Game && c.Points.Count == 0 && Restless()) throw new InvalidOperationException("this game never stands still, and watch would tell you nothing: write see, then your next move");
        int most = Math.Min(c.Count, Patience);
        var sw = Stopwatch.StartNew();
        Lookout? eye = null;
        Native.RECT at = default;
        for (; sw.ElapsedMilliseconds < most * 1000L && !Brief.IsCancellationRequested; Brief.WaitHandle.WaitOne(125))
        {
            if (!Native.Exists(window)) return $"the window was closed after {sw.ElapsedMilliseconds / 1000} s";
            Native.GetWindowRect(window, out var r);
            var m = Native.MonitorOf(window);
            r = new() { L = Math.Max(r.L, m.L), T = Math.Max(r.T, m.T), R = Math.Min(r.R, m.R), B = Math.Min(r.B, m.B) };
            if (c.Points.Count == 4)
            {
                var ((x1, y1), (x2, y2)) = (Point(c.Points[0], c.Points[1]), Point(c.Points[2], c.Points[3]));
                r = new() { L = Math.Max(r.L, x1), T = Math.Max(r.T, y1), R = Math.Min(r.R, x2), B = Math.Min(r.B, y2) };
            }
            // Something else lies over it, or it is minimized: nothing to see right now.
            if (r.W < 16 || r.H < 16 || new[] { (0.5, 0.5), (0.15, 0.15), (0.85, 0.15), (0.15, 0.85), (0.85, 0.85) }.Any(p => Native.WindowAt(r.L + (int)(r.W * p.Item1), r.T + (int)(r.H * p.Item2)) != window)) continue;
            int w = Math.Max(8, r.W / 2), h = Math.Max(8, r.H / 2);
            if (eye == null || (r.L, r.T, r.R, r.B) != (at.L, at.T, at.R, at.B)) (eye, at) = (new Lookout(w, h), r); // moved or resized: begin again
            if (eye.See(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(Screen.Grab(r, w, h, smooth: true)).ToArray(), sw.Elapsed.TotalMilliseconds))
                return $"something changed after {sw.ElapsedMilliseconds / 1000} s, {eye.Where()} of \"{title}\"" + (Native.GetForegroundWindow() != window ? ". Another window is in front now: the user is working there. If you need this one, focus it" : "");
        }
        if (Cut(true) is { Length: > 0 } cut) return cut;
        return $"nothing changed in {most} s" + (most < c.Count ? ". That is the most one call may take: watch again to go on" : "");
    }

    /// <summary>Teaching: mark the next thing, then wait until the person has done it. Nothing here touches mouse or keyboard.</summary>
    string Guide(Command c, Element? t)
    {
        nint window = Native.GetForegroundWindow();
        if (Blocked.Is(window)) throw new InvalidOperationException("refused: the user blocked this app");
        List<(int X, int Y)> Corners(Native.RECT b) => [(b.L, b.T), (b.R, b.B)];
        Native.RECT? box = t?.Box;
        if (c.HasPoint) { var ((x1, y1), (x2, y2)) = (Point(c.Points[0], c.Points[1]), Point(c.Points[2], c.Points[3])); box = new() { L = x1, T = y1, R = x2, B = y2 }; }
        void Mark()
        {
            human.Draw(new("clear", [], "", ""));
            if (box is { } b) human.Draw(new("box", Corners(b), c.Text, "") { Pinned = true });
            else { var m = Native.MonitorOf(window); human.Draw(new("text", [(m.L + m.W / 3, m.T + m.H / 5)], c.Text, "") { Pinned = true }); }
        }
        bool field = t?.Role is "edit" or "document";
        int most = Math.Min(300, Patience);
        long typed = 0, due = 0, looked = 0, away = 0;
        bool held = false;
        for (int k = 1; k < 255; k++) Native.Struck(k); // forget what was pressed before
        Mark();
        try
        {
            for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < most * 1000L; Brief.WaitHandle.WaitOne(25))
            {
                if (Cut(true) is { Length: > 0 } cut) return cut;
                if (Token.IsCancellationRequested) return "stopped";
                long now = sw.ElapsedMilliseconds;
                bool struck = Native.Struck(1) | Native.Struck(2), down = Native.Down(1) || Native.Down(2);
                held |= struck || down;
                if (held && !down)
                {
                    held = false;
                    var (x, y) = Native.Cursor();
                    if (Native.Mine(Native.WindowAt(x, y))) continue; // the island
                    bool there = box is not { } b || x >= b.L - 14 && x < b.R + 14 && y >= b.T - 14 && y < b.B + 14;
                    if (there && field) due = now + 4000; // now they type
                    else return Then(there ? "the user clicked it" : $"the user clicked somewhere else{(Probe(() => AutomationElement.FromPoint(new System.Windows.Point(x, y)))?.Name is { Length: > 0 } n ? $": \"{(n.Length > 60 ? n[..60] : n)}\"" : "")}");
                }
                for (int k = 8; k < 255; k++)
                    if (Native.Struck(k) && k is not (0x10 or 0x11 or 0x12 or 0x14 or 0x1B or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5))) (typed, due) = (now, now + (k is 0x0D or 0x09 ? 300 : 1500));
                if (due > 0 && now >= due) return Then(typed > 0 ? "the user used the keyboard" : "the user clicked into it, but typed nothing yet");
                if (now - looked < 200) continue;
                looked = now;
                nint front = Native.GetForegroundWindow();
                if (front != window && front != 0 && !Native.Mine(front))
                {
                    if (away == 0) away = now; else if (now - away > 700 && typed == 0) return Then("another window came to the front");
                }
                else away = 0;
                if (t == null) continue;
                Native.RECT at;
                try { var r = t.Node.Current.BoundingRectangle; at = r.IsEmpty ? default : new() { L = (int)r.Left, T = (int)r.Top, R = (int)r.Right, B = (int)r.Bottom }; }
                catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { at = default; }
                if (at.W <= 0) { if (typed == 0 && due == 0) return Then("the marked element is gone"); }
                else if (box is { } was && (at.L, at.T, at.R, at.B) != (was.L, was.T, was.R, was.B)) { box = at; Mark(); }
            }
            return $"the user has done nothing for {most} s" + (Patience < 300 ? ": ask them, or guide again" : "");
        }
        finally { human.Draw(new("clear", [], "", "")); }

        string Then(string what)
        {
            // Give the app a moment to react to what the person did.
            _watch.Mark(Native.FrontArea());
            _watch.Settle(Token, reactMs: 450, quietMs: 120, maxMs: 1800, area: Native.FrontArea);
            return what;
        }
    }

    /// <summary>On the ribbon of Word, Excel and the like, and in view.</summary>
    static bool Office(Element t)
    {
        try { return t.Enabled && t.Node.Current.ClassName.StartsWith("NetUI", StringComparison.Ordinal) && !t.Node.Current.IsOffscreen; }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return false; }
    }

    string Press(Element t)
    {
        Aim(t.Center.X, t.Center.Y);
        // In Office a button pressed without the mouse keeps the keyboard, and what is typed next gets lost: click there like a person.
        if (t.Role is "button" or "splitbutton" or "listitem" && Office(t) && Native.WindowAt(t.Center.X, t.Center.Y) == Native.GetForegroundWindow())
        {
            Native.Click(t.Center.X, t.Center.Y);
            return "";
        }
        // Patterns act without moving the user's mouse. A handler that opens a dialog can block, so do not wait for it.
        var work = Task.Run(() =>
        {
            if (t.Node.TryGetCurrentPattern(InvokePattern.Pattern, out var p)) { ((InvokePattern)p).Invoke(); return true; }
            if (t.Node.TryGetCurrentPattern(TogglePattern.Pattern, out p)) { ((TogglePattern)p).Toggle(); return true; }
            if (t.Node.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p))
            {
                var e = (ExpandCollapsePattern)p;
                if (e.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) e.Expand(); else e.Collapse();
                return true;
            }
            if (t.Node.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) { ((SelectionItemPattern)p).Select(); return true; }
            return false;
        });
        try { if (!work.Wait(400) || work.Result) return ""; }
        catch (AggregateException) { /* the pattern failed: a real click still works */ }
        Native.Click(t.Center.X, t.Center.Y);
        return "clicked";
    }

    static void FocusOn(Element t)
    {
        try { t.Node.SetFocus(); }
        catch (Exception e) when (e is InvalidOperationException or ElementNotAvailableException) { }
        bool has = false;
        try { has = t.Node.Current.HasKeyboardFocus; } catch (ElementNotAvailableException) { }
        if (has && !Elsewhere(t)) return;
        for (int tries = 0; tries < 2; tries++)
        {
            Native.Click(t.Center.X, t.Center.Y);
            Thread.Sleep(15);
            for (int i = 0; i < 12; i++) { if (!Elsewhere(t)) return; Thread.Sleep(25); }
        }
        // In a spreadsheet the letters would land in some cell.
        throw new InvalidOperationException("this field did not take the keyboard, so nothing was typed");
    }

    /// <summary>Is another field, far from this one, certain to get what is typed now? Programs that do not say are given the benefit of the doubt.</summary>
    static bool Elsewhere(Element t)
    {
        var look = Task.Run(() =>
        {
            try
            {
                if (AutomationElement.FocusedElement is not { } f || f.Current.ControlType is var k && k != ControlType.Edit && k != ControlType.DataItem && k != ControlType.Document) return false;
                var r = f.Current.BoundingRectangle;
                return !r.IsEmpty && (r.Right < t.Box.L || r.Left > t.Box.R || r.Bottom < t.Box.T || r.Top > t.Box.B);
            }
            catch (Exception e) when (e is InvalidOperationException or ElementNotAvailableException or System.Runtime.InteropServices.COMException or TimeoutException) { return false; }
        });
        return look.Wait(300) && look.Result;
    }

    string Set(Element t, string text)
    {
        Aim(t.Center.X, t.Center.Y);
        // Web pages listen for key events, so setting the value behind their back can be ignored: type there instead.
        // A number field of a web page without limits says it goes from 0 to 0: it takes its value from the keyboard as well.
        if (!(t.Role == "spinner" && Native.IsBrowser(Ui.Last?.Process ?? "")) && t.Node.TryGetCurrentPattern(RangeValuePattern.Pattern, out var slide) && slide is RangeValuePattern { Current: { IsReadOnly: false } } range && range.Current.Maximum > range.Current.Minimum
            && double.TryParse(text.Trim().TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture, out double wanted))
        {
            range.SetValue(Math.Clamp(wanted, range.Current.Minimum, range.Current.Maximum));
            return $"now {range.Current.Value:0.##} of {range.Current.Minimum:0.##} to {range.Current.Maximum:0.##}";
        }
        string framework = "";
        try { framework = t.Node.Current.FrameworkId ?? ""; } catch (ElementNotAvailableException) { }
        if (framework is not ("Chrome" or "Gecko") && t.Node.TryGetCurrentPattern(ValuePattern.Pattern, out var p) && !((ValuePattern)p).Current.IsReadOnly)
        {
            ((ValuePattern)p).SetValue(text);
            if (((ValuePattern)p).Current.Value.ReplaceLineEndings("\n") == text.ReplaceLineEndings("\n")) return "";
        }
        FocusOn(t);
        Native.Chord([0xA2, 'A']);
        if (text.Length == 0) Native.Chord([0x2E]); else Native.Type(text);
        string note = Misread(text, whole: true);
        if (note == Unread) Doubtful("It cannot be told whether the typed text arrived");
        return note is "" or Unread ? "typed" : Doubtful(note);
    }

    string Open(string name)
    {
        // A folder by its path. Only folders: a program or a document has to be found on the screen, where the safety rules see it.
        if (System.IO.Path.IsPathFullyQualified(name) && !name.StartsWith(@"\\") && !name.Contains('"') && System.IO.Directory.Exists(name))
            return Launch(() => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { System.IO.Path.GetFullPath(name) } })?.Dispose(), "the folder");
        // A page of Windows Settings by its name. It only shows the page.
        if (System.Text.RegularExpressions.Regex.IsMatch(name, "^ms-settings:[a-z-]{0,60}$")) return Launch(() => Process.Start(new ProcessStartInfo(name) { UseShellExecute = true })?.Dispose(), "Settings", "SystemSettings");
        // Desktop, Downloads and the like, by the names Windows gives them.
        if (Place(name) is { } place) return Launch(() => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { place } })?.Dispose(), "the folder");
        var app = Apps.Match(name) ?? throw new InvalidOperationException($"no installed app called \"{name}\"");
        return Launch(() => Apps.Launch(app.Id), app.Name);
    }

    /// <summary>
    /// The browser in front is the one in use, also when Windows would send the page to another one: open it there, in a new tab.
    /// False when the new tab did not come, for example because a dialog is open.
    /// </summary>
    bool Here(string url)
    {
        nint front = Native.GetForegroundWindow();
        string app = Native.ProcessName(front), title = Native.Title(front);
        if (!Native.IsBrowser(app) || app.Equals(Native.DefaultBrowser, StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return false;
        Native.Chord([0xA2, 'T']);
        for (var sw = Stopwatch.StartNew(); Native.Title(front) == title; Thread.Sleep(10)) if (sw.ElapsedMilliseconds > 1000 || Token.IsCancellationRequested) return false;
        Thread.Sleep(120); // the address field takes the keys a moment after the tab is there
        if (Native.GetForegroundWindow() != front) return false;
        Native.Type(u.AbsoluteUri, Token);
        Native.Chord([0x2E]); // the browser completes addresses from memory: without this it could go to a longer one
        string blank = Native.Title(front);
        Native.Chord([0x0D]);
        for (var sw = Stopwatch.StartNew(); Native.Title(front) == blank && sw.ElapsedMilliseconds < 5000 && !Token.IsCancellationRequested; Thread.Sleep(10)) { }
        return true;
    }

    /// <summary>One of the user's own folders by its name, as Explorer takes it. Only these: "shell:" also starts programs.</summary>
    internal static string? Place(string name) => name.Trim().ToLowerInvariant().Replace("shell:", "") switch
    {
        "desktop" or "il desktop" => "shell:Desktop", "downloads" or "download" => "shell:Downloads", "documents" or "documenti" or "personal" => "shell:Personal", "pictures" or "immagini" or "my pictures" => "shell:My Pictures",
        "music" or "musica" or "my music" => "shell:My Music", "videos" or "video" or "my video" => "shell:My Video", "recycle bin" or "cestino" or "recyclebinfolder" => "shell:RecycleBinFolder",
        "this pc" or "questo pc" or "mycomputerfolder" => "shell:MyComputerFolder", _ => null,
    };

    /// <summary>Does this window belong to the app of that name? "Spotify" shows a song in its title, the calculator runs in a frame of Windows.</summary>
    internal static bool Named(string app, string title, string process) => title.Contains(app, StringComparison.CurrentCultureIgnoreCase)
        || process.Length > 2 && app.Replace(" ", "").Contains(process, StringComparison.OrdinalIgnoreCase);

    /// <summary>The window of an app that was just started but stays behind: a new one, or else one with exactly its name.</summary>
    static nint Behind(string what, nint front, HashSet<nint> known, string hosted = "")
    {
        var all = Native.Windows().Where(w => w.Handle != front && !Blocked.Is(w.Handle)).ToList();
        var found = all.FirstOrDefault(w => !known.Contains(w.Handle));
        return found.Handle != 0 ? found.Handle : all.FirstOrDefault(w => hosted.Length > 0 ? Native.Hosted(w.Handle) == hosted : w.Title.Equals(what, StringComparison.CurrentCultureIgnoreCase)).Handle;
    }

    /// <summary>Launch and return as soon as a new window is in front. `hosted`: the program inside the window, where its title depends on the language.</summary>
    string Launch(Action start, string what, string hosted = "")
    {
        nint before = Native.GetForegroundWindow();
        string title = Native.Title(before);
        nint bare = 0; long since = 0;
        var known = Native.Windows().Select(w => w.Handle).ToHashSet();
        int raised = 0;
        start();
        for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < 8000 && !Token.IsCancellationRequested; Thread.Sleep(10))
        {
            nint now = Native.GetForegroundWindow();
            if (now == 0) continue;
            // Now and then Windows opens the new window behind the others: bring it to the front, once.
            // It can refuse, and the app may have had a window already: try a few times, also with a window that carries its name.
            if (raised < 4 && now == before && sw.ElapsedMilliseconds > 1200 + raised * 700 && Behind(what, before, known, hosted) is not 0 and var behind)
            {
                raised++;
                if (Native.Activate(behind)) return $"{what} is in front";
                continue;
            }
            // Settings that are open already only change their page.
            if (now == before && hosted.Length > 0 && sw.ElapsedMilliseconds > 500 && Native.Hosted(now) == hosted) return $"{what} is in front";
            if (now == before && sw.ElapsedMilliseconds > 2000 && Named(what, title, Native.ProcessName(now))) return $"{what} was in front already";
            // The same page again in a browser that is already in front changes nothing to wait for.
            if (now == before && Native.Title(now) == title) { if (sw.ElapsedMilliseconds > 1500 && what == "browser" && Native.ProcessName(now).Equals(Native.DefaultBrowser, StringComparison.OrdinalIgnoreCase)) return "the page in front has not changed: it is the same page, or it has not loaded yet"; continue; }
            if (Native.Class(now) is "Shell_TrayWnd" or "ForegroundStaging") continue;
            if (Native.Title(now).Length > 0) return $"{what} is in front";
            // Some windows never get a title, such as a browser asking which profile to use.
            if (now != bare) (bare, since) = (now, sw.ElapsedMilliseconds);
            else if (sw.ElapsedMilliseconds - since > (what == "browser" || Native.IsBrowser(Native.ProcessName(now)) ? 600 : 4000)) return "a window without a title is in front";
        }
        if (Token.IsCancellationRequested) return "stopped";
        // Chrome had crashed and did not come back: the address meant for it was typed into a note that stood in front.
        throw new InvalidOperationException($"no window of {what} came to the front within 8 seconds: it may still be starting, or was in front already. Look before you type");
    }

    /// <summary>Run several lines, then report results and the new state in one answer: one model round trip instead of many.</summary>
    public (string Text, Shot? Shot) Batch(IEnumerable<string> lines, bool wantShot)
    {
        // Esc pressed while Claude was thinking between two calls counts too, or the next call would undo the stop.
        if (Token.IsCancellationRequested && _batchEnd != 0 && _stoppedAt - _batchEnd is >= 0 and < 15000)
        {
            string why = StopReason ?? "stopped";
            Reset();
            _batchEnd = 0;
            return ($"Nothing ran: {why}. Ask the user before going on.", null);
        }
        Reset();
        var sb = new StringBuilder();
        var sw = Stopwatch.StartNew();
        bool acted = false;
        foreach (string raw in lines)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var c = Parser.Parse(raw, out string error);
            if (c == null) { sb.Append("rejected: ").Append(raw.Trim()).Append(" (").Append(error).Append("); the rest was skipped\n"); break; }
            if (c.Verb is "see" or "look") { wantShot |= c.Verb == "see"; continue; }
            // A later line may name an element that an earlier one created.
            if (acted && c.Id is int id && (Ui.Find(id) == null || Native.GetForegroundWindow() != Ui.Last?.Window)) { Settle(); Read(); }
            var r = Run(c);
            acted |= c.Mutates && r.Ok;
            sb.Append(r.Ok ? "ok  " : "ERR ").Append(c.Raw.Length > 80 ? c.Raw[..80] + "…" : c.Raw);
            if (r.Note.Length > 0) sb.Append("  (").Append(r.Note).Append(')');
            sb.Append('\n');
            if (!r.Ok) { sb.Append("the rest was skipped\n"); break; }
        }
        double act = sw.Elapsed.TotalMilliseconds, settle = acted ? Settle() : 0;
        var s = Read();
        sb.Append(Ui.Describe(s, full: false));
        Shot? shot = wantShot ? Screenshot() : null;
        if (Studied is { } film) { sb.Append('\n').Append(film.Text); shot = new Shot(film.Jpeg, 0, 0, default); Studied = null; }
        sb.Append($"[act {act:0} ms, settle {settle:0} ms, read {s.Ms:0} ms]");
        _batchEnd = Environment.TickCount64;
        return (sb.ToString(), shot);
    }

    static readonly string LogPath = System.IO.Path.Combine(AppContext.BaseDirectory, "logs", $"{DateTime.Now:yyyy-MM-dd}.jsonl");
    static readonly object LogLock = new();

    /// <summary>Audit trail: which action ran and when. Typed text is reduced to its length.</summary>
    static void Log(Command c, bool ok, double ms)
    {
        try
        {
            string what = c.Verb is "type" or "set" ? $"{c.Verb} {(c.Id is int i ? "#" + i + " " : "")}<{c.Text.Length} chars>" : c.Raw;
            string line = JsonSerializer.Serialize(new { t = DateTimeOffset.Now, what, ok, ms = Math.Round(ms, 1) });
            lock (LogLock)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LogPath)!);
                System.IO.File.AppendAllText(LogPath, line + "\n");
            }
        }
        catch (System.IO.IOException) { }
    }
}
