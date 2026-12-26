using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Terminals;

public sealed class TerminalCommand
{
    private const string FallbackShell = "/bin/sh";

    private readonly string _fileName;
    private readonly ImmutableArray<string> _arguments;
    private readonly string _workingDirectory;

    public string FileName => _fileName;
    public ImmutableArray<string> Arguments => _arguments;
    public string WorkingDirectory => _workingDirectory;

    public TerminalCommand(string fileName, ImmutableArray<string> arguments, string workingDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentException.ThrowIfNullOrEmpty(workingDirectory);

        _fileName = fileName;
        _arguments = arguments.IsDefault ? [] : arguments;
        _workingDirectory = workingDirectory;
    }

    public static TerminalCommand CreateLoginShell(string workingDirectory)
    {
        var shell = Environment.GetEnvironmentVariable("SHELL");
        return new TerminalCommand(string.IsNullOrEmpty(shell) ? FallbackShell : shell, ["-l"], workingDirectory);
    }
}
