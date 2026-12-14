using Xunit;

namespace FfxivImeBridge.Fcitx.Tests;

/// <summary>The keysym, keycode and scancode types: each its own type, and the ones with a range hold to it.</summary>
public class KeyValueTypeTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(255u)]
    public void A_keycode_is_one_byte(uint value) => Assert.Equal(value, new KeyCode(value).Value);

    [Fact]
    public void A_keycode_past_one_byte_is_refused() => Assert.Throws<ArgumentOutOfRangeException>(() => new KeyCode(256));

    [Theory]
    [InlineData(0)]
    [InlineData(0xFF)]
    public void A_scancode_is_one_byte(int value) => Assert.Equal(value, new ScanCode(value).Value);

    [Theory]
    [InlineData(-1)]
    [InlineData(0x100)]
    public void A_scancode_outside_one_byte_is_refused(int value) => Assert.Throws<ArgumentOutOfRangeException>(() => new ScanCode(value));

    [Fact]
    public void A_keycode_and_a_keysym_with_the_same_number_are_different_types()
    {
        object keySym = new KeySym(65);
        object keyCode = new KeyCode(65);

        Assert.NotEqual(keySym, keyCode);
    }

    [Fact]
    public void A_format_specifier_in_an_interpolation_prints_the_number_in_that_format()
    {
        Assert.Equal("FF08", $"{KeySym.BackSpace:X4}");
        Assert.Equal("1F", $"{new KeyCode(0x1F):X2}");
        Assert.Equal("1D", $"{new ScanCode(0x1D):X2}");
        Assert.Equal("0x1D", $"{new ScanCode(0x1D)}");
    }

    [Fact]
    public void The_keysym_of_a_code_point_keeps_latin1_and_lifts_the_rest_into_the_unicode_range()
    {
        Assert.Equal(0x6Bu, KeySym.FromCodePoint('k').Value);
        Assert.Equal(0x01003042u, KeySym.FromCodePoint('あ').Value);
    }
}
