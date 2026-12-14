using System.Runtime.InteropServices;

namespace FfxivImeBridge.Capture;

/// <summary>
/// Reads the modifiers through Win32 <c>GetKeyState</c>, which is synchronous
/// with the message being dispatched — so, called inside the pump hook, it is
/// the state the message was posted with. Not Dalamud's <c>IKeyState</c>: that
/// is the game's key array, downstream of the messages the Gate swallows.
/// </summary>
internal sealed partial class Win32KeyStateReader : IKeyStateReader
{
    public Modifiers Read() =>
        new()
        {
            Shift = IsDown(new(VirtualKey.Code.Shift)),
            Ctrl = IsDown(new(VirtualKey.Code.Control)),
            Alt = IsDown(new(VirtualKey.Code.Menu)),
            RightAlt = IsDown(new(VirtualKey.Code.RMenu)),
            CapsLock = IsToggled(new(VirtualKey.Code.Capital)),
            NumLock = IsToggled(new(VirtualKey.Code.NumLock)),
        };

    private static bool IsDown(VirtualKey vk) => (GetKeyState(vk.Value) & 0x8000) != 0;

    private static bool IsToggled(VirtualKey vk) => (GetKeyState(vk.Value) & 0x0001) != 0;

    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int nVirtKey);
}
