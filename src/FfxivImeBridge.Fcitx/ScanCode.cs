namespace FfxivImeBridge.Fcitx;

/// <summary>
/// A PC set-1 scancode as Windows reports it in bits 16–23 of a key message's
/// lParam: one byte, the <c>E0</c> prefix of an extended key kept apart in the
/// message's extended bit. Not an X keycode (<see cref="KeyCode"/>) and not a
/// virtual key.
/// </summary>
public readonly record struct ScanCode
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
}
