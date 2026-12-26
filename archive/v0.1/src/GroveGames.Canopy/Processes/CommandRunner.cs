namespace GroveGames.Canopy.Processes;

/// <summary><see cref="ICommandRunner"/> backed by <see cref="System.Diagnostics.Process"/>.</summary>
public sealed class CommandRunner : ICommandRunner
{
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a runner. Timeouts are measured with <paramref name="timeProvider"/>.</summary>
    public CommandRunner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<CommandResult> RunAsync(CommandSpec spec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();

        using var process = ProcessStartup.Create(
            spec.FileName,
            spec.Arguments,
            spec.WorkingDirectory,
            spec.Environment,
            redirectStandardInput: false);
        using var timeoutSource = spec.Timeout is { } timeout
            ? new CancellationTokenSource(timeout, _timeProvider)
            : new CancellationTokenSource();
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        process.Start();
        var standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            ProcessStartup.KillTree(process);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            timedOut = true;
        }

        return new CommandResult(
            process.ExitCode,
            await standardOutput.ConfigureAwait(false),
            await standardError.ConfigureAwait(false),
            timedOut);
    }
}
