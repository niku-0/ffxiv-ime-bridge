namespace FfxivImeBridge.Fcitx.Diagnostics;

public sealed class ProbeSettings
{
    /// <summary>Bus address; null reads <c>DBUS_SESSION_BUS_ADDRESS</c> from the process environment.</summary>
    public string? Address { get; init; }

    /// <summary>Linux uid for <c>AUTH EXTERNAL</c>; null derives it from a <c>/run/user/&lt;uid&gt;/</c> path.</summary>
    public uint? UnixUserId { get; init; }

    internal string Program { get; init; } = "ffxiv-ime-bridge";

    internal string InputMethod { get; init; } = "mozc";

    internal TimeSpan StepTimeout { get; init; } = TimeSpan.FromSeconds(3);
}
