using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Agents.Claude;

public sealed class ClaudeAgent : IAgent
{
    private const string CommandName = "claude";
    private const string SubscriptionMethod = "claudeai";
    private const string ConsoleMethod = "console";

    private readonly ImmutableArray<AgentSignInMethod> _signInMethods;
    private readonly string? _configuredCommand;
    private string? _command;
    private string? _path;
    private ImmutableArray<ClaudeModel> _models;

    public string Name => "Claude";
    public string InstallHint => "npm install -g @anthropic-ai/claude-code";
    public ImmutableArray<AgentSignInMethod> SignInMethods => _signInMethods;

    public ClaudeAgent(string? command)
    {
        _configuredCommand = command;
        _models = [];
        _signInMethods =
        [
            new AgentSignInMethod(SubscriptionMethod, "Sign in with Claude"),
            new AgentSignInMethod(ConsoleMethod, "Use Anthropic Console (API billing)"),
        ];
    }

    public async Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        _path = await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false);
        _command = _configuredCommand ?? LoginShell.Find(CommandName, _path);

        if (_command is null)
        {
            return AgentStatus.NotInstalled;
        }

        try
        {
            var result = await CommandRunner.RunAsync(CreateStartInfo(["auth", "status"]), cancellationToken).ConfigureAwait(false);
            return ReadStatus(result.Output);
        }
        catch (Win32Exception)
        {
            return AgentStatus.NotInstalled;
        }
    }

    // The CLI opens the browser and keeps the credentials. Canopy only waits for it to finish.
    public async Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(methodId);

        var result = await CommandRunner.RunAsync(CreateStartInfo(["auth", "login", "--" + methodId]), cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    // Asking for the models sends nothing to the model, and the CLI leaves when it has answered.
    public async Task<ImmutableArray<AgentOption>> GetOptionsAsync(ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken)
    {
        if (_models.IsEmpty)
        {
            string[] arguments = ["-p", "--verbose", "--input-format", "stream-json", "--output-format", "stream-json"];

            try
            {
                var result = await CommandRunner.RunAsync(CreateStartInfo(arguments), ClaudeRequest.Initialize, cancellationToken).ConfigureAwait(false);
                _models = ClaudeOptions.ReadModels(result.Output);
            }
            catch (Exception exception) when (exception is Win32Exception or IOException)
            {
                // The chat works without a choice.
            }
        }

        return ClaudeOptions.Create(_models, chosen);
    }

    public Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // AskUserQuestion draws a form in the CLI. Without it the agent asks in plain text, which a chat already handles.
        List<string> arguments =
        [
            "-p",
            "--verbose",
            "--input-format", "stream-json",
            "--output-format", "stream-json",
            "--include-partial-messages",
            "--permission-prompt-tool", "stdio",
            "--disallowedTools", "AskUserQuestion",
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
        return Task.FromResult<IAgentSession>(new ClaudeSession(startInfo));
    }

    // A broken installation prints an error instead of JSON.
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
