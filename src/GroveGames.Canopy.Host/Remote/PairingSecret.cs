using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GroveGames.Canopy.Host.Remote;

// Lets one device in, for a short time. A new one replaces the last.
internal sealed class PairingSecret
{
    private const int Bytes = 16;
    private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock;
    private byte[]? _secret;
    private long _createdAt;

    public PairingSecret(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _lock = new Lock();
    }

    public string Create()
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bytes));

        lock (_lock)
        {
            _secret = Encoding.UTF8.GetBytes(secret);
            _createdAt = _timeProvider.GetTimestamp();
        }

        return secret;
    }

    public bool TryUse(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);

        lock (_lock)
        {
            if (_secret is null
                || _timeProvider.GetElapsedTime(_createdAt) >= s_lifetime
                || !CryptographicOperations.FixedTimeEquals(_secret, Encoding.UTF8.GetBytes(secret)))
            {
                return false;
            }

            _secret = null;
            return true;
        }
    }
}
