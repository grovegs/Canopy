using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy.Configuration;

/// <summary>The game project the session works on (<c>Canopy:Workspace</c>).</summary>
public sealed class WorkspaceOptions
{
    /// <summary>Configuration section name, relative to <c>Canopy</c>.</summary>
    public const string SectionName = "Workspace";

    /// <summary>Creates empty options.</summary>
    public WorkspaceOptions()
    {
        ProjectPath = string.Empty;
    }

    /// <summary>Absolute path of the game project folder.</summary>
    [Required]
    public string ProjectPath { get; set; }
}

/// <summary>Source-generated validator for <see cref="WorkspaceOptions"/>.</summary>
[OptionsValidator]
internal sealed partial class WorkspaceOptionsValidator : IValidateOptions<WorkspaceOptions>;
