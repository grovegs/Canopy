using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Server.Tunnels;

// The file of one cloudflared release for one kind of computer.
internal readonly struct TunnelRelease
{
    private const string Version = "2026.12.2";

    private readonly string _file;
    private readonly string _hash;

    public string File => _file;
    public string Hash => _hash;
    public bool IsArchive => _file.EndsWith(".tgz", StringComparison.Ordinal);
    public string Name => $"cloudflared-{Version}{(_file.EndsWith(".exe", StringComparison.Ordinal) ? ".exe" : string.Empty)}";
    public Uri Address => new($"https://github.com/cloudflare/cloudflared/releases/download/{Version}/{_file}");

    // The hash is the SHA-256 that GitHub shows for the file. It changes together with the version.
    public TunnelRelease(string file, string hash)
    {
        _file = file;
        _hash = hash;
    }

    public static TunnelRelease FindForThisComputer()
    {
        var isArm = RuntimeInformation.OSArchitecture == Architecture.Arm64;

        if (OperatingSystem.IsMacOS())
        {
            return isArm
                ? new TunnelRelease("cloudflared-darwin-arm64.tgz", "9a01239dc2fbdb1af4b7ea7230db612069ae2e6a2ca4466ee70e18b04b7156e3")
                : new TunnelRelease("cloudflared-darwin-amd64.tgz", "f64432dc7b116f78f70853900cc2bb2fd8bc2d9b38acd704b23dcdce2cacfa97");
        }

        // There is none for Windows on ARM, which runs this one too.
        if (OperatingSystem.IsWindows())
        {
            return new TunnelRelease("cloudflared-windows-amd64.exe", "6957105acaf646bd45a85f651057bde93738a7124dc41d6324f8abfe530a7264");
        }

        return isArm
            ? new TunnelRelease("cloudflared-linux-arm64", "4dcab96c353485a9b7f3919c2762f2875560553469460c821a696b6f16e2d947")
            : new TunnelRelease("cloudflared-linux-amd64", "758796d8fdea3c095a6899865e50a7a80b99d12d63a6e0e881ac14dcb1da51c2");
    }
}
