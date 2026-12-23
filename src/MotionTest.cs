using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpusDive;

/// <summary>Development: things that move over a made-up game picture. Checks the tracker, and whether its words help Claude to hit a moving target.</summary>
static class MotionTest
{
    const int W = 1280, H = 720;
    static readonly bool Show = Environment.GetEnvironmentVariable("OPUSDIVE_TRACE") == "1";
    sealed record Ball(double X, double Y, double Vx, double Vy, int Size, uint Color, bool Round);

    /// <summary>The picture `ms` after the start: a soft pattern, a score bar, things that stand still, things that move and bounce off the edges.</summary>
    static uint[] Paint(List<Ball> balls, double ms, int seed)
    {
        var px = new uint[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) { uint g = (uint)(46 + (x / 40 + y / 40) % 2 * 8 + y * 14 / H); px[y * W + x] = g << 16 | (g + 6) << 8 | g + 16; }
        Fill(20, 16, 200 + (int)(ms / 40) % 120, 18, 0x9A9A40, false);
        var rnd = new Random(seed);
        for (int i = 0; i < 6; i++) Fill(rnd.Next(60, W - 120), rnd.Next(80, H - 100), 50, 50, 0x6E5A78, i % 2 == 0);
        foreach (var b in balls) { var (x, y) = At(b, ms); Fill((int)Math.Round(x - b.Size / 2.0), (int)Math.Round(y - b.Size / 2.0), b.Size, b.Size, b.Color, b.Round); }
        return px;
        void Fill(int l, int t, int w, int h, uint c, bool round)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double dx = (x + 0.5) * 2 / w - 1, dy = (y + 0.5) * 2 / h - 1;
                    if (round && dx * dx + dy * dy > 1 || l + x < 0 || t + y < 0 || l + x >= W || t + y >= H) continue;
                    px[(t + y) * W + l + x] = c;
                }
        }
    }

    static (double X, double Y) At(Ball b, double ms) => (Bounce(b.X + b.Vx * ms / 1000, b.Size / 2.0, W - b.Size / 2.0), Bounce(b.Y + b.Vy * ms / 1000, 50 + b.Size / 2.0, H - b.Size / 2.0));
    static double Bounce(double v, double lo, double hi) { double span = hi - lo, m = ((v - lo) % (2 * span) + 2 * span) % (2 * span); return lo + (m > span ? 2 * span - m : m); }

    static List<Ball> Scene(int seed)
    {
        var rnd = new Random(1000 + seed);
        uint[] colors = [0xE03030, 0x30C040, 0x3070F0];
        return [.. colors.Select((c, i) =>
        {
            double way = rnd.NextDouble() * Math.PI * 2, speed = rnd.Next(120, 420);
            return new Ball(rnd.Next(150, W - 150), 120 + i * 200 + rnd.Next(0, 80), Math.Cos(way) * speed, Math.Sin(way) * speed, rnd.Next(44, 70), c, i != 1);
        })];
    }

    static uint[] Half(uint[] px)
    {
        var small = new uint[W / 2 * (H / 2)];
        for (int y = 0; y < H / 2; y++) for (int x = 0; x < W / 2; x++) small[y * W / 2 + x] = px[y * 2 * W + x * 2];
        return small;
    }

    static (List<uint[]> Frames, List<double> Times) Filmed(List<Ball> balls, int seed, double end)
    {
        var rnd = new Random(seed);
        List<double> times = [.. Enumerable.Range(0, 16).Select(i => end - (15 - i) * 33.3 + rnd.Next(-3, 4))];
        return ([.. times.Select(t => Half(Paint(balls, t, seed)))], times);
    }

    /// <summary>The tracker alone, without a screen and without Claude. Returns how many of the three things it found, and the worst errors.</summary>
    public static (int Found, int Wrong, double Place, double Speed, double Ms) Track(int seeds)
    {
        int found = 0, wrong = 0; double place = 0, speed = 0, ms = 0;
        for (int seed = 0; seed < seeds; seed++)
        {
            var balls = Scene(seed);
            var (f, t) = Filmed(balls, seed, 600);
            var sw = Stopwatch.StartNew();
            var got = Motion.Find(f, t, W / 2, H / 2);
            ms = Math.Max(ms, seed == 0 ? 0 : sw.Elapsed.TotalMilliseconds); // the first one warms the compiler
            foreach (var b in balls)
            {
                var (x, y) = At(b, t[^1]);
                var (x0, y0) = At(b, t[^1] - 120);
                double vx = (x - x0) / 0.12, vy = (y - y0) / 0.12;
                if (Math.Abs(Math.Abs(vx) - Math.Abs(b.Vx)) + Math.Abs(Math.Abs(vy) - Math.Abs(b.Vy)) > 5) { got.RemoveAll(m => Near(m, x, y)); found++; continue; } // bounced a moment ago: nobody can know yet
                var hit = got.FirstOrDefault(m => Near(m, x, y));
                if (hit == null) { if (Show) Console.WriteLine($"  seed {seed}: missed {b.Color:x6} size {b.Size} at {x:0},{y:0} moving {vx:0},{vy:0}"); continue; }
                if (Show && Math.Abs(hit.Vx - vx) + Math.Abs(hit.Vy - vy) > 30) Console.WriteLine($"  seed {seed}: {b.Color:x6} size {b.Size} at {x:0},{y:0} moving {vx:0},{vy:0}: seen {hit}");
                found++;
                got.Remove(hit);
                place = Math.Max(place, Math.Abs(hit.X - x) + Math.Abs(hit.Y - y));
                speed = Math.Max(speed, Math.Abs(hit.Vx - vx) + Math.Abs(hit.Vy - vy));
            }
            wrong += got.Count;
            if (Show) foreach (var m in got) Console.WriteLine($"  seed {seed}: wrong {m}");
        }
        return (found, wrong, place, speed, ms);
        static bool Near(Mover m, double x, double y) => Math.Abs(m.X - x) + Math.Abs(m.Y - y) < 24;
    }

    /// <summary>What the small pictures under the screenshot would show at time `end`.</summary>
    static List<uint[]> Strip(Func<double, uint[]> paint, double end, out List<double> ago)
    {
        ago = [.. Enumerable.Range(0, Film.Count).Select(i => (double)(Film.Count - i) * Film.Every)];
        var (sw, sh) = Film.Small(W, H);
        return [.. ago.Select(a => Shrink(paint(end - a), sw, sh))];
    }

    static uint[] Shrink(uint[] px, int sw, int sh)
    {
        var small = new uint[sw * sh];
        for (int y = 0; y < sh; y++)
            for (int x = 0; x < sw; x++)
            {
                int l = x * W / sw, r = Math.Max(l + 1, (x + 1) * W / sw), t = y * H / sh, b = Math.Max(t + 1, (y + 1) * H / sh), n = (r - l) * (b - t), cr = 0, cg = 0, cb = 0;
                for (int v = t; v < b; v++) for (int u = l; u < r; u++) { uint c = px[v * W + u]; cr += (int)(c >> 16 & 255); cg += (int)(c >> 8 & 255); cb += (int)(c & 255); }
                small[y * sw + x] = (uint)(cr / n) << 16 | (uint)(cg / n) << 8 | (uint)(cb / n);
            }
        return small;
    }

    // ------------------------------------------------------------------ lanes: which block comes last?

    sealed record Lane(double X, double V); // at time 0, and pixels per second to the left
    const double Now = 900, Hero = 170;

    /// <summary>Three blocks fly at a hero over a ground that scrolls, so the tracker has nothing to say. The nearest is not the first to arrive, the farthest not the last.</summary>
    static (List<Lane> Lanes, int Last) Lanes(int seed)
    {
        for (var rnd = new Random(7000 + seed); ;)
        {
            List<Lane> l = [.. Enumerable.Range(0, 3).Select(_ => { double v = rnd.Next(90, 620), at = rnd.Next(420, 1180); return new Lane(at + v * Now / 1000, v); })];
            var far = l.Select(a => a.X - a.V * Now / 1000 - Hero).ToList();
            var time = far.Select((d, i) => d / l[i].V).ToList();
            int last = time.IndexOf(time.Max());
            if (last != far.IndexOf(far.Max()) && time.Max() - time.Where((_, i) => i != last).Max() > 0.7 && far.Max() - far[last] > 60) return (l, last + 1);
        }
    }

    static uint[] PaintLanes(List<Lane> lanes, double ms)
    {
        var px = new uint[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) px[y * W + x] = ((x + (int)(ms * 0.3)) / 64 + y / 64) % 2 == 0 ? 0x204028u : 0x3C7848u;
        void Box(double cx, double cy, int s, uint c) { for (int y = (int)cy - s / 2; y < cy + s / 2; y++) for (int x = (int)cx - s / 2; x < cx + s / 2; x++) if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = c; }
        Box(Hero - 40, 360, 64, 0x3070F0);
        for (int i = 0; i < 3; i++) Box(lanes[i].X - lanes[i].V * ms / 1000, 160 + i * 200, 60, 0xE03030);
        return px;
    }

    /// <summary>With and without the small pictures: how often Claude names the right lane, how long it takes, what it costs.</summary>
    /// <summary>The tracker over a scrolling ground, without Claude: finds the three blocks and nothing else.</summary>
    public static (int Found, int Wrong, double Ms) TrackLanes(int seeds)
    {
        // One that moves just as the ground does cannot be told from it, and does not count.
        int found = 0, wrong = 0; double ms = 0;
        for (int seed = 0; seed < seeds; seed++)
        {
            var (lanes, _) = Lanes(seed);
            var (f, t) = Seen(lanes, seed);
            var sw = Stopwatch.StartNew();
            var got = Motion.Find(f, t, W / 2, H / 2);
            ms = Math.Max(ms, seed == 0 ? 0 : sw.Elapsed.TotalMilliseconds);
            for (int i = 0; i < 3; i++)
                if (got.FirstOrDefault(m => Math.Abs(m.Y - 160 - i * 200) < 24 && Math.Abs(m.X - (lanes[i].X - lanes[i].V * t[^1] / 1000)) < 24 && Math.Abs(m.Vx + lanes[i].V) < 40) is { } hit) { found++; got.Remove(hit); }
                else if (Math.Abs(lanes[i].V - 300) < 45) found++;
                else if (Show) Console.WriteLine($"  lanes {seed}: missed {lanes[i]}");
            wrong += got.Count;
            if (Show) foreach (var m in got) Console.WriteLine($"  lanes {seed}: wrong {m}");
        }
        return (found, wrong, ms);
    }

    static (List<uint[]> Frames, List<double> Times) Seen(List<Lane> lanes, int seed)
    {
        var rnd = new Random(seed);
        List<double> times = [.. Enumerable.Range(0, 16).Select(i => Now - (15 - i) * 33.3 + (i == 15 ? 0 : rnd.Next(-3, 4)))];
        return ([.. times.Select(t => Half(PaintLanes(lanes, t)))], times);
    }

    static async Task<string> Dodge(Func<Tier, string, IBrain> make, Tier tier, int rounds, bool strip, bool words = false)
    {
        await using var brain = make(tier, Agent.Prompt);
        int right = 0, far = 0; var delays = new List<double>(); var tokens = new List<int>();
        for (int n = -1; n < rounds; n++)
        {
            var (lanes, last) = Lanes(n + 1);
            byte[] jpeg; string more = "";
            uint[] now = PaintLanes(lanes, Now);
            if (strip) { var (px, all) = Film.Under(now, W, H, Strip(t => PaintLanes(lanes, t), Now, out var ago)); jpeg = Film.Jpeg(px, W, all); more = Film.Describe(H, ago); }
            else jpeg = Jpeg(now);
            string text = "User request: gioca. New round: three red blocks fly to the left at the blue hero, each at its own steady speed. Go to the lane whose block arrives last: key 1 (top), key 2 (middle) or key 3 (bottom). "
                + $"Write that one line only, no when and no react.\nWindow: \"Game\" (game)\nScreenshot attached: {W}x{H} pixels.\n{more}";
            if (words) { var (f, t) = Seen(lanes, n + 1); text += Motion.Describe(Motion.Pick(Motion.Find(f, t, W / 2, H / 2, out var ground)), W, H, ground); }
            var sw = Stopwatch.StartNew();
            string reply = "";
            await foreach (string s in brain.Ask(text, jpeg, default)) reply += s;
            if (n < 0) continue; // the first reply starts the session
            delays.Add(sw.Elapsed.TotalMilliseconds); tokens.Add(brain.Tokens);
            var m = System.Text.RegularExpressions.Regex.Match(reply, @"key ([123])");
            var where = lanes.Select(l => l.X - l.V * Now / 1000).ToList();
            if (m.Success && m.Groups[1].Value == last.ToString()) right++;
            if (m.Success && int.Parse(m.Groups[1].Value) - 1 == where.IndexOf(where.Max())) far++;
        }
        delays.Sort();
        return $"lanes, {(words ? "words" : strip ? "film strip" : "picture only")}: {right}/{rounds} right, {far} took the farthest, reply {delays[rounds / 2]:0} ms (median, {delays[0]:0} to {delays[^1]:0}), tokens {tokens.Average():0} on average";
    }

    static byte[] Jpeg(uint[] px)
    {
        var src = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, MemoryMarshal.AsBytes<uint>(px).ToArray(), W * 4);
        var enc = new JpegBitmapEncoder { QualityLevel = 70 };
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    public static async Task<int> Run(Func<Tier, string, IBrain> make, int rounds)
    {
        var (found, wrong, place, speed, slowest) = Track(40);
        Console.WriteLine($"tracker: {found}/120 found, {wrong} wrong, place off by at most {place:0.0} px, speed by at most {speed:0} px/s, slowest {slowest:0} ms");
        var (blocks, false2, ms2) = TrackLanes(40);
        Console.WriteLine($"over a scrolling ground: {blocks}/120 found, {false2} wrong, slowest {ms2:0} ms");
        if (rounds == 0) return found >= 114 && wrong == 0 && blocks >= 114 ? 0 : 1;
        string[] names = ["red", "green", "blue"];
        var tier = Tier.All[1] with { Effort = "low" }; // what games use
        async Task<string> Series(bool words, bool strip = false)
        {
            await using var brain = make(tier, Agent.Prompt);
            var hits = 0; var delays = new List<double>(); var tokens = new List<int>(); var off = new List<double>();
            for (int n = -1; n < rounds; n++)
            {
                int seed = 100 + n;
                var balls = Scene(seed);
                double now = 600;
                var (f, t) = Filmed(balls, seed, now);
                var told = Motion.Pick(Motion.Find(f, t, W / 2, H / 2));
                byte[] jpeg; string more = "";
                if (strip) { var (px, all) = Film.Under(Paint(balls, t[^1], seed), W, H, Strip(at => Paint(balls, at, seed), t[^1], out var ago)); jpeg = Film.Jpeg(px, W, all); more = Film.Describe(H, ago); }
                else jpeg = Jpeg(Paint(balls, t[^1], seed));
                int aim = Math.Abs(seed) % 3;
                string text = $"User request: gioca. New round: click the {names[aim]} thing, it moves. One click only, no when and no react.\nWindow: \"Game\" (game)\n"
                    + (words ? Motion.Describe(told, W, H) : "") + $"Screenshot attached: {W}x{H} pixels.\n{more}";
                var sw = Stopwatch.StartNew();
                string reply = ""; double at = 0;
                await foreach (string s in brain.Ask(text, jpeg, default))
                {
                    reply += s;
                    if (at == 0 && (reply.Contains('\n') || System.Text.RegularExpressions.Regex.IsMatch(reply, @"click (\d+ \d{2,}\D|m\d)"))) at = sw.Elapsed.TotalMilliseconds;
                }
                if (at == 0) at = sw.Elapsed.TotalMilliseconds;
                if (n < 0) continue; // the first reply starts the session
                var c = reply.Split('\n').Select(l => Parser.Parse(l, out _)).FirstOrDefault(c => c?.Verb == "click");
                var (x, y) = At(balls[aim], t[^1] + at);
                double cx = c?.X ?? 0, cy = c?.Y ?? 0;
                if (c?.Mover > 0)
                {
                    // What Eye.Aim does: look again at this moment, find the same thing, aim a little ahead.
                    var (f2, t2) = Filmed(balls, seed, t[^1] + at - 25);
                    var m = c.Mover <= told.Count ? Motion.Again(told[c.Mover - 1], t2[^1] - t[^1], Motion.Find(f2, t2, W / 2, H / 2)) : null;
                    if (m == null) c = null; else (cx, cy) = (m.X + m.Vx * 0.025, m.Y + m.Vy * 0.025);
                }
                double d = c == null ? 999 : Math.Sqrt(Math.Pow(cx - x, 2) + Math.Pow(cy - y, 2));
                if (d <= balls[aim].Size / 2.0) hits++;
                off.Add(d); delays.Add(at); tokens.Add(brain.Tokens);
            }
            delays.Sort(); off.Sort();
            return $"{(words ? "with words" : "picture only")}{(strip ? " and strip" : "")}: {hits}/{rounds} hits, off by {off[rounds / 2]:0} px (median), first line {delays[rounds / 2]:0} ms (median, {delays[0]:0} to {delays[^1]:0}), tokens {tokens.Average():0}";
        }
        // One after the other: side by side they would slow each other down.
        Console.WriteLine(await Dodge(make, tier, rounds, false, words: true));
        if (Environment.GetEnvironmentVariable("OPUSDIVE_ALL") != "1") { Console.WriteLine(await Series(true)); return 0; }
        foreach (bool strip in new[] { false, true }) Console.WriteLine(await Dodge(make, tier, rounds, strip));
        foreach (bool strip in new[] { false, true }) Console.WriteLine(await Series(true, strip));
        return 0;
    }
}
