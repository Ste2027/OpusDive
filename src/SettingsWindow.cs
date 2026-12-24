using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpusDive;

/// <summary>The settings, in the look of the island. Claude cannot see or use this window: its title is on the closed list.</summary>
sealed class SettingsWindow
{
    static string T(string it, string en) => Lang.T(it, en);
    static SettingsWindow? _open;

    readonly Window _window;
    readonly TextBox _own, _known;
    readonly Dictionary<string, RadioButton> _names = [];
    Action? _named;
    readonly CheckBox _keep, _speak, _tidy, _goOn, _diary, _starts, _follow;
    readonly string _knew; // the memory as it was when the window opened
    readonly Dictionary<Pace, RadioButton> _paces = [];
    readonly Dictionary<Shortcut, RadioButton> _keys = [], _writes = [];
    Func<Shortcut, Shortcut, Shortcut?>? _change; // takes the new keys to talk and to dictate; tells which ones another app has
    readonly TextBlock _count, _wrong;

    /// <summary>Open the window, or bring the open one to the front.</summary>
    public static SettingsWindow Show(Func<Shortcut, Shortcut, Shortcut?>? change = null, Action? named = null)
    {
        _open ??= new SettingsWindow();
        _open._named = named ?? _open._named;
        _open._change = change ?? _open._change;
        _open._window.Show();
        Native.Activate(new WindowInteropHelper(_open._window).Handle);
        _open._window.Activate();
        _open._own.Focus();
        return _open;
    }

