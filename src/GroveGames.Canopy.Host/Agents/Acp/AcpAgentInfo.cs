using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents.Acp;

public sealed class AcpAgentInfo
{
    private readonly string _id;
    private readonly string _name;
    private readonly string _icon;
    private readonly string _command;
    private readonly ImmutableArray<string> _arguments;
    private readonly string _installCommand;
    private readonly AgentSignInMethod _signInMethod;
    private readonly string _skipMode;
    private readonly string _skipCommand;
    private readonly string _chatDirectory;
    private readonly string _chatExtension;
    private readonly string _lockError;
    private readonly ImmutableArray<AgentChoice> _modes;
    private readonly string _modeFlag;
    private readonly bool _takesInterjections;

    public static AcpAgentInfo Codex { get; } = new AcpAgentInfo(
        "codex",
        "Codex",
        "M8,1.8 L13.4,4.9 V11.1 L8,14.2 L2.6,11.1 V4.9 Z M5.4,6.2 L7.4,8 L5.4,9.8 M8.6,10 H10.8",
        "codex-acp",
        [],
        OperatingSystem.IsWindows() ? "npm.cmd install -g @agentclientprotocol/codex-acp" : "npm install -g --prefix ~/.local @agentclientprotocol/codex-acp",
        new AgentSignInMethod("chat-gpt", "Sign in with ChatGPT"),
        "agent-full-access",
        "logout",
        Path.Combine(GetHome("CODEX_HOME", ".codex"), "thread-writer-locks"),
        ".lock",
        "already has an active writer",
        [AgentModes.Create("read-only", AgentModes.AskFirst), AgentModes.Create("workspace-write", AgentModes.AcceptEdits), AgentModes.Create("agent", AgentModes.Auto)]);

    public static AcpAgentInfo Antigravity { get; } = new AcpAgentInfo(
        "antigravity",
        "Antigravity",
        "M2.2,13.4 C5.4,13.4 5.2,2.6 8,2.6 C10.8,2.6 10.6,13.4 13.8,13.4",
        "agy",
        ["acp"],
        OperatingSystem.IsWindows() ? "irm https://antigravity.google/cli/install.ps1 | iex" : "curl -fsSL https://antigravity.google/cli/install.sh | bash",
        new AgentSignInMethod("oauth-personal", "Sign in with Google"),
        string.Empty,
        string.Empty,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity-cli", "conversations"),
        ".db",
        string.Empty,
        [AgentModes.Create("default", AgentModes.AskFirst), AgentModes.Create("accept-edits", AgentModes.AcceptEdits), AgentModes.Create("plan", AgentModes.PlanFirst)]);

    public static AcpAgentInfo Grok { get; } = new AcpAgentInfo(
        "grok",
        "Grok",
        "M12.2,4.2 A5.6,5.6 0 1 0 13.4,6.6 M5.6,10.4 L14.2,1.8",
        "grok",
        ["agent", "stdio"],
        OperatingSystem.IsWindows() ? "irm https://x.ai/cli/unified/install.ps1 | iex" : "curl -fsSL https://x.ai/cli/unified/install.sh | bash",
        new AgentSignInMethod("grok.com", "Sign in with Grok"),
        string.Empty,
        "always-approve",
        Path.Combine(GetHome("GROK_HOME", ".grok"), "agent-host", "session-leases"),
        ".lock",
        "is open in another grok process",
        [AgentModes.Create(string.Empty, AgentModes.Own), AgentModes.Create("default", AgentModes.AskFirst), AgentModes.Create("acceptEdits", AgentModes.AcceptEdits), AgentModes.Create("auto", AgentModes.Auto)],
        "--permission-mode",
        takesInterjections: true);

    public string Id => _id;
    public string Name => _name;
    public string Icon => _icon;
    public string Command => _command;
    public ImmutableArray<string> Arguments => _arguments;
    public string InstallCommand => _installCommand;
    public AgentSignInMethod SignInMethod => _signInMethod;

    public string SkipMode => _skipMode;
    public string SkipCommand => _skipCommand;
    public string ChatDirectory => _chatDirectory;
    public string ChatExtension => _chatExtension;
    public string LockError => _lockError;
    public ImmutableArray<AgentChoice> Modes => _modes;
    public string ModeFlag => _modeFlag;
    public bool TakesInterjections => _takesInterjections;

    public AcpAgentInfo(string id, string name, string icon, string command, ImmutableArray<string> arguments, string installCommand, AgentSignInMethod signInMethod, string skipMode, string skipCommand, string chatDirectory = "", string chatExtension = "", string lockError = "", ImmutableArray<AgentChoice> modes = default, string modeFlag = "", bool takesInterjections = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(command);

        _id = id;
        _name = name;
        _icon = icon;
        _command = command;
        _arguments = arguments;
        _installCommand = installCommand;
        _signInMethod = signInMethod;
        _skipMode = skipMode;
        _skipCommand = skipCommand;
        _chatDirectory = chatDirectory;
        _chatExtension = chatExtension;
        _lockError = lockError;
        _modes = modes.IsDefault ? [] : modes;
        _modeFlag = modeFlag;
        _takesInterjections = takesInterjections;
    }

    private static string GetHome(string variable, string folder)
    {
        return Environment.GetEnvironmentVariable(variable) is { Length: > 0 } home ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder);
    }
}
