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
    public const string WindowsOnly =
        "This plugin only works on Linux, where it connects to the fcitx5 input method. On Windows it stays loaded but does nothing.";
    public const string ForwardingLabel = "Forwarding";
    public const string ForwardingHelp =
        "While on, your typing in the chat box goes to fcitx5, so you can compose Japanese there.\nThe text fields ticked here follow it too:";
    public const string GameFieldsLabel = "Game and system text fields";
    public const string GameFieldsHelp =
        "Searches such as the market board and Crafting Log, the Support Desk, and share codes.\nThe game searches in its own language, so this starts on only with a Japanese client.";
    public const string PlayerFieldsLabel = "Player and social text fields";
    public const string PlayerFieldsHelp = "Text that people write: Party Finder, letters, macros, Free Company messages, and your own names and notes.";
    public const string UntickedFieldsHelp = "Fields you leave unticked take plain letters, as if Forwarding were off.";
    public const string ForwardingInert = "(can't reach fcitx5 — check it is running, then press Reconnect)";
    public const string ForwardingConnecting = "(connecting to fcitx5…)";
    public const string ForwardingConnectionLost = "(lost the connection to fcitx5 — press Reconnect)";
    public const string Reconnect = "Reconnect";
    public const string Reconnecting = "Reconnecting…";
    public const string ReconnectHelp =
        "Connects to fcitx5 again from scratch.\nThis also happens by itself when you click into the chat box or a ticked text field while disconnected.";
    public const string ToggleKeyHeading = "Toggle Key";
    public const string ToggleKeyHelp =
        "Turns Forwarding on or off while the chat box or a ticked text field is focused.\nThe key is recognised by where it sits on the keyboard, not by the character it types.";
    public const string ToggleKeyUnbound = "unbound";
    public const string ToggleKeyNeedsModifier = "The shortcut needs at least one of Ctrl, Alt or Shift.";
    public const string PressAKey = "Press a key";
    public const string PressingAKey = "Press a key… (Escape cancels)";
    public const string FontSizeHeading = "Text size";
    public const string FontSizeHelp =
        "Size of the text you are composing and the candidate list. \n\"Match text field\" follows the font size of the field you are typing in.";
    public const string FontSizeMatch = "Match text field";
    public const string FontSizeSlider = "px";
    public const string ShowIndicator = "Show Indicator";
    public const string ShowIndicatorHelp =
        "Shows a small symbol for the active input method before the channel name in the chat box.\nIt is there whenever Forwarding is on, whichever text field you are typing in, or none.";
    public const string IndicatorStyleLabel = "Plain symbol";
    public const string IndicatorStyleBadge = "Badge (like on Windows)";
    public const string StartupHeading = "When the plugin loads, Forwarding is:";
    public const string StartupRememberLast = "as it was last time";
    public const string StartupAlwaysOff = "always off";
    public const string StartupAlwaysOn = "always on";

    public const string DebugTitle = "IME Bridge debug";
    public const string DebugForwardingLabel = "Forwarding (the Toggle Key in the Chat Box or a ticked text field flips it too)";
}
