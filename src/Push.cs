using System.Buffers.Text;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpusDive;

/// <summary>
/// Notifications on the phone while the app is closed (Web Push, RFC 8030, 8291 and 8292). They travel through the service of the phone's browser, Google's or
/// Apple's for example. The text is encrypted here and only the phone can open it: that service sees that something came, not what.
/// </summary>
static class Push
{
    /// <summary>Where a phone gets its notifications, as its browser told it.</summary>
    public sealed record Address(string Endpoint, string Key, string Auth);
    public const string FileName = "opusdive-push.key";
    static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
    static readonly object Lock = new();

    static byte[] D(string s) => Base64Url.DecodeFromChars(s.TrimEnd('='));
    static ECParameters P(byte[] pub, byte[]? d = null) => new() { Curve = ECCurve.NamedCurves.nistP256, D = d, Q = new() { X = pub[1..33], Y = pub[33..65] } };
    static byte[] Point(ECParameters p) => [4, .. p.Q.X!, .. p.Q.Y!];

    /// <summary>This PC's own key for notifications. Windows encrypts the file for this user.</summary>
    static ECDsa Mine()
    {
        lock (Lock)
        {
            string path = Path.Combine(Settings.Folder, FileName);
            var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            try
            {
                if (File.Exists(path)) { key.ImportPkcs8PrivateKey(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser), out _); return key; }
            }
            catch (CryptographicException) { key.Dispose(); key = ECDsa.Create(ECCurve.NamedCurves.nistP256); } // from another PC or user: phones have to ask again
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllBytes(path, ProtectedData.Protect(key.ExportPkcs8PrivateKey(), null, DataProtectionScope.CurrentUser));
            return key;
        }
    }
    public static string PublicKey { get { using var k = Mine(); return Base64Url.EncodeToString(Point(k.ExportParameters(false))); } }

    /// <summary>The address comes from the phone, so the PC only ever writes to the known services and never to a place on the home network.</summary>
    public static bool Good(Address a)
    {
        try
        {
            return Uri.TryCreate(a.Endpoint, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo.Length == 0 && a.Endpoint.Length < 1000
                && (u.Host == "fcm.googleapis.com" || new[] { ".push.apple.com", ".push.services.mozilla.com", ".notify.windows.com" }.Any(h => u.Host.EndsWith(h, StringComparison.OrdinalIgnoreCase)))
                && D(a.Key) is { Length: 65 } k && k[0] == 4 && D(a.Auth).Length == 16;
        }
        catch (FormatException) { return false; }
    }

    internal static byte[] Seal(byte[] text, ECDiffieHellman mine, byte[] theirs, byte[] auth, byte[] salt)
    {
        byte[] me = Point(mine.ExportParameters(false));
        using var them = ECDiffieHellman.Create(P(theirs));
        byte[] shared = mine.DeriveRawSecretAgreement(them.PublicKey);
        byte[] first = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. theirs, .. me]);
        byte[] key = HKDF.DeriveKey(HashAlgorithmName.SHA256, first, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        byte[] nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, first, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());
        byte[] plain = [.. text, 2], hidden = new byte[plain.Length], tag = new byte[16];
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(nonce, plain, hidden, tag);
        return [.. salt, 0, 0, 16, 0, (byte)me.Length, .. me, .. hidden, .. tag];
    }
    internal static byte[] Seal(byte[] text, byte[] pub, byte[] priv, byte[] theirs, byte[] auth, byte[] salt) { using var k = ECDiffieHellman.Create(P(pub, priv)); return Seal(text, k, theirs, auth, salt); }

    internal static HttpRequestMessage Letter(Address a, string title, string text, DateTimeOffset now)
    {
        static string Cut(string s, int most) => s.Length > most ? s[..most] + "…" : s;
        byte[] body = Encoding.UTF8.GetBytes(new JsonObject { ["t"] = Cut(title, 80), ["b"] = Cut(text, 400) }.ToJsonString());
        using var once = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var id = Mine();
        string head = Base64Url.EncodeToString("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"u8) + "." + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
            new JsonObject { ["aud"] = new Uri(a.Endpoint).GetLeftPart(UriPartial.Authority), ["exp"] = now.AddHours(12).ToUnixTimeSeconds(), ["sub"] = "mailto:push@example.com" }.ToJsonString())); // nothing about the user
        string sign = Base64Url.EncodeToString(id.SignData(Encoding.ASCII.GetBytes(head), HashAlgorithmName.SHA256));
        var m = new HttpRequestMessage(HttpMethod.Post, a.Endpoint) { Content = new ByteArrayContent(Seal(body, once, D(a.Key), D(a.Auth), RandomNumberGenerator.GetBytes(16))) };
        m.Content.Headers.ContentType = new("application/octet-stream");
        m.Content.Headers.ContentEncoding.Add("aes128gcm");
        m.Headers.TryAddWithoutValidation("Authorization", $"vapid t={head}.{sign}, k={Base64Url.EncodeToString(Point(id.ExportParameters(false)))}");
        m.Headers.Add("TTL", "3600"); // an hour later it is no news any more
        m.Headers.Add("Urgency", "high");
        return m;
    }

    /// <summary>Send one. False when the phone has ended its notifications, so the address can go.</summary>
    public static async Task<bool> Send(Address a, string title, string text)
    {
        if (!Good(a)) return false;
        try
        {
            using var r = await Http.SendAsync(Letter(a, title, text, DateTimeOffset.UtcNow));
            if (!r.IsSuccessStatusCode) Console.Error.WriteLine($"push: {(int)r.StatusCode}");
            return r.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Gone);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or CryptographicException or IOException) { Console.Error.WriteLine("push: " + e.Message); return true; }
    }
}
