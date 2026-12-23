using System.IO;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// Apps that Claude may neither see nor use. One name per line in blocked.txt: a program name, or words from a window title.
/// Their text is never read, their windows are painted over in screenshots, and no command reaches them.
/// </summary>
static class Blocked
{
    static readonly string[] Start =
    [
        "1Password", "Bitwarden", "KeePass", "KeePassXC", "LastPass", "Dashlane", "NordPass", "Proton Pass", "RoboForm",
        "home banking", "internet banking", "online banking",
    ];

    public static string FilePath { get; set; } = Path.Combine(Home.Folder, "blocked.txt");

    static readonly object Lock = new();
    static (string Path, DateTime At, List<(string Name, Regex InTitle)> List) _read = ("", default, []);

    static List<(string Name, Regex InTitle)> Items()
    {
        lock (Lock)
        {
            try
            {
                if (!File.Exists(FilePath)) Write(Start);
                var at = File.GetLastWriteTimeUtc(FilePath);
                if (_read.Path == FilePath && _read.At == at) return _read.List;
                _read = (FilePath, at, Parse(File.ReadAllLines(FilePath)));
            }
            // Unreadable right now: keep the last list, or the built-in one. Never an empty one.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (_read.Path != FilePath) _read = (FilePath, default, Parse(Start)); }
            return _read.List;
        }
    }

    static List<(string, Regex)> Parse(IEnumerable<string> lines) =>
        [.. lines.Select(l => l.Trim()).Where(l => l.Length > 1 && l[0] != '#').Select(l => l.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? l[..^4] : l)
            .Select(l => (l, new Regex(@"(?<!\w)" + Regex.Escape(l) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))];

    static void Write(IEnumerable<string> names) => File.WriteAllLines(FilePath,
        [Lang.T("# App che Claude non può vedere né usare. Un nome per riga: programma, oppure parole nel titolo della finestra.",
                "# Apps that Claude can neither see nor use. One name per line: a program, or words from the window title."), .. names]);

    public static List<string> Names => [.. Items().Select(i => i.Name)];

    public static void Add(string name) { if (!Names.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase)) Write([.. Names, name.Trim()]); }

    public static bool Remove(string name)
    {
        var left = Names.Where(n => !n.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (left.Count == Names.Count) return false;
        Write(left);
        return true;
    }

    /// <summary>Does this text (a title, an app name, an address) name a blocked app? The list itself is out of reach too.</summary>
    public static bool Named(string text) => Own(text) || Items().Any(i => i.InTitle.IsMatch(text));

    /// <summary>The files and the window with the user's own choices.</summary>
    public static bool Own(string text) => text.Contains("blocked.txt", StringComparison.OrdinalIgnoreCase) || Settings.Named(text);

    public static bool Is(string process, string title) => Items().Any(i => i.Name.Equals(process, StringComparison.OrdinalIgnoreCase)) || Named(title);

    public static bool Is(nint window) => window != 0 && Is(Native.ProcessName(window), Native.Title(window));

    /// <summary>A window title that may be shown to Claude.</summary>
    public static string TitleOf(nint window) => Is(window) ? "(private)" : Native.Title(window);

    /// <summary>
    /// Screen areas to paint over. The front window is known to cover what is behind it; any other window might be see-through,
    /// so a blocked window behind one of those is hidden with everything on top of it.
    /// </summary>
    public static (List<Native.RECT> Hide, Native.RECT? Keep) Areas()
    {
        nint front = Native.GetForegroundWindow();
        var hide = Native.Visible().Where(Is).Select(h => { Native.GetWindowRect(h, out var r); return r; }).Where(r => r.W > 0 && r.H > 0).ToList();
        bool solid = front != 0 && !Is(front) && (Native.GetWindowLongW(front, -20) & 0x80000) == 0; // not a layered window
        return (hide, hide.Count > 0 && solid && Native.GetWindowRect(front, out var f) ? f : null);
    }
}
