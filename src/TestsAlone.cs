using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace OpusDive;

/// <summary>Checks of what OpusDive does without being told step by step: diary, work in the background, speaking up. No screen, no mouse, no Claude.</summary>
static partial class Tests
{
    static void Alone()
    {
        string home = Settings.Folder;
        Settings.Folder = Path.Combine(Path.GetTempPath(), "opusdive-alone-" + Guid.NewGuid().ToString("N"));
        try { DiaryWords(); BehindWords(); Starts(); Kept(); Programs(); Names(); PhoneChecks().Wait(); }
        finally { try { Directory.Delete(Settings.Folder, true); } catch (IOException) { } Settings.Folder = home; }
    }

    static void DiaryWords()
    {
        var now = new DateTime(2026, 12, 24, 18, 0, 0); // a Thursday
        bool yes = true;
        (bool Ok, string Text, string? Nothing)? M(string s) => Diary.Manage(s, now, _ => yes);
        Diary.Entry E(int days, int hour, string state, string about, string request, string result = "") => new(now.Date.AddDays(-days).AddHours(hour), state, about, request, result);
        Diary.Keep(E(40, 21, Diary.Done, "Blender", "apri Blender"));
        Diary.Keep(E(2, 21, Diary.Done, "Hearts of Iron IV (DirectX 11)", "imposta la ricerca industriale", "Ricerca | avviata.\nOk"));
        Diary.Keep(E(2, 22, Diary.Open, "Hearts of Iron IV (DirectX 11)", "sistema le divisioni", "limite del piano"));
        Diary.Keep(E(1, 16, Diary.Done, "Relazione di storia - Word", "scrivi la bozza su Cavour", "Scritta."));
        Diary.Keep(E(1, 17, Diary.Undone, "", "colora il titolo"));
        Check("the diary answers for a project", M("Dove eravamo rimasti con HOI4?") is { Ok: true, Nothing: null } a && a.Text.Contains("industriale") && a.Text.Contains("Da finire: «sistema le divisioni»") && !a.Text.Contains("Cavour"), M("Dove eravamo rimasti con HOI4?")?.Text ?? "-");
        foreach (string s in new[] { "a che punto siamo con Hoi 4", "dove siamo arrivati con hearts of iron", "riprendiamo il progetto HOI4", "ok, a che punto eravamo con il gioco Hearts of Iron IV?".Replace(",", ""), "where were we with HOI4?" })
            Check("same project: " + s, M(s)?.Text.Contains("divisioni") == true, M(s)?.Text ?? "-");
        Check("the diary answers for a day", M("cosa abbiamo fatto ieri?")?.Text is { } day && day.Contains("Cavour") && day.Contains(Diary.Undone) && !day.Contains("divisioni") && M("cosa ho fatto ieri su storia")?.Text.Contains("Cavour") == true && M("cosa abbiamo fatto lunedì")?.Text.Contains("niente") == true, M("cosa abbiamo fatto ieri?")?.Text ?? "-");
        Check("what the diary does not know goes to Claude", M("a che punto siamo con il download?") is { Nothing: "il download" });
        foreach (string s in new[] { "continua", "a che punto siamo con i consumi", "cosa hai fatto?", "apri HOI4", "ricomincia la partita", "dove sono i miei file", "dove ho messo la relazione", "segna la spesa", "scrivi una nota", "dove siamo" })
            Check("not for the diary: " + s, M(s) == null, M(s)?.Text ?? "-");
        Check("a note in the diary", M("Segna nel diario di HOI4: manca la bandiera")?.Ok == true && M("dove eravamo rimasti con HOI4")?.Text.Contains("nota: manca la bandiera") == true, M("dove eravamo rimasti con HOI4")?.Text ?? "-");
        Check("in English as well", M("note in the diary of Cavour: check the dates")?.Ok == true && M("what did we do yesterday?")?.Text.Contains("Cavour") == true && M("where were we with Cavour")?.Text.Contains("check the dates") == true
            && Background.Parse("Look up the best mouse under 50 euros while I play", now) != null && Name.Concerns("your name is Jarvis") && Initiative.Manage("Is there anything I should know?", now) != null);
        int lines = Diary.All().Count;
        Check("secrets and private apps stay out of the diary", M("segna nel diario: la password è pippo")?.Ok == false && !Diary.Keep(new(now, Diary.Done, "(private)", "x", "")) && !Diary.Keep(new(now, Diary.Done, "", "scrivi il codice 4111 1111 1111 1111", "")) && Diary.All().Count == lines);
        Settings.Diary = false;
        Check("the diary can be switched off", !Diary.Keep(E(0, 9, Diary.Done, "", "apri Word")) && Diary.All().Count == lines);
        Settings.Diary = true;
        yes = false;
        Check("deleting needs a yes", M("cancella il diario di HOI4")?.Ok == false && Diary.All().Count == lines);
        yes = true;
        bool some = M("cancella il diario di HOI4")?.Ok == true && Diary.All() is { } left && left.Count == lines - 3 && !left.Any(e => e.About.Contains("Iron")) && left.Any(e => e.Request.Contains("Cavour"));
        Check("only that project is deleted", some, string.Join(" / ", Diary.All()));
        Check("the diary file is out of Claude's reach", Settings.Named("C:\\x\\opusdive-diary-2026-12.txt") && Settings.Named(Initiative.FileName));
        Check("talk about the diary waits for the end", Diary.Concerns("dove eravamo rimasti") && Diary.Concerns("cosa abbiamo fatto") && Diary.Concerns("segna nel diario") && !Diary.Concerns("apri Spotify"));

        List<Diary.Entry> evenings = [.. new[] { 5, 3, 1 }.Select(d => E(d, 21, Diary.Done, "", "apri Discord"))];
        Check("a habit is three days at one time", Diary.Habit(now, evenings) is { Request: "apri Discord" } h && h.At == TimeSpan.FromHours(21) && Diary.Habit(now, evenings[..2]) == null
            && Diary.Habit(now, [.. evenings.Select((e, i) => e with { At = e.At.AddHours(-i * 3) })]) == null && Diary.Habit(now, [evenings[0], evenings[0], evenings[0]]) == null);
    }

