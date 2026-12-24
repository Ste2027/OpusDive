using System.Diagnostics;

namespace OpusDive;

/// <summary>
/// "When this happens there, press that." `Edge` with `Lead`: something moves through the zone and will reach that edge in `Lead` milliseconds.
/// `Color`: that colour shows up. Neither: something shows up that is not background.
/// </summary>
sealed record Rule(Native.RECT Zone, string Edge, int Lead, string Color, string Act, ushort Key, int Press);

/// <summary>
/// Reactions that run on this PC, because games move on several times while a model is still thinking. Claude says what to look for and what to press;
/// this class looks at the zones a few hundred times a second. It knows only pixels and time, so it can be tested without a screen.
/// </summary>
sealed class Reflexes
{
    sealed class Track
    {
        public double Lead, Trail, Seen, Born, Changed;
        public bool Fired;
        public readonly List<(double Ms, double At)> Path = [];
    }

    sealed class State(Rule rule)
    {
        public readonly Rule Rule = rule;
        public uint Ground, New;
        public double NewSince = -1, Most = 60, Speed, Drift = -1000;
        public uint Steady;
        public double SteadyAt = -1000;
        public int Fading;
        public bool Close;
        public bool Known, On, Near;
        public bool[] Before = [];
        public readonly List<Track> Tracks = [];
        public readonly List<(double Ms, int X, int Y)> Clicked = [];
        public int Count;
        public double Last = -1, Sent;
    }

    readonly State[] _rules;
    readonly Dictionary<ushort, double> _down = []; // keys that are down, and until when
    public Native.RECT Area { get; }
    public int Fired => _rules.Sum(r => r.Count);

    public Reflexes(IReadOnlyList<Rule> rules)
    {
        _rules = [.. rules.Select(r => new State(r))];
        Area = new() { L = rules.Min(r => r.Zone.L), T = rules.Min(r => r.Zone.T), R = rules.Max(r => r.Zone.R), B = rules.Max(r => r.Zone.B) };
    }

