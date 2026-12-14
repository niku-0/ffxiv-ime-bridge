namespace FfxivImeBridge.Fcitx;

/// <summary>
/// An X11 keycode for <see cref="KeyEvent.KeyCode"/>. Mozc silently composes
/// nothing when the keycode is 0 (<see cref="None"/>), so every key event needs
/// a real one. X keycodes are Linux evdev codes + 8, and for the main keyboard
/// block evdev codes equal PC set-1 scancodes, which is what Windows (and
/// Wine) report in <c>WM_KEYDOWN</c>'s lParam.
/// </summary>
public readonly record struct KeyCode : IFormattable
{
    private const uint EvdevOffset = 8;

    /// <summary>X keycodes are one byte on the wire.</summary>
    internal const uint MaxValue = 0xFF;

    internal static readonly KeyCode None = default;

    internal KeyCode(uint value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxValue);
        Value = value;
    }

    internal uint Value { get; }

    public override string ToString() => Value.ToString();

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);

    /// <summary>
    /// X keycode for a PC set-1 scancode as Windows reports it (bits 16–23 of
    /// <c>WM_KEYDOWN</c> lParam, <paramref name="extended"/> = bit 24). Returns
    /// <see cref="None"/> for scancodes with no evdev equivalent.
    /// </summary>
    public static KeyCode FromWindowsScanCode(ScanCode scanCode, bool extended)
    {
        var sc = (uint)scanCode.Value;
        if (!extended)
            return sc is > 0 and < 0x80 ? new KeyCode(sc + EvdevOffset) : None;

        // E0-prefixed keys: the evdev code is unrelated to the scancode.
        var evdev = sc switch
        {
            0x1c => 96u,
            0x1d => 97u,
            0x35 => 98u,
            0x38 => 100u,
            0x47 => 102u,
            0x48 => 103u,
            0x49 => 104u,
            0x4b => 105u,
            0x4d => 106u,
            0x4f => 107u,
            0x50 => 108u,
            0x51 => 109u,
            0x52 => 110u,
            0x53 => 111u,
            0x5b => 125u,
            0x5c => 126u,
            0x5d => 127u,
            _ => 0u,
        };
        return evdev == 0 ? None : new KeyCode(evdev + EvdevOffset);
    }
}
