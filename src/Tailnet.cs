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
        if (!p.WaitForExit(ms)) { p.Kill(entireProcessTree: true); return (-1, (o.Wait(500) ? o.Result : "") + (e.Wait(500) ? e.Result : "")); } // it waits for the user's yes on its page, and has said where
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

    /// <summary>Is the address free for us? Null when something else uses it, or when it is open to the whole internet; true when it is already ours.</summary>
    internal static bool? Ours(string serve, int port)
    {
        try
        {
            var n = JsonNode.Parse(serve.Trim() is { Length: > 0 } s ? s : "{}") as JsonObject ?? [];
            if (n["AllowFunnel"] is JsonObject open && open.Any(o => o.Value?.GetValueKind() == JsonValueKind.True)) return null;
            if (n["TCP"]?["443"] == null) return false;
            var web = (n["Web"] as JsonObject)?.Where(w => w.Key.EndsWith(":443")).Select(w => w.Value?["Handlers"] as JsonObject).ToList();
            return web is [{ Count: 1 } one] && (string?)one["/"]?["Proxy"] == $"http://127.0.0.1:{port}" ? true : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }
    static bool? Ours(int port) => Ours(Run(6000, "serve", "status", "--json") is { Code: 0 } r ? r.Text : "?", port);

    /// <summary>Pass the private address on to the server on this PC. Returns what went wrong, or nothing.</summary>
    public static string Open(int port)
    {
        bool? ours = Ours(port);
        if (ours == null) return Lang.T("Tailscale su questo PC mostra già altro a quell'indirizzo, o è aperto a tutta Internet (Funnel). Non tocco nulla: guarda `tailscale serve status`.", "Tailscale on this PC already shows something else at that address, or is open to the whole internet (Funnel). I change nothing: see `tailscale serve status`.");
        var (code, text) = ours == true ? (0, "") : Run(15000, "serve", "--bg", "--https=443", $"http://127.0.0.1:{port}");
        string? page = Page(text);
        if (code == 0 && !Secure(Run(6000, "status", "--json").Text)) page = "https://login.tailscale.com/admin/dns"; // without certificates no browser opens the address
        else if (code == 0) return "";
        if (page != null) try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { }
        return page != null ? Lang.T($"Tailscale chiede un tuo sì. Ti ho aperto la sua pagina: attiva HTTPS, poi ridimmi «collega il telefono».\n{page}", $"Tailscale wants your yes. Its page is open now: turn on HTTPS, then tell me \"connect my phone\" again.\n{page}") : Lang.T("Tailscale ha rifiutato: ", "Tailscale refused: ") + text.Trim();
    }

    /// <summary>The page where Tailscale wants a yes the first time. Only the user may give it.</summary>
    internal static string? Page(string text) => System.Text.RegularExpressions.Regex.Match(text, @"https://login\.tailscale\.com/[\w/?=&.%-]+").Value is { Length: > 0 } u ? u : null;
    /// <summary>May this PC have a certificate?</summary>
    internal static bool Secure(string status) { try { return JsonNode.Parse(status)?["CertDomains"] is JsonArray { Count: > 0 }; } catch (JsonException) { return false; } }

    /// <summary>Close the way, if it is ours.</summary>
    public static void Close(int port) { if (Exe != null) try { if (Ours(port) == true) Run(8000, "serve", "--https=443", "off"); } catch (System.ComponentModel.Win32Exception) { } }
}
