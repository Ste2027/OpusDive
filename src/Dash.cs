using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace OpusDive;

/// <summary>One press of the jump key: seconds since the start of the level, and how long it is held.</summary>
readonly record struct Press(double At, double Len) { public double End => At + Len; }

/// <summary>A level that can be played from the start or from the last checkpoint. Times are seconds since the start of the level.</summary>
interface IDashLevel
{
    /// <summary>Plays from the last checkpoint. Puts a new one at `mark` if the player is still alive then. Returns when the player died.</summary>
    double Run(IReadOnlyList<Press> plan, double? mark);
    /// <summary>Takes the last checkpoint away.</summary>
    void Drop();
    /// <summary>How much later a restart is seen than it happens.</summary>
    double Lag { get; set; }
}

/// <summary>The level is over. This is how a run ends when nobody died.</summary>
sealed class LevelDone : Exception;

/// <summary>
/// Learns a level of Geometry Dash (or any game with one button, where the same presses always give the same result) by trying:
/// die, add a press shortly before that point, keep what gets further. Checkpoints of the practice mode keep every try short.
/// </summary>
sealed class DashLearner(IDashLevel level, CancellationToken ct)
{
    /// <summary>Longest useful lead of a press before the death it should prevent.</summary>
    const double Reach = 0.62, Better = 0.06, Clear = 0.35, Back = 0.8;

    sealed class Node(Press[] plan, double dead)
    {
        public readonly Press[] Plan = plan;
        public double Dead = dead;
        public int Marks; // how many checkpoints lay before it when its time was taken
        public Queue<(double Lead, double Len)>? Options;
        public readonly List<(double Dead, Press Press)> Seen = [];
    }

    static readonly (double Lead, double Len)[] Ways =
    [
        (.14, .05), (.20, .05), (.08, .05), (.26, .05), (.04, .05), (.33, .05), (.40, .05), (.48, .05),
        (.30, .15), (.18, .10), (.45, .25), (.30, .25), (.60, .15), (.45, .10), (.60, .30), (.15, .30), (.60, .50), (.40, .45),
    ];
    readonly double[] _won = new double[Ways.Length];
    readonly List<(double At, Press[] Before, double Lag)> _marks = [];
    readonly List<double> _lags = [];

    public int Tries { get; private set; }
    public List<Press> Route { get; private set; } = [];
    public double Reached { get; set; }
    /// <summary>Called whenever the player got further than ever.</summary>
    public Action? Further { get; set; }

    /// <summary>Returns true when the end of the level was reached, false when no way on was found.</summary>
    public bool Learn(IReadOnlyList<Press> known)
    {
        Press[] last = [.. known];
        double Play(Press[] plan, double? mark)
        {
            ct.ThrowIfCancellationRequested();
            Tries++;
            // A checkpoint is only good for a plan that did the same things before it.
            while (_marks.Count > 0 && !Fits(_marks[^1], plan)) { _marks.RemoveAt(_marks.Count - 1); level.Drop(); }
            last = plan;
            double dead = level.Run(plan, mark);
            if (mark is { } m && dead > m + 0.05) { _placed = Tries; _marks.Add((m, [.. plan.TakeWhile(p => p.At < m)], level.Lag)); }
            if (dead > Reached) { (Reached, Route) = (dead, Retimed(plan)); Further?.Invoke(); }
            return dead;
        }
        try
        {
            // The first runs also tell how late a restart is seen: the same death, once timed from the start and once from a checkpoint.
            // Later, every press that changed nothing says it again: `Same`.
            double first = Play([], null), at = Math.Max(0.15, first - 0.6);
            first = (first + Play([], at)) / 2;
            if (_marks.Count > 0) for (int i = 0; i < 4; i++) Same(first, Play([], null), 1);

            var path = new Stack<Node>();
            path.Push(new([], first));
            if (last.Length == 0 && known.Count > 0)
            {
                Press[] plan = [.. known];
                double dead = Enumerable.Range(0, 2).Max(_ => Play(plan, null));
                // Every step of the known way can be taken back later.
                foreach (var p in plan.TakeWhile(p => p.At < dead)) path.Push(new([.. path.Peek().Plan, p], p.End + 0.3));
                path.Peek().Dead = dead;
            }
            while (path.TryPeek(out var node))
            {
                node.Options ??= new(Enumerable.Range(0, Ways.Length).OrderByDescending(i => _won[i]).ThenBy(i => i).Select(i => Ways[i]));
                Node? next = null;
                while (next == null && node.Options.TryDequeue(out var way))
                {
                    var press = new Press(node.Dead - way.Lead, Math.Min(way.Len, way.Lead + 0.1));
                    if (press.At < 0.05 || node.Plan.Length > 0 && press.At < node.Plan[^1].End + 0.03) continue;
                    double dead = Play([.. node.Plan, press], Mark(node));
                    if (_marks.Count - node.Marks is > 0 and < 3 and var more && Math.Abs(dead - node.Dead) < 0.03 && _placed != Tries) Same(node.Dead, dead, more);
                    if (dead < node.Dead - 0.1) dead = Math.Max(dead, Play([.. node.Plan, press], null)); // an earlier press missed by a hair, or this one was a mistake
                    if (dead >= node.Dead + Clear) next = new([.. node.Plan, press], dead);
                    else if (dead > node.Dead + Better) node.Seen.Add((dead, press));
                    if (next != null) Won(way);
                }
                if (next == null && node.Seen.Count > 0)
                {
                    var best = node.Seen.MaxBy(s => s.Dead);
                    node.Seen.Remove(best);
                    next = new([.. node.Plan, best.Press], best.Dead);
                    Won((node.Dead - best.Press.At, best.Press.Len));
                }
                if (next != null) { next.Marks = _marks.Count - (_placed == Tries ? 1 : 0); path.Push(next); } else path.Pop();
            }
            return false;
        }
        catch (LevelDone) { Route = Retimed(last); return true; }
    }

