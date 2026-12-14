using FfxivImeBridge.Session;

namespace FfxivImeBridge.Tests;

internal static class SessionLifecycleTestExtensions
{
    public static Task? Pending(this SessionLifecycle lifecycle) => lifecycle.attempt;
}
