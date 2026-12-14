using Dalamud.Plugin.Services;
using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.NativeWrite;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

/// <summary>
/// The Dalamud side of the session's life (<see cref="SessionLifecycle"/>):
/// the Transport Ladder and the live connection behind its
/// <see cref="ISessionSource"/>, and the user's toggle (every flip saved).
/// The per-frame and per-message work is the <see cref="GameThreadDriver"/>'s.
/// A Reconnect (by hand, or automatic on a focus gain
/// while Inert or the connection is dead) is the lifecycle's; this only
/// asks for it.
/// </summary>
[GameEdge]
internal sealed class Bridge : IGameThreadHost, IDisposable
{
    private readonly IGameGui gui;
    private readonly IToastGui toast;
    private readonly NativeWriter writer;
    private readonly ConfigStore config;
    private readonly SessionLifecycle lifecycle;

    public Bridge(IGameGui gui, IPluginLog log, IChatGui chat, IToastGui toast, ProbeRunner probe, NativeWriter writer, ConfigStore config)
    {
        this.gui = gui;
        this.toast = toast;
        this.writer = writer;
        this.config = config;
        lifecycle = new SessionLifecycle(
            new LadderSessionSource(probe, chat, log),
            config.Current,
            line => chat.Print(line),
            line => log.Information("Session: {Line}", line),
            TimeProvider.System
        );
    }

    /// <summary>The live session; null while the ladder is climbing or after it failed (inert).</summary>
    public ForwardingSession? Session => lifecycle.Session;

    /// <summary>The ladder failed and nothing is climbing: the plugin does nothing and says so when asked to. A Reconnect is the way out.</summary>
    public bool Inert => lifecycle.Inert;

    /// <summary>A Reconnect (or the load) is climbing the ladder.</summary>
    public bool Reconnecting => lifecycle.Opening;

    /// <summary>Run the ladder once and, if it holds, open the session on a connection of its own.</summary>
    public void Start() => lifecycle.Start();

    /// <summary>By hand (<c>/imebridge reconnect</c>, the settings window): tear down and climb again, whatever the clock says. One at a time.</summary>
    public void Reconnect()
    {
        if (!lifecycle.Reconnect())
            toast.ShowError(Strings.StillConnecting);
    }

    /// <summary>The user's toggle, from the chord, the command or a checkbox: every flip is saved. Inert → a toast, nothing else.</summary>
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

    public FocusSnapshot ReadFocus() => ChatBoxFocus.Read(gui);

    public ToggleKey ToggleKey => config.Current.ToggleKey;

    public void ObserveFocus(bool chatBoxFocused) => lifecycle.ObserveFocus(chatBoxFocused);

    public void Write(UserText text) => writer.Write(text);

    public void Dispose() => Dispose(SessionLifecycle.Grace);

    /// <summary>Tears the session down within <paramref name="budget"/>, what is left of the unload's; a climb still running is cancelled first, so dispose this before the ladder.</summary>
    public void Dispose(TimeSpan budget)
    {
        lifecycle.Dispose(budget);
    }
}

/// <summary>The load-time steps as one <see cref="ISessionSource"/>: the ladder on its throwaway connection, then a live connection, its availability and tray icon watches and the session.</summary>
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