    static int Far(uint a, uint b) => Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a & 255) - (int)(b & 255));

    /// <summary>Colours by name are families: a game's green is rarely pure green.</summary>
    public static bool Is(uint c, string name)
    {
        int r = (int)(c >> 16 & 255), g = (int)(c >> 8 & 255), b = (int)(c & 255), max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        if (name[0] == '#') return Far(c, Convert.ToUInt32(name[1..], 16)) < 60;
        if (name == "white") return min > 200;
        if (name == "black") return max < 60;
        if (max < 70 || (max - min) * 100 < max * 35) return false;
        double hue = 60.0 * (max == r ? (double)(g - b) / (max - min) : max == g ? 2 + (double)(b - r) / (max - min) : 4 + (double)(r - g) / (max - min));
        if (hue < 0) hue += 360;
        return name switch { "red" => hue is < 18 or >= 340, "orange" => hue is >= 18 and < 42, "yellow" => hue is >= 42 and < 70, "green" => hue is >= 70 and < 170, "blue" => hue is >= 170 and < 260, _ => false };
    }

    /// <summary>One look. `px` is BGRX of `Area`, `ms` a running clock. `key` gets (key, true for up), `click` gets a point on the screen.</summary>
    public void See(byte[] px, double ms, Action<ushort, bool> key, Action<int, int> click)
    {
        foreach (var (k, until) in _down.ToArray()) if (ms >= until) { _down.Remove(k); key(k, true); }
        foreach (var s in _rules)
        {
            var (mask, w, h, step) = Things(s, px, ms);
            var r = s.Rule;
            if (r.Edge.Length > 0)
            {
                bool now = Arrives(s, mask, w, h, step, ms);
                if (r.Act != "jump") { if (now) Tap(s); continue; }
                if (now) Count(s);
                if (!s.Near) continue;
                // Still in the air from the last jump? The press would be lost, so it is repeated like a held key does, until the thing is there.
                // Another thing close behind it: a short press makes a short jump in many games, and the hero is down again in time.
                double press = s.Close ? Math.Min(r.Press, 40) : r.Press;
                if (_down.TryAdd(r.Key, ms + press) || ms - s.Sent > 14) { key(r.Key, false); s.Sent = ms; }
                continue;
            }
            if (r.Act == "click") { if (Find(s, mask, w, h, step, ms) is { } p) { Count(s); s.Clicked.Add((ms, p.X, p.Y)); click(p.X, p.Y); } continue; }
            int n = 0;
            foreach (bool m in mask) if (m) n++;
            bool on = n >= Math.Max(4, mask.Length / 50);
            if (r.Act == "hold")
            {
                if (on && !s.On) { Count(s); if (_down.TryAdd(r.Key, double.MaxValue)) key(r.Key, false); }
                if (!on && s.On && _down.Remove(r.Key)) key(r.Key, true);
            }
            else if (on && (!s.On || Elsewhere(s, mask, n))) Tap(s);
            (s.On, s.Before) = (on, mask);
        }

        // The next one can come in the same instant in which the last one goes. What moves always covers part of where it just was; a new one elsewhere does not.
        bool Elsewhere(State s, bool[] mask, int n)
        {
            if (s.Before.Length != mask.Length || ms - s.Last < 60) return false;
            int shared = 0;
            for (int i = 0; i < mask.Length; i++) if (mask[i] && s.Before[i]) shared++;
            return shared * 20 < n;
        }
        void Count(State s) { s.Count++; s.Last = ms; }
        void Tap(State s)
        {
            Count(s);
            if (_down.Remove(s.Rule.Key)) key(s.Rule.Key, true); // still down from the last time: let go first, or the game sees no new press
            key(s.Rule.Key, false);
            _down[s.Rule.Key] = ms + s.Rule.Press;
        }
    }

    /// <summary>Let go of every key.</summary>
    public void Release(Action<ushort, bool> key) { foreach (ushort k in _down.Keys) key(k, true); _down.Clear(); }

    /// <summary>
    /// Finds the hero of a runner: the one thing at the edge of the zone that stays while everything else moves by. The zone then begins exactly at its nose,
    /// because a gap there is a distance, and no number of milliseconds makes up for it once the game gets faster. It also gets the height of its head:
    /// what flies above must not make it jump.
    /// </summary>
    public sealed class Nose
    {
        readonly Rule _rule;
        readonly Native.RECT _limits;
        readonly Reflexes _eyes;
        int[] _there = [];
        int _looks, _w, _h, _step;
        public Native.RECT Area => _eyes.Area;

        public Nose(Rule rule, Native.RECT limits)
        {
            var z = rule.Zone;
            // From well behind the edge into the zone, and half as high again above it. A runner is looked for in nearly all of it: Claude may have drawn the zone around the hero.
            Native.RECT band = rule.Edge switch
            {
                "left" => z with { L = Math.Max(limits.L, z.L - z.W / 3), R = z.L + z.W * 9 / 10, T = Math.Max(limits.T, z.T - z.H / 2) },
                "right" => z with { L = z.R - z.W * 9 / 10, R = Math.Min(limits.R, z.R + z.W / 3), T = Math.Max(limits.T, z.T - z.H / 2) },
                "top" => z with { T = Math.Max(limits.T, z.T - z.H / 3), B = z.T + z.H / 4 },
                _ => z with { T = z.B - z.H / 4, B = Math.Min(limits.B, z.B + z.H / 3) },
            };
            (_rule, _limits) = (rule, limits);
            _eyes = new([rule with { Zone = band, Act = "key" }]);
        }

        public void See(byte[] px, double ms)
        {
            (var mask, _w, _h, _step) = _eyes.Things(_eyes._rules[0], px, ms);
            if (_there.Length == 0) _there = new int[mask.Length];
            _looks++;
            for (int i = 0; i < mask.Length; i++) if (mask[i]) _there[i]++;
        }

        /// <summary>The zone from the nose on, or null when nothing stands there.</summary>
        public Native.RECT? Zone() => Find(false);
        /// <summary>Only when the hero stands deep inside the zone.</summary>
        public Native.RECT? Deep() => Find(true);

        Native.RECT? Find(bool deepOnly)
        {
            if (_looks < 20) return null;
            bool flat = _rule.Edge is "left" or "right", low = _rule.Edge is "left" or "top"; // the hero is on the side of the small coordinates
            var (z, a) = (_rule.Zone, Area);
            int along = flat ? _w : _h, across = flat ? _h : _w, need = Math.Max(2, (flat ? z.H : z.W) / _step / 8);
            // Deep in the zone nearly half the time is enough: it may die and start anew meanwhile, and what passes by is gone much sooner.
            bool Stays(int u, int v, double part = 0.8) => _there[flat ? v * _w + u : u * _w + v] > _looks * part;
            int nose = -1, all = along, skip = 0;
            // Something compact, as high as half the zone, that stays deep inside it: that is the hero, and the zone goes on in front of it.
            if (flat)
            {
                int deep = z.W * 13 / 20 / _step, run = 0;
                for (int k = 0; k < deep; k++)
                {
                    int u = low ? along - 1 - k : k, n = 0;
                    for (int v = 0; v < across; v++) if (Stays(u, v, 0.45)) n++;
                    if (n * _step * 2 >= z.H) { run++; continue; }
                    if (run * _step * 3 >= z.H && run * _step <= z.H * 2 && k > run)
                    {
                        int front = a.L + (low ? along - 1 - (k - run) : k - run) * _step;
                        return low ? z with { L = front + _step + 2, R = Math.Min(_limits.R, front + z.W) } : z with { L = Math.Max(_limits.L, front - z.W), R = front - 2 };
                    }
                    run = 0;
                }
                (along, skip) = (along - deep, low ? 0 : deep); // the rest is what lies at the edge of the zone
            }
            if (deepOnly) return null;
            for (int k = 0; k < along && nose < 0; k++)
            {
                int u = low ? along - 1 - k : skip + k, n = 0;
                for (int v = 0; v < across; v++) if (Stays(u, v)) n++;
                if (n < need) continue;
                if (k * _step < 3) return null; // it reaches far into the zone: scenery, not the hero
                nose = u;
            }
            if (nose < 0) return null;
            int at = (flat ? a.L : a.T) + nose * _step;
            z = _rule.Edge switch { "left" => z with { L = at + _step + 2 }, "right" => z with { R = at - 2 }, "top" => z with { T = at + _step + 2 }, _ => z with { B = at - 2 } };
            if (!flat) return z;
            for (int v = 0; v < across; v++)
            {
                int n = 0;
                for (int b = 0; b < z.H / _step; b++) if ((low ? nose - b : nose + b) is var u && u >= 0 && u < all && Stays(u, v)) n++;
                if (n < 3) continue;
                int head = a.T + v * _step;
                return head > a.T && z.B - head >= 8 ? z with { T = head + 2 } : z; // at the very top of the picture it may go on above
            }
            return z;
        }
    }

    /// <summary>
    /// The first row, from the top, that is not background nearly all along: the line or the block the hero runs on. -1: none.
    /// Pebbles and bumps on it are no things to jump over. In Chrome's dinosaur a zone 4 pixels too low ended after 18 seconds, the right one never in 90.
    /// </summary>
    internal static int Floor(byte[] px, int w, int h)
    {
        uint At(int x, int y) { int i = (y * w + x) * 4; return (uint)(px[i] | px[i + 1] << 8 | px[i + 2] << 16); }
        if (w < 8 || h < 8) return -1;
        int step = Math.Max(1, w / 200);
        var air = new Dictionary<uint, int>();
        for (int y = 0; y < h / 3; y++) for (int x = 0; x < w; x += step) air[At(x, y)] = air.GetValueOrDefault(At(x, y)) + 1;
        uint sky = air.MaxBy(c => c.Value).Key;
        for (int y = h / 3; y < h; y++)
        {
            int n = 0, all = 0;
            for (int x = 0; x < w; x += step, all++) if (Far(At(x, y), sky) > 40) n++;
            if (n >= all * 0.8) return y;
        }
        return -1;
    }

    /// <summary>The zone of a runner, ended a little above the ground.</summary>
    static Rule AboveGround(Rule rule, Native.RECT limits)
    {
        var z = rule.Zone;
        if (rule.Act != "jump" || rule.Edge is not ("left" or "right") || z.H < 16) return rule;
        var strip = z with { T = z.T, B = Math.Min(limits.B, z.B + z.H / 2) };
        int floor = Floor(Screen.Grab(strip, strip.W, strip.H, smooth: false), strip.W, strip.H);
        int bottom = strip.T + floor - Math.Max(3, z.H / 7);
        return floor < 0 || bottom >= z.B || bottom - z.T < z.H / 2 ? rule : rule with { Zone = z with { B = bottom } };
    }

    /// <summary>Which sampled points of the zone belong to a thing, not to the background.</summary>
    (bool[] Mask, int W, int H, int Step) Things(State s, byte[] px, double ms)
    {
        var z = s.Rule.Zone;
        int step = Math.Clamp((int)Math.Sqrt(z.W * (double)z.H / 20000), 1, 4), w = Math.Max(1, z.W / step), h = Math.Max(1, z.H / step), stride = Area.W;
        var seen = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0, at = ((z.T - Area.T + y * step) * stride + z.L - Area.L) * 4; x < w; x++, at += step * 4)
                seen[y * w + x] = (uint)(px[at] | px[at + 1] << 8 | px[at + 2] << 16);
        var mask = new bool[seen.Length];
        if (s.Rule.Color.Length > 0) { for (int i = 0; i < seen.Length; i++) mask[i] = Is(seen[i], s.Rule.Color); return (mask, w, h, step); }

        // The background is the most common colour. It may drift (day turns to night); a sudden change is a thing, unless it stays.
        var bins = new int[4096];
        static int Bin(uint c) => (int)((c >> 20 & 15) << 8 | (c >> 12 & 15) << 4 | (c >> 4 & 15));
        foreach (uint c in seen) bins[Bin(c)]++;
        int top = 0;
        for (int i = 1; i < bins.Length; i++) if (bins[i] > bins[top]) top = i;
        long r = 0, g = 0, b = 0;
        foreach (uint c in seen) if (Bin(c) == top) { r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
        uint most = (uint)(r / bins[top] << 16 | g / bins[top] << 8 | b / bins[top]);
        // On the way of moving things a new main colour counts at once: no such thing fills half of it.
        if (!s.Known) (s.Ground, s.Known) = (most, true);
        else if (Far(most, s.Ground) < 40 || s.Rule.Edge.Length > 0 && bins[top] > seen.Length / 2) (s.Ground, s.NewSince) = (most, -1);
        else if (s.NewSince < 0 || Far(most, s.New) > 40) (s.New, s.NewSince) = (most, ms);
        else if (ms - s.NewSince > 1500) (s.Ground, s.NewSince) = (most, -1);
        int far = 0;
        var off = new int[seen.Length];
        for (int i = 0; i < seen.Length; i++) far = Math.Max(far, off[i] = Far(seen[i], s.Ground));
        // Faint scenery, such as clouds, does not count next to things with a strong contrast.
        s.Most = Math.Max(s.Most, far);
        double limit = Math.Clamp(s.Most * 0.4, 45, 200);
        // While day fades into night everything is pale for a second: then a thing is whatever can be told from the background at all.
        // It must be one even colour that keeps changing fast. A pattern of two blues changes its main colour all the time and is no nightfall.
        if (ms - s.SteadyAt >= 100)
        {
            if (Far(s.Ground, s.Steady) >= 30 && bins[top] > seen.Length * 0.75) { if (++s.Fading >= 2) s.Drift = ms; } else s.Fading = 0;
            (s.Steady, s.SteadyAt) = (s.Ground, ms);
        }
        if (ms - s.Drift < 200) limit = 15;
        for (int i = 0; i < seen.Length; i++) mask[i] = off[i] > limit;
        return (mask, w, h, step);
    }

    /// <summary>Follow what moves through the zone. True when a thing is `Lead` milliseconds away from the edge; every thing counts once.</summary>
    /// <summary>A whole jump takes about 0.6 s; what comes sooner needs a short one.</summary>
    internal static double CloseMs = 700;

    static bool Arrives(State s, bool[] mask, int w, int h, int step, double ms)
    {
        string edge = s.Rule.Edge;
        bool flat = edge is "left" or "right";
        int along = flat ? w : h, across = flat ? h : w;
        bool At(int u, int v) => flat ? mask[v * w + (edge == "left" ? u : w - 1 - u)] : mask[(edge == "top" ? u : h - 1 - u) * w + v];
        // A line all along the zone, such as the ground, is not a thing.
        var line = new bool[across];
        for (int v = 0; v < across; v++) { int n = 0; for (int u = 0; u < along; u++) if (At(u, v)) n++; line[v] = n > along * 0.6; }
        int need = Math.Max(2, across / 25), gap = Math.Max(8 / step, along / 50);
        var parts = new List<(double Lead, double Trail)>();
        int from = -1, last = -1;
        for (int u = 0; u <= along; u++)
        {
            int n = 0;
            if (u < along) for (int v = 0; v < across && n < need; v++) if (!line[v] && At(u, v)) n++;
            if (n >= need) { if (from < 0) from = u; last = u; }
            else if (from >= 0 && (u - last > gap || u == along)) { parts.Add((from * step, last * step)); from = -1; }
        }

        bool fire = false;
        s.Near = false;
        s.Tracks.RemoveAll(t => ms - t.Seen > 120);
        var free = s.Tracks.ToList();
        foreach (var (lead, trail) in parts)
        {
            double Miss(Track t) => Math.Abs(lead - Math.Max(0, t.Lead - s.Speed * (ms - t.Seen) / 1000));
            var t = free.Where(o => lead < o.Lead + 14 && Miss(o) < 40 + s.Speed * 0.03).MinBy(Miss);
            if (t != null) free.Remove(t);
            else
            {
                // A thing that falls apart (a bird moves its wings) must not count twice.
                bool piece = s.Tracks.Any(o => o.Fired && lead > o.Lead - 14 && lead < o.Trail + 30);
                s.Tracks.Add(t = new Track { Born = ms, Fired = piece });
            }
            if (Math.Abs(t.Lead - lead) >= 1) t.Changed = ms;
            (t.Lead, t.Trail, t.Seen) = (lead, trail, ms);
            if (lead <= 0) continue; // at the edge: its front can no longer be seen
            t.Path.Add((ms, lead));
            t.Path.RemoveAll(p => ms - p.Ms > 160);
            double now = lead;
            // A picture that has just frozen says nothing about the speed.
            bool runs = ms - t.Changed < 25;
            if (runs && Slope(t.Path) is { } fit && fit.Speed > 0) { s.Speed = s.Speed <= 0 ? fit.Speed : s.Speed * 0.9 + fit.Speed * 0.1; now = Math.Min(lead + 14, fit.Now); }
            bool moves = t.Path[0].At - lead > 3; // scenery that stands still never arrives
            if (!moves || s.Speed <= 20 || now / s.Speed * 1000 > s.Rule.Lead) continue;
            s.Near = true;
            if (!t.Fired) t.Fired = fire = true;
        }
        s.Close = s.Near && s.Tracks.Any(t => !t.Fired && t.Lead > 0 && t.Lead / s.Speed * 1000 < CloseMs);
        return fire;

        // Straight line through the last places. The game moves in steps, so single pictures are too rough.
        (double Speed, double Now)? Slope(List<(double Ms, double At)> p)
        {
            if (p.Count < 4 || p[^1].Ms - p[0].Ms < 40 || p[0].At - p[^1].At < 4) return null;
            double mt = p.Average(q => q.Ms), ma = p.Average(q => q.At), up = 0, down = 0;
            foreach (var q in p) { up += (q.Ms - mt) * (q.At - ma); down += (q.Ms - mt) * (q.Ms - mt); }
            double k = up / down;
            return (-k * 1000, ma + k * (ms - mt));
        }
    }

    /// <summary>The middle of the largest thing that was not clicked a moment ago.</summary>
    static (int X, int Y)? Find(State s, bool[] mask, int w, int h, int step, double ms)
    {
        s.Clicked.RemoveAll(c => ms - c.Ms > 350);
        var seen = new bool[mask.Length];
        var todo = new Stack<int>();
        (int Size, int X, int Y) best = default;
        int least = Math.Max(4, mask.Length / 2000);
        for (int i = 0; i < mask.Length; i++)
        {
            if (seen[i] || !mask[i]) continue;
            var cells = new List<int>();
            todo.Push(i); seen[i] = true;
            while (todo.TryPop(out int at))
            {
                cells.Add(at);
                int x = at % w, y = at / w;
                if (x > 0) Go(at - 1); if (x < w - 1) Go(at + 1); if (y > 0) Go(at - w); if (y < h - 1) Go(at + w);
            }
            if (cells.Count < least || cells.Count <= best.Size) continue;
            double cx = cells.Average(c => c % w), cy = cells.Average(c => c / w);
            int mid = cells.MinBy(c => Math.Pow(c % w - cx, 2) + Math.Pow(c / w - cy, 2)); // a point of the thing itself, also for a ring
            int px = s.Rule.Zone.L + mid % w * step, py = s.Rule.Zone.T + mid / w * step;
            double r = Math.Sqrt(cells.Count) * step * 0.6 + 6;
            if (s.Clicked.Any(c => Math.Abs(c.X - px) < r && Math.Abs(c.Y - py) < r)) continue;
            best = (cells.Count, px, py);
        }
        return best.Size > 0 ? (best.X, best.Y) : null;

        void Go(int to) { if (mask[to] && !seen[to]) { seen[to] = true; todo.Push(to); } }
    }

    /// <summary>What Claude needs to do better next time.</summary>
    public string Report(double endMs) => string.Join("; ", _rules.Select((s, i) =>
        $"rule {i + 1}: {s.Count} times" + (s.Last >= 0 ? $", last {(endMs - s.Last) / 1000:0.0} s before the end" : "") + (s.Speed > 0 ? $", things came at {s.Speed:0} pixels per second" : "")));

    /// <summary>
    /// Finds the best timing by playing: Claude places a zone by eye, so its milliseconds are never exact. Every round tries another shift;
    /// the ones that last longest are tried again, and in the end the best one stays.
    /// </summary>
    public sealed class Tuner
    {
        static readonly int[] First = [0, 20, -20, 40, -40, 80, -80, 120, -120];
        const double Good = 45; // seconds: what lasts that long is not changed any more
        readonly Dictionary<int, List<double>> _got = [];
        public IEnumerable<(int Shift, double Best, int Rounds)> Seen => _got.Select(g => (g.Key, g.Value.Max(), g.Value.Count));
        double Worth(int shift) => _got[shift].Average();

        public int Next()
        {
            if (_got.Count > 0 && _got.Keys.MaxBy(Worth) is var best && Worth(best) >= Good) return best;
            foreach (int f in First) if (!_got.ContainsKey(f)) return f;
            var order = _got.Keys.OrderByDescending(Worth).ToList();
            // Between the best and its better neighbour lies perhaps something better still.
            foreach (int step in new[] { 20, 10 })
                if (_got[order[0]].Count >= (step == 20 ? 1 : 2))
                    foreach (int near in new[] { order[0] - step, order[0] + step }) if (!_got.ContainsKey(near)) return near;
            return order.Take(3).OrderBy(k => _got[k].Count - (k == order[0] ? 1 : 0)).First(); // luck plays a part: the best three get more rounds, the best one most
        }
        public void Add(int shift, double seconds) { if (!_got.TryGetValue(shift, out var l)) _got[shift] = l = []; l.Add(seconds); }
    }

    /// <summary>
    /// Runs the rules on the real screen until the picture stands still, the time is over, the user stops or another window comes to the front.
    /// With `again` it starts the game with that key, and once more after every end, and finds the best timing on the way.
    /// </summary>
    public static string Play(IReadOnlyList<Rule> rules, int maxMs, int stillMs, CancellationToken ct, ushort again = 0, Action<string>? tell = null)
    {
        nint window = Native.GetForegroundWindow();
        if (again == 0) return Round(ref rules, window, maxMs, stillMs, 0, ct).Text;
        var clock = Stopwatch.StartNew();
        var tuner = new Tuner();
        var rounds = new List<(int Shift, double Seconds)>();
        bool timed = rules.Any(r => r.Edge.Length > 0);
        string text = "";
        IReadOnlyList<Rule>? placed = null; // with the zones at the nose
        while (clock.ElapsedMilliseconds < maxMs && !ct.IsCancellationRequested)
        {
            int shift = timed ? tuner.Next() : 0;
            IReadOnlyList<Rule> now = (placed ?? rules).Select(r => r.Edge.Length > 0 ? r with { Lead = Math.Max(0, r.Lead + shift) } : r).ToList();
            // A round that goes well may end in peace.
            var (seconds, over, said) = Round(ref now, window, (int)(maxMs - clock.ElapsedMilliseconds) + maxMs / 2, stillMs, again, ct, look: placed == null);
            if (placed == null && seconds > 2) placed = rules.Zip(now, (r, n) => r with { Zone = n.Zone }).ToList();
            text = said;
            if (over || seconds >= 10) { rounds.Add((shift, seconds)); tuner.Add(shift, seconds); } // a round that was broken off at once says nothing
            if (!over) break;
            tell?.Invoke(Lang.T($"Partita {rounds.Count}: {seconds:0} s, la migliore {rounds.Max(r => r.Seconds):0} s", $"Round {rounds.Count}: {seconds:0} s, best {rounds.Max(r => r.Seconds):0} s"));
        }
        if (rounds.Count == 0) return text;
        string shifts = timed ? $" By shift of your milliseconds, best round: {string.Join(", ", tuner.Seen.OrderByDescending(t => t.Best).Select(t => $"{t.Shift:+0;-0;0} ms {t.Best:0} s"))}." : "";
        return $"{rounds.Count} rounds, seconds: {string.Join(' ', rounds.Select(r => $"{r.Seconds:0}"))}.{shifts} Last round: {text}";
    }

    static (double Seconds, bool Over, string Text) Round(ref IReadOnlyList<Rule> rules, nint window, int maxMs, int stillMs, ushort start, CancellationToken ct, bool look = true)
    {
        var eyes = new Reflexes(rules);
        var a = eyes.Area;
        var front = Native.FrontArea();
        if (Native.GetForegroundWindow() != window) return (0, false, "another window came to the front");
        if (a.L < front.L || a.T < front.T || a.R > front.R || a.B > front.B) throw new InvalidOperationException("a zone lies outside the window in front");
        // Whether the game still runs shows around the zones, too: they can be empty for seconds.
        var around = new Native.RECT { L = Math.Max(front.L, a.L - a.W / 3 - 60), T = Math.Max(front.T, a.T - a.H / 2 - 60), R = Math.Min(front.R, a.R + a.W / 3 + 60), B = Math.Min(front.B, a.B + a.H / 2 + 60) };
        var clock = Stopwatch.StartNew();
        double moved = -1;
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var still = Task.Run(() =>
        {
            byte[]? before = null;
            while (!end.Token.WaitHandle.WaitOne(200))
            {
                byte[] now = Screen.Grab(around, around.W, around.H, smooth: false);
                if (before != null && Engine.Moved(before, now)) Volatile.Write(ref moved, clock.Elapsed.TotalMilliseconds);
                before = now;
            }
        });
        int looks = 0, fired = 0, pushed = 0, before0 = 0;
        var noses = look ? rules.Select(r => r.Act == "jump" ? new Nose(r, front) : null).ToList() : [];
        var (drawn, shown, tries) = (rules, rules, 0);
        double ran = -1; // since when the game runs
        string placed = "";
        string? reel = Environment.GetEnvironmentVariable("OPUSDIVE_FILM"); // development: a folder for the last pictures of every round
        var film = reel != null ? new Queue<(double Ms, byte[] Px)>() : null;
        bool over = false;
        string why = "the time was over";
        double ms = 0;
        try
        {
            while ((ms = clock.Elapsed.TotalMilliseconds) < maxMs)
            {
                if (ct.IsCancellationRequested) { why = "stopped"; break; }
                if (Native.GetForegroundWindow() != window) { why = "another window came to the front"; break; }
                double at = Volatile.Read(ref moved);
                // Start the game, and try again when nothing came of it.
                if (start != 0 && ms > 500 + pushed * 1500 && (pushed == 0 || at < 0 || ms - at > 1000 && fired == 0) && pushed < 5) { Native.Hold([start], 50, ct); pushed++; continue; }
                if (at < 0 && ms > Math.Max(10000, stillMs)) { why = "nothing moved at all: is the game started, are the zones right?"; break; }
                if (at >= 0 && ms - at > stillMs && (start == 0 || pushed >= 5 || fired > 0)) { why = "the picture stands still: the game is probably over"; over = true; ms = at; break; }
                if (at >= 0 && ran < 0) ran = ms;
                // The hero often begins with a jump, and the first things take a while to come: look for it in between.
                // One that dies and starts anew every two seconds is hard to find in one second: four more tries for a hero deep in the zone.
                if (noses.Count > 0 && ran >= 0 && ms - ran > 700 + 1000 * tries)
                {
                    if (ms - ran < 1700 + 1000 * tries) { foreach (var n in noses) n?.See(Screen.Grab(n.Area, n.Area.W, n.Area.H, smooth: false), ms); }
                    else
                    {
                        bool first = tries++ == 0, other = false;
                        var found = noses.Select(n => n?.Deep()).ToList();
                        bool deep = found.Any(z => z != null);
                        rules = rules.Select((r, i) => (found[i] ?? (first ? noses[i]?.Zone() : null)) is { } z ? AboveGround(r with { Zone = z }, front) : first ? AboveGround(r, front) : r).ToList();
                        placed = "";
                        for (int i = 0; i < rules.Count; i++)
                        {
                            if (!rules[i].Zone.Equals(shown[i].Zone)) other = true;
                            if (!rules[i].Zone.Equals(drawn[i].Zone)) placed += $" Zone {i + 1} now fits the hero, {Math.Abs(rules[i].Zone.L - drawn[i].Zone.L) + Math.Abs(rules[i].Zone.R - drawn[i].Zone.R) + Math.Abs(rules[i].Zone.T - drawn[i].Zone.T) + Math.Abs(rules[i].Zone.B - drawn[i].Zone.B)} pixels off yours.";
                        }
                        shown = rules;
                        if (deep || tries >= 5) noses.Clear();
                        else noses = drawn.Select(r => r.Act == "jump" ? new Nose(r, front) : null).ToList();
                        if (other) { eyes.Release(Native.Press); before0 += eyes.Fired; (eyes, fired) = (new(rules), 0); a = eyes.Area; }
                    }
                }
                byte[] px = Screen.Grab(a, a.W, a.H, smooth: false);
                // While the hero is looked for the first time, nothing is pressed: one that jumps all the time is not found.
                eyes.See(px, clock.Elapsed.TotalMilliseconds, noses.Count > 0 && tries == 0 ? (_, _) => { } : Native.Press, (x, y) =>
                {
                    if (Native.WindowAt(x, y) != window) return; // something else lies on top
                    Native.Tap(x, y);
                });
                looks++;
                if (film != null) { film.Enqueue((clock.Elapsed.TotalMilliseconds, Screen.Grab(around, around.W, around.H, smooth: false))); if (film.Count > 290) film.Dequeue(); }
                if (eyes.Fired != fired) { fired = eyes.Fired; Volatile.Write(ref moved, clock.Elapsed.TotalMilliseconds); }
                Thread.Sleep(0);
            }
        }
        finally { eyes.Release(Native.Press); end.Cancel(); still.Wait(); }
        if (film != null)
        {
            string stamp = DateTime.Now.ToString("HHmmss");
            foreach (var (at, px) in film.Where(f => f.Ms < ms + 60)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(reel!, $"{stamp}_{around.W}x{around.H}_{at - ms:0}.bgrx"), px);
        }
        return (ms / 1000, over && fired + before0 > 0, $"{why}. Ran {ms / 1000:0.0} s, {looks / Math.Max(0.1, clock.Elapsed.TotalSeconds):0} looks per second.{placed} {eyes.Report(ms)}");
    }
}
