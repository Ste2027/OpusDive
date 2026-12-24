using System.Globalization;
using System.Text;

namespace OpusDive;

/// <summary>One parsed command line. Target is an element number, or null.</summary>
sealed record Command(string Verb, string Raw)
{
    public int? Id { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int X2 { get; init; }
    public int Y2 { get; init; }
    public int Cols { get; init; }
    public int Rows { get; init; }
    public bool HasPoint { get; init; }
    /// <summary>A moving thing by its number; 0 for none.</summary>
    public int Mover { get; init; }
    public string Text { get; init; } = "";
    /// <summary>Drawings: what kind, which points, which colour.</summary>
    public string Kind { get; init; } = "";
    public IReadOnlyList<int> Points { get; init; } = [];
    public string Color { get; init; } = "";
    /// <summary>Topic of a note.</summary>
    public string Topic { get; init; } = "";
    public string Button { get; init; } = "left";
    /// <summary>A key held during a click: "ctrl" or "shift", to choose several things.</summary>
    public string Held { get; init; } = "";
    public int Count { get; init; } = 1;
    public IReadOnlyList<ushort> Keys { get; init; } = [];
    public bool Mutates => Verb is not ("say" or "done" or "wait" or "see" or "look" or "hard" or "note" or "remember" or "watch" or "draw" or "guide" or "when" or "countdown" or "study" or "plan");
}

/// <summary>A command in words for the person watching. Typed text is not repeated.</summary>
static class Plain
{
    public static string Describe(Command c, Func<int, string?>? name = null)
    {
        string on = c.Id is int id && name?.Invoke(id) is { Length: > 0 } n ? $" «{Cut(n)}»" : "";
        return c.Verb switch
        {
            "press" => on.Length > 0 ? T("Premo", "Press") + on : T("Premo un elemento", "Press an element"),
            "click" => (c.Button == "right" ? T("Clic destro", "Right click") : c.Count > 1 ? T("Doppio clic", "Double click") : T("Clic", "Click")) + (on.Length > 0 ? T(" su", " on") + on : ""),
            "type" => T("Scrivo il testo", "Type text") + (on.Length > 0 ? T(" in", " in") + on : ""),
            "set" => on.Length > 0 ? T("Compilo", "Fill in") + on : T("Compilo un campo", "Fill in a field"),
            "key" => (c.Count > 1 ? T("Tengo premuto ", "Hold ") : T("Tasti ", "Keys ")) + c.Text,
            "scroll" => c.Count > 0 ? T("Scorro in alto", "Scroll up") : T("Scorro in basso", "Scroll down"),
            "drag" => T("Trascino", "Drag"),
            "turn" or "aim" => T("Mi guardo intorno", "Look around"),
            "craft" => T("Fabbrico: ", "Craft: ") + Cut(c.Text),
            "plan" => T("Aggiorno il piano", "Update the plan"),
            "open" => T("Apro ", "Open ") + Cut(c.Text),
            "url" => T("Apro ", "Open ") + (Uri.TryCreate(c.Text, UriKind.Absolute, out var u) ? u.Host : Cut(c.Text)),
            "focus" => T("Passo a", "Switch to") + $" «{Cut(c.Text)}»",
            "dash" => T("Gioco a Geometry Dash", "Play Geometry Dash"),
            "snake" => T("Gioco a Snake", "Play Snake"),
            "when" => T("Preparo i riflessi", "Prepare the reflexes"),
            "react" => T("Gioco di riflessi", "Play by reflex"),
            "wait" => T("Aspetto", "Wait"),
            "study" => T("Guardo il video", "Watch the video"),
            "volume" when c.Text.Length > 0 => T("Volume di ", "Volume of ") + $"«{Cut(c.Text)}»: " + c.Kind,
            "volume" => T("Metto il volume a ", "Setting the volume to ") + c.Count,
            "song" => T("Musica", "Music"),
            "files" => T("Cerco tra i file: ", "Looking through the files: ") + Cut(c.Text),
            "reveal" => T("Mostro il file nella sua cartella", "Show the file in its folder"),
            "countdown" => T("Conto alla rovescia: ", "Countdown: ") + c.Count + " s",
            "watch" => T("Tengo d'occhio la finestra", "Keep an eye on the window"),
            "draw" => c.Kind == "clear" ? T("Tolgo i disegni", "Wipe the drawings") : T("Indico", "Point at") + (on.Length > 0 ? on : T(" sullo schermo", " the screen")),
            "guide" => T("Tocca a te: ", "Your turn: ") + (c.Text.Length > 70 ? c.Text[..70] + "…" : c.Text),
            "say" => T("Rispondo", "Answer"),
            "remember" => T("Lo ricordo", "Remember it"),
            "note" => T("Prendo appunti su ", "Take notes on ") + Cut(c.Topic),
            _ => Cut(c.Raw),
        };
    }

