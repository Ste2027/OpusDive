using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpusDive;

/// <summary>
/// The way from the phone to this PC: Tailscale, a private network of the user's own devices. It is installed and signed in by the user. OpusDive only
/// asks for the PC's name in it, and after a yes tells it to pass that address on to the server on this PC.
/// </summary>
static class Tailnet
{
    static string? Exe => new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(f => Path.Combine(Environment.GetFolderPath(f), "Tailscale", "tailscale.exe")).FirstOrDefault(File.Exists);

    static (int Code, string Text) Run(int ms, params string[] args)
    {
        var i = new ProcessStartInfo(Exe!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in args) i.ArgumentList.Add(a);
        using var p = Process.Start(i)!;
        var (o, e) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        if (!p.WaitForExit(ms)) { p.Kill(entireProcessTree: true); return (-1, o.Wait(500) ? o.Result : ""); }
        return (p.ExitCode, o.Result + e.Result);
    }

    /// <summary>The PC's name in the private network, or why there is none.</summary>
    internal static (string? Host, string Why) Read(string status)
    {
        try
        {
            var n = JsonNode.Parse(status);
            if ((string?)n?["BackendState"] != "Running") return (null, Lang.T("Tailscale c'è, ma non è collegato. Apri Tailscale dalla barra delle applicazioni e accedi, poi ridimmelo.", "Tailscale is there but not connected. Open it from the taskbar and sign in, then tell me again."));
            string host = ((string?)n["Self"]?["DNSName"] ?? "").TrimEnd('.');
            return host.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase) ? (host, "") : (null, Lang.T("Tailscale non ha dato un nome a questo PC: attiva MagicDNS nelle sue impostazioni.", "Tailscale gave this PC no name: turn on MagicDNS in its settings."));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return (null, Lang.T("Tailscale non risponde.", "Tailscale does not answer.")); }
    }

    public static (string? Host, string Why) Find()
    {
        if (Exe == null) return (null, Lang.T("Per il telefono serve Tailscale, gratuito, sul PC e sul telefono: tailscale.com/download. Installalo e accedi, poi ridimmelo.", "The phone needs Tailscale, which is free, on the PC and on the phone: tailscale.com/download. Install it and sign in, then tell me again."));
        try { return Read(Run(6000, "status", "--json").Text); }
        catch (System.ComponentModel.Win32Exception) { return (null, Lang.T("Tailscale non si avvia.", "Tailscale does not start.")); }
    }

    /// <summary>Pass the private address on to the server on this PC. Returns what went wrong, or nothing.</summary>
    public static string Open(int port)
    {
        var (code, text) = Run(15000, "serve", "--bg", "--https=443", $"http://127.0.0.1:{port}");
        // The first time Tailscale wants a yes on its own page: only the user may give it.
        string? page = System.Text.RegularExpressions.Regex.Match(text, @"https://login\.tailscale\.com/\S+").Value is { Length: > 0 } u ? u : null;
        return code == 0 ? "" : page != null ? Lang.T($"Tailscale chiede un tuo sì sulla sua pagina: {page}", $"Tailscale wants your yes on its page: {page}") : Lang.T("Tailscale ha rifiutato: ", "Tailscale refused: ") + text.Trim();
    }

    public static void Close() { if (Exe != null) try { Run(8000, "serve", "--https=443", "off"); } catch (System.ComponentModel.Win32Exception) { } }
}
