using System.Runtime.InteropServices;
using System.Text;

namespace OpusDive;

/// <summary>Win32 calls: input injection, windows, screen capture, hooks.</summary>
static unsafe class Native
{
    public const nuint OurTag = 0xC1A0D1FE; // marks injected input so the hook can tell it from the user's

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public readonly int W => R - L; public readonly int H => B - T; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public nuint extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public nuint extra; }
    [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int size; public RECT mon, work; public uint flags; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT* p, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(nint h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern nint GetWindow(nint h, uint what);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, char* buf, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, char* buf, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint m, ref MONITORINFO i);
    delegate bool EnumProc(nint h, nint l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, nint l);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h, int attr, out int v, int size);
    [DllImport("user32.dll")] public static extern int GetWindowLongW(nint h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLongW(nint h, int i, int v);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(nint h, uint a);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint flags);

    [DllImport("user32.dll")] public static extern nint GetDC(nint h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint o);
    [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(nint dc, int m);
    [DllImport("gdi32.dll")] public static extern bool StretchBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] public static extern nint CreateDIBSection(nint dc, BITMAPINFOHEADER* bi, uint usage, out byte* bits, nint sec, uint off);
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int size, w, h; public short planes, bpp; public int comp, img, xp, yp, used, imp; }

    public delegate nint HookProc(int code, nint w, nint l);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetWindowsHookExW(int id, HookProc p, nint mod, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? n);
    [StructLayout(LayoutKind.Sequential)] public struct KBDLL { public uint vk, scan, flags, time; public nuint extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MSLL { public POINT pt; public uint data, flags, time; public nuint extra; }

    static INPUT Mouse(uint flags, int dx = 0, int dy = 0, int data = 0) =>
        new() { type = 0, u = new UNION { mi = new MOUSEINPUT { dx = dx, dy = dy, data = (uint)data, flags = flags, extra = OurTag } } };
    static INPUT Key(ushort vk, ushort scan, uint flags) =>
        new() { type = 1, u = new UNION { ki = new KEYBDINPUT { vk = vk, scan = scan, flags = flags, extra = OurTag } } };

    static void Send(ReadOnlySpan<INPUT> s)
    {
        fixed (INPUT* p = s)
            if (SendInput((uint)s.Length, p, sizeof(INPUT)) != s.Length)
                throw new InvalidOperationException("Windows refused the input. The target window may run as administrator.");
        _sent = Environment.TickCount64;
    }

    static INPUT MoveTo(int x, int y)
    {
        int l = GetSystemMetrics(76), t = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
        static int Norm(int v, int o, int span) => (int)Math.Clamp(Math.Round((v - o) * 65535.0 / Math.Max(1, span - 1)), 0, 65535);
        return Mouse(0x0001 | 0x8000 | 0x4000, Norm(x, l, w), Norm(y, t, h));
    }

    public static void Click(int x, int y, string button = "left", int count = 1, string held = "")
    {
        var (down, up) = button switch { "right" => (0x8u, 0x10u), "middle" => (0x20u, 0x40u), _ => (0x2u, 0x4u) };
        var list = new List<INPUT> { MoveTo(x, y) };
        ushort key = held switch { "ctrl" => 0xA2, "shift" => 0xA0, _ => 0 };
        if (key != 0) list.Insert(0, Vk(key, false));
        for (int i = 0; i < count; i++) { list.Add(Mouse(down)); list.Add(Mouse(up)); }
        if (key != 0) list.Add(Vk(key, true)); // all in one go, so the key cannot stay down
        Send(CollectionsMarshal.AsSpan(list));
    }

    /// <summary>Move the pointer to a point in about `ms`, slower at both ends. Ends early when the user takes the mouse.</summary>
    public static void Glide(int x, int y, int ms, CancellationToken ct)
    {
        var (fromX, fromY) = Cursor();
        if (fromX == x && fromY == y) return;
        for (var sw = System.Diagnostics.Stopwatch.StartNew(); !ct.IsCancellationRequested; Thread.Sleep(8))
        {
            double p = Math.Min(1, sw.Elapsed.TotalMilliseconds / ms), e = p * p * (3 - 2 * p);
            Send([MoveTo((int)Math.Round(fromX + (x - fromX) * e), (int)Math.Round(fromY + (y - fromY) * e))]);
            if (p >= 1) return;
        }
    }

    /// <summary>Drag through all points. The button is released even when a stop comes in between.</summary>
    public static void Drag(IReadOnlyList<(int X, int Y)> p, CancellationToken ct)
    {
        Send([MoveTo(p[0].X, p[0].Y), Mouse(0x2)]);
        try
        {
            for (int i = 1; i < p.Count; i++)
            {
                // Two points only: a few steps on the way, or apps do not notice that it is a drag.
                int steps = p.Count == 2 ? 8 : 1;
                for (int k = 1; k <= steps && !ct.IsCancellationRequested; k++)
                {
                    Thread.Sleep(steps > 1 ? 8 : 3);
                    Send([MoveTo(p[i - 1].X + (p[i].X - p[i - 1].X) * k / steps, p[i - 1].Y + (p[i].Y - p[i - 1].Y) * k / steps)]);
                }
            }
            if (p.Count > 2) Thread.Sleep(15);
        }
        finally { Send([Mouse(0x4)]); }
    }

    /// <summary>Moves the pointer without a click.</summary>
    public static void Point(int x, int y) => Send([MoveTo(x, y)]);
    public static void Wheel(int x, int y, int notches) => Send([MoveTo(x, y), Mouse(0x0800, data: notches * 120)]);

    /// <summary>Press a chord: modifiers down in order, released in reverse even when a send fails.</summary>
    public static void Chord(IReadOnlyList<ushort> vks)
    {
        var list = new List<INPUT>();
        foreach (var vk in vks) list.Add(Vk(vk, false));
        for (int i = vks.Count - 1; i >= 0; i--) list.Add(Vk(vks[i], true));
        Send(CollectionsMarshal.AsSpan(list));
    }

    /// <summary>Move the mouse by an amount, in small steps: this turns the camera in games that capture the pointer.</summary>
    public static void Turn(int dx, int dy, CancellationToken ct)
    {
        int n = Math.Clamp(Math.Max(Math.Abs(dx), Math.Abs(dy)) / 25, 1, 60);
        for (int i = 1, x = 0, y = 0; i <= n && !ct.IsCancellationRequested; i++)
        {
            int tx = dx * i / n, ty = dy * i / n;
            Send([Mouse(0x1, tx - x, ty - y)]);
            (x, y) = (tx, ty);
            Thread.Sleep(4);
        }
    }

    public static (int X, int Y) Cursor() { GetCursorPos(out var p); return (p.X, p.Y); }
    [DllImport("user32.dll")] static extern nint WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint h, uint flags);
    /// <summary>The top window that a click at this point would reach.</summary>
    public static nint WindowAt(int x, int y) => GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2);

    static INPUT Vk(ushort vk, bool up)
    {
        if (vk == 1) return Mouse(up ? 0x4u : 0x2u); // lmb
        if (vk == 2) return Mouse(up ? 0x10u : 0x8u); // rmb
        uint f = up ? 2u : 0u;
        if (vk is 0x2D or 0x2E or >= 0x21 and <= 0x28 or 0x5B or 0x5C or 0xA3 or 0xA5) f |= 1;
        return Key(vk, (ushort)MapVirtualKeyW(vk, 0), f);
    }

    /// <summary>One key down or up, for players that keep their own time.</summary>
    public static void Press(ushort vk, bool up) => Send([Vk(vk, up)]);

    /// <summary>A click that lasts longer than one frame of a game.</summary>
    public static void Tap(int x, int y)
    {
        Send([MoveTo(x, y), Mouse(0x2)]);
        Thread.Sleep(12);
        Send([Mouse(0x4)]);
    }

    /// <summary>Hold keys down for a while, as games need. They are released even when the user stops.</summary>
    public static void Hold(IReadOnlyList<ushort> vks, int ms, CancellationToken ct)
    {
        try
        {
            foreach (var vk in vks) Send([Vk(vk, false)]);
            ct.WaitHandle.WaitOne(ms);
        }
        finally { for (int i = vks.Count - 1; i >= 0; i--) Send([Vk(vks[i], true)]); }
    }

    [StructLayout(LayoutKind.Sequential)] struct FocusInfo { public int Size; public uint Flags; public nint Active, Focus, Capture, Menu, Move, Caret; public RECT Box; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref FocusInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint SendMessageTimeoutW(nint h, uint msg, nint w, string l, uint flags, uint ms, out nint result);
    static long _sent; // when the last key or click went out

    /// <summary>
    /// The text fields of Windows itself take a whole text at once, at the cursor, as if pasted, and it can be undone. Typed fast, letters go wrong there:
    /// the new Notepad spoiled 20 of 20 texts of 100 letters. False when the field in use is of another kind.
    /// </summary>
    static bool Insert(string text)
    {
        var info = new FocusInfo { Size = Marshal.SizeOf<FocusInfo>() };
        nint front = GetForegroundWindow();
        if (text.Length == 0 || !GetGUIThreadInfo(GetWindowThreadProcessId(front, out _), ref info) || info.Focus == 0) return false;
        string kind = Class(info.Focus);
        bool rich = kind.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);
        if (!rich && kind != "Edit") return false;
        long style = GetWindowLongW(info.Focus, -16);
        const int Multiline = 0x4, Password = 0x20, ReadOnly = 0x800, WantReturn = 0x1000;
        if ((style & (Password | ReadOnly)) != 0) return false;
        // Enter may mean "send" or "OK" here: then it has to be a key.
        if (text.AsSpan().ContainsAny('\n', '\t') && !(kind == "RichEditD2DPT" || (style & Multiline) != 0 && (style & WantReturn) != 0)) return false;
        // The message overtakes keys that the program has not seen yet, such as ctrl+a: give it time for them.
        if (Environment.TickCount64 - _sent < 1500) Drain(info.Focus);
        if (GetForegroundWindow() != front) return false;
        return SendMessageTimeoutW(info.Focus, 0xC2, 1, text.ReplaceLineEndings("\r\n"), 2, 3000, out _) != 0 || Marshal.GetLastWin32Error() == 1460; // too late, but it will arrive: not a second time with keys
    }

    [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")] static extern uint CurrentThread();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    /// <summary>Wait until the program has taken every key sent so far: a key without a meaning goes last, and when it counts as pressed there, all before it are done.</summary>
    static void Drain(nint window)
    {
        const ushort Nothing = 0xE8;
        uint me = CurrentThread(), other = GetWindowThreadProcessId(window, out _);
        if (!AttachThreadInput(me, other, true)) { Thread.Sleep(80); return; }
        try
        {
            Send([Key(Nothing, 0, 0)]);
            for (var sw = System.Diagnostics.Stopwatch.StartNew(); GetKeyState(Nothing) >= 0 && sw.ElapsedMilliseconds < 1500;) Thread.Sleep(2);
        }
        finally { Send([Key(Nothing, 0, 2)]); AttachThreadInput(me, other, false); }
        Thread.Sleep(15);
    }

    /// <summary>WPF programs get each letter as a finished character, which they never mix up. Enter and Tab stay keys.</summary>
    static bool Letters(string text, CancellationToken ct)
    {
        var info = new FocusInfo { Size = Marshal.SizeOf<FocusInfo>() };
        nint front = GetForegroundWindow();
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(front, out _), ref info) || info.Focus == 0 || !Class(info.Focus).StartsWith("HwndWrapper[", StringComparison.Ordinal)) return false;
        bool key = Environment.TickCount64 - _sent < 1500;
        int row = 0;
        foreach (char c in text)
        {
            if (c == '\r') continue;
            // Letters overtake keys, never the other way round; and a program keeps no more than 10,000 of them.
            if (key || ++row % 2000 == 0) { Drain(info.Focus); key = false; }
            if (ct.IsCancellationRequested || GetForegroundWindow() != front) return true;
            if (c is '\n' or '\t') { ushort vk = c == '\n' ? (ushort)0x0D : (ushort)0x09; Send([Vk(vk, false), Vk(vk, true)]); key = true; }
            else PostMessageW(info.Focus, 0x102, c, 1);
        }
        return true;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanExW(char c, nint layout);

    /// <summary>The keys for a letter on this keyboard, Shift, Ctrl and Alt first. Null when no key makes it.</summary>
    internal static ushort[]? KeysOf(char c, nint layout = 0)
    {
        if (c == '\n') return [0x0D];
        if (c == '\t') return [0x09];
        short k = VkKeyScanExW(c, layout == 0 ? GetKeyboardLayout(0) : layout);
        if (k == -1) return null;
        int with = k >> 8 & 255;
        List<ushort> keys = [];
        if ((with & 1) != 0) keys.Add(0x10);
        if ((with & 2) != 0) keys.Add(0x11);
        if ((with & 4) != 0) keys.Add(0x12);
        keys.Add((ushort)(k & 255));
        return with > 7 ? null : [.. keys];
    }

    /// <summary>Blender reads the keys themselves and overlooks letters sent as letters, so there every letter is a key press.</summary>
    static bool Keys(string text, CancellationToken ct)
    {
        nint front = GetForegroundWindow();
        if (Class(front) != "GHOST_WindowClass") return false;
        nint layout = GetKeyboardLayout(GetWindowThreadProcessId(front, out _));
        foreach (char c in text)
        {
            if (ct.IsCancellationRequested) return true;
            if (c == '\r') continue;
            if (KeysOf(c, layout) is { } keys) Send([.. keys.Select(k => Vk(k, false)), .. keys.Reverse().Select(k => Vk(k, true))]);
            else Send([Key(0, c, 4), Key(0, c, 4 | 2)]);
            Thread.Sleep(6);
        }
        return true;
    }

    public static void Type(string text, CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested || Insert(text) || Letters(text, ct) || Keys(text, ct)) return;
        // Fast letters come out twice or not at all in some programs, about one of 280 in WPF ones. Browsers take them well.
        bool browser = IsBrowser(ProcessName(GetForegroundWindow()));
        for (int at = 0; at < text.Length && !ct.IsCancellationRequested; at += 64)
        {
            var list = new List<INPUT>(130);
            foreach (char c in text.AsSpan(at, Math.Min(64, text.Length - at)))
            {
                if (c == '\r') continue;
                if (c is '\n' or '\t') { ushort vk = c == '\n' ? (ushort)0x0D : (ushort)0x09; list.Add(Vk(vk, false)); list.Add(Vk(vk, true)); }
                else { list.Add(Key(0, c, 4)); list.Add(Key(0, c, 4 | 2)); }
                if (browser) continue;
                Send(CollectionsMarshal.AsSpan(list));
                list.Clear();
                for (var sw = System.Diagnostics.Stopwatch.StartNew(); sw.Elapsed.TotalMilliseconds < 2;) Thread.SpinWait(200);
            }
            if (list.Count > 0) Send(CollectionsMarshal.AsSpan(list));
            if (text.Length > 64) Thread.Sleep(4);
        }
    }

    public static string Title(nint h) { char* b = stackalloc char[512]; int n = GetWindowTextW(h, b, 512); return new string(b, 0, n); }
    public static string Class(nint h) { char* b = stackalloc char[256]; int n = GetClassNameW(h, b, 256); return new string(b, 0, n); }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<(nint, uint), string> Processes = new();

    [DllImport("user32.dll", SetLastError = true)] static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(nint h);
    /// <summary>The PC is locked, or Windows asks for a permission: no program can press keys there.</summary>
    public static bool Locked { get { nint d = OpenInputDesktop(0, false, 0x0100); if (d == 0) return true; CloseDesktop(d); return false; } }

    static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "brave", "msedge", "firefox", "opera", "vivaldi", "chromium", "arc", "zen", "librewolf", "waterfox" };
    public static bool IsBrowser(string process) => Browsers.Contains(process);

    /// <summary>Process name of the browser that opens web addresses. Empty when Windows does not say.</summary>
    public static string DefaultBrowser
    {
        get
        {
            const string choice = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\http\UserChoice";
            if (Microsoft.Win32.Registry.GetValue(choice, "ProgId", null) is not string id) return "";
            string command = Microsoft.Win32.Registry.GetValue($@"HKEY_CLASSES_ROOT\{id}\shell\open\command", "", null) as string ?? "";
            int end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return end < 0 ? "" : System.IO.Path.GetFileName(command[..end].Trim('"'));
        }
    }

    public static string ProcessName(nint h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        if (Processes.TryGetValue((h, pid), out string? known)) return known;
        string name = ReadProcessName(h);
        if (Processes.Count > 500) Processes.Clear();
        if (name.Length > 0) Processes[(h, pid)] = name;
        return name;
    }

    /// <summary>Every window that can show something on the screen, with or without a title.</summary>
    public static List<nint> Visible()
    {
        var found = new List<nint>();
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && !IsIconic(h) && !(DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0)) found.Add(h);
            return true;
        }, 0);
        return found;
    }

    /// <summary>Does a window of another program lie over this one?</summary>
    public static bool Covered(nint h)
    {
        if (!GetWindowRect(h, out var me)) return false;
        // 3: the next window above.
        int guard = 0;
        for (nint up = GetWindow(h, 3); up != 0 && guard++ < 2000; up = GetWindow(up, 3))
        {
            if (!IsWindowVisible(up) || IsIconic(up) || !GetWindowRect(up, out var r)) continue;
            if (r.L >= me.R || r.R <= me.L || r.T >= me.B || r.B <= me.T) continue;
            GetWindowThreadProcessId(up, out uint pid);
            if (pid == Environment.ProcessId || DwmGetWindowAttribute(up, 14, out int cloaked, 4) == 0 && cloaked != 0) continue;
            return true;
        }
        return false;
    }

    /// <summary>Above all other windows, also those that ask to stay on top, without taking the keyboard.</summary>
    public static void Raise(nint h) => SetWindowPos(h, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);

    /// <summary>The program inside a frame of Windows, such as "SystemSettings"; "" for ordinary windows.</summary>
    public static string Hosted(nint h) => Class(h) == "ApplicationFrameWindow" && FindWindowExW(h, 0, "Windows.UI.Core.CoreWindow", null) is not 0 and var inner ? ReadProcessName(inner) : "";

    static string ReadProcessName(nint h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; } catch { return ""; }
    }

    public static List<(nint Handle, string Title)> Windows()
    {
        var found = new List<(nint, string)>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            string t = Title(h);
            if (t.Length == 0 || Class(h) is "Progman" or "WorkerW") return true;
            if ((GetWindowLongW(h, -20) & 0x80) != 0) return true;                       // tool windows
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            found.Add((h, t));
            return true;
        }, 0);
        return found;
    }

    public static void Maximize(nint h) => ShowWindow(h, 3);

    public static bool Activate(nint h)
    {
        if (IsIconic(h)) ShowWindow(h, 9);
        if (GetForegroundWindow() == h) return true;
        // Windows lets a process take the foreground right after it sent input: tap an unassigned key.
        Send([Key(0xFF, 0, 0), Key(0xFF, 0, 2)]);
        SetForegroundWindow(h);
        BringWindowToTop(h);
        for (int i = 0; i < 30 && GetForegroundWindow() != h; i++) Thread.Sleep(5);
        return GetForegroundWindow() == h;
    }

    [DllImport("user32.dll")] static extern bool ClientToScreen(nint h, ref POINT p);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? cls, string? title);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint h);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    /// <summary>Where the content of a window begins on the screen, and its scaling.</summary>
    public static (int X, int Y, double Zoom) Client(nint h) { var p = new POINT(); nint page = FindWindowExW(h, 0, "Chrome_RenderWidgetHostHWND", null); ClientToScreen(page != 0 ? page : h, ref p); return (p.X, p.Y, GetDpiForWindow(h) / 96.0); }
    public static void Close(nint h) => PostMessageW(h, 0x10, 0, 0);


    /// <summary>What a window shows, without title bar; in a browser only the page.</summary>
    public static RECT Inside(nint h)
    {
        nint page = FindWindowExW(h, 0, "Chrome_RenderWidgetHostHWND", null);
        var m = MonitorOf(h);
        if (page != 0 && GetWindowRect(page, out var p) && p.W > 100 && p.H > 100) return Within(p);
        var o = new POINT();
        if (!GetClientRect(h, out var c) || !ClientToScreen(h, ref o) || c.W < 80 || c.H < 60) return m;
        return Within(new RECT { L = o.X, T = o.Y, R = o.X + c.W, B = o.Y + c.H });
        RECT Within(RECT r) => new() { L = Math.Max(r.L, m.L), T = Math.Max(r.T, m.T), R = Math.Min(r.R, m.R), B = Math.Min(r.B, m.B) };
    }

    /// <summary>The part of the screen that the front window covers: what moves elsewhere does not matter to the task.</summary>
    public static RECT FrontArea()
    {
        nint h = GetForegroundWindow();
        var m = MonitorOf(h);
        if (h == 0 || !GetWindowRect(h, out var w)) return m;
        var r = new RECT { L = Math.Max(w.L, m.L), T = Math.Max(w.T, m.T), R = Math.Min(w.R, m.R), B = Math.Min(w.B, m.B) };
        return r.W < 80 || r.H < 60 ? m : r;
    }

    /// <summary>
    /// The inside of the front window. Its outer rectangle has a see-through border and round corners: what moves behind the window shows there
    /// and must not count as movement in it.
    /// </summary>
    public static RECT FrontInside()
    {
        const int Corner = 8;
        nint h = GetForegroundWindow();
        var area = FrontArea();
        var o = new POINT();
        if (h == 0 || !GetClientRect(h, out var c) || !ClientToScreen(h, ref o)) return area;
        var r = new RECT { L = Math.Max(o.X, area.L) + Corner, T = Math.Max(o.Y, area.T) + Corner, R = Math.Min(o.X + c.R, area.R) - Corner, B = Math.Min(o.Y + c.B, area.B) - Corner };
        return r.W < 80 || r.H < 60 ? area : r;
    }

    [DllImport("user32.dll")] static extern nint MonitorFromPoint(POINT p, uint flags);
    /// <summary>The monitor at a point, or the nearest one.</summary>
    public static RECT MonitorAt(int x, int y)
    {
        var mi = new MONITORINFO { size = sizeof(MONITORINFO) };
        GetMonitorInfoW(MonitorFromPoint(new POINT { X = x, Y = y }, 2), ref mi);
        return mi.mon;
    }

    /// <summary>Let go of Ctrl for the apps although the user still holds it: with Ctrl down, typed text would turn into shortcuts.</summary>
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte* state, char* text, int size, uint flags, nint layout);

    /// <summary>The letters a key stands for in the keyboard layout of the window in front; empty for keys that write nothing.</summary>
    public static string Letters(uint vk, uint scan, bool shift, bool altGr)
    {
        byte* state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        if (shift) state[0x10] = state[0xA0] = 0x80;
        if (altGr) state[0x11] = state[0x12] = state[0xA2] = state[0xA5] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
        char* text = stackalloc char[8];
        // Flag 4 leaves the accent that a dead key keeps waiting in the app alone.
        int n = ToUnicodeEx(vk, scan, state, text, 8, 4, GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _)));
        return n > 0 && !char.IsControl(text[0]) ? new string(text, 0, n) : "";
    }

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool IsWindow(nint h);
    public static bool Exists(nint h) => IsWindow(h);
    /// <summary>Pressed since the last time this was asked, even if only for a moment.</summary>
    public static bool Struck(int vk) => (GetAsyncKeyState(vk) & 1) != 0;
    /// <summary>Is this one of OpusDive's own windows?</summary>
    public static bool Mine(nint h) { GetWindowThreadProcessId(h, out uint pid); return pid == (uint)Environment.ProcessId; }
    public static bool Down(int vk) => GetAsyncKeyState(vk) < 0;

    /// <summary>Is a key of the shortcut still down? Text typed now would turn into shortcuts.</summary>
    public static bool Held(Shortcut s) => s.Modifiers.Append((ushort)s.Key).Any(k => k != 0 && GetAsyncKeyState(k) < 0);

    /// <summary>Let go of the held modifier keys in the eyes of the other apps.</summary>
    public static void Free(Shortcut s)
    {
        // Alt let go on its own opens the menu of the app in front; an unused key in between prevents that.
        var keys = new List<INPUT>();
        if (s.HasAlt) { keys.Add(Vk(0xE8, false)); keys.Add(Vk(0xE8, true)); }
        foreach (ushort k in s.Modifiers) keys.Add(Vk(k, true));
        if (keys.Count > 0) Send(CollectionsMarshal.AsSpan(keys));
    }

    /// <summary>Does the front window fill its whole screen, as a game or a film does? The desktop does too, and does not count.</summary>
    public static bool FullScreen()
    {
        nint h = GetForegroundWindow();
        if (h == 0 || !GetWindowRect(h, out var r) || ProcessName(h).Equals("explorer", StringComparison.OrdinalIgnoreCase)) return false;
        var m = MonitorOf(h);
        return r.L <= m.L && r.T <= m.T && r.R >= m.R && r.B >= m.B;
    }

    public static RECT MonitorOf(nint h) => Bounds(MonitorFromWindow(h, 2));
    /// <summary>The screen that Windows calls the main one.</summary>
    public static RECT MainMonitor() => Bounds(MonitorFromWindow(0, 1));
    static RECT Bounds(nint monitor)
    {
        var mi = new MONITORINFO { size = sizeof(MONITORINFO) };
        GetMonitorInfoW(monitor, ref mi);
        return mi.mon;
    }
}
