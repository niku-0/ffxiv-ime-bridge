namespace FfxivImeBridge.NativeWrite;

/// <summary>A position in UTF-8 text counted in bytes. Never negative. Not a <see cref="CodePointIndex"/>.</summary>
internal readonly record struct ByteOffset : IFormattable
{
    public ByteOffset(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Value = value;
    }

    public int Value { get; }

    public override string ToString() => Value.ToString();

    /// <summary>A format string formats the value, so <c>{x:X2}</c> prints hex; with none the text is <c>ToString()</c>'s.</summary>
    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);
}
