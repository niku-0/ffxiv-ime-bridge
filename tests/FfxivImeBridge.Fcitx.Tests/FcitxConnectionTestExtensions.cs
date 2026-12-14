namespace FfxivImeBridge.Fcitx.Tests;

internal static class FcitxConnectionTestExtensions
{
    public static Task<string> GetCurrentInputMethodAsync(this FcitxConnection fcitx, CancellationToken cancellationToken = default)
    {
        using var writer = fcitx.connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            Fcitx5Names.BusName,
            Fcitx5Names.ControllerPath,
            Fcitx5Names.ControllerInterface,
            "CurrentInputMethod",
            flags: MethodCall.Flags
        );
        return fcitx.connection.CallMethodAsync(writer.CreateMessage(), static (m, _) => m.GetBodyReader().ReadString()).WaitAsync(cancellationToken);
    }

    public static Task<string> IntrospectAsync(this FcitxConnection fcitx, string path, CancellationToken cancellationToken = default)
    {
        using var writer = fcitx.connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Fcitx5Names.BusName, path, "org.freedesktop.DBus.Introspectable", "Introspect", flags: MethodCall.Flags);
        return fcitx.connection.CallMethodAsync(writer.CreateMessage(), static (m, _) => m.GetBodyReader().ReadString()).WaitAsync(cancellationToken);
    }
}
