using GroveGames.Canopy.Processes;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Agents.ClaudeCode;

/// <summary>Creates <c>claude-code</c> agents: Claude Code in headless stream-json mode.</summary>
public sealed partial class ClaudeCodeAgentProvider : IAgentProvider
{
    private readonly ClaudeCodeAgentOptions _options;
    private readonly IProcessHost _processHost;
    private readonly TimeProvider _timeProvider;
    private readonly ILoggerFactory _loggerFactory;
    private readonly int _maxEventBytes;

    /// <summary>Creates the provider.</summary>
    /// <param name="options">Claude Code settings.</param>
    /// <param name="maxEventBytes">Per-event size limit (<c>Canopy:History:MaxEventBytes</c>).</param>
    /// <param name="processHost">Starts the <c>claude</c> process.</param>
    /// <param name="timeProvider">Measures the interrupt timeout.</param>
    /// <param name="loggerFactory">Logs diagnostics for the host.</param>
    public ClaudeCodeAgentProvider(
        ClaudeCodeAgentOptions options,
        int maxEventBytes,
        IProcessHost processHost,
        TimeProvider timeProvider,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(processHost);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _options = options;
        _maxEventBytes = maxEventBytes;
        _processHost = processHost;
        _timeProvider = timeProvider;
        _loggerFactory = loggerFactory;

        if (options.SkipsPermissionChecks())
        {
            LogPermissionsSkipped(loggerFactory.CreateLogger<ClaudeCodeAgentProvider>());
        }
    }

    /// <inheritdoc />
    public string Id => "claude-code";

    /// <inheritdoc />
    public string DisplayName => "Claude Code";

    /// <inheritdoc />
    public AgentCapabilities Capabilities => AgentCapabilities.Interrupt | AgentCapabilities.Resume;

    /// <inheritdoc />
    public IAgent Create(AgentContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new ClaudeCodeAgent(
            _options,
            context,
            _processHost,
            _timeProvider,
            _maxEventBytes,
            _loggerFactory.CreateLogger<ClaudeCodeAgent>());
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Claude Code is configured to skip permission checks (bypassPermissions or --dangerously-skip-permissions). Anyone who can reach Canopy can run any command on this machine.")]
    private static partial void LogPermissionsSkipped(ILogger logger);
}