    int _placed; // the try that put the last checkpoint: it was still timed from the one before

    /// <summary>The same death, timed once more with `more` checkpoints in between, tells how late restarts are seen.</summary>
    void Same(double before, double after, int more)
    {
        _lags.Add(level.Lag + (before - after) / more);
        level.Lag = _lags.Average();
    }

    /// <summary>The plan with what was learned about the lag since its checkpoints were put: small errors would add up over a whole level.</summary>
    List<Press> Retimed(IEnumerable<Press> plan) =>
        [.. plan.Select(p => p with { At = p.At + _marks.Where(m => m.At <= p.At).Sum(m => level.Lag - m.Lag) })];

    /// <summary>
    /// Plays the whole route without checkpoints and shifts what comes after a death a little until it gets through.
    /// Returns true when the end was reached within `runs` runs.
    /// </summary>
    public bool Perform(List<Press> route, int runs)
    {
        Route = route;
        double Play(List<Press> plan)
        {
            ct.ThrowIfCancellationRequested();
            Tries++;
            double dead = level.Run(plan, null);
            Reached = Math.Max(Reached, dead);
            return dead;
        }
        static List<Press> Shifted(List<Press> plan, double from, double by) => [.. plan.Select(p => p.At >= from ? p with { At = p.At + by } : p)];
        var now = route;
        try
        {
            double dead = Play(now);
            while (Tries < runs)
            {
                double got = dead;
                foreach (double back in new[] { 0.45, 1.0, 2.0 })
                    foreach (double by in new[] { 0, .015, -.015, .03, -.03, .05, -.05, .075, -.075 })
                    {
                        if (got > dead + 0.3 || Tries >= runs || by == 0 && back > 0.5) continue;
                        now = Shifted(Route, dead - back, by);
                        got = Play(now);
                        if (got > dead + 0.3) { Route = now; Further?.Invoke(); }
                    }
                if (got <= dead + 0.3) return false;
                dead = got;
            }
            return false;
        }
        catch (LevelDone) { Route = now; Further?.Invoke(); return true; }
    }

    void Won((double Lead, double Len) way)
    {
        for (int i = 0; i < _won.Length; i++) _won[i] *= 0.8;
        int at = Array.FindIndex(Ways, w => Math.Abs(w.Lead - way.Lead) < 0.001 && w.Len >= way.Len - 0.001);
        if (at >= 0) _won[at]++;
    }

    static bool Fits((double At, Press[] Before, double Lag) mark, Press[] plan) => plan.TakeWhile(p => p.At < mark.At + 0.1).SequenceEqual(mark.Before);

    /// <summary>A place for the next checkpoint: early enough for every press that may be tried, and not in the middle of one.</summary>
    double? Mark(Node node)
    {
        double at = node.Dead - Back;
        for (int i = node.Plan.Length - 1; i >= 0; i--) if (at > node.Plan[i].At - 0.12 && at < node.Plan[i].End + 0.04) at = node.Plan[i].At - 0.12;
        return at > (_marks.Count > 0 ? _marks[^1].At : 0) + 0.45 ? at : null;
    }
}

/// <summary>
/// The real game, seen on the screen and played with the keyboard, like a person does. The right part of the picture tells whether the world moves:
/// it stands still from a death until the restart. Nothing is read from the game itself.
/// </summary>
sealed class DashScreen : IDashLevel
{
    const int W = 240, H = 320;
    const ushort Space = 0x20, Z = 0x5A, X = 0x58;
    readonly nint _window = Native.GetForegroundWindow();
    readonly Native.RECT _area;
    readonly CancellationToken _ct;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<double> _marks = [];
    readonly List<(double At, ulong[] Edges)> _seen = [];
    int _drops;
    bool _dead, _ran;
    /// <summary>Development: one line about every run.</summary>
    public static Action<string>? Trace { get; set; }
    public double Lag { get; set; }

