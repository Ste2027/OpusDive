using System.Diagnostics;

namespace OpusDive;

/// <summary>
/// Plays Snake on this PC, because the game moves on several times while a model is still thinking. Claude finds the board,
/// this class looks at it about a hundred times a second and presses the arrows. It works on cells and colours, so it fits most versions of the game.
/// </summary>
sealed class Snake
{
    public readonly record struct Board(Native.RECT Area, int Cols, int Rows);

    readonly int _cols, _rows;
    readonly List<uint> _ground = [];
    bool[] _was = [];
    int _head = -1;
    uint _skin, _bait;
    bool _baited; // the colour of the food is known
    int _dir = -1, _asked = -1, _food = -1;

    public int Eaten { get; private set; }
    public int Moves { get; private set; }
    public int Length { get; private set; }
    /// <summary>Right, down, left, up: the arrow keys in the order of the directions used here.</summary>
    public static readonly ushort[] Arrows = [0x27, 0x28, 0x25, 0x26];

    public Snake(int cols, int rows) => (_cols, _rows) = (cols, rows);

    static int Far(uint a, uint b) => Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a & 255) - (int)(b & 255));

    /// <summary>The one or two colours that fill most of the board (some versions draw a chequered lawn).</summary>
    static List<uint> Ground(IEnumerable<uint> colours)
    {
        var groups = new List<(uint Colour, int Count)>();
        int all = 0;
        foreach (uint c in colours)
        {
            all++;
            int at = groups.FindIndex(g => Far(g.Colour, c) < 24);
            if (at < 0) groups.Add((c, 1)); else groups[at] = (groups[at].Colour, groups[at].Count + 1);
        }
        var top = groups.OrderByDescending(g => g.Count).ToList();
        return [.. top.Take(1).Concat(top.Skip(1).Take(1).Where(g => g.Count > all / 4)).Select(g => g.Colour)];
    }

    /// <summary>
    /// Exact edges and cell size from a rough frame around the board. `px` is BGRX. The food and the snake are one cell wide, which gives the size of a cell.
    /// `cols` and `rows` win when they are given.
    /// </summary>
    public static Board? Find(byte[] px, int w, int h, Native.RECT rough, int cols = 0, int rows = 0)
    {
        uint At(int x, int y) { int i = (y * w + x) * 4; return (uint)(px[i] | px[i + 1] << 8 | px[i + 2] << 16); }
        rough = new() { L = Math.Clamp(rough.L, 0, w - 1), T = Math.Clamp(rough.T, 0, h - 1), R = Math.Clamp(rough.R, 1, w), B = Math.Clamp(rough.B, 1, h) };
        if (rough.W < 60 || rough.H < 60) return null;
        var sample = new List<uint>();
        for (int y = rough.T + rough.H / 8; y < rough.B - rough.H / 8; y += Math.Max(1, rough.H / 60))
            for (int x = rough.L + rough.W / 8; x < rough.R - rough.W / 8; x += Math.Max(1, rough.W / 60)) sample.Add(At(x, y));
        var ground = Ground(sample);
        bool Bare(int x, int y) { uint c = At(x, y); return ground.Any(g => Far(g, c) < 30); }

        // Walk from the middle outwards while at least half of the line is ground. Thin grid lines are stepped over.
        int Edge(int from, int step, int limit, Func<int, double> bare)
        {
            int last = from;
            for (int at = from; at != limit && Math.Abs(at - last) <= 4; at += step) if (bare(at) >= 0.5) last = at;
            return last;
        }
        double Across(int y) { int n = 0, all = 0; for (int x = rough.L + rough.W / 10; x < rough.R - rough.W / 10; x += 3) { all++; if (Bare(x, y)) n++; } return n / (double)all; }
        double Down(int x) { int n = 0, all = 0; for (int y = rough.T + rough.H / 10; y < rough.B - rough.H / 10; y += 3) { all++; if (Bare(x, y)) n++; } return n / (double)all; }
        int cx = (rough.L + rough.R) / 2, cy = (rough.T + rough.B) / 2, padX = rough.W / 6, padY = rough.H / 6;
        var b = new Native.RECT
        {
            L = Edge(cx, -1, Math.Max(-1, rough.L - padX), Down), R = Edge(cx, 1, Math.Min(w, rough.R + padX), Down) + 1,
            T = Edge(cy, -1, Math.Max(-1, rough.T - padY), Across), B = Edge(cy, 1, Math.Min(h, rough.B + padY), Across) + 1,
        };
        if (b.W < 60 || b.H < 60) return null;
        if (cols > 3 && rows > 3) return new(b, cols, rows);

        // Things on the ground: the thinnest one tells the size of a cell.
        var seen = new bool[b.W * b.H];
        int thin = int.MaxValue;
        var things = new List<Native.RECT>();
        var todo = new Stack<(int, int)>();
        for (int y0 = 0; y0 < b.H; y0++)
            for (int x0 = 0; x0 < b.W; x0++)
            {
                if (seen[y0 * b.W + x0] || Bare(b.L + x0, b.T + y0)) continue;
                int l = x0, r = x0, t = y0, d = y0, n = 0;
                todo.Push((x0, y0)); seen[y0 * b.W + x0] = true;
                while (todo.TryPop(out var p))
                {
                    var (x, y) = p; n++;
                    l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); d = Math.Max(d, y);
                    foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                        if (nx >= 0 && ny >= 0 && nx < b.W && ny < b.H && !seen[ny * b.W + nx] && !Bare(b.L + nx, b.T + ny)) { seen[ny * b.W + nx] = true; todo.Push((nx, ny)); }
                }
                int side = Math.Min(r - l, d - t) + 1;
                if (side >= 6 && n >= side * side / 2) { thin = Math.Min(thin, side); things.Add(new() { L = l, T = t, R = r + 1, B = d + 1 }); }
            }
        if (thin == int.MaxValue) return null;
        // Things may be drawn a little smaller than their cell. The right size divides both sides, and leaves the same gap on both sides of every thing.
        static double Off(int from, int to, double cell)
        {
            double before = from - Math.Floor((from + 1) / cell) * cell, after = Math.Ceiling((to - 1) / cell) * cell - to;
            return Math.Abs(before - after) / cell + Math.Max(0, Math.Max(before, after) / cell - 0.25);
        }
        (double Miss, int C, int R) best = (double.MaxValue, 0, 0);
        for (int c = 4; c <= 120; c++)
        {
            double cell = b.W / (double)c;
            if (cell < thin - 1 || cell > thin * 1.45 + 2) continue;
            int rr = (int)Math.Round(b.H / cell);
            if (rr < 4) continue;
            double miss = Math.Abs(b.H / cell - rr) / rr * 10 + things.Average(t => Off(t.L, t.R, cell) + Off(t.T, t.B, b.H / (double)rr)) + (cell - thin) / thin * 0.02;
            if (miss < best.Miss) best = (miss, c, rr);
        }
        return best.C == 0 ? null : new(b, best.C, best.R);
    }

    /// <summary>Colour in the middle of every cell. Only the middle counts, so gaps, grid lines and small errors do not matter.</summary>
    public static uint[] Cells(byte[] px, int w, int h, int cols, int rows)
    {
        var cells = new uint[cols * rows];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int x0 = (int)((c + 0.3) * w / cols), x1 = Math.Max(x0 + 1, (int)((c + 0.7) * w / cols)), y0 = (int)((r + 0.3) * h / rows), y1 = Math.Max(y0 + 1, (int)((r + 0.7) * h / rows));
                int b = 0, g = 0, d = 0, n = 0;
                for (int y = y0; y < y1; y += 2) for (int x = x0; x < x1; x += 2) { int i = (y * w + x) * 4; b += px[i]; g += px[i + 1]; d += px[i + 2]; n++; }
                cells[r * cols + c] = (uint)(b / n | g / n << 8 | d / n << 16);
            }
        return cells;
    }

    bool Alike => _baited && Far(_bait, _skin) < 60;
    /// <summary>Snake rather than food? A snake can change colour towards its tail, so the nearer of the two known colours decides.</summary>
    bool Mine(uint c) => _baited && !Alike ? Far(c, _skin) < Far(c, _bait) : Far(c, _skin) < 200;

    int Step(int cell, int dir)
    {
        int x = cell % _cols + (dir == 0 ? 1 : dir == 2 ? -1 : 0), y = cell / _cols + (dir == 1 ? 1 : dir == 3 ? -1 : 0);
        return x < 0 || y < 0 || x >= _cols || y >= _rows ? -1 : y * _cols + x;
    }

    /// <summary>One look at the board. Returns the direction to press now, or -1.</summary>
    public int Look(uint[] cells)
    {
        if (_ground.Count == 0) { _ground.AddRange(Ground(cells)); _was = [.. cells.Select(Thing)]; return -1; }
        bool Thing(uint c) => _ground.All(g => Far(g, c) > 60);
        var now = Array.ConvertAll(cells, Thing);
        bool moved = false;
        if (_head < 0)
        {
            // The snake is what grows into a cell next to itself.
            for (int i = 0; i < now.Length && _head < 0; i++)
                if (now[i] && !_was[i])
                    for (int d = 0; d < 4; d++)
                        if (Step(i, d) is var from and >= 0 && _was[from] && Far(cells[i], now[from] ? cells[from] : cells[i]) < 200) { (_head, _dir, _skin, moved) = (i, (d + 2) % 4, cells[i], true); break; }
        }
        else
            for (int hop = 0; hop < 3; hop++) // a slow picture can miss a step
            {
                int next = -1;
                for (int k = 0; k < 4 && next < 0; k++)
                {
                    int d = k == 0 ? _dir : k - 1 >= _dir ? k : k - 1; // straight on first
                    if (d == (_dir + 2) % 4) continue;
                    int to = Step(_head, d);
                    if (to >= 0 && now[to] && (to == _food ? Entered(to) : !_was[to] && Mine(cells[to]))) next = d;
                }
                if (next < 0) break;
                if (Step(_head, next) == _food) { Eaten++; _food = -1; }
                _was[_head = Step(_head, next)] = true;
                (_dir, moved) = (next, true);
                Moves++;
            }
        // Food in the snake's own colour: it was eaten when new food shows up somewhere else.
        bool Entered(int food)
        {
            if (!Alike) return Mine(cells[food]);
            for (int i = 0; i < now.Length; i++) if (now[i] && !_was[i] && !Enumerable.Range(0, 4).Any(d => Step(i, d) is var n && (n == _head || n == food && food >= 0))) return true;
            return false;
        }
        _was = now;
        if (_head < 0) return -1;
        bool uneaten = _food >= 0 && _food != _head && now[_food];

        // Joined to the head is snake; anything else, or a very different colour, is food.
        var body = new bool[now.Length];
        var todo = new Queue<int>([_head]);
        body[_head] = true; Length = 1;
        while (todo.TryDequeue(out int at))
            for (int d = 0; d < 4; d++)
                if (Step(at, d) is var to and >= 0 && now[to] && !body[to] && !(uneaten && to == _food) && Mine(cells[to])) { body[to] = true; Length++; todo.Enqueue(to); }
        int food = uneaten && !body[_food] ? _food : -1;
        if (food < 0) for (int i = 0; i < now.Length; i++) if (now[i] && !body[i] && (food < 0 || Far(cells[i], _skin) > Far(cells[food], _skin))) food = i;
        bool news = food != _food;
        _food = food;
        if (food >= 0) (_bait, _baited) = (cells[food], true);
        if (moved) _asked = -1;
        if (!moved && !(news && _asked < 0)) return -1;

        int go = Choose(body);
        if (go < 0 || go == _dir) return -1;
        _asked = go;
        return go;
    }

    /// <summary>The shortest way to the food, unless it leads into a space too small to get out of.</summary>
    int Choose(bool[] body)
    {
        int Room(int from)
        {
            var seen = (bool[])body.Clone();
            var q = new Queue<int>([from]); seen[from] = true;
            int n = 0;
            while (q.TryDequeue(out int at)) { n++; for (int d = 0; d < 4; d++) if (Step(at, d) is var to and >= 0 && !seen[to]) { seen[to] = true; q.Enqueue(to); } }
            return n;
        }
        // Distances from the food, over free cells.
        var far = new int[body.Length]; Array.Fill(far, int.MaxValue);
        if (_food >= 0)
        {
            var q = new Queue<int>([_food]); far[_food] = 0;
            while (q.TryDequeue(out int at)) for (int d = 0; d < 4; d++) if (Step(at, d) is var to and >= 0 && !body[to] && far[to] == int.MaxValue) { far[to] = far[at] + 1; q.Enqueue(to); }
        }
        var ways = Enumerable.Range(0, 4).Where(d => d != (_dir + 2) % 4).Select(d => (Dir: d, To: Step(_head, d))).Where(m => m.To >= 0 && !body[m.To])
            .Select(m => (m.Dir, Far: far[m.To], Room: Room(m.To))).ToList();
        if (ways.Count == 0) return -1;
        int most = ways.Max(m => m.Room);
        var safe = ways.Where(m => m.Room >= Math.Min(most, Length + 2)).ToList();
        if (safe.Any(m => m.Far < int.MaxValue)) return safe.OrderBy(m => m.Far).ThenBy(m => m.Dir == _dir ? 0 : 1).First().Dir;
        return safe.OrderByDescending(m => m.Room).ThenBy(m => m.Dir == _dir ? 0 : 1).First().Dir;
    }

    /// <summary>Play until the snake stops moving, the user stops, or another window comes to the front.</summary>
    public static string Play(Native.RECT rough, int cols, int rows, CancellationToken ct, int maxMs = 300000)
    {
        nint window = Native.GetForegroundWindow();
        var mon = Native.MonitorOf(window);
        byte[] all = Screen.Grab(mon, mon.W, mon.H, smooth: false);
        var inside = new Native.RECT { L = rough.L - mon.L, T = rough.T - mon.T, R = rough.R - mon.L, B = rough.B - mon.T };
        if (Find(all, mon.W, mon.H, inside, cols, rows) is not { } board)
            throw new InvalidOperationException("no Snake board there. Give the corners of the playing field, and columns and rows if you can count them");
        var area = new Native.RECT { L = board.Area.L + mon.L, T = board.Area.T + mon.T, R = board.Area.R + mon.L, B = board.Area.B + mon.T };
        var snake = new Snake(board.Cols, board.Rows);
        var clock = Stopwatch.StartNew();
        long lastMove = 0, lastTry = 0;
        int seen = 0, tries = 0, looks = 0;
        while (clock.ElapsedMilliseconds < maxMs && !ct.IsCancellationRequested && Native.GetForegroundWindow() == window)
        {
            int go = snake.Look(Cells(Screen.Grab(area, area.W, area.H, smooth: false), area.W, area.H, board.Cols, board.Rows));
            looks++;
            long t = clock.ElapsedMilliseconds;
            if (snake.Moves != seen || snake._head >= 0 && lastMove == 0) { seen = snake.Moves; lastMove = t; }
            if (go >= 0) Native.Hold([Arrows[go]], 12, ct);
            else if (snake._head < 0 && t - lastTry > 450)
            {
                if (tries >= 8) throw new InvalidOperationException($"the snake does not move. Is the game started? Board seen as {board.Cols}x{board.Rows} cells");
                lastTry = t;
                Native.Hold([Arrows[new[] { 0, 3, 2, 1 }[tries++ % 4]]], 30, ct); // many versions start with the first arrow
            }
            if (lastMove > 0 && t - lastMove > 1500) break;
            ct.WaitHandle.WaitOne(3);
        }
        return $"ate {snake.Eaten}, length {snake.Length}, {snake.Moves} moves in {clock.Elapsed.TotalSeconds:0} s on {board.Cols}x{board.Rows} cells, {1000.0 * looks / clock.ElapsedMilliseconds:0} looks per second. The snake has stopped: look whether the game is over";
    }
}
