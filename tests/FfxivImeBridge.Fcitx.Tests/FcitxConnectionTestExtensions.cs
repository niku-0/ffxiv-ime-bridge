using Tmds.DBus.Protocol;

namespace FfxivImeBridge.Fcitx.Tests;

/// <summary>Bus calls the tests make to check what fcitx5 reports. The library itself never makes them.</summary>
internal static class FcitxConnectionTestExtensions
{
    /// <summary>Unique name of the input method fcitx5 currently has active (e.g. <c>mozc</c>, <c>keyboard-us</c>).</summary>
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

    /// <summary>Introspection XML of an object on fcitx5.</summary>
    public static Task<string> IntrospectAsync(this FcitxConnection fcitx, string path, CancellationToken cancellationToken = default)
    {
        using var writer = fcitx.connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Fcitx5Names.BusName, path, "org.freedesktop.DBus.Introspectable", "Introspect", flags: MethodCall.Flags);
        return fcitx.connection.CallMethodAsync(writer.CreateMessage(), static (m, _) => m.GetBodyReader().ReadString()).WaitAsync(cancellationToken);
    }
}
