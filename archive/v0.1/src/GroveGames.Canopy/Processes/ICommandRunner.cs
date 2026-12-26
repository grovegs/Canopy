using System.Collections.Immutable;

namespace GroveGames.Canopy.Processes;

/// <summary>Runs one-shot commands, such as <c>unity command …</c>.</summary>
public interface ICommandRunner
{
    /// <summary>Runs a command to completion and captures its output.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled; the process tree is killed first.</exception>
    Task<CommandResult> RunAsync(CommandSpec spec, CancellationToken cancellationToken);
}

/// <summary>What to run. Arguments are passed one by one, never joined into a string.</summary>
public sealed record CommandSpec(string FileName, ImmutableArray<string> Arguments)
{
    /// <summary>Working directory, or null for the current one.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Environment overrides. A null value removes the variable.</summary>
    public ImmutableDictionary<string, string?>? Environment { get; init; }

    /// <summary>Kill the process tree and report <see cref="CommandResult.TimedOut"/> after this long.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>The outcome of a command.</summary>
public sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut);
