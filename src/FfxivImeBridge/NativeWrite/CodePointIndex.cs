namespace FfxivImeBridge.NativeWrite;

/// <summary>
/// A position in text counted in code points, the way the game's cursor index
/// counts: with <c>aあ</c> and the cursor at the end it reads 2. Never negative;
/// the game's own raw value is checked at <see cref="TryOf"/>. Not a
/// <see cref="ByteOffset"/>.
/// </summary>
internal readonly record struct CodePointIndex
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
}
