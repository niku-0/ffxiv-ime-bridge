namespace FfxivImeBridge.Fcitx.Tests;

internal static class FcitxConnectionStaticTestExtensions
{
    extension(FcitxConnection)
    {
        public static Task<FcitxConnection> ConnectAsync(string? address = null, CancellationToken cancellationToken = default) =>
            FcitxConnection.ConnectAsync(new FcitxConnectionOptions { Address = address }, cancellationToken);
    }
}
