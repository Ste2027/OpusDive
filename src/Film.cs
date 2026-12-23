using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpusDive;

/// <summary>
/// The last moments, small, in a row under the screenshot. Claude gets still pictures only: this way one picture also shows how things moved.
/// The large picture keeps its place and size, so its coordinates stay the same.
/// </summary>
static class Film
{
    public const int Count = 4, Every = 200; // four moments, 0.2 s apart
    const int Gap = 4;

    /// <summary>On by default; the variable is for measuring with and without.</summary>
    public static bool On { get; set; } = Environment.GetEnvironmentVariable("OPUSDIVE_STRIP") != "0";

    public static (int W, int H) Small(int w, int h) => (Math.Max(1, (w - Gap * (Count - 1)) / Count), Math.Max(1, (int)((w - Gap * (Count - 1)) / (double)Count * h / w)));

    /// <summary>Something moved between the first and the last of them. If not, they would only cost.</summary>
    public static bool Moves(IReadOnlyList<uint[]> small)
    {
        if (small.Count < 2) return false;
        uint[] a = small[0], b = small[^1];
        int changed = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            if (Math.Abs((int)(a[i] >> 16 & 255) - (int)(b[i] >> 16 & 255)) + Math.Abs((int)(a[i] >> 8 & 255) - (int)(b[i] >> 8 & 255)) + Math.Abs((int)(a[i] & 255) - (int)(b[i] & 255)) > 60 && ++changed >= 12) return true;
        return false;
    }

    /// <summary>The large picture with the small ones under it, oldest on the left.</summary>
    public static (uint[] Px, int H) Under(uint[] large, int w, int h, IReadOnlyList<uint[]> small)
    {
        var (sw, sh) = Small(w, h);
        int all = h + Gap + sh;
        var px = new uint[w * all];
        Array.Fill(px, 0xFF00FFu, w * h, w * Gap); // a line no program draws: here the large picture ends
        large.AsSpan(0, w * h).CopyTo(px);
        for (int i = 0; i < Math.Min(Count, small.Count); i++)
            for (int y = 0; y < sh; y++) small[i].AsSpan(y * sw, sw).CopyTo(px.AsSpan((h + Gap + y) * w + i * (sw + Gap)));
        return (px, all);
    }

    public static string Describe(int h, IReadOnlyList<double> ago) =>
        $"Below the pink line at Y {h}: the same screen {string.Join(", ", ago.Select(a => $"{a / 1000:0.0}"))} s earlier, small, from left to right. See there which way and how fast things move. Coordinates are those of the large picture.\n";

    public static byte[] Jpeg(uint[] px, int w, int h, int quality = 70)
    {
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, MemoryMarshal.AsBytes<uint>(px).ToArray(), w * 4);
        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
