using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>This Claude process is of no use any more, but the task can go on with a fresh one.</summary>
sealed class StalledException(string message) : Exception(message);

interface IBrain : IAsyncDisposable
{
    /// <summary>What held up the last answer, for the log of slow answers. Never contains text of the task.</summary>
    string Delays => "";

    /// <summary>Tokens of the last whole reply, hidden thinking included; 0 when unknown.</summary>
    int Tokens => 0;

    /// <summary>False when a process that waited for work has ended meanwhile.</summary>
    bool Alive => true;

    /// <summary>The last whole answer, without what was said between two searches; "" when the brain does not tell.</summary>
    string Final => "";

    /// <summary>Did this address come up in a search? Always true for a brain that cannot search.</summary>
    bool Saw(string url) => true;

    /// <summary>Send one message and stream the reply text.</summary>
    IAsyncEnumerable<string> Ask(string text, byte[]? jpeg, CancellationToken ct);
}

/// <summary>
/// Claude through the user's own Claude Code CLI and plan. One process stays alive for the whole task:
/// it is started before the user asks, so a turn pays only for the model, never for a process start.
/// It has no tools, no MCP servers and an empty folder. It can only write text.
/// Only a process for work in the background (`apart`) may also search the web, and nothing else: it cannot even open a page, because the address
/// of a page could carry something out. If Claude Code reports any other tool, the process is ended before it gets the request answered.
/// </summary>
sealed class ClaudeCli : IBrain
{
    readonly Process _p;
    readonly string _dir;
    public bool Alive => !_p.HasExited;

