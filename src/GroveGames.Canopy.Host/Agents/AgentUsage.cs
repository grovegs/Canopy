using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

public sealed class AgentUsage
{
    private readonly Lock _lock;
    private ImmutableArray<AgentMeter> _meters;

    public ImmutableArray<AgentMeter> Meters
    {
        get
        {
            lock (_lock)
            {
                return _meters;
            }
        }
    }

    public event Action? Changed;

    public AgentUsage()
    {
        _lock = new Lock();
        _meters = [];
    }

    public void Set(ImmutableArray<AgentMeter> meters)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(meters.IsDefault, true, nameof(meters));

        lock (_lock)
        {
            if (_meters.SequenceEqual(meters))
            {
                return;
            }

            _meters = meters;
        }

        Changed?.Invoke();
    }
}
