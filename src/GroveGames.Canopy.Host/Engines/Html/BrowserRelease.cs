using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Engines.Html;

internal readonly struct BrowserRelease
{
    public const string Version = "45.8.3";

    private readonly string _platform;
    private readonly string _hash;
    private readonly int _megabytes;

    public string Hash => _hash;
    public int Megabytes => _megabytes;
    public Uri Address => new($"https://github.com/electron/electron/releases/download/v{Version}/electron-v{Version}-{_platform}.zip");

    public BrowserRelease(string platform, string hash, int megabytes)
    {
        _platform = platform;
        _hash = hash;
        _megabytes = megabytes;
    }

    public static BrowserRelease? FindForThisComputer()
    {
        var isArm = RuntimeInformation.OSArchitecture == Architecture.Arm64;

        if (!isArm && RuntimeInformation.OSArchitecture != Architecture.X64)
        {
            return null;
        }

        if (OperatingSystem.IsMacOS())
        {
            return isArm
                ? new BrowserRelease("darwin-arm64", "84f1ec67f762bcdefc201c230cbbf289259e9e095ff7327094f6a3c9776a9cb2", 120)
                : new BrowserRelease("darwin-x64", "f95e531c5e2c6ecc4f867b9b8f3e5d636115e4f4cd55b34acc74ff43e6119a5b", 130);
        }

        if (OperatingSystem.IsWindows())
        {
            return isArm
                ? new BrowserRelease("win32-arm64", "e247a247a9fb8751a72dedffa3fee00017a5b734f0a33afd83c76916e087753f", 160)
                : new BrowserRelease("win32-x64", "ecd177071a451c969516cc945187ea1c9dcd5c95804c852081e8d36a994c7600", 160);
        }

        return isArm
            ? new BrowserRelease("linux-arm64", "25f49e194042f771abd72b5524ed4750112d4da7101a3ee35f788c8ddbe1f447", 125)
            : new BrowserRelease("linux-x64", "274b637d90afc70e027efac2423161769b4ccc953c3af248d0287af6e6fe5d4c", 125);
    }
}
