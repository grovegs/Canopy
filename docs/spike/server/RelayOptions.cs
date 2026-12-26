namespace GroveGames.RemoteDev.Relay;

public sealed class RelayOptions
{
    public const string SectionName = "Relay";

    /// <summary>Absolute path of the Unity project. Claude runs here and the Unity CLI targets it.</summary>
    public string UnityProjectPath { get; set; } = string.Empty;

    /// <summary>Claude Code executable. On Windows an npm install is "claude.cmd"; the native installer is "claude".</summary>
    public string ClaudePath { get; set; } = "claude";

    /// <summary>Extra arguments for every Claude start, e.g. "--permission-mode", "acceptEdits".</summary>
    public string[] ClaudeExtraArgs { get; set; } = [];

    /// <summary>Unity CLI executable.</summary>
    public string UnityCliPath { get; set; } = "unity";

    /// <summary>Button name → Unity CLI arguments. "--project-path" is appended automatically.</summary>
    public Dictionary<string, string[]> UnityActions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int UnityCommandTimeoutSeconds { get; set; } = 120;

    /// <summary>Render Streaming WebApp running on this PC. Everything outside /relay is proxied here.</summary>
    public string GameViewUpstream { get; set; } = "http://127.0.0.1:8080";

    /// <summary>Page of the WebApp shown in the Game View pane, e.g. the receiver sample.</summary>
    public string GameViewPath { get; set; } = "/receiver/index.html";

    /// <summary>How many recent events a reconnecting phone receives.</summary>
    public int HistoryLimit { get; set; } = 500;
}
