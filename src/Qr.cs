using System.Text;

namespace OpusDive;

/// <summary>A QR code for a short text, up to 213 bytes, with medium error correction (ISO 18004, versions 1 to 10).</summary>
static class Qr
{
    // Per version: error words per block, then the data words of every block.
    static readonly (int Ecc, int[] Blocks)[] Sizes =
    [
        (10, [16]), (16, [28]), (26, [44]), (18, [32, 32]), (24, [43, 43]), (16, [27, 27, 27, 27]), (18, [31, 31, 31, 31]), (22, [38, 38, 39, 39]), (22, [36, 36, 36, 37, 37]), (26, [43, 43, 43, 43, 44]),
    ];
    static readonly int[][] Marks = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];

    static readonly byte[] Exp = new byte[512], Log = new byte[256];
    static Qr()
    {
        for (int i = 0, x = 1; i < 255; i++) { Exp[i] = Exp[i + 255] = (byte)x; Log[x] = (byte)i; x <<= 1; if (x > 255) x ^= 0x11D; }
    }
    static byte Times(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]];

    /// <summary>The error words of one block.</summary>
    internal static byte[] Correct(ReadOnlySpan<byte> data, int count)
    {
        var gen = new byte[count + 1]; gen[0] = 1; // highest power first
        for (int i = 0; i < count; i++)
            for (int j = i + 1; j > 0; j--) gen[j] ^= Times(gen[j - 1], Exp[i]);
        var rest = new byte[data.Length + count];
        data.CopyTo(rest);
        for (int i = 0; i < data.Length; i++)
            if (rest[i] is not 0 and var f) for (int j = 0; j <= count; j++) rest[i + j] ^= Times(gen[j], f);
        return rest[data.Length..];
    }

    /// <summary>True is dark. Without the white border, which has to be four squares wide.</summary>
    public static bool[,] Make(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        int v = Enumerable.Range(1, 10).FirstOrDefault(n => bytes.Length + (n < 10 ? 2 : 3) <= Sizes[n - 1].Blocks.Sum());
        if (v == 0) throw new ArgumentException("text too long for a QR code");
        var (ecc, blocks) = Sizes[v - 1];
        int room = blocks.Sum();

        var bits = new List<bool>();
        void Put(int value, int n) { for (int i = n - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        Put(4, 4); Put(bytes.Length, v < 10 ? 8 : 16);
        foreach (byte b in bytes) Put(b, 8);
        Put(0, Math.Min(4, room * 8 - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        var words = new List<byte>();
        for (int i = 0; i < bits.Count; i += 8) { int w = 0; for (int j = 0; j < 8; j++) w = w << 1 | (bits[i + j] ? 1 : 0); words.Add((byte)w); }
        for (bool a = true; words.Count < room; a = !a) words.Add((byte)(a ? 0xEC : 0x11));

        // Blocks take turns, first with their data, then with their error words.
        var parts = new List<byte[]>(); var fixes = new List<byte[]>();
        int at = 0;
        foreach (int n in blocks) { byte[] p = [.. words.Skip(at).Take(n)]; at += n; parts.Add(p); fixes.Add(Correct(p, ecc)); }
        var all = new List<byte>();
        for (int i = 0; i < blocks.Max(); i++) foreach (var p in parts) if (i < p.Length) all.Add(p[i]);
        for (int i = 0; i < ecc; i++) foreach (var f in fixes) all.Add(f[i]);

        int size = 17 + 4 * v;
        var dark = new bool[size, size]; var taken = new bool[size, size]; // row, column
        void Set(int r, int c, bool on) { dark[r, c] = on; taken[r, c] = true; }
        foreach (var (r0, c0) in new[] { (0, 0), (0, size - 7), (size - 7, 0) })
            for (int r = -1; r <= 7; r++)
                for (int c = -1; c <= 7; c++)
                    if (r0 + r >= 0 && r0 + r < size && c0 + c >= 0 && c0 + c < size)
                        Set(r0 + r, c0 + c, r is >= 0 and <= 6 && c is >= 0 and <= 6 && (r is 0 or 6 || c is 0 or 6 || r is >= 2 and <= 4 && c is >= 2 and <= 4));
        for (int i = 8; i < size - 8; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (int r in Marks[v - 1])
            foreach (int c in Marks[v - 1])
                if (!(r == 6 && c == 6 || r == 6 && c == size - 7 || r == size - 7 && c == 6))
                    for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) Set(r + y, c + x, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
        if (v >= 7)
        {
            int rem = v; for (int i = 0; i < 12; i++) rem = rem << 1 ^ (rem >> 11) * 0x1F25;
            int info = v << 12 | rem;
            for (int i = 0; i < 18; i++) { bool on = (info >> i & 1) != 0; Set(i / 3, size - 11 + i % 3, on); Set(size - 11 + i % 3, i / 3, on); }
        }
        void Format(int mask)
        {
            int data = mask, rem = data; // medium correction is 00
            for (int i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;
            int f = (data << 10 | rem) ^ 0x5412;
            bool B(int i) => (f >> i & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(i, 8, B(i));
            Set(7, 8, B(6)); Set(8, 8, B(7)); Set(8, 7, B(8));
            for (int i = 9; i < 15; i++) Set(8, 14 - i, B(i));
            for (int i = 0; i < 8; i++) Set(8, size - 1 - i, B(i));
            for (int i = 8; i < 15; i++) Set(size - 15 + i, 8, B(i));
            Set(size - 8, 8, true);
        }
        Format(0);
        int k = 0;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < size; step++)
                for (int j = 0; j < 2; j++)
                {
                    int c = right - j, r = ((right + 1) & 2) == 0 ? size - 1 - step : step;
                    if (taken[r, c]) continue;
                    dark[r, c] = k < all.Count * 8 && (all[k >> 3] >> (7 - (k & 7)) & 1) != 0;
                    k++;
                }
        }

        static bool Flip(int m, int r, int c) => m switch
        {
            0 => (r + c) % 2 == 0, 1 => r % 2 == 0, 2 => c % 3 == 0, 3 => (r + c) % 3 == 0, 4 => (r / 2 + c / 3) % 2 == 0,
            5 => r * c % 2 + r * c % 3 == 0, 6 => (r * c % 2 + r * c % 3) % 2 == 0, _ => ((r + c) % 2 + r * c % 3) % 2 == 0,
        };
        void Mask(int m) { for (int r = 0; r < size; r++) for (int c = 0; c < size; c++) if (!taken[r, c] && Flip(m, r, c)) dark[r, c] = !dark[r, c]; }
        int best = 0, least = int.MaxValue;
        for (int m = 0; m < 8; m++) { Mask(m); Format(m); int p = Penalty(dark, size); if (p < least) (best, least) = (m, p); Mask(m); }
        Mask(best); Format(best);
        return dark;
    }

    static int Penalty(bool[,] d, int size)
    {
        int sum = 0, on = 0;
        for (int way = 0; way < 2; way++)
            for (int a = 0; a < size; a++)
            {
                int run = 0; uint last = 0;
                for (int b = 0; b < size; b++)
                {
                    bool x = way == 0 ? d[a, b] : d[b, a];
                    if (b > 0 && x == ((last & 1) != 0)) { if (++run == 5) sum += 3; else if (run > 5) sum++; } else run = 1;
                    last = last << 1 | (x ? 1u : 0);
                    // Looks like a corner mark
                    if (b >= 10 && (last & 0x7FF) is 0x5D0 or 0x05D) sum += 40;
                }
            }
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                if (d[r, c]) on++;
                if (r > 0 && c > 0 && d[r, c] == d[r - 1, c] && d[r, c] == d[r, c - 1] && d[r, c] == d[r - 1, c - 1]) sum += 3;
            }
        return sum + Math.Abs(on * 20 - size * size * 10) / (size * size) * 10;
    }
}
