namespace FfxivImeBridge;

internal static class Strings
{
    private const string Prefix = "IME Bridge: ";

    public const string CommandHelp =
        "Opens the settings window.\n"
        + "/imebridge toggle [on|off] – turn Forwarding on or off (same as the Toggle Key, Alt+§ by default)\n"
        + "/imebridge indicator [on|off] – show or hide the Indicator\n"
        + "/imebridge reconnect – reconnect to fcitx5 from scratch\n"
        + "/imebridge probe – test the connection to fcitx5 without changing anything\n"
        + "/imebridge debug – open the debug window";

    public static string ForwardingFlipped(bool on) => Prefix + (on ? "forwarding on" : "forwarding off");

    public const string NotReachable = Prefix + "fcitx5 not reachable, disabled";

    public static string NativePathTakesKeys(string xmodifiers) =>
        Prefix
        + $"XMODIFIERS={xmodifiers} lets fcitx5 take your keys before the plugin sees them. Before your next launch, tick Settings → Troubleshooting → Hack: XMODIFIERS=\"@im=null\" in XIVLauncher";

    public static string Reachable(bool forwarding) => Prefix + $"fcitx5 reachable, forwarding {(forwarding ? "on" : "off")}";

    public const string StillConnecting = Prefix + "still connecting to fcitx5";
    public const string DegradedBusLost = Prefix + "fcitx5 left the bus, forwarding degraded";
    public const string DegradedNotAnswering = Prefix + "fcitx5 is not answering, forwarding degraded";
    public const string DegradedConnectionLost = Prefix + "lost the connection to fcitx5, forwarding degraded";

    public static string Overflow(string detail) => Prefix + "the committed text does not fit: " + detail;

    public static string ProbeResult(string summary) => Prefix + summary;

    public const string SettingsTitle = "IME Bridge settings";
    public const string WindowsOnly = "Works only on Linux, with fcitx5.";
    public const string Fcitx5Label = "fcitx5";
    public const string StatusConnected = "Connected";
    public const string StatusConnecting = "Connecting…";
    public const string StatusNotReachable = "Not reachable";
    public const string StatusNotAnswering = "Not answering";
    public const string StatusConnectionLost = "Connection lost";
    public const string Reconnect = "Reconnect";
    public const string ForwardingLabel = "Forward typing to fcitx5";
    public const string TextFieldsLabel = "Text fields";
    public const string TextFieldsHelp = "Select which text fields get Japanese input";
    public const string ChatBoxLabel = "Chat box";
    public const string GameFieldsLabel = "Game and system";
    public const string GameFieldsHelp =
        "Market board, Crafting Log and other searches, the Support Desk, share codes. Searches work in your game client's language.";
    public const string PlayerFieldsLabel = "Player and social";
    public const string PlayerFieldsHelp = "Party Finder, letters, macros, Free Company messages, your own names and notes.";
    public const string ToggleKeyLabel = "Toggle Key";
    public const string ToggleKeyUnbound = "unbound";
    public const string ToggleKeyNeedsModifier = "At least one is needed.";
    public const string PressingAKey = "Press a key…";
    public const string CaptureHelp = "Escape cancels.";
    public const string StartupLabel = "At startup";
    public const string StartupHelp = "Applies after a reconnect too.";
    public const string StartupRememberLast = "Last state";
    public const string StartupAlwaysOff = "Off";
    public const string StartupAlwaysOn = "On";
    public const string ShowIndicator = "Show Indicator in chat box";
    public const string ShowIndicatorHelp = "Shows the currently active input mode";
    public const string IndicatorStyleHeading = "Style";
    public const string IndicatorStyleLabel = "Plain あ";
    public const string IndicatorStyleBadge = "Badge";
    public const string FontSizeMatch = "Match composing text to field size";
    public const string FontSizeMatchHelp = "Sets the candidate list too.";

    public const string DebugTitle = "IME Bridge debug";
    public const string DebugForwardingLabel = "Forwarding (the Toggle Key in the Chat Box or a ticked text field flips it too)";
}
