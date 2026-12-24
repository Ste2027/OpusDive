using System.IO;
using System.Text.Json.Nodes;

namespace OpusDive;

/// <summary>Checks of what OpusDive does without being told step by step: diary, work in the background, speaking up. No screen, no mouse, no Claude.</summary>
static partial class Tests
{
    static void Alone()
    {
        string home = Settings.Folder;
        Settings.Folder = Path.Combine(Path.GetTempPath(), "opusdive-alone-" + Guid.NewGuid().ToString("N"));
        try { DiaryWords(); BehindWords(); Starts(); }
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
            && Initiative.Next(now, bad, new([], ["disco"])) is { Topic: "lavoro interrotto" });
        foreach (string s in new[] { "avvisami quando finisce", "avvisami alle 8", "non dirlo a Marco", "togli le notifiche di Discord", "smettila", "non dirmi più di Marco", "perché il cielo è blu" })
            Check("not about speaking up: " + s, Initiative.Manage(s, now) == null, Initiative.Manage(s, now) ?? "-");
    }
}
