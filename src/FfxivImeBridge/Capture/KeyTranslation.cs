using FfxivImeBridge.Fcitx;
using Vk = FfxivImeBridge.Capture.VirtualKey.Code;

namespace FfxivImeBridge.Capture;

internal enum KeyClass
{
    Printing,

    Fixed,

    Modifier,
}

internal static class KeyTranslation
{
    private static readonly ScanCode ScRightShift = new(0x36);

    public static KeyClass Classify(KeyMessage.Key message, Modifiers modifiers)
    {
        var vk = message.VirtualKey;
        if (IsModifierKey(vk))
            return KeyClass.Modifier;
        if (!IsTextKey(vk))
            return KeyClass.Fixed;

        // AltGr prints (@{}[]\|~€ on a Nordic layout); any other Ctrl/Alt makes a chord with a fixed keysym.
        var held = modifiers.For(message);
        return held.IsChorded && !held.IsAltGr ? KeyClass.Fixed : KeyClass.Printing;
    }

    public static KeyEvent FromChar(KeyMessage.Char message, Modifiers modifiers, uint? time = null) =>
        FromCodePoint(message, message.CodePoint, modifiers, time);

    public static KeyEvent FromDeadChar(KeyMessage.DeadChar message, Modifiers modifiers) => FromCodePoint(message, message.CodePoint, modifiers);

    private static KeyEvent FromCodePoint(KeyMessage message, uint codePoint, Modifiers modifiers, uint? time = null) =>
        new(KeySym.FromCodePoint((int)codePoint), KeyCodeOf(message), modifiers.For(message).ToKeyState(), IsRelease: false, time ?? Timestamp());

    public static KeyEvent ReleaseOf(KeyMessage.Key.Down message, Modifiers modifiers) => Translate(message, modifiers).AsRelease();

    public static KeyEvent? FromKey(KeyMessage.Key message, Modifiers modifiers, uint? time = null) =>
        message.Match<KeyEvent?>(
            down: down => Classify(down, modifiers) is KeyClass.Printing ? null : Translate(down, modifiers, time),
            up: up => Classify(up, modifiers) is KeyClass.Modifier ? Translate(up, modifiers, time) : null
        );

    private static KeyEvent Translate(KeyMessage.Key message, Modifiers modifiers, uint? time = null)
    {
        var held = modifiers.For(message);
        var upper = held.Shift ^ held.CapsLock;

        return new KeyEvent(
            KeySymOf(message.VirtualKey, message.ScanCode, message.IsExtended, upper),
            KeyCodeOf(message),
            held.ToKeyState(),
            message.Match(down: _ => false, up: _ => true),
            time ?? Timestamp()
        );
    }

    public static bool SkipsOutsideComposition(KeyMessage.Key message, Modifiers modifiers)
    {
        if (modifiers.For(message).IsChorded)
            return false;

        return message.VirtualKey.Value switch
        {
            Vk.Back or Vk.Tab or Vk.Return or Vk.Escape => true,
            >= Vk.Prior and <= Vk.Down => true, // PgUp, PgDn, End, Home, arrows
            Vk.Delete => true,
            >= Vk.F1 and <= Vk.F24 => true,
            _ => false,
        };
    }

    public static uint Timestamp() => unchecked((uint)Environment.TickCount);

    private static bool IsTextKey(VirtualKey vk) =>
        vk.Value switch
        {
            Vk.Space => true,
            >= Vk.Digit0 and <= Vk.Digit9 => true,
            >= Vk.A and <= Vk.Z => true,
            >= Vk.Numpad0 and <= Vk.Divide => true, // numpad 0-9 and operators
            >= Vk.Oem1 and <= Vk.Oem3 => true, // ;: =+ ,< -_ .> /? `~ on US
            >= Vk.Oem4 and <= Vk.Oem8 => true, // [{ \| ]} '" and layout-specific
            Vk.Oem102 => true, // the <> key next to left Shift on ISO keyboards
            _ => false,
        };

    private static bool IsModifierKey(VirtualKey vk) =>
        vk.Value
            is Vk.Shift
                or Vk.Control
                or Vk.Menu
                or Vk.Capital
                or Vk.LWin
                or Vk.RWin
                or Vk.NumLock
                or Vk.Scroll
                or Vk.WineAltGr
                or (>= Vk.LShift and <= Vk.RMenu);

    private static KeyCode KeyCodeOf(KeyMessage message) => KeyCode.FromWindowsScanCode(message.ScanCode, message.IsExtended);

    private static KeySym KeySymOf(VirtualKey vk, ScanCode scanCode, bool extended, bool upper) =>
        vk.Value switch
        {
            Vk.Back => KeySym.BackSpace,
            Vk.Tab => KeySym.Tab,
            Vk.Return => extended ? KeySym.KPEnter : KeySym.Return,
            Vk.Pause => KeySym.Pause,
            Vk.Escape => KeySym.Escape,
            Vk.Space => KeySym.Space,
            Vk.Prior => KeySym.PageUp,
            Vk.Next => KeySym.PageDown,
            Vk.End => KeySym.End,
            Vk.Home => KeySym.Home,
            Vk.Left => KeySym.Left,
            Vk.Up => KeySym.Up,
            Vk.Right => KeySym.Right,
            Vk.Down => KeySym.Down,
            Vk.Snapshot => KeySym.Print,
            Vk.Insert => KeySym.Insert,
            Vk.Delete => KeySym.Delete,
            >= Vk.Digit0 and <= Vk.Digit9 => new KeySym((uint)vk.Value), // '0'..'9' share their ASCII codes
            >= Vk.A and <= Vk.Z => new KeySym(upper ? (uint)vk.Value : (uint)vk.Value + 0x20), // 'A'..'Z' / 'a'..'z'
            Vk.Apps => KeySym.Menu,
            >= Vk.Numpad0 and <= Vk.Numpad9 => KeySym.KeypadDigit(vk.Value - Vk.Numpad0),
            Vk.Multiply => KeySym.KPMultiply,
            Vk.Add => KeySym.KPAdd,
            Vk.Separator => KeySym.KPSeparator,
            Vk.Subtract => KeySym.KPSubtract,
            Vk.Decimal => KeySym.KPDecimal,
            Vk.Divide => KeySym.KPDivide,
            >= Vk.F1 and <= Vk.F24 => KeySym.FunctionKey(vk.Value - Vk.F1 + 1),
            Vk.Shift or Vk.LShift => scanCode == ScRightShift ? KeySym.ShiftR : KeySym.ShiftL, // right Shift is not an extended key
            Vk.RShift => KeySym.ShiftR,
            Vk.Control or Vk.LControl => extended ? KeySym.ControlR : KeySym.ControlL,
            Vk.RControl => KeySym.ControlR,
            Vk.Menu or Vk.LMenu => extended ? KeySym.AltR : KeySym.AltL,
            Vk.RMenu or Vk.WineAltGr => KeySym.AltR,
            Vk.LWin => KeySym.SuperL,
            Vk.RWin => KeySym.SuperR,
            Vk.Capital => KeySym.CapsLock,
            Vk.NumLock => KeySym.NumLock,
            Vk.Scroll => KeySym.ScrollLock,
            _ => KeySym.VoidSymbol,
        };
}
