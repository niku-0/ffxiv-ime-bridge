using System.Text;
using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Capture;

/// <summary>The Win32 keyboard window messages (<c>WM_KEYFIRST</c>..<c>WM_KEYLAST</c>).</summary>
internal static class WindowMessage
{
    public const uint KeyDown = 0x0100;
    public const uint KeyUp = 0x0101;
    public const uint Char = 0x0102;
    public const uint DeadChar = 0x0103;
    public const uint SysKeyDown = 0x0104;
    public const uint SysKeyUp = 0x0105;
    public const uint SysChar = 0x0106;
    public const uint SysDeadChar = 0x0107;
    public const uint UniChar = 0x0109;

    public static bool IsKeyboard(uint message) => message is >= KeyDown and <= UniChar;
}

/// <summary>
/// A Win32 virtual-key code, one byte (what <c>WM_KEYDOWN</c> carries in its
/// wParam). Not a scancode (<see cref="Fcitx.ScanCode"/>) and not a keysym.
/// </summary>
internal readonly record struct VirtualKey : IFormattable
{
    public const int MaxValue = 0xFF;

    public VirtualKey(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxValue);
        Value = value;
    }

    public int Value { get; }

    public override string ToString() => $"0x{Value:X2}";

    /// <summary>A format string formats the value, so <c>{x:X2}</c> prints hex; with none the text is <c>ToString()</c>'s.</summary>
    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);

    /// <summary>
    /// The virtual-key codes the plugin tells apart, as constants so that a
    /// <c>switch</c> over <see cref="Value"/> can match them and ranges of them.
    /// Layout-specific (<c>VK_OEM_*</c>) keys are matched by range where needed.
    /// </summary>
    public static class Code
    {
        public const int Back = 0x08;
        public const int Tab = 0x09;
        public const int Return = 0x0D;
        public const int Shift = 0x10;
        public const int Control = 0x11;
        public const int Menu = 0x12;
        public const int Pause = 0x13;
        public const int Capital = 0x14;
        public const int Escape = 0x1B;
        public const int Space = 0x20;
        public const int Prior = 0x21;
        public const int Next = 0x22;
        public const int End = 0x23;
        public const int Home = 0x24;
        public const int Left = 0x25;
        public const int Up = 0x26;
        public const int Right = 0x27;
        public const int Down = 0x28;
        public const int Snapshot = 0x2C;
        public const int Insert = 0x2D;
        public const int Delete = 0x2E;
        public const int Digit0 = 0x30;
        public const int Digit9 = 0x39;
        public const int A = 0x41;
        public const int Z = 0x5A;
        public const int LWin = 0x5B;
        public const int RWin = 0x5C;
        public const int Apps = 0x5D;
        public const int Numpad0 = 0x60;
        public const int Numpad9 = 0x69;
        public const int Multiply = 0x6A;
        public const int Add = 0x6B;
        public const int Separator = 0x6C;
        public const int Subtract = 0x6D;
        public const int Decimal = 0x6E;
        public const int Divide = 0x6F;
        public const int F1 = 0x70;
        public const int F24 = 0x87;
        public const int NumLock = 0x90;
        public const int Scroll = 0x91;
        public const int LShift = 0xA0;
        public const int RShift = 0xA1;
        public const int LControl = 0xA2;
        public const int RControl = 0xA3;
        public const int LMenu = 0xA4;
        public const int RMenu = 0xA5;
        public const int Oem1 = 0xBA;
        public const int Oem3 = 0xC0;
        public const int Oem4 = 0xDB;
        public const int Oem8 = 0xDF;
        public const int Oem102 = 0xE2;

        /// <summary>What Wine posts for AltGr (X11 <c>ISO_Level3_Shift</c>) instead of <see cref="RMenu"/>: <c>vk=0xE4 sc=0x38 ext</c> on a Nordic layout.</summary>
        public const int WineAltGr = 0xE4;
    }
}

/// <summary>
/// A window message as the game's message pump sees it, decoded the way
/// <c>WM_KEYDOWN</c>/<c>WM_CHAR</c> pack their parameters, as one of its kinds:
/// <see cref="Key.Down"/>, <see cref="Key.Up"/>, <see cref="Char"/>,
/// <see cref="SurrogateHalf"/>, <see cref="DeadChar"/> or <see cref="NotKeyboard"/>.
/// Each kind holds only what it has (a virtual key for a key, a code point for
/// a char). Closed: <see cref="Match{T}"/> has one function per kind. Pure: no
/// Win32 calls.
/// </summary>
internal abstract record KeyMessage
{
    private KeyMessage(uint message, nuint wParam, nint lParam)
    {
        Message = message;
        WParam = wParam;
        LParam = lParam;
    }