    static string T(string it, string en) => Lang.T(it, en);
    static string Cut(string s) { s = s.ReplaceLineEndings(" ").Trim(); return s.Length > 40 ? s[..40] + "…" : s; }
}

/// <summary>The small language Claude writes. Every line is validated here before anything runs.</summary>
static class Parser
{
    public const string Help = """
        press #N              activate an element (button, link, menu item, checkbox, tab)
        click #N | click X Y  mouse click; add right, middle or double; add ctrl or shift to choose several things, such as files: click #4, click #9 ctrl
        type "text"           type at the keyboard focus
        type #N "text"        focus element N, then type
        set #N "text"         replace the whole content of a field, or move a slider: set #N "25"
        key ctrl+s            press a key or a chord
        hold w 800            keep a key or chord down for that many milliseconds (games)
        turn 300 -50          games only: turn the camera, right 300 and up 50 (mouse movement)
        hold w+lmb 1500       lmb and rmb are the mouse buttons where the pointer is (games only)
        scroll down 5         scroll up/down by notches; add #N or X Y to aim
        drag X1 Y1 X2 Y2      drag with the left button; more points make a path, add smooth for a curve through them.
                              With oval it traces the ellipse that fits the corners. Both draw with the brush in use
        open "App name"       start or switch to an app
        open "C:\some\folder" show a folder in File Explorer; quicker than its address bar
        open "ms-settings:about"  show a page of Windows Settings, such as display, sound, bluetooth, network, about
        url "https://..."     open a web address in the default browser
        focus "title part"    bring a window to the front
        wait 300 | wait "txt" wait milliseconds, or until text appears
        countdown 10          count down that many seconds in big numbers on the screen (up to 3600), then go on with the next line
        watch 1800            keep an eye on the front window for up to that many seconds; you are woken when something in it changes.
                              watch 1800 X1 Y1 X2 Y2 looks only at that part of the screenshot
        volume 50             the loudness of the PC, 0 to 100
        volume 30 "Spotify"   the loudness of one program; also -20 or +20, mute, unmute. No window has to come to the front
        files "history pdf last week"   finds the user's own files by name, contents, kind and time; gives a numbered list
        reveal 2              opens the folder of number 2 of that list with the file marked; key enter then opens it
        song                  what is playing now; song pause and song play stop the music and go on
        study                 look through the video in the front window: nine pictures from beginning to end, and what is said, with the times
        study 2:10 3:00       the same for that part only; up to 45 seconds give four large pictures, to read menus and small text
        see                   get a screenshot next (only when the list is not enough)
        draw circle #N "label"  mark something on the screen for the user: circle, box, arrow (points at it) or text
        draw box X1 Y1 X2 Y2 "label"  the same with corners; an arrow goes from X1 Y1 to X2 Y2; text needs X Y; add red, green, blue or yellow
        draw path X1 Y1 X2 Y2 X3 Y3 ...  a line through points
        draw clear            wipe the drawings
        guide #N "what to do" teaching: mark the next thing for the user and wait until they have done it themself; also with X1 Y1 X2 Y2 "…",
                              or only the text when nothing can be marked
        say "text"            tell the user something
        done "summary"        the task is complete
        """;

    static readonly HashSet<string> Verbs = ["press", "click", "type", "set", "key", "hold", "turn", "scroll", "drag", "open", "url", "focus", "wait", "countdown", "volume", "song", "aim", "craft", "plan", "files", "reveal", "study", "see", "look", "say", "note", "remember", "watch", "guide", "done", "hard", "snake", "dash", "draw", "when", "react"];
    static readonly HashSet<string> Extras = ["left", "right", "middle", "double", "triple", "smooth", "oval", "ctrl", "shift"];
    static readonly HashSet<string> Colors = ["red", "green", "blue", "yellow", "white", "black", "orange"];

