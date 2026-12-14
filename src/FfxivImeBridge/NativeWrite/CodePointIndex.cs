namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// The game's cursor index counts code points: with aあ and the cursor at the end it reads 2.
/// </summary>
internal readonly record struct CodePointIndex : IFormattable
{
    public CodePointIndex(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Value = value;
    }

    public int Value { get; }

    public static CodePointIndex? TryOf(int raw) => raw < 0 ? null : new CodePointIndex(raw);

    public CodePointIndex Plus(int codePoints) => new(Value + codePoints);

    public override string ToString() => Value.ToString();

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => format is null ? ToString() : Value.ToString(format, formatProvider);
}
