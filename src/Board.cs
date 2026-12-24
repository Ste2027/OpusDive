using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace OpusDive;

/// <summary>Something to draw over the screen. Points are real screen pixels.</summary>
sealed record Sketch(string Kind, IReadOnlyList<(int X, int Y)> Points, string Label, string Color)
{
    /// <summary>Stays until it is taken away: whoever drew it watches the thing it points at.</summary>
    public bool Pinned { get; init; }
}

/// <summary>
/// Drawings over the screen, to point at things and explain them. They let every click through, stay out of screenshots,
/// and go away when the window under them moves or changes, because then they would point at the wrong thing.
/// All members run on the UI thread.
/// </summary>
sealed class Board
{
    const int StayMs = 45000;
    readonly Dictionary<(int, int), (Window Window, Canvas Canvas)> _sheets = [];
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly Func<nint, bool> _own;
    (nint Window, Native.RECT Box) _under;
    long _until;
    bool _pinned;

    public int Count => _sheets.Values.Sum(s => s.Canvas.Children.Count);

    /// <summary>`own` tells OpusDive's own windows: using the island must not wipe the drawings.</summary>
    public Board(Func<nint, bool> own)
    {
        _own = own;
        _watch.Tick += (_, _) => { if (!_pinned && (Environment.TickCount64 > _until || Moved())) Clear(); };
    }

    static (nint, Native.RECT) Front() { nint w = Native.GetForegroundWindow(); Native.GetWindowRect(w, out var r); return (w, r); }

    bool Moved()
    {
        var now = Front();
        if (now.Item1 == 0 || _own(now.Item1)) return false;
        if (_own(_under.Window)) { _under = now; return false; }
        return now.Item1 != _under.Window || !now.Item2.Equals(_under.Box);
    }

    /// <summary>What the marks point at scrolls away.</summary>
    public void Scrolled() { if (!_pinned) Clear(); }

    public void Clear()
    {
        _pinned = false;
        _watch.Stop();
        foreach (var (window, canvas) in _sheets.Values)
        {
            canvas.Children.Clear();
            window.Hide();
        }
    }

    public void Add(Sketch s)
    {
        if (s.Kind == "clear" || s.Points.Count == 0) { Clear(); return; }
        if (s.Kind == "count")
        {
            // The next number takes the place of the last one; the other drawings stay.
            foreach (var (window, canvas) in _sheets.Values)
            {
                foreach (var old in canvas.Children.OfType<FrameworkElement>().Where(e => e.Tag is "count").ToList()) canvas.Children.Remove(old);
                if (canvas.Children.Count == 0 && s.Label.Length == 0) window.Hide();
            }
            if (s.Label.Length == 0) return;
        }
        var mon = Native.MonitorAt(s.Points[^1].X, s.Points[^1].Y);
        if (!_sheets.TryGetValue((mon.L, mon.T), out var sheet)) _sheets[(mon.L, mon.T)] = sheet = Sheet();
        nint h = new WindowInteropHelper(sheet.Window).Handle;
        // Twice: the first move can change the scale of the window, and with it its size.
        for (int i = 0; i < 2; i++) Native.SetWindowPos(h, -1, mon.L, mon.T, mon.W, mon.H, 0x10);
        if (!sheet.Window.IsVisible) sheet.Window.Show();
        double scale = VisualTreeHelper.GetDpi(sheet.Window).DpiScaleX;
        var p = s.Points.Select(q => new Point((q.X - mon.L) / scale, (q.Y - mon.T) / scale)).ToArray();
        foreach (var e in Shapes(s, p, new Size(mon.W / scale, mon.H / scale)))
        {
            sheet.Canvas.Children.Add(e);
            if (SystemParameters.ClientAreaAnimation && !s.Pinned && s.Kind != "count") e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }
        if (!_watch.IsEnabled) _under = Front();
        if (s.Kind == "count") { _watch.Start(); _until = Math.Max(_until, Environment.TickCount64 + 3000); return; }
        _pinned = s.Pinned;
        _until = Environment.TickCount64 + StayMs;
        _watch.Start();
    }

