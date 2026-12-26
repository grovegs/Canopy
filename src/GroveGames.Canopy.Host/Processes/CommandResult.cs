namespace GroveGames.Canopy.Host.Processes;

public readonly struct CommandResult
{
    private readonly int _exitCode;
    private readonly string _output;

    public int ExitCode => _exitCode;
    public string Output => _output;

    public CommandResult(int exitCode, string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        _exitCode = exitCode;
        _output = output;
    }
}
