using Dalamud.Game;
using Dalamud.Plugin.Services;
using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.NativeWrite;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

[GameEdge]
internal sealed class Bridge : IGameThreadHost, IDisposable
{
    private readonly IGameGui gui;
    private readonly IToastGui toast;
    private readonly NativeWriter writer;
    private readonly ConfigStore config;
    private readonly ClientLanguage clientLanguage;
    private readonly SessionLifecycle lifecycle;

    public Bridge(
        IGameGui gui,
        IPluginLog log,
        IChatGui chat,
        IToastGui toast,
        ProbeRunner probe,
        NativeWriter writer,
        ConfigStore config,
        ClientLanguage clientLanguage
    )
    {
        this.gui = gui;
        this.toast = toast;
        this.writer = writer;
        this.config = config;
        this.clientLanguage = clientLanguage;
        lifecycle = new SessionLifecycle(
            new LadderSessionSource(probe, chat, log),
            config.Current,
            line => chat.Print(line),
            line => log.Information("Session: {Line}", line),
            TimeProvider.System
        );
    }

    public ForwardingSession? Session => lifecycle.Session;

    public bool Inert => lifecycle.Inert;

    public bool Reconnecting => lifecycle.Opening;

    public void Start() => lifecycle.Start();

    public void Reconnect()
    {
        if (!lifecycle.Reconnect())
            toast.ShowError(Strings.StillConnecting);
    }

    public void SetForwarding(bool? value)
    {
        if (Session is { } live)
        {
            var next = value ?? !live.Forwarding;
            if (next == live.Forwarding)
                return;
            live.Forwarding = next;
            config.Current.Forwarding = next;
            config.Save();
        }
        else
        {
            toast.ShowError(Inert ? Strings.NotReachable : Strings.StillConnecting);
        }
    }

    public FocusSnapshot ReadFocus() => TextFieldFocus.Read(gui);

    public ToggleKey ToggleKey => config.Current.ToggleKey;

    public bool Composes(TextFieldGroup group) => config.Current.Composes(group, clientLanguage);

    public void ObserveFocus(TextFieldId? field) => lifecycle.ObserveFocus(field is not null);

    public void Write(TextFieldId field, UserText text) => writer.Write(field, text);

    public void Dispose() => Dispose(SessionLifecycle.Grace);

    public void Dispose(TimeSpan budget)
    {
        lifecycle.Dispose(budget);
    }
}

[GameEdge]
internal sealed class LadderSessionSource(ProbeRunner probe, IChatGui chat, IPluginLog log) : ISessionSource
{
    public async Task<OpenedSession?> OpenAsync(bool silent, bool forwarding, CancellationToken cancellationToken)
    {
        var report = await probe.RunAsync(silent).WaitAsync(cancellationToken).ConfigureAwait(false);
        if (report is not { Succeeded: true, ConnectionOptions: { } options })
            return null;

        var live = await FcitxConnection.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        try
        {
            await live.WatchAvailabilityAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            await live.WatchTrayIconAsync(cancellationToken).ConfigureAwait(false);
            var session = await ForwardingSession
                .OpenAsync(
                    new FcitxContextFactory(live, log),
                    line => chat.Print(line),
                    line => log.Information("Session: {Line}", line),
                    forwarding,
                    cancellationToken
                )
                .ConfigureAwait(false);
            return new OpenedSession(session, live);
        }
        catch
        {
            live.Dispose();
            throw;
        }
    }
}
