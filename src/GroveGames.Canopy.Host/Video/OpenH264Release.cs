using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Video;

internal readonly struct OpenH264Release
{
    private readonly string _file;
    private readonly string _hash;

    public string File => _file;
    public string Hash => _hash;
    public Uri Address => new($"https://ciscobinary.openh264.org/{_file}.bz2");

    public OpenH264Release(string file, string hash)
    {
        _file = file;
        _hash = hash;
    }

    public static OpenH264Release? FindForThisComputer()
    {
        var isArm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

        if (!isArm && RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            return isArm
                ? new OpenH264Release("openh264-2.7.0-win-arm64.dll", "ec1b54b99089654cc58e0065ca6c65fc2f422f7956e2aec802c271704fa10e36")
                : new OpenH264Release("openh264-2.7.0-win64.dll", "7073fda55e904ac515f787d9728c4bcf9965ec7c91c9f84eae3f260ef9b9b37c");
        }

        if (OperatingSystem.IsLinux())
        {
            return isArm
                ? new OpenH264Release("libopenh264-2.7.0-linux-arm64.8.so", "74c7a1d02003d80daf2b4bc7bbb02f73e5548debd4c158b495e1f83d80ebd136")
                : new OpenH264Release("libopenh264-2.7.0-linux64.8.so", "44ad0dd2c5af2bac84d26f89f2eb4e268708b8739323d15d33837f7221ce4980");
        }

        return OperatingSystem.IsMacOS() && isArm ? new OpenH264Release("libopenh264-2.7.0-mac-arm64.dylib", "c9f2338359093a3e0628e01717be373c6948994a6070a706d303f052013e2b5f") : null;
    }
}
