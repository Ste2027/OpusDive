using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpusDive;

/// <summary>A screenshot and how its pixels map back to the desktop.</summary>
sealed record Shot(byte[] Jpeg, int Width, int Height, Native.RECT Area)
{
    public (int X, int Y) ToScreen(int x, int y) =>
        (Area.L + (int)((x + 0.5) * Area.W / Width), Area.T + (int)((y + 0.5) * Area.H / Height));
}

/// <summary>GDI capture. Scaling happens in the blit, so small thumbnails cost a few milliseconds.</summary>
static unsafe class Screen
{
    public static byte[] Grab(Native.RECT area, int w, int h, bool smooth)
    {
        nint screen = Native.GetDC(0), dc = Native.CreateCompatibleDC(screen);
        var bi = new Native.BITMAPINFOHEADER { size = sizeof(Native.BITMAPINFOHEADER), w = w, h = -h, planes = 1, bpp = 32 };
        nint bmp = Native.CreateDIBSection(dc, &bi, 0, out byte* bits, 0, 0);
        nint old = Native.SelectObject(dc, bmp);
        try
        {
            Native.SetStretchBltMode(dc, smooth ? 4 : 3);
            if (bmp == 0 || !Native.StretchBlt(dc, 0, 0, w, h, screen, area.L, area.T, area.W, area.H, 0x00CC0020))
                throw new InvalidOperationException("Screen capture failed (locked screen or secure desktop?).");
            return new ReadOnlySpan<byte>(bits, w * h * 4).ToArray();
        }
        finally
        {
            Native.SelectObject(dc, old); Native.DeleteObject(bmp); Native.DeleteDC(dc); Native.ReleaseDC(0, screen);
        }
    }

    public static Shot Capture(Native.RECT area, int maxEdge = 1280, int quality = 70)
    {
        double s = Math.Min(1.0, maxEdge / (double)Math.Max(area.W, area.H));
        int w = Math.Max(1, (int)(area.W * s)), h = Math.Max(1, (int)(area.H * s));
        byte[] px = Grab(area, w, h, smooth: true);
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return new Shot(ms.ToArray(), w, h, area);
    }
}

/// <summary>
/// Notices when the screen reacts to an action and when it holds still again, instead of sleeping a fixed
/// time. Compares full-resolution frames, so one changed digit counts; a blinking caret does not.
/// </summary>
sealed unsafe class Watcher
{
    nint _dc, _bmpA, _bmpB;
    byte* _a, _b;
    int _w, _h;
    Native.RECT _area;
    bool _marked;

    void Size(Native.RECT area)
    {
        if (_dc != 0 && area.W == _w && area.H == _h) { _area = area; return; }
        nint screen = Native.GetDC(0);
        if (_dc == 0) _dc = Native.CreateCompatibleDC(screen);
        else { Native.SelectObject(_dc, 0); Native.DeleteDC(_dc); Native.DeleteObject(_bmpA); Native.DeleteObject(_bmpB); _dc = Native.CreateCompatibleDC(screen); }
        (_area, _w, _h) = (area, area.W, area.H);
        var bi = new Native.BITMAPINFOHEADER { size = sizeof(Native.BITMAPINFOHEADER), w = _w, h = -_h, planes = 1, bpp = 32 };
        _bmpA = Native.CreateDIBSection(_dc, &bi, 0, out _a, 0, 0);
        _bmpB = Native.CreateDIBSection(_dc, &bi, 0, out _b, 0, 0);
        Native.ReleaseDC(0, screen);
        if (_bmpA == 0 || _bmpB == 0) throw new InvalidOperationException("out of graphics memory");
    }

    bool Grab(nint bmp)
    {
        nint screen = Native.GetDC(0);
        Native.SelectObject(_dc, bmp);
        bool ok = Native.StretchBlt(_dc, 0, 0, _w, _h, screen, _area.L, _area.T, _w, _h, 0x00CC0020);
        Native.ReleaseDC(0, screen);
        return ok;
    }

    /// <summary>Remember the screen before an action.</summary>
    public void Mark(Native.RECT area) { Size(area); _marked = Grab(_bmpA); }

    public void Clear() => _marked = false;

    bool Differs()
    {
        int left = int.MaxValue, right = -1;
        for (int y = 0; y < _h; y++)
        {
            var ra = new ReadOnlySpan<uint>(_a + (long)y * _w * 4, _w);
            var rb = new ReadOnlySpan<uint>(_b + (long)y * _w * 4, _w);
            int first = ra.CommonPrefixLength(rb);
            if (first == _w) continue;
            int last = _w - 1;
            while (ra[last] == rb[last]) last--;
            left = Math.Min(left, first); right = Math.Max(right, last);
            if (right - left > 3) return true;
        }
        return false;
    }

    public double Settle(CancellationToken ct, int reactMs = 180, int quietMs = 50, int maxMs = 900, Func<Native.RECT>? area = null)
    {
        if (!_marked) return 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double quietSince = 0;
        bool reacted = false;
        while (sw.ElapsedMilliseconds < maxMs && !ct.IsCancellationRequested)
        {
            double t = sw.Elapsed.TotalMilliseconds;
            // Another window came to the front, or this one moved: that is a reaction, and the new place is the one to watch.
            if (area?.Invoke() is { } now && (now.L, now.T, now.R, now.B) != (_area.L, _area.T, _area.R, _area.B))
            {
                Size(now);
                if (!Grab(_bmpA)) break;
                reacted = true; quietSince = t;
            }
            if (!Grab(_bmpB)) break;
            if (Differs())
            {
                reacted = true; quietSince = t;
                (_bmpA, _bmpB) = (_bmpB, _bmpA);
                byte* x = _a; _a = _b; _b = x;
            }
            else if (reacted ? t - quietSince >= quietMs : t >= reactMs) break;
            Thread.Sleep(4);
        }
        _marked = false;
        return sw.Elapsed.TotalMilliseconds;
    }
}
