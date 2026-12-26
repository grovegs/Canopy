using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GroveGames.Canopy;

/// <summary>Returned by <c>AddCanopy</c>; providers add themselves through extension methods on it.</summary>
public interface ICanopyBuilder
{
    /// <summary>The service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>The <c>Canopy</c> configuration section. Providers bind their options from it.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class CanopyBuilder : ICanopyBuilder
{
    public CanopyBuilder(IServiceCollection services, IConfiguration configuration)
    {
        Services = services;
        Configuration = configuration;
    }

    public IServiceCollection Services { get; }

    public IConfiguration Configuration { get; }
}
