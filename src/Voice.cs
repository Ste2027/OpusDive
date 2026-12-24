using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Whisper.net;

namespace OpusDive;

/// <summary>Tells speech from room noise by comparing loudness with the quiet and loud parts heard so far.</summary>
sealed class Ear
{
    readonly List<float> _levels = [];
    int _skip = 2; // a microphone fades in: its first blocks are quieter than the room

    /// <summary>Milliseconds since the last block that sounded like speech; -1 before the first one.</summary>
    public int QuietMs { get; private set; } = -1;
    /// <summary>Loudest block so far. A dead or virtual microphone stays near zero.</summary>
    public float Peak { get; private set; }

    public void Feed(float level)
    {
        Peak = Math.Max(Peak, level);
        if (_skip-- > 0) return;
        _levels.Insert(~_levels.BinarySearch(level) is var at and >= 0 ? at : _levels.BinarySearch(level), level);
        float room = _levels[_levels.Count / 5], loud = _levels[_levels.Count * 19 / 20];
        bool heard = loud > 0.003f && loud > room * 1.5f;
        if (heard && level > room + (loud - room) * 0.25f) QuietMs = 0; else if (QuietMs >= 0) QuietMs += 50;
    }
}

/// <summary>
/// Finds phrases in sound that never ends. Loud is relative to the quietest parts of the last 15 s,
/// so a fan or steady music does not count as a voice.
/// </summary>
sealed class Doorman
{
    const int Window = 300;
    readonly Queue<float> _order = [];
    readonly List<float> _sorted = [];
    int _recent; // one bit per block, newest first

    public bool Speaking { get; private set; }
    /// <summary>Silence at the end of the phrase.</summary>
    public int QuietMs { get; private set; }

    public void Feed(float level)
    {
        _order.Enqueue(level);
        int at = _sorted.BinarySearch(level);
        _sorted.Insert(at < 0 ? ~at : at, level);
        if (_order.Count > Window) _sorted.RemoveAt(_sorted.BinarySearch(_order.Dequeue()));
        bool loud = _order.Count > 10 && level > Math.Max(0.003f, _sorted[_sorted.Count / 10] * 2.5f);
        _recent = (_recent << 1 | (loud ? 1 : 0)) & 0x1F;
        if (loud) QuietMs = 0; else QuietMs += 50;
        if (!Speaking && int.PopCount(_recent) >= 3) Speaking = true;
    }

    public void Next() { Speaking = false; _recent = 0; }
}

