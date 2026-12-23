using System.Diagnostics;

namespace OpusDive;

/// <summary>
/// Keeps an eye on one window for as long as it takes, and tells when something in it changes, so Claude need not look again and again.
/// What moves from the start, such as a spinner, a caret or a running video, does not count. It knows only pixels and time, so it can be tested without a screen.
/// </summary>
sealed class Lookout(int w, int h)
{
    const int Cell = 8, Learn = 1500;
    readonly int _cols = (w + Cell - 1) / Cell, _rows = (h + Cell - 1) / Cell;
    uint[]? _first;
    bool[] _restless = [], _before = [];
    double _start, _calm = -1;
    int _hits;

    /// <summary>The cells that changed, once something did.</summary>
    public (int L, int T, int R, int B)? Found { get; private set; }

    static int Far(uint a, uint b) => Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a & 255) - (int)(b & 255));

    /// <summary>One look; true when something has changed and come to rest, or goes on for more than two seconds.</summary>
    public bool See(uint[] px, double ms)
    {
        if (_first == null) { (_first, _start, _restless, _before) = (px, ms, new bool[_cols * _rows], new bool[_cols * _rows]); return false; }
        var count = new int[_cols * _rows];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) if (px[y * w + x] != _first[y * w + x] && Far(px[y * w + x], _first[y * w + x]) > 50) count[y / Cell * _cols + x / Cell]++;
        var now = count.Select(n => n >= 4).ToArray();
        if (ms - _start < Learn)
        {
            // Also the cells around: what moves will come there next.
            for (int i = 0; i < now.Length; i++)
                if (now[i])
                    for (int r = Math.Max(0, i / _cols - 1); r <= Math.Min(_rows - 1, i / _cols + 1); r++)
                        for (int c = Math.Max(0, i % _cols - 1); c <= Math.Min(_cols - 1, i % _cols + 1); c++) _restless[r * _cols + c] = true;
            return false;
        }
        var cells = Enumerable.Range(0, now.Length).Where(i => now[i] && !_restless[i]).ToList();
        bool same = true;
        for (int i = 0; i < now.Length; i++) if (now[i] != _before[i] && !_restless[i]) { same = false; break; }
        _before = now;
        if (cells.Count == 0) { (_hits, _calm) = (0, -1); return false; } // a flicker, gone again
        if (++_hits < 2) { _calm = ms; return false; }
        Found = (cells.Min(i => i % _cols) * Cell, cells.Min(i => i / _cols) * Cell, Math.Min(w, (cells.Max(i => i % _cols) + 1) * Cell), Math.Min(h, (cells.Max(i => i / _cols) + 1) * Cell));
        return same || ms - _calm > 2000;
    }

    /// <summary>Which part of the window it was, in words.</summary>
    public string Where()
    {
        if (Found is not { } f) return "";
        if (f.R - f.L > w * 0.7 && f.B - f.T > h * 0.7) return "all over it";
        double x = (f.L + f.R) / 2.0 / w, y = (f.T + f.B) / 2.0 / h;
        string s = $"{(y < 0.34 ? "top" : y > 0.66 ? "bottom" : "")} {(x < 0.34 ? "left" : x > 0.66 ? "right" : "")}".Trim();
        return s.Length == 0 ? "in the middle" : "at the " + s;
    }
}
