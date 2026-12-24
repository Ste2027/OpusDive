using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace OpusDive;

/// <summary>
/// "Watch how I play": the user plays, and Claude works out the controls, the goal and the tactics. What teaches most is the screen a moment before each key:
/// it shows what the person reacted to. Pictures stay in memory, a few go to Claude once, none are kept.
/// </summary>
sealed partial class Spectator
{
    [GeneratedRegex(@"^(ora |adesso |now )?((guarda(mi)?|osserva(mi)?) (bene )?(come (gioco|si gioca)|mentre gioco|giocare)|(impara|studia|capisci) (le regole|il gioco|a giocare)( del gioco)? (guardando(mi)?|mentre gioco)( giocare)?|(watch|observe) (me play(ing)?|how i play)|learn (the rules|the game|to play) (by watching|while i play).*)\b.{0,60}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AskWords();
    public static bool Asks(string request) => AskWords().IsMatch(request.Trim().TrimEnd('.', '!', '?', ' '));

    public static volatile Spectator? Now;

    /// <summary>What the person did: a key, or a click at a place given in thousandths of the window.</summary>
    public readonly record struct Move(string Name, int X, int Y, long At, long Held);
    public sealed record Moment(Move Move, uint[] Px);

    public const int W = 512, H = 288; // of one picture
    const int Every = 60, Before = 150, Kept = 14; // ms between pictures; how long before the key to look; moments kept per key

    readonly BlockingCollection<(ushort Vk, char Click, int X, int Y, long At, nint Window)> _in = new(500);
    readonly HashSet<ushort> _down = [];
    volatile bool _over;
    int _quietAfter;
    readonly Queue<(long At, uint[] Px)> _film = new();
    public Dictionary<string, List<Moment>> Moments { get; } = [];
    public List<Move> Moves { get; } = [];
    public List<uint[]> Quiet { get; } = [];
    public nint Window { get; private set; }
    public string Title { get; private set; } = "";

    // From the hooks, which must not wait. A key held down comes again and again: only the first one is a move.
    public void Key(uint vk)
    {
        if (vk == 0x78 && Observe.Simulated) { _over = true; return; } // the player of the tests is done
        if (vk is 0x1B or 0x0D or 0x5B or 0x5C or 0xE7 or 0xE8 or (>= 0x70 and <= 0x7B) or > 255 || Native.Down(0x11) || Native.Down(0x12)) return;
        lock (_down) if (!_down.Add((ushort)vk)) return;
        _in.TryAdd(((ushort)vk, ' ', 0, 0, Environment.TickCount64, Native.GetForegroundWindow()));
    }
    public void Mouse(char kind, int x, int y) { if (kind is 'l' or 'r') _in.TryAdd((0, kind, x, y, Environment.TickCount64, Native.WindowAt(x, y))); }

    static bool Off(nint w)
    {
        if (w == 0 || Blocked.Is(w)) return true;
        Native.GetWindowThreadProcessId(w, out uint pid);
        return pid == Environment.ProcessId;
    }

    /// <summary>Writing is not playing: letters that go into a text field are not looked at.</summary>
    static bool Writing()
    {
        var look = Task.Run(() =>
        {
            try { var e = AutomationElement.FocusedElement; return e != null && (e.Current.IsPassword || e.Current.ControlType == ControlType.Edit && e.TryGetCurrentPattern(ValuePattern.Pattern, out var v) && !((ValuePattern)v).Current.IsReadOnly); }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or COMException or ArgumentException) { return false; }
        });
        return !look.Wait(300) || look.Result;
    }

    public void Run(Func<string?> hear, Action<string> status, CancellationToken stop)
    {
        Now = this;
        try
        {
            string shown = "";
            long next = 0, checkedAt = 0;
            bool writing = false;
            var held = new List<(ushort Vk, int Index)>();
            for (var sw = Stopwatch.StartNew(); sw.Elapsed < TimeSpan.FromMinutes(10) && !_over && !stop.IsCancellationRequested;)
            {
                if (hear() is { } said && Observe.Over(said)) break;
                long now = Environment.TickCount64;
                nint front = Native.GetForegroundWindow();
                if (now - checkedAt > 500) { writing = Writing(); checkedAt = now; }
                if (now >= next && !Off(front) && (Window == 0 || front == Window))
                {
                    next = now + Every;
                    Film(now, MemoryMarshal.Cast<byte, uint>(Screen.Grab(Native.Inside(front), W, H, smooth: true)).ToArray());
                }
                foreach (var h in held.ToArray())
                    if (!Native.Down(h.Vk) && !Observe.Simulated || now - Moves[h.Index].At > 3000)
                    {
                        Moves[h.Index] = Moves[h.Index] with { Held = now - Moves[h.Index].At };
                        held.Remove(h);
                        lock (_down) _down.Remove(h.Vk);
                    }
                if (_in.TryTake(out var d, 10))
                {
                    if (Off(d.Window) || writing || Window != 0 && d.Window != Window) { lock (_down) _down.Remove(d.Vk); }
                    else
                    {
                        if (Window == 0) (Window, Title) = (d.Window, Native.Title(d.Window));
                        var b = Native.Inside(d.Window);
                        var move = d.Vk != 0 ? new Move(Parser.NameOf(d.Vk), 0, 0, d.At, 0) : new Move(d.Click == 'l' ? "click" : "right click", (d.X - b.L) * 1000 / Math.Max(1, b.W), (d.Y - b.T) * 1000 / Math.Max(1, b.H), d.At, 0);
                        Take(move);
                        if (d.Vk != 0) held.Add((d.Vk, Moves.Count - 1));
                    }
                }
                string text = Lang.T($"Ti guardo giocare: {Moves.Count} mosse. Di' «fatto» o premi Esc", $"Watching you play: {Moves.Count} moves. Say \"done\" or press Esc");
                if (text != shown) status(shown = text);
            }
        }
        finally { Now = null; }
    }

    /// <summary>One more picture of the game.</summary>
    public void Film(long at, uint[] px)
    {
        _film.Enqueue((at, px));
        while (_film.Count > 1 && at - _film.Peek().At > 700) _film.Dequeue();
        // Now and then a moment in which the person did nothing, to compare with.
        // Right after a key the screen still shows what it answered. Only a pause much longer than usual means that there was nothing to do, or something to leave alone.
        if (Moves.Count < 4 || Quiet.Count >= 3 || _quietAfter == Moves.Count) return;
        var gaps = Moves.Skip(1).Zip(Moves, (b, a) => b.At - a.At).TakeLast(30).Order().ToList();
        if (at - Moves[^1].At is var pause && pause > Math.Max(600, gaps[gaps.Count / 2] * 1.6) && pause < 10000) { Quiet.Add(px); _quietAfter = Moves.Count; }
    }

    /// <summary>One more move, with the picture the person saw when they decided on it.</summary>
    public void Take(Move m)
    {
        Moves.Add(m);
        if (_film.Count == 0) return;
        if (!Moments.TryGetValue(m.Name, out var all)) Moments[m.Name] = all = [];
        var px = _film.MinBy(f => Math.Abs(m.At - Before - f.At)).Px;
        int n = Moves.Count(o => o.Name == m.Name);
        // Spread over the whole game: the later, the rarer a new one replaces an old one.
        if (all.Count < Kept) all.Add(new(m, px)); else if (n % (n / Kept + 1) == 0) all[n / (n / Kept + 1) % Kept] = new(m, px);
    }

    /// <summary>Up to nine moments on one sheet, more of the keys used more, and what they are in words. Null when too little was played.</summary>
    public (byte[] Jpeg, string Text)? Sheet()
    {
        if (Moves.Count < 3 || Moments.Count == 0) return null;
        const int Across = 3, Gap = 6;
        var keys = Moments.OrderByDescending(k => Moves.Count(m => m.Name == k.Key)).Take(6).ToList();
        int quiet = Math.Min(Quiet.Count, 2), room = Across * Across - quiet;
        var picked = new List<Moment>();
        for (int round = 0; round < Kept && picked.Count < room; round++)
            foreach (var k in keys) if (picked.Count < room && k.Value.Count > round) picked.Add(k.Value[round * Math.Max(1, k.Value.Count / Math.Max(1, room / keys.Count + 1)) % k.Value.Count] is var one && !picked.Contains(one) ? one : k.Value[round]);
        picked = [.. picked.Distinct().OrderBy(m => m.Move.Name).ThenBy(m => m.Move.At)];
        var cells = picked.Select(m => m.Px).Concat(Quiet.Take(quiet)).ToList();
        int rows = (cells.Count + Across - 1) / Across, w = W * Across + Gap * (Across - 1), h = H * rows + Gap * (rows - 1);
        var all = new uint[w * h];
        for (int i = 0; i < cells.Count; i++)
            for (int y = 0; y < H; y++) cells[i].AsSpan(y * W, W).CopyTo(all.AsSpan((i / Across * (H + Gap) + y) * w + i % Across * (W + Gap)));
        var sb = new StringBuilder($"The user played in the window \"{Title}\" for {(Moves[^1].At - Moves[0].At) / 1000.0:0} s and you watched. {Moves.Count} moves:\n");
        foreach (var k in Moves.GroupBy(m => m.Name).OrderByDescending(g => g.Count()).Take(12))
        {
            var held = k.Where(m => m.Held > 0).Select(m => m.Held).Order().ToList();
            sb.Append($"- {k.Key}: {k.Count()} times{(held.Count > 0 && !k.Key.Contains("click") ? $", held {held[held.Count / 2]} ms" : "")}\n");
        }
        sb.Append("In order: ").AppendJoin(", ", Moves.TakeLast(80).Select(m => m.Name.Contains("click") ? $"{m.Name} {m.X / 10}%,{m.Y / 10}%" : m.Name)).Append('\n');
        sb.Append("The picture shows, left to right, top to bottom, the window 0.15 s before these moves: ").AppendJoin(", ", picked.Select((m, i) => $"{i + 1} {m.Move.Name}"));
        if (quiet > 0) sb.Append($", and the last {quiet} without any move: what is there may be something to leave alone");
        sb.Append(".\n");
        return (OpusDive.Film.Jpeg(all, w, h, 78), sb.ToString());
    }

    /// <summary>A short name from the title of the window: "2048 • Play the Free Online Game - Google Chrome" is 2048.</summary>
    public static string Topic(string title) =>
        Regex.Split(title, @"\s+[-–—•|]\s+|[:|•]").Select(p => string.Join(' ', p.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4))).FirstOrDefault(p => p.Any(char.IsAsciiLetterOrDigit)) ?? "";

    /// <summary>What Claude is asked afterwards.</summary>
    public const string Ask = """

        Work out from this how the game is played: what each key or click does, what the user reacts to, the goal, and the tactics they use. Compare the pictures of one key with those of the others.
        Do nothing on the screen. Reply with exactly two lines: note "game" "…" with the controls, the rules and the tactics in short lines separated by \n, only what the pictures and moves support,
        with a question mark where you are guessing. When an answer is needed in less than about two seconds, end the note with a line on how this PC can play it by rules: write the when lines before
        starting the game, which colours, by their plain names, call for which key, and in words the zone, covering every place where they appear (its coordinates come from the screenshot of that day), then react; then done "…" telling the user in two or three sentences what you understood and what you are unsure of.
        """;
}
