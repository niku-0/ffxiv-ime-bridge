using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Fcitx.Testing;

/// <summary>
/// Key events for tests, built on a QWERTY physical layout. Linked into both test
/// projects, so the production library carries none of these helpers.
/// </summary>
public static class KeyEvents
{
    private const uint EvdevOffset = 8;

    public static KeyEvent Press(KeySym keySym, KeyCode keyCode, KeyState state = KeyState.None) => new(keySym, keyCode, state);

    /// <summary>A press of an ASCII letter, digit or space on its usual physical key.</summary>
    public static KeyEvent Char(char c, KeyState state = KeyState.None) => new(KeySym.FromCodePoint(c), KeyCodeOf(c), state);

    /// <summary>X keycode of the key that produces <paramref name="c"/> on a QWERTY layout (letters, digits, space); 0 for any other character.</summary>
    public static KeyCode KeyCodeOf(char c)
    {
        var evdev = char.ToLowerInvariant(c) switch
        {
            'q' => 16u,
            'w' => 17u,
            'e' => 18u,
            'r' => 19u,
            't' => 20u,
            'y' => 21u,
            'u' => 22u,
            'i' => 23u,
            'o' => 24u,
            'p' => 25u,
            'a' => 30u,
            's' => 31u,
            'd' => 32u,
            'f' => 33u,
            'g' => 34u,
            'h' => 35u,
            'j' => 36u,
            'k' => 37u,
            'l' => 38u,
            'z' => 44u,
            'x' => 45u,
            'c' => 46u,
            'v' => 47u,
            'b' => 48u,
            'n' => 49u,
            'm' => 50u,
            '1' => 2u,
            '2' => 3u,
            '3' => 4u,
            '4' => 5u,
            '5' => 6u,
            '6' => 7u,
            '7' => 8u,
            '8' => 9u,
            '9' => 10u,
            '0' => 11u,
            ' ' => 57u,
            _ => 0u,
        };
        return evdev == 0 ? KeyCode.None : new KeyCode(evdev + EvdevOffset);
    }
}
