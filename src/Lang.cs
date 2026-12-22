using System.IO;

namespace OpusDive;

/// <summary>What the person reads: Italian on an Italian Windows, English everywhere else. OPUSDIVE_LANG=it or en overrides it.</summary>
static class Lang
{
    public static bool It { get; set; } =
        (Environment.GetEnvironmentVariable("OPUSDIVE_LANG") is { Length: > 0 } l ? l : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName).StartsWith("it", StringComparison.OrdinalIgnoreCase);

    public static string T(string it, string en) => It ? it : en;
}

/// <summary>Where notes, routines, the speech model and the list of blocked apps live: next to the program, or in the project when it was built there.</summary>
static class Home
{
    public static string Folder { get; } = Find();

    static string Find()
    {
        var here = new DirectoryInfo(AppContext.BaseDirectory);
        return here.Parent is { } up && File.Exists(Path.Combine(up.FullName, "src", "opusdive.csproj")) ? up.FullName : here.FullName;
    }
}
