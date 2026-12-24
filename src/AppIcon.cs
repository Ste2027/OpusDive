using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpusDive;

/// <summary>The icon of a program on this PC, as Windows shows it in the start menu. Nothing is downloaded and no logo is part of OpusDive.</summary>
static class AppIcon
{
    // What the phone may ask for, and what the program is called in the start menu, the better name first.
    static readonly Dictionary<string, string[]> Known = new() { ["spotify"] = ["Spotify"], ["steam"] = ["Steam"], ["minecraft"] = ["Minecraft Launcher", "Minecraft", "Minecraft for Windows"] };
    static readonly ConcurrentDictionary<string, byte[]> Made = new();

    /// <summary>A PNG with 192 pixels a side; null when the program is not installed or not on the list.</summary>
    public static byte[]? Of(string key)
    {
        if (!Known.TryGetValue(key, out var names)) return null;
        if (Made.TryGetValue(key, out var done)) return done;
        foreach (string name in names)
            foreach (string id in Apps.Named(name))
                if (Draw(id, 192) is { } png) return Made[key] = png;
        return null;
    }

    static byte[]? Draw(string id, int side)
    {
        nint map = 0;
        try
        {
            var kind = typeof(IImage).GUID;
            if (SHCreateItemFromParsingName("shell:AppsFolder\\" + id, 0, ref kind, out var item) != 0) return null;
            try { if (item.GetImage(new() { X = side, Y = side }, 0x4 /* the icon only */, out map) != 0 || map == 0) return null; }
            finally { Marshal.ReleaseComObject(item); }
            if (GetObjectW(map, Marshal.SizeOf<Map>(), out var m) == 0 || m.Width is < 16 or > 1024 || m.Height is < 16 or > 1024 || m.BitsPixel != 32) return null;
            var head = new Head { Size = 40, Width = m.Width, Height = -m.Height, Planes = 1, Bits = 32 }; // negative: the top line first
            var px = new byte[m.Width * m.Height * 4];
            nint dc = GetDC(0);
            try { if (GetDIBits(dc, map, 0, (uint)m.Height, px, ref head, 0) == 0) return null; } finally { ReleaseDC(0, dc); }
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(m.Width, m.Height, 96, 96, PixelFormats.Pbgra32, null, px, m.Width * 4)));
            using var s = new MemoryStream();
            png.Save(s);
            return s.ToArray();
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { return null; }
        finally { if (map != 0) DeleteObject(map); }
    }

    struct Side { public int X, Y; }
    struct Map { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public nint Bits; }
    struct Head { public int Size, Width, Height; public ushort Planes, Bits; public int Compression, SizeImage, XPels, YPels, Used, Important; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImage { [PreserveSig] int GetImage(Side size, int flags, out nint bitmap); }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid kind, [MarshalAs(UnmanagedType.Interface)] out IImage item);
    [DllImport("gdi32")] static extern int GetObjectW(nint h, int size, out Map m);
    [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint map, uint first, uint lines, byte[] px, ref Head head, uint usage);
    [DllImport("gdi32")] static extern bool DeleteObject(nint h);
    [DllImport("user32")] static extern nint GetDC(nint w);
    [DllImport("user32")] static extern int ReleaseDC(nint w, nint dc);
}
