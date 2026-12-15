using FfxivImeBridge.NativeWrite;

namespace FfxivImeBridge.Tests;

internal static class Splice
{
    public static SplicePlan Plan(ReadOnlySpan<byte> current, int cursorIndex, string committed, ChatBoxLimits limits, int? cursorByte = null) =>
        ChatBoxSplice.Plan(current, CodePointIndex.TryOf(cursorIndex), new UserText(committed), limits, cursorByte is { } b ? new ByteOffset(b) : null);
}
