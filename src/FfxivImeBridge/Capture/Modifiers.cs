using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Capture;

internal readonly record struct Modifiers
{
    public bool Shift { get; init; }
    public bool Ctrl { get; init; }
    public bool Alt { get; init; }

    /// <summary>Right Alt on its own: how Wine may report AltGr instead of Windows' Ctrl+Alt.</summary>
    public bool RightAlt { get; init; }
    public bool CapsLock { get; init; }
    public bool NumLock { get; init; }

    /// <summary>AltGr: Ctrl and Alt together (Windows) or right Alt alone (Wine). Prints on a Nordic layout, so not a chord.</summary>
    public bool IsAltGr => (Ctrl && Alt) || RightAlt;

    public bool IsChorded => Ctrl || Alt || RightAlt;

    public Modifiers For(KeyMessage message) => message.AltHeld ? this with { Alt = true } : this;

    public KeyState ToKeyState()
    {
        var state = KeyState.None;
        if (Shift)
            state |= KeyState.Shift;
        if (Ctrl)
            state |= KeyState.Ctrl;
        if (Alt || RightAlt)
            state |= KeyState.Alt;
        if (CapsLock)
            state |= KeyState.CapsLock;
        if (NumLock)
            state |= KeyState.NumLock;
        return state;
    }
}
