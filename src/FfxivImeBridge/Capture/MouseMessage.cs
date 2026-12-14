using System.Numerics;

namespace FfxivImeBridge.Capture;

internal static class MouseWindowMessage
{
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

    public static bool IsFiltered(uint message) => message is >= LButtonDown and <= XButtonDblClk;
}

internal enum MouseButton
{
    Left,
    Right,
    Middle,
    X,
}

internal abstract record MouseMessage
{
    private MouseMessage(uint message, Vector2 point)
    {
        Message = message;
        Point = point;
    }

    public uint Message { get; }
    public Vector2 Point { get; }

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

    public static Vector2 PointOf(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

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
