using GroveGames.Canopy;
using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Configuration;
using GroveGames.Canopy.Engines;
using GroveGames.Canopy.Events;
using GroveGames.Canopy.Processes;
using GroveGames.Canopy.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the Canopy core.</summary>
public static class CanopyServiceCollectionExtensions
{
    /// <summary>
    /// Registers options (validated on start), the event hub, process helpers, session state and the
    /// session. The agent and engine are picked from the registered providers by
    /// <c>Canopy:Agent</c> and <c>Canopy:Engine</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The <c>Canopy</c> configuration section.</param>
    public static ICanopyBuilder AddCanopy(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<CanopyOptions>().Bind(configuration).ValidateOnStart();
        services.AddOptions<WorkspaceOptions>().Bind(configuration.GetSection(WorkspaceOptions.SectionName)).ValidateOnStart();
        services.AddOptions<HistoryOptions>().Bind(configuration.GetSection(HistoryOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<CanopyOptions>, CanopyOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WorkspaceOptions>, WorkspaceOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<HistoryOptions>, HistoryOptionsValidator>());

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ICommandRunner>(static provider => new CommandRunner(provider.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<IProcessHost, ProcessHost>();
        services.TryAddSingleton<ISessionStateStore>(static _ => new FileSessionStateStore(FileSessionStateStore.DefaultPath));

        services.TryAddSingleton(static provider => new EventHub(
            provider.GetRequiredService<IOptions<HistoryOptions>>().Value,
            provider.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<IEventHub>(static provider => provider.GetRequiredService<EventHub>());
        services.TryAddSingleton<IEventSink>(static provider => provider.GetRequiredService<EventHub>());

        services.TryAddSingleton<ICanopySession>(static provider => CreateSession(provider));

        return new CanopyBuilder(services, configuration);
    }

    private static CanopySession CreateSession(IServiceProvider provider)
    {
        var options = provider.GetRequiredService<IOptions<CanopyOptions>>().Value;
        var agentProvider = SelectProvider(provider.GetServices<IAgentProvider>(), options.Agent, static p => p.Id, "agent");
        var engineProvider = SelectProvider(provider.GetServices<IEngineProvider>(), options.Engine, static p => p.Id, "engine");

        return new CanopySession(
            agentProvider,
            engineProvider,
            provider.GetRequiredService<IOptions<WorkspaceOptions>>().Value,
            provider.GetRequiredService<IEventSink>(),
            provider.GetRequiredService<ISessionStateStore>(),
            provider.GetService<ILogger<CanopySession>>() ?? NullLogger<CanopySession>.Instance);
    }

    private static T SelectProvider<T>(IEnumerable<T> providers, string id, Func<T, string> getId, string kind)
        where T : class
    {
        T? selected = null;
        var registered = new List<string>();
        foreach (var candidate in providers)
        {
            var candidateId = getId(candidate);
            if (registered.Contains(candidateId))
            {
                throw new InvalidOperationException($"More than one {kind} provider is registered with id '{candidateId}'.");
            }

            registered.Add(candidateId);
            if (string.Equals(candidateId, id, StringComparison.Ordinal))
            {
                selected = candidate;
            }
        }

        if (selected is null)
        {
            var available = registered.Count == 0 ? "none" : string.Join(", ", registered);
            throw new InvalidOperationException($"Unknown {kind} '{id}'. Registered {kind}s: {available}.");
        }

        return selected;
    }
}