/// <summary>Records a microphone as 16 kHz mono. The audio stays in memory and is dropped after use.</summary>
sealed unsafe class Mic : IDisposable
{
    const int Rate = 16000, Block = Rate / 20, Buffers = 6; // 50 ms blocks

    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WAVEFORMATEX { public ushort tag, ch; public uint rate, bps; public ushort align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)] struct WAVEHDR { public nint data; public uint len, recorded; public nint user; public uint flags, loops; public nint next, reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WAVEINCAPS { public ushort mid, pid; public uint ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; public uint formats; public ushort ch, reserved; }
    [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCapsW(nuint dev, out WAVEINCAPS caps, int size);
    [DllImport("winmm.dll")] static extern int waveInOpen(out nint h, uint dev, WAVEFORMATEX* f, nint cb, nint inst, uint flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(nint h, WAVEHDR* hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(nint h, WAVEHDR* hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(nint h, WAVEHDR* hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(nint h);
    [DllImport("winmm.dll")] static extern int waveInReset(nint h);
    [DllImport("winmm.dll")] static extern int waveInClose(nint h);

    readonly List<float> _samples = [];
    readonly Thread _thread;
    readonly nint _h;
    volatile bool _stop;

    /// <summary>Loudness of the newest 50 ms, 0 to 1.</summary>
    public volatile float Level;
    readonly Ear _ear = new();
    public int QuietMs => _ear.QuietMs;
    /// <summary>True when the device delivers digital silence: a virtual microphone, or a muted one.</summary>
    public bool Dead => _ear.Peak < 0.00008f;

    /// <summary>The microphone to use, by name because numbers shift when devices come and go. Empty means the Windows default.</summary>
    public static string Chosen { get; private set; } = "";

    static List<string> Names()
    {
        var l = new List<string>();
        for (uint i = 0; i < waveInGetNumDevs(); i++) l.Add(waveInGetDevCapsW(i, out var c, Marshal.SizeOf<WAVEINCAPS>()) == 0 ? c.name : "");
        return l;
    }

    /// <summary>
    /// Use the Windows default when it delivers sound, else the first microphone that does. Headsets for VR and streaming tools
    /// install silent virtual microphones and make them the default. Listens 0.4 s per device; the sound is dropped.
    /// </summary>
    public static string Choose()
    {
        foreach (string name in Names().Prepend(""))
            try
            {
                using var m = new Mic(name);
                Thread.Sleep(400);
                if (!m.Dead) { Chosen = name; return name.Length > 0 ? name : Lang.T("predefinito di Windows", "Windows default"); }
            }
            catch (InvalidOperationException) { }
        Chosen = "";
        return "";
    }

    /// <summary>Set for a microphone that stays open: it keeps one second of sound until somebody speaks.</summary>
    public Doorman? Door { get; }
    /// <summary>Tests: this sound comes in instead of the microphone, at normal speed, then silence.</summary>
    public static float[]? Play { get; set; }

    public Mic(bool open = false) : this(Chosen, open) { }

    Mic(string name, bool open = false)
    {
        if (open) Door = new();
        if (Play is { } sound)
        {
            _thread = new Thread(() => Pretend(sound)) { IsBackground = true };
            _thread.Start();
            return;
        }
        int at = name.Length > 0 ? Names().IndexOf(name) : -1;
        var f = new WAVEFORMATEX { tag = 1, ch = 1, rate = Rate, bps = Rate * 2, align = 2, bits = 16 };
        int e = waveInOpen(out _h, at < 0 ? uint.MaxValue : (uint)at, &f, 0, 0, 0);
        if (e != 0) throw new InvalidOperationException(e is 2 or 6 ? Lang.T("Nessun microfono trovato.", "No microphone found.") : Lang.T($"Microfono non disponibile (errore {e}). Controlla Impostazioni > Privacy > Microfono.", $"Microphone not available (error {e}). Check Settings > Privacy > Microphone."));
        _thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    void Pretend(float[] sound)
    {
        var block = stackalloc short[Block];
        var clock = Stopwatch.StartNew();
        for (int n = 0; !_stop; n++)
        {
            while (clock.ElapsedMilliseconds < n * 50 && !_stop) Thread.Sleep(3);
            for (int i = 0; i < Block; i++) block[i] = (short)(n * Block + i < sound.Length ? sound[n * Block + i] * 32767 : Random.Shared.Next(-4, 5));
            Take(block, Block);
        }
    }

    void Loop()
    {
        var hdr = (WAVEHDR*)NativeMemory.AllocZeroed((nuint)(sizeof(WAVEHDR) * Buffers));
        var data = (short*)NativeMemory.AllocZeroed((nuint)(Block * 2 * Buffers));
        for (int i = 0; i < Buffers; i++)
        {
            hdr[i].data = (nint)(data + i * Block); hdr[i].len = Block * 2;
            waveInPrepareHeader(_h, &hdr[i], sizeof(WAVEHDR)); waveInAddBuffer(_h, &hdr[i], sizeof(WAVEHDR));
        }
        waveInStart(_h);
        for (int at = 0; !_stop;)
        {
            var b = &hdr[at];
            if ((Volatile.Read(ref b->flags) & 1) == 0) { Thread.Sleep(5); continue; }
            Take((short*)b->data, (int)b->recorded / 2);
            b->flags &= ~1u; b->recorded = 0;
            waveInAddBuffer(_h, b, sizeof(WAVEHDR));
            at = (at + 1) % Buffers;
        }
        waveInReset(_h);
        for (int i = 0; i < Buffers; i++) waveInUnprepareHeader(_h, &hdr[i], sizeof(WAVEHDR));
        waveInClose(_h);
        NativeMemory.Free(hdr); NativeMemory.Free(data);
    }

    long _took = Environment.TickCount64;
    /// <summary>Nothing has come in for a while: the PC slept, or the microphone was pulled out.</summary>
    public bool Lost => Environment.TickCount64 - Volatile.Read(ref _took) > 4000;

    void Take(short* s, int n)
    {
        Volatile.Write(ref _took, Environment.TickCount64);
        double sum = 0;
        lock (_samples)
            for (int i = 0; i < n; i++) { float v = s[i] / 32768f; _samples.Add(v); sum += v * v; }
        Level = n > 0 ? (float)Math.Sqrt(sum / n) : 0;
        if (Door == null) { _ear.Feed(Level); return; }
        lock (_samples)
        {
            Door.Feed(Level);
            if (!Door.Speaking && _samples.Count > Rate) _samples.RemoveRange(0, _samples.Count - Rate);
        }
    }

    public int Seconds { get { lock (_samples) return _samples.Count / Rate; } }

    /// <summary>What was recorded so far.</summary>
    public float[] Copy() { lock (_samples) return [.. _samples]; }

    /// <summary>Everything recorded. The microphone closes, unless it is one that stays open: that one waits for the next phrase.</summary>
    public float[] Finish()
    {
        if (Door == null) Dispose();
        lock (_samples)
        {
            float[] all = [.. _samples];
            if (Door != null) { _samples.Clear(); Door.Next(); }
            return all;
        }
    }

    public void Dispose() { _stop = true; _thread.Join(500); }
}

/// <summary>Speech to text on this PC with Whisper, on the graphics card through Vulkan. No audio leaves the computer.</summary>
sealed partial class Voice
{
    const string FileName = "ggml-large-v3-turbo-q5_0.bin", Sha256 = "394221709CD5AD1F40C46E6031CA61BCE88931E6E088C188294C6D5A55FFA7E2";
    const string Source = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + FileName;
    public const long Size = 574041195;
    static readonly string Model = Path.Combine(Home.Folder, "models", FileName);
    readonly Lazy<Task<WhisperFactory>> _factory = new(() => Task.Run(() => WhisperFactory.FromPath(Model)));
    readonly SemaphoreSlim _one = new(1, 1);

    public static bool Installed => File.Exists(Model);
    /// <summary>The speech engine is C++ and needs Microsoft's runtime, which a fresh Windows does not have.</summary>
    public static bool Runtime { get; } = new[] { "msvcp140.dll", "vcruntime140_1.dll", "vcomp140.dll" }.All(f => File.Exists(Path.Combine(Environment.SystemDirectory, f)));

    /// <summary>Fetch the speech model. It takes its place only when every byte is right, so a broken download is never loaded.</summary>
    public static async Task Download(Action<int> percent, CancellationToken ct, string? to = null)
    {
        to ??= Model;
        string part = to + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using var http = new System.Net.Http.HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            using (var answer = await http.GetAsync(Source, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, ct))
            {
                answer.EnsureSuccessStatusCode();
                await using var from = await answer.Content.ReadAsStreamAsync(ct);
                await using var file = File.Create(part);
                var buf = new byte[1 << 17];
                long got = 0; int shown = -1;
                while (true)
                {
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    stall.CancelAfter(30000);
                    int n;
                    try { n = await from.ReadAsync(buf, stall.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException(Lang.T("la connessione si è fermata", "the connection stalled")); }
                    if (n == 0) break;
                    if ((got += n) > Size) throw new IOException(Lang.T("file più grande del previsto", "file larger than expected"));
                    hash.AppendData(buf, 0, n);
                    await file.WriteAsync(buf.AsMemory(0, n), ct);
                    if ((int)(got * 100 / Size) is var p && p != shown) percent(shown = p);
                }
            }
            if (Convert.ToHexString(hash.GetHashAndReset()) != Sha256) throw new IOException(Lang.T("il file scaricato non è quello atteso", "the downloaded file is not the expected one"));
            File.Move(part, to, overwrite: true);
        }
        finally { try { File.Delete(part); } catch (IOException) { } }
    }

    // Whisper invents these phrases when it hears noise.
    [GeneratedRegex(@"^(sottotitoli.*|grazie( per (aver guardato|la visione).*)?|amara\.org.*|thank you\.?|thanks for watching.*|\[.*\]|\(.*\)|\*.*\*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    /// <summary>Load the model and run it once: the first run prepares the graphics card.</summary>
    public async Task Warm() { if (Installed) await Transcribe(new float[16000]); }

    /// <summary>`dictated`: ordinary text, not a request with app names.</summary>
    public async Task<string> Transcribe(float[] audio, bool dictated = false)
    {
        if (!Installed) throw new InvalidOperationException(Lang.T("Manca il modello vocale.", "The speech model is missing."));
        if (!Runtime) throw new InvalidOperationException(Lang.T("Manca Microsoft Visual C++ Redistributable x64. Scaricalo da aka.ms/vs/17/release/vc_redist.x64.exe", "Microsoft Visual C++ Redistributable x64 is missing. Get it from aka.ms/vs/17/release/vc_redist.x64.exe"));
        var factory = await _factory.Value;
        await _one.WaitAsync();
        try
        {
            string lang = Lang.It ? "it" : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is var ui && ui != "it" ? ui : "en";
            await using var p = factory.CreateBuilder().WithLanguage(lang).WithNoContext().WithThreads(6)
                .WithPrompt(dictated ? Lang.T("Ciao, come stai? Ti scrivo per dirti che domani arrivo alle nove.", "Hi, how are you? I am writing to say that I arrive at nine tomorrow.") : Lang.T("Apri Spotify. Cerca su Chrome. Apri WhatsApp, Discord, Steam, YouTube, Blocco note, Esplora file.", "Open Spotify. Search in Chrome. Open WhatsApp, Discord, Steam, YouTube, Notepad, File Explorer.")).Build();
            // Whisper needs at least a second of sound.
            if (audio.Length < 17600) Array.Resize(ref audio, 17600);
            var sb = new StringBuilder();
            // Quiet microphones: bring the loudest moment to a normal level.
            float top = audio.Max(Math.Abs);
            if (top is > 0.001f and < 0.5f) { float gain = Math.Min(0.5f / top, 20); audio = Array.ConvertAll(audio, v => v * gain); }
            await foreach (var s in p.ProcessAsync(audio)) sb.Append(s.Text);
            string text = sb.ToString().Trim();
            return Noise().IsMatch(text.TrimEnd('.', '!', ' ')) ? "" : text;
        }
        finally { _one.Release(); }
    }

    /// <summary>Is there a voice in it? On plain noise Whisper makes sentences up, and here a sentence is a command.</summary>
    public static bool HasSpeech(float[] audio) => Quiet(audio) >= 0;

    /// <summary>Milliseconds of silence at the end; -1 when there is no voice at all.</summary>
    public static int Quiet(float[] audio)
    {
        var ear = new Ear();
        for (int i = 0; i + 800 <= audio.Length; i += 800) ear.Feed((float)Math.Sqrt(audio.AsSpan(i, 800).ToArray().Average(v => v * v)));
        return ear.QuietMs;
    }

    /// <summary>Read a 16 kHz mono 16-bit WAV file (tests).</summary>
    public static float[] ReadWav(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        int at = 12;
        while (Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4);
        int n = Math.Min(BitConverter.ToInt32(b, at + 4), b.Length - at - 8) / 2;
        var f = new float[n];
        for (int i = 0; i < n; i++) f[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f;
        return f;
    }
}
