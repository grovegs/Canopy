using System.Collections.Immutable;
using System.Threading.Channels;

namespace GroveGames.Canopy.Processes;

/// <summary>Starts long-lived processes, such as <c>claude -p</c>.</summary>
public interface IProcessHost
{
    /// <summary>Starts a process with redirected standard input, output and error.</summary>
    IHostedProcess Start(ProcessSpec spec);
}

/// <summary>What to start. Arguments are passed one by one, never joined into a string.</summary>
public sealed record ProcessSpec(string FileName, ImmutableArray<string> Arguments)
{
    /// <summary>Working directory, or null for the current one.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Environment overrides. A null value removes the variable.</summary>
    public ImmutableDictionary<string, string?>? Environment { get; init; }
}

/// <summary>A running process. Disposing kills its process tree.</summary>
public interface IHostedProcess : IAsyncDisposable
{
    /// <summary>Operating system process id.</summary>
    int Id { get; }

    /// <summary>Standard output as UTF-8 lines, without the line terminator. Completes at end of stream.</summary>
    ChannelReader<ReadOnlyMemory<byte>> StandardOutput { get; }

    /// <summary>Standard error as UTF-8 lines, without the line terminator. Completes at end of stream.</summary>
    ChannelReader<ReadOnlyMemory<byte>> StandardError { get; }

    /// <summary>Completes with the exit code when the process exits.</summary>
    Task<int> Exited { get; }

    /// <summary>Writes one line to standard input and flushes it.</summary>
    ValueTask WriteLineAsync(ReadOnlyMemory<byte> line, CancellationToken cancellationToken);

    /// <summary>Kills the process tree. Does nothing if it already exited.</summary>
    void Kill();
}
