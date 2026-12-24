using System.IO;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>What a name in File Explorer or on the desktop would start. Explorer may hide the end of a name, so the file itself is looked up.</summary>
static partial class Explorer
{
    [GeneratedRegex(@"\.(exe|msi|msp|msix|msixbundle|appx|appxbundle|appinstaller|application|bat|cmd|com|pif|scr|ps1|vbs|vbe|js|jse|wsf|wsh|hta|reg|msc|cpl|jar|scf|inf|gadget|lnk)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ends();
    [GeneratedRegex(@"\.(exe|msi|msix|msixbundle|appx|appxbundle|appinstaller|bat|cmd|scr|ps1|vbs|hta|jar)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Within();
    /// <summary>A program that runs whatever stands behind its name.</summary>
    [GeneratedRegex(@"^\W*([a-z]:\\\S*\\)?(cmd|powershell|pwsh|wt|wsl|bash|wscript|cscript|mshta|rundll32|regsvr32|msiexec|reg|regedit|schtasks|certutil|bitsadmin|curl|wmic|explorer|control|forfiles|conhost)(\.exe)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Runs();

    /// <summary>Is this the name of a program or a script?</summary>
    public static bool Program(string name) => Ends().IsMatch(name.Trim());
    /// <summary>Does this text name a program, such as a finished download in a browser?</summary>
    public static bool Mentions(string text) => Within().IsMatch(text);
    /// <summary>A line that starts something. In the start menu a bare name is only an app; with more behind it, a command.</summary>
    public static bool Command(string line, bool alone) => Program(line.Trim('"', ' ')) || Within().IsMatch(line) || Runs().Match(line) is { Success: true } m && (alone || line.Trim().Length > m.Length);

    /// <summary>The same element with its kind and its text: what is only found under the pointer or the keyboard comes without.</summary>
    public static Element Known(Element e)
    {
        if (e.Role != "element") return e;
        try
        {
            string value = e.Node.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out var p) ? ((System.Windows.Automation.ValuePattern)p).Current.Value ?? "" : "";
            return e with { Role = e.Node.Current.ControlType.ProgrammaticName["ControlType.".Length..].ToLowerInvariant(), Value = value };
        }
        catch (Exception x) when (x is System.Windows.Automation.ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return e; }
    }

    /// <summary>The row of a list that this text or picture belongs to, or the thing itself.</summary>
    public static Element Row(Element e)
    {
        if (e.Role is "listitem" or "dataitem") return e;
        try
        {
            var up = e.Node;
            for (int i = 0; i < 4 && (up = System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(up)) != null; i++)
                if (up.Current.ControlType == System.Windows.Automation.ControlType.ListItem || up.Current.ControlType == System.Windows.Automation.ControlType.DataItem)
                    return e with { Role = "listitem", Name = up.Current.Name ?? "", Text = false };
        }
        catch (Exception x) when (x is System.Windows.Automation.ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        return e;
    }

    static bool Installed(string path) =>
        new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows }
            .Select(Environment.GetFolderPath).Any(d => d.Length > 0 && path.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Would opening `name` in one of these folders start a program that did not come through an installer? Shortcuts on the desktop are the user's own.</summary>
    public static bool Starts(string name, IEnumerable<string> folders, bool desktop)
    {
        name = name.Trim();
        if (name.Length == 0) return false;
        foreach (string folder in folders)
            try
            {
                foreach (string f in Directory.EnumerateFiles(folder))
                {
                    string file = Path.GetFileName(f);
                    if (!file.Equals(name, StringComparison.OrdinalIgnoreCase) && !Path.GetFileNameWithoutExtension(file).Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Program(file) && !Installed(f) && !(desktop && file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))) return true;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return Program(name) && !(desktop && name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) && !folders.Any(f => Installed(f + "\\"));
    }

    /// <summary>The same for a window that is open now. An empty name asks about what is selected there.</summary>
    public static bool Starts(string name, nint window)
    {
        if (Native.Class(window) is "Progman" or "WorkerW")
            return Starts(name, [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)], desktop: true);
        var work = Task.Run(() => Open(window, name.Length == 0));
        try { if (!work.Wait(1500)) return name.Length == 0 || Program(name); } catch (AggregateException) { return Program(name); }
        return name.Length == 0 ? work.Result.Any(p => Program(p) && !Installed(p)) : Starts(name, work.Result, desktop: false);
    }

    /// <summary>The folders of this window, one for every tab, or the selected files. A menu is a window of its own: then all of them.</summary>
    static List<string> Open(nint window, bool selected)
    {
        var mine = new List<string>(); var all = new List<string>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (dynamic w in shell.Windows())
            try
            {
                bool here = (nint)(long)w.HWND == window;
                var found = new List<string>();
                if (selected) foreach (dynamic i in w.Document.SelectedItems()) found.Add((string)i.Path);
                else found.Add((string)w.Document.Folder.Self.Path);
                all.AddRange(found);
                if (here) mine.AddRange(found);
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException) { }
        return mine.Count > 0 ? mine : all;
    }
}