    public DashScreen(CancellationToken ct)
    {
        _ct = ct;
        if (!Native.GetWindowRect(_window, out var r) || r.W < 600 || r.H < 400) throw new InvalidOperationException("the game window is too small");
        _area = new() { L = r.L + r.W * 5 / 8, R = r.L + r.W, T = r.T + r.H / 12, B = r.T + r.H * 35 / 36 };
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        timeBeginPeriod(1);
    }

    double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>Where the picture has edges, one bit per point. Edges do not change when a level fades its colours.</summary>
    static ulong[] Edges(byte[] px)
    {
        var bits = new ulong[W * H / 64];
        for (int y = 0; y < H; y++)
            for (int x = 1; x < W; x++)
            {
                int i = (y * W + x) * 4, d = px[i] + px[i + 1] + px[i + 2] - px[i - 4] - px[i - 3] - px[i - 2];
                if (d is > 18 or < -18) bits[(y * W + x) >> 6] |= 1UL << (y * W + x & 63);
            }
        return bits;
    }

    static bool Black(byte[] px)
    {
        for (int i = 0; i < px.Length; i += 4 * 37) if (px[i] + px[i + 1] + px[i + 2] > 24) return false;
        return true;
    }

    /// <summary>0: the same picture, 1: nothing in common. -1 when there is too little to see.</summary>
    static double Change(ulong[] a, ulong[] b)
    {
        int either = 0, one = 0;
        for (int i = 0; i < a.Length; i++) { either += BitOperations.PopCount(a[i] | b[i]); one += BitOperations.PopCount(a[i] ^ b[i]); }
        return either < 120 ? -1 : one / (double)either;
    }

    /// <summary>Takes a picture. Returns how much changed in the last 25 ms or so.</summary>
    double Look()
    {
        _ct.ThrowIfCancellationRequested();
        if (Native.GetForegroundWindow() != _window) throw new InvalidOperationException("the game is no longer in front");
        double at = Now;
        var px = Screen.Grab(_area, W, H, smooth: false);
        // Windows hands out a black picture now and then when a game fills the screen: that is neither a death nor a restart.
        for (int tries = 0; tries < 60 && Black(px); tries++) { _ct.WaitHandle.WaitOne(2); at = Now; px = Screen.Grab(_area, W, H, smooth: false); }
        var edges = Edges(px);
        if (_seen.Count > 40) _seen.RemoveRange(0, 20);
        _seen.Add((at, edges));
        int old = _seen.FindLastIndex(s => s.At <= at - 0.025);
        return old < 0 ? 1 : Change(_seen[old].Edges, edges) is var c and >= 0 ? c : 1;
    }

    /// <summary>Waits until the world stands still. Returns the time when it stopped.</summary>
    double Still(double limit)
    {
        int still = 0;
        for (double from = Now; Now - from < limit;)
        {
            still = Look() < 0.3 ? still + 1 : 0;
            if (still >= 3) { _dead = true; return _seen[Math.Max(0, _seen.FindLastIndex(s => s.At <= _seen[^3].At - 0.025))].At; }
        }
        throw new InvalidOperationException("the level never stopped. Is this Geometry Dash, in a level, in practice mode?");
    }

    /// <summary>Waits for the restart after a death. Returns the time when the world was first seen to move.</summary>
    double Restart()
    {
        for (double from = Now; Now - from < 3.5;)
        {
            var before = _seen[^1].Edges;
            Look();
            if (Change(before, _seen[^1].Edges) > 0.5) { _dead = false; double at = _seen[^1].At; _seen.RemoveRange(0, _seen.Count - 1); return at; }
        }
        throw new LevelDone();
    }

    public void Drop() { _marks.RemoveAt(_marks.Count - 1); _drops++; }

