namespace ClipVault.Core.Models;

public sealed class ShortcutBinding
{
    // Win32 RegisterHotKey modifier flags
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }
    public string DisplayText { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    public bool IsValid => VirtualKey != 0 && Modifiers != 0;

    public static ShortcutBinding AltSpace() => new()
    {
        Modifiers = ModAlt,
        VirtualKey = 0x20, // VK_SPACE
        DisplayText = "Alt + Space",
        IsEnabled = true
    };

    public static ShortcutBinding CtrlShiftV() => new()
    {
        Modifiers = ModControl | ModShift,
        VirtualKey = 0x56, // 'V'
        DisplayText = "Ctrl + Shift + V",
        IsEnabled = true
    };

    public static ShortcutBinding AltShiftV() => new()
    {
        Modifiers = ModAlt | ModShift,
        VirtualKey = 0x56, // 'V'
        DisplayText = "Alt + Shift + V",
        IsEnabled = true
    };

    public static ShortcutBinding CtrlAltV() => new()
    {
        Modifiers = ModControl | ModAlt,
        VirtualKey = 0x56, // 'V'
        DisplayText = "Ctrl + Alt + V",
        IsEnabled = true
    };

    public static string FormatDisplay(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(VirtualKeyToName(virtualKey));
        return string.Join(" + ", parts);
    }

    public static string VirtualKeyToName(uint vk) => vk switch
    {
        0x20 => "Space",
        0x09 => "Tab",
        0x0D => "Enter",
        0x1B => "Esc",
        0xC0 => "`",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x7B => $"F{vk - 0x6F}",
        _ => $"Key(0x{vk:X2})"
    };

    public ShortcutBinding Clone() => new()
    {
        Modifiers = Modifiers,
        VirtualKey = VirtualKey,
        DisplayText = DisplayText,
        IsEnabled = IsEnabled
    };
}
