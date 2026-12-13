using FfxivImeBridge.Capture;

namespace FfxivImeBridge.Tests;

/// <summary>Reads of a <see cref="KeyMessage"/> that only the tests check.</summary>
internal static class KeyMessageTestExtensions
{
    /// <summary><c>WM_SYS*</c>: Alt was held, or no window had focus.</summary>
    public static bool IsSystem(this KeyMessage key) =>
        key.Message is WindowMessage.SysKeyDown or WindowMessage.SysKeyUp or WindowMessage.SysChar or WindowMessage.SysDeadChar;

    /// <summary>Repeat count, bits 0–15 of lParam.</summary>
    public static int RepeatCount(this KeyMessage key) => (int)(key.LParam & 0xFFFF);
}