    public double Run(IReadOnlyList<Press> plan, double? mark)
    {
        if (!_dead) Still(200); // the first time: let the game that is already running end
        for (; _drops > 0; _drops--) { Native.Hold([X], 25, _ct); _ct.WaitHandle.WaitOne(25); }
        double from = _marks.Count > 0 ? _marks[^1] + Lag : 0, start;
        try { start = Restart(); }
        catch (LevelDone) when (!_ran) { throw new InvalidOperationException("nothing moves. Start the level first: press play or restart, then write dash at once"); }
        _ran = true;
        var keys = new List<(double At, ushort Key, bool Up)>();
        foreach (var p in plan.Where(p => p.At > from - 0.02)) { keys.Add((p.At, Space, false)); keys.Add((p.End, Space, true)); }
        if (mark is { } m) { keys.Add((m, Z, false)); keys.Add((m + 0.03, Z, true)); }
        keys = [.. keys.OrderBy(k => k.At)];
        bool over = false, marked = false;
        // The keys have their own thread, so that no picture can delay them.
        var hand = new Thread(() =>
        {
            var down = new HashSet<ushort>();
            foreach (var k in keys)
            {
                while (!Volatile.Read(ref over) && k.At - from - (Now - start) is var left and > 0) if (left > 0.002) Thread.Sleep(1); else Thread.SpinWait(40);
                if (Volatile.Read(ref over)) break;
                Native.Press(k.Key, k.Up);
                if (k.Up) down.Remove(k.Key); else down.Add(k.Key);
                if (k is { Key: Z, Up: false }) Volatile.Write(ref marked, true);
            }
            foreach (ushort key in down) Native.Press(key, true);
        }) { Priority = ThreadPriority.Highest, IsBackground = true };
        hand.Start();
        double dead = 0;
        try { return dead = from + Still(400) - start; }
        finally
        {
            Volatile.Write(ref over, true);
            hand.Join();
            if (marked && dead > mark!.Value + 0.05) _marks.Add(mark.Value);
            Trace?.Invoke(string.Create(CultureInfo.InvariantCulture, $"{Now:0.000} from {from:0.000} dead {dead:0.000} marks {_marks.Count}{(mark is { } k ? $" mark {k:0.000} {marked}" : "")} lag {Lag * 1000:0.0} last press {(plan.Count > 0 ? $"{plan[^1].At:0.000}+{plan[^1].Len:0.00}" : "none")}"));
        }
    }

    /// <summary>Learn the level in practice mode, or play what was learned in normal mode.</summary>
    public static string Play(string name, bool perform, Action<string> tell, CancellationToken ct, int maxMs = 900000)
    {
        var (known, whole, before) = DashBook.Load(name);
        if (perform && !whole) return "this level is not learned to the end yet: use practice mode and dash without play";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(maxMs);
        var learner = new DashLearner(new DashScreen(limit.Token), limit.Token) { Reached = perform ? 0 : before }; // a shorter try never replaces a longer route
        learner.Further = () =>
        {
            DashBook.Save(name, learner.Route, perform, learner.Reached);
            tell(Lang.T($"Geometry Dash: {learner.Reached:0} s di livello, tentativo {learner.Tries}", $"Geometry Dash: {learner.Reached:0} s into the level, try {learner.Tries}"));
        };
        string sofar() => $"{learner.Reached:0.0} s into the level, {learner.Tries} tries, {learner.Route.Count} presses";
        try
        {
            if (perform) return learner.Perform(known, 60) ? $"level completed in one go: {sofar()}" : $"not completed yet: {sofar()}. Run the same command again, or learn it again in practice mode";
            bool done = learner.Learn(known);
            if (done) DashBook.Save(name, learner.Route, true, learner.Reached);
            return done ? $"learned to the end: {sofar()}. Now leave practice mode and write dash \"{name}\" play" : $"no way on found: {sofar()}";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return $"time is up, progress is saved: {sofar()}. Write the same command again to go on"; }
        catch (OperationCanceledException) { return $"stopped by the user, progress is saved: {sofar()}"; }
        catch (InvalidOperationException e) when (learner.Tries > 1) { return $"stopped, progress is saved: {e.Message}. {sofar()}"; }
    }
}

/// <summary>Learned levels, one text file each.</summary>
static class DashBook
{
    public static string Folder { get; set; } = Path.Combine(Home.Folder, "dash");
    static string File(string name) => Path.Combine(Folder, string.Concat(name.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')) + ".txt");

    public static (List<Press> Route, bool Whole, double Reached) Load(string name)
    {
        if (!System.IO.File.Exists(File(name))) return ([], false, 0);
        var lines = System.IO.File.ReadAllLines(File(name));
        var route = lines.Skip(1).Select(l => l.Split(' ')).Where(p => p.Length == 2)
            .Select(p => new Press(double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture))).ToList();
        string[] head = (lines.FirstOrDefault() ?? "").Split(' ');
        return (route, head[0] == "whole", head.Length > 1 && double.TryParse(head[1], CultureInfo.InvariantCulture, out double got) ? got : route.Count > 0 ? route[^1].End : 0);
    }

    public static void Save(string name, IReadOnlyList<Press> route, bool whole, double reached)
    {
        Directory.CreateDirectory(Folder);
        System.IO.File.WriteAllLines(File(name), [string.Create(CultureInfo.InvariantCulture, $"{(whole ? "whole" : "part")} {reached:0.000}"), .. route.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.At:0.0000} {p.Len:0.0000}"))]);
    }
}
