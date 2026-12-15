using FfxivImeBridge.Capture;
using FfxivImeBridge.Fcitx;
using FfxivImeBridge.Session;

namespace FfxivImeBridge.Tests;

internal sealed class FakeInputContext : IInputContextClient
{
    public List<string> Calls { get; } = new();

    public List<string> Order { get; } = new();
    public bool Disposed { get; private set; }

    public bool Abandoned { get; private set; }

    public List<KeyEvent> Asked { get; } = new();

    public List<KeyEvent> Sent { get; } = new();

    public bool Handled { get; set; }

    public Queue<Task<bool>> Replies { get; } = new();

    public CompositionState State { get; set; } = CompositionState.Idle;

    public event Action<InputMethodInfo>? InputMethodChanged;
    public event Action<string>? Committed;

    public TaskCompletionSource? FocusInReply { get; set; }

    public Task FocusIn()
    {
        Calls.Add("FocusIn");
        Order.Add("FocusIn");
        return FocusInReply?.Task ?? Task.CompletedTask;
    }

    public void FocusOut() => Calls.Add("FocusOut");

    public void Reset() => Calls.Add("Reset");

    public Task<bool> ProcessKeyAsync(KeyEvent key)
    {
        Asked.Add(key);
        Order.Add("Ask");
        return Replies.TryDequeue(out var reply) ? reply : Task.FromResult(Handled);
    }

    public void SendKey(KeyEvent key) => Sent.Add(key);

    public void SelectCandidate(int index) => Calls.Add($"SelectCandidate {index}");

    public void NextPage() => Calls.Add("NextPage");

    public void PreviousPage() => Calls.Add("PrevPage");

    public TaskCompletionSource? BlockDisposal { get; set; }

    public async ValueTask DisposeAsync()
    {
        if (BlockDisposal is { } block)
            await block.Task;
        Disposed = true;
        Calls.Add("Dispose");
    }

    public void Abandon()
    {
        Abandoned = true;
        Calls.Add("Abandon");
    }

    public void RaiseInputMethod(string uniqueName)
    {
        InputMethodChanged?.Invoke(new InputMethodInfo(uniqueName));
    }

    public void RaiseCommit(string text) => Committed?.Invoke(text);

    public void Compose(string preedit) => State = State with { Preedit = new Preedit([new TextSegment(preedit, TextFormat.Underline)], 0) };

    public void StopComposing() => State = CompositionState.Idle;
}

internal sealed class FakeFcitx : IInputContextFactory
{
    public List<FakeInputContext> Created { get; } = new();

    public TaskCompletionSource<IInputContextClient>? PendingCreation { get; set; }

    public event Action<bool>? AvailabilityChanged;
    public event Action<string>? ConnectionLost;
    public event Action? TrayIconChanged;

    public string? TrayIcon { get; set; }

    public Queue<Task<string?>> TrayIconReplies { get; } = new();

    public Task<string?> GetTrayIconNameAsync(CancellationToken cancellationToken) =>
        TrayIconReplies.TryDequeue(out var reply) ? reply : Task.FromResult(TrayIcon);

    public void ChangeTrayIcon(string? icon)
    {
        TrayIcon = icon;
        TrayIconChanged?.Invoke();
    }

    public Task<IInputContextClient> CreateContextAsync(CancellationToken cancellationToken)
    {
        if (PendingCreation is { } pending)
        {
            PendingCreation = null;
            return pending.Task;
        }
        var context = new FakeInputContext();
        Created.Add(context);
        return Task.FromResult<IInputContextClient>(context);
    }

    public void Leave() => AvailabilityChanged?.Invoke(false);

    public void Return() => AvailabilityChanged?.Invoke(true);

    public void Die(string reason) => ConnectionLost?.Invoke(reason);
}

internal sealed class FakeKeyState : IKeyStateReader
{
    public Modifiers Modifiers { get; set; }

    public Modifiers Read() => Modifiers;
}
