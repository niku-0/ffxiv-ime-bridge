using FfxivImeBridge.Fcitx;

namespace FfxivImeBridge.Session;

internal interface IInputContextClient : IAsyncDisposable
{
    CompositionState State { get; }

    event Action<InputMethodInfo>? InputMethodChanged;

    event Action<string>? Committed;

    Task FocusIn();

    /// <summary>A Text Field lost focus. Mozc commits on this unless <see cref="Reset"/> came first.</summary>
    void FocusOut();

    void Reset();

    Task<bool> ProcessKeyAsync(KeyEvent key);

    void SendKey(KeyEvent key);

    void SelectCandidate(int index);
    void NextPage();
    void PreviousPage();

    void Abandon();
}

internal interface IInputContextFactory
{
    event Action<bool>? AvailabilityChanged;

    event Action<string>? ConnectionLost;

    event Action? TrayIconChanged;

    Task<string?> GetTrayIconNameAsync(CancellationToken cancellationToken);

    Task<IInputContextClient> CreateContextAsync(CancellationToken cancellationToken);
}
