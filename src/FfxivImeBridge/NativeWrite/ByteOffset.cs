namespace FfxivImeBridge.NativeWrite;

/// <summary>A position in UTF-8 text counted in bytes. Never negative. Not a <see cref="CodePointIndex"/>.</summary>
internal readonly record struct ByteOffset
{
    public ByteOffset(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Value = value;
    }

    public int Value { get; }

    public override string ToString() => Value.ToString();
}
