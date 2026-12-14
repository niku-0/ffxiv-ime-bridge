using System.Collections.Immutable;
using Dalamud.Plugin.Services;
using FfxivImeBridge.Fcitx.Diagnostics;
using FfxivImeBridge.Session;

namespace FfxivImeBridge;

[GameEdge]
internal sealed class ProbeRunner(IPluginLog log, IChatGui chat) : IDisposable
{
    private readonly object gate = new();
    private readonly CancellationTokenSource disposal = new();
    private ImmutableArray<ProbeStep> steps = ImmutableArray<ProbeStep>.Empty;
    private ProbeReport? report;
    private Task<ProbeReport?>? running;

    public ImmutableArray<ProbeStep> Steps => steps;
    public ProbeReport? Report => Volatile.Read(ref report);
    public bool IsRunning => running is { IsCompleted: false };

    public void Start() => _ = RunAsync(silent: false);

    public Task<ProbeReport?> RunAsync(bool silent)
    {
        lock (gate)
        {
            if (disposal.IsCancellationRequested)
                return Task.FromResult<ProbeReport?>(null);
            if (running is { IsCompleted: false } inFlight)
                return inFlight;
            steps = ImmutableArray<ProbeStep>.Empty;
            Volatile.Write(ref report, null);
            return running = Task.Run(() => ClimbAsync(silent));
        }
    }

    private async Task<ProbeReport?> ClimbAsync(bool silent)
    {
        log.Information("Transport ladder: starting{Silent}", silent ? " (silent)" : "");
        try
        {
            var result = await TransportProbe.RunAsync(onStep: OnStep, cancellationToken: disposal.Token);
            Volatile.Write(ref report, result);
            log.Information("Transport ladder: {Summary}", result.Summary);
            if (!silent)
                chat.Print(Strings.ProbeResult(result.Summary));
            return result;
        }
        catch (OperationCanceledException) when (disposal.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            log.Error(ex, "Transport ladder crashed");
            OnStep(new ProbeStep("crash", ProbeOutcome.Failed, ex.ToString()));
            return null;
        }
    }

    private void OnStep(ProbeStep step)
    {
        ImmutableInterlocked.Update(ref steps, static (list, s) => list.Add(s), step);
        if (step.Outcome == ProbeOutcome.Failed)
            log.Warning("Transport ladder: {Step}", step.ToString());
        else
            log.Information("Transport ladder: {Step}", step.ToString());
    }

    public void Dispose() => Dispose(SessionLifecycle.Grace);

    public void Dispose(TimeSpan budget)
    {
        Task? toAwait;
        lock (gate)
        {
            disposal.Cancel();
            toAwait = running;
        }
        try
        {
            if (toAwait is not null && budget > TimeSpan.Zero)
                toAwait.Wait(budget);
        }
        catch (AggregateException) { }
        disposal.Dispose();
    }
}
