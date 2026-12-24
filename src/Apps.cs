using System.Diagnostics;

namespace OpusDive;

/// <summary>Installed apps from the Start menu (desktop and Store), read once in the background.</summary>
static class Apps
{
    static readonly Dictionary<string, string[]> Aliases = new(StringComparer.CurrentCultureIgnoreCase)
    {
        ["notepad"] = ["blocco note", "notepad"], ["blocco note"] = ["blocco note", "notepad"],
        ["calculator"] = ["calcolatrice", "calculator"], ["calcolatrice"] = ["calcolatrice", "calculator"], ["calc"] = ["calcolatrice", "calculator"],
        ["explorer"] = ["esplora file", "file explorer"], ["file explorer"] = ["esplora file", "file explorer"], ["esplora risorse"] = ["esplora file", "file explorer"],
        ["settings"] = ["impostazioni", "settings"], ["impostazioni"] = ["impostazioni", "settings"],
        ["chrome"] = ["google chrome"], ["edge"] = ["microsoft edge"], ["vs code"] = ["visual studio code"], ["vscode"] = ["visual studio code"],
        ["paint"] = ["paint"], ["word"] = ["word", "microsoft word"], ["excel"] = ["excel", "microsoft excel"],
    };

    static readonly Task<List<(string Name, string Id)>> Index = Load();

    public static void Warm() => _ = Index;

    static Task<List<(string, string)>> Load()
    {
        var done = new TaskCompletionSource<List<(string, string)>>();
        var t = new Thread(() =>
        {
            var list = new List<(string, string)>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items()) list.Add(((string)item.Name, (string)item.Path));
            }
            catch (Exception e) { Console.Error.WriteLine("app list: " + e.Message); }
            done.SetResult(list);
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    /// <summary>Everything with just this name; a program comes before a page of the browser that is called the same.</summary>
    public static IEnumerable<string> Named(string name) => Index.Result.Where(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Id.Contains("._crx_")).Select(a => a.Id);

    public static (string Name, string Id)? Match(string wanted, bool exact = false)
    {
        var all = Index.Result;
        wanted = wanted.Trim();
        string[] names = Aliases.TryGetValue(wanted, out var alias) ? alias : [wanted];
        foreach (var n in names)
            foreach (var a in all) if (a.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)) return a;
        if (exact || wanted.Length < 3) return null;
        var near = all.Where(a => a.Name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase)
            && !a.Name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) && !a.Name.Contains("disinstalla", StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.Name.Length).ToList();
        return near.Count > 0 ? near[0] : null;
    }

    /// <summary>Launch by the id Windows gave us. The model's text only selects an entry, it is never executed.</summary>
    /// <summary>
    /// Started from a Claude Code session, this program inherits its variables and hands them on to every app it opens. One of them keeps programs
    /// from finding files in their own folder: with it the Paradox launcher cannot start its games ("spawn hoi4.exe ENOENT").
    /// </summary>
    public static void CleanEnvironment()
    {
        foreach (string k in Environment.GetEnvironmentVariables().Keys.Cast<string>().ToList())
            if (k.Equals("NoDefaultCurrentDirectoryInExePath", StringComparison.OrdinalIgnoreCase) || k.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase))
                Environment.SetEnvironmentVariable(k, null);
    }

    public static void Launch(string id) => Process.Start(new ProcessStartInfo("shell:AppsFolder\\" + id) { UseShellExecute = true })?.Dispose();
    public static void Browse(string url)
    {
        // Development: trials go to a window of their own, not into the browser with the user's history.
        if (Environment.GetEnvironmentVariable("OPUSDIVE_BROWSER") is { Length: > 0 } own) Process.Start(new ProcessStartInfo(own) { ArgumentList = { "--guest", url } })?.Dispose();
        else Open(url);
    }
    static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
}