    public uint Message { get; }
    public nuint WParam { get; }
    public nint LParam { get; }

    /// <summary>Decodes the raw message into its kind.</summary>
    public static KeyMessage Of(uint message, nuint wParam, nint lParam) =>
        message switch
        {
            WindowMessage.KeyDown or WindowMessage.SysKeyDown => new Key.Down(message, wParam, lParam),
            WindowMessage.KeyUp or WindowMessage.SysKeyUp => new Key.Up(message, wParam, lParam),
            // A WM_CHAR carrying half of a UTF-16 surrogate pair. No Windows layout under Wine produces one, and a
            // half cannot be asked or passed alone: the Gate logs it and passes it, with no pairing logic.
            WindowMessage.Char or WindowMessage.SysChar when wParam is >= 0xD800 and <= 0xDFFF => new SurrogateHalf(message, wParam, lParam),
            WindowMessage.Char or WindowMessage.SysChar or WindowMessage.UniChar => new Char(message, wParam, lParam),
            WindowMessage.DeadChar or WindowMessage.SysDeadChar => new DeadChar(message, wParam, lParam),
            _ => new NotKeyboard(message, wParam, lParam),
        };

    public abstract T Match<T>(
        Func<NotKeyboard, T> notKeyboard,
        Func<Key.Down, T> keyDown,
        Func<Key.Up, T> keyUp,
        Func<Char, T> character,
        Func<SurrogateHalf, T> surrogateHalf,
        Func<DeadChar, T> deadChar
    );

    /// <summary>PC set-1 scancode, bits 16–23. What <c>KeyCode.FromWindowsScanCode</c> wants.</summary>
    public ScanCode ScanCode => new((int)((LParam >> 16) & 0xFF));

    public bool IsExtended => (LParam & (1L << 24)) != 0;

    /// <summary>
    /// The full set-1 scancode: <see cref="ScanCode"/>, with the <c>E0</c> prefix an
    /// extended key carries (<c>0xE047</c> for Home, <c>0x47</c> for Numpad 7).
    /// What a <see cref="ToggleKey"/> stores, so the twins are different chords.
    /// </summary>
    public int Set1ScanCode => IsExtended ? 0xE000 | ScanCode.Value : ScanCode.Value;

    /// <summary>Context code: Alt was down when the message was generated.</summary>
    public bool AltHeld => (LParam & (1L << 29)) != 0;

    /// <summary>Not a keyboard message.</summary>
    public sealed record NotKeyboard : KeyMessage
    {
        public NotKeyboard(uint message, nuint wParam, nint lParam)
            : base(message, wParam, lParam) { }

        public override T Match<T>(
            Func<NotKeyboard, T> notKeyboard,
            Func<Key.Down, T> keyDown,
            Func<Key.Up, T> keyUp,
            Func<Char, T> character,
            Func<SurrogateHalf, T> surrogateHalf,
            Func<DeadChar, T> deadChar
        ) => notKeyboard(this);
    }

    /// <summary>A key-down or key-up message: the key it is about.</summary>
    public abstract record Key : KeyMessage
    {
        private Key(uint message, nuint wParam, nint lParam)
            : base(message, wParam, lParam) { }

        /// <summary>Virtual-key code.</summary>
        public VirtualKey VirtualKey => new((int)(WParam & 0xFF));

        public abstract T Match<T>(Func<Down, T> down, Func<Up, T> up);

        public sealed record Down : Key
        {
            public Down(uint message, nuint wParam, nint lParam)
                : base(message, wParam, lParam) { }

            /// <summary>Previous key state was down: auto-repeat.</summary>
            public bool IsRepeat => (LParam & (1L << 30)) != 0;

            public override T Match<T>(Func<Down, T> down, Func<Up, T> up) => down(this);

            public override T Match<T>(
                Func<NotKeyboard, T> notKeyboard,
                Func<Down, T> keyDown,
                Func<Up, T> keyUp,
                Func<Char, T> character,
                Func<SurrogateHalf, T> surrogateHalf,
                Func<DeadChar, T> deadChar
            ) => keyDown(this);
        }

        public sealed record Up : Key
        {
            public Up(uint message, nuint wParam, nint lParam)
                : base(message, wParam, lParam) { }

            public override T Match<T>(Func<Down, T> down, Func<Up, T> up) => up(this);

            public override T Match<T>(
                Func<NotKeyboard, T> notKeyboard,
                Func<Down, T> keyDown,
                Func<Up, T> keyUp,
                Func<Char, T> character,
                Func<SurrogateHalf, T> surrogateHalf,
                Func<DeadChar, T> deadChar
            ) => keyUp(this);
        }
    }

