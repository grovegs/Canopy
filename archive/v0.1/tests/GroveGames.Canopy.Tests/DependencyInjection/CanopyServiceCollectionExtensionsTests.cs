using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Configuration;
using GroveGames.Canopy.Engines;
using GroveGames.Canopy.Events;
using GroveGames.Canopy.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy.Tests.DependencyInjection;

public sealed class CanopyServiceCollectionExtensionsTests
{
    [Fact]
    public async Task AddCanopy_ValidConfiguration_ResolvesSessionWithSelectedProviders()
    {
        // Arrange
        await using var provider = BuildProvider(DefaultSettings());

        // Act
        var session = provider.GetRequiredService<ICanopySession>();

        // Assert
        Assert.Equal("test-agent", session.AgentProvider.Id);
        Assert.Equal("test-engine", session.EngineProvider.Id);
    }

    [Fact]
    public void AddCanopy_HistorySection_BindsOptions()
    {
        // Arrange
        var settings = DefaultSettings();
        settings["History:Capacity"] = "50";
        using var provider = BuildProvider(settings);

        // Act
        var options = provider.GetRequiredService<IOptions<HistoryOptions>>().Value;

        // Assert
        Assert.Equal(50, options.Capacity);
        Assert.Equal(16 * 1024, options.MaxEventBytes);
    }

    [Fact]
    public void AddCanopy_EventSinkAndHub_AreTheSameInstance()
    {
        // Arrange
        using var provider = BuildProvider(DefaultSettings());

        // Act
        var sink = provider.GetRequiredService<IEventSink>();
        var hub = provider.GetRequiredService<IEventHub>();

        // Assert
        Assert.Same(sink, hub);
    }

    [Fact]
    public void AddCanopy_UnknownAgent_ThrowsListingRegisteredAgents()
    {
        // Arrange
        var settings = DefaultSettings();
        settings["Agent"] = "codex";
        using var provider = BuildProvider(settings);

        // Act
        var exception = Record.Exception(() => provider.GetRequiredService<ICanopySession>());

        // Assert
        var invalid = Assert.IsType<InvalidOperationException>(exception);
        Assert.Equal("Unknown agent 'codex'. Registered agents: test-agent.", invalid.Message);
    }

    [Fact]
    public async Task AddCanopy_InvalidOptions_FailsStartupValidation()
    {
        // Arrange
        var settings = DefaultSettings();
        settings["History:Capacity"] = "0";
        settings.Remove("Workspace:ProjectPath");
        await using var provider = BuildProvider(settings);
        var validator = provider.GetRequiredService<IAsyncStartupValidator>();

        // Act
        var exception = await Record.ExceptionAsync(
            async () => await validator.ValidateAsync(TestContext.Current.CancellationToken));

        // Assert: every invalid section is reported, not just the first.
        var aggregate = Assert.IsType<AggregateException>(exception);
        Assert.Collection(
            aggregate.InnerExceptions,
            first => Assert.IsType<OptionsValidationException>(first),
            second => Assert.IsType<OptionsValidationException>(second));
    }

    private static Dictionary<string, string?> DefaultSettings()
    {
        return new Dictionary<string, string?>
        {
            ["Agent"] = "test-agent",
            ["Engine"] = "test-engine",
            ["Workspace:ProjectPath"] = "/projects/game",
        };
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<ISessionStateStore, TestSessionStateStore>();
        services.AddSingleton<IAgentProvider, TestAgentProvider>();
        services.AddSingleton<IEngineProvider, TestEngineProvider>();
        services.AddCanopy(configuration);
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

    private sealed class TestAgentProvider : IAgentProvider
    {
        public string Id => "test-agent";

        public string DisplayName => "Test Agent";

        public AgentCapabilities Capabilities => AgentCapabilities.None;

        public IAgent Create(AgentContext context)
        {
            throw new NotSupportedException("Not used by these tests.");
        }
    }

    private sealed class TestEngineProvider : IEngineProvider
    {
        public string Id => "test-engine";

        public string DisplayName => "Test Engine";

        public IEngine Create(EngineContext context)
        {
            throw new NotSupportedException("Not used by these tests.");
        }
    }
}
