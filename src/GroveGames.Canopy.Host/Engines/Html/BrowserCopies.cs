using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal sealed partial class BrowserCopies
{
    private static readonly TimeSpan s_checkTimeout = TimeSpan.FromSeconds(60);

    private readonly string _directory;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _lock;
    private bool _isCleaned;

    public BrowserCopies(string directory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = directory;
        _timeProvider = timeProvider;
        _lock = new SemaphoreSlim(1, 1);
    }

    public async Task<string> PrepareAsync(string program, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);

        if (!OperatingSystem.IsMacOS() || FindApp(program) is not { } app)
        {
            return program;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var version = File.GetLastWriteTimeUtc(Path.Combine(app, "Contents", "Info.plist")).Ticks;
            var folder = Path.Combine(_directory, Project.CreateKey(string.Create(CultureInfo.InvariantCulture, $"{app}|{version}")));
            RemoveOthers(folder);

            if (!Directory.Exists(folder) && !TryClone(app, folder))
            {
                return program;
            }

            var copied = Path.Combine(folder, Path.GetFileName(app), Path.GetRelativePath(app, program));
            return await StartsAsync(copied, cancellationToken).ConfigureAwait(false) ? copied : program;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return program;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string? FindApp(string program)
    {
        var app = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(program)));
        return app is not null && app.EndsWith(".app", StringComparison.Ordinal) ? app : null;
    }

    [SupportedOSPlatform("macos")]
    private static bool TryClone(string app, string folder)
    {
        var unfinished = folder + ".new";

        if (Directory.Exists(unfinished))
        {
            Directory.Delete(unfinished, recursive: true);
        }

        PrivateFiles.CreateDirectory(unfinished);

        if (CloneFile(app, Path.Combine(unfinished, Path.GetFileName(app)), 0) != 0)
        {
            return false;
        }

        Directory.Move(unfinished, folder);
        return true;
    }

    [SupportedOSPlatform("macos")]
    [LibraryImport("libSystem", EntryPoint = "clonefile", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int CloneFile(string source, string target, uint flags);

    private async Task<bool> StartsAsync(string program, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(s_checkTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, ["--version"]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;

            try
            {
                await Task.WhenAll(process.StandardOutput.ReadToEndAsync(linked.Token), process.StandardError.ReadToEndAsync(linked.Token)).ConfigureAwait(false);
                await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
                return process.ExitCode == 0;
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    private void RemoveOthers(string current)
    {
        if (_isCleaned || !Directory.Exists(_directory))
        {
            return;
        }

        _isCleaned = true;

        foreach (var folder in Directory.EnumerateDirectories(_directory))
        {
            if (folder != current)
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