    SettingsWindow()
    {
        TextBox Field(string name, string text, int most)
        {
            var f = new TextBox
            {
                Text = text, MaxLength = most, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 104, FontSize = 14, FontFamily = Island.Face,
                Background = Brushes.Transparent, Foreground = Island.Ink, CaretBrush = Island.Clay, SelectionBrush = Island.Clay, BorderThickness = new Thickness(0),
                Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            AutomationProperties.SetName(f, name);
            return f;
        }
        static Border Frame(UIElement e) => new() { BorderBrush = Island.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = e };
        _own = Field(T("Istruzioni personali", "Your instructions"), Settings.Instructions, Settings.Most);
        _count = Island.Text(12, Island.Soft);
        void Count() => _count.Text = $"{_own.Text.Length} / {Settings.Most}";
        _own.TextChanged += (_, _) => Count();
        Count();
        _count.HorizontalAlignment = HorizontalAlignment.Right; _count.Margin = new Thickness(0, 4, 0, 0);
        _knew = Memory.Text.ReplaceLineEndings("\n");
        _known = Field(T("Memoria", "Memory"), _knew, 3000);
        static CheckBox Tick(string label, bool on) => new() { Content = label, IsChecked = on, FontSize = 14, FontFamily = Island.Face, Foreground = Island.Ink, Margin = new Thickness(0, 8, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
        _keep = Tick(T("Ricorda le mie abitudini", "Remember my habits"), Settings.Memory);
        _diary = Tick(T("Tieni il diario di quello che faccio con OpusDive", "Keep a diary of what I do with OpusDive"), Settings.Diary);
        _starts = Tick(T("Avvisami da solo delle cose importanti (tre al giorno al massimo)", "Tell me about important things by yourself (three a day at most)"), Settings.Initiative);
        _speak = Tick(T("Leggi le risposte ad alta voce", "Read answers aloud"), Settings.Speak);
        _follow = Tick(T("L'isola segue la finestra attiva anche sugli altri schermi", "The island follows the active window to other screens"), Settings.Follow);
        _goOn = Tick(T("Claude continua a lavorare mentre scrivo una correzione", "Claude goes on working while I type a correction"), Settings.GoOn);
        _tidy = Tick(T("Claude sistema punteggiatura ed errori", "Claude fixes punctuation and errors"), Settings.Tidy);

        RadioButton Choice(string group, string label, bool on) => new() { Content = label, GroupName = group, IsChecked = on, FontSize = 14, FontFamily = Island.Face, Foreground = Island.Ink, Margin = new Thickness(0, 0, 22, 6), VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
        var keys = new WrapPanel();
        foreach (var s in Shortcut.All) keys.Children.Add(_keys[s] = Choice("keys", s.Name, Settings.Keys == s));
        var writes = new WrapPanel();
        foreach (var s in Shortcut.Writing) writes.Children.Add(_writes[s] = Choice("writes", s.Name, Settings.WriteKeys == s));
        var names = new WrapPanel();
        foreach (string n in Name.All.Prepend("")) names.Children.Add(_names[n] = Choice("name", n.Length > 0 ? n : T("Spento", "Off"), Name.Mine == n));
        var paces = Island.Line();
        foreach (var (pace, label) in new[] { (Pace.Fast, T("Immediato", "Instant")), (Pace.Medium, T("Medio", "Medium")), (Pace.Slow, T("Lento", "Slow")) })
            paces.Children.Add(_paces[pace] = Choice("pace", label, Settings.Mouse == pace));

        _wrong = Island.Text(13, Island.Bad); _wrong.TextWrapping = TextWrapping.Wrap; _wrong.Visibility = Visibility.Collapsed; _wrong.Margin = new Thickness(0, 12, 0, 0);
        var cancel = Island.Pill(T("Annulla", "Cancel"), Island.Hover, Island.Ink); cancel.IsCancel = true; cancel.Click += (_, _) => _window!.Close();
        var save = Island.Pill(T("Salva", "Save"), Island.Clay, Island.Paper); save.Margin = new Thickness(8, 0, 0, 0); save.Click += (_, _) => Save();
        var buttons = Island.Line(cancel, save); buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new Thickness(0, 14, 0, 0);

        var body = Island.Column(
            Head(T("Istruzioni personali", "Your instructions"), T("Valgono per ogni richiesta. Per esempio: «Usa sempre Brave» o «Rispondi in due righe». Non scrivere password.", "They count for every request. For example: \"Always use Brave\" or \"Answer in two lines\". Do not write passwords.")),
            Frame(_own), _count,
            Head(T("Memoria", "Memory"), T("Quello che OpusDive sa di te, una cosa per riga. Puoi cambiarlo o cancellarlo.", "What OpusDive knows about you, one thing per line. You can change or delete it.")), Frame(_known), _keep, _diary, _starts,
            Head(T("Scorciatoia", "Shortcut"), T("Tienila premuta per parlare, toccala per scrivere.", "Hold it to talk, tap it to type.")), keys, _goOn, _follow,
            Head(T("Il nome", "The name"), T("Di' «Jarvis, apri Spotify» senza premere niente. Il microfono resta acceso, ma quello che dici senza il nome resta su questo PC e viene buttato.", "Say \"Jarvis, open Spotify\" without pressing anything. The microphone stays on, but what you say without the name stays on this PC and is dropped.")), names,
            Head(T("Dettatura", "Dictation"), T("Tienila premuta e parla: il testo compare dove stai scrivendo, in qualsiasi app.", "Hold it and talk: the text appears where you are typing, in any app.")), writes, _tidy,
            Head(T("Velocità del mouse", "Mouse speed"), T("Più lento è più facile da seguire e da fermare. Nei giochi resta immediato.", "Slower is easier to follow and to stop. In games it stays instant.")), paces,
            Head(T("Voce", "Voice"), T("Usa una voce di Windows, su questo PC. Esc la ferma.", "Uses a Windows voice, on this PC. Esc stops it.")), _speak,
            new Border { Height = 4 });
        body.Margin = new Thickness(24, 4, 24, 0);
        // On a small screen the settings scroll; what went wrong and the buttons stay in sight.
        var foot = Island.Column(_wrong, buttons); foot.Margin = new Thickness(24, 0, 24, 22);
        var all = Island.Column(Island.Scroll(body, Math.Max(300, SystemParameters.WorkArea.Height - 150)), foot);
        _window = new Window
        {
            Title = T(Settings.TitleIt, Settings.TitleEn), Width = 520, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Island.Paper, Content = all,
        };
        _window.Closed += (_, _) => _open = null;
        Native.SetWindowDisplayAffinity(new WindowInteropHelper(_window).EnsureHandle(), 0x11); // left out of screenshots
    }

    static StackPanel Head(string title, string help)
    {
        var a = Island.Text(15, Island.Ink, title); a.FontWeight = FontWeights.SemiBold;
        var b = Island.Text(13, Island.Soft, help); b.TextWrapping = TextWrapping.Wrap; b.Margin = new Thickness(0, 2, 0, 8);
        var p = Island.Column(a, b); p.Margin = new Thickness(0, 16, 0, 0);
        return p;
    }

    void Save()
    {
        try
        {
            var keys = _keys.First(k => k.Value.IsChecked == true).Key;
            var writes = _writes.First(k => k.Value.IsChecked == true).Key;
            if (keys == writes) { Wrong(T("Scorciatoia e dettatura devono avere tasti diversi.", "Shortcut and dictation need different keys.")); return; }
            if (_change?.Invoke(keys, writes) is { } taken) { Wrong(T($"{taken.Name} è già usato da un'altra app. Scegli altri tasti.", $"{taken.Name} is taken by another app. Choose other keys.")); return; }
            Settings.Keys = keys;
            Settings.WriteKeys = writes;
            string name = _names.First(k => k.Value.IsChecked == true).Key;
            if (name != Name.Mine) { Settings.Name = name; _named?.Invoke(); }
            Settings.Tidy = _tidy.IsChecked == true;
            Settings.GoOn = _goOn.IsChecked == true;
            Settings.Follow = _follow.IsChecked == true;
            Settings.Instructions = _own.Text;
            Settings.Memory = _keep.IsChecked == true;
            Settings.Speak = _speak.IsChecked == true;
            Settings.Diary = _diary.IsChecked == true;
            Settings.Initiative = _starts.IsChecked == true;
            if (_known.Text.ReplaceLineEndings("\n") is var now && now != _knew) Memory.Text = now; // else a fact kept meanwhile would be lost
            Settings.Mouse = _paces.First(p => p.Value.IsChecked == true).Key;
            _window.Close();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Wrong(T("Non riesco a salvare: ", "Cannot save: ") + e.Message);
        }
    }

    void Wrong(string why) { _wrong.Text = why; _wrong.Visibility = Visibility.Visible; }

    // ------------------------------------------------------------------ checks

    public nint Handle => new WindowInteropHelper(_window).Handle;
    public void Fill(string own, Pace pace, string keys = "ctrl+space") { _own.Text = own; _paces[pace].IsChecked = true; _keys[Shortcut.Of(keys)].IsChecked = true; }
    public void Recall(string known, bool keep) { _known.Text = known; _keep.IsChecked = keep; }
    public void Write(string keys) => _writes[Shortcut.Of(keys, Shortcut.Writing)].IsChecked = true;
    public void Voice(bool on) => _speak.IsChecked = on;
    public string Problem => _wrong.Visibility == Visibility.Visible ? _wrong.Text : "";
    public void ClickSave() => Save();
    public void Close() => _window.Close();
    public static bool IsOpen => _open != null;

    /// <summary>The settings as a picture, without opening the window (development).</summary>
    public static void Draw(string file)
    {
        var s = new SettingsWindow();
        var body = (FrameworkElement)s._window.Content;
        s._window.Content = null;
        body.Measure(new Size(504, double.PositiveInfinity)); body.Arrange(new Rect(body.DesiredSize)); body.UpdateLayout();
        s.Picture(file, body);
    }

    /// <summary>Save what is drawn now as a PNG: screenshots cannot show this window.</summary>
    public void Picture(string file) { _window.UpdateLayout(); Picture(file, (FrameworkElement)_window.Content); }
    void Picture(string file, FrameworkElement body)
    {
        int w = (int)body.ActualWidth * 2, h = (int)body.ActualHeight * 2;
        var picture = new RenderTargetBitmap(w, h, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var d = back.RenderOpen()) d.DrawRectangle(Island.Paper, null, new Rect(0, 0, w / 2, h / 2));
        picture.Render(back); picture.Render(body);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture));
        using var f = File.Create(file); png.Save(f);
    }
}