    static (Window, Canvas) Sheet()
    {
        var canvas = new Canvas { ClipToBounds = true };
        var w = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, ShowActivated = false,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual, Title = "", Content = canvas, Width = 100, Height = 100,
        };
        Host.Passive(w);
        return (w, canvas);
    }

    static Color Pick(string name) => name switch
    {
        "red" => Color.FromRgb(0xE5, 0x48, 0x4D), "green" => Color.FromRgb(0x3F, 0xB6, 0x5F), "blue" => Color.FromRgb(0x3B, 0x8E, 0xEA),
        "yellow" => Color.FromRgb(0xF2, 0xC0, 0x2E), "white" => Colors.White, "black" => Color.FromRgb(0x14, 0x14, 0x14), _ => Color.FromRgb(0xD9, 0x77, 0x57),
    };

    static IEnumerable<UIElement> Shapes(Sketch s, Point[] p, Size room)
    {
        var ink = new SolidColorBrush(Pick(s.Color));
        // A dark rim keeps every colour visible on any background.
        IEnumerable<UIElement> Line(Geometry g)
        {
            g.Freeze();
            foreach (var (brush, wide) in new (Brush, double)[] { (new SolidColorBrush(s.Color == "black" ? Color.FromArgb(0xB0, 255, 255, 255) : Color.FromArgb(0x90, 0, 0, 0)), 7), (ink, 4) })
                yield return new Path { Data = g, Stroke = brush, StrokeThickness = wide, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        }
        Rect box = new(p[0], p[^1]);
        switch (s.Kind)
        {
            case "box":
                box.Inflate(5, 5);
                foreach (var e in Line(new RectangleGeometry(box, 8, 8))) yield return e;
                break;
            case "circle":
                box.Inflate(Math.Max(8, box.Width * 0.12), Math.Max(8, box.Height * 0.2));
                foreach (var e in Line(new EllipseGeometry(box))) yield return e;
                break;
            case "arrow":
                Point from = p[0], to = p[^1];
                var way = to - from;
                if (way.Length < 1) way = new Vector(0, -1);
                way.Normalize();
                var side = new Vector(-way.Y, way.X);
                var arrow = new StreamGeometry();
                using (var g = arrow.Open())
                {
                    g.BeginFigure(from, false, false); g.LineTo(to, true, true);
                    g.BeginFigure(to - way * 18 + side * 11, false, false); g.LineTo(to, true, true); g.LineTo(to - way * 18 - side * 11, true, true);
                }
                foreach (var e in Line(arrow)) yield return e;
                box = new Rect(from, from);
                break;
            case "path":
                var path = new StreamGeometry();
                using (var g = path.Open()) { g.BeginFigure(p[0], false, false); g.PolyLineTo(p[1..], true, true); }
                foreach (var e in Line(path)) yield return e;
                box = path.Bounds;
                break;
            case "text": box = new Rect(p[0], p[0]); break;
            case "count":
                bool small = s.Color == "small";
                var big = new Border
                {
                    Tag = "count", Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1B, 0x1A, 0x18)), BorderBrush = ink, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(small ? 18 : 36), Padding = small ? new Thickness(18, 4, 18, 8) : new Thickness(44, 8, 44, 18), MinWidth = small ? 110 : 230,
                    Child = new TextBlock { Text = s.Label, FontSize = small ? 44 : 150, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF1, 0xEA)), HorizontalAlignment = HorizontalAlignment.Center },
                };
                big.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(big, p[0].X - big.DesiredSize.Width / 2);
                Canvas.SetTop(big, p[0].Y - big.DesiredSize.Height / 2);
                yield return big;
                yield break;
        }
        if (s.Label.Length == 0) yield break;
        var tag = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1A, 0x18)), BorderBrush = ink, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 6),
            Child = new TextBlock { Text = s.Label, FontSize = 15, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF1, 0xEA)), TextWrapping = TextWrapping.Wrap, MaxWidth = 340 },
        };
        tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size t = tag.DesiredSize;
        // Below the thing, or above when there is no room; an arrow carries its label at its tail, away from the head.
        double x = s.Kind is "text" ? box.X : box.X + box.Width / 2 - t.Width / 2, y = s.Kind == "text" ? box.Y : box.Bottom + 8;
        if (s.Kind == "arrow" ? p[^1].Y > p[0].Y : y + t.Height > room.Height - 8) y = box.Top - t.Height - 8;
        Canvas.SetLeft(tag, Math.Clamp(x, 8, Math.Max(8, room.Width - t.Width - 8)));
        Canvas.SetTop(tag, Math.Clamp(y, 8, Math.Max(8, room.Height - t.Height - 8)));
        yield return tag;
    }

    /// <summary>A picture of the drawings on a monitor (tests): screenshots leave them out.</summary>
    public System.Windows.Media.Imaging.RenderTargetBitmap? Picture()
    {
        foreach (var (window, canvas) in _sheets.Values)
            if (window.IsVisible)
            {
                window.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(window);
                var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(canvas.ActualWidth * dpi.DpiScaleX), (int)(canvas.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                b.Render(canvas);
                return b;
            }
        return null;
    }
}
