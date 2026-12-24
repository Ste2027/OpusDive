using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace OpusDive;

/// <summary>
/// The visible side: the island, Claude's own pointer, and the stop keys.
/// Everything here is left out of screenshots and never takes the keyboard from the app in use.
/// </summary>
sealed class Host : IHuman
{
    static string T(string it, string en) => Lang.T(it, en);
    static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x57));

    readonly Application _app;
    readonly Window _pointer;
    readonly Island _island;
    readonly Board _board;
    volatile Shortcut _keys = Settings.Keys, _write = Shortcut.Writing[^1];
    volatile bool _holding; // the talk key is down and the recording runs
    readonly Native.HookProc _keyProc, _mouseProc; // kept alive: Windows calls them
    Engine? _engine;
    double _moved;
    Native.POINT _last;
    volatile bool _asking;
    bool _panel, _eatUp;
    long _realDown;

    public Application App => _app;
    public Island Island => _island;
    public Board Board => _board;
    Action? OnTalkKeyUp, OnWriteKeyUp;
    // The user types a correction while Claude goes on working: their keys go to the island, Claude's go to the app.
    volatile bool _catch;
    bool _shift, _altGr, _ctrl;
    readonly HashSet<uint> _eaten = [];

    /// <summary>A real key while the user types aside. True: the app in front must not get it.</summary>
    public bool Catch(uint vk, uint scan, bool down)
    {
        if (!down)
        {
            if (vk is 0x10 or 0xA0 or 0xA1) _shift = false; else if (vk == 0xA5) _altGr = false; else if (vk is 0x11 or 0xA2 or 0xA3) _ctrl = false;
            return _eaten.Remove(vk);
        }
        if (!_catch) return false;
        bool Eat(Action? a = null) { _eaten.Add(vk); if (a != null) Ui(() => { if (_catch) a(); }); return true; }
        if (vk is 0x10 or 0xA0 or 0xA1) { _shift = true; return Eat(); }
        if (vk == 0xA5) { _altGr = true; return Eat(); }
        if (vk is 0x11 or 0xA2 or 0xA3) { if (scan == 0x21D) return Eat(); _ctrl = true; return false; } // Windows adds a Ctrl to AltGr; the real one belongs to shortcuts
        if (Native.Down(0xA4) || Native.Down(0x5B) || Native.Down(0x5C) || vk is 0xA4 or 0x5B or 0x5C) return false; // Alt+Tab and the Windows key still work
        if (_ctrl) return vk != 0x20 && !_keys.Holds(vk) && Eat(vk is 'A' or 'V' ? () => _island.Edit(vk) : null);
        if (vk == 0x0D) return Eat(_island.Enter);
        if (vk == 0x08) return Eat(() => _island.Write(null));
        if (vk is 0x23 or 0x24 or 0x25 or 0x27 or 0x2E) return Eat(() => _island.Edit(vk));
        if (Native.Letters(vk, scan, _shift, _altGr) is { Length: > 0 } letters) return Eat(() => _island.Write(letters));
        return vk is 0x09 or 0x26 or 0x28 && Eat(); // the rest, such as volume keys, does what it always does
    }

    /// <summary>Tests: the keys for dictation go down and up.</summary>
    public Action? WriteDown { get; private set; }
    public Action? WriteUp => OnWriteKeyUp;
    Func<bool>? OnEscape; // true when the key was used up
    /// <summary>Tests: the shortcut goes down and up, and what was "said".</summary>
    public Action? TalkDown { get; private set; }
    public Action? TalkUp => OnTalkKeyUp;
    public Func<float[]>? Recording { get; set; }
    /// <summary>Takes other keys, to talk and to dictate; tells which ones another app has, and then keeps the old ones.</summary>
    public Func<Shortcut, Shortcut, Shortcut?>? ChangeKeys { get; private set; }
    /// <summary>Switches the open microphone on or off.</summary>
    public Action? ToggleOpen { get; private set; }
    /// <summary>Starts or ends waiting for the name, as the settings say.</summary>
    public Action? CallMe { get; private set; }

    Host()
    {
        _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _island = new Island { RealClick = () => Environment.TickCount64 - _realDown < 2000 };
        _pointer = Bare(new Ellipse { Width = 26, Height = 26, Stroke = Accent, StrokeThickness = 4, Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xD9, 0x77, 0x57)) });
        _pointer.Width = _pointer.Height = 30;
        Passive(_pointer); _pointer.Opacity = 0; _pointer.Show();
        nint dot = new WindowInteropHelper(_pointer).Handle;
        _board = new Board(h => h == _island.Handle || h == dot);
        _keyProc = OnKey; _mouseProc = OnMouse;
        nint mod = Native.GetModuleHandleW(null);
        if (Native.SetWindowsHookExW(13, _keyProc, mod, 0) == 0 || Native.SetWindowsHookExW(14, _mouseProc, mod, 0) == 0)
            throw new InvalidOperationException("The stop keys could not be installed, so opusdive will not control this PC.");
    }

    static Window Bare(UIElement content) => new()
    {
        WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
        Topmost = true, ShowActivated = false, ResizeMode = ResizeMode.NoResize, Content = content, Title = "",
    };

    /// <summary>Tool window that never activates, is invisible to screen capture and lets clicks through.</summary>
    public static void Passive(Window w)
    {
        nint h = new WindowInteropHelper(w).EnsureHandle();
        Native.SetWindowLongW(h, -20, Native.GetWindowLongW(h, -20) | 0x80 | 0x08000000 | 0x20);
        Native.SetWindowDisplayAffinity(h, 0x11);
    }

    /// <summary>Start the UI thread and run `work` beside it. Returns the exit code of `work`.</summary>
    public static int Run(Func<Host, Engine, Task<int>> work)
    {
        int code = 0;
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            try
            {
                var host = new Host();
                var engine = new Engine(host);
                host._engine = engine;
                _ = Task.Run(async () =>
                {
                    try { code = await work(host, engine); } catch (Exception e) { failure = e; }
                    host._app.Dispatcher.Invoke(host._app.Shutdown);
                });
                host._app.Run();
            }
            catch (Exception e) { failure = e; }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        if (failure != null) { Console.Error.WriteLine(failure); return 1; }
        return code;
    }

    nint OnKey(int code, nint w, nint l)
    {
        if (code >= 0 && (w == 0x100 || w == 0x104))
        {
            var k = Marshal.PtrToStructure<Native.KBDLL>(l);
            if ((k.flags & 0x10) == 0) _engine?.Touch();
            if (Observe.Now is { } eye && ((k.flags & 0x10) == 0 || Observe.Simulated) && !_catch && !_keys.Holds(k.vk) && !_write.Holds(k.vk)) eye.Key(k.vk);
            if (Spectator.Now is { } fan && ((k.flags & 0x10) == 0 || Observe.Simulated) && !_catch && !_keys.Holds(k.vk) && !_write.Holds(k.vk)) fan.Key(k.vk);
            if ((k.flags & 0x10) == 0 && k.vk != 0x1B && Catch(k.vk, k.scan, true)) return 1;
            // Bit 0x10 marks injected keys: only a real key press may stop or take over.
            if ((k.flags & 0x10) == 0 && k.vk == 0x1B)
            {
                _engine?.Stop(T("fermato dall'utente (Esc)", "stopped by the user (Esc)"));
                if (_catch) { _catch = false; Ui(() => _island.Back()); return 1; }
                Ui(_board.Clear);
                if (Speaker.Talking) Task.Run(Speaker.Hush); // not inside the hook: Windows drops slow hooks
                if (OnEscape?.Invoke() == true) return 1;
            }
            // While the user holds the keys to talk, Claude may type: the held keys must not reach the app.
            if (_holding && (k.flags & 0x10) == 0 && _keys.Holds(k.vk)) return 1;
        }
        else if (code >= 0 && Marshal.PtrToStructure<Native.KBDLL>(l) is var gone && (gone.flags & 0x10) == 0 && Catch(gone.vk, gone.scan, false)) return 1;
        else if (code >= 0 && OnTalkKeyUp != null && Marshal.PtrToStructure<Native.KBDLL>(l) is var up && (up.flags & 0x10) == 0 && (_keys.Holds(up.vk) || _write.Holds(up.vk))) { if (_keys.Holds(up.vk)) OnTalkKeyUp(); if (_write.Holds(up.vk)) OnWriteKeyUp?.Invoke(); }
        return Native.CallNextHookEx(0, code, w, l);
    }

    nint OnMouse(int code, nint w, nint l)
    {
        if (code >= 0 && (Marshal.PtrToStructure<Native.MSLL>(l).flags & 1) == 0) _engine?.Touch();
        if (code >= 0 && w is 0x201 or 0x202 or 0x204 && Observe.Now is { } eye && Marshal.PtrToStructure<Native.MSLL>(l) is var seen && ((seen.flags & 1) == 0 || Observe.Simulated))
            eye.Mouse(w == 0x201 ? 'l' : w == 0x202 ? 'u' : 'r', seen.pt.X, seen.pt.Y);
        if (code >= 0 && w is 0x201 or 0x204 && Spectator.Now is { } fan && Marshal.PtrToStructure<Native.MSLL>(l) is var hit && ((hit.flags & 1) == 0 || Observe.Simulated)) fan.Mouse(w == 0x201 ? 'l' : 'r', hit.pt.X, hit.pt.Y);
        if (code >= 0 && w == 0x200)
        {
            var m = Marshal.PtrToStructure<Native.MSLL>(l);
            if ((m.flags & 1) == 0)
            {
                // The user grabs the mouse while Claude is acting: they win.
                if (_engine?.Acting == true && !_asking)
                {
                    _moved += Math.Abs(m.pt.X - _last.X) + Math.Abs(m.pt.Y - _last.Y);
                    if (_moved > 120) _engine.Yield(T("l'utente ha preso il mouse", "the user took the mouse"));
                }
                else _moved = 0;
            }
            _last = m.pt;
        }
        else if (code >= 0 && w == 0x20A) Ui(_board.Scrolled);
        else if (code >= 0 && (w == 0x201 || w == 0x202))
        {
            var m = Marshal.PtrToStructure<Native.MSLL>(l);
            if ((m.flags & 1) == 0)
            {
                // The island lets clicks through while Claude works, so its stop button is read here.
                if (w == 0x202 && _eatUp) { _eatUp = false; return 1; }
                if (w == 0x201)
                {
                    _realDown = Environment.TickCount64;
                    // They turn to another window: the keys go there again.
                    if (_catch && Native.WindowAt(m.pt.X, m.pt.Y) != _island.Handle) { _catch = false; Ui(() => { if (_island.Now == Island.View.Type) _island.Back(); }); }
                    if (_island.OnStop(m.pt.X, m.pt.Y)) { _engine?.Stop(T("fermato dall'utente", "stopped by the user")); _eatUp = true; return 1; }
                }
            }
        }
        return Native.CallNextHookEx(0, code, w, l);
    }

    void Ui(Action a) => _app.Dispatcher.BeginInvoke(a);

    public void Status(string text) => Ui(() =>
    {
        if (text.Length > 0) _island.Step(text);
        else if (!_panel) _island.Close(); // the panel shows a result instead
    });

    public void Watching(bool on) => Ui(() => _island.Red = on);

    public void Model(string name) => Ui(() => _island.Model(name));

    public void Draw(Sketch s) => Ui(() => _board.Add(s));

    public void Say(string text) => Ui(() => _island.Say(text));

    public void Pointer(int x, int y) => Ui(() =>
    {
        nint h = new WindowInteropHelper(_pointer).Handle;
        Native.GetWindowRect(h, out var r);
        Native.SetWindowPos(h, -1, x - r.W / 2, y - r.H / 2, 0, 0, 0x1 | 0x10); // keep size, do not activate
        _pointer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(700)));
    });

    public bool Confirm(string action, string reason, CancellationToken ct)
    {
        _asking = true;
        if (_engine?.Far == true) Tell?.Invoke(T("Il PC aspetta un sì", "The PC waits for a yes"), T("È un passo rischioso: si conferma solo al PC, entro un minuto.", "It is a risky step: it can only be allowed at the PC, within a minute."));
        try
        {
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Ui(() => _island.Ask(action, reason, yes => answer.TrySetResult(yes)));
            // No answer within a minute, or a stop, means no.
            bool ok = false;
            try { ok = answer.Task.Wait(60000, ct) && answer.Task.Result; } catch (OperationCanceledException) { }
            _app.Dispatcher.Invoke(() => _island.Answer(false));
            return ok && !ct.IsCancellationRequested;
        }
        finally { _asking = false; _moved = 0; }
    }

    // ------------------------------------------------------------------ panel

    /// <summary>The shortcut, Ctrl+Space unless changed: hold to talk, tap to type. The island shows the rest.</summary>
    /// <summary>Makes the Claude that works in the background; the first word says whether it may search the web. Tests put their own here.</summary>
    public Func<bool, string, IBrain> Behind { get; set; } = (web, system) => new ClaudeCli(Tier.All[1] with { Effort = "low" }, system, web, apart: true);
    /// <summary>May the island speak up by itself? Off in tests.</summary>
    public bool Speaks { get; set; }

    /// <summary>Sends a notification to the joined phones: title, text.</summary>
    public Action<string, string>? Tell { get; private set; }
    /// <summary>Frees the port of the phone before another island takes over.</summary>
    public Action? Free { get; private set; }
    /// <summary>What a phone may ask for; tests ask here without a phone.</summary>
    public PhoneDesk? Desk { get; private set; }

    public void ShowPanel(Agent agent, Engine engine, bool quiet, Action quit)
    {
        // The phone. Whatever it asks for arrives here on the window's thread, and only when the island is free.
        PhoneLink link = null!;
        bool Away() => engine.Untouched > 60000 || Native.FullScreen();

        bool Agree(string name, string digits)
        {
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool free = _app.Dispatcher.Invoke(() =>
            {
                if (busyNow() || _island.Now == Island.View.Ask) return false;
                PhoneLink.Hide();
                _island.Ask(digits, T("Premi Consenti solo se il telefono mostra le stesse quattro cifre. Potrà avviare giochi e dare richieste a questo PC.", "Press Allow only if the phone shows the same four digits. It will be able to start games and give this PC requests."),
                    yes => answer.TrySetResult(yes), T($"Collegare il telefono «{name}»?", $"Connect the phone \"{name}\"?"));
                return true;
            });
            bool ok = free && answer.Task.Wait(60000) && answer.Task.Result;
            if (free) Ui(() =>
            {
                _island.Answer(false);
                if (ok) { Settings.Phone = true; _island.Result(true, T($"Telefono «{name}» collegato. «Scollega il telefono» lo toglie.", $"The phone \"{name}\" is connected. \"Disconnect my phone\" removes it."), ""); } else if (!busyNow()) _island.Close();
            });
            return ok;
        }

        async void Joining(PhoneLink.Wish wish)
        {
            if (wish == PhoneLink.Wish.Who)
            {
                var all = Phones.All;
                _island.Result(true, all.Count == 0 ? T("Nessun telefono è collegato.", "No phone is connected.") : string.Join("\n", all.Select(d => $"{d.Name}, {d.Since:d}" + (d.Push != null ? T(", con notifiche", ", with notifications") : ""))), "");
                return;
            }
            if (wish == PhoneLink.Wish.Leave)
            {
                _island.Result(true, T("Scollego…", "Disconnecting…"), "");
                string left = await Task.Run(link.End);
                if (busyNow()) return;
                if (left.Length == 0) _island.Result(true, T("Fatto: nessun telefono può più chiedere qualcosa a questo PC.", "Done: no phone can ask this PC for anything any more."), "");
                else _island.Result(false, T("Ora nessun telefono entra, ma non ho potuto salvare la scelta: dopo un riavvio di OpusDive potrebbe rientrare. Riprova. ", "No phone gets in now, but the choice could not be saved: after a restart of OpusDive one might again. Try once more. ") + left, "", stay: true);
                return;
            }
            _island.Result(true, T("Guardo se Tailscale è collegato…", "Looking for Tailscale…"), "");
            var (host, why) = await Task.Run(Tailnet.Find);
            if (busyNow()) return;
            if (host == null) { _island.Result(false, why, "", stay: true); return; }
            async void Go()
            {
                string wrong = link.Start();
                if (wrong.Length == 0) wrong = await Task.Run(() => Tailnet.Open(link.Port));
                if (wrong.Length > 0) { if (Phones.All.Count == 0) link.Stop(); _island.Result(false, wrong, "", stay: true); return; }
                _island.Close();
                PhoneLink.Show($"https://{host}/#join={link.Phones.Invite()}");
            }
            if (link.Running) { Go(); return; }
            _island.Ask(host, T("Apro questo indirizzo ai soli dispositivi della tua rete Tailscale. Il nome del PC finisce in un registro pubblico dei certificati; la pagina no.", "This address opens to the devices of your Tailscale network only. The PC's name gets into a public list of certificates; the page does not."),
                yes => { if (yes) Go(); else _island.Close(); }, T("Aprire la strada per il telefono?", "Open the way for the phone?"));
        }

        var jobs = new Background(Behind);
        var ready = new Queue<Background.Finished>(); // found in the background, not shown yet
        var far = new HashSet<string>(); // asked for from the phone: it gets the answer in any case
        jobs.Done += f => Ui(() =>
        {
            ready.Enqueue(f);
            if (far.Remove(f.Job.Request) || Away()) Tell?.Invoke(f.Ok ? T("Ricerca finita", "Search done") : T("Ricerca non riuscita", "Search failed"), f.Plain);
            if (!f.Ok) return;
            agent.Recall(f.Job.Request, f.Plain);
            Diary.Keep(new(DateTime.Now, Diary.Found, "", f.Job.Request, f.Plain));
        });
        _panel = true;
        nint target = 0;
        bool busy = false;
        bool busyNow() => busy;
        var voice = new Voice();
        Mic? mic = null;
        var pressed = new System.Diagnostics.Stopwatch();
        Task.Run(() => agent.Warm(Route.Usual));
        Task.Run(async () => { try { Mic.Choose(); await voice.Warm(); } catch (Exception e) { Ui(() => Fail(T("Voce non disponibile: ", "Voice not available: ") + e.Message)); } });

        string? next = null; // said while the last task was closing

        async void Fail(string why)
        {
            if (!busy) { _island.Result(false, why, ""); return; }
            // Claude is waiting: show why nothing changed, then let it go on.
            _island.Back();
            _island.Step(why);
            await Task.Delay(1500);
            if (mic == null && _island.Now is Island.View.Work or Island.View.Ask) engine.Resume();
        }

        // The user has finished talking or typing while Claude worked.
        void Amend(string said)
        {
            if (Instant.IsStop(said)) { engine.Stop(T("fermato dall'utente", "stopped by the user")); _island.Back(); }
            else if (Instant.Match(said) is { } line && Parser.Parse(line, out _) is { Verb: "volume" or "song" } sound)
            {
                // "Turn Spotify down" while it plays a game is no correction: the task goes on.
                _island.Back();
                Task.Run(() =>
                {
                    string heard;
                    try { if (Engine.Sounds(sound) is { } note) heard = note; else { Sound.Level = sound.Count; heard = Plain.Describe(sound); } }
                    catch (InvalidOperationException e) { heard = e.Message; }
                    Ui(() => _island.Say(heard));
                });
            }
            else
            {
                if (!agent.Correct(said)) next = said;
                _island.Answer(false); // an open question belongs to the old plan
                _island.Back(said);
            }
            if (_island.Window.IsActive && target != 0) Native.Activate(target);
            engine.Resume();
        }

        void Remember() { nint front = Native.GetForegroundWindow(); if (front != _island.Handle) target = front; }

        bool writing = false;    // this recording is dictation
        Mic? door = null;        // the microphone that stays open
        Mic? ear = null;         // the one that waits for the name
        bool called = false;     // only the name was said: the request comes now
        bool early = false;      // the recording that runs has already started a task
        string sent = "";        // the words that task got
        long asked = 0;          // when the open microphone last heard a request
        string heard = "";       // newest transcript of the recording
        int covered = 0;         // up to which sample it goes
        int take = 0;            // number of the recording
        const int Slack = 1600;  // 0.1 s: loudness ends a little before or after the word

        bool FromPhone(string say)
        {
            bool aside = Background.Parse(say, DateTime.Now) != null; // needs neither the mouse nor the island
            if (busy && !aside || _asking || _catch || mic != null || _island.Now == Island.View.Ask || _island.Now == Island.View.Type && _island.Box.Text.Length > 0) return false;
            if (!busy) Remember(); // not the window of an older request
            Go(say, phone: true);
            return true;
        }

        async void Go(string request, bool live = false, bool open = false, bool phone = false)
        {
            request = request.Trim();
            if (_catch && request.Length == 0) { Leave(); return; }
            if (request.Length == 0) return;
            _catch = false;
            if (!live && Name.Manage(request) is { } name)
            {
                _island.Box.Clear();
                if (busy) { _island.Back(); _island.Step(name); engine.Resume(); } else _island.Result(true, name, "");
                if (_island.Window.IsActive && target != 0) Native.Activate(target);
                Attend();
                return;
            }
            if (!live && !phone && !busy && PhoneLink.Of(request) is not PhoneLink.Wish.None and var wish)
            {
                _island.Box.Clear();
                if (_island.Window.IsActive && target != 0) Native.Activate(target);
                Joining(wish);
                return;
            }
            // Work in the background needs neither the mouse nor the task that is running now.
            if (!live && jobs.Manage(request, DateTime.Now) is { } behind)
            {
                if (phone && behind.Ok && Background.Parse(request, DateTime.Now) is { } search) far.Add(search.Request);
                asked = Environment.TickCount64;
                _island.Box.Clear();
                if (busy) { _island.Back(); _island.Step(behind.Text); engine.Resume(); }
                else _island.Result(behind.Ok, behind.Text, "");
                if (_island.Window.IsActive && target != 0) Native.Activate(target);
                return;
            }
            if (busy && phone) return;
            agent.OpenMic = open;
            if (busy) { _island.Box.Clear(); Amend(request); return; }
            busy = true;
            engine.Far = phone;
            Speaker.Hush();
            if (live) agent.Talk();
            _board.Clear();
            engine.Resume();
            _island.Begin(request);
            _island.Live = live || door != null;
            _island.Box.Clear();
            // Give the keyboard back to the app the user was in, then act there.
            if (target != 0) Native.Activate(target);
            AgentResult r;
            try { r = await Task.Run(() => agent.Run(request)); }
            catch (Exception e) { r = new(false, e.Message, 0, 0, 0, null); }
            busy = false;
            if (r.Done && r.Summary == Agent.NotForMe) { _island.Close(); _ = Task.Run(() => agent.Warm(Route.Usual)); if (next is { } later) { next = null; Go(later); } return; }
            asked = Environment.TickCount64;
            if (phone || r.Ms > 20000 && Away()) Tell?.Invoke(r.Done ? T("Fatto", "Done") : T("Non riuscito", "Failed"), r.Summary);
            string said = _island.Said;
            bool typing = _catch && _island.Box.Text.Length > 0;
            _catch = false;
            _island.Result(r.Done, (said.Length > 0 ? said + "\n" : "") + r.Summary, $"{(r.Model.Length > 0 ? r.Model + " · " : "")}{r.Ms / 1000:0.0} s", agent.Offers);
            _ = Task.Run(() => agent.Warm(Route.Usual));
            if (next is { } more) { next = null; Go(more); return; }
            // Half a correction is on the way and the task is over: it goes on as a new request, with the answer below.
            if (typing) { Remember(); _island.Type(keep: true); }
            if (mic == null || mic == door) Aloud((said.Length > 0 ? said + "\n" : "") + r.Summary);
        }

        async void Aloud(string text)
        {
            try { await Speaker.Say(text); }
            catch (Exception e) { if (!busy && _island.Now == Island.View.Result) _island.Foot(T("Voce: ", "Voice: ") + e.Message); }
        }

        void Drop()
        {
            var m = mic; mic = null; take++;
            early = _holding = writing = false;
            if (m == null) return;
            if (m == door || m == ear) m.Finish(); else m.Dispose();
        }

        void Leave()
        {
            bool active = _island.Window.IsActive;
            Speaker.Hush();
            _catch = false;
            Drop();
            if (busy) _island.Back(); else _island.Close();
            if (active && target != 0) Native.Activate(target);
            engine.Resume();
        }

        // The name itself is no part of the request.
        string Bare(Mic m, string said) => m == ear && Name.After(said, Name.Mine) is { } rest ? rest : said;

        void Follow(Mic m)
        {
            (early, sent, heard, covered) = (false, "", "", 0);
            int mine = ++take;
            if (Recording == null) _ = Loop();

            // Transcribe again and again while the user talks. What is certain starts at once.
            async Task Loop()
            {
                for (string before = ""; ; await Task.Delay(200))
                {
                    if (take != mine) return;
                    float[] audio = m.Copy();
                    int quiet = Voice.Quiet(audio), end = audio.Length - quiet * 16;
                    if (quiet < 0 || audio.Length < 12800) continue;
                    string now = heard;
                    if (end > covered + Slack)
                    {
                        try { now = Bare(m, await Task.Run(() => voice.Transcribe(audio))); } catch (Exception) { return; } // Hear tells the user
                        if (take != mine) return;
                        if (now.Length == 0) continue;
                        (heard, covered) = (now, end);
                        if (m == door && !busy && _island.Now is Island.View.Open or Island.View.Result) _island.Listen(byKey: false);
                        if (early || !busy) _island.Hear(now);
                    }
                    if ((early || !busy) && !Phrase.EndsInStop(now) && (early || !Background.Might(now) && !Name.Concerns(now)) && Phrase.Settled(before, now, quiet) is { } part && Phrase.Count(part) > Phrase.Count(sent))
                    {
                        sent = part;
                        if (early) agent.More(part, last: false);
                        else { early = true; Go(part, live: true, open: m == door); _island.Hear(now); }
                    }
                    before = now;
                }
            }
        }

        async Task Hear()
        {
            var m = mic; mic = null; take++;
            if (m == null) return;
            bool was = early, open = m == door;
            early = _holding = false;
            float[] audio = m.Finish();
            if (Recording != null) audio = Recording();
            int quiet = Voice.Quiet(audio);
            // Often the last pass while talking already had every word.
            string text = quiet >= 0 && Recording == null && audio.Length - quiet * 16 <= covered + Slack ? heard : "";
            if (!was && !(open && busy)) _island.Transcribe();
            if (m.Dead && !open && m != ear && !was && Recording == null) // a microphone that stays open has just heard somebody
            {
                // The device went silent or the default changed: look for one that works.
                string now = await Task.Run(Mic.Choose);
                Fail(now.Length > 0 ? T($"Il microfono era muto. Ora uso: {now}. Ripeti.", $"The microphone was silent. Now using: {now}. Say it again.") : T("Nessun microfono dà segnale. Controlla che non sia disattivato.", "No microphone delivers sound. Check that it is not muted."));
                return;
            }
            try { if (quiet >= 0 && text.Length == 0) text = Bare(m, await Task.Run(() => voice.Transcribe(audio))); }
            catch (Exception e) when (!was) { Fail(T("Voce non disponibile: ", "Voice not available: ") + e.Message); return; }
            catch (Exception) { } // the task goes on with the words it has
            if (was)
            {
                called = false;
                if (text.Length == 0) text = sent;
                _island.Live = door != null;
                if (Phrase.EndsInStop(text)) { engine.Stop(T("fermato dall'utente", "stopped by the user")); return; }
                _island.Hear(text);
                agent.More(text, last: true);
                return;
            }
            if (m == ear && text.Length == 0)
            {
                // "Jarvis." and nothing else: it listens for what comes next. Twice nothing, and it was not meant.
                called = !called && !was;
                if (called) _island.Listen(byKey: false, fix: busy); else if (busy) _island.Back(); else _island.Close();
                return;
            }
            called = false;
            if (open && !busy && Instant.IsStop(text)) { SwitchOpen(); return; }
            if (open && (text.Length == 0 || Phrase.Count(text) < 2 && Instant.Match(text) == null && !Instant.IsStop(text))) { if (!busy) _island.Close(); return; } // a cough, a click, a single word
            if (quiet < 0) { Fail(T("Non ho sentito una voce. Microfono: ", "I heard no voice. Microphone: ") + (Mic.Chosen.Length > 0 ? Mic.Chosen : T("predefinito di Windows", "Windows default")) + "."); return; }
            if (text.Length == 0) Fail(T("Non ho capito, ripeti.", "I did not get that, say it again.")); else Go(text, open: open);
        }

        // Called by name. Of every phrase only the beginning is written down, here on the PC; without the name it is dropped, unseen.
        async void Attend()
        {
            if (ear is { } old) { if (mic == old) Drop(); ear = null; old.Dispose(); }
            called = false;
            if (Name.Mine.Length == 0) return;
            if (!Voice.Installed) { OfferVoice(); return; }
            Mic m;
            while (true)
            {
                try { ear = m = new Mic(open: true); break; }
                catch (InvalidOperationException) { ear = null; await Task.Delay(15000); if (ear != null || Name.Mine.Length == 0) return; } // no microphone just now
            }
            long since = 0; // the name was said, the request is awaited
            while (ear == m)
            {
                await Task.Delay(50);
                if (ear != m) return;
                if (m.Lost && mic != m) { Attend(); return; }
                if (called && since == 0) since = Environment.TickCount64;
                if (mic != null || door != null || pressed.IsRunning || Speaker.Talking || _island.Now is Island.View.Transcribe or Island.View.Ask || _island.Now == Island.View.Type && (_island.Box.Text.Length > 0 || engine.Untouched < 20000)) { m.Finish(); (called, since) = (false, 0); continue; }
                if (called)
                {
                    _island.Level(m.Level);
                    if (!m.Door!.Speaking)
                    {
                        if (Environment.TickCount64 - since > 6000) { (called, since) = (false, 0); if (busy) _island.Back(); else _island.Close(); }
                        continue;
                    }
                }
                else
                {
                    if (!m.Door!.Speaking || m.Door.QuietMs < 400 && m.Copy().Length < 28000) continue;
                    string start;
                    try { start = await Task.Run(() => voice.Transcribe(m.Copy())); } catch (Exception) { await Task.Delay(5000); m.Finish(); continue; }
                    if (ear != m || mic != null || door != null) continue;
                    if (Name.After(start, Name.Mine) == null)
                    {
                        // Not for me. A film or a song that never pauses must not be written down again and again.
                        for (int t = 0; t < 8000 && ear == m && mic == null && m.Door.QuietMs < 350; t += 50) await Task.Delay(50);
                        if (ear == m && mic == null) m.Finish();
                        continue;
                    }
                }
                mic = m;
                Remember();
                _island.Listen(byKey: false, fix: busy);
                Follow(m);
                while (mic == m && m.Door!.QuietMs < 1100 && m.Seconds <= 40) { _island.Level(m.Level); await Task.Delay(50); }
                since = 0;
                if (mic == m) await Hear();
            }
        }
        CallMe = Attend;
        Attend();

        // The other way to talk: the microphone stays on and every phrase counts, until it is switched off.
        async void SwitchOpen()
        {
            if (door is { } was)
            {
                if (mic == was) Drop();
                door = null;
                was.Dispose();
                _island.Live = _island.Open = false;
                if (_island.Now is Island.View.Listen or Island.View.Transcribe) _island.Close();
                return;
            }
            if (!Voice.Installed) { OfferVoice(); return; }
            Mic m;
            try { door = m = new Mic(open: true); } catch (InvalidOperationException e) { Fail(e.Message); return; }
            asked = Environment.TickCount64;
            _island.Open = true;
            if (_island.Now == Island.View.Work) _island.Live = true;
            if (_island.Now == Island.View.Type) Leave();
            while (door == m)
            {
                await Task.Delay(50);
                if (door != m) return;
                if (mic == null || mic == m) _island.Level(m.Level);
                if (mic == null && (pressed.IsRunning || Speaker.Talking || _island.Now is Island.View.Type or Island.View.Transcribe or Island.View.Ask) || mic != null && mic != m) { m.Finish(); continue; }
                if (mic == null && m.Door!.Speaking) { mic = m; Follow(m); }
                else if (mic == m && (m.Door!.QuietMs >= 1400 || m.Seconds > 40)) await Hear();
                else if (mic == null && !busy && Environment.TickCount64 - asked > 600000)
                {
                    SwitchOpen();
                    _island.Result(true, T("Dieci minuti senza richieste: ho spento il microfono. Ctrl+Alt+V lo riaccende.", "Ten minutes without a request: the microphone is off now. Ctrl+Alt+V turns it on again."), "");
                }
            }
        }

        // The speech model is large, so it is fetched only after a yes.
        void OfferVoice()
        {
            if (busy) { Fail(T("Manca il modello vocale. Scrivi la correzione, oppure riprova quando ho finito.", "The speech model is missing. Type the correction, or try again when I am done.")); return; }
            pressed.Reset();
            _island.Ask($"{Voice.Size / 1000000} MB · huggingface.co", T("Serve per parlare. Il riconoscimento avviene tutto su questo PC.", "Needed for talking. Speech is recognized on this PC only."),
                yes => { if (yes) _ = FetchVoice(); else _island.Close(); }, T("Scaricare il modello vocale?", "Download the speech model?"));
        }

        async Task FetchVoice()
        {
            busy = true;
            engine.Reset();
            _island.Begin(T("Scarico il modello vocale", "Downloading the speech model"));
            string? why = null;
            try
            {
                await Task.Run(() => Voice.Download(p => Ui(() => { if (busy) _island.Step($"{p}%"); }), engine.Token));
                await Task.Run(async () => { Mic.Choose(); await voice.Warm(); });
            }
            catch (OperationCanceledException) { why = T("Download annullato.", "Download cancelled."); }
            catch (Exception e) { why = T("Download non riuscito: ", "Download failed: ") + e.Message; }
            busy = false;
            _island.Result(why == null, why ?? T($"Voce pronta. Tieni premuto {_keys.Name} e parla.", $"Voice is ready. Hold {_keys.Name} and talk."), "");
            if (next is { } more) { next = null; Go(more); }
        }

        bool Listen()
        {
            if (mic != null || _island.Now == Island.View.Transcribe) return false;
            door?.Finish(); // the open microphone leaves this one to the key
            if (!Voice.Installed) { OfferVoice(); return false; }
            try { mic = new Mic(); return true; } catch (InvalidOperationException e) { Fail(e.Message); return false; }
        }

        // Requests that start by themselves.
        async void Clock()
        {
            var lookout = new Events.Lookout();
            var waiting = new Queue<(Events.Rule Rule, List<string> Files, DateTime Since)>();
            long look = Environment.TickCount64 + 120_000; // when to see whether something is worth saying
            bool hinted = false;
            var told = new HashSet<string>(); // reminders the phone has got already
            bool refused = false; // the phone's port was taken: said once
            bool own = false; // the last task came from an event: what is new now is its doing
            if (quiet) foreach (var r in Events.All.Where(r => r.Kind == "signin")) waiting.Enqueue((r, [], DateTime.Now));
            // An empty text field that nobody has touched for a minute is only a field left open.
            bool Free() => !busy && !_island.Reminding && mic == null && !_catch && (_island.Now is Island.View.Hidden or Island.View.Open or Island.View.Result
                || _island.Now == Island.View.Type && _island.Box.Text.Length == 0 && engine.Untouched >= 60000);
            while (true)
            {
                await Task.Delay(3000);
                try
                {
                    var now = DateTime.Now;
                    // The phone hears of it at once, also while the PC is locked or a task runs.
                    if (link.Running) foreach (var bell in Later.Open(now)) if (bell.Remind && told.Add($"{bell.At:O}{bell.What}")) link.Tell(T("Promemoria", "Reminder"), Later.Words(bell, now));
                    // An island that was replaced may have held the port a moment longer.
                    if (Speaks && !link.Running && !link.Ended && Settings.Phone && Phones.All.Count > 0 && link.Start() is { Length: > 0 } taken && !refused) { refused = true; Console.Error.WriteLine("phone: " + taken); }
                    if (busy || Native.Locked) continue;
                    if (Events.All is { Count: > 0 } rules)
                    {
                        bool mine = own;
                        foreach (var (rule, files) in await Task.Run(() => lookout.Look(rules, now, mine))) waiting.Enqueue((rule, files, now));
                        own = false;
                        if (busy) continue; // the person has said something meanwhile
                    }
                    else waiting.Clear();
                    if (Later.Due(now) is { } once && Free())
                    {
                        Later.Done(once);
                        if (once.Remind) 
                        {
                            _island.Result(true, Later.Words(once, now), T("Resta qui finché non lo chiudi", "Stays here until you close it"), stay: true);
                            for (int i = 0; i < 3 && _island.Reminding; i++) { System.Media.SystemSounds.Exclamation.Play(); await Task.Delay(1200); }
                        }
                        else if (now - once.At <= Later.Patience) await Start(once.What, "", Later.Shutdown(once.What));
                        else _island.Ask(once.What, T($"Era per le {once.At:HH:mm}, ma il PC era spento, bloccato o in uso.", $"It was due at {once.At:HH:mm}, but the PC was off, locked or in use."),
                            yes => { if (yes) { agent.Planned = ""; Go(once.What); } else _island.Close(); }, T("Lo faccio adesso?", "Shall I do it now?"));
                        continue;
                    }
                    if (!Free()) continue;
                    if (Schedule.Missed(now) is { } late && engine.Untouched < 60000)
                    {
                        // The person is back: it is their choice now.
                        Schedule.Done(late, now);
                        _island.Ask(late.What, T($"Era per le {late.At:hh\\:mm}, ma il PC era spento, bloccato o in uso.", $"It was due at {late.At:hh\\:mm}, but the PC was off, locked or in use."),
                            yes => { if (yes) { agent.Planned = ""; Go(late.What); } else _island.Close(); }, T("Lo faccio adesso?", "Shall I do it now?"));
                        continue;
                    }
                    if (ready.Count > 0)
                    {
                        // Over a game only a word, the answer when it is left.
                        if (Native.FullScreen()) { if (!hinted) { hinted = true; _island.Result(ready.Peek().Ok, T($"Ho finito in sottofondo: «{ready.Peek().Job.Request}». Il risultato arriva quando esci dallo schermo intero.", $"Done in the background: \"{ready.Peek().Job.Request}\". The result comes when you leave the full screen."), ""); } }
                        else { var f = ready.Dequeue(); hinted = false; _island.Result(f.Ok, f.Shown(), T($"In sottofondo · {f.Seconds:0} s · {f.Job.Request}", $"In the background · {f.Seconds:0} s · {f.Job.Request}"), stay: true); }
                        if (_island.Now == Island.View.Result) continue;
                    }
                    if (Speaks && Environment.TickCount64 >= look)
                    {
                        look = Environment.TickCount64 + 600_000;
                        if (await Task.Run(() => Initiative.Look(now)) is { } word && Free() && (word.Urgent || engine.Untouched < 60000 && !Native.FullScreen()))
                        {
                            Initiative.Told(word, now);
                            if (word.Offer is { } offer) _island.Ask(word.Text, word.Why, yes => { if (yes) Go(offer); else _island.Close(); }, T("Una proposta", "A suggestion"));
                            else _island.Result(true, word.Text, T("Avviso spontaneo. «Non avvisarmi più…» lo spegne", "By myself. \"Stop telling me about…\" ends it"), stay: true);
                            continue;
                        }
                    }
                    if (Schedule.Due(now) is { } job && engine.Untouched >= 60000) { Schedule.Done(job, now); await Start(job.What, ""); continue; }
                    if (waiting.Count == 0 || engine.Untouched < 8000) continue;
                    var (r, about, since) = waiting.Dequeue();
                    if (now - since > Schedule.Patience) { _island.Result(false, T($"«{r.What}» non è partito: il PC era in uso.", $"\"{r.What}\" did not start: the PC was in use."), ""); continue; }
                    own = true;
                    await Start(r.What, Events.About(r, about));
                }
                catch (Exception e) when (e is not OutOfMemoryException) { Console.Error.WriteLine("clock: " + e.Message); } // one bad moment must not end the program or the clock
            }

            // Ten seconds to say no, then as if the person had asked for it.
            async Task Start(string what, string about, string? power = null)
            {
                if (power == null && Usage.Now >= 0.9) { _island.Result(false, T($"«{what}» non è partito: il piano Claude è oltre il 90%.", $"\"{what}\" did not start: the Claude plan is above 90%."), ""); return; }
                busy = true;
                engine.Reset();
                _island.Begin(what);
                for (int i = power != null ? 60 : 10; i > 0 && !engine.Token.IsCancellationRequested; i--) { _island.Step(T($"Comincio tra {i} s. Esc per saltare", $"Starting in {i} s. Esc to skip")); await Task.Delay(1000); }
                busy = false;
                if (engine.Token.IsCancellationRequested) { _island.Result(false, T("Saltato.", "Skipped."), ""); return; }
                if (next is { } said) { next = null; Go(said); return; }
                if (power != null) { _island.Close(); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", power) { CreateNoWindow = true, UseShellExecute = false })?.Dispose(); return; }
                agent.Planned = about;
                Go(what);
            }
        }
        Desk = new PhoneDesk(() => { var s = _island.Seen; return new(busyNow(), _asking, s.Title, s.Step, s.Last, s.Ok, s.Count); }, say => _app.Dispatcher.Invoke(() => FromPhone(say)), () => engine.Stop(T("fermato dal telefono", "stopped from the phone")));
        link = new PhoneLink(Desk, Agree);
        Desk.Notify = link.Phones.Notify;
        Tell = link.Tell;
        Free = link.Dispose;
        if (Speaks && Settings.Phone && Phones.All.Count > 0 && link.Start() is { Length: > 0 } wrong) Console.Error.WriteLine("phone: " + wrong);
        Clock();

        _island.Submit += text => Go(text);
        _island.ReportClicked += () => { if (!busy) Go(T("Cosa hai fatto?", "What did you do?")); };
        _island.UndoClicked += () => { if (!busy) Go(T("Annulla quello che hai fatto", "Undo what you did")); };
        _island.OpenClicked += SwitchOpen;
        ToggleOpen = SwitchOpen;
        _island.SettingsClicked += () => { Leave(); SettingsWindow.Show(ChangeKeys, Attend); };
        _island.Cancel += Leave;
        _island.Quit += () => { ear?.Dispose(); ear = null; jobs.Stop(); link.Dispose(); PhoneLink.Hide(); engine.Stop(T("chiuso", "closed")); Drop(); quit(); };
        _island.ListenStop += async () => { if (!pressed.IsRunning) await Hear(); };
        // Start the likely model while the user is still typing.
        string warmed = Route.Usual.Label;
        _island.Box.TextChanged += (_, _) =>
        {
            var tier = Route.Pick(_island.Box.Text).Tier;
            if (tier.Label != warmed && _island.Box.Text.Length > 8) { warmed = tier.Label; Task.Run(() => agent.Warm(tier)); }
        };

        // The microphone button listens until the user stops talking.
        _island.MicClicked += async () =>
        {
            Speaker.Hush();
            if (!Listen()) return;
            _island.Listen(byKey: false, fix: busy);
            var m = mic!;
            Follow(m);
            for (int t = 0; t < 30000 && mic == m && m.QuietMs < 800 && !(m.QuietMs < 0 && t > 6000); t += 50) { _island.Level(m.Level); await Task.Delay(50); }
            if (mic == m && !writing) await Hear();
        };

        OnEscape = () =>
        {
            if (mic == null || !early && _island.Now != Island.View.Listen) return false;
            pressed.Reset();
            Ui(Leave); // not inside the hook: Windows drops slow hooks
            return true;
        };

        // The shortcut: a tap opens the text field, holding it talks. Recording starts at once so the first word is not lost.
        OnTalkKeyUp = () => Ui(async () =>
        {
            if (!pressed.IsRunning) return;
            long held = pressed.ElapsedMilliseconds;
            pressed.Reset();
            if (held >= 350) { await Hear(); return; }
            Drop();
            if (_island.Now == Island.View.Transcribe) return;
            if (_island.Now == Island.View.Type && (_island.Window.IsActive || _catch)) Leave();
            else if (busy && Settings.GoOn)
            {
                Remember();
                _island.TypeAside(T("Claude continua a lavorare. Invio corregge, Esc ferma tutto.", "Claude goes on working. Enter corrects, Esc stops everything."));
                (_shift, _altGr, _ctrl) = (false, false, false);
                _catch = true;
                engine.Resume();
            }
            else { Remember(); _island.Type(busy ? T("Claude è in pausa. Invio corregge, Esc ferma tutto.", "Claude is paused. Enter corrects, Esc stops everything.") : null); }
        });

        async void Hold()
        {
            if (pressed.IsRunning || writing || _island.Now == Island.View.Transcribe) return;
            // At once: with Ctrl or Alt held down, keys that Claude presses would turn into shortcuts.
            if (busy) engine.Pause();
            Speaker.Hush();
            Remember();
            pressed.Restart();
            if (!Listen()) return;
            var m = mic!;
            await Task.Delay(350);
            if (mic != m || !pressed.IsRunning) return;
            _catch = false;
            _island.Listen(byKey: true, fix: busy);
            if (!busy)
            {
                // Claude may start to type while the keys are still down.
                _holding = true;
                try { Native.Free(_keys); } catch (InvalidOperationException) { }
            }
            Follow(m);
            while (mic == m && pressed.IsRunning)
            {
                _island.Level(m.Level);
                if (pressed.ElapsedMilliseconds > 60000) { pressed.Reset(); await Hear(); return; }
                await Task.Delay(50);
            }
        }

        TalkDown = Hold;

        // ---- dictation: the same microphone, but the words go into the app in front
        var pen = new Dictation(agent.Other);
        _app.Exit += (_, _) => pen.DisposeAsync().AsTask().Wait(2000);
        nint paper = 0;
        var since = new System.Diagnostics.Stopwatch();
        async void Write()
        {
            if (busy || pressed.IsRunning || writing || mic != null && mic != door || _island.Now is Island.View.Transcribe or Island.View.Ask) return;
            paper = Native.GetForegroundWindow();
            if (paper == _island.Handle) return; // the text field has its own microphone
            Speaker.Hush();
            if (mic == door) mic = null;
            if (!Listen()) return;
            var m = mic!;
            writing = true;
            take++;
            since.Restart();
            if (Settings.Tidy && !Blocked.Is(paper)) _ = Task.Run(pen.Warm);
            await Task.Delay(250);
            if (mic != m || !writing) return;
            _island.Dictate();
            while (mic == m && writing)
            {
                _island.Level(m.Level);
                if (m.Seconds > 120) { Written(); return; }
                await Task.Delay(50);
            }
        }

        async void Written()
        {
            if (!writing || mic is not { } m) return;
            mic = null; take++;
            float[] audio = m.Finish();
            bool tap = since.ElapsedMilliseconds < 300;
            if (Recording != null) audio = Recording();
            if (tap || Voice.Quiet(audio) < 0)
            {
                writing = false;
                if (tap) _island.Close(); else Fail(T("Non ho sentito una voce.", "I heard no voice."));
                return;
            }
            _island.Transcribe();
            string text = "", wrong = "";
            try
            {
                text = await Task.Run(() => voice.Transcribe(audio, dictated: true));
                text = await Task.Run(() => pen.Tidy(text, Settings.Tidy && !Blocked.Is(paper)));
                for (int i = 0; i < 40 && Native.Held(_write); i++) await Task.Delay(25);
                if (text.Length == 0) wrong = T("Non ho capito, ripeti.", "I did not get that, say it again.");
                else if (Native.GetForegroundWindow() != paper) wrong = T("La finestra è cambiata: copia il testo da qui.", "The window has changed: copy the text from here.");
                else if (await Task.Run(Dictation.Obstacle) is { Length: > 0 } why) wrong = why + " " + T("Copia il testo da qui.", "Copy the text from here.");
                else await Task.Run(() => { Native.Free(_write); Native.Type(text + " "); });
            }
            catch (Exception e) { wrong = e.Message; }
            writing = false;
            if (wrong.Length == 0) _island.Close();
            else _island.Result(false, text.Length > 0 ? text : wrong, text.Length > 0 ? wrong : "");
        }
        WriteDown = Write;
        OnWriteKeyUp = () => Ui(Written);

        const int id = 1;
        nint handle = _island.Handle;
        string? note = null;
        // An island that this one replaces may still hold the keys for a moment.
        bool Grab(int n, uint mods, uint key, int tries) { for (int i = 0; ; i++) { if (Native.RegisterHotKey(handle, n, mods | 0x4000, key)) return true; if (i == tries) return false; Thread.Sleep(100); } }
        if (!Grab(id, _keys.Mods, _keys.Key, 30))
        {
            note = T($"{_keys.Name} è già usato da un'altra app: tieni aperta l'isola, o scegli altri tasti nelle impostazioni.", $"{_keys.Name} is taken by another app: keep the island open, or choose other keys in the settings.");
            _island.Pinned = true;
        }
        _island.Keys(_keys.Name);
        const int id3 = id + 2;
        if (Settings.WriteKeys is { Off: false } w3 && Grab(id3, w3.Mods, w3.Key, 3)) _write = w3;
        // From the settings window: take the new keys, or keep the old ones when another app has them.
        ChangeKeys = (to, write) =>
        {
            bool had = !_island.Pinned;
            Native.UnregisterHotKey(handle, id);
            Native.UnregisterHotKey(handle, id3);
            Shortcut? taken = !Grab(id, to.Mods, to.Key, 0) ? to : !write.Off && !Grab(id3, write.Mods, write.Key, 0) ? write : null;
            if (taken != null)
            {
                Native.UnregisterHotKey(handle, id);
                if (had) Grab(id, _keys.Mods, _keys.Key, 0);
                if (!_write.Off) Grab(id3, _write.Mods, _write.Key, 0);
                return taken;
            }
            (_keys, _write) = (to, write);
            _island.Pinned = false;
            _island.Keys(to.Name);
            return null;
        };
        HwndSource.FromHwnd(handle)!.AddHook((nint h, int msg, nint w, nint l, ref bool handled) =>
        {
            if (msg == 0x0312 && w == id) { Hold(); handled = true; }
            if (msg == 0x0312 && w == id3) { Write(); handled = true; }
            if (msg == 0x0312 && w == id + 1) { Remember(); SwitchOpen(); handled = true; }
            return 0;
        });
        Grab(id + 1, 0x1 | 0x2, 0x56, 3); // Ctrl+Alt+V; if another app has it, the island has a button
        _app.Exit += (_, _) => { Native.UnregisterHotKey(handle, id); Native.UnregisterHotKey(handle, id + 1); Native.UnregisterHotKey(handle, id3); };
        Remember();
        if (!quiet || note != null) _island.Type(note);
        // A first start without Claude Code would fail at the first request: say it now.
        Task.Run(() =>
        {
            string? lacks = ClaudeCli.FindExe() == null ? T("Manca Claude Code. Installalo da claude.com/claude-code, poi esegui `claude auth login`.", "Claude Code is missing. Install it from claude.com/claude-code, then run `claude auth login`.")
                : !ClaudeCli.SignedIn() ? T("Claude non ha l'accesso. Esegui `claude auth login` in un terminale.", "Claude is not signed in. Run `claude auth login` in a terminal.") : null;
            if (lacks != null) Ui(() => { if (!busy) _island.Result(false, lacks, ""); });
        });
    }

    public void OnUi(Action a) => _app.Dispatcher.Invoke(a);
}
