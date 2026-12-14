using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace FfxivImeBridge.Capture;

[Flags]
[JsonConverter(typeof(StringEnumConverter))]
internal enum ChordModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
}

#pragma warning disable FFIB0001
internal readonly record struct ToggleKey(ChordModifiers Modifiers, int ScanCode)
#pragma warning restore FFIB0001
{
    public static readonly ToggleKey Default = new(ChordModifiers.Alt, KeyboardGate.DefaultToggleScanCode);

    [JsonIgnore]
    public bool IsBound => Modifiers != ChordModifiers.None && ScanCode != 0;

    public bool Matches(Modifiers held, int set1ScanCode) => IsBound && set1ScanCode == ScanCode && FromHeld(held) == Modifiers;

    public static ChordModifiers FromHeld(Modifiers held)
    {
        var modifiers = ChordModifiers.None;
        if (held.Ctrl)
            modifiers |= ChordModifiers.Ctrl;
        if (held.Alt)
            modifiers |= ChordModifiers.Alt;
        if (held.Shift)
            modifiers |= ChordModifiers.Shift;
        return modifiers;
    }

    public string Describe(Func<int, string?> keyName)
    {
        if (!IsBound)
            return Strings.ToggleKeyUnbound;
        var parts = new List<string>(4);
        if (Modifiers.HasFlag(ChordModifiers.Ctrl))
            parts.Add("Ctrl");
        if (Modifiers.HasFlag(ChordModifiers.Alt))
            parts.Add("Alt");
        if (Modifiers.HasFlag(ChordModifiers.Shift))
            parts.Add("Shift");
        parts.Add(keyName(ScanCode) is { Length: > 0 } name ? name : $"sc 0x{ScanCode:X2}");
        return string.Join('+', parts);
    }
}
