namespace FfxivImeBridge.Fcitx;

/// <summary>
/// Mozc composes nothing when KeyCode is 0.
/// </summary>
public readonly record struct KeyEvent(KeySym KeySym, KeyCode KeyCode, KeyState State = KeyState.None, bool IsRelease = false, uint Time = 0)
{
    public KeyEvent AsRelease() => this with { IsRelease = true };
}
