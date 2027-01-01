using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal sealed class BrowserProgram
{
    private const string LockName = ".lock";

    private static readonly string s_program = OperatingSystem.IsMacOS() ? Path.Combine("Electron.app", "Contents", "MacOS", "Electron")
        : OperatingSystem.IsWindows() ? "electron.exe"
        : "electron";

    private static readonly TimeSpan s_retryTime = TimeSpan.FromMilliseconds(200);

    private readonly string _directory;
    private readonly HttpClient _http;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _lock;

    private string Folder => Path.Combine(_directory, BrowserRelease.Version);

    public BrowserProgram(string directory, HttpClient http, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = directory;
        _http = http;
        _timeProvider = timeProvider;
        _lock = new SemaphoreSlim(1, 1);
    }

    public string? Find()
    {
        var program = Path.Combine(Folder, s_program);
        return File.Exists(program) ? program : null;
    }

    public string? FindOlder()
    {
        return Directory.Exists(_directory)
            ? Directory.EnumerateDirectories(_directory).Where(static folder => !folder.EndsWith(".new", StringComparison.Ordinal)).Select(static folder => Path.Combine(folder, s_program)).FirstOrDefault(File.Exists)
            : null;
    }

    public async Task<string> AddAsync(BrowserRelease release, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var only = await WaitForOthersAsync(cancellationToken).ConfigureAwait(false);

            if (Find() is { } program)
            {
                return program;
            }

            var archive = Folder + ".download";
            var unfinished = Folder + ".new";

            try
            {
                Remove(unfinished);
                await VerifiedDownload.SaveAsync(_http, release.Address, release.Hash, archive, _timeProvider, cancellationToken).ConfigureAwait(false);
                PrivateFiles.CreateDirectory(unfinished);
                await ExtractAsync(archive, unfinished, cancellationToken).ConfigureAwait(false);
                await NewProgram.WaitUntilItStartsAsync(Path.Combine(unfinished, s_program), _timeProvider, cancellationToken).ConfigureAwait(false);
                Directory.Move(unfinished, Folder);
            }
            finally
            {
                File.Delete(archive);
                Remove(unfinished);
            }

            RemoveOthers();
            return Find() ?? throw new InvalidDataException("The browser has no program.");
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<FileStream> WaitForOthersAsync(CancellationToken cancellationToken)
    {
        PrivateFiles.CreateDirectory(_directory);
        var path = Path.Combine(_directory, LockName);

        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (File.Exists(path))
            {
                await Task.Delay(s_retryTime, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task ExtractAsync(string archive, string target, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
        {
            await ZipFile.ExtractToDirectoryAsync(archive, target, cancellationToken).ConfigureAwait(false);
            return;
        }

        await RunAsync("/usr/bin/ditto", ["-x", "-k", archive, target], cancellationToken).ConfigureAwait(false);
        await RunAsync("/usr/bin/plutil", ["-replace", "LSUIElement", "-bool", "true", Path.Combine(target, "Electron.app", "Contents", "Info.plist")], cancellationToken).ConfigureAwait(false);
        await RunAsync(Path.Combine(target, s_program), ["--version"], cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunAsync(string program, string[] arguments, CancellationToken cancellationToken)
    {
        try
        {
            var result = await CommandRunner.RunAsync(new ProcessStartInfo(program, arguments), cancellationToken).ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                throw new IOException($"{Path.GetFileName(program)} failed.");
            }
        }
        catch (Win32Exception exception)
        {
            throw new IOException(exception.Message, exception);
        }
    }

    private static void Remove(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private void RemoveOthers()
    {
        foreach (var directory in Directory.EnumerateDirectories(_directory))
        {
            if (directory == Folder)
            {
                continue;
            }

            try
            {
                Remove(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
