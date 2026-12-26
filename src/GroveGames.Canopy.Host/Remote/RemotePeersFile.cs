using System.Collections.Immutable;
using System.Text.Json;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Remote;

public sealed class RemotePeersFile
{
    private readonly string _path;
    private readonly Lock _lock;
    private ImmutableArray<RemotePeer> _peers;

    public ImmutableArray<RemotePeer> Peers
    {
        get
        {
            lock (_lock)
            {
                return _peers;
            }
        }
    }

    public RemotePeersFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        _lock = new Lock();
        _peers = Load(path);
    }

    public bool Contains(string fingerprint)
    {
        return Find(Peers, fingerprint) >= 0;
    }

    // Adds a peer, or replaces what was known about it.
    public void Set(RemotePeer peer)
    {
        ArgumentNullException.ThrowIfNull(peer);

        lock (_lock)
        {
            var index = Find(_peers, peer.Fingerprint);
            Save(index < 0 ? _peers.Add(peer) : _peers.SetItem(index, peer));
        }
    }

    public void Remove(string fingerprint)
    {
        lock (_lock)
        {
            var index = Find(_peers, fingerprint);

            if (index >= 0)
            {
                Save(_peers.RemoveAt(index));
            }
        }
    }

    private static int Find(ImmutableArray<RemotePeer> peers, string fingerprint)
    {
        for (var i = 0; i < peers.Length; i++)
        {
            if (peers[i].Fingerprint == fingerprint)
            {
                return i;
            }
        }

        return -1;
    }

    // Whoever is in this file may connect, so a file that cannot be read lets nobody in.
    private static ImmutableArray<RemotePeer> Load(string path)
    {
        try
        {
            var peers = JsonSerializer.Deserialize(File.ReadAllBytes(path), RemoteJsonContext.Default.ImmutableArrayRemotePeer);
            return peers.IsDefault ? [] : [.. peers.Where(static peer => peer is { Fingerprint.Length: > 0 })];
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            return [];
        }
    }

    private void Save(ImmutableArray<RemotePeer> peers)
    {
        var temporary = _path + ".new";

        using (var stream = PrivateFiles.Open(temporary, FileMode.Create))
        {
            JsonSerializer.Serialize(stream, peers, RemoteJsonContext.Default.ImmutableArrayRemotePeer);
        }

        File.Move(temporary, _path, overwrite: true);
        _peers = peers;
    }
}
