namespace FfxivImeBridge.Fcitx.Tests;

/// <summary>Connects the way the tests do: at an address they pass, or at the session bus's default.</summary>
internal static class FcitxConnectionStaticTestExtensions
{
    extension(FcitxConnection)
    {
        /// <summary>
        /// Connect to the session bus. <paramref name="address"/> defaults to <c>DBUS_SESSION_BUS_ADDRESS</c>; pass it explicitly when
        /// the environment variable is not visible.
        /// </summary>
        public static Task<FcitxConnection> ConnectAsync(string? address = null, CancellationToken cancellationToken = default) =>
            FcitxConnection.ConnectAsync(new FcitxConnectionOptions { Address = address }, cancellationToken);
    }
}
