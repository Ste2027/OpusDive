using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>
/// When OpusDive speaks up by itself: a disk with errors or nearly full, an empty battery, a task that broke off, something the person does every
/// evening. The PC finds these out alone, Claude is never asked and nothing is sent. At most three a day, the same thing once a week, never over a
/// full screen, without a sound; "stop telling me things" switches it off.
/// </summary>
static partial class Initiative
{
    public const string FileName = "opusdive-initiative.json";
    const int PerDay = 3;

    /// <summary>What the PC knows about itself just now. `Free` and `Size` in bytes. `Errors`: the disk with that letter, how many in a week.</summary>
    public sealed record Facts((string Name, long Free, long Size)[] Disks, (string Name, int Count)[] Errors, int? Battery, bool Plugged, (string Request, DateTime At)? Lost, (string Request, TimeSpan At)? Habit);
    /// <summary>`Topic` counts for the week and for "do not tell me about the disk". `Offer` is a request to run after a yes.</summary>
    public sealed record Word(string Topic, string Text, string Why, string? Offer = null, bool Urgent = false);
    public sealed record State(Dictionary<string, DateTime> Told, List<string> Muted)
    {
        public State() : this([], []) { }
    }

    static string PathOf => Path.Combine(Settings.Folder, FileName);
    static readonly object Lock = new();
    static Word? _last;

