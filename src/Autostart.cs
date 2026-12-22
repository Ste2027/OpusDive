using System.IO;
using Microsoft.Win32;

namespace OpusDive;

/// <summary>Start the island with Windows, for this user only. `opusdive autostart off` removes it.</summary>
static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "OpusDive";

    static string Quiet => Path.Combine(AppContext.BaseDirectory, "opusdivew.exe");

    public static string? Current { get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) as string; } }

    public static void On()
    {
        MakeQuiet();
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue(Name, $"\"{Quiet}\" panel quiet");
    }

    public static void Off()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        k?.DeleteValue(Name, throwOnMissingValue: false);
    }

    /// <summary>A copy of the starter marked as a window program, so no console flashes at sign-in (like python.exe and pythonw.exe).</summary>
    public static void MakeQuiet()
    {
        byte[] exe = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "opusdive.exe"));
        int pe = BitConverter.ToInt32(exe, 0x3C);
        if (BitConverter.ToUInt32(exe, pe) != 0x4550) throw new InvalidOperationException("opusdive.exe has an unexpected format");
        exe[pe + 24 + 68] = 2; // subsystem: 3 is console, 2 is windows
        if (!File.Exists(Quiet) || !File.ReadAllBytes(Quiet).AsSpan().SequenceEqual(exe)) File.WriteAllBytes(Quiet, exe);
    }
}
