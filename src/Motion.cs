using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpusDive;

/// <summary>Something that moves: middle, size, speed per second, in pixels of the screenshot.</summary>
sealed record Mover(double X, double Y, double Vx, double Vy, int W, int H, uint Color);

/// <summary>
/// Claude gets still pictures only. To work out from several of them what moves where, it has to think for seconds; told in words, it answers at once.
/// This class finds the moving things in the last half second and measures them. It knows only pixels and time, so it can be tested without a screen.
/// </summary>
static class Motion
{
    const int Scale = 2; // the frames are half as large as the screenshot

    static int Far(uint a, uint b) => Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a & 255) - (int)(b & 255));

    /// <summary>The moving things in frames of one size, oldest first. `times` in milliseconds.</summary>
    public static List<Mover> Find(IReadOnlyList<uint[]> frames, IReadOnlyList<double> times, int w, int h) => Find(frames, times, w, h, out _);

    /// <summary>`ground`: how the whole picture scrolls, in pixels of the screenshot per second; zero when it stands.</summary>
    public static List<Mover> Find(IReadOnlyList<uint[]> frames, IReadOnlyList<double> times, int w, int h, out (double X, double Y) ground)
    {
        var all = Find(frames, times, w, h, out var camera, out bool lost);
        ground = lost ? (0, 0) : (camera.X * Scale, camera.Y * Scale);
        return all;
    }

    static List<Mover> Find(IReadOnlyList<uint[]> frames, IReadOnlyList<double> times, int w, int h, out (double X, double Y) camera, out bool lost)
    {
        (camera, lost) = ((0, 0), false); // camera: how the ground moves, in pixels of these frames per second
        var found = new List<Mover>();
        if (frames.Count < 5) return found;
        uint[] now = frames[^1], old = frames[0];
        var diff = new bool[w * h];
        int changed = 0;
        for (int i = 0; i < now.Length; i++) if (now[i] != old[i] && Far(now[i], old[i]) > 60) { diff[i] = true; changed++; }
        int atX = 0, atY = 0; // where the ground of the oldest frame has gone since
        var plain = new HashSet<uint>(); // the colours the scrolling ground is made of
        if (changed > w * h / 4)
        {
            // The whole picture moves. When it simply scrolls, take that away and look at what moves in a different way.
            if (Scrolled(frames, w, h) is not { } shift) return found; // a video, another window, a turning camera
            (atX, atY) = shift[0];
            double span = (times[^1] - times[0]) / 1000;
            if (span <= 0) return found;
            camera = (atX / span, atY / span);
            Array.Clear(diff);
            changed = 0;
            int half = frames.Count / 2;
            var often = new Dictionary<uint, int>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Ground that something has just left differs from some frames only; the thing itself from all.
                    bool before = Other(old, x - atX, y - atY, now[y * w + x]), between = Other(frames[half], x - shift[half].X, y - shift[half].Y, now[y * w + x]);
                    if (before && between) { diff[y * w + x] = true; changed++; }
                    else if (!before && !between) { uint c = now[y * w + x] & 0xE0E0E0; often[c] = often.GetValueOrDefault(c) + 1; }
                }
            if (changed > w * h / 4) { lost = true; return found; }
            foreach (var (c, n) in often) if (n > w * h / 50) plain.Add(c);

            // Not this colour there, nor one pixel beside it: scrolling is not counted finer than that.
            bool Other(uint[] f, int x, int y, uint c)
            {
                if (x < 1 || y < 1 || x >= w - 1 || y >= h - 1) return false;
                int p = y * w + x;
                return Far(c, f[p]) > 60 && Far(c, f[p - 1]) > 60 && Far(c, f[p + 1]) > 60 && Far(c, f[p - w]) > 60 && Far(c, f[p + w]) > 60;
            }
        }
        bool scrolls = atX != 0 || atY != 0;
        bool[] seen = new bool[w * h], taken = new bool[w * h];
        var todo = new Stack<int>();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < diff.Length; i++)
        {
            if (!diff[i] || seen[i]) continue;
            if (clock.ElapsedMilliseconds > 60) break; // too much going on
            // A changed patch: the thing, and the place it has left.
            var patch = new List<int>();
            int l = w, r = 0, t = h, b = 0;
            todo.Push(i); seen[i] = true;
            while (todo.Count > 0)
            {
                int p = todo.Pop(), x = p % w, y = p / w;
                patch.Add(p);
                l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                for (int v = Math.Max(0, y - 1); v <= Math.Min(h - 1, y + 1); v++)
                    for (int u = Math.Max(0, x - 1); u <= Math.Min(w - 1, x + 1); u++)
                        if (diff[v * w + u] && !seen[v * w + u]) { seen[v * w + u] = true; todo.Push(v * w + u); }
            }
            if (patch.Count < 12) continue;
            // The commonest colour around it is the ground; what differs from that is the thing.
            var ring = new Dictionary<uint, int>();
            for (int x = Math.Max(0, l - 2); x <= Math.Min(w - 1, r + 2); x++)
                foreach (int y in new[] { Math.Max(0, t - 2), Math.Min(h - 1, b + 2) }) { uint c = now[y * w + x] & 0xF0F0F0; ring[c] = ring.GetValueOrDefault(c) + 1; }
            uint behind = ring.MaxBy(k => k.Value).Key | 0x080808;
            // Things of different colours that touch are taken apart; parts of one thing move alike and come together again at the end.
            foreach (int from in patch)
            {
            if (taken[from] || Far(now[from], behind) <= 90 || plain.Contains(now[from] & 0xE0E0E0)) continue;
            var body = new HashSet<int> { from };
            todo.Push(from);
            while (todo.Count > 0 && body.Count < 20000)
            {
                int p = todo.Pop(), x = p % w;
                if (x > 0) Reach(p - 1, p);
                if (x < w - 1) Reach(p + 1, p);
                Reach(p - w, p); Reach(p + w, p);
            }
            todo.Clear();
            foreach (int p in body) taken[p] = true;
            void Reach(int q, int p) { if (q >= 0 && q < now.Length && !taken[q] && Far(now[q], behind) > 90 && Far(now[q], now[p]) < 60 && body.Add(q)) todo.Push(q); }
            if (body.Count is < 12 or > 8000) continue;
            int L = body.Min(p => p % w), R = body.Max(p => p % w), T = body.Min(p => p / w), B = body.Max(p => p / w), bw = R - L + 1, bh = B - T + 1;
            if (bw > 200 || bh > 200) continue;
            // It stands still, and only something else has passed over it.
            uint[] lately = frames[^4];
            if (!scrolls && body.Count(p => Far(now[p], lately[p]) > 60) < Math.Max(3, body.Count / 50)) continue;

            // Follow its picture back in time, a little further in the first steps, when its speed is not known yet.
            var path = new List<(double Ms, double X, double Y)> { (times[^1], L, T) };
            int px = L, py = T, gx = 0, gy = 0, step = Math.Max(1, Math.Min(bw, bh) / 10);
            for (int k = frames.Count - 2; k >= 0; k--)
            {
                long best = long.MaxValue;
                int bx = px, by = py, reach = path.Count < 3 ? 24 : 8;
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int u = px + gx + dx, v = py + gy + dy;
                        if (u < 0 || v < 0 || u + bw > w || v + bh > h) continue;
                        long sum = Math.Abs(dx) + Math.Abs(dy);
                        for (int y = 0; y < bh && sum < best; y += step)
                            for (int x = 0; x < bw; x += step) sum += Far(now[(T + y) * w + L + x], frames[k][(v + y) * w + u + x]);
                        if (sum < best) (best, bx, by) = (sum, u, v);
                    }
                if (best > (long)(bw / step + 1) * (bh / step + 1) * 90) break; // it was not there yet, or looked different
                (gx, gy, px, py) = (bx - px, by - py, bx, by);
                path.Add((times[k], bx, by));
            }
            if (path.Count < 5) continue;
            // Only the newest stretch in one direction: after a bounce the old speed means nothing.
            int keep = path.Count;
            for (int k = 2; k < path.Count; k++)
            {
                var (a, m, z) = (path[0], path[k / 2], path[k]);
                double early = Math.Max(1, m.Ms - z.Ms), late = Math.Max(1, a.Ms - m.Ms);
                double turn = Math.Abs((a.X - m.X) / late - (m.X - z.X) / early) + Math.Abs((a.Y - m.Y) / late - (m.Y - z.Y) / early);
                if (k >= 6 && turn > 0.12) { keep = Math.Max(5, k / 2 + 1); break; }
            }
            var fit = path.Take(keep).ToList();
            double mt = fit.Average(p => p.Ms), mx = fit.Average(p => p.X), my = fit.Average(p => p.Y), den = fit.Sum(p => (p.Ms - mt) * (p.Ms - mt));
            if (den <= 0) continue;
            double vx = fit.Sum(p => (p.Ms - mt) * (p.X - mx)) / den * 1000 * Scale, vy = fit.Sum(p => (p.Ms - mt) * (p.Y - my)) / den * 1000 * Scale;
            if (Math.Abs(vx) + Math.Abs(vy) < 20) continue;
            if (scrolls && Math.Abs(vx - camera.X * Scale) + Math.Abs(vy - camera.Y * Scale) < 40) continue; // part of the ground
            found.Add(new(L + R + 1, T + B + 1, vx, vy, bw * Scale, bh * Scale, now[(T + B) / 2 * w + (L + R) / 2] & 0xFFFFFF));
            if (found.Count > 40) return []; // rain, snow, a scrolling page: no list helps
            }
        }
        return Join(found);
    }

    /// <summary>How far the ground has scrolled from the oldest frame to the newest: the shift that most of the picture agrees on, step by step. Null when there is none.</summary>
    static (int X, int Y)[]? Scrolled(IReadOnlyList<uint[]> frames, int w, int h)
    {
        const int Reach = 24;
        var shift = new (int X, int Y)[frames.Count];
        int x = 0, y = 0, gx = 0, gy = 0;
        for (int k = frames.Count - 1; k > 0; k--)
        {
            uint[] a = frames[k], b = frames[k - 1];
            // Points with an edge: on a plain area every shift looks right.
            var points = new List<int>();
            for (int v = Reach + 2; v < h - Reach - 2 && points.Count < 1500; v += 7)
                for (int u = Reach + 2 + v % 5; u < w - Reach - 2; u += 5)
                    if (Far(a[v * w + u], a[v * w + u + 1]) > 40 || Far(a[v * w + u], a[(v + 1) * w + u]) > 40) points.Add(v * w + u);
            if (points.Count < 60) return null;
            int step = Math.Max(1, points.Count / 300), most = 0, bx = 0, by = 0, tried = (points.Count + step - 1) / step, reach = k == frames.Count - 1 ? Reach : 6;
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int sx = gx + dx, sy = gy + dy, hits = 0;
                    if (Math.Abs(sx) > Reach || Math.Abs(sy) > Reach) continue;
                    for (int i = 0; i < points.Count; i += step)
                    {
                        int p = points[i], q = p - sy * w - sx;
                        if (Far(a[p], b[q]) < 40 && Far(a[p + 1], b[q + 1]) < 40 && Far(a[p + w], b[q + w]) < 40) hits++;
                    }
                    if (hits > most || hits == most && Math.Abs(dx) + Math.Abs(dy) < Math.Abs(bx - gx) + Math.Abs(by - gy)) (most, bx, by) = (hits, sx, sy);
                }
            if (most < tried * 0.6) return null;
            (gx, gy) = (bx, by);
            x += bx; y += by;
            shift[k - 1] = (x, y);
        }
        return x == 0 && y == 0 ? null : shift;
    }

    /// <summary>Parts that touch and move alike are one thing; it gets the colour of the largest part.</summary>
    static List<Mover> Join(List<Mover> parts)
    {
        var all = parts.OrderByDescending(p => p.W * p.H).ToList();
        for (int i = 0; i < all.Count; i++)
            for (int k = i + 1; k < all.Count; k++)
            {
                Mover a = all[i], b = all[k];
                if (Math.Abs(a.Vx - b.Vx) + Math.Abs(a.Vy - b.Vy) > 40 || Math.Abs(a.X - b.X) > (a.W + b.W) / 2.0 + 8 || Math.Abs(a.Y - b.Y) > (a.H + b.H) / 2.0 + 8) continue;
                double l = Math.Min(a.X - a.W / 2.0, b.X - b.W / 2.0), r = Math.Max(a.X + a.W / 2.0, b.X + b.W / 2.0), t = Math.Min(a.Y - a.H / 2.0, b.Y - b.H / 2.0), d = Math.Max(a.Y + a.H / 2.0, b.Y + b.H / 2.0);
                all[i] = a with { X = (l + r) / 2, Y = (t + d) / 2, W = (int)(r - l), H = (int)(d - t) };
                all.RemoveAt(k);
                k = i; // it is larger now: look again
            }
        return all.Count > 12 ? [] : all;
    }

    static readonly string[] Names = ["red", "orange", "yellow", "green", "blue", "white", "black"];
    static string Name(uint c) => Names.FirstOrDefault(n => Reflexes.Is(c, n)) ?? $"#{c:x6}";

    /// <summary>The largest few, in the order of their numbers m1, m2, …</summary>
    public static List<Mover> Pick(List<Mover> movers) => [.. movers.OrderByDescending(m => m.W * m.H).Take(8)];

    /// <summary>In words, with no more numbers than Claude needs to tell them apart in the picture: with speeds to reckon with, it starts to reckon, and is late.</summary>
    public static string Describe(List<Mover> picked, int w = 0, int h = 0, (double X, double Y) ground = default)
    {
        string scroll = "";
        if (w > 0 && Math.Abs(ground.X) + Math.Abs(ground.Y) >= 40)
        {
            bool flat = Math.Abs(ground.X) >= Math.Abs(ground.Y);
            string way = flat ? ground.X < 0 ? "left" : "right" : ground.Y < 0 ? "up" : "down", from = flat ? ground.X < 0 ? "right" : "left" : ground.Y < 0 ? "bottom" : "top";
            double all = flat ? w / Math.Abs(ground.X) : h / Math.Abs(ground.Y);
            scroll = $"The picture scrolls {way}, from the {from} edge to the other in {all.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s. What is not listed as moving goes with it: from the middle it takes {(all / 2).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s.\n";
        }
        if (picked.Count == 0) return scroll;
        var sb = new StringBuilder(scroll + "Moving things this PC is following. To hit one, write click m1: the PC aims at the last moment, so do not work out where it will be.\n");
        for (int i = 0; i < picked.Count; i++)
        {
            var m = picked[i];
            double v = Math.Sqrt(m.Vx * m.Vx + m.Vy * m.Vy);
            string way = (Math.Abs(m.Vy) > v * 0.38 ? m.Vy < 0 ? "up" : "down" : "") + (Math.Abs(m.Vx) > v * 0.38 ? m.Vx < 0 ? "left" : "right" : "");
            sb.Append($"m{i + 1}: {Name(m.Color)}, {m.W}x{m.H}, near {m.X:0},{m.Y:0}, going {way} {(v < 100 ? "slowly" : v < 400 ? "at medium speed" : "fast")}{Edge(m)}\n");
        }
        return sb.ToString();

        // The time it takes is what counts for dodging, and nobody has to work it out.
        string Edge(Mover m)
        {
            if (w == 0) return "";
            double x = m.Vx > 20 ? (w - m.X) / m.Vx : m.Vx < -20 ? m.X / -m.Vx : 99, y = m.Vy > 20 ? (h - m.Y) / m.Vy : m.Vy < -20 ? m.Y / -m.Vy : 99, t = Math.Min(x, y);
            return t > 9 ? "" : $", {(x < y ? m.Vx < 0 ? "left" : "right" : m.Vy < 0 ? "top" : "bottom")} edge in {t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s";
        }
    }

    /// <summary>The same thing in a later look, `ms` after the first; null when it is gone or cannot be told from others.</summary>
    public static Mover? Again(Mover was, double ms, List<Mover> now)
    {
        double s = ms / 1000;
        var alike = now.Where(m => Far(m.Color, was.Color) < 90 && Math.Max(m.W, was.W) <= 1.6 * Math.Min(m.W, was.W) + 6 && Math.Max(m.H, was.H) <= 1.6 * Math.Min(m.H, was.H) + 6)
            // It may have bounced, but it cannot be further away than it can have gone.
            .Select(m => (Thing: m, Off: Math.Abs(m.X - was.X - was.Vx * s) + Math.Abs(m.Y - was.Y - was.Vy * s), Gone: Math.Sqrt(Math.Pow(m.X - was.X, 2) + Math.Pow(m.Y - was.Y, 2))))
            .Where(m => m.Gone <= Math.Sqrt(was.Vx * was.Vx + was.Vy * was.Vy) * s * 1.5 + 60).OrderBy(m => m.Off).ToList();
        return alike.Count == 0 ? null : alike[0].Thing;
    }
}

