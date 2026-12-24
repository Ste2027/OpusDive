using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace OpusDive;

/// <summary>The loudness of single programs, as the volume mixer of Windows shows it, and what is playing. No window comes to the front for it.</summary>
static class AppSound
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator;
    // The order of the methods is the interface; the unused ones only keep the places.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { void EnumAudioEndpoints(int flow, uint states, out IDevices devices); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { void GetCount(out uint n); void Item(uint i, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { void Activate(ref Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object made); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { void GetControl(); void GetVolume(); void GetSessionEnumerator(out ISessions sessions); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object session); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        void GetState(out int state); void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath(); void GetGroup(); void SetGroup(); void Register(); void Unregister();
        void GetId(); void GetInstanceId(); void GetProcessId(out uint pid); [PreserveSig] int IsSystemSounds();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ILoudness
    {
        void SetLevel(float level, nint context); void GetLevel(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, nint context); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    sealed record Voice(string Process, string Title, ILoudness Loud);

    static List<Voice> All()
    {
        var found = new List<Voice>();
        ((IEnumerator)new Enumerator()).EnumAudioEndpoints(0, 1, out var devices);
        devices.GetCount(out uint many);
        for (uint d = 0; d < many; d++)
        {
            devices.Item(d, out var device);
            var id = typeof(IManager).GUID;
            ISessions sessions; int n;
            try { device.Activate(ref id, 23, 0, out object made); ((IManager)made).GetSessionEnumerator(out sessions); sessions.GetCount(out n); }
            catch (COMException) { continue; }
            for (int i = 0; i < n; i++)
            {
                try
                {
                    sessions.GetSession(i, out object o);
                    var s = (ISession)o;
                    s.GetState(out int state);
                    s.GetProcessId(out uint pid);
                    if (state == 2 || pid == 0 || s.IsSystemSounds() == 0) continue; // ended, or the sounds of Windows itself
                    using var p = Process.GetProcessById((int)pid);
                    found.Add(new(p.ProcessName, p.MainWindowTitle, (ILoudness)o));
                }
                catch (Exception e) when (e is COMException or ArgumentException or InvalidOperationException or InvalidCastException) { }
            }
        }
        return found;
    }

    /// <summary>Which of these programs is meant? By its own name first, then by the title of its window: Minecraft runs as "javaw".</summary>
    internal static List<int> Which(string said, IReadOnlyList<(string Process, string Title)> open)
    {
        static string Bare(string s) => string.Concat(s.ToLowerInvariant().Where(char.IsLetterOrDigit));
        string want = Bare(said);
        if (want.Length < 2) return [];
        List<int> By(Func<(string Process, string Title), bool> fits) => [.. Enumerable.Range(0, open.Count).Where(i => fits(open[i]))];
        var hit = By(o => Bare(o.Process) == want);
        if (hit.Count == 0) hit = By(o => want.Length >= 3 && Bare(o.Process).StartsWith(want));
        if (hit.Count == 0) hit = By(o => want.Length >= 4 && Bare(o.Title).Contains(want));
        // One program, though it may play through several channels.
        return hit.Count > 0 && hit.Select(i => open[i].Process).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? hit : [];
    }

    /// <summary>`how`: "30" sets, "+15" and "-15" change, "mute" and "unmute". Returns what it is now.</summary>
    public static string Set(string app, string how)
    {
        var all = All();
        var hit = Which(app, [.. all.Select(v => (v.Process, v.Title))]);
        if (hit.Count == 0)
            throw new InvalidOperationException(Lang.T($"«{app}» non sta usando l'audio. Lo usano: ", $"\"{app}\" is not using sound. These are: ")
                + (all.Count == 0 ? Lang.T("nessuno", "none") : string.Join(", ", all.Select(v => v.Process).Distinct(StringComparer.OrdinalIgnoreCase).Take(8))));
        float now = 0; bool off = false;
        foreach (int i in hit)
        {
            var loud = all[i].Loud;
            if (how is "mute" or "unmute") loud.SetMute(how == "mute", 0);
            else
            {
                loud.GetLevel(out float was);
                float to = how[0] is '+' or '-' ? was + int.Parse(how) / 100f : int.Parse(how) / 100f;
                loud.SetLevel(Math.Clamp(to, 0, 1), 0);
                if (to > 0) loud.SetMute(false, 0);
            }
            loud.GetLevel(out now); loud.GetMute(out off);
        }
        string name = all[hit[0]].Process;
        // Its sound, not the microphone: with Discord that is easily mixed up.
        return off ? Lang.T($"{name}: audio spento (il microfono resta com'è)", $"{name}: sound off (the microphone stays as it is)") : $"{name}: {Math.Round(now * 100)}%";
    }

    /// <summary>Level and mute of a program, for tests and for putting things back.</summary>
    public static (int Level, bool Off)? Get(string app)
    {
        var all = All();
        var hit = Which(app, [.. all.Select(v => (v.Process, v.Title))]);
        if (hit.Count == 0) return null;
        all[hit[0]].Loud.GetLevel(out float now); all[hit[0]].Loud.GetMute(out bool off);
        return ((int)Math.Round(now * 100), off);
    }

    /// <summary>What is playing now, as the program tells Windows. `order`: "", "pause" or "play", which do nothing when it is so already.</summary>
    public static string Song(string order = "")
    {
        try
        {
            var manager = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
            if (!manager.Wait(1500)) return Lang.T("Windows non risponde", "Windows does not answer");
            var sessions = manager.Result.GetSessions();
            var on = sessions.FirstOrDefault(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) ?? manager.Result.GetCurrentSession();
            if (on == null) return Lang.T("Non sta suonando niente.", "Nothing is playing.");
            if (order.Length > 0)
            {
                var act = (order == "pause" ? on.TryPauseAsync() : on.TryPlayAsync()).AsTask();
                if (!act.Wait(1500) || !act.Result) return Lang.T("Il programma non ha accettato.", "The program did not accept it.");
                return order == "pause" ? Lang.T("In pausa.", "Paused.") : Lang.T("Riparte.", "Playing.");
            }
            var info = on.TryGetMediaPropertiesAsync().AsTask();
            if (!info.Wait(1500) || string.IsNullOrWhiteSpace(info.Result?.Title)) return Lang.T("Il programma non dice che cosa suona.", "The program does not say what it plays.");
            bool plays = on.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            string by = string.IsNullOrWhiteSpace(info.Result.Artist) ? "" : Lang.T(" di ", " by ") + info.Result.Artist.Trim();
            return $"«{info.Result.Title.Trim()}»{by}{(plays ? "" : Lang.T(" (in pausa)", " (paused)"))}";
        }
        catch (Exception e) when (e is COMException or AggregateException or InvalidOperationException) { return Lang.T("Non riesco a sapere che cosa suona.", "I cannot tell what is playing."); }
    }
}
