namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// A position in text counted in code points, the way the game's cursor index
/// counts: with <c>aあ</c> and the cursor at the end it reads 2. Never negative;
/// the game's own raw value is checked at <see cref="TryOf"/>. Not a
/// <see cref="ByteOffset"/>.
/// </summary>
internal readonly record struct CodePointIndex : IFormattable
{
    public CodePointIndex(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Value = value;
    }

    public int Value { get; }

    /// <summary>The index for a value read from game memory, or null if it is negative and so denotes no position.</summary>
    public static CodePointIndex? TryOf(int raw) => raw < 0 ? null : new CodePointIndex(raw);

    public CodePointIndex Plus(int codePoints) => new(Value + codePoints);

    public override string ToString() => Value.ToString();

    /// <summary>A format string formats the value, so <c>{x:X2}</c> prints hex; with none the text is <c>ToString()</c>'s.</summary>
    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);
}
