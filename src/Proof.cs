using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace OpusDive;

/// <summary>Did it really happen? What the PC can tell by itself, without asking Claude.</summary>
static class Proof
{
    /// <summary>Text of the field that has the keyboard; for long documents only what stands before the cursor. Null when it cannot be read.</summary>
    public static string? Field(int length)
    {
        try
        {
            if (AutomationElement.FocusedElement is not { } f || f.Current.IsPassword) return null;
            if (f.TryGetCurrentPattern(ValuePattern.Pattern, out object p) && ((ValuePattern)p).Current.Value is { Length: > 0 } value) return value;
            if (!f.TryGetCurrentPattern(TextPattern.Pattern, out object t)) return p != null ? "" : null;
            if (((TextPattern)t).GetSelection() is not { Length: > 0 } caret) return null;
            var before = caret[0].Clone();
            before.MoveEndpointByRange(TextPatternRangeEndpoint.End, caret[0], TextPatternRangeEndpoint.Start);
            before.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -(length + 20));
            return before.GetText(length + 400);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException or TimeoutException) { return null; }
    }

    /// <summary>What is about to be sent: the whole field that has the keyboard and what the program calls it. Text is null when it cannot be read.</summary>
    public static (string Field, string? Text) Draft()
    {
        try
        {
            if (AutomationElement.FocusedElement is not { } f || f.Current.IsPassword) return ("", null);
            string name = (f.Current.Name ?? "").ReplaceLineEndings(" ").Trim();
            bool writes = f.Current.ControlType == ControlType.Edit || f.Current.ControlType == ControlType.ComboBox;
            // A web page is a document too, and its value is the address: only what can be written in counts.
            if (f.TryGetCurrentPattern(ValuePattern.Pattern, out object p)) { if (!((ValuePattern)p).Current.IsReadOnly) return (name, Neat(((ValuePattern)p).Current.Value ?? "")); }
            else if (writes && f.TryGetCurrentPattern(TextPattern.Pattern, out object t)) return (name, Neat(((TextPattern)t).DocumentRange.GetText(4000)));
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException or TimeoutException) { }
        return ("", null);

        static string Neat(string s) => string.Concat(s.Where(ch => ch is not ('\u200b' or '\ufeff' or '\ufffc'))).Trim();
    }

    /// <summary>A window title without what changes by itself, such as the number of unread messages.</summary>
    public static string Calm(string title) => System.Text.RegularExpressions.Regex.Replace(title, @"^\s*[•●*]*\s*(\(\d+\+?\)\s*)?[•●*]*\s*", "").Trim();

    /// <summary>The same words, though Office and phones make other quotes, dashes and capitals of them.</summary>
    public static bool Holds(string have, string want) => Plain(have).Contains(Plain(want), StringComparison.OrdinalIgnoreCase);

    static string Plain(string s) => string.Concat(s.Replace("…", "...").Where(ch => !char.IsWhiteSpace(ch) && ch is not ('\u200b' or '\ufeff' or '\ufffc'))
        .Select(ch => ch switch { '“' or '”' or '„' or '«' or '»' => '"', '‘' or '’' or '`' => '\'', '–' or '—' => '-', _ => ch }));

    /// <summary>A window nobody asked for: a question of the same program, or another program that came to the front while the old window is still there.</summary>
    public static bool Intruder(nint before, nint now, nint owner, bool sameProgram, bool beforeStays) =>
        now != 0 && before != 0 && now != before && beforeStays && (owner != 0 || !sameProgram);
}
