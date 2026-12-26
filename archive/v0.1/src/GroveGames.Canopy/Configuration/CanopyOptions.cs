using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy.Configuration;

/// <summary>Which providers the session uses (<c>Canopy:Agent</c>, <c>Canopy:Engine</c>).</summary>
public sealed class CanopyOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Canopy";

    /// <summary>Creates empty options.</summary>
    public CanopyOptions()
    {
        Agent = string.Empty;
        Engine = string.Empty;
    }

    /// <summary>Id of the agent provider, for example <c>claude-code</c>.</summary>
    [Required]
    public string Agent { get; set; }

    /// <summary>Id of the engine provider, for example <c>unity</c>.</summary>
    [Required]
    public string Engine { get; set; }
}

/// <summary>Source-generated validator for <see cref="CanopyOptions"/>.</summary>
[OptionsValidator]
internal sealed partial class CanopyOptionsValidator : IValidateOptions<CanopyOptions>;
