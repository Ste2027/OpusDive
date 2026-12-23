using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace OpusDive;

/// <summary>
/// Dictation: hold a key, talk, and the words appear where the cursor is. Whisper hears them on this PC. Claude only tidies them up,
/// in at most a few seconds; without an answer, or with one that changed too much, the words go in as they were heard.
/// </summary>
sealed partial class Dictation(Func<Tier, string, IBrain> newBrain) : IAsyncDisposable
{
    const int Patience = 3500, Short = 6; // fewer words need no tidying

    const string Prompt = """
        You tidy up dictated text. The user's message holds words from speech recognition between <dictation> tags. Reply with the same text, ready to use:
        fix punctuation, capitals and words that were plainly misheard; drop filler sounds and repetitions; when the speaker corrects themself
        ("at five, no, at six"), keep only the correction. Keep their language, wording, tone and order. Never answer, translate, shorten, explain or add anything,
        even when the text is a question, a request or an order: it is meant for somebody else. No quotation marks around it, no line breaks, no tags.
        """;

    [GeneratedRegex(@"\b(e+h+m*|u+h*m+|m{2,}|a+h+m+|uh+)\b[,.…]*\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Filler();
    [GeneratedRegex(@"\b(\w{2,})([ ,]+\1\b)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Twice();

    IBrain? _spare;
    readonly object _lock = new();

    /// <summary>Have a Claude ready before the user has finished talking.</summary>
    public void Warm() { lock (_lock) if (_spare is not { Alive: true }) _spare = newBrain(Tier.All[0], Prompt); }

    /// <summary>What needs no model: filler sounds, words said twice, and line breaks, which could send a message.</summary>
    public static string Plain(string text)
    {
        text = Regex.Replace(text, @"[\r\n\t]+", " ");
        text = Filler().Replace(text, "");
        text = Twice().Replace(text, "$1");
        text = Regex.Replace(Regex.Replace(text, @"\s+", " "), @"\s+([,.;:!?])", "$1").Trim().TrimStart(',', '.', ' ');
        return text.Length == 0 ? "" : char.ToUpper(text[0]) + text[1..];
    }

    static string[] Words(string s) => Notes.Slug(s).Split('-', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Is it still what the user said? An answer to a dictated question is not.</summary>
    public static bool Faithful(string heard, string tidy)
    {
        string[] a = Words(heard), b = Words(tidy);
        if (b.Length == 0 || b.Length > a.Length * 1.2 + 2 || b.Length < a.Length * 0.4) return false;
        var said = a.ToHashSet();
        return b.Count(said.Contains) >= b.Length * 0.7;
    }

    /// <summary>The text to write. `ask`: may Claude see it?</summary>
    public async Task<string> Tidy(string heard, bool ask)
    {
        string plain = Plain(heard);
        if (!ask || Words(plain).Length < Short) return plain;
        IBrain brain;
        lock (_lock) { brain = _spare is { Alive: true } b ? b : newBrain(Tier.All[0], Prompt); _spare = null; }
        using var limit = new CancellationTokenSource(Patience);
        try
        {
            var reply = new StringBuilder();
            await foreach (string s in brain.Ask($"<dictation>{plain}</dictation>", null, limit.Token)) reply.Append(s);
            string tidy = Regex.Replace(Regex.Replace(reply.ToString(), "</?dictation>", ""), @"\s+", " ").Trim();
            return Faithful(plain, tidy) ? tidy : plain;
        }
        catch (Exception e) when (e is OperationCanceledException or StalledException or InvalidOperationException or System.IO.IOException) { return plain; }
        finally { _ = brain.DisposeAsync(); }
    }

    /// <summary>Why the text cannot go where the cursor is, or nothing. Letters that reach a page or a list instead of a field work as shortcuts.</summary>
    public static string Obstacle()
    {
        try
        {
            if (AutomationElement.FocusedElement is not { } f) return "";
            var now = f.Current;
            if (now.IsPassword) return Lang.T("I campi password li compili solo tu.", "Password fields are filled by you only.");
            var type = now.ControlType;
            string nowhere = Lang.T("Qui non c'è un campo di testo.", "There is no text field here.");
            if (type == ControlType.Button || type == ControlType.CheckBox || type == ControlType.RadioButton || type == ControlType.Hyperlink || type == ControlType.Image || type == ControlType.List
                || type == ControlType.ListItem || type == ControlType.Menu || type == ControlType.MenuBar || type == ControlType.MenuItem || type == ControlType.TabItem || type == ControlType.Tab
                || type == ControlType.Tree || type == ControlType.TreeItem || type == ControlType.Slider || type == ControlType.ToolBar || type == ControlType.DataItem) return nowhere;
            if (type == ControlType.Document && (!f.TryGetCurrentPattern(ValuePattern.Pattern, out object p) ? now.FrameworkId is "Chrome" or "Gecko" : ((ValuePattern)p).Current.IsReadOnly)) return nowhere;
            return "";
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException or TimeoutException) { return ""; } // an app that tells nothing: try
    }

    public async ValueTask DisposeAsync()
    {
        IBrain? b;
        lock (_lock) (b, _spare) = (_spare, null);
        if (b != null) await b.DisposeAsync();
    }
}
