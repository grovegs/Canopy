using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Agents.Claude;

public sealed class ClaudeAgent : IAgent
{
    private const string UnusedTools = "AskUserQuestion,ListAgents,ReportFindings,ScheduleWakeup,Workflow";

    private const string CommandName = "claude";
    private const string SubscriptionMethod = "claudeai";
    private const string ConsoleMethod = "console";

    private readonly ImmutableArray<AgentSignInMethod> _signInMethods;
    private readonly string? _configuredCommand;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, ClaudeOffer> _offers;
    private readonly AgentUsage _usage;
    private string? _command;
    private string? _path;
    private int _isAskingUsage;

    public string Id => "claude";
    public string Name => "Claude";
    public string Icon => "M9.8,8.3 L14.9,9.1 M9.3,9.3 L12.2,12.3 M8.3,9.8 L9.1,14.9 M7.2,9.6 L5.3,13.3 M6.4,8.8 L1.8,11.2 M6.2,7.7 L2.1,7 M6.7,6.7 L3.1,3 M7.7,6.2 L7.1,2.1 M8.8,6.4 L11.2,1.8 M9.6,7.2 L13.4,5.3";
    public string InstallCommand => OperatingSystem.IsWindows() ? "irm https://claude.ai/install.ps1 | iex" : "curl -fsSL https://claude.ai/install.sh | bash";
    public ImmutableArray<AgentSignInMethod> SignInMethods => _signInMethods;
    public bool LocksChats => false;
    public AgentUsage Usage => _usage;

    public ClaudeAgent(string? command, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _configuredCommand = command;
        _timeProvider = timeProvider;
        _offers = new ConcurrentDictionary<string, ClaudeOffer>();
        _usage = new AgentUsage();
        _signInMethods =
        [
            new AgentSignInMethod(SubscriptionMethod, "Sign in with Claude"),
            new AgentSignInMethod(ConsoleMethod, "Use Anthropic Console (API billing)"),
        ];
    }

    public async Task<bool> IsInstalledAsync(CancellationToken cancellationToken)
    {
        _path = await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false);
        _command = _configuredCommand ?? LoginShell.Find(CommandName, LoginShell.AddUserFolder(_path));
        return _command is not null;
    }

    public Task<AgentInstallResult> InstallAsync(CancellationToken cancellationToken)
    {
        return AgentInstaller.RunAsync(InstallCommand, cancellationToken);
    }

    public async Task<AgentStatus> GetStatusAsync(string directory, CancellationToken cancellationToken)
    {
        if (!await IsInstalledAsync(cancellationToken).ConfigureAwait(false))
        {
            return AgentStatus.NotInstalled;
        }

        try
        {
            var result = await CommandRunner.RunAsync(CreateStartInfo(["auth", "status"]), cancellationToken).ConfigureAwait(false);
            var status = ReadStatus(result.Output);

            if (status == AgentStatus.Ready)
            {
                _ = LoadUsageAsync(directory, cancellationToken);
            }

            return status;
        }
        catch (Win32Exception)
        {
            return AgentStatus.NotInstalled;
        }
    }

    public async Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(methodId);

        var result = await CommandRunner.RunAsync(CreateStartInfo(["auth", "login", "--" + methodId]), cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    public async Task<AgentFeatures> GetFeaturesAsync(string directory, ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (!_offers.TryGetValue(directory, out var offer))
        {
            try
            {
                var result = await CommandRunner.RunAsync(CreateQuestionInfo(directory), ClaudeRequest.Initialize, cancellationToken).ConfigureAwait(false);
                offer = ClaudeOptions.Read(result.Output);
            }
            catch (Exception exception) when (exception is Win32Exception or IOException)
            {
            }

            if (offer is null)
            {
                return default;
            }

            _offers[directory] = offer;
        }

        return new AgentFeatures(ClaudeOptions.Create(offer, chosen), offer.Commands);
    }

    public string GetChatVersion(string sessionId)
    {
        return ClaudeSessions.GetVersion(Path.Combine(GetHome(), "projects"), sessionId);
    }

    public async Task<string?> FindHolderAsync(string sessionId, CancellationToken cancellationToken)
    {
        return (await FindProgramAsync(sessionId, cancellationToken).ConfigureAwait(false))?.Name;
    }

    public async Task<bool> CloseHolderAsync(string sessionId, string holder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(holder);

        var program = await FindProgramAsync(sessionId, cancellationToken).ConfigureAwait(false);
        return program is null || (program.Name == holder && await program.CloseAsync(_timeProvider, cancellationToken).ConfigureAwait(false));
    }

    public Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        List<string> arguments =
        [
            "-p",
            "--verbose",
            "--input-format", "stream-json",
            "--output-format", "stream-json",
            "--include-partial-messages",
            "--replay-user-messages",
            "--permission-prompt-tool", "stdio",
            "--disallowedTools", UnusedTools,
        ];

        if (options.Instructions.Length > 0)
        {
            arguments.AddRange(["--append-system-prompt", options.Instructions]);
        }

        if (options.SessionId is { } sessionId)
        {
            arguments.AddRange(["--resume", sessionId]);
        }

        ClaudeOptions.AddArguments(arguments, options.Settings);
        var startInfo = CreateStartInfo([.. arguments]);
        startInfo.WorkingDirectory = options.WorkingDirectory;
        return Task.FromResult<IAgentSession>(new ClaudeSession(startInfo, _usage, ClaudeOptions.FindMode(options.Settings)));
    }

    private Task<HoldingProgram?> FindProgramAsync(string sessionId, CancellationToken cancellationToken)
    {
        return HoldingProgram.FindByProcessAsync(ClaudeSessions.Find(Path.Combine(GetHome(), "sessions"), sessionId), Environment.ProcessId, Name, cancellationToken);
    }

    private static string GetHome()
    {
        return Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } home ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
    }

    internal static AgentStatus ReadStatus(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            return document.RootElement.TryGetProperty("loggedIn"u8, out var loggedIn) && loggedIn.ValueKind == JsonValueKind.True
                ? AgentStatus.Ready
                : AgentStatus.SignedOut;
        }
        catch (JsonException)
        {
            return AgentStatus.NotInstalled;
        }
    }

    private async Task LoadUsageAsync(string directory, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _isAskingUsage, 1) == 1)
        {
            return;
        }

        try
        {
            var result = await CommandRunner.RunAsync(CreateQuestionInfo(directory), ClaudeUsage.Request, cancellationToken).ConfigureAwait(false);

            if (ClaudeUsage.TryRead(result.Output, out var meters))
            {
                _usage.Set(meters);
            }
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or OperationCanceledException)
        {
        }
        finally
        {
            Interlocked.Exchange(ref _isAskingUsage, 0);
        }
    }

    private ProcessStartInfo CreateQuestionInfo(string directory)
    {
        var startInfo = CreateStartInfo(["-p", "--verbose", "--input-format", "stream-json", "--output-format", "stream-json"]);
        startInfo.WorkingDirectory = directory;
        return startInfo;
    }

    private ProcessStartInfo CreateStartInfo(string[] arguments)
    {
        if (_command is null)
        {
            throw new InvalidOperationException("The agent is not installed.");
        }

        var startInfo = new ProcessStartInfo(_command, arguments);
        startInfo.Environment["PATH"] = _path;
        return startInfo;
    }
}
