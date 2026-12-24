using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpusDive;

/// <summary>Joins the parts of the phone: the keys, the server on this PC, the way through Tailscale and the notifications.</summary>
sealed partial class PhoneLink(PhoneDesk desk, Func<string, string, bool> agree) : IDisposable
{
    /// <summary>The server's place on this PC. Tests use 0, any free one.</summary>
    public int Port { get; init; } = 47113;
    public Phones Phones { get; } = new(() => DateTime.Now);
    PhoneServer? _server;
    public bool Running => _server != null;
    public int At => _server?.Port ?? 0;

    public enum Wish { None, Join, Leave, Who }
    const string It = @"(il |i |un |il mio |i miei |un altro |my |the |a |another |all )?(telefon[oi]|cellular[ei]|smartphone|iphone|phones?)";
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    [GeneratedRegex(@"^(ok |claude |opus |jarvis |per favore |please )*(collega|connetti|associa|abbina|connect|join|pair|link) " + It + @"( (a |al |con |to |with )?(opus ?dive|pc|computer|the pc))?$", Loose)] private static partial Regex Joins();
    [GeneratedRegex(@"^(ok |claude |opus |jarvis |per favore |please )*(scollega|disconnetti|dissocia|rimuovi|disconnect|unlink|unpair|remove) (tutti )?" + It + @"( (da |dal |from )?(opus ?dive|pc|computer|the pc))?$", Loose)] private static partial Regex Leaves();
    [GeneratedRegex(@"^(ok |claude |opus |jarvis )*((quali|che) telefoni sono collegati|(è|e'|c'è un) (il )?telefono (è )?collegato|(which|what) phones are (connected|joined|linked))$", Loose)] private static partial Regex Asks();

    /// <summary>Is this about joining phones? Nothing happens yet.</summary>
    public static Wish Of(string request)
    {
        string s = Regex.Replace(request.Trim().TrimEnd('.', '!', '?', ' ').Replace(",", ""), @"\s+", " ");
        return Leaves().IsMatch(s) ? Wish.Leave : Joins().IsMatch(s) ? Wish.Join : Asks().IsMatch(s) ? Wish.Who : Wish.None;
    }

    /// <summary>Start the server on this PC. Returns what went wrong, or nothing.</summary>
    public string Start()
    {
        if (_server != null) return "";
        Ended = false;
        try { _server = new(Phones, Port, desk.Answer, agree); return ""; }
        catch (SocketException e) { return Lang.T($"La porta {Port} di questo PC non è libera: ", $"Port {Port} on this PC is not free: ") + e.Message; }
    }

    public void Stop() { _server?.Dispose(); _server = null; }
    public void Dispose() => Stop();

    /// <summary>The person disconnected the phones: the server stays off until one is joined again.</summary>
    public bool Ended { get; private set; }

    /// <summary>No phone gets in any more, and the way through Tailscale closes. The server goes first: the rest may fail. Returns what went wrong, or nothing.</summary>
    public string End()
    {
        Ended = true;
        Stop();
        string wrong = "";
        void Do(Action a) { try { a(); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { wrong = e.Message; } }
        Do(() => Phones.Remove());
        Do(() => Settings.Phone = false);
        Tailnet.Close(Port);
        return wrong;
    }

    /// <summary>A notification on every phone that wants them. Never waits, never fails.</summary>
    public void Tell(string title, string text)
    {
        if (_server == null) return;
        foreach (var d in Phones.All)
            if (d.Push is { } to) _ = Task.Run(async () => { if (!await Push.Send(to, title, text)) Phones.Notify(d.Id, null); });
    }

    // ---- the code to scan

    /// <summary>The address with the code in it, as squares and as text.</summary>
    public static FrameworkElement Card(string url)
    {
        bool[,] dark = Qr.Make(url);
        int n = dark.GetLength(0), side = n + 8;
        var dots = new byte[side * side];
        Array.Fill(dots, (byte)255);
        for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) if (dark[r, c]) dots[(r + 4) * side + c + 4] = 0;
        var picture = new Image { Source = BitmapSource.Create(side, side, 96, 96, PixelFormats.Gray8, null, dots, side), Width = side * Math.Max(4, 300 / side), Height = side * Math.Max(4, 300 / side), Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
        System.Windows.Automation.AutomationProperties.SetName(picture, Lang.T("Codice QR per il telefono", "QR code for the phone"));
        TextBlock Line(string text, double size, Brush ink) => new() { Text = text, FontSize = size, FontFamily = Island.Face, Foreground = ink, TextWrapping = TextWrapping.Wrap, MaxWidth = picture.Width, Margin = new Thickness(0, 12, 0, 0) };
        var all = new StackPanel { Margin = new Thickness(24, 12, 24, 24) };
        all.Children.Add(Line(Lang.T("Inquadra il codice con il telefono", "Scan the code with your phone"), 17, Island.Ink));
        all.Children.Add(new Border { Child = picture, CornerRadius = new CornerRadius(8), Background = Brushes.White, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        all.Children.Add(Line(Lang.T("Sul telefono serve Tailscale, con lo stesso accesso di questo PC. Il codice vale cinque minuti e per un solo telefono.", "The phone needs Tailscale, signed in like this PC. The code lasts five minutes and works for one phone."), 13, Island.Ink));
        return new Border { Background = Island.Paper, Child = all };
    }

    static Window? _open;
    public static void Show(string url)
    {
        Hide();
        var w = new Window { Title = Lang.T("Collega il telefono", "Connect your phone"), Content = Card(url), SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true };
        w.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.Closed += (_, _) => { if (_open == w) _open = null; };
        _open = w;
        w.Show();
        var end = new System.Windows.Threading.DispatcherTimer { Interval = Phones.CodeLife };
        end.Tick += (_, _) => { end.Stop(); w.Close(); };
        end.Start();
    }
    public static void Hide() => _open?.Close();
}
