using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Agents.ClaudeCode;
using GroveGames.Canopy.Configuration;
using GroveGames.Canopy.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy;

/// <summary>Registers the Claude Code agent provider.</summary>
public static class ClaudeCodeCanopyBuilderExtensions
{
    /// <summary>
    /// Adds the <c>claude-code</c> agent provider and binds <c>Canopy:Agents:ClaudeCode</c>,
    /// validated on start.
    /// </summary>
    public static ICanopyBuilder AddClaudeCodeAgent(this ICanopyBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        services.AddOptions<ClaudeCodeAgentOptions>()
            .Bind(builder.Configuration.GetSection(ClaudeCodeAgentOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ClaudeCodeAgentOptions>, ClaudeCodeAgentOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAgentProvider, ClaudeCodeAgentProvider>(
            static provider => new ClaudeCodeAgentProvider(
                provider.GetRequiredService<IOptions<ClaudeCodeAgentOptions>>().Value,
                provider.GetRequiredService<IOptions<HistoryOptions>>().Value.MaxEventBytes,
                provider.GetRequiredService<IProcessHost>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance)));

        return builder;
    }
}
