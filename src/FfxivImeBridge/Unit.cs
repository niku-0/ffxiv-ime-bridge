namespace FfxivImeBridge;

/// <summary>The result of a <c>Match</c> run for its effect: every case returns this one value.</summary>
internal readonly record struct Unit
{
    public static Unit Value => default;
}
