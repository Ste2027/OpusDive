using System.Runtime.InteropServices;

namespace OpusDive;

/// <summary>The loudness of the PC, as the slider in the taskbar shows it.</summary>
static class Sound
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(int flow, int role, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { void Activate(ref Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object made); }
    // The order of the methods is the interface; the unused ones only keep the places.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void Register(); void Unregister(); void Channels(); void SetLevel(); 
        void SetScalar(float level, nint context);
        void GetLevel();
        void GetScalar(out float level);
        void SetChannelLevel(); void SetChannelScalar(); void GetChannelLevel(); void GetChannelScalar();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, nint context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    static T With<T>(Func<IVolume, T> f)
    {
        try
        {
            ((IEnumerator)new Enumerator()).GetDefaultAudioEndpoint(0, 1, out var device);
            var id = typeof(IVolume).GUID;
            device.Activate(ref id, 23, 0, out object made);
            return f((IVolume)made);
        }
        catch (COMException) { throw new InvalidOperationException("this PC has no sound output right now"); }
    }

    /// <summary>0 to 100.</summary>
    public static int Level
    {
        get => With(v => { v.GetScalar(out float l); return (int)Math.Round(l * 100); });
        set => With(v => { v.SetScalar(Math.Clamp(value, 0, 100) / 100f, 0); if (value > 0) v.SetMute(false, 0); return 0; });
    }
}
