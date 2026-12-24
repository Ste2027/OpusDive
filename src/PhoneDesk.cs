using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>Installed Steam games, from Steam's own files on this PC. No account and no network.</summary>
static partial class SteamGames
{
    public sealed record Game(string Id, string Name);
    [GeneratedRegex("^\\s*\"(?<k>[^\"]+)\"\\s+\"(?<v>(?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Multiline)] private static partial Regex Pair();
    [GeneratedRegex(@"^(Steamworks Common|Steam Linux Runtime|Proton\b|SteamVR|Steam Controller)|\b(Dedicated Server|SDK|Redistributables?)\b", RegexOptions.IgnoreCase)] private static partial Regex Tool();

    static string? Home => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string is { Length: > 0 } p ? Path.GetFullPath(p) : null;

    /// <summary>One `appmanifest` file; null for tools and for games that are not wholly there.</summary>
    internal static Game? Read(string manifest)
    {
        string? One(string key) => Pair().Matches(manifest).FirstOrDefault(m => m.Groups["k"].Value.Equals(key, StringComparison.OrdinalIgnoreCase))?.Groups["v"].Value;
        return One("appid") is { } id && id.All(char.IsAsciiDigit) && One("name") is { Length: > 0 } name && !Tool().IsMatch(name) && int.TryParse(One("StateFlags"), out int state) && (state & 4) != 0 ? new(id, Regex.Unescape(name)) : null;
    }

    public static List<Game> All(string? home = null)
    {
        home ??= Home;
        var games = new List<Game>();
        try
        {
            if (home == null) return games;
            string list = Path.Combine(home, "steamapps", "libraryfolders.vdf");
            var folders = File.Exists(list) ? Pair().Matches(File.ReadAllText(list)).Where(m => m.Groups["k"].Value == "path").Select(m => m.Groups["v"].Value.Replace(@"\\", @"\")).ToList() : [];
            foreach (string f in folders.Append(home).Distinct(StringComparer.OrdinalIgnoreCase).Select(f => Path.Combine(f, "steamapps")).Where(Directory.Exists))
                foreach (string file in Directory.EnumerateFiles(f, "appmanifest_*.acf"))
                    try { if (Read(File.ReadAllText(file)) is { } g) games.Add(g); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return [.. games.DistinctBy(g => g.Id).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The cover, when Steam has it on this PC.</summary>
    public static byte[]? Cover(string id)
    {
        if (Home is not { } home || id.Length is 0 or > 12 || !id.All(char.IsAsciiDigit)) return null;
        string cache = Path.Combine(home, "appcache", "librarycache");
        try
        {
            string[] near = [Path.Combine(cache, id, "library_600x900.jpg"), Path.Combine(cache, id + "_library_600x900.jpg"), Path.Combine(cache, id, "header.jpg")];
            string? file = near.FirstOrDefault(File.Exists) ?? (Directory.Exists(Path.Combine(cache, id)) ? new[] { "library_600x900.jpg", "library_capsule.jpg", "library_header.jpg" }.SelectMany(n => Directory.EnumerateFiles(Path.Combine(cache, id), n, SearchOption.AllDirectories)).FirstOrDefault() : null);
            return file != null && new FileInfo(file).Length < 2_000_000 ? File.ReadAllBytes(file) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>
/// What a phone may do. It starts games that are installed and routines that are saved, presses play, asks Claude in words and stops everything.
/// Whatever is risky is still asked at the PC, never on the phone. What would go on by itself later, or changes OpusDive, is refused from there.
/// </summary>
sealed class PhoneDesk(Func<PhoneDesk.Now> now, Func<string, bool> ask, Action stop)
{
    /// <summary>Keeps where a phone wants its notifications, or that it wants none.</summary>
    public Action<string, Push.Address?>? Notify { get; set; }

    /// <summary>What the island shows. `Asks`: it waits for a yes at the PC.</summary>
    public sealed record Now(bool Busy, bool Asks, string Title, string Step, string Last, bool Ok, int Count);

    /// <summary>Starts a game by its number; tests put something else here.</summary>
    public Func<string, bool> Launch { get; set; } = id =>
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"steam://rungameid/{id}") { UseShellExecute = true })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    };
    public Func<List<SteamGames.Game>> Games { get; set; } = () => SteamGames.All();
    public Func<bool> Locked { get; set; } = () => Native.Locked;

    /// <summary>Requests that would change OpusDive itself or start again without anybody there. Null when it may run.</summary>
    internal static string? Refused(string say)
    {
        var t = DateTime.Now;
        bool own = Schedule.Changes(say, t) || Later.Changes(say, t) || Events.Changes(say) || Routines.Changes(say) || Initiative.Changes(say) || Memory.Concerns(say) || Name.Concerns(say) || Diary.Deletes(say) || Observe.Asks(say) != null || Spectator.Asks(say);
        return own ? Lang.T("Questo si imposta solo dal PC.", "This can only be set at the PC.") : null;
    }

    static JsonObject Told(string text, bool ok = true) => new() { ["ok"] = ok, ["text"] = text };

    public async Task<PhoneServer.Reply> Answer(PhoneServer.Request r)
    {
        switch (r.Method, r.Path)
        {
            case ("GET", "/state"):
                var n = now();
                return PhoneServer.Reply.Json(new JsonObject { ["busy"] = n.Busy, ["asks"] = n.Asks, ["title"] = n.Title, ["step"] = n.Step, ["last"] = n.Last, ["ok"] = n.Ok, ["count"] = n.Count, ["locked"] = Locked() });
            case ("GET", "/tiles"):
                return await Task.Run(() => PhoneServer.Reply.Json(new JsonObject
                {
                    ["pc"] = Environment.MachineName,
                    ["games"] = new JsonArray([.. Games().Select(g => (JsonNode)new JsonObject { ["id"] = g.Id, ["name"] = g.Name })]),
                    ["routines"] = new JsonArray([.. Routines.Names.Select(x => (JsonNode)x!)]),
                    ["later"] = new JsonArray([.. Later.All.OrderBy(j => j.At).Select(j => (JsonNode)new JsonObject { ["what"] = j.What, ["at"] = new DateTimeOffset(j.At).ToUnixTimeMilliseconds() })]),
                }));
            case ("GET", "/song"):
                return await Task.Run(() => PhoneServer.Reply.Json(Told(AppSound.Song())));
            case ("GET", var p) when p.StartsWith("/cover/"):
                return await Task.Run(() => SteamGames.Cover(p[7..]) is { } jpg ? new PhoneServer.Reply(200, "image/jpeg", jpg) : PhoneServer.Reply.None(404));
            case ("GET", var p) when p.StartsWith("/icon/"):
                return await Task.Run(() => AppIcon.Of(p[6..]) is { } png ? new PhoneServer.Reply(200, "image/png", png) : PhoneServer.Reply.None(404));
            case ("GET", "/push"):
                return PhoneServer.Reply.Json(new JsonObject { ["key"] = Push.PublicKey, ["on"] = r.Device.Push != null });
            case ("POST", "/push"):
                var sent = JsonNode.Parse(r.Body);
                string F(string k) => (string?)sent?[k] ?? "";
                Push.Address? to = F("endpoint").Length > 0 ? new(F("endpoint"), F("key"), F("auth")) : null;
                if (to != null && !Push.Good(to)) return PhoneServer.Reply.Json(Told(Lang.T("Non conosco il servizio di notifiche di questo browser.", "I do not know this browser's notification service."), false), 409);
                Notify?.Invoke(r.Device.Id, to);
                if (to != null) _ = Push.Send(to, "OpusDive", Lang.T("Le notifiche funzionano.", "Notifications work."));
                return PhoneServer.Reply.Json(Told(to != null ? Lang.T("Notifiche attive.", "Notifications are on.") : Lang.T("Notifiche spente.", "Notifications are off.")));
            case ("POST", "/stop"):
                stop();
                return PhoneServer.Reply.Json(Told(Lang.T("Fermato.", "Stopped.")));
            case ("POST", "/do"):
                return await Do(JsonNode.Parse(r.Body) as JsonObject ?? []);
            default: return PhoneServer.Reply.None(404);
        }
    }

    async Task<PhoneServer.Reply> Do(JsonObject o)
    {
        static PhoneServer.Reply No(string text) => PhoneServer.Reply.Json(Told(text, false), 409);
        if ((string?)o["media"] is { } key)
        {
            if (key is not ("play" or "pause" or "next" or "prev" or "louder" or "quieter")) return PhoneServer.Reply.None(400);
            return PhoneServer.Reply.Json(Told(await Task.Run(() => Media(key))));
        }
        if (Locked()) return No(Lang.T("Il PC è bloccato: sbloccalo prima.", "The PC is locked: unlock it first."));
        if ((string?)o["game"] is { } id)
        {
            // Only what is in the list: the number comes from outside.
            if (Games().FirstOrDefault(g => g.Id == id) is not { } game) return PhoneServer.Reply.None(400);
            return Launch(id) ? PhoneServer.Reply.Json(Told(Lang.T($"Avvio {game.Name}.", $"Starting {game.Name}."))) : No(Lang.T("Steam non si avvia.", "Steam does not start."));
        }
        string say = (string?)o["routine"] is { } name ? Routines.Names.Contains(name) ? Lang.T($"fai {name}", $"do {name}") : "" : Regex.Replace(((string?)o["say"] ?? "").Trim(), @"\s+", " ");
        if (say.Length is 0 or > 500) return PhoneServer.Reply.None(400);
        if (o["routine"] == null && Refused(say) is { } why) return No(why);
        if (now().Asks) return No(Lang.T("Il PC aspetta un sì: rispondi prima lì.", "The PC waits for a yes: answer there first."));
        return ask(say) ? PhoneServer.Reply.Json(Told(Lang.T("Ricevuto.", "Got it."))) : No(Lang.T("Il PC sta già lavorando.", "The PC is busy already."));
    }

    static string Media(string key)
    {
        if (key is "play" or "pause") return AppSound.Song(key);
        if (key is "louder" or "quieter") { Sound.Level = Math.Clamp(Sound.Level + (key == "louder" ? 8 : -8), 0, 100); return $"Volume {Sound.Level}%"; }
        Native.Chord([(ushort)(key == "next" ? 0xB0 : 0xB1)]);
        return key == "next" ? Lang.T("Brano dopo.", "Next track.") : Lang.T("Brano prima.", "Track before.");
    }
}
