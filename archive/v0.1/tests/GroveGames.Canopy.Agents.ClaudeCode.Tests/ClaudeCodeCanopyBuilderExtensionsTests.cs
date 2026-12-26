using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Agents.ClaudeCode;
using GroveGames.Canopy.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy.Agents.ClaudeCode.Tests;

public sealed class ClaudeCodeCanopyBuilderExtensionsTests
{
    [Fact]
    public async Task AddClaudeCodeAgent_Registered_ProvidesClaudeCodeAgent()
    {
        // Arrange
        await using var provider = BuildProvider(new Dictionary<string, string?>());

        // Act
        var agentProvider = Assert.Single(provider.GetServices<IAgentProvider>());

        // Assert
        Assert.Equal("claude-code", agentProvider.Id);
        Assert.Equal(AgentCapabilities.Interrupt | AgentCapabilities.Resume, agentProvider.Capabilities);
    }

    [Fact]
    public async Task AddClaudeCodeAgent_Configuration_BindsOptions()
    {
        // Arrange
        var settings = new Dictionary<string, string?>
        {
            ["Agents:ClaudeCode:ExecutablePath"] = "/opt/claude/bin/claude",
            ["Agents:ClaudeCode:AllowedTools:0"] = "Bash(unity:*)",
            ["Agents:ClaudeCode:AllowedTools:1"] = "Read",
        };
        await using var provider = BuildProvider(settings);

        // Act
        var options = provider.GetRequiredService<IOptions<ClaudeCodeAgentOptions>>().Value;

        // Assert
        Assert.Equal("/opt/claude/bin/claude", options.ExecutablePath);
        Assert.Equal(["Bash(unity:*)", "Read"], options.AllowedTools);
        Assert.Equal("acceptEdits", options.PermissionMode);
    }

    [Fact]
    public async Task AddClaudeCodeAgent_CalledTwice_RegistersOneProvider()
    {
        // Arrange
        var services = new ServiceCollection();
        var builder = services.AddCanopy(new ConfigurationBuilder().Build());

        // Act
        builder.AddClaudeCodeAgent().AddClaudeCodeAgent();
        await using var provider = services.BuildServiceProvider();

        // Assert
        Assert.Single(provider.GetServices<IAgentProvider>());
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<ISessionStateStore, TestSessionStateStore>();
        services.AddCanopy(configuration).AddClaudeCodeAgent();
        return services.BuildServiceProvider();
    }

    private sealed class TestSessionStateStore : ISessionStateStore
    {
        public ValueTask<string?> GetAgentSessionIdAsync(string projectPath, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<string?>(null);
        }

        public ValueTask SetAgentSessionIdAsync(string projectPath, string sessionId, CancellationToken cancellationToken)
        {
            return ValueTask.CompletedTask;
        }
    }
}
