namespace FfxivImeBridge.Fcitx;

/// <summary>
/// One key press or release, in fcitx5's terms. <paramref name="KeyCode"/> is
/// the X11 keycode (see <see cref="Fcitx.KeyCode"/>); Mozc needs it and
/// composes nothing when it is 0.
/// </summary>
public readonly record struct KeyEvent(KeySym KeySym, KeyCode KeyCode, KeyState State = KeyState.None, bool IsRelease = false, uint Time = 0)
{
    public KeyEvent AsRelease() => this with { IsRelease = true };
}
