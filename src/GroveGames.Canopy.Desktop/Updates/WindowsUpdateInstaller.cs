using System.Diagnostics;

namespace GroveGames.Canopy.Desktop.Updates;

internal sealed class WindowsUpdateInstaller : IUpdateInstaller
{
    private const string Uninstaller = "unins000.exe";

    private string? _setup;

    public string FileEnding => "-windows-x64-setup.exe";

    public static bool IsInstalled(string directory)
    {
        return File.Exists(Path.Combine(directory, Uninstaller));
    }

    public Task PrepareAsync(string file, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);

        _setup = file;
        return Task.CompletedTask;
    }

    public void Install()
    {
        using var process = Process.Start(new ProcessStartInfo(_setup!, ["/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CURRENTUSER", "/UPDATE"]));
    }

    public void CleanUp()
    {
    }
}
