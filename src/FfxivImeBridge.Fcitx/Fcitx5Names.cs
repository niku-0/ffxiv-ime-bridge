namespace FfxivImeBridge.Fcitx;

internal static class Fcitx5Names
{
    public const string BusName = "org.fcitx.Fcitx5";

    public const string InputMethodPath = "/org/freedesktop/portal/inputmethod";
    public const string InputMethodInterface = "org.fcitx.Fcitx.InputMethod1";

    public const string InputContextInterface = "org.fcitx.Fcitx.InputContext1";

    public const string ControllerPath = "/controller";
    public const string ControllerInterface = "org.fcitx.Fcitx.Controller1";

    // The desktop's tray, where fcitx5's notificationitem addon registers its icon.
    public const string StatusNotifierWatcherName = "org.kde.StatusNotifierWatcher";
    public const string StatusNotifierWatcherPath = "/StatusNotifierWatcher";
    public const string StatusNotifierItemInterface = "org.kde.StatusNotifierItem";
    public const string StatusNotifierItemDefaultPath = "/StatusNotifierItem";

    public const string TrayItemId = "Fcitx";
}
