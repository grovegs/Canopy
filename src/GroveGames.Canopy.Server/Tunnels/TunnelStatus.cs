namespace GroveGames.Canopy.Server.Tunnels;

public enum TunnelStatus
{
    Off,
    Starting,
    Ready,

    // It keeps trying.
    Failed,
}