/// <summary>
/// Looks at the screen 30 times a second in the background and keeps the last half second. While a blocked app is in sight it keeps nothing:
/// its colours and movements must not reach Claude in words either.
/// </summary>
sealed class Eye : IDisposable
{
    const int Keep = 16, Every = 33;
    readonly object _lock = new();
    readonly List<(double Ms, uint[] Px)> _frames = [];
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Thread _thread;
    readonly List<(double Ms, uint[] Px, int W)> _film = []; // small pictures of the last moments
    double _filmed = -1000;
    volatile bool _stop;
    Native.RECT _area;
    int _w, _h;

    public Eye()
    {
        _thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "eye" };
        _thread.Start();
    }

    void Loop()
    {
        double check = -1000;
        while (!_stop)
        {
            double at = _clock.Elapsed.TotalMilliseconds;
            try
            {
                if (at - check > 200)
                {
                    check = at;
                    var area = Native.MonitorOf(Native.GetForegroundWindow());
                    bool hidden = Blocked.Areas().Hide.Count > 0;
                    lock (_lock)
                    {
                        if (hidden || (area.L, area.T, area.R, area.B) != (_area.L, _area.T, _area.R, _area.B)) { _frames.Clear(); _film.Clear(); }
                        double s = Math.Min(1.0, 1280.0 / Math.Max(area.W, area.H)) / 2; // half of what Screen.Capture makes
                        (_area, _w, _h) = (area, Math.Max(1, (int)(area.W * s)), Math.Max(1, (int)(area.H * s)));
                    }
                    if (hidden) { Thread.Sleep(100); continue; }
                }
                uint[] px = MemoryMarshal.Cast<byte, uint>(Screen.Grab(_area, _w, _h, smooth: false)).ToArray();
                lock (_lock) { _frames.Add((at, px)); if (_frames.Count > Keep) _frames.RemoveAt(0); }
                if (Film.On && at - _filmed >= Film.Every)
                {
                    // These may be shown to Claude: look for blocked apps before and after each one.
                    _filmed = at;
                    var (w, h) = Film.Small(_w * 2, _h * 2);
                    bool hidden = Blocked.Areas().Hide.Count > 0;
                    uint[] small = hidden ? [] : MemoryMarshal.Cast<byte, uint>(Screen.Grab(_area, w, h, smooth: true)).ToArray();
                    hidden = hidden || Blocked.Areas().Hide.Count > 0;
                    lock (_lock) { if (hidden) { _film.Clear(); _frames.Clear(); } else { _film.Add((at, small, w)); if (_film.Count > Film.Count) _film.RemoveAt(0); } }
                }
            }
            catch (InvalidOperationException) { Thread.Sleep(200); } // locked screen
            int rest = Every - (int)(_clock.Elapsed.TotalMilliseconds - at);
            if (rest > 0) Thread.Sleep(rest);
        }
    }

    List<Mover> _told = []; // what Claude knows as m1, m2, …
    double _toldAt;

    (List<Mover> Movers, double At, (double X, double Y) Ground)? See()
    {
        if (Blocked.Areas().Hide.Count > 0) return null;
        List<(double Ms, uint[] Px)> f;
        int w, h;
        lock (_lock) (f, w, h) = ([.. _frames], _w, _h);
        if (f.Count < 5 || _clock.Elapsed.TotalMilliseconds - f[^1].Ms > 250 || f.Any(x => x.Px.Length != w * h)) return null;
        var movers = Motion.Find([.. f.Select(x => x.Px)], [.. f.Select(x => x.Ms)], w, h, out var ground);
        return (movers, f[^1].Ms, ground);
    }

    /// <summary>What moves right now, in words for Claude; empty when nothing does or nothing may be told.</summary>
    public string Look()
    {
        (_told, _toldAt, var ground) = See() is { } s ? (Motion.Pick(s.Movers), s.At, s.Ground) : ([], 0, default);
        return Motion.Describe(_told, _w * 2, _h * 2, ground);
    }

    /// <summary>The last moments as small pictures, and how long ago they were; empty when nothing moved or nothing may be shown.</summary>
    public (List<uint[]> Px, List<double> Ago) Recent()
    {
        if (!Film.On || Blocked.Areas().Hide.Count > 0) return ([], []);
        lock (_lock)
        {
            double now = _clock.Elapsed.TotalMilliseconds;
            if (_film.Count < Film.Count || now - _film[^1].Ms > 2 * Film.Every + 100 || _film.Any(f => f.W != _film[0].W) || !Film.Moves([.. _film.Select(f => f.Px)])) return ([], []);
            return ([.. _film.Select(f => f.Px)], [.. _film.Select(f => now - f.Ms)]);
        }
    }

    /// <summary>Where thing number `n` is at this moment, on the screen; null when it is gone.</summary>
    public (int X, int Y)? Aim(int n)
    {
        if (n < 1 || n > _told.Count || See() is not { } s || Motion.Again(_told[n - 1], s.At - _toldAt, s.Movers) is not { } m) return null;
        double late = (_clock.Elapsed.TotalMilliseconds - s.At + 12) / 1000; // since that frame, and until the click arrives
        double x = (m.X + m.Vx * late) / (_w * 2), y = (m.Y + m.Vy * late) / (_h * 2);
        return x is < 0 or > 1 || y is < 0 or > 1 ? null : (_area.L + (int)(x * _area.W), _area.T + (int)(y * _area.H));
    }

    public void Dispose() { _stop = true; _thread.Join(300); }
}