    sealed class SearchBrain(string final, params string[] seen) : IBrain
    {
        public string Got = "";
        public TaskCompletionSource Gate = new();
        public string Final => final;
        public bool Saw(string url) => seen.Contains(url);
        public async IAsyncEnumerable<string> Ask(string text, byte[]? jpeg, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            Got = text;
            yield return "I will search now. ";
            await Gate.Task.WaitAsync(ct);
            yield return final;
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    static void BehindWords()
    {
        var now = new DateTime(2026, 12, 24, 18, 0, 0);
        foreach (string s in new[] { "cercami il miglior mouse sotto i 50 euro mentre gioco", "scopri quando esce GTA 6 mentre faccio altro", "fai una ricerca in sottofondo sulle guerre puniche", "Mentre gioco, cercami il miglior mouse sotto i 50 euro.",
            "intanto confronta la RTX 5070 e la RX 9070", "controlla in sottofondo quando esce la prossima versione di Blender", "look up the best mouse while I play" })
            Check("for the background, web: " + s, Background.Parse(s, now) is { Files: null }, Background.Parse(s, now)?.ToString() ?? "-");
        Check("the marker is not part of the search", Background.Parse("Mentre gioco, cercami il miglior mouse sotto i 50 euro.", now)?.Request == "cercami il miglior mouse sotto i 50 euro", Background.Parse("Mentre gioco, cercami il miglior mouse sotto i 50 euro.", now)?.Request ?? "-");
        foreach (string s in new[] { "guarda in sottofondo quali dei miei PDF parlano di storia", "trova tra i miei documenti quelli sulla guerra mentre studio", "find my PDFs about history in the background" })
            Check("for the background, files: " + s, Background.Parse(s, now) is { Files: not null }, Background.Parse(s, now)?.ToString() ?? "-");
        foreach (string s in new[] { "metti musica in sottofondo", "abbassa Discord mentre gioco", "cerca musica di sottofondo su YouTube", "trova il PDF di storia", "intanto apri Steam", "cerca un volo e prenotalo in sottofondo", "intanto controlla la posta",
            "trova una canzone da mettere in sottofondo", "cerca gatti", "confronta intanto questi due monitor", "avvisami mentre gioco se arriva un messaggio", "in sottofondo", "cerca in sottofondo", "guarda un video mentre mangio" })
            Check("not for the background: " + s, Background.Parse(s, now) == null, Background.Parse(s, now)?.ToString() ?? "-");
        Check("a search waits for the end of the sentence", Background.Might("cercami il miglior mouse") && Background.Might("mentre gioco") && !Background.Might("cerca gatti su YouTube") && !Background.Might("apri Spotify"));

        // One at a time; the request alone goes out; only addresses that came up in the search are shown.
        Memory.Text = "CANARINO vive a Betlemme";
        Settings.Instructions = "CANARINO";
        Diary.Keep(new(now, Diary.Done, "", "CANARINO", ""));
        var made = new List<(bool Web, string System, SearchBrain Brain)>();
        var done = new System.Collections.Concurrent.ConcurrentQueue<Background.Finished>();
        var jobs = new Background((web, system) => { var b = new SearchBrain("Logitech G305, vedi https://a.it/x e https://male.it/?q=1", "https://a.it/x"); lock (made) made.Add((web, system, b)); return b; });
        jobs.Done += done.Enqueue;
        bool Until(Func<bool> ok) => SpinWait.SpinUntil(ok, 4000);
        Check("nothing to report yet", jobs.Manage("cosa hai trovato?", now) == null && jobs.Manage("ferma la ricerca", now)?.Text.Contains("nessun") == true && jobs.Manage("apri Steam", now) == null);
        bool first = jobs.Manage("cercami il miglior mouse mentre gioco", now)?.Ok == true && jobs.Manage("cercami la miglior tastiera mentre gioco", now)?.Text.Contains("coda") == true;
        first &= Until(() => { lock (made) return made.Count == 1 && made[0].Brain.Got.Length > 0; });
        Thread.Sleep(50);
        bool alone = made.Count == 1 && jobs.Manage("a che punto è la ricerca?", now)?.Text.Contains("mouse") == true;
        made[0].Brain.Gate.SetResult();
        bool second = Until(() => { lock (made) return made.Count == 2; }) && Until(() => done.Count == 1);
        Check("one job at a time", first && alone && second, $"{first} {alone} {second} {made.Count}");
        string out1 = made[0].Brain.Got + made[0].System;
        Check("nothing private goes along with a web search", made[0].Web && !out1.Contains("CANARINO") && out1.Contains("miglior mouse"), out1);
        Check("only addresses from the search are shown", done.TryPeek(out var f) && f.Ok && f.Text.Contains("https://a.it/x") && !f.Text.Contains("male.it") && !f.Text.Contains("I will search"), f?.Text ?? "-");
        bool halted = jobs.Manage("ferma la ricerca", now)?.Ok == true && Until(() => jobs.Manage("ferma la ricerca", now)!.Value.Text.Contains("nessun")) && done.Count == 1;
        Check("a stopped search says nothing", halted);
        var slow = new Background((_, _) => new SearchBrain("x")) { Limit = TimeSpan.FromMilliseconds(80) };
        Background.Finished? late = null; slow.Done += x => late = x;
        slow.Manage("cercami il miglior mouse mentre gioco", now);
        Check("a search that takes too long ends", Until(() => late != null) && late is { Ok: false });
        Usage.Clear();
        Usage.Note("{\"type\":\"rate_limit_event\",\"rate_limit_info\":{\"unifiedWindows\":{\"five_hour\":{\"utilization\":0.2,\"resetsAt\":4102444800},\"seven_day\":{\"utilization\":0.85,\"resetsAt\":4102444800}}}}");
        Check("no background work on a nearly used up plan", jobs.Manage("cercami il miglior mouse mentre gioco", now) is { Ok: false });
        Usage.Clear();
        JsonNode I(string s) => JsonNode.Parse(s)!;
        Check("only the search as a tool", ClaudeCli.OnlySearch(I("{\"tools\":[\"WebSearch\"],\"mcp_servers\":[]}")) && !ClaudeCli.OnlySearch(I("{\"tools\":[\"WebSearch\",\"Bash\"]}")) && !ClaudeCli.OnlySearch(I("{\"tools\":[\"WebSearch\"],\"mcp_servers\":[{\"name\":\"x\"}]}")) && !ClaudeCli.OnlySearch(I("{}")));
    }

    /// <summary>The island while something runs in the background: it goes on working, and nobody loses the keyboard.</summary>
    static async Task BehindChecks(Host host, Engine engine)
    {
        engine.Read();
        int add = engine.Ui.Find("Add one")!.Id;
        string many = string.Concat(Enumerable.Repeat($"press #{add}\n", 12)) + "done \"premuto\"";
        await using var agent = new Agent(engine, (_, _) => new ScriptBrain(250, _ => many));
        var made = new List<SearchBrain>();
        host.Behind = (_, _) => { var b = new SearchBrain("Il migliore è il G305."); lock (made) made.Add(b); return b; };
        var island = host.Island;
        string See() { string s = ""; host.OnUi(() => s = $"{island.Now}: {island.Shown}"); return s; }
        async Task<bool> Until(Func<bool> ok, int ms) { for (int t = 0; t < ms && !ok(); t += 25) await Task.Delay(25); return ok(); }
        void Say(string s) => host.OnUi(() => { island.Box.Text = s; island.Enter(); });
        host.OnUi(() => host.ShowPanel(agent, engine, true, () => { }));
        await Task.Delay(800);
        Fixture.Front();
        await Task.Delay(200);
        nint front = Native.GetForegroundWindow();
        Say("cercami il miglior mouse mentre gioco");
        Check("the job is taken on at once", await Until(() => See().Contains("in sottofondo"), 1500), See());
        Check("the keyboard stays where it was", Native.GetForegroundWindow() == front);
        Say("premi molte volte");
        Check("another task runs meanwhile", await Until(() => See().StartsWith("Work: premi"), 2000), See());
        Say("cercami la miglior tastiera mentre gioco");
        await Task.Delay(400);
        Check("a job asked for during a task does not correct the task", See().StartsWith("Work: premi"), See());
        lock (made) made[0].Gate.SetResult();
        await Task.Delay(1200);
        Check("the result waits for the task", See().StartsWith("Work"), See());
        Check("the task ends as it was", await Until(() => See().Contains("premuto"), 15000), See());
        Fixture.Front();
        front = Native.GetForegroundWindow();
        Check("then the result shows, and stays", await Until(() => See().Contains("G305"), 9000) && island.Window.Dispatcher.Invoke(() => island.Reminding), See());
        Check("the result takes no keyboard", Native.GetForegroundWindow() == front);
        Check("the result is in the diary", Diary.All().Any(e => e.State == Diary.Found && e.Result.Contains("G305")) && Diary.All().Any(e => e.State == Diary.Done && e.Request == "premi molte volte"));
        Say("ferma la ricerca");
        Check("the second one can be stopped", await Until(() => See().Contains("fermata"), 1500), See());
        host.OnUi(island.Close);
    }

    /// <summary>One long recording goes through the microphone code: talk without the name, with it, and the name alone. Claude is a script.</summary>
    public static async Task<int> Called(Host host, Engine engine, string folder)
    {
        Lang.It = true;
        string own = Settings.Folder;
        Settings.Folder = Path.Combine(Path.GetTempPath(), "opusdive-name-" + Guid.NewGuid().ToString("N"));
        (Settings.Keys, Settings.WriteKeys) = (Shortcut.Of("f9"), Shortcut.Of("f8", Shortcut.Writing)); // the installed island holds the usual ones
        Settings.Name = "Jarvis";
        try
        {
            float[] W(string name) => Voice.ReadWav(Path.Combine(folder, name + ".wav"));
            // What is said, and what Claude may get of it.
            var script = new (string File, string? Request, bool Shows)[] { ("o05_Elsa", null, false), ("j03_Cosimo", "che ore sono", true), ("o12_Cosimo", null, false), ("n01_Elsa", null, false), ("j05_Elsa", null, true), ("o13_Cosimo", "scheda video", true), ("o13_Elsa", null, false) };
            var sound = new List<float>(new float[48000]);
            var from = new List<double>();
            foreach (var (file, _, _) in script) { from.Add(sound.Count / 16000.0); sound.AddRange(W(file)); sound.AddRange(new float[file.StartsWith("j05") ? 24000 : 56000]); }
            var got = new List<(double At, string Text)>();
            var clock = new System.Diagnostics.Stopwatch();
            await using var agent = new Agent(engine, (_, _) => new ScriptBrain(5, m => { lock (got) got.Add((clock.Elapsed.TotalSeconds, m.Split('\n').LastOrDefault(l => l.StartsWith("User request")) ?? m[..Math.Min(80, m.Length)])); return "done \"va bene\""; }));
            await new Voice().Warm();
            Mic.Play = [.. sound];
            clock.Start();
            host.OnUi(() => host.ShowPanel(agent, engine, true, () => { }));
            var seen = new List<(double At, string What)>();
            string last = "";
            while (clock.Elapsed.TotalSeconds < sound.Count / 16000.0 + 3)
            {
                await Task.Delay(30);
                string now = ""; host.OnUi(() => now = $"{host.Island.Now}: {host.Island.Shown}");
                if (now != last) { seen.Add((clock.Elapsed.TotalSeconds, last = now)); Console.WriteLine($"   {clock.Elapsed.TotalSeconds,5:0.0}s {now}"); }
            }
            foreach (var g in got) Console.WriteLine($"   {g.At,5:0.0}s Claude: {g.Text}");
            for (int i = 0; i < script.Length; i++)
            {
                double a = from[i], b = i + 1 < from.Count ? from[i + 1] : 1e9;
                var asked = got.Where(g => g.At >= a && g.At < b + 0.5).ToList();
                bool shown = seen.Any(s => s.At >= a + 0.3 && s.At < b && s.What.StartsWith("Listen"));
                Check($"{script[i].File}: {script[i].Request ?? "nothing for Claude"}", shown == script[i].Shows && (script[i].Request is { } want ? asked.Count == 1 && asked[0].Text.Contains(want, StringComparison.OrdinalIgnoreCase) && !asked[0].Text.Contains("Jarvis") : asked.Count == 0),
                    $"shown {shown}, {string.Join(" / ", asked)}");
            }
        }
        finally { try { Directory.Delete(Settings.Folder, true); } catch (IOException) { } Settings.Folder = own; }
        Console.WriteLine($"{_pass} passed, {_fail} failed");
        return _fail == 0 ? 0 : 1;
    }

    static void Names()
    {
        foreach (var (said, rest) in new[] { ("Jarvis, apri Spotify.", "Apri Spotify."), ("Ehi Jarvis, chiudi la finestra.", "Chiudi la finestra."), ("Hey, Jarvis! Che ore sono?", "Che ore sono?"), ("Giarvis apri Steam", "Apri Steam"), ("Jarvis.", ""), ("Ehi Jarvis", "") })
            Check("called: " + said, Name.After(said, "Jarvis") == rest, Name.After(said, "Jarvis") ?? "-");
        foreach (string s in new[] { "Hai visto Jarvis ieri?", "Jarvis è un film", "Jarvis di Iron Man parla", "Apri Spotify.", "Ehi, come stai?", "Travis, vieni qui", "Il servizio è chiuso", "", "Jarvisland", "Jarvis parla con accento inglese.", "Jarvis non risponde più.", "Jarvis viene dal film" })
            Check("not called: " + s, Name.After(s, "Jarvis") == null, Name.After(s, "Jarvis") ?? "-");
        foreach (var (said, rest) in new[] { ("Opus, apri Spotify.", "Apri Spotify."), ("Ehi Opus.", "") }) Check("called: " + said, Name.After(said, "Opus") == rest, Name.After(said, "Opus") ?? "-");
        foreach (string s in new[] { "Opuscolo informativo", "Opus Magnum è un gioco", "Il mio opus", "Corpus Domini", "L'opera inizia alle nove", "Opus sbaglia spesso con i numeri", "Opus, Sonnet e Haiku sono tre modelli" }) Check("not called: " + s, Name.After(s, "Opus") == null, Name.After(s, "Opus") ?? "-");
        Check("other names", Name.After("Claudio, apri la finestra", "Claude") == null && Name.After("Cloud, apri Spotify", "Claude") == "Apri Spotify" && Name.After("Jarvis leggi questo", "Jarvis") == "Leggi questo");
        Settings.Name = "";
        Check("no name at the start", Name.Mine == "" && Name.Concerns("chiamati Jarvis") && Settings.Name == "");
        Check("the name is set by saying so", Name.Manage("Chiamati Jarvis.")?.Contains("Jarvis") == true && Name.Mine == "Jarvis" && Name.Manage("chiamati Pippo")?.Contains("solo") == true && Name.Mine == "Jarvis");
        Check("and switched off", Name.Manage("disattiva il nome") != null && Name.Mine == "" && Name.Manage("attiva il nome") != null && Name.Mine == "Jarvis" && Name.Manage("apri Jarvis") == null && Name.Manage("chiama Marco") == null);
        Settings.Name = "";
    }

    /// <summary>The phone's way in, on this PC alone: a key that signs like a browser does, and everything that must be refused.</summary>
    static async Task PhoneChecks()
    {
        var time = new DateTime(2026, 12, 24, 18, 0, 0, DateTimeKind.Utc);
        var phones = new Phones(() => time);
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        byte[] pub = key.ExportSubjectPublicKeyInfo();
        string pub64 = System.Convert.ToBase64String(pub), shown = "";
        bool agree = true;
        bool Agree(string name, string digits) { shown = $"{name} {digits}"; return agree; }
        string code = phones.Invite();
        Check("a phone joins with the code and a yes", phones.Join(code, pub64, "Pixel <b>", Agree) is { } id0 && id0 == Phones.All.Single().Id && shown == $"Pixel b {Phones.Digits(code, pub)}", shown);
        Check("a code works once", phones.Join(code, pub64, "x", Agree) == null);
        code = phones.Invite(); time = time.AddMinutes(6);
        Check("a code ends after five minutes", phones.Join(code, pub64, "x", Agree) == null && !phones.Inviting);
        code = phones.Invite();
        for (int i = 0; i < 5; i++) phones.Join("0000", pub64, "x", Agree);
        Check("guessing ends the code", phones.Join(code, pub64, "x", Agree) == null);
        agree = false; phones.Remove();
        Check("without a yes at the PC nobody joins", phones.Join(phones.Invite(), pub64, "x", Agree) == null && Phones.All.Count == 0);
        Check("a broken key does not join", phones.Join(phones.Invite(), "AAAA", "x", (_, _) => true) == null && phones.Join(phones.Invite(), "%%", "x", (_, _) => true) == null);
        agree = true;
        string id = phones.Join(phones.Invite(), pub64, "Pixel", Agree)!;

        var asked = new List<string>();
        int stops = 0; bool locked = false, waits = false;
        string launched = "";
        var desk = new PhoneDesk(() => new(false, waits, "", "", "fatto", true, 1), s => { asked.Add(s); return true; }, () => stops++) { Launch = g => { launched = g; return true; }, Games = () => [new("1118200", "People Playground")], Locked = () => locked };
        using var server = new PhoneServer(phones, 0, desk.Answer, Agree);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{server.Port}") };
        int n = 0;
        async Task<(int Status, string Text)> Call(string method, string path, string body = "", Action<HttpRequestMessage>? bend = null, System.Security.Cryptography.ECDsa? by = null, string? sent = null, DateTime? at = null, string? nonce = null)
        {
            string ms = new DateTimeOffset(at ?? time).ToUnixTimeMilliseconds().ToString(), once = nonce ?? $"nonce-number-{n++:0000}";
            var sign = (by ?? key).SignData(Phones.Signed(method, path, ms, once, System.Text.Encoding.UTF8.GetBytes(body)), System.Security.Cryptography.HashAlgorithmName.SHA256);
            var m = new HttpRequestMessage(new HttpMethod(method), path);
            if (method == "POST") m.Content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(sent ?? body));
            m.Headers.Add("X-Phone", id); m.Headers.Add("X-Time", ms); m.Headers.Add("X-Nonce", once); m.Headers.Add("X-Sign", System.Convert.ToBase64String(sign));
            bend?.Invoke(m);
            using var r = await http.SendAsync(m);
            return ((int)r.StatusCode, await r.Content.ReadAsStringAsync());
        }
        string play = "{\"game\":\"1118200\"}";
        Check("a signed request is answered", (await Call("GET", "/state")).Text.Contains("\"last\":\"fatto\"") && (await Call("GET", "/tiles")).Text.Contains("People Playground"));
        Check("a game of the list starts", (await Call("POST", "/do", play)).Status == 200 && launched == "1118200", launched);
        launched = "";
        var bad = new List<(string What, int Status)>
        {
            ("no signature", (int)(await http.GetAsync("/state")).StatusCode),
            ("a foreign key", (await Call("POST", "/do", play, by: other)).Status),
            ("a changed text", (await Call("POST", "/do", play, sent: "{\"game\":\"1118201\"}")).Status),
            ("an old request", (await Call("POST", "/do", play, at: time.AddMinutes(-3))).Status),
            ("one from the future", (await Call("POST", "/do", play, at: time.AddMinutes(3))).Status),
            ("a foreign page", (await Call("POST", "/do", play, m => m.Headers.Add("Origin", "https://evil.example"))).Status),
            ("a foreign name for this PC", (await Call("POST", "/do", play, m => m.Headers.Host = "evil.example")).Status),
            ("a game that is not installed", (await Call("POST", "/do", "{\"game\":\"440\"}")).Status),
            ("too much text", (await Call("POST", "/do", "{\"say\":\"" + new string('a', 20000) + "\"}")).Status),
            ("no json", (await Call("POST", "/do", "xx")).Status),
            ("an unknown path", (await Call("GET", "/../opusdive-settings.json")).Status),
        };
        string why = "";
        async Task<bool> Halves()
        {
            using var c = new System.Net.Sockets.TcpClient("127.0.0.1", server.Port); var s = c.GetStream();
            await s.WriteAsync(System.Text.Encoding.ASCII.GetBytes("POST /do HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 20000\r\n\r\n")); await Task.Delay(30);
            await s.WriteAsync(new byte[20000]); await Task.Delay(30);
            var got = new byte[200]; int k = await s.ReadAsync(got);
            why = System.Text.Encoding.ASCII.GetString(got, 0, k); return why.Contains(" 413 ");
        }
        int answered = 0;
        for (int i = 0; i < 10; i++) try { answered += (await Task.WhenAll(Halves(), Halves(), Halves(), Halves())).Count(x => x); } catch (IOException e) { why = e.Message; }
        Check("a refusal arrives also when the text is still on its way", answered == 40, $"{answered} of 40 {why}");
        await Call("GET", "/state", nonce: "the-same-number-1");
        bad.Add(("the same request twice", (await Call("GET", "/state", nonce: "the-same-number-1")).Status));
        Check("everything else is refused", bad.All(b => b.Status is >= 400 and < 500) && launched == "" && asked.Count == 0, string.Join(", ", bad));

        Task<(int Status, string Text)> Say(string s) => Call("POST", "/do", new JsonObject { ["say"] = s }.ToJsonString());
        Check("a request in words arrives", (await Say("Gioca a Minecraft: batti il gioco")).Status == 200 && asked is ["Gioca a Minecraft: batti il gioco"]);
        asked.Clear();
        var kept = new List<string>();
        foreach (string s in new[] { "apri Spotify ogni giorno alle 9", "tra un'ora spegni il pc", "quando arriva un PDF in Download, aprilo", "salva questo come lavoro", "ricorda che mi chiamo Pippo", "chiamati Jarvis", "cancella il diario", "smettila di avvisarmi da solo", "elimina la routine lavoro", "guarda come faccio" })
            if ((await Say(s)).Status != 409) kept.Add(s);
        Check("what changes OpusDive is refused from the phone", kept.Count == 0 && asked.Count == 0, string.Join(", ", kept));
        Check("a reminder is allowed", (await Say("Ricordami tra 20 minuti della pizza")).Status == 200 && asked.Count == 1);
        locked = true;
        Check("nothing starts on a locked PC", (await Say("apri Steam")).Status == 409 && (await Call("POST", "/do", play)).Status == 409 && launched == "");
        (locked, waits) = (false, true);
        Check("a question at the PC is not passed over", (await Say("apri Steam")).Status == 409 && asked.Count == 1);
        Check("stop always works", (await Call("POST", "/stop", "{}")).Status == 200 && stops == 1);
        var front = await http.GetAsync("/");
        Check("the page itself needs no key and holds nothing", (int)front.StatusCode == 200 && front.Headers.Contains("Content-Security-Policy") && !(await front.Content.ReadAsStringAsync()).Contains(Environment.MachineName) && (int)(await http.GetAsync("/app.js")).StatusCode == 200 && (int)(await http.GetAsync("/icon.png")).StatusCode == 200);
        phones.Remove(id);
        Check("a removed phone is out at once", (await Call("GET", "/state")).Status == 401);
        Check("QR: error words as in the standard's example", Qr.Correct([32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17], 10).SequenceEqual(new byte[] { 196, 35, 39, 119, 235, 215, 231, 226, 93, 23 }));
        static byte[] U(string s) => System.Buffers.Text.Base64Url.DecodeFromChars(s);
        const string Mine = "BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8", Phone = "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4";
        Check("a notification is sealed as in RFC 8291", System.Buffers.Text.Base64Url.EncodeToString(Push.Seal(System.Text.Encoding.UTF8.GetBytes("When I grow up, I want to be a watermelon"), U(Mine), U("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"), U(Phone), U("BTBZMqHH6r4Tts7J_aSIgg"), U("DGv6ra1nlYgDCS1FRnbzlw")))
            == "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN");
        Push.Address To(string url) => new(url, Phone, "BTBZMqHH6r4Tts7J_aSIgg");
        Check("notifications go to the known services only", Push.Good(To("https://fcm.googleapis.com/fcm/send/x")) && Push.Good(To("https://web.push.apple.com/x")) && new[] { "https://192.168.1.1/x", "http://fcm.googleapis.com/x", "https://fcm.googleapis.com.evil.it/x", "https://fcm.googleapis.com:8443/x", "https://a@fcm.googleapis.com/x", "https://evilpush.apple.com.it/x", "file:///c:/x", "" }.All(u => !Push.Good(To(u))) && !Push.Good(new("https://fcm.googleapis.com/x", "AAAA", "AAAA")));
        string made = Push.PublicKey;
        var letter = Push.Letter(To("https://fcm.googleapis.com/fcm/send/x"), "Promemoria", "la pizza SEGRETA", DateTimeOffset.UtcNow);
        string sealedText = System.Text.Encoding.Latin1.GetString(await letter.Content!.ReadAsByteArrayAsync());
        Check("the key for notifications stays and is not readable on the disk", made == Push.PublicKey && U(made).Length == 65 && !sealedText.Contains("SEGRETA") && letter.Headers.Contains("Authorization") && Settings.Named(Push.FileName));
        Check("joining a phone in words", PhoneLink.Of("Collega il telefono.") == PhoneLink.Wish.Join && PhoneLink.Of("ok Claude, connetti il mio iPhone al PC") == PhoneLink.Wish.Join && PhoneLink.Of("connect my phone") == PhoneLink.Wish.Join && PhoneLink.Of("Scollega il telefono") == PhoneLink.Wish.Leave && PhoneLink.Of("disconnect my phone") == PhoneLink.Wish.Leave && PhoneLink.Of("quali telefoni sono collegati?") == PhoneLink.Wish.Who
            && new[] { "collega il telefono alla stampante", "cerca un telefono", "collega Spotify", "scollega le cuffie", "chiama il telefono" }.All(x => PhoneLink.Of(x) == PhoneLink.Wish.None));
        Check("Tailscale's address is taken only when free", Tailnet.Ours("", 47113) == false && Tailnet.Ours("{}", 47113) == false && Tailnet.Ours("{\"TCP\":{\"443\":{\"HTTPS\":true}},\"Web\":{\"p.t.ts.net:443\":{\"Handlers\":{\"/\":{\"Proxy\":\"http://127.0.0.1:47113\"}}}}}", 47113) == true
            && Tailnet.Ours("{\"TCP\":{\"443\":{\"HTTPS\":true}},\"Web\":{\"p.t.ts.net:443\":{\"Handlers\":{\"/\":{\"Proxy\":\"http://127.0.0.1:3000\"}}}}}", 47113) == null && Tailnet.Ours("{\"AllowFunnel\":{\"p.t.ts.net:443\":true}}", 47113) == null && Tailnet.Ours("x", 47113) == null);
        Check("icons only from the list", AppIcon.Of("../../x") == null && AppIcon.Of("cmd") == null && AppIcon.Of("") == null && (AppIcon.Of("steam") is not { } logo || logo.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 })));
        Check("Tailscale's own page is found, no other", Tailnet.Page("Serve is not enabled on your tailnet.\nTo enable, visit:\n\n         https://login.tailscale.com/f/serve?node=nABC123\n") == "https://login.tailscale.com/f/serve?node=nABC123" && Tailnet.Page("see https://login.tailscale.com.evil.it/x") == null
            && Tailnet.Secure("{\"CertDomains\":[\"p.t.ts.net\"]}") && !Tailnet.Secure("{\"CertDomains\":null}") && !Tailnet.Secure("x"));
        Check("Tailscale's answers", Tailnet.Read("{\"BackendState\":\"Running\",\"Self\":{\"DNSName\":\"pc.tail1.ts.net.\"}}").Host == "pc.tail1.ts.net" && Tailnet.Read("{\"BackendState\":\"NoState\"}") is { Host: null, Why.Length: > 0 } && Tailnet.Read("x").Host == null && Tailnet.Read("{\"BackendState\":\"Running\",\"Self\":{\"DNSName\":\"evil.example\"}}").Host == null);
        Check("steam's files are read", SteamGames.Read("\"AppState\"\n{\n\t\"appid\"\t\t\"1118200\"\n\t\"name\"\t\t\"People Playground\"\n\t\"StateFlags\"\t\t\"4\"\n}") is { Id: "1118200", Name: "People Playground" }
            && SteamGames.Read("\"appid\" \"228980\"\n\"name\" \"Steamworks Common Redistributables\"\n\"StateFlags\" \"4\"") == null && SteamGames.Read("\"appid\" \"5\"\n\"name\" \"Half\"\n\"StateFlags\" \"1026\"") == null);
    }

    /// <summary>The same with a real Explorer window and the real Run dialog. The "program" is a text file, and the person says no every time.</summary>
    public static async Task<int> Gates(string folder)
    {
        folder = Path.Combine(folder, "gate-" + DateTime.Now.ToString("HHmmss")); Directory.CreateDirectory(folder);
        foreach (string f in new[] { "avvio.exe", "nota.txt" }) File.WriteAllText(Path.Combine(folder, f), "This is only text.");
        var human = new FakeHuman(false);
        var engine = new Engine(human);
        string Do(params string[] lines) { string t = engine.Batch(lines, false).Text; Console.WriteLine("   " + string.Join("; ", lines) + "  ->  " + t.Split('\n')[0]); return t; }
        Element? Row(string name) => engine.Ui.Last?.Elements.FirstOrDefault(e => e.Role is "listitem" or "dataitem" && e.Name.StartsWith(name));
        void Asked(string what, bool should) { Check(what, human.Asked.Count > 0 == should, string.Join(" / ", human.Asked)); human.Asked.Clear(); }
        Do($"open \"{folder}\""); await Task.Delay(1200); Do("look");
        nint window = Native.GetForegroundWindow();
        if (!Native.Title(window).Contains(Path.GetFileName(folder)) || Row("avvio") is not { } program) { Console.WriteLine("the folder is not in front: " + Native.Title(window)); return 1; }
        Console.WriteLine($"   row: {program.Line()}");
        Do($"press #{program.Id}"); Asked("Explorer: pressing a program asks", true);
        Do("look"); var row = Row("avvio")!;
        var probe = System.Windows.Automation.AutomationElement.FromPoint(new System.Windows.Point(row.Box.L + 60, row.Center.Y));
        Console.WriteLine($"   under the pointer: {probe.Current.ControlType.ProgrammaticName} \"{probe.Current.Name}\"");
        Check("Explorer: the row is found under its text", Explorer.Row(new Element(0, "edit", "", "", true, false, true, default, probe)) is { Role: "listitem", Name: var n } && n.StartsWith("avvio"));
        row.Node.SetFocus(); await Task.Delay(300);
        Do("key enter"); Asked("Explorer: Enter on a program asks", true);
        Do("look"); if (Row("nota") is { } note) { note.Node.SetFocus(); await Task.Delay(200); var on = Explorer.Known(new Element(0, "element", System.Windows.Automation.AutomationElement.FocusedElement.Current.Name, "", true, false, false, default, System.Windows.Automation.AutomationElement.FocusedElement)); Console.WriteLine($"   focus: {on.Role} \"{on.Name}\""); Check("Explorer: a text file opens without a question", !Explorer.Starts(on.Name, window) && Explorer.Starts("avvio.exe", window)); }
        Native.Activate(window); Do("key alt+d", "type \"notepad\\n\""); Asked("Explorer: a command in the address bar asks", true);
        { var f = System.Windows.Automation.AutomationElement.FocusedElement; Console.WriteLine($"   address field: {f.Current.ControlType.ProgrammaticName} \"{f.Current.Name}\""); }
        Do("key esc"); Do("key esc"); await Task.Delay(300);
        Native.Activate(window);
        Do("key win+r"); await Task.Delay(900); Do("type \"notepad\""); await Task.Delay(300); Do("look");
        Console.WriteLine("   dialog: " + Native.Title(Native.GetForegroundWindow()));
        if (engine.Ui.Last?.Elements.FirstOrDefault(e => e.Role == "button" && e.Name == "OK") is { } ok) { Do($"press #{ok.Id}"); Asked("Run: the button asks", true); } else Check("Run: the button is there", false);
        Do("key esc"); Asked("Run: leaving does not ask", false);
        Native.Activate(window); await Task.Delay(300);
        if (Native.GetForegroundWindow() == window) Do("key alt+f4");
        Check("no program started", System.Diagnostics.Process.GetProcessesByName("avvio").Length == 0);
        try { Directory.Delete(folder, true); } catch (IOException) { }
        Console.WriteLine($"{_pass} passed, {_fail} failed");
        return _fail == 0 ? 0 : 1;
    }

    /// <summary>A damaged file costs nothing that was kept before.</summary>
    static void Kept()
    {
        var now = new DateTime(2026, 12, 24, 18, 0, 0);
        string bell = Path.Combine(Settings.Folder, Later.FileName), choices = Path.Combine(Settings.Folder, "opusdive-settings.json");
        Later.Manage("annulla tutti i promemoria", now);
        Later.Manage("ricordami tra 10 minuti di chiamare Anna", now); Later.Manage("tra 20 minuti apri spotify", now); Later.Manage("ricordami tra 30 minuti della pasta", now);
        Check("every reminder that is due is found, not only the first", Later.Open(now.AddMinutes(31)).Count == 3 && Later.Due(now.AddMinutes(31))!.What.Contains("Anna"), string.Join(" ", Later.All));
        byte[] sound = File.ReadAllBytes(bell);
        int lost = 0, tried = 0;
        for (int i = 0; i < sound.Length; i += Math.Max(1, sound.Length / 10))
            foreach (byte b in new byte[] { 0, (byte)'{' })
            {
                byte[] hurt = [.. sound]; hurt[i] = b; tried++;
                File.WriteAllBytes(bell, hurt);
                Later.Manage("timer di 5 minuti", now);
                if (Later.All.Count != 4 && !(b != 0 && Later.All.Count > 0 && File.ReadAllText(bell).Contains("{"))) lost++;
                Later.Manage("annulla il timer", now);
                File.WriteAllBytes(bell, sound); _ = Later.All;
            }
        Check($"a damaged list of reminders loses nothing ({tried} times)", lost == 0 && File.Exists(bell + ".damaged"), $"{lost} lost");
        File.WriteAllText(bell, "half a fi"); File.Delete(bell + ".damaged");
        Check("a damaged file is only read around, not changed", Later.All.Count == 3 && File.ReadAllText(bell) == "half a fi");
        Later.Done(Later.All[0]);
        Check("the next change heals it and keeps the damaged one", Later.All.Count == 2 && File.ReadAllText(bell).Contains("spotify") && File.ReadAllText(bell + ".damaged") == "half a fi" && !File.ReadAllText(bell + ".bak").Contains("Anna"));
        Settings.Tidy = false; Settings.Name = "Jarvis";
        File.WriteAllText(choices, "{ \"tidy\": ");
        Settings.Speak = false;
        Check("damaged settings keep the other choices", !Settings.Tidy && Settings.Name == "jarvis");
        (Settings.Tidy, Settings.Name) = (true, "");
        Settings.Instructions = "rispondi breve"; Settings.Instructions = "";
        Check("what was removed is not kept in the copy", File.ReadAllText(Settings.InstructionsPath + ".bak").Length == 0 && Settings.Instructions == "");
        File.Delete(bell);
        Check("a file deleted by hand stays deleted", Later.All.Count == 0 && !File.Exists(bell + ".bak"));
        // Somebody else reads all the time while it is written.
        string busy = Path.Combine(Settings.Folder, "busy.json"); int failed = 0, empty = 0; bool end = false;
        Store.Save(busy, new List<string> { "a", "b" });
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() => { while (!end) { if (Store.List<string>(busy, x => true).Count == 0) Interlocked.Increment(ref empty); try { File.ReadAllText(busy); } catch (IOException) { } catch (UnauthorizedAccessException) { } } })).ToArray();
        for (int i = 0; i < 300; i++) try { Store.Save(busy, new List<string> { "a", $"{i}" }); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed++; }
        end = true; Task.WaitAll(readers);
        Check("written and read at the same time", failed == 0 && empty == 0, $"{failed} writes failed, {empty} empty");
    }

    /// <summary>Nothing starts a program without a yes, whichever way it is tried.</summary>
    static void Programs()
    {
        string folder = Path.Combine(Settings.Folder, "scaricati"); Directory.CreateDirectory(folder);
        foreach (string f in new[] { "setup.exe", "nota.txt", "gioco.lnk", "script.v2.bat", "foto.png" }) File.WriteAllText(Path.Combine(folder, f), "x");
        Element At(string role, string name, string value = "", bool text = false) => new(1, role, name, value, true, false, text, default, null!);
        Verdict G(string line, Element? e, string proc = "explorer", string title = "Download") => Gate.Check(Parser.Parse(line, out _)!, e, proc, title, false, n => Explorer.Starts(n, [folder], false)).Verdict;
        const Verdict Ask = Verdict.Confirm, Go = Verdict.Allow;
        Check("the Run dialog asks, by button and by key", G("press #1", At("button", "OK"), title: "Esegui") == Ask && G("click 10 10", At("button", "OK"), title: "Run") == Ask && G("key enter", null, title: "Esegui") == Ask && G("key space", At("button", "OK"), title: "Esegui") == Ask
            && G("press #1", At("button", "Annulla"), title: "Esegui") == Go && G("type \"notepad\"", null, title: "Esegui") == Go);
        Check("the address bar asks unless it is a folder", G("key enter", At("edit", "Barra degli indirizzi", "powershell -c x")) == Ask && G("key enter", At("edit", "Address bar", "calc")) == Ask && G("type \"cmd\\n\"", At("edit", "Barra degli indirizzi", "")) == Ask
            && G("key enter", At("edit", "Barra degli indirizzi", folder)) == Go && G("key enter", At("edit", "Cerca in Download", "fattura")) == Go);
        Check("a new name for a file is no command", G("type \"relazione finale\\n\"", At("edit", "nota", "nota")) == Go);
        foreach (string n in new[] { "setup.exe", "setup", "script.v2", "gioco", "Setup" })
            Check("a program in a folder asks: " + n, G("press #1", At("listitem", n)) == Ask && G("click 5 5 double", At("listitem", n)) == Ask && G("key enter", At("listitem", n)) == Ask && G("click 5 5", At("listitem", n)) == Go);
        foreach (string n in new[] { "nota", "nota.txt", "foto.png", "Documenti" }) Check("a document opens: " + n, G("press #1", At("listitem", n)) == Go && G("key enter", At("listitem", n)) == Go);
        Check("shortcuts on the desktop are the user's own", !Explorer.Starts("gioco", [folder], desktop: true) && Explorer.Starts("setup", [folder], desktop: true));
        Check("installed programs need no question", !Explorer.Starts("notepad", [Environment.GetFolderPath(Environment.SpecialFolder.Windows)], false));
        Check("a command in the start menu asks, an app does not", G("key enter", At("edit", "Casella di ricerca", "powershell -c calc"), "SearchHost", "Cerca") == Ask && G("key enter", At("edit", "Casella di ricerca", "spotify"), "SearchHost", "Cerca") == Go);
        Check("a finished download asks", G("press #1", At("button", "Apri setup.exe"), "chrome", "Pagina") == Ask && G("press #1", At("button", "Riproduci"), "chrome", "Pagina") == Go && G("press #1", At("hyperlink", "setup.exe"), "chrome", "Pagina") == Go);
    }

    static void Starts()
    {
        var now = new DateTime(2026, 12, 24, 18, 0, 0);
        const long GB = 1L << 30;
        var calm = new Initiative.Facts([("C:", 300 * GB, 900 * GB), ("D:", 40 * GB, 900 * GB)], [("C:", 1)], null, true, null, null);
        var state = new Initiative.State();
        Check("a healthy PC is no reason to speak", Initiative.Worth(calm).Count == 0 && Initiative.Worth(calm with { Battery = 5 }).Count == 0);
        var bad = calm with { Disks = [("C:", 4 * GB, 900 * GB), ("D:", 5 * GB, 900 * GB)], Errors = [("C:", 146)], Lost = ("ordina i file", now.AddHours(-5)), Habit = ("apri Discord", TimeSpan.FromHours(21)) };
        Check("what matters comes first", Initiative.Next(now, bad, state) is { Topic: "errori disco C:" } w && w.Text.Contains("146") && Initiative.Next(now, bad with { Battery = 6, Plugged = false }, state) is { Urgent: true });
        // Two weeks, looked at every ten minutes, the state read back every time as after a restart.
        var told = new List<(DateTime At, string Topic)>();
        for (var t = now; t < now.AddDays(14); t = t.AddMinutes(10))
            if (Initiative.Next(t, bad, state) is { } say) { told.Add((t, say.Topic)); state.Told[say.Topic] = t; }
        Check("it does not nag", told.GroupBy(x => x.At.Date).All(g => g.Count() <= 3) && told.GroupBy(x => x.Topic).All(g => g.Count() == 2) && told.Count == 10, string.Join(", ", told));
        foreach (string s in new[] { "smettila di avvisarmi da solo", "Stop telling me things." })
        {
            Settings.Initiative = true;
            Check("switched off: " + s, Initiative.Manage(s, now) != null && !Settings.Initiative && Initiative.Look(now) == null);
        }
        Check("switched on again", Initiative.Manage("riattiva gli avvisi", now) != null && Settings.Initiative);
        Check("one topic can be silenced", Initiative.Manage("Non avvisarmi più del disco", now) != null && File.ReadAllText(Path.Combine(Settings.Folder, Initiative.FileName)).Contains("disco")
            && Initiative.Next(now, bad, new([], ["disco"])) is { Topic: "lavoro interrotto ordina-i-file" });
        Check("another task that broke off is offered too", Initiative.Next(now.AddDays(1), calm with { Lost = ("scrivi la relazione", now) }, state = new([], []) { Told = { ["lavoro interrotto ordina-i-file"] = now } }) is { Topic: var next } && next.Contains("relazione")
            && Initiative.Next(now.AddDays(1), calm with { Lost = ("scrivi la relazione", now) }, new([], ["lavoro"])) == null);
        foreach (string s in new[] { "avvisami quando finisce", "avvisami alle 8", "non dirlo a Marco", "togli le notifiche di Discord", "smettila", "non dirmi più di Marco", "perché il cielo è blu" })
            Check("not about speaking up: " + s, Initiative.Manage(s, now) == null, Initiative.Manage(s, now) ?? "-");
    }
}
