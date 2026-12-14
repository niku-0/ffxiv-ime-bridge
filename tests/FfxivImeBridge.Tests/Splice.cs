using FfxivImeBridge.NativeWrite;

namespace FfxivImeBridge.Tests;

/// <summary>Plans a splice from the raw numbers and strings the game and fcitx5 hand over, as <see cref="ChatBoxSplice.Plan"/> reads them: a negative cursor index is the game's "points nowhere".</summary>
internal static class Splice
{
    public static SplicePlan Plan(ReadOnlySpan<byte> current, int cursorIndex, string committed, ChatBoxLimits limits) =>
        ChatBoxSplice.Plan(current, CodePointIndex.TryOf(cursorIndex), new UserText(committed), limits);
}
