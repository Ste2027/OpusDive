namespace OpusDive;

/// <summary>
/// The keys that open the island and are held to talk, and those held to dictate. A fixed choice: a combination that apps need, such as Ctrl+C, must not end up here.
/// </summary>
sealed record Shortcut(string Id, string It, string En, uint Mods, uint Key)
{
    const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4;

    public static readonly Shortcut[] All =
    [
        new("ctrl+space", "Ctrl+Spazio", "Ctrl+Space", Ctrl, 0x20),
        new("ctrl+shift+space", "Ctrl+Maiusc+Spazio", "Ctrl+Shift+Space", Ctrl | Shift, 0x20),
        new("ctrl+alt+space", "Ctrl+Alt+Spazio", "Ctrl+Alt+Space", Ctrl | Alt, 0x20),
        new("alt+space", "Alt+Spazio", "Alt+Space", Alt, 0x20),
        new("f9", "F9", "F9", 0, 0x78),
    ];

    /// <summary>To dictate into any app: with Shift, the words are written instead of done.</summary>
    public static readonly Shortcut[] Writing = [All[1], All[2], new("f8", "F8", "F8", 0, 0x77), All[4], new("off", "Spenta", "Off", 0, 0)];

    public bool Off => Key == 0;
    public string Name => Lang.T(It, En);
    public bool HasAlt => (Mods & Alt) != 0;

    /// <summary>The unknown or missing choice is the first one.</summary>
    public static Shortcut Of(string id, Shortcut[]? from = null) => (from ?? All).FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? (from ?? All)[0];

    /// <summary>Is this virtual key one of those held down?</summary>
    public bool Holds(uint vk) => vk == Key || vk switch
    {
        0x11 or 0xA2 or 0xA3 => (Mods & Ctrl) != 0,
        0x10 or 0xA0 or 0xA1 => (Mods & Shift) != 0,
        0x12 or 0xA4 or 0xA5 => (Mods & Alt) != 0,
        _ => false,
    };

    /// <summary>The held keys besides the main one, left and right, to let go of in the eyes of other apps.</summary>
    public ushort[] Modifiers => [.. new ushort[] { 0xA2, 0xA3, 0xA0, 0xA1, 0xA4, 0xA5 }.Where(k => Holds(k))];
}
