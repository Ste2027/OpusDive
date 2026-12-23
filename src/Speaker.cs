using System.IO;
using System.Media;
using System.Text.RegularExpressions;
using Windows.Media.SpeechSynthesis;

namespace OpusDive;

/// <summary>Reads answers aloud with a voice that Windows already has. Nothing leaves the PC. Off until the user switches it on.</summary>
static partial class Speaker
{
    const int Most = 700; // about 45 s; the rest is on the screen

    static readonly object Lock = new();
    static SoundPlayer? _player;
    static int _turn;
    static long _until;

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Link();
    [GeneratedRegex(@"[*_`#|<>{}\[\]\\]+")]
    private static partial Regex Mark();

    /// <summary>Is a voice to be heard now, or was it a moment ago? An open microphone must not take it for the user.</summary>
    public static bool Talking => Environment.TickCount64 < Volatile.Read(ref _until) + 400;

    /// <summary>What is worth hearing: no addresses, no signs, and no more than a listener wants, cut at the end of a sentence.</summary>
    public static string Aloud(string text)
    {
        text = Mark().Replace(Link().Replace(text, Lang.T("indirizzo web", "web address")), " ");
        text = Regex.Replace(Regex.Replace(text, @"\s*\n\s*", ". "), @"([.!?:;,])\s*\.", "$1");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Length <= Most) return text;
        int end = text.LastIndexOfAny(['.', '!', '?'], Most);
        return end > Most / 3 ? text[..(end + 1)] : text[..Most];
    }

    /// <summary>The voice for the language of the program; null when Windows has none.</summary>
    static VoiceInformation? Voice()
    {
        string lang = Lang.It ? "it" : "en";
        var fit = SpeechSynthesizer.AllVoices.Where(v => v.Language.StartsWith(lang, StringComparison.OrdinalIgnoreCase)).ToList();
        return fit.FirstOrDefault(v => v.Id == SpeechSynthesizer.DefaultVoice?.Id) ?? fit.FirstOrDefault();
    }

    public static bool Available { get { try { return Voice() != null; } catch (Exception) { return false; } } }

    /// <summary>The sound as a WAV file, and how long it lasts.</summary>
    public static async Task<(byte[] Wav, int Ms)> Make(string text)
    {
        using var s = new SpeechSynthesizer { Voice = Voice() ?? throw new InvalidOperationException(Lang.T("Windows non ha una voce italiana. Aggiungila in Impostazioni, Ora e lingua, Voce.", "Windows has no English voice. Add one in Settings, Time and language, Speech.")) };
        using var stream = await s.SynthesizeTextToStreamAsync(text);
        using var from = stream.AsStreamForRead();
        using var to = new MemoryStream();
        await from.CopyToAsync(to);
        byte[] wav = to.ToArray();
        int perSecond = wav.Length > 44 ? BitConverter.ToInt32(wav, 28) : 0;
        return (wav, perSecond > 0 ? (int)((wav.Length - 44) * 1000L / perSecond) : 0);
    }

    /// <summary>Read it aloud; what was being read stops. Does nothing when switched off.</summary>
    public static async Task Say(string text)
    {
        if (!Settings.Speak) return;
        int mine;
        lock (Lock) { Hush(); mine = _turn; }
        text = Aloud(text);
        if (text.Length == 0) return;
        var (wav, ms) = await Task.Run(() => Make(text));
        lock (Lock)
        {
            if (mine != _turn) return; // stopped before it began
            _player = new SoundPlayer(new MemoryStream(wav));
            _player.Play();
            Volatile.Write(ref _until, Environment.TickCount64 + ms);
        }
    }

    /// <summary>Be quiet at once.</summary>
    public static void Hush()
    {
        lock (Lock)
        {
            _turn++;
            if (_player == null) return;
            _player.Stop();
            _player.Dispose();
            _player = null;
            Volatile.Write(ref _until, Math.Min(_until, Environment.TickCount64));
        }
    }
}
