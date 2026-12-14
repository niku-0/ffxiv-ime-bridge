namespace FfxivImeBridge;

internal static class TaskExtensions
{
    public static void OnFault(this Task task, Action<Exception> handle) =>
        task.ContinueWith(
            t => handle(t.Exception!.InnerException ?? t.Exception),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
}
