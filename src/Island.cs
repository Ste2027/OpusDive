using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace OpusDive;

/// <summary>
/// The island: one dark shape at the top of the screen that grows and shrinks with what is going on.
/// The window keeps a fixed size and is transparent around the shape, so only the shape is animated and only the shape takes clicks.
/// While Claude works the shape lets clicks through too: Claude may need what is under it.
/// All members run on the UI thread.
/// </summary>
sealed class Island
{
    public enum View { Hidden, Listen, Transcribe, Type, Work, Result, Ask, Open }

    static string T(string it, string en) => Lang.T(it, en);
    static Brush Solid(byte r, byte g, byte b, byte a = 255) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    internal static readonly Brush Ink = Solid(0xF4, 0xF1, 0xEA), Soft = Solid(0xB4, 0xAF, 0xA4), Paper = Solid(0x1B, 0x1A, 0x18), Edge = Solid(0x45, 0x42, 0x3C),
        Clay = Solid(0xD9, 0x77, 0x57), Good = Solid(0x8F, 0xC2, 0x7A), Bad = Solid(0xF0, 0x8F, 0x7E), Hover = Solid(0xFF, 0xFF, 0xFF, 0x1C);
    internal static readonly FontFamily Face = new("Segoe UI Variable Text, Segoe UI"), Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    const string MicIcon = "\uE720", StopIcon = "\uE71A", CloseIcon = "\uE711", PowerIcon = "\uE7E8", OkIcon = "\uE73E", CopyIcon = "\uE8C8", OpenIcon = "\uE95B", GearIcon = "\uE713", ListIcon = "\uE8FD", UndoIcon = "\uE7A7";

    readonly Border _shell;
    readonly Grid _slot = new();
    readonly Dictionary<View, FrameworkElement> _views = [];
    readonly DispatcherTimer _hide = new();
    // Games in full screen and other windows that stay on top would cover the island: it goes back above them.
    readonly DispatcherTimer _above = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly ScaleTransform[] _wave = new ScaleTransform[5], _small = new ScaleTransform[5];
    readonly RotateTransform _spin = new();
    readonly TextBlock _hint, _title, _said, _step, _model, _tier, _last, _mark, _summary, _foot, _action, _reason, _asks, _hears, _live, _red;
    readonly TextBlock _ghost;
    readonly Button _halt, _allow, _copy, _report, _undo;
    Action<bool>? _answer;
    long _armedAt;
    float _level;

    public Window Window { get; }
    public nint Handle { get; }
    public TextBox Box { get; }
    public View Now { get; private set; } = View.Hidden;
    /// <summary>Keep the typing view open when it loses the focus (the shortcut is taken by another app).</summary>
    public bool Pinned { get; set; }
    /// <summary>True when a person, not a program, just pressed the mouse. Only then "Consenti" counts.</summary>
    public Func<bool> RealClick { get; set; } = () => false;

    public event Action<string>? Submit;
    public event Action? MicClicked, OpenClicked, SettingsClicked, ReportClicked, UndoClicked, ListenStop, Cancel, Quit;

    public Island()
    {
        // Listen
        static StackPanel Bars(ScaleTransform[] wave)
        {
            var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = 20, Margin = new Thickness(0, 0, 10, 0) };
            for (int i = 0; i < wave.Length; i++)
            {
                wave[i] = new ScaleTransform(1, 0.2);
                bars.Children.Add(new Rectangle { Width = 3, Height = 20, RadiusX = 1.5, RadiusY = 1.5, Fill = Clay, Margin = new Thickness(0, 0, 3, 0), RenderTransform = wave[i], RenderTransformOrigin = new Point(0.5, 0.5) });
            }
            return bars;
        }
        _hint = Text(12, Soft);
        _hears = Text(14, Ink); _hears.TextTrimming = TextTrimming.CharacterEllipsis;
        Add(View.Listen, 270, Row(Bars(_wave), _hears, Right(_hint)), () => ListenStop?.Invoke());

        // Open: the microphone stays on. It must always be in sight, and one click ends it.
        var off = Icon(CloseIcon, T("Spegni il microfono (Ctrl+Alt+V)", "Turn the microphone off (Ctrl+Alt+V)"), () => OpenClicked?.Invoke());
        Add(View.Open, 206, Row(Bars(_small), Text(13, Ink, T("In ascolto", "Listening")), Right(off)));

