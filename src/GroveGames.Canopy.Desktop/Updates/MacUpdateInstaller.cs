using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Desktop.Updates;

// Takes the app out of the disk image and puts it in the place of this one.
internal sealed class MacUpdateInstaller : IUpdateInstaller
{
    private const string BundleProgram = ".app/Contents/MacOS/";
    private const string Requirement = "designated => ";

    private readonly string _bundle;
    private readonly string _staging;

    private string NewBundle => Path.Combine(_staging, "new.app");
    private string OldBundle => Path.Combine(_staging, "old.app");

    public string FileEnding => "-macos-arm64.dmg";

    // On the same disk as the app, so that it can take its place in one step.
    public MacUpdateInstaller(string bundle)
    {
        ArgumentException.ThrowIfNullOrEmpty(bundle);

        _bundle = Path.TrimEndingDirectorySeparator(bundle);
        _staging = Path.Combine(Path.GetDirectoryName(_bundle)!, $".{Path.GetFileNameWithoutExtension(_bundle)} update");
    }

    // Nothing when Canopy does not run from an app.
    public static string? FindBundle(string? program)
    {
        var end = program?.IndexOf(BundleProgram, StringComparison.Ordinal) ?? -1;
        return end < 0 ? null : program![..(end + ".app".Length)];
    }

    public async Task PrepareAsync(string file, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);

        CleanUp();
        Directory.CreateDirectory(_staging);
        var image = Path.Combine(_staging, "image");
        Directory.CreateDirectory(image);

        try
        {
            await RunAsync("/usr/bin/hdiutil", ["attach", "-quiet", "-nobrowse", "-readonly", "-mountpoint", image, file], cancellationToken).ConfigureAwait(false);

            try
            {
                await RunAsync("/usr/bin/ditto", [Directory.GetDirectories(image, "*.app").Single(), NewBundle], cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await RunAsync("/usr/bin/hdiutil", ["detach", "-quiet", "-force", image], CancellationToken.None).ConfigureAwait(false);
            }

            // Only an app that macOS itself would take for this one: the same id, signed by the same developer.
            var signature = await RunAsync("/usr/bin/codesign", ["-d", "-r-", _bundle], cancellationToken).ConfigureAwait(false);
            var start = signature.IndexOf(Requirement, StringComparison.Ordinal);

            if (start < 0)
            {
                throw new InvalidDataException("This Canopy is not signed.");
            }

            await RunAsync("/usr/bin/codesign", ["--verify", "--deep", "--strict", $"-R={signature[(start + Requirement.Length)..].Trim()}", NewBundle], cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            CleanUp();
            throw;
        }
    }

    // macOS lets the folder of a running app move. The old one is removed when the new one has started.
    public void Install()
    {
        try
        {
            Directory.Move(_bundle, OldBundle);
            Directory.Move(NewBundle, _bundle);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The version that was there opens again.
            if (!Directory.Exists(_bundle))
            {
                Directory.Move(OldBundle, _bundle);
            }
        }

        using var process = Process.Start(new ProcessStartInfo("/usr/bin/open", ["-n", _bundle]));
    }

    public void CleanUp()
    {
        // Without the app in its place, the old one is all there is.
        if (Directory.Exists(_staging) && Directory.Exists(_bundle))
        {
            Directory.Delete(_staging, recursive: true);
        }
    }

    private static async Task<string> RunAsync(string program, string[] arguments, CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync(new ProcessStartInfo(program, arguments), string.Empty, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Output : throw new InvalidDataException($"{Path.GetFileName(program)} {arguments[0]} ended with {result.ExitCode}.");
    }
}