    /// <summary>True when the line does not even start like a command: a thought the model wrote down.</summary>
    public static bool IsProse(string line) => !Verbs.Contains(line.Trim().Trim('`').Split(' ', 2)[0].ToLowerInvariant());

    /// <summary>
    /// A sentence between the commands of a desktop task. Stricter than IsProse: a short unknown line may be a mistyped command,
    /// and the steps after it could depend on it.
    /// </summary>
    public static bool IsThought(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 5 && IsProse(line) && !words.Any(w => w[0] is '#' or '"') && !words.Zip(words.Skip(1)).Any(p => int.TryParse(p.First, out _) && int.TryParse(p.Second, out _))
            && (!Verbs.Contains(words[1].ToLowerInvariant()) || line.TrimEnd()[^1] is '.' or ':' or '!');
    }

    /// <summary>Claude sometimes wraps a command in tool tags it does not have. The command inside is meant; a bare tag is nothing.</summary>
    public static string Untag(string line)
    {
        line = Holding(line.Trim());
        if (!line.StartsWith('<')) return line;
        if (System.Text.RegularExpressions.Regex.Match(line, "^<invoke name=\"(\\w+)\"\\s*/?>(.*?)(</invoke>)?$") is { Success: true } m && Verbs.Contains(m.Groups[1].Value))
            return $"{m.Groups[1].Value} {m.Groups[2].Value}".Trim();
        return System.Text.RegularExpressions.Regex.Replace(line, "^(</?[A-Za-z_:]+[^<>]*>\\s*)+|(\\s*</[A-Za-z_:]+>)+$", "").Trim();
    }

    /// <summary>"ctrl+click #5" and "key ctrl+click #5" mean "click #5 ctrl", "double click #5" means "click #5 double".</summary>
    static string Holding(string line) => System.Text.RegularExpressions.Regex.Replace(line, @"^(?:key |press )?(?:(ctrl|shift)\+|(double|right|middle) )click ([#\d][#\d ]*(?:left|double)?)$", "click $3 $1$2", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    static readonly Dictionary<string, ushort> Vk = MakeKeys();

    /// <summary>The name of a key, as it is written in a command.</summary>
    public static string NameOf(ushort vk) => Vk.FirstOrDefault(k => k.Value == vk).Key ?? $"0x{vk:X2}";

    static Dictionary<string, ushort> MakeKeys()
    {
        var k = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = 0xA2, ["control"] = 0xA2, ["shift"] = 0xA0, ["alt"] = 0xA4, ["win"] = 0x5B, ["enter"] = 0x0D, ["return"] = 0x0D,
            ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B, ["space"] = 0x20, ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E,
            ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22, ["left"] = 0x25, ["up"] = 0x26,
            ["right"] = 0x27, ["down"] = 0x28, ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["mute"] = 0xAD, ["playpause"] = 0xB3,
            ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1, ["plus"] = 0xBB, ["="] = 0xBB, ["-"] = 0xBD, ["minus"] = 0xBD, [","] = 0xBC,
            // Other names Claude and people use for the same keys.
            ["volume_up"] = 0xAF, ["volume_down"] = 0xAE, ["volume_mute"] = 0xAD, ["volumemute"] = 0xAD, ["play_pause"] = 0xB3, ["mediaplaypause"] = 0xB3, ["next_track"] = 0xB0, ["prev_track"] = 0xB1, ["medianexttrack"] = 0xB0, ["mediaprevioustrack"] = 0xB1,
            ["printscreen"] = 0x2C, ["prtsc"] = 0x2C, ["prtscn"] = 0x2C, ["prtscr"] = 0x2C, ["print_screen"] = 0x2C, ["page_up"] = 0x21, ["page_down"] = 0x22, ["pgup"] = 0x21, ["pgdn"] = 0x22, ["pgdown"] = 0x22, ["windows"] = 0x5B, ["super"] = 0x5B, ["cmd"] = 0x5B,
            ["ins"] = 0x2D, ["bksp"] = 0x08, ["spacebar"] = 0x20, ["arrowleft"] = 0x25, ["arrowup"] = 0x26, ["arrowright"] = 0x27, ["arrowdown"] = 0x28, ["capslock"] = 0x14, ["apps"] = 0x5D, ["menu"] = 0x5D, ["pause"] = 0x13,
            ["lmb"] = 1, ["rmb"] = 2, ["."] = 0xBE, ["/"] = 0xBF, [";"] = 0xBA, ["["] = 0xDB, ["]"] = 0xDD, ["\\"] = 0xDC, ["'"] = 0xDE, ["`"] = 0xC0,
        };
        for (char c = 'a'; c <= 'z'; c++) k[c.ToString()] = char.ToUpperInvariant(c);
        for (char c = '0'; c <= '9'; c++) k[c.ToString()] = c;
        for (int f = 1; f <= 12; f++) k["f" + f] = (ushort)(0x6F + f);
        return k;
    }

