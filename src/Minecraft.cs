using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// What this PC can do by itself in Minecraft Java, so that Claude need not aim by guessing or find slots in a picture: turn by degrees, craft with the
/// recipe book, stop when hearts are lost, and hold the world still while Claude thinks. It looks at the screen and at the game's own settings file,
/// never into its memory, and it changes nothing in the game.
/// </summary>
static partial class Minecraft
{
    public static bool Is(string title) => title.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase) && !title.Contains("Launcher", StringComparison.OrdinalIgnoreCase);
    static bool Front => Is(Native.Title(Native.GetForegroundWindow()));
    /// <summary>Only a world of one's own can be paused.</summary>
    static bool Alone => Native.Title(Native.GetForegroundWindow()) is var t && Is(t) && (t.Contains("Singleplayer", StringComparison.OrdinalIgnoreCase) || t.Contains("Giocatore singolo", StringComparison.OrdinalIgnoreCase));

    // ---- settings of the game
    internal sealed record Setup(double PerDegree, int GuiScale, string Language, IReadOnlyDictionary<string, string> Keys)
    {
        public string Key(string action, string otherwise) => Keys.GetValueOrDefault(action, otherwise);
    }

    /// <summary>The settings from the lines of options.txt. One degree is 1 / (0.15 * 8 * f^3) mouse units, with f = sensitivity * 0.6 + 0.2.</summary>
    internal static Setup Parse(IEnumerable<string> options)
    {
        double sensitivity = 0.5; int scale = 0; string language = "en_us";
        var keys = new Dictionary<string, string>();
        foreach (string line in options)
        {
            int at = line.IndexOf(':');
            if (at < 0) continue;
            string name = line[..at], value = line[(at + 1)..].Trim().Trim('"');
            if (name == "mouseSensitivity" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double s)) sensitivity = Math.Clamp(s, 0, 1);
            else if (name == "guiScale" && int.TryParse(value, out int g)) scale = Math.Clamp(g, 0, 12);
            else if (name == "lang" && Regex.IsMatch(value, "^[a-z_]{2,12}$")) language = value;
            else if (name.StartsWith("key_key.") && Named(value) is { } key) keys[name[8..]] = key;
        }
        double f = sensitivity * 0.6 + 0.2;
        return new(1 / (0.15 * 8 * f * f * f), scale, language, keys);
    }

    /// <summary>"key.keyboard.left.shift" in the words of the commands; null for keys they do not have.</summary>
    internal static string? Named(string bound) => bound switch
    {
        "key.mouse.left" => "lmb", "key.mouse.right" => "rmb", "key.keyboard.left.shift" => "shift", "key.keyboard.left.control" => "ctrl", "key.keyboard.left.alt" => "alt",
        _ => bound.StartsWith("key.keyboard.") && Regex.IsMatch(bound[13..], "^([a-z0-9]|space|tab|enter|f\\d{1,2})$") ? bound[13..] : null,
    };

    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(nint process, int what, byte[] into, int size, out int needed);
    [GeneratedRegex("--gameDir\\s+(\"(?<d>[^\"]+)\"|(?<d>\\S+))")] private static partial Regex GameDir();

    /// <summary>The folder the running game was started with; the usual one when it does not say.</summary>
    static string FolderOf(nint window)
    {
        string usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
        try
        {
            using var p = Process.GetProcessById(Pid(window));
            var buffer = new byte[65536];
            // 60: the command line, as the task manager shows it. A UNICODE_STRING comes first, then its text.
            if (NtQueryInformationProcess(p.Handle, 60, buffer, buffer.Length, out _) != 0) return usual;
            string line = Encoding.Unicode.GetString(buffer, 16, Math.Min(BitConverter.ToUInt16(buffer, 0), buffer.Length - 16));
            return GameDir().Match(line) is { Success: true } m && Directory.Exists(m.Groups["d"].Value) ? m.Groups["d"].Value : usual;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return usual; }
    }

    static int Pid(nint window) { Native.GetWindowThreadProcessId(window, out uint pid); return (int)pid; }

    static (nint Window, DateTime At, Setup Setup) _setup;
    static Setup Now()
    {
        nint window = Native.GetForegroundWindow();
        if (_setup.Window == window && DateTime.Now - _setup.At < TimeSpan.FromSeconds(30)) return _setup.Setup;
        Setup s;
        try { s = Parse(File.ReadLines(Path.Combine(FolderOf(window), "options.txt"))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { s = Parse([]); }
        _setup = (window, DateTime.Now, s);
        return s;
    }

    /// <summary>What Claude is told once, at the start.</summary>
    public static string ForClaude()
    {
        if (!Front) return "";
        var s = Now();
        string use = s.Key("use", "rmb");
        return $"""
            Minecraft on this PC (read from the game's settings, so it is right where a note or a guide says otherwise):
            - aim RIGHT DOWN turns the camera by degrees: aim 90 0 is a quarter turn right, aim 0 -45 looks 45 degrees up. Use it instead of turn. The picture is about 70 degrees high
              at normal field of view: something a quarter of the picture height above the crosshair is about 18 degrees up.
            - Attack and dig: hold {s.Key("attack", "lmb")}. Use, place, open, eat: {use} (key {use} once; eating: hold {use} 1700). Inventory: key {s.Key("inventory", "e")}. Jump: {s.Key("jump", "space")}. Sneak: {s.Key("sneak", "shift")}. Run: {s.Key("sprint", "ctrl")}+{s.Key("forward", "w")}.
            - craft "Item Name" 2 makes that recipe twice through the recipe book, alone: it opens the inventory, finds, fills, takes. Never click slots for crafting.
              For what needs the 3x3 grid (tools, furnace, chest) open the crafting table first: point at it and key {use}. Write names as the game does, its language is {s.Language}
              ("Oak Planks", "Stick", "Crafting Table", "Wooden Pickaxe"). Several craft lines may follow each other. What it made is there at once: write no wait and no key escape after it, the window closes by itself at the next move.
            - Keep the button down in one long hold: the game goes on by itself with the next block behind or below. Every new hold starts its block from zero, so many short ones dig nothing.
              Add up what lies in line, up to 15000 ms: log by hand 3100 ms, with a wooden axe 1600; dirt, sand 800, grass block 950; leaves 350; planks, crafting table by hand 3900;
              stone or cobblestone with a wooden pickaxe 1200-1600, with a stone pickaxe 700-800; coal or iron ore with a stone pickaxe 1200. Stone by hand gives nothing.
              A block can be reached from 4 blocks away. What you dig drops there: walk over it.
            - Walking 4.3 blocks per second, running 5.6. In a tree dig the trunk at eye height, then below, then aim 0 -50 for the ones above.
            - 1 log gives 4 planks; 2 planks 4 sticks; crafting table 4 planks; pickaxe 3 of its material and 2 sticks, axe the same; sword 2 and 1 stick; furnace 8 cobblestone; torch 4 from 1 coal and 1 stick.
            - A good start: 6 logs first, from one or two trees. Then craft planks 5 times, two crafting tables, sticks twice. Place a table, use it, craft the wooden pickaxe, keep the other table.
              Then down to the stone: stand in the middle of a block, aim 0 90 (straight down), select the pickaxe, hold {s.Key("attack", "lmb")} 9000: you sink block by block, the earth is 3 to 5 blocks thick. If you do not sink, you stand on the edge of a neighbouring block: dig that one away too, or go down in steps (aim 0 60, dig two blocks, walk in). In the stone dig
              3 or more, also in front of you (aim 0 -60 looks ahead again), place the second table there and craft at it. Up again: take earth or stone in hand, aim 0 90, hold {s.Key("jump", "space")}+{use} 4000 builds a pillar under you.
            - In a world of its own the PC holds the game still while you think and nothing of yours runs ("Game Paused" stands at the top then), and goes on with your first line. When hearts are lost it stops
              your moves and asks you at once.
            - plan "what you have, where things are, what comes next" keeps that text for you: write it after every goal you reach. In a long game your older messages are cleared, the plan stays.

            """;
    }

    // ---- looking at the screen
    /// <summary>The inside of the game window and how many screen pixels one pixel of its interface has.</summary>
    static (Native.RECT In, int Scale) View()
    {
        var r = Native.Inside(Native.GetForegroundWindow());
        return (r, ScaleOf(r.W, r.H, Now().GuiScale));
    }

    internal static int ScaleOf(int w, int h, int wanted)
    {
        int s = 1;
        while ((wanted == 0 || s < wanted) && w / (s + 1) >= 320 && h / (s + 1) >= 240) s++;
        return s;
    }

    /// <summary>Colours of a part of the interface, one per interface pixel, as 0xRRGGBB.</summary>
    static int[,] Look(Native.RECT inside, int scale, int x, int y, int w, int h)
    {
        var area = new Native.RECT { L = inside.L + x * scale, T = inside.T + y * scale, R = inside.L + (x + w) * scale, B = inside.T + (y + h) * scale };
        byte[] px = Screen.Grab(area, w, h, smooth: false);
        var c = new int[w, h];
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) c[i, j] = px[(j * w + i) * 4 + 2] << 16 | px[(j * w + i) * 4 + 1] << 8 | px[(j * w + i) * 4];
        return c;
    }

    static bool Red(int c) => (c >> 16) > 150 && (c >> 8 & 255) < 90 && (c & 255) < 90;

    /// <summary>Half hearts from 1 to 20, or 0 when they cannot be seen: a window of the game is open, it is not a survival world, or the player is dead.</summary>
    internal static int Count(int[,] row)
    {
        int n = 0;
        for (int i = 0; i < 10; i++)
            foreach (int half in new[] { 2, 6 })
            {
                int hits = 0;
                for (int dy = 3; dy <= 5; dy++) if (Red(row[i * 8 + half, dy])) hits++;
                if (hits >= 2) n++;
            }
        return n;
    }

    public static int Hearts()
    {
        if (!Front) return 0;
        var (r, s) = View();
        int w = r.W / s, h = r.H / s;
        return Count(Look(r, s, w / 2 - 91, h - 39, 81, 9));
    }

    // ---- camera
    public static void Aim(int right, int down, CancellationToken stop)
    {
        double per = Now().PerDegree;
        Native.Turn((int)Math.Round(right * per), (int)Math.Round(down * per), stop);
    }

    // ---- holding the world still
    static bool _still;
    static readonly object Lock = new();
    static readonly ushort[] PauseKeys = [0x72, 0x1B];

    /// <summary>Pause without a menu, when nothing runs. Not when a window of the game is open: Esc would close it.</summary>
    public static void Freeze()
    {
        lock (Lock)
        {
            if (_still || !Alone || Hearts() == 0) return;
            Native.Hold(PauseKeys, 40, default);
            _still = true;
        }
    }

    /// <summary>Goes on. True when the world stood still.</summary>
    public static bool Thaw()
    {
        lock (Lock)
        {
            if (!_still) return false;
            _still = false;
            if (!Alone) return false;
            Native.Hold([0x1B], 40, default);
            Thread.Sleep(90); // the game takes the mouse back
            return true;
        }
    }

    /// <summary>The task is over: whoever comes back finds the menu of the game, not a picture that does not move.</summary>
    public static void Leave(bool stopped)
    {
        // Esc from the person has already reached the game.
        if (stopped) { _still = false; return; }
        if (!Thaw() || !Alone) return;
        Thread.Sleep(120);
        Native.Hold([0x1B], 40, default);
    }

    // ---- guard
    /// <summary>Tells when life is lost: two hearts within three seconds, or any loss when three hearts or fewer are left.</summary>
    internal sealed class Pulse
    {
        readonly Queue<(long At, int Half)> _seen = new();
        int _last, _same;
        public string? Next(int half, long now)
        {
            if (half == 0) { _same = 0; return null; }
            // The hearts blink white when hit: only what is seen twice counts.
            if (half != _last) { (_last, _same) = (half, 1); return null; }
            if (++_same < 2) return null;
            while (_seen.Count > 0 && now - _seen.Peek().At > 3000) _seen.Dequeue();
            int before = _seen.Count == 0 ? half : _seen.Max(s => s.Half);
            _seen.Enqueue((now, half));
            if (before - half < (half <= 6 ? 1 : 4)) return null;
            _seen.Clear();
            _seen.Enqueue((now, half));
            return string.Create(CultureInfo.InvariantCulture, $"You lost {(before - half) / 2.0:0.#} hearts, {half / 2.0:0.#} are left.");
        }
    }

    /// <summary>Watches the hearts until it is disposed of.</summary>
    public static IDisposable Guard(Action<string> alarm)
    {
        var end = new CancellationTokenSource();
        var pulse = new Pulse();
        _ = Task.Run(() =>
        {
            while (!end.Token.WaitHandle.WaitOne(70))
                try { if (Alone && !_still && pulse.Next(Hearts(), Environment.TickCount64) is { } text) alarm(text); }
                catch (Exception e) when (e is InvalidOperationException or IOException) { }
        });
        return new Ender(end);
    }
    sealed class Ender(CancellationTokenSource c) : IDisposable { public void Dispose() => c.Cancel(); }

    // ---- crafting
    const int Panel = 0xC6C6C6, Slot = 0x8B8B8B;
    static bool Near(int a, int b, int by = 6) => Math.Abs((a >> 16) - (b >> 16)) <= by && Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) <= by && Math.Abs((a & 255) - (b & 255)) <= by;

    /// <summary>What stands open: nothing, the inventory or a crafting table, with or without the recipe book beside it.</summary>
    internal enum Open { None, Inventory, Table }

    static (Open What, bool Book, int Left, int Top) Opened()
    {
        var (r, s) = View();
        int w = r.W / s, h = r.H / s, top = (h - 166) / 2;
        foreach (bool book in new[] { true, false })
        {
            int left = book ? 177 + (w - 376) / 2 : (w - 176) / 2;
            if (left + 176 > w) continue;
            // The plain grey between the slots: beside the rows and at the lower edge. Left of it stands no more panel.
            var c = Look(r, s, left, top, 176, 166);
            if (!Near(c[4, 90], Panel) || !Near(c[172, 90], Panel) || !Near(c[90, 162], Panel) || !Near(c[4, 40], Panel)) continue;
            // The dark box with the player's figure is in the inventory only.
            bool figure = Near(c[28, 10], 0, 12) && Near(c[72, 10], 0, 12);
            return (figure ? Open.Inventory : Open.Table, book, left, top);
        }
        return (Open.None, false, 0, top);
    }

    static void Click(int x, int y, bool shift = false)
    {
        var (r, s) = View();
        if (shift) Native.Press(0xA0, false);
        try { if (shift) Thread.Sleep(30); Native.Click(r.L + x * s + s / 2, r.T + y * s + s / 2); Thread.Sleep(60); }
        finally { if (shift) Native.Press(0xA0, true); }
    }

    static bool Until(Func<bool> there, int ms, CancellationToken stop)
    {
        for (var sw = Stopwatch.StartNew(); sw.ElapsedMilliseconds < ms && !stop.IsCancellationRequested; stop.WaitHandle.WaitOne(30)) if (there()) return true;
        return there();
    }

    /// <summary>Is there a recipe on this button, and does it lack materials?</summary>
    internal static (bool Shown, bool Red) Recipe(int[,] button)
    {
        int red = 0, light = 0;
        for (int i = 2; i < 22; i++)
            foreach (int c in new[] { button[i, 0], button[i, 1], button[0, i], button[1, i] }) if ((c >> 16) > 0x40 && (c >> 16) > 2 * (c >> 8 & 255)) red++;
        foreach (int c in new[] { button[3, 3], button[4, 3], button[3, 4], button[20, 3], button[3, 20] }) if ((c >> 8 & 255) > 0x50) light++;
        return (light >= 3, red >= 40);
    }

    /// <summary>Makes something `times` times with the recipe book. Throws with the reason when it cannot.</summary>
    public static string Craft(string name, int times, CancellationToken stop)
    {
        if (!Front) throw new InvalidOperationException("Minecraft is not in front");
        if (Opened().What == Open.None)
        {
            if (Hearts() == 0) throw new InvalidOperationException("some other window of the game is open: close it with key esc first");
            if (Parser.Parse("key " + Now().Key("inventory", "e"), out _) is not { } key) throw new InvalidOperationException("the inventory has no key");
            Native.Hold(key.Keys, 40, stop);
            if (!Until(() => Opened().What != Open.None, 1500, stop)) throw new InvalidOperationException("the inventory did not open");
        }
        var (r, s) = View();
        int w = r.W / s, h = r.H / s, book = (w - 147) / 2 - 86, top = (h - 166) / 2;
        if (w < 379) throw new InvalidOperationException("the game window is too narrow for the recipe book: make it larger or its GUI scale smaller");
        var o = Opened();
        if (!o.Book)
        {
            if (o.What == Open.Inventory) Click(o.Left + 114, h / 2 - 13); else Click(o.Left + 15, h / 2 - 40);
            if (!Until(() => Opened().Book, 1200, stop)) throw new InvalidOperationException("the recipe book did not open");
            o = Opened();
        }
        Click(book + 60, top + 20);
        Native.Chord([0xA2, 'A']);
        Native.Type(name, stop);
        stop.WaitHandle.WaitOne(250);
        // The first recipe. Its frame is red when something is missing.
        var (shown, red) = Recipe(Look(r, s, book + 11, top + 31, 25, 25));
        string table = o.What == Open.Table ? "" : " Tools and other things of the 3x3 grid need an open crafting table.";
        if (!shown) throw new InvalidOperationException($"the recipe book shows no \"{name}\": it is not known yet (it comes with its materials), or written differently in {Now().Language}.{table}");
        if (red) throw new InvalidOperationException($"not enough materials for \"{name}\".{table}");
        (int X, int Y) result = o.What == Open.Table ? (o.Left + 132, top + 43) : (o.Left + 162, top + 36);
        bool Full() { var c = Look(r, s, result.X - 7, result.Y - 7, 14, 14); int other = 0; foreach (int p in c) if (!Near(p, Slot)) other++; return other > 8; }
        int made = 0;
        for (; made < times && !stop.IsCancellationRequested; made++)
        {
            Click(book + 23, top + 43);
            if (!Until(Full, 700, stop)) break;
            Click(result.X, result.Y, shift: true);
            Native.Point(r.L + (o.Left + 88) * s, r.T + (top + 2) * s); // the slot under the pointer is drawn lighter
            // The outline of a recipe that cannot be made looks like a result, but it does not come along.
            if (!Until(() => !Full(), 700, stop)) break;
        }
        if (made == 0) throw new InvalidOperationException($"the recipe of \"{name}\" could not be made: materials are missing or the inventory is full.{table}");
        return made < times ? $"made {made} of {times} times, then the materials were used up" : "";
    }

    /// <summary>The next move needs the world: close the window that crafting left open.</summary>
    public static void CloseWindow()
    {
        if (!Front || Opened().What == Open.None) return;
        Native.Hold([0x1B], 40, default);
        Until(() => Opened().What == Open.None, 600, default);
        Thread.Sleep(60);
    }

    /// <summary>What must happen in the game before this command can. True when the command itself is done with that.</summary>
    public static bool Before(Command c)
    {
        if (c.Verb is "note" or "remember" or "say" or "plan" or "done" or "see" or "look" or "hard" || !Front) return false;
        bool still = Thaw();
        if (c.Verb is "aim" or "turn" || c.Verb == "key" && c.Keys.Any(k => k is 1 or 2 or 'W' or 'A' or 'S' or 'D' or 0x20)) CloseWindow();
        return still && c.Verb == "key" && c.Keys is [0x1B];
    }
}