    public static string? FindExe()
    {
        var dirs = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin") };
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(Path.IsPathFullyQualified));
        return dirs.Select(d => Path.Combine(d, "claude.exe")).FirstOrDefault(File.Exists);
    }

    static ProcessStartInfo Info(string cwd, params string[] args)
    {
        var i = new ProcessStartInfo(FindExe() ?? throw new InvalidOperationException("Claude Code CLI not found. Install it from claude.com/claude-code."))
        {
            WorkingDirectory = cwd, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) i.ArgumentList.Add(a);
        // The CLI signs in by itself. Settings inherited from a parent Claude session would point it elsewhere.
        foreach (var k in i.Environment.Keys.Where(k => k.StartsWith("ANTHROPIC_") || k.StartsWith("CLAUDE")).ToList()) i.Environment.Remove(k);
        i.Environment["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";
        return i;
    }

    public static bool SignedIn()
    {
        try
        {
            using var p = Process.Start(Info(Path.GetTempPath(), "auth", "status"))!;
            string s = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return JsonNode.Parse(s)?["loggedIn"]?.GetValue<bool>() == true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    readonly bool _web, _apart;
    readonly StringBuilder _sources = new();
    public string Final { get; private set; } = "";
    public bool Saw(string url) => !_web || _sources.ToString().Contains(url.TrimEnd('/', '.', ',', ')'), StringComparison.OrdinalIgnoreCase);

    public ClaudeCli(Tier tier, string system, bool web = false, bool apart = false)
    {
        (_web, _apart) = (web, apart);
        _dir = Directory.CreateTempSubdirectory("opusdive-").FullName;
        var info = Info(_dir, "-p", "--verbose", "--include-partial-messages", "--input-format", "stream-json",
            "--output-format", "stream-json", "--tools", web ? "WebSearch" : "", "--strict-mcp-config", "--disable-slash-commands",
            "--no-session-persistence", "--setting-sources", "", "--model", tier.Model, "--effort", tier.Effort, "--system-prompt", system);
        if (web) foreach (string a in new[] { "--allowedTools", "WebSearch", "--permission-mode", "dontAsk", "--permission-prompts", "none", "--restricted", "--no-chrome" }) info.ArgumentList.Add(a);
        if (!tier.Think) info.Environment["MAX_THINKING_TOKENS"] = "0"; // speed tier: act, do not ponder
        _p = Process.Start(info)!;
        _p.ErrorDataReceived += (_, _) => { };
        _p.BeginErrorReadLine();
        _ = Pump();
    }

    public async IAsyncEnumerable<string> Ask(string text, byte[]? jpeg, [EnumeratorCancellation] CancellationToken ct)
    {
        var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } };
        if (jpeg != null)
            content.Add(new JsonObject { ["type"] = "image", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = System.Convert.ToBase64String(jpeg) } });
        var msg = new JsonObject { ["type"] = "user", ["message"] = new JsonObject { ["role"] = "user", ["content"] = content } };
        (_retries, _finishMs) = (0, 0);
        if (_owed)
        {
            var sw = Stopwatch.StartNew();
            try { await Finish(); } finally { _finishMs = sw.ElapsedMilliseconds; }
        }
        // Never cancel a write: half a line would break every message after it.
        await _p.StandardInput.WriteLineAsync(msg.ToJsonString());
        await _p.StandardInput.FlushAsync(CancellationToken.None);
        _owed = true;
        try
        {
            while (await _out.Reader.WaitToReadAsync(ct))
                while (_out.Reader.TryRead(out string? line))
                {
                    ct.ThrowIfCancellationRequested();
                    JsonNode? e;
                    try { e = JsonNode.Parse(line); } catch (JsonException) { continue; }
                    string? type = (string?)e?["type"];
                    if (type == "system" && (string?)e!["subtype"] == "api_retry") _retries++;
                    if (_web && type == "system" && (string?)e!["subtype"] == "init" && !OnlySearch(e!))
                    {
                        try { _p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                        throw new InvalidOperationException(Lang.T("Claude Code ha dato alla ricerca più strumenti del previsto: l'ho fermata.", "Claude Code gave the search more tools than it should have: stopped."));
                    }
                    if (_web && type == "user" && _sources.Length < 2_000_000) _sources.Append(line.Replace("\\/", "/")).Append('\n');
                    if (type == "stream_event" && (string?)e!["event"]?["delta"]?["type"] == "text_delta")
                        yield return (string?)e["event"]!["delta"]!["text"] ?? "";
                    else if (type == "result")
                    {
                        _owed = false;
                        Tokens = (int?)e!["usage"]?["output_tokens"] ?? 0;
                        Final = e["result"] is JsonValue whole && whole.TryGetValue(out string? all) ? all : "";
                        if ((bool?)e["is_error"] == true)
                        {
                            string why = (string?)e["result"] ?? "Claude reported an error";
                            if (why.Contains("auth", StringComparison.OrdinalIgnoreCase) || why.Contains("login", StringComparison.OrdinalIgnoreCase))
                                why += " Run `claude auth login` once.";
                            throw new InvalidOperationException(why);
                        }
                        yield break;
                    }
                }
            _owed = false;
            throw new StalledException("the Claude CLI closed unexpectedly");
        }
        finally { if (_owed) Interrupt(); }
    }

    /// <summary>Is the web search the only tool of this process?</summary>
    internal static bool OnlySearch(JsonNode init) =>
        init["tools"] is JsonArray tools && tools.All(t => (string?)t == "WebSearch") && init["mcp_servers"] is not JsonArray { Count: > 0 };

    readonly Channel<string> _out = Channel.CreateUnbounded<string>();
    public int Tokens { get; private set; }
    int _retries; long _finishMs;
    public string Delays => $"end of the broken-off reply {_finishMs} ms, retries by the service {_retries}";
    bool _owed; // a reply was broken off: its end is still to come

    /// <summary>One reader for the whole life of the process, so breaking off a reply cannot lose half a line.</summary>
    async Task Pump()
    {
        try { while (await _p.StandardOutput.ReadLineAsync() is { } line) { if (!Usage.Note(line)) Spend(line); _out.Writer.TryWrite(line); } }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
        _out.Writer.TryComplete();
    }

    double _spent; // Claude Code adds up the cost over the whole session
    void Spend(string line)
    {
        if (!line.Contains("\"type\":\"result\"") || Regex.Match(line, "\"total_cost_usd\":([0-9.eE+-]+)") is not { Success: true } m
            || !double.TryParse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out double all)) return;
        if (_apart) Usage.Apart(all - _spent); else Usage.Add(all - _spent);
        _spent = all;
    }

    void Interrupt()
    {
        try
        {
            _p.StandardInput.WriteLine("{\"type\":\"control_request\",\"request_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"request\":{\"subtype\":\"interrupt\"}}");
            _p.StandardInput.Flush();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
    }

    /// <summary>Skip what is left of a reply that was broken off.</summary>
    async Task Finish()
    {
        using var limit = new CancellationTokenSource(3000);
        try
        {
            while (await _out.Reader.WaitToReadAsync(limit.Token))
                while (_out.Reader.TryRead(out string? line))
                    if (line.Contains("\"type\":\"result\"")) { _owed = false; return; }
        }
        catch (OperationCanceledException) { }
        throw new StalledException("Claude did not take the correction");
    }

    public ValueTask DisposeAsync()
    {
        try { if (!_p.HasExited) _p.Kill(entireProcessTree: true); _p.WaitForExit(1000); } catch (InvalidOperationException) { }
        _p.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return ValueTask.CompletedTask;
    }
}
