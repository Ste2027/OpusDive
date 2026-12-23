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
    readonly TextBox _own;
    readonly Dictionary<Pace, RadioButton> _paces = [];
    readonly TextBlock _count, _wrong;

    /// <summary>Open the window, or bring the open one to the front.</summary>
    public static SettingsWindow Show()
    {
        _open ??= new SettingsWindow();
        _open._window.Show();
        Native.Activate(new WindowInteropHelper(_open._window).Handle);
        _open._window.Activate();
        _open._own.Focus();
        return _open;
    }

    SettingsWindow()
    {
        _own = new TextBox
        {
            Text = Settings.Instructions, MaxLength = Settings.Most, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 150, FontSize = 14, FontFamily = Island.Face,
            Background = Brushes.Transparent, Foreground = Island.Ink, CaretBrush = Island.Clay, SelectionBrush = Island.Clay, BorderThickness = new Thickness(0),
            Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        AutomationProperties.SetName(_own, T("Istruzioni personali", "Your instructions"));
        _count = Island.Text(12, Island.Soft);
        void Count() => _count.Text = $"{_own.Text.Length} / {Settings.Most}";
        _own.TextChanged += (_, _) => Count();
        Count();
        _count.HorizontalAlignment = HorizontalAlignment.Right; _count.Margin = new Thickness(0, 4, 0, 0);

        var paces = Island.Line();
        foreach (var (pace, label) in new[] { (Pace.Fast, T("Immediato", "Instant")), (Pace.Medium, T("Medio", "Medium")), (Pace.Slow, T("Lento", "Slow")) })
        {
            var r = new RadioButton { Content = label, GroupName = "pace", IsChecked = Settings.Mouse == pace, FontSize = 14, FontFamily = Island.Face, Foreground = Island.Ink, Margin = new Thickness(0, 0, 22, 0), VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            _paces[pace] = r;
            paces.Children.Add(r);
        }

        _wrong = Island.Text(13, Island.Bad); _wrong.TextWrapping = TextWrapping.Wrap; _wrong.Visibility = Visibility.Collapsed; _wrong.Margin = new Thickness(0, 12, 0, 0);
        var cancel = Island.Pill(T("Annulla", "Cancel"), Island.Hover, Island.Ink); cancel.IsCancel = true; cancel.Click += (_, _) => _window!.Close();
        var save = Island.Pill(T("Salva", "Save"), Island.Clay, Island.Paper); save.Margin = new Thickness(8, 0, 0, 0); save.Click += (_, _) => Save();
        var buttons = Island.Line(cancel, save); buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new Thickness(0, 20, 0, 0);

        var body = Island.Column(
            Head(T("Istruzioni personali", "Your instructions"), T("Valgono per ogni richiesta. Per esempio: «Usa sempre Brave» o «Rispondi in due righe». Non scrivere password.", "They count for every request. For example: \"Always use Brave\" or \"Answer in two lines\". Do not write passwords.")),
            new Border { BorderBrush = Island.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = _own }, _count,
            Head(T("Velocità del mouse", "Mouse speed"), T("Più lento è più facile da seguire e da fermare. Nei giochi resta immediato.", "Slower is easier to follow and to stop. In games it stays instant.")), paces,
            _wrong, buttons);
        body.Margin = new Thickness(24, 8, 24, 22);
        _window = new Window
        {
            Title = T(Settings.TitleIt, Settings.TitleEn), Width = 520, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Island.Paper, Content = body,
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
            Settings.Instructions = _own.Text;
            Settings.Mouse = _paces.First(p => p.Value.IsChecked == true).Key;
            _window.Close();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _wrong.Text = T("Non riesco a salvare: ", "Cannot save: ") + e.Message;
            _wrong.Visibility = Visibility.Visible;
        }
    }

    // ------------------------------------------------------------------ checks

    public nint Handle => new WindowInteropHelper(_window).Handle;
    public void Fill(string own, Pace pace) { _own.Text = own; _paces[pace].IsChecked = true; }
    public void ClickSave() => Save();
    public void Close() => _window.Close();
    public static bool IsOpen => _open != null;

    /// <summary>Save what is drawn now as a PNG: screenshots cannot show this window.</summary>
    public void Picture(string file)
    {
        _window.UpdateLayout();
        var body = (FrameworkElement)_window.Content;
        int w = (int)(body.ActualWidth + 48) * 2, h = (int)(body.ActualHeight + 30) * 2;
        var picture = new RenderTargetBitmap(w, h, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var d = back.RenderOpen()) d.DrawRectangle(Island.Paper, null, new Rect(0, 0, w / 2, h / 2));
        picture.Render(back); picture.Render(body);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(picture));
        using var f = File.Create(file); png.Save(f);
    }
}
