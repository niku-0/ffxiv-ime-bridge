using System.Diagnostics;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FfxivImeBridge.Capture;
using FfxivImeBridge.NativeWrite;
using FfxivImeBridge.Rendering;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

[GameEdge]
public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/imebridge";
    private const string CommandAlias = "/ime";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly WindowSystem windows = new("FfxivImeBridge");
    private readonly ConfigStore config;
    private readonly ProbeRunner probe;
    private readonly IFramework framework;
    private readonly Bridge bridge;
    private readonly GameThreadDriver driver;

    private readonly KeyboardCapture? capture;
    private readonly NativeWriter writer;
    private readonly OverlayFont overlayFont;
    private readonly Indicator indicator;
    private readonly CompositionOverlay overlay;
    private readonly SettingsWindow settingsWindow;
    private readonly DebugWindow debugWindow;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IPluginLog log,
        IChatGui chat,
        IGameInteropProvider interop,
        IGameGui gui,
        IFramework framework,
        IToastGui toast,
        ITextureProvider textures,
        IClientState clientState
    )
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;

        config = ConfigStore.Load(pluginInterface, log);
        probe = new ProbeRunner(log, chat);
        writer = new NativeWriter(gui, log, chat);
        bridge = new Bridge(gui, log, chat, toast, probe, writer, config, clientState.ClientLanguage);
        driver = new GameThreadDriver(bridge, new Win32KeyStateReader(), field => TextFieldAccess.CommandPlaceOf(gui, field), () => overlay?.LastPlan);
        framework.Update += OnFrameworkUpdate;
        overlayFont = new OverlayFont(pluginInterface.UiBuilder, config, log);
        var assetsDirectory = Path.Combine(pluginInterface.AssemblyLocation.DirectoryName!, "Assets");
        indicator = new Indicator(bridge, gui, config, overlayFont, textures, assetsDirectory);
        overlay = new CompositionOverlay(driver, gui, overlayFont);
        var wine = Util.IsWine();
        if (wine)
            capture = new KeyboardCapture(driver, interop, framework, log);
        settingsWindow = new SettingsWindow(bridge, capture, config, textures, assetsDirectory);
        debugWindow = new DebugWindow(probe, bridge, capture, writer, overlay);
        windows.AddWindow(settingsWindow);
        windows.AddWindow(debugWindow);

        // Dalamud stops calling Draw handlers in cutscenes and gpose unless told otherwise; the Chat Box stays usable there.
        pluginInterface.UiBuilder.DisableCutsceneUiHide = true;
        pluginInterface.UiBuilder.DisableGposeUiHide = true;
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.Draw += indicator.Draw;
        pluginInterface.UiBuilder.Draw += overlay.Draw;
        pluginInterface.UiBuilder.OpenMainUi += OpenSettingsWindow;
        pluginInterface.UiBuilder.OpenConfigUi += OpenSettingsWindow;

        var info = new CommandInfo(OnCommand) { HelpMessage = Strings.CommandHelp };
        commands.AddHandler(CommandName, info);
        commands.AddHandler(CommandAlias, new CommandInfo(OnCommand) { ShowInHelp = false });

        if (wine)
        {
            bridge.Start();
            var xmodifiers = Environment.GetEnvironmentVariable("XMODIFIERS");
            if (NativePath.TakesKeys(xmodifiers))
                chat.Print(Strings.NativePathTakesKeys(xmodifiers!));
        }
    }

    private void OnFrameworkUpdate(IFramework _) => driver.Tick();

    private void OnCommand(string command, string arguments)
    {
        var (word, rest) = SplitCommand(arguments);

        switch (word, rest)
        {
            case ("probe", _):
                probe.Start();
                OpenDebugWindow();
                break;
            case ("reconnect", _):
                bridge.Reconnect();
                break;
            case ("toggle", var state):
                bridge.SetForwarding(OnOff(state));
                break;
            case ("indicator", var state):
                config.Current.ShowIndicator = OnOff(state) ?? !config.Current.ShowIndicator;
                config.Save();
                break;
            case ("debug", _):
                OpenDebugWindow();
                break;
            default:
                OpenSettingsWindow();
                break;
        }
    }

    private static bool? OnOff(string argument) =>
        argument switch
        {
            "on" => true,
            "off" => false,
            _ => null,
        };

    private static (string Word, string Arguments) SplitCommand(string arguments)
    {
        var trimmed = arguments.Trim().ToLowerInvariant();
        var space = trimmed.IndexOf(' ');
        return space < 0 ? (trimmed, "") : (trimmed[..space], trimmed[(space + 1)..].Trim());
    }

    private void OpenSettingsWindow() => settingsWindow.IsOpen = true;

    private void OpenDebugWindow() => debugWindow.IsOpen = true;

    public void Dispose()
    {
        var spent = Stopwatch.StartNew();
        commands.RemoveHandler(CommandName);
        commands.RemoveHandler(CommandAlias);
        pluginInterface.UiBuilder.Draw -= windows.Draw;
        pluginInterface.UiBuilder.Draw -= indicator.Draw;
        pluginInterface.UiBuilder.Draw -= overlay.Draw;
        pluginInterface.UiBuilder.OpenMainUi -= OpenSettingsWindow;
        pluginInterface.UiBuilder.OpenConfigUi -= OpenSettingsWindow;
        windows.RemoveAllWindows();
        framework.Update -= OnFrameworkUpdate;
        capture?.Dispose();
        bridge.Dispose(SessionLifecycle.Grace - spent.Elapsed);
        probe.Dispose(SessionLifecycle.Grace - spent.Elapsed);
        overlayFont.Dispose();
    }
}
