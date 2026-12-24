using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// The phones that may ask this PC for something. A phone proves itself with a key that it made and cannot give away; the PC keeps only the public
/// half. It joins with a code that works once, for five minutes, and after a yes at the PC. There is no password and no cookie, so there is nothing to
/// guess and nothing a foreign page could send along.
/// </summary>
sealed class Phones(Func<DateTime> clock)
{
    public sealed record Device(string Id, string Name, string Key, DateTime Since) { public Push.Address? Push { get; init; } }
    public const string FileName = "opusdive-phones.json";
    static string PathOf => Path.Combine(Settings.Folder, FileName);
    static readonly TimeSpan Slack = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(5);
    const int Tries = 5;

    readonly object _lock = new();
    readonly Dictionary<string, DateTime> _used = []; // signatures already seen
    string? _code; DateTime _until; int _wrong;

    /// <summary>Unreadable without a good copy: no phone gets in.</summary>
    public static List<Device> All => Store.List<Device>(PathOf, d => d is { Id: not null, Key: not null });
    static void Save(List<Device> all) => Store.Save(PathOf, all);

    /// <summary>A new code; an older one ends.</summary>
    public string Invite()
    {
        lock (_lock) { (_until, _wrong) = (clock() + CodeLife, 0); return _code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)); }
    }
    public bool Inviting { get { lock (_lock) return _code != null && clock() <= _until; } }

    /// <summary>Is the code right? It is used up by the first right answer, and ends after a few wrong ones.</summary>
    bool Redeem(string code)
    {
        lock (_lock)
        {
            if (_code == null || clock() > _until) { _code = null; return false; }
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(_code))) { _code = null; return true; }
            if (++_wrong >= Tries) _code = null;
            return false;
        }
    }

    static string IdOf(byte[] key) => Convert.ToHexString(SHA256.HashData(key))[..16];

    /// <summary>The four digits that the phone and the PC both show: they differ when somebody in between swapped the key.</summary>
    public static string Digits(string code, byte[] key) =>
        (BitConverter.ToUInt32(SHA256.HashData([.. Encoding.UTF8.GetBytes(code), .. key])) % 10000).ToString("0000");

    /// <summary>A phone wants in. `agree` shows the digits at the PC and waits for a yes. Returns its id, or null.</summary>
    public string? Join(string code, string key64, string name, Func<string, string, bool> agree)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(key64);
            using var test = ECDsa.Create();
            test.ImportSubjectPublicKeyInfo(key, out int read);
            if (read != key.Length || test.KeySize != 256) return null;
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
        name = Regex.Replace(name, @"[^\p{L}\p{N} ._-]", "").Trim();
        name = name.Length is 0 ? "Telefono" : name.Length > 30 ? name[..30] : name;
        if (!Redeem(code) || !agree(name, Digits(code, key))) return null;
        lock (_lock)
        {
            var all = All;
            all.RemoveAll(d => d.Id == IdOf(key));
            all.Add(new(IdOf(key), name, key64, clock()));
            Save(all);
        }
        return IdOf(key);
    }

    public void Remove(string? id = null) { lock (_lock) { var all = All; if (id == null) all.Clear(); else all.RemoveAll(d => d.Id == id); Save(all); } }

    /// <summary>Where this phone wants its notifications; null for none.</summary>
    public void Notify(string id, Push.Address? to) { lock (_lock) { var all = All; int i = all.FindIndex(d => d.Id == id); if (i < 0) return; all[i] = all[i] with { Push = to }; Save(all); } }

    /// <summary>What the phone signs: everything that decides what happens.</summary>
    public static byte[] Signed(string method, string path, string time, string nonce, byte[] body) =>
        Encoding.UTF8.GetBytes($"{method}\n{path}\n{time}\n{nonce}\n{Convert.ToHexString(SHA256.HashData(body))}");

    /// <summary>Whose request is this? Null when the key is unknown, the signature is wrong, the time is off or it was sent before.</summary>
    public Device? Who(string method, string path, string id, string time, string nonce, string sign, byte[] body)
    {
        var now = clock();
        if (!long.TryParse(time, out long ms) || ms is < 0 or > 4102444800000 || (now.ToUniversalTime() - DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime).Duration() > Slack || nonce.Length is < 16 or > 64) return null;
        if (All.FirstOrDefault(d => d.Id == id) is not { } device) return null;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(device.Key), out _);
            if (!key.VerifyData(Signed(method, path, time, nonce, body), Convert.FromBase64String(sign), HashAlgorithmName.SHA256)) return null;
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
        lock (_lock)
        {
            foreach (string old in _used.Where(u => now - u.Value > Slack + Slack).Select(u => u.Key).ToList()) _used.Remove(old);
            // The nonce, not the signature: for one message there are two valid signatures.
            return _used.TryAdd(id + nonce, now) ? device : null;
        }
    }
}

