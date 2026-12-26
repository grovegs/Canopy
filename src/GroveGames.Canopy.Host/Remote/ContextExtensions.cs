namespace GroveGames.Canopy.Host.Remote;

internal static class ContextExtensions
{
    // Runs there, and continues here when it is done.
    public static Task<T> InvokeAsync<T>(this SynchronizationContext context, Func<T> function)
    {
        var source = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Post(
            _ =>
            {
                try
                {
                    source.SetResult(function());
                }
                catch (Exception exception)
                {
                    source.SetException(exception);
                }
            },
            null);
        return source.Task;
    }
}
