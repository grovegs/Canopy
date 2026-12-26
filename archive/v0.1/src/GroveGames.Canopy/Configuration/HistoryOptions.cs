using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy.Configuration;

/// <summary>Event history settings (<c>Canopy:History</c>).</summary>
public sealed class HistoryOptions
{
    /// <summary>Configuration section name, relative to <c>Canopy</c>.</summary>
    public const string SectionName = "History";

    /// <summary>Creates options with the defaults.</summary>
    public HistoryOptions()
    {
        Capacity = 1000;
        MaxEventBytes = 16 * 1024;
        SubscriberBufferSize = 256;
    }

    /// <summary>How many events the replay buffer keeps.</summary>
    [Range(1, 1_000_000)]
    public int Capacity { get; set; }

    /// <summary>Providers truncate larger outputs to this many bytes per event.</summary>
    [Range(1024, 16 * 1024 * 1024)]
    public int MaxEventBytes { get; set; }

    /// <summary>Live events a subscriber may fall behind before it is disconnected.</summary>
    [Range(1, 1_000_000)]
    public int SubscriberBufferSize { get; set; }
}

/// <summary>Source-generated validator for <see cref="HistoryOptions"/>.</summary>
[OptionsValidator]
internal sealed partial class HistoryOptionsValidator : IValidateOptions<HistoryOptions>;