/// <summary>
/// A very small web server that only programs on this PC can reach. The way to the phone is made by Tailscale, which adds encryption and lets in only
/// the user's own devices; this class trusts neither and checks every request itself. It answers one request per connection.
/// </summary>
sealed class PhoneServer : IDisposable
{
    public sealed record Request(string Method, string Path, byte[] Body, Phones.Device Device);
    public sealed record Reply(int Status, string Type, byte[] Body)
    {
        public static Reply Json(JsonNode n, int status = 200) => new(status, "application/json", Encoding.UTF8.GetBytes(n.ToJsonString()));
        public static Reply None(int status) => new(status, "text/plain", []);
    }

    const int MostHead = 16384, MostBody = 16384, MostOpen = 24;
    readonly TcpListener _in;
    readonly Phones _phones;
    readonly Func<Request, Task<Reply>> _answer;
    readonly Func<string, string, bool> _agree;
    readonly CancellationTokenSource _end = new();
    int _open;

    public int Port => ((IPEndPoint)_in.LocalEndpoint).Port;

    /// <summary>`answer` gets only requests of a known phone.</summary>
    public PhoneServer(Phones phones, int port, Func<Request, Task<Reply>> answer, Func<string, string, bool> agree)
    {
        (_phones, _answer, _agree) = (phones, answer, agree);
        _in = new(IPAddress.Loopback, port); // never another address: nothing on the home network can connect
        _in.Start();
        _ = Accept();
    }