    /// <summary><c>WM_CHAR</c>, <c>WM_SYSCHAR</c> or <c>WM_UNICHAR</c>: the layout-translated character a press produced.</summary>
    public sealed record Char : KeyMessage
    {
        public Char(uint message, nuint wParam, nint lParam)
            : base(message, wParam, lParam) { }

        /// <summary>Code point (UTF-16 unit for <c>WM_CHAR</c>, UTF-32 for <c>WM_UNICHAR</c>).</summary>
        public uint CodePoint => (uint)WParam;

        public override T Match<T>(
            Func<NotKeyboard, T> notKeyboard,
            Func<Key.Down, T> keyDown,
            Func<Key.Up, T> keyUp,
            Func<Char, T> character,
            Func<SurrogateHalf, T> surrogateHalf,
            Func<DeadChar, T> deadChar
        ) => character(this);
    }

    /// <summary>A <c>WM_CHAR</c> carrying half of a UTF-16 surrogate pair.</summary>
    public sealed record SurrogateHalf : KeyMessage
    {
        public SurrogateHalf(uint message, nuint wParam, nint lParam)
            : base(message, wParam, lParam) { }

        public uint CodePoint => (uint)WParam;

        public override T Match<T>(
            Func<NotKeyboard, T> notKeyboard,
            Func<Key.Down, T> keyDown,
            Func<Key.Up, T> keyUp,
            Func<Char, T> character,
            Func<SurrogateHalf, T> surrogateHalf,
            Func<DeadChar, T> deadChar
        ) => surrogateHalf(this);
    }

    /// <summary><c>WM_DEADCHAR</c> or <c>WM_SYSDEADCHAR</c>: an accent waiting for the letter it goes on.</summary>
    public sealed record DeadChar : KeyMessage
    {
        public DeadChar(uint message, nuint wParam, nint lParam)
            : base(message, wParam, lParam) { }

        public uint CodePoint => (uint)WParam;

        public override T Match<T>(
            Func<NotKeyboard, T> notKeyboard,
            Func<Key.Down, T> keyDown,
            Func<Key.Up, T> keyUp,
            Func<Char, T> character,
            Func<SurrogateHalf, T> surrogateHalf,
            Func<DeadChar, T> deadChar
        ) => deadChar(this);
    }

    public sealed override string ToString()
    {
        var sb = new StringBuilder();
        sb.Append(
            Message switch
            {
                WindowMessage.KeyDown => "KEYDOWN",
                WindowMessage.KeyUp => "KEYUP",
                WindowMessage.Char => "CHAR",
                WindowMessage.DeadChar => "DEADCHAR",
                WindowMessage.SysKeyDown => "SYSKEYDOWN",
                WindowMessage.SysKeyUp => "SYSKEYUP",
                WindowMessage.SysChar => "SYSCHAR",
                WindowMessage.SysDeadChar => "SYSDEADCHAR",
                WindowMessage.UniChar => "UNICHAR",
                _ => $"WM_0x{Message:X4}",
            }
        );

        var named = Match(
            notKeyboard: _ => false,
            keyDown: key =>
            {
                sb.Append($" vk=0x{key.VirtualKey.Value:X2}");
                return true;
            },
            keyUp: key =>
            {
                sb.Append($" vk=0x{key.VirtualKey.Value:X2}");
                return true;
            },
            character: c =>
            {
                AppendCodePoint(sb, c.CodePoint);
                return true;
            },
            surrogateHalf: c =>
            {
                AppendCodePoint(sb, c.CodePoint);
                return true;
            },
            deadChar: c =>
            {
                AppendCodePoint(sb, c.CodePoint);
                return true;
            }
        );
        if (!named)
            return sb.ToString();

        sb.Append($" sc=0x{ScanCode.Value:X2}");
        if (IsExtended)
            sb.Append(" ext");
        if (AltHeld)
            sb.Append(" alt");
        var repeat = Match(
            notKeyboard: _ => false,
            keyDown: down => down.IsRepeat,
            keyUp: _ => false,
            character: _ => false,
            surrogateHalf: _ => false,
            deadChar: _ => false
        );
        if (repeat)
            sb.Append(" repeat");
        return sb.ToString();
    }

    private static void AppendCodePoint(StringBuilder sb, uint codePoint)
    {
        sb.Append($" U+{codePoint:X4}");
        if (codePoint >= 0x20 && codePoint != 0x7F && Rune.IsValid(codePoint))
            sb.Append($" '{new Rune(codePoint)}'");
    }
}