    static State Load()
    {
        try { return File.Exists(PathOf) && JsonSerializer.Deserialize<State>(File.ReadAllText(PathOf)) is { Told: not null, Muted: not null } s ? s : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    static void Save(State s)
    {
        try { Settings.Replace(PathOf, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static string Size(long b) => b >= 10L << 30 ? $"{b / (1L << 30)} GB" : $"{b / (double)(1L << 30):0.0} GB";

    /// <summary>Everything worth saying, the most important first.</summary>
    internal static List<Word> Worth(Facts f)
    {
        var all = new List<Word>();
        if (f.Battery is <= 10 && !f.Plugged) all.Add(new("batteria", Lang.T($"Batteria al {f.Battery}%: collega l'alimentatore.", $"Battery at {f.Battery}%: plug in the charger."), Lang.T("La batteria è sotto il 10%.", "The battery is below 10%."), Urgent: true));
        foreach (var (name, count) in f.Errors.Where(e => e.Count >= 5))
            all.Add(new("errori disco " + name, Lang.T($"Windows ha segnato {count} errori del disco {name} negli ultimi 7 giorni. Conviene avere una copia dei file importanti su un altro disco.", $"Windows logged {count} errors of disk {name} in the last 7 days. Have a copy of the important files on another disk."),
                Lang.T("Li ho letti nel registro eventi di Windows. Non so se il disco si romperà, ma errori ripetuti sono un segnale.", "They are in the event log of Windows. Whether the disk will fail I cannot know, but repeated errors are a sign.")));
        foreach (var (name, free, size) in f.Disks.Where(d => d.Size > 0 && d.Free < Math.Min(d.Size / 20, 15L << 30)))
            all.Add(new("spazio disco " + name, Lang.T($"Il disco {name} è quasi pieno: restano {Size(free)}.", $"Disk {name} is almost full: {Size(free)} left."), Lang.T("Sotto il 5% libero (o 15 GB) Windows e i giochi possono rallentare o non aggiornarsi.", "Below 5% free (or 15 GB) Windows and games can slow down or fail to update.")));
        if (f.Lost is { } lost) all.Add(new("lavoro interrotto", Lang.T($"«{Cut(lost.Request)}» si è interrotto {(lost.At.Date == DateTime.Today ? "oggi" : "il " + lost.At.ToString("d/M"))} alle {lost.At:HH:mm}. Lo riprendo?", $"\"{Cut(lost.Request)}\" broke off {(lost.At.Date == DateTime.Today ? "today" : "on " + lost.At.ToString("d MMM"))} at {lost.At:HH:mm}. Shall I go on?"),
            Lang.T("Non l'hai fermato tu: si è fermato da solo.", "You did not stop it: it stopped by itself."), Lang.T("continua", "continue")));
        if (f.Habit is { } h) all.Add(new("abitudine " + Notes.Slug(h.Request), Lang.T($"Negli ultimi giorni verso le {h.At:hh\\:mm} mi chiedi «{Cut(h.Request)}». Lo faccio da solo ogni giorno?", $"These days around {h.At:hh\\:mm} you ask me \"{Cut(h.Request)}\". Shall I do it by myself every day?"),
            Lang.T("L'ho visto nel diario: almeno tre giorni diversi, sempre a quell'ora.", "The diary says so: three different days at least, always around that time."), Lang.T($"{h.Request} ogni giorno alle {h.At:hh\\:mm}", $"{h.Request} every day at {h.At:hh\\:mm}")));
        return all;
        static string Cut(string s) => s.Length > 80 ? s[..80] + "…" : s;
    }

    /// <summary>The next thing to say, or null. Changes nothing.</summary>
    internal static Word? Next(DateTime now, Facts facts, State state)
    {
        int today = state.Told.Values.Count(t => t.Date == now.Date);
        return Worth(facts).FirstOrDefault(w => (today < PerDay || w.Urgent) && !state.Muted.Any(m => About(m, w.Topic))
            && (!state.Told.TryGetValue(w.Topic, out var at) || now - at > (w.Urgent ? TimeSpan.FromHours(2) : TimeSpan.FromDays(7))));
    }

    static bool About(string muted, string topic) => muted == topic || topic.StartsWith(muted + " ") || topic.Split(' ').Contains(muted);

    /// <summary>Looks at the PC. A second at most, so not on the thread of the island.</summary>
    public static Word? Look(DateTime now)
    {
        if (!Settings.Initiative) return null;
        lock (Lock)
        {
            var state = Load();
            var facts = Now(now);
            var next = Next(now, facts, state);
            // Told only once it is on the screen: see Told.
            return next;
        }
    }

    public static void Told(Word w, DateTime now)
    {
        lock (Lock)
        {
            var s = Load();
            foreach (string old in s.Told.Where(t => now - t.Value > TimeSpan.FromDays(60)).Select(t => t.Key).ToList()) s.Told.Remove(old);
            s.Told[w.Topic] = now;
            Save(s);
            _last = w;
        }
    }

    // ---- the PC

    static Facts Now(DateTime now)
    {
        var disks = new List<(string, long, long)>();
        var numbers = new Dictionary<int, string>();
        foreach (var d in DriveInfo.GetDrives())
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                string name = d.Name.TrimEnd('\\');
                disks.Add((name, d.AvailableFreeSpace, d.TotalSize));
                if (Number(name) is { } n) numbers[n] = numbers.TryGetValue(n, out string? had) ? $"{had} {name}" : name;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var (battery, plugged) = Power();
        return new([.. disks], [.. Errors(numbers)], battery, plugged, Unfinished.Lost() is { } l && now - l.At > TimeSpan.FromMinutes(20) ? l : null, Habit(now));
    }

    static (string, TimeSpan)? Habit(DateTime now) =>
        Settings.Diary && Diary.Habit(now, Diary.All()) is { } h && !Schedule.All.Any(j => Notes.Slug(j.What) == Notes.Slug(h.Request))
            && Schedule.Parse(h.Request, now) == null && Later.Parse(h.Request, now) == null && Background.Parse(h.Request, now) == null
            && Schedule.Parse(Lang.T($"{h.Request} ogni giorno alle {h.At:hh\\:mm}", $"{h.Request} every day at {h.At:hh\\:mm}"), now) != null ? h : null;

    /// <summary>Bad blocks and failed transfers (event 7, 51, 153) of the disks that hold a drive letter. A stick that was pulled out has none.</summary>
    static List<(string, int)> Errors(Dictionary<int, string> disks)
    {
        var count = new Dictionary<int, int>();
        try
        {
            var q = new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='disk'] and (EventID=7 or EventID=51 or EventID=153) and TimeCreated[timediff(@SystemTime) <= 604800000]]]");
            using var reader = new EventLogReader(q);
            for (int i = 0; i < 2000 && reader.ReadEvent() is { } e; i++)
                using (e)
                    foreach (var p in e.Properties)
                        if (p.Value is string s && Regex.Match(s, @"Harddisk(\d+)", RegexOptions.IgnoreCase) is { Success: true } m && int.TryParse(m.Groups[1].Value, out int n)) { count[n] = count.GetValueOrDefault(n) + 1; break; }
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException or InvalidOperationException) { }
        return [.. count.Where(c => disks.ContainsKey(c.Key)).Select(c => (disks[c.Key], c.Value))];
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint CreateFileW(string name, uint access, uint share, nint sec, uint how, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(nint h, uint code, nint @in, uint inLen, int[] @out, uint outLen, out uint got, nint over);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte line, flag, percent, saver; public int left, full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);

    /// <summary>The number Windows uses in its log for the disk behind a letter. Opened without any access: nothing is read from it.</summary>
    static int? Number(string letter)
    {
        nint h = CreateFileW(@"\\.\" + letter, 0, 3, 0, 3, 0, 0);
        if (h == -1) return null;
        try { var o = new int[3]; return DeviceIoControl(h, 0x2D1080, 0, 0, o, 12, out _, 0) ? o[1] : null; } finally { CloseHandle(h); }
    }

    static (int?, bool) Power() => GetSystemPowerStatus(out var p) && (p.flag & 128) == 0 && p.percent <= 100 ? (p.percent, p.line == 1) : (null, true);

    // ---- what the user can say

    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Me = @"^(ok |claude |opus |per favore |please )*";
    [GeneratedRegex(Me + @"(smettila di avvisarmi( da solo)?|non avvisarmi più( da solo)?|(spegni|disattiva|togli) (gli|i tuoi) avvisi( spontanei)?|niente (più )?avvisi( spontanei)?|stop telling me things|(turn|switch) off your (tips|notices|alerts))$", Loose)] private static partial Regex Off();
    [GeneratedRegex(Me + @"((ri)?attiva|(ri)?accendi) (gli|i tuoi) avvisi( spontanei)?$|" + Me + @"torna ad avvisarmi( da solo)?$|" + Me + @"(turn|switch) (on your (tips|notices|alerts)|your (tips|notices|alerts) (back )?on)$", Loose)] private static partial Regex On();
    [GeneratedRegex(Me + @"(non (avvisarmi|dirmi|parlarmi|segnalarmi) più (del|dello|della|dei|degli|delle|di|il|lo|la) ?|stop telling me about (the )?|do(n['’]t| not) tell me about (the )?)(?<x>.+?)( any ?more| again)?$", Loose)] private static partial Regex Mute();
    [GeneratedRegex(Me + @"((c['’]?è|c'e|hai) (qualcosa|niente|altro) (che (devo|dovrei) sapere|da dirmi|di importante)|(come sta|sta bene) (il|questo|il mio) (pc|computer)|is there anything i should know|how is (my|the) (pc|computer)( doing)?)$", Loose)] private static partial Regex Any();
    [GeneratedRegex(Me + @"(perch[eéè] me lo (dici|chiedi|stai dicendo)|why (do|are) you (tell|ask)(ing)? me( this| that)?)$", Loose)] private static partial Regex Why();

    static readonly (string Pattern, string Topic)[] Topics = [("error|guast", "errori"), ("spazio|pien|space|full", "spazio"), ("disc|disk", "disco"), ("batteri|battery", "batteria"), ("lavor|interrott|task", "lavoro"), ("abitudin|habit", "abitudine")];

    static string Plain(string request) => Regex.Replace(request.Trim().TrimEnd('.', '!', '?', ' ').Replace(",", ""), @"\s+", " ");
    /// <summary>Would this change what it speaks up about?</summary>
    public static bool Changes(string request) => Plain(request) is var s && (Off().IsMatch(s) || On().IsMatch(s) || Mute().IsMatch(s));

    /// <summary>Null when the request is about something else.</summary>
    public static string? Manage(string request, DateTime now)
    {
        string s = Plain(request);
        if (Off().IsMatch(s)) { Settings.Initiative = false; return Lang.T("Va bene, non ti avviso più da solo. Per riattivarmi: «riattiva gli avvisi».", "All right, I will not speak up by myself any more. To undo: \"turn on your notices\"."); }
        if (On().IsMatch(s)) { Settings.Initiative = true; lock (Lock) { var all = Load(); all.Muted.Clear(); Save(all); } return Lang.T("Va bene: ti avviso delle cose importanti, tre volte al giorno al massimo.", "All right: I will tell you about important things, three times a day at most."); }
        if (Why().IsMatch(s)) return _last?.Why;
        if (Mute().Match(s) is { Success: true } m)
        {
            if (Topics.FirstOrDefault(t => Regex.IsMatch(m.Groups["x"].Value, @"\b(" + t.Pattern + ")", RegexOptions.IgnoreCase)) is not { Topic: { } topic }) return null;
            lock (Lock) { var all = Load(); if (!all.Muted.Contains(topic)) all.Muted.Add(topic); Save(all); }
            return Lang.T("Va bene, di questo non ti avviso più. Per tornare indietro: «riattiva gli avvisi».", "All right, no more about that. To undo: \"turn on your notices\".");
        }
        if (!Any().IsMatch(s)) return null;
        var worth = Worth(Now(now));
        return worth.Count == 0 ? Lang.T("Niente di importante: dischi, batteria e lavori sono a posto.", "Nothing important: disks, battery and tasks are fine.") : string.Join('\n', worth.Select(w => w.Text));
    }
}