    async Task Accept()
    {
        try
        {
            while (true)
            {
                var c = await _in.AcceptTcpClientAsync(_end.Token);
                if (Interlocked.Increment(ref _open) > MostOpen) { Interlocked.Decrement(ref _open); c.Dispose(); continue; }
                _ = Task.Run(async () =>
                {
                    try { using (c) { var s = c.GetStream(); await One(s); await Over(c, s); } }
                    catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
                    finally { Interlocked.Decrement(ref _open); }
                });
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    /// <summary>Take in what is still on its way before closing: Windows throws away an answer when something was left unread.</summary>
    static async Task Over(TcpClient c, NetworkStream s)
    {
        c.Client.Shutdown(SocketShutdown.Send);
        using var limit = new CancellationTokenSource(500);
        var rest = new byte[8192];
        for (int all = 0; all < 1 << 18;) { int n = await s.ReadAsync(rest, limit.Token); if (n == 0) return; all += n; }
    }

    static bool Local(string host) => Regex.IsMatch(host, @"^(127\.0\.0\.1|localhost)(:\d+)?$|^[a-z0-9-]+(\.[a-z0-9-]+)+\.ts\.net$", RegexOptions.IgnoreCase);

    async Task One(NetworkStream s)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
        limit.CancelAfter(10000);
        // Head
        var head = new List<byte>(1024);
        var one = new byte[2048];
        int split = -1, got = 0;
        while (split < 0)
        {
            int n = await s.ReadAsync(one, limit.Token);
            if (n == 0) return;
            head.AddRange(one.AsSpan(0, n));
            split = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(head).IndexOf("\r\n\r\n"u8);
            if (split < 0 && head.Count > MostHead) { await Send(s, Reply.None(431), limit.Token); return; }
        }
        string[] lines = Encoding.ASCII.GetString([.. head.Take(split)]).Split("\r\n");
        if (lines[0].Split(' ') is not [var method, var path, "HTTP/1.1" or "HTTP/1.0"] || method is not ("GET" or "POST") || !path.StartsWith('/') || path.Length > 300) { await Send(s, Reply.None(400), limit.Token); return; }
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string l in lines.Skip(1))
            if (l.IndexOf(':') is > 0 and var at && !h.TryAdd(l[..at], l[(at + 1)..].Trim())) { await Send(s, Reply.None(400), limit.Token); return; } // a header twice is a trick
        // Funnel, Tailscale's door to the open internet, is not let in.
        // A page of another site can reach a local address by a name of its own: only names that are ours are answered.
        if (!Local(h.GetValueOrDefault("Host", "")) || h.TryGetValue("Origin", out string? origin) && !(Uri.TryCreate(origin, UriKind.Absolute, out var o) && o.Authority.Equals(h["Host"], StringComparison.OrdinalIgnoreCase))
            || h.ContainsKey("Transfer-Encoding") || h.ContainsKey("Tailscale-Funnel-Request")) { await Send(s, Reply.None(403), limit.Token); return; }
        int size = 0;
        if (h.TryGetValue("Content-Length", out string? length) && (!int.TryParse(length, out size) || size is < 0 or > MostBody)) { await Send(s, Reply.None(413), limit.Token); return; }
        var body = new byte[size];
        got = Math.Min(size, head.Count - split - 4);
        head.CopyTo(split + 4, body, 0, got);
        while (got < size) { int n = await s.ReadAsync(body.AsMemory(got), limit.Token); if (n == 0) return; got += n; }
        limit.CancelAfter(Timeout.Infinite);

        Reply reply;
        if (method == "GET" && PhonePage.File(path) is { } file) reply = file; // the empty app: no data of this PC in it
        else if (method == "POST" && path == "/pair") reply = await Task.Run(() => Pair(body));
        else if (_phones.Who(method, path, h.GetValueOrDefault("X-Phone", ""), h.GetValueOrDefault("X-Time", ""), h.GetValueOrDefault("X-Nonce", ""), h.GetValueOrDefault("X-Sign", ""), body) is { } device)
            try { reply = await _answer(new(method, path, body, device)); }
            catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { reply = Reply.None(400); }
        else reply = Reply.None(401);
        using var last = new CancellationTokenSource(10000);
        await Send(s, reply, last.Token);
    }

    Reply Pair(byte[] body)
    {
        try
        {
            var n = JsonNode.Parse(body);
            string T(string k) => (string?)n?[k] ?? "";
            return _phones.Join(T("code"), T("key"), T("name"), _agree) is { } id ? Reply.Json(new JsonObject { ["id"] = id }) : Reply.None(403);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return Reply.None(400); }
    }

    static readonly Dictionary<int, string> Words = new() { [200] = "OK", [400] = "Bad Request", [401] = "Unauthorized", [403] = "Forbidden", [404] = "Not Found", [409] = "Conflict", [413] = "Too Large", [429] = "Too Many", [431] = "Too Large" };
    static async Task Send(NetworkStream s, Reply r, CancellationToken ct)
    {
        string head = $"HTTP/1.1 {r.Status} {Words.GetValueOrDefault(r.Status, "Error")}\r\nContent-Type: {r.Type}\r\nContent-Length: {r.Body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"
            + "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' blob:; connect-src 'self'; manifest-src 'self'; worker-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n\r\n";
        await s.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes(head), .. r.Body], ct);
        await s.FlushAsync(ct);
    }

    public void Dispose() { _end.Cancel(); _in.Stop(); }
}

/// <summary>The files of the app on the phone, packed into the program.</summary>
static class PhonePage
{
    static readonly ConcurrentDictionary<string, PhoneServer.Reply?> Known = new();
    public static PhoneServer.Reply? File(string path) => path switch
    {
        "/" => Get("index.html", "text/html; charset=utf-8"), "/app.js" => Get("app.js", "text/javascript; charset=utf-8"), "/app.css" => Get("app.css", "text/css; charset=utf-8"),
        "/app.webmanifest" => Get("app.webmanifest", "application/manifest+json"), "/icon.png" => Get("icon.png", "image/png"), "/sw.js" => Get("sw.js", "text/javascript; charset=utf-8"), _ => null,
    };
    static PhoneServer.Reply? Get(string name, string type) => Known.GetOrAdd(name, n =>
    {
        using var s = typeof(PhonePage).Assembly.GetManifestResourceStream("phone." + n);
        if (s == null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return new(200, type, m.ToArray());
    });
}
