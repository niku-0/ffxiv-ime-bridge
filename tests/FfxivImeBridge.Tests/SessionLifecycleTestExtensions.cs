using FfxivImeBridge.Session;

namespace FfxivImeBridge.Tests;

internal static class SessionLifecycleTestExtensions
{
    /// <summary>The running attempt, for a test to wait on; null when none runs.</summary>
    public static Task? Pending(this SessionLifecycle lifecycle) => lifecycle.attempt;
}
