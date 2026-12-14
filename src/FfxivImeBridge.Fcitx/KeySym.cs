namespace FfxivImeBridge.Fcitx;

/// <summary>
/// X11 keysym values fcitx5 expects in <c>ProcessKeyEvent</c>. Only the keys a
/// chat box can produce are listed; printable characters go through
/// <see cref="FromCodePoint"/>.
/// </summary>
public readonly record struct KeySym : IFormattable
{
    /// <summary>
    /// Any 32-bit value: fcitx5 sends its <c>ForwardKey</c> keysyms over the bus
    /// unchecked, and the wire type is the only range there is to hold it to.
    /// </summary>
    public KeySym(uint value) => Value = value;

    internal uint Value { get; }

    public override string ToString() => $"0x{Value:X}";

    /// <summary>A format string formats the value, so <c>{x:X2}</c> prints hex; with none the text is <c>ToString()</c>'s.</summary>
    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);

    public static readonly KeySym BackSpace = new(0xff08);
    public static readonly KeySym Tab = new(0xff09);
    public static readonly KeySym Return = new(0xff0d);
    public static readonly KeySym Escape = new(0xff1b);
    public static readonly KeySym Delete = new(0xffff);
    public static readonly KeySym Home = new(0xff50);
    public static readonly KeySym Left = new(0xff51);
    public static readonly KeySym Up = new(0xff52);
    public static readonly KeySym Right = new(0xff53);
    public static readonly KeySym Down = new(0xff54);
    public static readonly KeySym PageUp = new(0xff55);
    public static readonly KeySym PageDown = new(0xff56);
    public static readonly KeySym End = new(0xff57);
    public static readonly KeySym Space = new(0x0020);

    public static readonly KeySym ShiftL = new(0xffe1);
    public static readonly KeySym ShiftR = new(0xffe2);
    public static readonly KeySym ControlL = new(0xffe3);
    public static readonly KeySym ControlR = new(0xffe4);
    public static readonly KeySym AltL = new(0xffe9);
    public static readonly KeySym AltR = new(0xffea);
    public static readonly KeySym SuperL = new(0xffeb);
    public static readonly KeySym SuperR = new(0xffec);

    public static readonly KeySym CapsLock = new(0xffe5);
    public static readonly KeySym NumLock = new(0xff7f);
    public static readonly KeySym ScrollLock = new(0xff14);

    public static readonly KeySym Insert = new(0xff63);
    public static readonly KeySym Pause = new(0xff13);
    public static readonly KeySym Print = new(0xff61);
    public static readonly KeySym Menu = new(0xff67);
    public static readonly KeySym KPEnter = new(0xff8d);
    public static readonly KeySym KPMultiply = new(0xffaa);
    public static readonly KeySym KPAdd = new(0xffab);
    public static readonly KeySym KPSeparator = new(0xffac);
    public static readonly KeySym KPSubtract = new(0xffad);
    public static readonly KeySym KPDecimal = new(0xffae);
    public static readonly KeySym KPDivide = new(0xffaf);
    internal static readonly KeySym KP0 = new(0xffb0);

    internal static readonly KeySym F1 = new(0xffbe);

    /// <summary>A key with no keysym at all (<c>XK_VoidSymbol</c>); fcitx5 declines it, so it passes.</summary>
    public static readonly KeySym VoidSymbol = new(0xffffff);

    /// <summary><c>XK_F1</c>..<c>XK_F35</c> are contiguous.</summary>
    public static KeySym FunctionKey(int n)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(n, 35);
        return new KeySym(F1.Value + (uint)(n - 1));
    }

    /// <summary><c>XK_KP_0</c>..<c>XK_KP_9</c> are contiguous.</summary>
    public static KeySym KeypadDigit(int digit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(digit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digit, 9);
        return new KeySym(KP0.Value + (uint)digit);
    }

    /// <summary>Keysym for a Unicode code point: Latin-1 maps directly, everything else uses the 0x01000000 range.</summary>
    public static KeySym FromCodePoint(int codePoint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(codePoint);
        return new KeySym(codePoint < 0x100 ? (uint)codePoint : 0x01000000u | (uint)codePoint);
    }
}
