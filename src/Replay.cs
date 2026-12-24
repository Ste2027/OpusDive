using System.Diagnostics;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// A saved routine done again by the PC alone, without a word from Claude. Every step has to find the same program and one single control
/// of that name; the safety rules ask as always. At the first difference it stops, and Claude goes on from there.
/// </summary>
static partial class Replay
{
    const string In = "  # in ";
    const int Patience = 6000;

    /// <summary>One step as it is kept: names take the place of numbers, and the program and the kind of control are noted beside it.</summary>
    public static string Keep(Command c, Element? on, string process)
    {
        string line = c.Id is int n ? Swap(c.Raw, "#" + n, $"\"{on?.Name}\"") : c.Raw;
        return process.Length == 0 || c.Verb is "open" or "url" or "focus" or "volume" or "song" ? line : line + In + process + (on != null ? ", " + on.Role : "");
    }

    [GeneratedRegex(@"\?|^\s*(dimmi|dammi|leggi|cerca|trova|controlla|quant\w*|qual\w*|che|cosa|chi|quando|dove|come|riassumi|tell|read|find|check|what|which|who|when|where|how|is|are)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Question();

    /// <summary>Only the first place is the control: a "#1" further on is part of the text.</summary>
    static string Swap(string line, string what, string with) => line.IndexOf(what, StringComparison.Ordinal) is >= 0 and var at ? line[..at] + with + line[(at + what.Length)..] : line;

    internal sealed record Step(string Line, string? Name, string Process, string Role)
    {
        /// <summary>The line with this in place of the control.</summary>
        public string For(string control) => Name == null ? Line : Swap(Line, "#1", control);
    }

    /// <summary>The steps the PC can repeat, or null when one of them needs eyes or judgement.</summary>
    internal static List<Step>? Plan(string request, string saved)
    {
        // The answer to a question is another one each time.
        if (saved.Length == 0 || Observe.Shown(saved) || Observe.Varies(saved) || Question().IsMatch(request) || request.Contains("This time:")) return null;
        var plan = new List<Step>();
        foreach (string raw in saved.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int at = raw.LastIndexOf(In, StringComparison.Ordinal);
            string line = (at < 0 ? raw : raw[..at]).Trim(), process = "", role = "", verb = line.Split(' ', 2)[0];
            if (at >= 0) { var p = raw[(at + In.Length)..].Split(", ", 2); (process, role) = (p[0].Trim(), p.Length > 1 ? p[1].Trim() : ""); }
            string? name = null;
            if (role.Length > 0)
            {
                // "press "Add one"", "set "Notes" "text"": the first quoted part is the control.
                var m = Regex.Match(line, "^(press|set|type|click) \"(?<n>[^\"]+)\"(?<rest>.*)$");
                if (!m.Success) return null;
                name = m.Groups["n"].Value;
                line = $"{m.Groups[1].Value} #1{m.Groups["rest"].Value}";
            }
            if (Parser.Parse(line, out _) is not { } c) return null;
            if (verb is not ("open" or "url" or "focus" or "press" or "set" or "type" or "click" or "key" or "scroll" or "wait" or "volume" or "song") || c.HasPoint) return null;
            if (process.Length == 0 && verb is not ("open" or "url" or "focus" or "wait" or "volume" or "song")) return null; // saved by an older version
            plan.Add(new(line, name, process, role));
        }
        return plan.Count is > 0 and <= 40 ? plan : null;
    }

    /// <summary>Runs the plan. Returns how many steps are done and why it stopped, or "" when all went as last time.</summary>
    internal static (int Done, string Why) Run(Engine engine, List<Step> plan, Action<string> passed)
    {
        engine.Seen();
        for (int i = 0; i < plan.Count; i++)
        {
            var s = plan[i];
            Element? on = null;
            for (var sw = Stopwatch.StartNew(); ; engine.Token.WaitHandle.WaitOne(60))
            {
                if (engine.Token.IsCancellationRequested) return (i, "stopped");
                string why = "";
                nint front = Native.GetForegroundWindow();
                if (s.Process.Length > 0 && !Native.ProcessName(front).Equals(s.Process, StringComparison.OrdinalIgnoreCase)) why = $"{s.Process} is not in front";
                else if (s.Name != null)
                {
                    var hits = engine.Read().Elements.Where(e => e.Name == s.Name && e.Role == s.Role).ToList();
                    if (hits.Count == 1 && hits[0].Enabled) on = hits[0];
                    else why = hits.Count == 0 ? $"there is no {s.Role} \"{s.Name}\"" : hits.Count > 1 ? $"there are {hits.Count} of \"{s.Name}\"" : $"\"{s.Name}\" is disabled";
                }
                if (why.Length == 0) break;
                if (sw.ElapsedMilliseconds > (i == 0 ? 700 : Patience)) return (i, why); // before the first step nothing is on its way
            }
            string line = on == null ? s.Line : s.For("#" + on.Id);
            var c = Parser.Parse(line, out _)!;
            engine.Human.Status(Plain.Describe(c, _ => on?.Name) + $" · {i + 1}/{plan.Count}");
            var r = engine.Run(c);
            if (!r.Ok) return (i, r.Note);
            passed(on == null ? line : s.For($"\"{on.Name}\""));
            if (c.Mutates && i + 1 < plan.Count) engine.Settle();
        }
        engine.Settle();
        return (plan.Count, engine.Doubt().Trim());
    }
}
