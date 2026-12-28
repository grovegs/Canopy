namespace GroveGames.Canopy.Desktop.Updates;

// A published version, with its file for this computer if Canopy can install it here by itself.
internal sealed class Release
{
    private readonly AppVersion _version;
    private readonly Uri _page;
    private readonly Uri? _file;
    private readonly string _hash;

    public AppVersion Version => _version;
    public Uri Page => _page;
    public Uri? File => _file;
    public string Hash => _hash;

    public Release(AppVersion version, Uri page, Uri? file, string hash)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(hash);

        _version = version;
        _page = page;
        _file = file;
        _hash = hash;
    }
}
