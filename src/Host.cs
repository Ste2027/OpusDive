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
    readonly Native.HookProc _keyProc, _mouseProc; // kept alive: Windows calls them
    Engine? _engine;
    double _moved;
    Native.POINT _last;
    volatile bool _asking;
    bool _panel, _eatUp;
    long _realDown;

    public Application App => _app;
    public Island Island => _island;
    Action? OnTalkKeyUp;
    Func<bool>? OnEscape; // true when the key was used up
    /// <summary>Tests: the shortcut goes down and up, and what was "said".</summary>
    public Action? TalkDown { get; private set; }
    public Action? TalkUp => OnTalkKeyUp;
    public Func<float[]>? Recording { get; set; }

    Host()
    {
        _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _island = new Island { RealClick = () => Environment.TickCount64 - _realDown < 2000 };
        _pointer = Bare(new Ellipse { Width = 26, Height = 26, Stroke = Accent, StrokeThickness = 4, Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xD9, 0x77, 0x57)) });
        _pointer.Width = _pointer.Height = 30;
        Passive(_pointer); _pointer.Opacity = 0; _pointer.Show();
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
    static void Passive(Window w)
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
            // Bit 0x10 marks injected keys: only a real key press may stop or take over.
            if ((k.flags & 0x10) == 0 && k.vk == 0x1B)
            {
                _engine?.Stop(T("fermato dall'utente (Esc)", "stopped by the user (Esc)"));
                if (OnEscape?.Invoke() == true) return 1;
            }
        }
        else if (code >= 0 && OnTalkKeyUp != null && Marshal.PtrToStructure<Native.KBDLL>(l) is { vk: 0x20 or 0xA2 or 0xA3 or 0x11 } up && (up.flags & 0x10) == 0) OnTalkKeyUp();
        return Native.CallNextHookEx(0, code, w, l);
    }

    nint OnMouse(int code, nint w, nint l)
    {
        if (code >= 0 && w == 0x200)
        {
            var m = Marshal.PtrToStructure<Native.MSLL>(l);
            if ((m.flags & 1) == 0)
            {
                // The user grabs the mouse while Claude is acting: they win.
                if (_engine?.Acting == true && !_asking)
                {
                    _moved += Math.Abs(m.pt.X - _last.X) + Math.Abs(m.pt.Y - _last.Y);
                    if (_moved > 120) _engine.Stop(T("l'utente ha preso il mouse", "the user took the mouse"));
                }
                else _moved = 0;
            }
            _last = m.pt;
        }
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

    public void Model(string name) => Ui(() => _island.Model(name));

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

    /// <summary>Ctrl+Space: hold to talk, tap to type. The island shows the rest.</summary>
    public void ShowPanel(Agent agent, Engine engine, bool quiet, Action quit)
    {
        _panel = true;
        nint target = 0;
        bool busy = false;
        var voice = new Voice();
        Mic? mic = null;
        var pressed = new System.Diagnostics.Stopwatch();
        Task.Run(() => agent.Warm(Tier.All[0]));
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

        async void Go(string request)
        {
            request = request.Trim();
            if (request.Length == 0) return;
            if (busy) { _island.Box.Clear(); Amend(request); return; }
            busy = true;
            engine.Resume();
            _island.Begin(request);
            _island.Box.Clear();
            // Give the keyboard back to the app the user was in, then act there.
            if (target != 0) Native.Activate(target);
            AgentResult r;
            try { r = await Task.Run(() => agent.Run(request)); }
            catch (Exception e) { r = new(false, e.Message, 0, 0, 0, null); }
            busy = false;
            string said = _island.Said;
            _island.Result(r.Done, (said.Length > 0 ? said + "\n" : "") + r.Summary, $"{(r.Model.Length > 0 ? r.Model + " · " : "")}{r.Ms / 1000:0.0} s");
            _ = Task.Run(() => agent.Warm(Tier.All[0]));
            if (next is { } more) { next = null; Go(more); }
        }

        void Drop() { var m = mic; mic = null; m?.Dispose(); }

        void Leave()
        {
            bool active = _island.Window.IsActive;
            Drop();
            if (busy) _island.Back(); else _island.Close();
            if (active && target != 0) Native.Activate(target);
            engine.Resume();
        }

        async Task Hear()
        {
            var m = mic; mic = null;
            if (m == null) return;
            float[] audio = m.Finish();
            if (Recording != null) audio = Recording();
            _island.Transcribe();
            if (m.Dead && Recording == null)
            {
                // The device went silent or the default changed: look for one that works.
                string now = await Task.Run(Mic.Choose);
                Fail(now.Length > 0 ? T($"Il microfono era muto. Ora uso: {now}. Ripeti.", $"The microphone was silent. Now using: {now}. Say it again.") : T("Nessun microfono dà segnale. Controlla che non sia disattivato.", "No microphone delivers sound. Check that it is not muted."));
                return;
            }
            if (!Voice.HasSpeech(audio)) { Fail(T("Non ho sentito una voce. Microfono: ", "I heard no voice. Microphone: ") + (Mic.Chosen.Length > 0 ? Mic.Chosen : T("predefinito di Windows", "Windows default")) + "."); return; }
            try
            {
                string text = await Task.Run(() => voice.Transcribe(audio));
                if (text.Length == 0) Fail(T("Non ho capito, ripeti.", "I did not get that, say it again.")); else Go(text);
            }
            catch (Exception e) { Fail(T("Voce non disponibile: ", "Voice not available: ") + e.Message); }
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
            _island.Result(why == null, why ?? T("Voce pronta. Tieni premuto Ctrl+Spazio e parla.", "Voice is ready. Hold Ctrl+Space and talk."), "");
            if (next is { } more) { next = null; Go(more); }
        }

        bool Listen()
        {
            if (mic != null || _island.Now == Island.View.Transcribe) return false;
            if (!Voice.Installed) { OfferVoice(); return false; }
            try { mic = new Mic(); return true; } catch (InvalidOperationException e) { Fail(e.Message); return false; }
        }

        _island.Submit += Go;
        _island.Cancel += Leave;
        _island.Quit += () => { engine.Stop(T("chiuso", "closed")); Drop(); quit(); };
        _island.ListenStop += async () => { if (!pressed.IsRunning) await Hear(); };
        // Start the likely model while the user is still typing.
        int warmed = 0;
        _island.Box.TextChanged += (_, _) =>
        {
            var tier = Route.Pick(_island.Box.Text).Tier;
            if (tier.Level != warmed && _island.Box.Text.Length > 8) { warmed = tier.Level; Task.Run(() => agent.Warm(tier)); }
        };

        // The microphone button listens until the user stops talking.
        _island.MicClicked += async () =>
        {
            if (!Listen()) return;
            _island.Listen(byKey: false, fix: busy);
            var m = mic!;
            for (int t = 0; t < 30000 && mic == m && m.QuietMs < 800 && !(m.QuietMs < 0 && t > 6000); t += 50) { _island.Level(m.Level); await Task.Delay(50); }
            if (mic == m) await Hear();
        };

        OnEscape = () =>
        {
            if (mic == null || _island.Now != Island.View.Listen) return false;
            pressed.Reset();
            Ui(Leave); // not inside the hook: Windows drops slow hooks
            return true;
        };

        // Ctrl+Space: a tap opens the text field, holding it talks. Recording starts at once so the first word is not lost.
        OnTalkKeyUp = () => Ui(async () =>
        {
            if (!pressed.IsRunning) return;
            long held = pressed.ElapsedMilliseconds;
            pressed.Reset();
            if (held >= 350) { await Hear(); return; }
            Drop();
            if (_island.Now == Island.View.Transcribe) return;
            if (_island.Now == Island.View.Type && _island.Window.IsActive) Leave();
            else { Remember(); _island.Type(busy ? T("Claude è in pausa. Invio corregge, Esc ferma tutto.", "Claude is paused. Enter corrects, Esc stops everything.") : null); }
        });

        async void Hold()
        {
            if (pressed.IsRunning || _island.Now == Island.View.Transcribe) return;
            // At once: with Ctrl held down, keys that Claude presses would turn into shortcuts.
            if (busy) engine.Pause();
            Remember();
            pressed.Restart();
            if (!Listen()) return;
            var m = mic!;
            await Task.Delay(350);
            if (mic != m || !pressed.IsRunning) return;
            _island.Listen(byKey: true, fix: busy);
            while (mic == m && pressed.IsRunning)
            {
                _island.Level(m.Level);
                if (pressed.ElapsedMilliseconds > 60000) { pressed.Reset(); await Hear(); return; }
                await Task.Delay(50);
            }
        }

        TalkDown = Hold;
        const int id = 1;
        nint handle = _island.Handle;
        string? note = null;
        if (!Native.RegisterHotKey(handle, id, 0x2 | 0x4000, 0x20)) { note = T("Ctrl+Spazio è già usato da un'altra app: tieni aperta l'isola.", "Ctrl+Space is taken by another app: keep the island open."); _island.Pinned = true; }
        HwndSource.FromHwnd(handle)!.AddHook((nint h, int msg, nint w, nint l, ref bool handled) =>
        {
            if (msg == 0x0312 && w == id) { Hold(); handled = true; }
            return 0;
        });
        _app.Exit += (_, _) => Native.UnregisterHotKey(handle, id);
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