    /// <summary>Single keys that games use. No Enter, Esc, Delete, function keys or chords: nobody looks before a reflex presses.</summary>
    static bool Reflexive(ushort vk) => vk is 1 or 2 or 0x20 or 0xA0 or >= 0x25 and <= 0x28 or >= 'A' and <= 'Z' or >= '0' and <= '9';

    /// <summary>Parse a line. Returns null with a reason when it is not a valid command.</summary>
    public static Command? Parse(string line, out string error)
    {
        error = "";
        string raw = Holding(line.Trim().Trim('`'));
        var parts = Split(Requote(raw), out error);
        if (parts == null) return null;
        if (parts.Count == 0) { error = "empty line"; return null; }
        string verb = parts[0].Text.ToLowerInvariant();
        var a = parts.Skip(1).ToList();
        int? id = null;
        string kind = "";
        if (verb == "draw" && a.Count > 0) { kind = a[0].Text.ToLowerInvariant(); a.RemoveAt(0); }
        if (a.Count > 0 && !a[0].Quoted && a[0].Text.StartsWith('#'))
        {
            if (!int.TryParse(a[0].Text.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n)) { error = "bad element number"; return null; }
            id = n; a.RemoveAt(0);
        }
        string? text = a.Where(p => p.Quoted).Select(p => p.Text).FirstOrDefault();
        var words = a.Where(p => !p.Quoted).Select(p => p.Text.ToLowerInvariant()).ToList();
        var nums = new List<int>();
        foreach (var w in words) if (int.TryParse(w, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n)) nums.Add(n);
        var c = new Command(verb, raw) { Id = id, Text = text ?? "" };
        // click m2: a thing that moves
        if (verb == "click" && id == null && words.Count > 0 && words[0].Length is 2 or 3 && words[0][0] == 'm' && int.TryParse(words[0].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int thing) && thing > 0)
        {
            words.RemoveAt(0);
            if (words.Any(w => !Extras.Contains(w))) { error = "unexpected word after the thing to click"; return null; }
            return c with { Mover = thing, Button = words.Contains("right") ? "right" : words.Contains("middle") ? "middle" : "left", Count = words.Contains("double") ? 2 : 1 };
        }
        // "click #1 is not needed" is a thought, not a click.
        if (verb is "press" && id != null || verb is "click" or "type" or "set" or "drag")
            if (words.FirstOrDefault(w => !int.TryParse(w, out _) && !Extras.Contains(w)) is { } odd) { error = $"unexpected word {odd}"; return null; }

        switch (verb)
        {
            case "press" when id != null: return c;
            case "click" when id != null || nums.Count >= 2:
                return c with
                {
                    HasPoint = id == null, X = id == null ? nums[0] : 0, Y = id == null ? nums[1] : 0,
                    Button = words.Contains("right") ? "right" : words.Contains("middle") ? "middle" : "left",
                    Count = words.Contains("double") ? 2 : words.Contains("triple") ? 3 : 1,
                    Held = words.Contains("ctrl") ? "ctrl" : words.Contains("shift") ? "shift" : "",
                };
            case "type" when text is { Length: > 0 and <= 20000 }: return c;
            case "set" when id != null && text is { Length: <= 20000 }: return c;
            case "key" or "press" or "hold" when a.Count > 0:
                var keys = new List<ushort>();
                foreach (var part in a[0].Text.Split('+', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!Vk.TryGetValue(part.Trim(), out ushort vk)) { error = $"unknown key {part}"; return null; }
                    keys.Add(vk);
                }
                if (keys.Count is 0 or > 5) { error = "bad key chord"; return null; }
                int ms = 1;
                if (verb == "hold" && (a.Count != 2 || !int.TryParse(a[1].Text, NumberStyles.None, CultureInfo.InvariantCulture, out ms))) { error = "hold needs a key and milliseconds"; return null; }
                return c with { Verb = "key", Keys = keys, Text = a[0].Text.ToLowerInvariant(), Count = verb == "hold" ? Math.Clamp(ms, 10, 15000) : 1 };
            case "aim" when nums.Count == 2: return c with { X = Math.Clamp(nums[0], -360, 360), Y = Math.Clamp(nums[1], -180, 180) };
            case "aim": error = "aim needs degrees to the right and down, such as aim 90 -20"; return null;
            case "craft" when a.Count is 1 or 2 && a[0].Quoted && a[0].Text.Trim().Length is > 1 and <= 60 && (a.Count == 1 || nums.Count == 1 && nums[0] is >= 1 and <= 64):
                return c with { Text = a[0].Text.Trim(), Count = nums.Count == 1 ? nums[0] : 1 };
            case "craft": error = "craft needs the name in quotes and how often, such as craft \"Oak Planks\" 3"; return null;
            case "plan" when a.Count == 1 && a[0].Text.Trim().Length > 0: return c with { Text = a[0].Text.Trim() };
            case "plan": error = "plan needs one text in quotes"; return null;
            case "turn" when nums.Count == 2: return c with { X = Math.Clamp(nums[0], -5000, 5000), Y = Math.Clamp(nums[1], -5000, 5000) };
            case "scroll" when words.Contains("up") || words.Contains("down"):
                int notches = Math.Clamp(nums.Count is 1 or 3 ? nums[0] : 5, 1, 50);
                bool aimed = nums.Count >= 2;
                return c with { Count = words.Contains("up") ? notches : -notches, HasPoint = aimed, X = aimed ? nums[^2] : 0, Y = aimed ? nums[^1] : 0 };
            case "drag" when nums.Count >= 4 && nums.Count % 2 == 0 && nums.Count <= 400:
                return c with { X = nums[0], Y = nums[1], X2 = nums[^2], Y2 = nums[^1], HasPoint = true, Points = nums, Kind = words.Contains("oval") && nums.Count == 4 ? "oval" : words.Contains("smooth") ? "smooth" : "" };
            case "snake" when nums.Count is 4 or 6 && nums[2] > nums[0] && nums[3] > nums[1]:
                return c with { X = nums[0], Y = nums[1], X2 = nums[2], Y2 = nums[3], HasPoint = true, Cols = nums.Count == 6 ? Math.Clamp(nums[4], 0, 120) : 0, Rows = nums.Count == 6 ? Math.Clamp(nums[5], 0, 120) : 0 };
            case "when":
                // when X1 Y1 X2 Y2 [left|right|top|bottom MS | colour] key K [MS] | jump K [MS] | hold K | click
                int p = 0;
                var box = new int[4];
                for (; p < 4 && p < words.Count && int.TryParse(words[p], NumberStyles.None, CultureInfo.InvariantCulture, out box[p]); p++) ;
                if (p < 4 || box[2] <= box[0] || box[3] <= box[1]) { error = "when needs the corners X1 Y1 X2 Y2 of a zone"; return null; }
                c = c with { X = box[0], Y = box[1], X2 = box[2], Y2 = box[3], HasPoint = true };
                string Next() => p < words.Count ? words[p++] : "";
                string word = Next();
                if (word is "left" or "right" or "top" or "bottom")
                {
                    if (!int.TryParse(Next(), NumberStyles.None, CultureInfo.InvariantCulture, out int lead)) { error = $"{word} needs the milliseconds before it arrives"; return null; }
                    (c, word) = (c with { Kind = word, Cols = Math.Clamp(lead, 0, 3000) }, Next());
                }
                else if (Colors.Contains(word) || word.Length == 7 && word[0] == '#' && word[1..].All(char.IsAsciiHexDigit)) (c, word) = (c with { Color = word }, Next());
                if (word == "click" && c.Kind.Length == 0 && p == words.Count) return c with { Button = "click" };
                if (word is not ("key" or "hold" or "jump") || word == "hold" && c.Kind.Length > 0 || word == "jump" && c.Kind.Length == 0) { error = "when ends with key K, hold K or click; jump K needs an edge"; return null; }
                string name = Next();
                if (!Vk.TryGetValue(name, out ushort one) || !Reflexive(one)) { error = $"a reflex cannot press {name}"; return null; }
                int len = word == "jump" ? 200 : 60;
                if (word != "hold" && p < words.Count && !int.TryParse(Next(), NumberStyles.None, CultureInfo.InvariantCulture, out len) || p < words.Count) { error = "unexpected word after the key"; return null; }
                return c with { Button = word, Keys = [one], Rows = Math.Clamp(len, 10, 3000) };
            case "react" when words.Count > 0:
                // react SECONDS [STILL] [again K]
                ushort anew = 0;
                if (words.Count >= 3 && words[^2] == "again")
                {
                    if (!Vk.TryGetValue(words[^1], out anew) || !Reflexive(anew) || anew is 1 or 2) { error = $"a reflex cannot press {words[^1]}"; return null; }
                    words.RemoveRange(words.Count - 2, 2);
                }
                if (words.Count > 2 || !words.All(w => int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out _))) break;
                return c with { Count = Math.Clamp(nums[0], 1, 600), Cols = words.Count == 2 ? Math.Clamp(nums[1], 1, 60) : 0, Keys = anew != 0 ? [anew] : [] };
            case "dash" when text is { Length: > 0 and <= 60 }: return c with { Kind = words.Contains("play") ? "play" : "" };
            case "open" or "focus" when text is { Length: > 0 and <= 120 }: return c;
            case "url" when text != null:
                if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) { error = "url needs http or https"; return null; }
                return c with { Text = uri.AbsoluteUri };
            case "watch" when nums.Count is 1 or 5 && words.Count == nums.Count && text == null:
                if (nums.Count == 5 && (nums[3] <= nums[1] || nums[4] <= nums[2])) { error = "watch needs the corners X1 Y1 X2 Y2"; return null; }
                return c with { Count = Math.Clamp(nums[0], 5, 14400), Points = [.. nums.Skip(1)] };
            case "wait" when text != null: return c;
            case "wait" when nums.Count == 1: return c with { Count = Math.Clamp(nums[0], 0, 10000) };
            case "volume" when nums.Count == 1 && words.Count == 1 && text == null && id == null && nums[0] is >= 0 and <= 100: return c with { Count = nums[0] };
            case "volume" when a.Count == 2 && a[1].Text.Trim().Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(a[0].Text, @"^([+-]?(\d{1,2}|100)|mute|unmute)$"): return c with { Kind = a[0].Text, Text = a[1].Text.Trim() };
            case "volume": error = "volume needs a number, 0 to 100; for one program: volume 30 \"Spotify\", volume -15 \"Spotify\", volume mute \"Discord\""; return null;
            case "song" when a.Count == 0 || a.Count == 1 && a[0].Text is "pause" or "play": return c with { Kind = a.Count == 0 ? "" : a[0].Text };
            case "files" when a.Count == 1 && a[0].Text.Trim().Length > 1: return c with { Text = a[0].Text.Trim() };
            case "files": error = "files needs what to look for in quotes, such as files \"history pdf last week\""; return null;
            case "reveal" when nums.Count == 1 && a.Count == 1 && nums[0] is >= 1 and <= 9: return c with { Count = nums[0] };
            case "reveal": error = "reveal needs a number of the last files list"; return null;
            case "song": error = "song takes nothing, pause or play"; return null;
            case "study" when a.Count == 0: return c;
            case "study" when a.Count == 2 && Video.Seconds(a[0].Text) is int from && Video.Seconds(a[1].Text) is int to && to > from: return c with { Points = [from, to] };
            case "study": error = "study takes nothing, or two times such as 2:10 3:00"; return null;
            case "countdown" when nums.Count == 1 && words.Count == 1 && text == null && id == null && nums[0] is >= 1 and <= 3600: return c with { Count = nums[0] };
            case "countdown": error = "countdown needs the seconds, 1 to 3600"; return null;
            case "see" or "look": return c;
            case "draw" when kind == "clear": return c with { Kind = kind };
            case "draw" when kind is "circle" or "box" or "arrow" or "text" or "path" && (text?.Length ?? 0) <= 200:
                bool enough = kind switch { "path" => id == null && nums.Count >= 4 && nums.Count % 2 == 0 && nums.Count <= 400, "text" => text is { Length: > 0 } && (id != null || nums.Count >= 2), _ => id != null || nums.Count == 4 };
                if (!enough) { error = "draw needs #N or the right number of points"; return null; }
                return c with { Kind = kind, Points = id == null ? nums : [], Color = words.FirstOrDefault(Colors.Contains) ?? "" };
            case "guide" when text is { Length: > 0 and <= 300 } && (nums.Count == 0 && words.Count == 0 || id == null && nums.Count == 4 && words.Count == 4 && nums[2] > nums[0] && nums[3] > nums[1]):
                return c with { Points = nums, HasPoint = nums.Count == 4 };
            case "say" when text != null: return c;
            case "remember" when text is { Length: > 0 }: return c;
            case "note" when a.Count == 2 && a.All(p => p.Quoted && p.Text.Trim().Length > 0): return c with { Topic = a[0].Text, Text = a[1].Text };
            case "done" or "hard": return c;
        }
        error = "not a valid command";
        return null;
    }

    /// <summary>"C:\new\list" is a path; "Vitamin C:\nGood for" is a line that ends there.</summary>
    static bool IsPath(string s, int colon, int start)
    {
        if (s[colon + 2] is not ('n' or 't')) return true;
        int end = colon + 2;
        while (end < s.Length && !char.IsWhiteSpace(s[end])) end++;
        return s.AsSpan(colon + 2, end - colon - 2).Contains('\\') || colon - 1 == start && end == s.Length;
    }

    /// <summary>
    /// done "I changed "a" to "b"": these commands take one text, which goes to the last quote of the line. Without this it ended at the first one.
    /// Two texts side by side ("a" "b") are left alone: which one is meant is not certain.
    /// </summary>
    static string Requote(string s)
    {
        int first = s.IndexOf('"'), last = s.Length - 1;
        if (first < 0 || last <= first || s[last] != '"' || s.Split(' ', 2)[0].ToLowerInvariant() is not ("done" or "say" or "hard" or "remember" or "type" or "set")) return s;
        string inside = s[(first + 1)..last];
        const string bare = @"(?<!\\)(?:\\\\)*""";
        if (!System.Text.RegularExpressions.Regex.IsMatch(inside, bare) || System.Text.RegularExpressions.Regex.IsMatch(inside, bare + @"\s+""")) return s;
        return s[..(first + 1)] + System.Text.RegularExpressions.Regex.Replace(inside, bare, m => m.Value[..^1] + "\\\"") + "\"";
    }

    static List<(string Text, bool Quoted)>? Split(string s, out string error)
    {
        error = "";
        var parts = new List<(string, bool)>();
        int i = 0;
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i])) { i++; continue; }
            var sb = new StringBuilder();
            if (s[i] == '"')
            {
                bool closed = false;
                // A path written as C:\new\text means what it says; written as C:\\new it uses the same signs as the rest.
                int start = i + 1, plain = 0; // up to where backslashes are only backslashes
                for (i++; i < s.Length; i++)
                {
                    if (i >= plain && s[i] == ':' && i > start && char.IsAsciiLetter(s[i - 1]) && (i - 1 == start || !char.IsLetterOrDigit(s[i - 2])) && i + 2 < s.Length && s[i + 1] == '\\' && s[i + 2] != '\\' && s[i + 2] != '"' && IsPath(s, i, start))
                    {
                        // A field that holds just the path: to the end. In the middle of a sentence: to the next space.
                        plain = i;
                        while (plain < s.Length && (i - 1 == start || !char.IsWhiteSpace(s[plain]))) plain++;
                    }
                    if (i < plain && s[i] == '\\')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '\\') i++;
                        sb.Append('\\');
                    }
                    else if (s[i] == '\\' && i + 1 < s.Length)
                    {
                        i++;
                        sb.Append(s[i] switch { 'n' => "\n", 't' => "\t", '"' => "\"", '\\' => "\\", var o => "\\" + o });
                    }
                    else if (s[i] == '"') { closed = true; i++; break; }
                    else sb.Append(s[i]);
                }
                if (!closed) { error = "missing closing quote"; return null; }
                parts.Add((sb.ToString(), true));
            }
            else
            {
                while (i < s.Length && !char.IsWhiteSpace(s[i])) sb.Append(s[i++]);
                parts.Add((sb.ToString(), false));
            }
        }
        return parts;
    }
}
