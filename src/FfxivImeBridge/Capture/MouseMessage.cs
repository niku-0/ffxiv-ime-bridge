using System.Numerics;

namespace FfxivImeBridge.Capture;

/// <summary>The Win32 mouse window messages (<c>WM_MOUSEFIRST</c>..<c>WM_MOUSELAST</c>).</summary>
internal static class MouseWindowMessage
{
    public const uint MouseMove = 0x0200;
    public const uint LButtonDown = 0x0201;
    public const uint LButtonUp = 0x0202;
    public const uint LButtonDblClk = 0x0203;
    public const uint RButtonDown = 0x0204;
    public const uint RButtonUp = 0x0205;
    public const uint RButtonDblClk = 0x0206;
    public const uint MButtonDown = 0x0207;
    public const uint MButtonUp = 0x0208;
    public const uint MButtonDblClk = 0x0209;
    public const uint MouseWheel = 0x020A;
    public const uint XButtonDown = 0x020B;
    public const uint XButtonUp = 0x020C;
    public const uint XButtonDblClk = 0x020D;
    public const uint MouseHWheel = 0x020E;

    /// <summary>What the hook hands the <see cref="MouseGate"/>: the buttons and the wheel. Never a move, nor the horizontal wheel.</summary>
    public static bool IsFiltered(uint message) => message is >= LButtonDown and <= XButtonDblClk;
}

/// <summary>The X buttons are one to the gate: which of the two is in the high word of <c>wParam</c> and does not matter.</summary>
internal enum MouseButton
{
    Left,
    Right,
    Middle,
    X,
}

/// <summary>
/// A mouse message as the game's message pump sees it, with its point in
/// client pixels — the overlay's coordinates — as one of its kinds:
/// <see cref="Press"/> or <see cref="Release"/> (with a <see cref="MouseButton"/>),
/// <see cref="Wheel"/> (with its travel) or <see cref="NotMouse"/>. A button
/// message's point is <c>lParam</c>'s; the wheel's is in screen pixels on the
/// wire and the hook converts it (<see cref="PointOf"/> only unpacks).
/// Closed: <see cref="Match{T}"/> has one function per kind. Pure: no Win32 calls.
/// </summary>
internal abstract record MouseMessage
{
    private MouseMessage(uint message, Vector2 point)
    {
        Message = message;
        Point = point;
    }

    public uint Message { get; }
    public Vector2 Point { get; }

    /// <summary>Decodes the raw message into its kind.</summary>
    public static MouseMessage Of(uint message, nuint wParam, Vector2 point) =>
        message switch
        {
            MouseWindowMessage.LButtonDown or MouseWindowMessage.LButtonDblClk => new Press(message, point, MouseButton.Left),
            MouseWindowMessage.RButtonDown or MouseWindowMessage.RButtonDblClk => new Press(message, point, MouseButton.Right),
            MouseWindowMessage.MButtonDown or MouseWindowMessage.MButtonDblClk => new Press(message, point, MouseButton.Middle),
            MouseWindowMessage.XButtonDown or MouseWindowMessage.XButtonDblClk => new Press(message, point, MouseButton.X),
            MouseWindowMessage.LButtonUp => new Release(message, point, MouseButton.Left),
            MouseWindowMessage.RButtonUp => new Release(message, point, MouseButton.Right),
            MouseWindowMessage.MButtonUp => new Release(message, point, MouseButton.Middle),
            MouseWindowMessage.XButtonUp => new Release(message, point, MouseButton.X),
            MouseWindowMessage.MouseWheel => new Wheel(message, point, (short)((wParam >> 16) & 0xFFFF)),
            _ => new NotMouse(message, point),
        };

    public abstract T Match<T>(Func<NotMouse, T> notMouse, Func<Press, T> press, Func<Release, T> release, Func<Wheel, T> wheel);

    /// <summary>The signed x and y words a mouse message's <c>lParam</c> packs.</summary>
    public static Vector2 PointOf(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

    /// <summary>Not a button or the wheel.</summary>
    public sealed record NotMouse : MouseMessage
    {
        public NotMouse(uint message, Vector2 point)
            : base(message, point) { }

        public override T Match<T>(Func<NotMouse, T> notMouse, Func<Press, T> press, Func<Release, T> release, Func<Wheel, T> wheel) => notMouse(this);
    }

    /// <summary>A button down — or a double-click, which Windows posts in place of the second down.</summary>
    public sealed record Press : MouseMessage
    {
        public Press(uint message, Vector2 point, MouseButton button)
            : base(message, point) => Button = button;

        public MouseButton Button { get; }

        public override T Match<T>(Func<NotMouse, T> notMouse, Func<Press, T> press, Func<Release, T> release, Func<Wheel, T> wheel) => press(this);
    }

    public sealed record Release : MouseMessage
    {
        public Release(uint message, Vector2 point, MouseButton button)
            : base(message, point) => Button = button;

        public MouseButton Button { get; }

        public override T Match<T>(Func<NotMouse, T> notMouse, Func<Press, T> press, Func<Release, T> release, Func<Wheel, T> wheel) => release(this);
    }

    public sealed record Wheel : MouseMessage
    {
        public Wheel(uint message, Vector2 point, int delta)
            : base(message, point) => Delta = delta;

        /// <summary>The wheel's travel, in the high word of <c>wParam</c>: positive away from the user (up), a notch is 120.</summary>
        public int Delta { get; }

        public override T Match<T>(Func<NotMouse, T> notMouse, Func<Press, T> press, Func<Release, T> release, Func<Wheel, T> wheel) => wheel(this);
    }

    public sealed override string ToString()
    {
        var name = Message switch
        {
            MouseWindowMessage.LButtonDown => "LBUTTONDOWN",
            MouseWindowMessage.LButtonUp => "LBUTTONUP",
            MouseWindowMessage.LButtonDblClk => "LBUTTONDBLCLK",
            MouseWindowMessage.RButtonDown => "RBUTTONDOWN",
            MouseWindowMessage.RButtonUp => "RBUTTONUP",
            MouseWindowMessage.RButtonDblClk => "RBUTTONDBLCLK",
            MouseWindowMessage.MButtonDown => "MBUTTONDOWN",
            MouseWindowMessage.MButtonUp => "MBUTTONUP",
            MouseWindowMessage.MButtonDblClk => "MBUTTONDBLCLK",
            MouseWindowMessage.MouseWheel => "MOUSEWHEEL",
            MouseWindowMessage.XButtonDown => "XBUTTONDOWN",
            MouseWindowMessage.XButtonUp => "XBUTTONUP",
            MouseWindowMessage.XButtonDblClk => "XBUTTONDBLCLK",
            _ => $"WM_0x{Message:X4}",
        };
        var delta = Match(notMouse: _ => "", press: _ => "", release: _ => "", wheel: wheel => $" {wheel.Delta:+#;-#;0}");
        return $"{name}{delta} ({Point.X:0},{Point.Y:0})";
    }
}
