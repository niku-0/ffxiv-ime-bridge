using FfxivImeBridge.Fcitx;
using Vk = FfxivImeBridge.Capture.VirtualKey.Code;

namespace FfxivImeBridge.Capture;

/// <summary>How the Gate must treat a key (spec "Keyboard capture").</summary>
internal enum KeyClass
{
    /// <summary>Its keysym is the layout-translated character, which only exists at its <c>WM_CHAR</c>: asked there.</summary>
    Printing,

    /// <summary>A non-printing key, or a Ctrl/Alt chord: the keysym is known at the keydown and it is asked there.</summary>
    Fixed,

    /// <summary>Shift, Ctrl, Alt, Win or a lock key on its own: sent, never asked, always passed.</summary>
    Modifier,
}

/// <summary>
/// Pure mapping from a Win32 keyboard message to what fcitx5 wants: the
/// <see cref="KeyClass"/> the Gate decides by, and the <see cref="KeyEvent"/>
/// for <c>ProcessKeyEvent</c>. Nothing here decides swallow-or-pass.
/// </summary>
internal static class KeyTranslation
{
    private static readonly ScanCode ScRightShift = new(0x36);

    /// <summary>
    /// The class of a key-down or key-up message's key. A release is classified
    /// from the modifiers as they stand at the release; that is only stable for
    /// <see cref="KeyClass.Modifier"/> keys — any other release goes where its
    /// press went, and its event is the press's <see cref="KeyEvent.AsRelease"/>.
    /// </summary>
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

    /// <summary>
    /// The press fcitx5 is asked about at a <c>WM_CHAR</c>: keysym from the code
    /// point, keycode from the char's own lParam, modifiers as read. A control
    /// character's char (Enter's U+000D, Ctrl+V's U+0016) translates too, but the Gate
    /// never asks at one: it goes where its <see cref="KeyClass.Fixed"/> keydown went.
    /// </summary>
    public static KeyEvent FromChar(KeyMessage.Char message, Modifiers modifiers, uint? time = null) =>
        new(KeySym.FromCodePoint((int)message.CodePoint), KeyCodeOf(message), modifiers.For(message).ToKeyState(), IsRelease: false, time ?? Timestamp());

    /// <summary>
    /// The event for a <see cref="KeyClass.Fixed"/> or <see cref="KeyClass.Modifier"/>
    /// keydown, or a <see cref="KeyClass.Modifier"/> key-up: the X keysym of a
    /// non-printing key, the Latin keysym of a Ctrl/Alt+letter/digit chord
    /// (layout-independent), <see cref="KeySym.VoidSymbol"/> for a chord on a
    /// layout-specific key; keycode from the scancode. Null where the keysym is
    /// not known at this message: a <see cref="KeyClass.Printing"/> key, whose
    /// press comes from its <c>WM_CHAR</c> (<see cref="FromChar"/>), and any other
    /// release, which is the stored press's <see cref="KeyEvent.AsRelease"/> — its
    /// modifiers may have changed since.
    /// </summary>
    public static KeyEvent? FromKey(KeyMessage.Key message, Modifiers modifiers, uint? time = null) =>
        message.Match<KeyEvent?>(
            down: down => Classify(down, modifiers) is KeyClass.Printing ? null : Translate(down, modifiers, time),
            up: up => Classify(up, modifiers) is KeyClass.Modifier ? Translate(up, modifiers, time) : null
        );

    /// <summary>The event for a key message, with no check that its keysym is known at this message: <see cref="FromKey"/> decides that.</summary>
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

    /// <summary>
    /// Enter, Escape, Tab, Backspace, Delete, arrows, Home/End/PgUp/PgDn and the
    /// F-keys pass without asking while no Composition is active — unless Ctrl or
    /// Alt is held (Ctrl+Space and the like are always asked). Spec "Keyboard capture".
    /// </summary>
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

    /// <summary>fcitx5's optional <c>time</c> argument: the tick count, wrapped the way X11 timestamps wrap.</summary>
    public static uint Timestamp() => unchecked((uint)Environment.TickCount);

    /// <summary>Keys whose press puts a character into the Chat Box: <see cref="KeyClass.Printing"/> unless chorded.</summary>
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
