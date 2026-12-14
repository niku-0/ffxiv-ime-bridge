namespace FfxivImeBridge.Fcitx;

/// <summary>
/// A PC set-1 scancode as Windows reports it in bits 16–23 of a key message's
/// lParam: one byte, the <c>E0</c> prefix of an extended key kept apart in the
/// message's extended bit. Not an X keycode (<see cref="KeyCode"/>) and not a
/// virtual key.
/// </summary>
public readonly record struct ScanCode : IFormattable
{
    internal const int MaxValue = 0xFF;

    public ScanCode(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxValue);
        Value = value;
    }

    public int Value { get; }

    public override string ToString() => $"0x{Value:X2}";

    /// <summary>A format string formats the value, so <c>{x:X2}</c> prints hex; with none the text is <c>ToString()</c>'s.</summary>
    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);
}
