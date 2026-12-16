using Dalamud.Configuration;
using Dalamud.Game;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FfxivImeBridge.Capture;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace FfxivImeBridge;

[JsonConverter(typeof(StringEnumConverter))]
internal enum StartupBehaviour
{
    RememberLast,
    AlwaysOff,
    AlwaysOn,
}

[JsonConverter(typeof(StringEnumConverter))]
internal enum IndicatorStyle
{
    Label,

    Badge,
}

/// <summary>
/// Dalamud serializes the public properties and reads them back ignoring anything it does not know, so a missing field keeps its initializer.
/// </summary>
[GameEdge]
internal sealed class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public ToggleKey ToggleKey { get; set; } = ToggleKey.Default;

    public float FontSizeOverride { get; set; }

    public bool ShowIndicator { get; set; } = true;

    public IndicatorStyle IndicatorStyle { get; set; } = IndicatorStyle.Label;

    public StartupBehaviour Startup { get; set; } = StartupBehaviour.RememberLast;

    public bool Forwarding { get; set; }

    public bool? GameFields { get; set; }

    public bool PlayerFields { get; set; } = true;

    [JsonIgnore]
    public bool InitialForwarding =>
        Startup switch
        {
            StartupBehaviour.AlwaysOn => true,
            StartupBehaviour.AlwaysOff => false,
            StartupBehaviour.RememberLast => Forwarding,
            _ => Forwarding,
        };

    public bool Composes(TextFieldGroup group, ClientLanguage language) =>
        group switch
        {
            TextFieldGroup.ChatBox => true,
            TextFieldGroup.Game => GameFields ?? language == ClientLanguage.Japanese,
            TextFieldGroup.Player => PlayerFields,
            _ => PlayerFields,
        };

    public static Configuration Upgrade(Configuration? loaded) => loaded is { Version: >= CurrentVersion } ? loaded : new Configuration();
}

[GameEdge]
internal sealed class ConfigStore
{
    private readonly Action<Configuration> save;
    private readonly IPluginLog log;

    public ConfigStore(Configuration current, Action<Configuration> save, IPluginLog log)
    {
        Current = current;
        this.save = save;
        this.log = log;
    }

    public Configuration Current { get; }

    public static ConfigStore Load(IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        Configuration? loaded = null;
        try
        {
            loaded = pluginInterface.GetPluginConfig() as Configuration;
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Config: the file could not be read; using the defaults");
        }
        var current = Configuration.Upgrade(loaded);
        if (loaded is not null && !ReferenceEquals(current, loaded))
            log.Information("Config: version {Version} file replaced by the defaults", loaded.Version);
        return new ConfigStore(current, pluginInterface.SavePluginConfig, log);
    }

    public void Save()
    {
        try
        {
            save(Current);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Config: saving failed");
        }
    }
}
