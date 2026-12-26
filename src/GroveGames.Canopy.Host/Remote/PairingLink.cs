using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GroveGames.Canopy.Host.Remote;

// What a new device needs to find this computer, recognize it and be let in once.
public sealed class PairingLink
{
    private const string Prefix = "canopy://pair?";
    private const int MaxLength = 2048;
    private const int MaxAddresses = 16;
    private const int FingerprintLength = 43;

    private readonly string _fingerprint;
    private readonly string _secret;
    private readonly ImmutableArray<Uri> _addresses;

    public string Fingerprint => _fingerprint;
    public string Secret => _secret;
    public ImmutableArray<Uri> Addresses => _addresses;

    public PairingLink(string fingerprint, string secret, ImmutableArray<Uri> addresses)
    {
        ArgumentException.ThrowIfNullOrEmpty(fingerprint);
        ArgumentException.ThrowIfNullOrEmpty(secret);

        _fingerprint = fingerprint;
        _secret = secret;
        _addresses = addresses.IsDefault ? [] : addresses;
    }

    public static bool TryParse(string? text, [NotNullWhen(true)] out PairingLink? link)
    {
        link = null;
        text = text?.Trim();

        if (text is null || text.Length > MaxLength || !text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var fingerprint = string.Empty;
        var secret = string.Empty;
        var addresses = ImmutableArray.CreateBuilder<Uri>();

        foreach (var part in text[Prefix.Length..].Split('&'))
        {
            var value = part.Length > 2 && part[1] == '=' ? Uri.UnescapeDataString(part[2..]) : string.Empty;

            switch (part.Length > 0 ? part[0] : default)
            {
                case 'k':
                    fingerprint = value;
                    break;
                case 's':
                    secret = value;
                    break;
                case 'a' when TryParseAddress(value, out var address):
                    addresses.Add(address);
                    break;
            }
        }

        if (fingerprint.Length != FingerprintLength || secret.Length == 0 || addresses.Count is 0 or > MaxAddresses)
        {
            return false;
        }

        link = new PairingLink(fingerprint, secret, addresses.ToImmutable());
        return true;
    }

    public override string ToString()
    {
        var text = new StringBuilder(Prefix).Append("k=").Append(_fingerprint).Append("&s=").Append(_secret);

        foreach (var address in _addresses)
        {
            text.Append("&a=").Append(Uri.EscapeDataString(address.ToString()));
        }

        return text.ToString();
    }

    internal static bool TryParseAddress(string text, [NotNullWhen(true)] out Uri? address)
    {
        return Uri.TryCreate(text, UriKind.Absolute, out address) && (address.Scheme == Uri.UriSchemeWs || address.Scheme == Uri.UriSchemeWss);
    }
}
