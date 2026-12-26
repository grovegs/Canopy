namespace GroveGames.Canopy.Processes;

/// <summary><see cref="IProcessHost"/> backed by <see cref="System.Diagnostics.Process"/>.</summary>
public sealed class ProcessHost : IProcessHost
{
    /// <inheritdoc />
    public IHostedProcess Start(ProcessSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var process = ProcessStartup.Create(
            spec.FileName,
            spec.Arguments,
            spec.WorkingDirectory,
            spec.Environment,
            redirectStandardInput: true);
        try
        {
            process.Start();
        }
        catch
        {
            process.Dispose();
            throw;
        }

        return new HostedProcess(process);
    }
}