        // Transcribe
        Add(View.Transcribe, 140, Row(Spinner(), Text(14, Ink, T("Trascrivo…", "Transcribing…"))));

        // Type
        Box = new TextBox
        {
            FontSize = 15, FontFamily = Face, Background = Brushes.Transparent, Foreground = Ink, CaretBrush = Clay, SelectionBrush = Clay, BorderThickness = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), MinHeight = 28,
        };
        AutomationProperties.SetName(Box, T("Richiesta per Claude", "Request for Claude"));
        var ghost = _ghost = Text(15, Soft); Keys(Settings.Keys.Name);
        ghost.IsHitTestVisible = false; ghost.Margin = new Thickness(3, 0, 0, 0);
        _tier = Text(12, Soft); _tier.Margin = new Thickness(10, 0, 4, 0);
        Box.TextChanged += (_, _) =>
        {
            ghost.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _tier.Text = Box.Text.Trim().Length == 0 ? "" : Instant.Match(Box.Text) != null ? T("Subito", "Instant") : Route.Pick(Box.Text).Tier.Name;
        };
        Box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Enter(); }
            else if (e.Key == Key.Escape) { e.Handled = true; Cancel?.Invoke(); }
        };
        _last = Text(13, Soft); _last.TextWrapping = TextWrapping.Wrap;
        Add(View.Type, 492, Column(
            Row(new Grid { Children = { ghost, Box } }, Right(Line(_tier,
                Icon(MicIcon, T("Parla. L'audio resta sul PC.", "Talk. The audio stays on this PC."), () => MicClicked?.Invoke()),
                Icon(OpenIcon, T("Ascolto continuo (Ctrl+Alt+V). L'audio resta sul PC.", "Keep listening (Ctrl+Alt+V). The audio stays on this PC."), () => OpenClicked?.Invoke()),
                Icon(GearIcon, T("Impostazioni", "Settings"), () => SettingsClicked?.Invoke()),
                Icon(PowerIcon, T("Esci da OpusDive", "Quit OpusDive"), () => Quit?.Invoke())))),
            Scroll(_last, 160, new Thickness(3, 2, 8, 9))));

        // Work
        _title = Text(14, Ink); _title.TextTrimming = TextTrimming.CharacterEllipsis; _title.Margin = new Thickness(0, 0, 0, 6);
        _live = Text(13, Clay, MicIcon); _live.FontFamily = Icons; _live.Margin = new Thickness(0, 0, 8, 6); _live.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(_live, T("Ti ascolto", "Listening"));
        _said = Text(13, Ink); _said.TextWrapping = TextWrapping.Wrap; _said.Margin = new Thickness(0, 0, 0, 6);
        _step = Text(13, Soft); _step.TextTrimming = TextTrimming.CharacterEllipsis;
        _model = Text(12, Soft); _model.Margin = new Thickness(10, 0, 0, 0);
        // The host sees real clicks on this button through its mouse hook; the shape itself lets clicks through here.
        _halt = Icon(StopIcon, T("Ferma (Esc)", "Stop (Esc)"), () => { });
        _halt.Margin = new Thickness(8, 0, 0, 0);
        _red = Text(13, Solid(0xFF, 0x3B, 0x30), "●"); _red.Margin = new Thickness(0, 0, 8, 6); _red.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(_red, T("Ti sto guardando", "Watching you"));
        var work = Column(Row(_red, _live, _title), Scroll(_said, 160), Row(Spinner(), _step, Right(_model))); work.Margin = new Thickness(0, 6, 0, 7);
        Add(View.Work, 400, Row(work, Right(_halt)));

        // Result
        _mark = Text(15, Good); _mark.FontFamily = Icons; _mark.Margin = new Thickness(0, 9, 10, 0); _mark.VerticalAlignment = VerticalAlignment.Top;
        _summary = Text(14, Ink); _summary.TextWrapping = TextWrapping.Wrap; _summary.LineHeight = 20;
        _foot = Text(12, Soft); _foot.Margin = new Thickness(0, 4, 0, 0);
        var shut = Icon(CloseIcon, T("Chiudi", "Close"), () => Cancel?.Invoke()); shut.VerticalAlignment = VerticalAlignment.Top;
        var told = Column(Scroll(_summary, 300), _foot); told.Margin = new Thickness(0, 6, 8, 4);
        _copy = Icon(CopyIcon, T("Copia", "Copy"), Copy); _copy.VerticalAlignment = VerticalAlignment.Top;
        _report = Icon(ListIcon, T("Cosa ho fatto, passo per passo", "What I did, step by step"), () => ReportClicked?.Invoke()); _report.VerticalAlignment = VerticalAlignment.Top;
        _undo = Icon(UndoIcon, T("Annulla quello che ho fatto", "Undo what I did"), () => UndoClicked?.Invoke()); _undo.VerticalAlignment = VerticalAlignment.Top;
        var tools = Line(_report, _undo, _copy, shut); tools.VerticalAlignment = VerticalAlignment.Top;
        Add(View.Result, 440, Row(_mark, told, Right(tools)));

        // Ask
        _action = Text(13, Ink); _action.TextWrapping = TextWrapping.Wrap; _action.FontFamily = new FontFamily("Cascadia Mono, Consolas"); _action.Margin = new Thickness(0, 8, 0, 6);
        _reason = Text(13, Bad); _reason.TextWrapping = TextWrapping.Wrap;
        var deny = Pill(T("Annulla", "Cancel"), Hover, Ink); deny.Click += (_, _) => Answer(false);
        _allow = Pill(T("Consenti", "Allow"), Clay, Paper); _allow.Margin = new Thickness(8, 0, 0, 0);
        _allow.Click += (_, _) => { if (Environment.TickCount64 >= _armedAt && RealClick()) Answer(true); };
        _asks = Text(14, Ink); _asks.FontWeight = FontWeights.SemiBold;
        var choice = Line(deny, _allow); choice.HorizontalAlignment = HorizontalAlignment.Right; choice.Margin = new Thickness(0, 12, 0, 0);
        var question = Column(_asks, Scroll(_action, 180), _reason, choice); question.Margin = new Thickness(0, 6, 6, 6);
        Add(View.Ask, 420, question);

        _shell = new Border
        {
            Background = Paper, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22), Child = _slot, ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Width = 80, Height = 44, Opacity = 0,
        };
        Window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, ShowActivated = false,
            ResizeMode = ResizeMode.NoResize, Title = "OpusDive", Width = 520, Height = 460, Content = _shell, Left = (SystemParameters.PrimaryScreenWidth - 520) / 2, Top = 8,
        };
        Window.Deactivated += (_, _) => { if (Now == View.Type && !Pinned && Box.Text.Length == 0) Cancel?.Invoke(); };
        Handle = new WindowInteropHelper(Window).EnsureHandle();
        Native.SetWindowDisplayAffinity(Handle, 0x11); // left out of screenshots
        _above.Tick += (_, _) => { if (Window.IsVisible && Now != View.Hidden && Native.Covered(Handle)) Native.Raise(Handle); };
        Window.IsVisibleChanged += (_, _) => { if (Window.IsVisible) { Native.Raise(Handle); _above.Start(); } else _above.Stop(); };
        _hide.Tick += (_, _) => { if (_shell.IsMouseOver) return; _hide.Stop(); Close(); };
    }

    // ------------------------------------------------------------------ states

    /// <summary>Name the keys to hold in the empty text field.</summary>
    public void Keys(string name) => _ghost.Text = T($"Scrivi, o tieni premuto {name}", $"Type, or hold {name}");

    /// <summary>Send what is in the text field.</summary>
    public void Enter() => Submit?.Invoke(Box.Text);

    /// <summary>`fix`: Claude is working and waits for a correction.</summary>
    public void Listen(bool byKey, bool fix = false)
    {
        _hint.Text = !byKey ? (fix ? T("Esc ferma", "Esc stops") : T("Esc annulla", "Esc cancels")) : fix ? T("Rilascia per correggere", "Release to correct") : T("Rilascia per inviare", "Release to send");
        _views[View.Listen].Width = !byKey ? 226 : fix ? 292 : 270;
        _level = 0; Level(0);
        _hears.Text = T("Ti ascolto", "Listening");
        Show(View.Listen);
    }

    /// <summary>Recording words to write into another app.</summary>
    public void Dictate()
    {
        _hint.Text = T("Rilascia per scrivere", "Release to write");
        _views[View.Listen].Width = 292;
        _level = 0; Level(0);
        _hears.Text = T("Detta", "Dictate");
        Show(View.Listen);
    }

    /// <summary>The words understood so far, while the user is still talking.</summary>
    public void Hear(string words)
    {
        if (Now == View.Work) { _title.Text = words; Fold(_title); Fit(false); return; }
        if (Now != View.Listen) return;
        // The newest words matter: cut the old ones.
        _hears.Text = words.Length > 44 ? "…" + words[^43..] : words;
        _views[View.Listen].Width = 480;
        Fit(false);
    }

    bool _open;
    /// <summary>The microphone stays on: instead of hiding, the island shrinks to a small sign that says so.</summary>
    public bool Open
    {
        get => _open;
        set { _open = value; if (value && Now == View.Hidden) Show(View.Open); else if (!value && Now == View.Open) Close(); }
    }

    /// <summary>Show on the running task that the microphone hears.</summary>
    public bool Live { get => _live.Visibility == Visibility.Visible; set => _live.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    /// <summary>Loudness 0..1, about every 50 ms. The middle bars move most.</summary>
    /// <summary>The red sign: the user is being watched.</summary>
    public bool Red { get => _red.Visibility == Visibility.Visible; set => _red.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    public void Level(float loud)
    {
        _level = Math.Max(Math.Min(1, (float)Math.Sqrt(loud) * 2.6f), _level * 0.7f);
        double[] shape = [0.45, 0.8, 1, 0.7, 0.5];
        for (int i = 0; i < _wave.Length; i++) _wave[i].ScaleY = _small[i].ScaleY = Math.Clamp(_level * shape[i] * (0.8 + Random.Shared.NextDouble() * 0.4), 0.2, 1);
    }

    public void Transcribe() => Show(View.Transcribe);

    bool _aside; // the text field is open, but the keyboard focus stays with the app that Claude uses
    /// <summary>Open the text field without taking the keyboard: Edit and Write bring in what the user types.</summary>
    public void TypeAside(string note)
    {
        _last.Text = note;
        Box.Clear();
        _aside = true;
        Show(View.Type);
    }

    /// <summary>Letters typed by the user, or null for Backspace, at the place of the caret.</summary>
    public void Write(string? letters)
    {
        if (letters == null && Box.SelectionLength == 0) { if (Box.CaretIndex == 0) return; Box.Select(Box.CaretIndex - 1, 1); }
        int at = Box.SelectionStart;
        Box.SelectedText = letters ?? "";
        Box.Select(at + (letters?.Length ?? 0), 0);
        Box.ScrollToHorizontalOffset(Box.CaretIndex == Box.Text.Length ? double.MaxValue : Box.HorizontalOffset);
    }

    /// <summary>The other keys of a text field.</summary>
    public void Edit(uint vk)
    {
        int at = Box.CaretIndex, end = Box.Text.Length;
        switch (vk)
        {
            case 0x25: Box.Select(Math.Max(0, at - 1), 0); break;
            case 0x27: Box.Select(Math.Min(end, at + Math.Max(1, Box.SelectionLength)), 0); break;
            case 0x24: Box.Select(0, 0); break;
            case 0x23: Box.Select(end, 0); break;
            case 0x2E: if (Box.SelectionLength == 0 && at < end) Box.Select(at, 1); Write(""); break;
            case 'A': Box.SelectAll(); break;
            case 'V': try { if (Clipboard.ContainsText()) Write(Clipboard.GetText().ReplaceLineEndings(" ")); } catch (System.Runtime.InteropServices.COMException) { } break;
        }
    }

    /// <summary>Open the text field. The last answer stays readable below it.</summary>
    public void Type(string? note = null, bool keep = false)
    {
        _aside = false;
        if (Now == View.Type) Now = View.Hidden; // it was open aside: take the keyboard this time
        if (note != null) _last.Text = note;
        Show(View.Type);
        Native.Activate(Handle);
        Window.Activate();
        Box.Focus();
        if (keep) Box.Select(Box.Text.Length, 0); else Box.SelectAll();
    }

    /// <summary>Begin a task: title on top, steps below.</summary>
    /// <summary>What is going on, for the phone: read from any thread.</summary>
    public sealed record Sight(string Title, string Step, string Last, bool Ok, int Count);
    public Sight Seen { get; private set; } = new("", "", "", true, 0);

    public void Begin(string request)
    {
        Seen = Seen with { Title = request, Step = T("Penso…", "Thinking…") };
        _title.Text = request; _said.Text = ""; _model.Text = ""; _step.Text = T("Penso…", "Thinking…");
        Show(View.Work);
    }

    /// <summary>How many steps were reported so far (tests).</summary>
    public int StepsShown { get; private set; }
    public void Step(string text)
    {
        StepsShown++;
        _step.Text = text;
        Seen = Seen with { Step = text };
        if (Free) Show(View.Work);
    }

    // The user is answering, talking or typing: progress must not take the island away from them.
    bool Free => Now is View.Hidden or View.Open or View.Work or View.Result;

    /// <summary>Back to the task after the user talked, or to the question that was open. With `now`, that is the task from here on.</summary>
    public void Back(string? now = null)
    {
        if (now != null) { Seen = Seen with { Title = now }; _title.Text = now; _step.Text = T("Penso…", "Thinking…"); }
        Show(_answer != null ? View.Ask : View.Work);
    }

    public void Model(string name) => _model.Text = name;

    public void Say(string text)
    {
        _said.Text = _said.Text.Length > 0 ? _said.Text + "\n" + text : text;
        if (Free) Show(View.Work);
    }

    public string Said => _said.Text;
    /// <summary>The main line of the view (tests).</summary>
    public string Shown => Now switch { View.Listen => _hears.Text, View.Work => $"{_title.Text} | {_step.Text}", View.Result => _summary.Text, _ => "" };

    /// <summary>`offers`: which buttons make sense for the last task, its report and its undo.</summary>
    public void Result(bool ok, string summary, string foot, (bool Report, bool Undo) offers = default, bool stay = false)
    {
        _pinned = stay ? Environment.TickCount64 : 0;
        Seen = new("", "", summary, ok, Seen.Count + 1);
        _report.Visibility = offers.Report ? Visibility.Visible : Visibility.Collapsed;
        _undo.Visibility = offers.Undo ? Visibility.Visible : Visibility.Collapsed;
        _mark.Text = ok ? OkIcon : CloseIcon; _mark.Foreground = ok ? Good : Bad;
        AutomationProperties.SetName(_mark, ok ? T("Fatto", "Done") : T("Non riuscito", "Failed"));
        _summary.Text = _last.Text = summary; _foot.Text = foot; _copy.Content = CopyIcon; _copy.Foreground = Ink;
        _title.Text = _said.Text = "";
        Show(View.Result);
        // Time to read it: the pointer on the island stops the clock.
        _hide.Interval = stay ? TimeSpan.FromMinutes(30) : TimeSpan.FromMilliseconds(Math.Clamp(5000 + summary.Length * 60, 6000, 40000));
        _hide.Start();
    }

    long _pinned;
    /// <summary>A reminder is on show that the person may not have seen yet: nothing else takes its place for two minutes.</summary>
    public bool Reminding => Now == View.Result && _pinned > 0 && Environment.TickCount64 - _pinned < 120000;

    /// <summary>Change the small line below a result.</summary>
    public void Foot(string text) { _foot.Text = text; Fold(_foot); Fit(false); }

    /// <summary>Put the result on the clipboard.</summary>
    void Copy()
    {
        try { Clipboard.SetDataObject(_summary.Text, true); _copy.Content = OkIcon; _copy.Foreground = Good; }
        catch (System.Runtime.InteropServices.COMException) { } // another app holds the clipboard: the icon stays, press again
    }
    public void ClickCopy() => Copy();
    public void ClickUndo() => UndoClicked?.Invoke();
    public (bool Report, bool Undo) Offered => (_report.IsVisible, _undo.IsVisible);

    /// <summary>Ask for a yes. `answer` runs once; the task view comes back afterwards.</summary>
    public void Ask(string action, string reason, Action<bool> answer, string? title = null)
    {
        Answer(false);
        _asks.Text = title ?? T("Claude vuole eseguire", "Claude wants to run");
        _action.Text = action.Length > 4000 ? action[..4000] + "…" : action;
        _reason.Text = reason;
        _answer = answer;
        // A short pause, so a click already on its way cannot approve by accident.
        _armedAt = Environment.TickCount64 + 500;
        Show(View.Ask);
    }

    public void Answer(bool yes)
    {
        if (_answer is not { } a) return;
        _answer = null;
        if (Now == View.Ask) Show(View.Work);
        a(yes);
    }

    public void Close()
    {
        _hide.Stop();
        if (Now == View.Hidden) return;
        if (_open) { Show(View.Open); return; }
        Now = View.Hidden;
        var fade = new DoubleAnimation(0, Ms(130));
        fade.Completed += (_, _) => { if (Now == View.Hidden) { Spin(false); Window.Hide(); } };
        _shell.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>Is this screen point on the visible stop button?</summary>
    public bool OnStop(int x, int y)
    {
        if (Now != View.Work || !_halt.IsVisible) return false;
        Point a = _halt.PointToScreen(new Point(0, 0)), b = _halt.PointToScreen(new Point(_halt.ActualWidth, _halt.ActualHeight));
        return x >= a.X && x < b.X && y >= a.Y && y < b.Y;
    }

    void Show(View view)
    {
        _hide.Stop();
        bool fresh = Now == View.Hidden, move = fresh || Now == View.Open, changed = Now != view;
        Now = view;
        foreach (var t in new[] { _title, _said, _last, _foot }) Fold(t);
        if (changed)
        {
            // Keyboard only for typing; clicks go through while Claude works.
            int style = Native.GetWindowLongW(Handle, -20) & ~(0x08000000 | 0x20) | 0x80;
            if (view != View.Type || _aside) style |= 0x08000000;
            if (view is View.Work or View.Transcribe) style |= 0x20;
            Native.SetWindowLongW(Handle, -20, style);
            foreach (var (k, v) in _views) v.Visibility = k == view ? Visibility.Visible : Visibility.Collapsed;
            _views[view].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(fresh ? 0 : 160)));
            Spin(view is View.Work or View.Transcribe);
        }
        if (move) Place(); // the setting, the main screen or the window in use may have changed
        if (!Window.IsVisible) Window.Show();
        Fit(fresh);
        if (fresh) _shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, Ms(110)));
    }

    /// <summary>Top centre of the main screen, or of the one in use, in real pixels: monitors can differ in scale.</summary>
    void Place()
    {
        nint front = Native.GetForegroundWindow();
        bool follow = Settings.Follow;
        if (follow && front == Handle) return;
        const uint keep = 0x1 | 0x4 | 0x10; // size, order and focus stay
        var m = follow ? Native.MonitorOf(front) : Native.MainMonitor();
        Native.SetWindowPos(Handle, 0, m.L + m.W / 4, m.T, 0, 0, keep); // first onto that monitor: its scale can change the size
        Native.GetWindowRect(Handle, out var r);
        Native.SetWindowPos(Handle, 0, m.L + (m.W - r.W) / 2, m.T + 8 * r.W / 520, 0, 0, keep);
    }

    double _w, _h;

    void Fit(bool fresh)
    {
        var v = _views[Now];
        Window.UpdateLayout(); // new text first reaches its parents here; without it the size of the old text comes back
        v.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = v.DesiredSize.Width + 2, h = Math.Max(44, v.DesiredSize.Height + 2);
        if (!fresh && Math.Abs(_w - w) < 0.5 && Math.Abs(_h - h) < 0.5) return;
        (_w, _h) = (w, h);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _shell.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(fresh ? w * 0.7 : _shell.ActualWidth, w, Ms(200)) { EasingFunction = ease });
        _shell.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(fresh ? 36 : _shell.ActualHeight, h, Ms(200)) { EasingFunction = ease });
    }

    void Spin(bool on)
    {
        if (!on || !SystemParameters.ClientAreaAnimation) { _spin.BeginAnimation(RotateTransform.AngleProperty, null); return; }
        var turn = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(turn, 24); // cheap: Claude is using the PC meanwhile
        _spin.BeginAnimation(RotateTransform.AngleProperty, turn);
    }

    // Windows has a switch for people who do not want motion.
    static Duration Ms(int ms) => TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms : 0);

    // ------------------------------------------------------------------ parts

    void Add(View view, double width, FrameworkElement content, Action? click = null)
    {
        content.VerticalAlignment = VerticalAlignment.Center;
        var pad = new Border
        {
            Width = width, Padding = new Thickness(18, 5, 10, 5), MinHeight = 42, Background = Brushes.Transparent, Child = content, Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
        };
        if (click != null) pad.MouseLeftButtonUp += (_, _) => click();
        _views[view] = pad;
        _slot.Children.Add(pad);
    }

    static void Fold(TextBlock t)
    {
        var v = t.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        t.Visibility = v;
        if (t.Parent is ScrollViewer s) s.Visibility = v;
    }

    internal static TextBlock Text(double size, Brush color, string text = "") => new() { Text = text, FontSize = size, FontFamily = Face, Foreground = color, VerticalAlignment = VerticalAlignment.Center };
    internal static ScrollViewer Scroll(UIElement t, double max, Thickness margin = default)
    {
        var s = new ScrollViewer { Content = t, MaxHeight = max, Margin = margin, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        s.Resources.Add(typeof(ScrollBar), ThinBar);
        return s;
    }

    static readonly Style ThinBar = (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
          <Setter Property="Width" Value="10"/><Setter Property="MinWidth" Value="10"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
            <Track x:Name="PART_Track" IsDirectionReversed="True"><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb">
              <Border Background="Transparent"><Border Background="#6B665D" CornerRadius="2" Width="4" HorizontalAlignment="Right"/></Border>
            </ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
    internal static StackPanel Column(params UIElement[] items) { var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; foreach (var i in items) p.Children.Add(i); return p; }
    internal static StackPanel Line(params UIElement[] items) { var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; foreach (var i in items) p.Children.Add(i); return p; }
    static Border Right(UIElement e) { var b = new Border { Child = e }; DockPanel.SetDock(b, Dock.Right); return b; }

    /// <summary>Items left to right; the ones wrapped in Right go to the right edge, the last other one takes the free space.</summary>
    static DockPanel Row(params FrameworkElement[] items)
    {
        var d = new DockPanel { LastChildFill = true };
        foreach (var i in items.Where(i => DockPanel.GetDock(i) == Dock.Right)) d.Children.Add(i);
        foreach (var i in items.Where(i => DockPanel.GetDock(i) != Dock.Right)) d.Children.Add(i);
        return d;
    }

    Grid Spinner() => new()
    {
        Width = 14, Height = 14, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransform = _spin, RenderTransformOrigin = new Point(0.5, 0.5),
        Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse("M 7,1 A 6,6 0 1 1 1,7"), Stroke = Clay, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round } },
    };

    static ControlTemplate Rounded(double radius)
    {
        var t = new ControlTemplate(typeof(Button));
        var b = new FrameworkElementFactory(typeof(Border), "b");
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var c = new FrameworkElementFactory(typeof(ContentPresenter));
        c.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        c.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        b.AppendChild(c);
        t.VisualTree = b;
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(radius > 14 ? new Setter(Border.BackgroundProperty, Hover, "b") : new Setter(UIElement.OpacityProperty, 0.88, "b"));
        t.Triggers.Add(over);
        var key = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        key.Setters.Add(new Setter(Border.BorderBrushProperty, Clay, "b"));
        key.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1.5), "b"));
        t.Triggers.Add(key);
        return t;
    }

    static Button Icon(string glyph, string name, Action click)
    {
        var b = new Button
        {
            Content = glyph, FontFamily = Icons, FontSize = 14, Width = 32, Height = 32, Foreground = Ink, Background = Brushes.Transparent, ToolTip = name,
            Cursor = Cursors.Hand, FocusVisualStyle = null, Template = Rounded(16), VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    internal static Button Pill(string label, Brush back, Brush front) => new()
    {
        Content = label, FontFamily = Face, FontSize = 13, FontWeight = FontWeights.SemiBold, Padding = new Thickness(18, 8, 18, 8), Background = back, Foreground = front,
        Cursor = Cursors.Hand, FocusVisualStyle = null, Template = Rounded(12),
    };

    // ------------------------------------------------------------------ checks

    /// <summary>Press "Consenti" the way a program would (tests).</summary>
    public void ClickAllow() => _allow.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>Save what is drawn now as a PNG on a mid-tone background. Screenshots cannot show the island.</summary>
    public void Save(string file)
    {
        Window.UpdateLayout();
        var picture = new RenderTargetBitmap(1040, 920, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var d = back.RenderOpen()) d.DrawRectangle(Solid(0x7C, 0x8A, 0x99), null, new Rect(0, 0, 520, 460));
        picture.Render(back); picture.Render(_shell);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture));
        using var f = File.Create(file); png.Save(f);
    }
}
