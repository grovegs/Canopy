using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Unity;

public sealed class UnityCli : IEngine
{
    private const string CommandName = "unity";
    private const string HiddenArgument = "-canopyHidden";
    private const string DiscardAnswer = "discard";
    private const string SaveAnswer = "save";
    private const string DialogFile = "dialog.json";
    private const string DialogAnswerFile = "dialog-answer";
    private const string UpdaterMark = "[API Updater] Updated Files:";
    private const string OpenAnywayAnswer = "more";
    private const string AddPackageAnswer = "package";
    private const string ProgramName = "Unity";
    private const int MaxLines = 10;

    private const int MaxEditors = 3;

    private const string CommandTimeoutSeconds = "10";
    private const string SaveTimeoutSeconds = "60";

    private const string OpenTimeoutSeconds = "3600";

    private static readonly TimeSpan s_closeInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_dialogInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan s_dialogTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_resizeInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_resizeTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_logInterval = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan s_dialogGrace = TimeSpan.FromSeconds(8);
    private static readonly ImmutableArray<string> s_editorPrograms = ["/Unity.app/Contents/MacOS/Unity", "/Editor/Unity", "\\Editor\\Unity.exe"];
    private static readonly ImmutableArray<EngineCommand> s_commands =
    [
        new("play", "Compile and run the game from the start"),
        new("stop", "Stop the game"),
        new("compile", "Compile the scripts and show the errors"),
        new("errors", "Show what is wrong with the game"),
    ];

    private readonly string _dataDirectory;
    private readonly TimeProvider _timeProvider;
    private readonly List<string> _opening;
    private readonly Lock _openingLock;
    private string? _command;
    private readonly ConcurrentDictionary<string, PictureLink> _links;
    private string? _path;

    public string Name => "Unity";

    public ImmutableArray<EngineCommand> Commands => s_commands;
    public string Icon => "M8,1 L14,4.5 L14,11.5 L8,15 L2,11.5 L2,4.5 Z M2,4.5 L8,8 L14,4.5 M8,8 L8,15";

    public UnityCli(string dataDirectory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _dataDirectory = dataDirectory;
        _timeProvider = timeProvider;
        _opening = [];
        _openingLock = new Lock();
        _links = new ConcurrentDictionary<string, PictureLink>();
    }

    public bool Supports(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return File.Exists(Path.Combine(directory, "ProjectSettings", "ProjectVersion.txt"));
    }

    public string GetIgnoreTemplate(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return "Unity";
    }

    public string GetInstructions(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return ReadResource("instructions.md")
            .Replace("PROJECT", directory, StringComparison.Ordinal)
            .Replace("LOG", new Project(directory, _dataDirectory).ConsoleLogPath, StringComparison.Ordinal);
    }

    public string? FindGameIcon(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return UnityIcon.Find(directory);
    }

    public IGameStream? GetStream(string directory)
    {
        return OperatingSystem.IsMacOS() ? null : GetLink(directory);
    }

    public async Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (size.IsEmpty || await FindEditorAsync(directory, false).ConfigureAwait(false) is null || !await FindCommandAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var script = string.Create(CultureInfo.InvariantCulture, $"UnityEditor.PlayModeWindow.SetCustomRenderingResolution({size.Width}, {size.Height}, \"Canopy\"); return \"done\";");
        var started = _timeProvider.GetTimestamp();

        while (ReadText(await EvaluateAsync(directory, script, CommandTimeoutSeconds, cancellationToken).ConfigureAwait(false)) is null
            && _timeProvider.GetElapsedTime(started) < s_resizeTimeout)
        {
            await Task.Delay(s_resizeInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (!UnityPackage.IsIn(directory))
        {
            if (answer != AddPackageAnswer)
            {
                return AskToAddPackage();
            }

            var address = UnityPackage.FindAddress();

            if (!UnityPackage.TryAdd(directory, address))
            {
                return EngineResult.Failed($"Canopy could not change Packages/manifest.json. Add the package in the Package Manager of Unity from this git URL, then try again:\n\n{address}");
            }
        }

        if (!await FindCommandAsync(cancellationToken).ConfigureAwait(false))
        {
            return EngineResult.Failed("The unity command was not found. Install the Unity CLI, then try again.");
        }

        if (!OperatingSystem.IsMacOS())
        {
            GetLink(directory).Start();
        }

        var project = new Project(directory, _dataDirectory);
        PrivateFiles.CreateDirectory(Path.GetDirectoryName(project.EngineLogPath)!);
        var isOpen = await FindEditorAsync(directory, false).ConfigureAwait(false) is not null;

        if (isOpen && ReadDialogFile(directory) is not null)
        {
            return EngineResult.Open();
        }

        if (!isOpen && !await TryTakePlaceAsync(directory, answer == OpenAnywayAnswer).ConfigureAwait(false))
        {
            return AskToOpenMore();
        }

        try
        {
            return await OpenAsync(project, isOpen, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_openingLock)
            {
                _opening.Remove(directory);
            }
        }
    }

    public async Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(command);

        var logPath = new Project(directory, _dataDirectory).ConsoleLogPath;

        if (command == "errors")
        {
            return GameLog.ReadErrors(logPath) is { Length: > 0 } errors ? $"The game has errors:\n{errors}" : "The game has no errors.";
        }

        if (await FindEditorAsync(directory, false).ConfigureAwait(false) is null || !await FindCommandAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new IOException("Unity is not open.");
        }

        if (!await TrySetPlayingAsync(directory, false, cancellationToken).ConfigureAwait(false))
        {
            throw new IOException("Unity did not stop the game.");
        }

        if (command == "stop")
        {
            return "The game stopped.";
        }

        var output = await RunAsync(["recompile", directory, "--json"], cancellationToken).ConfigureAwait(false);

        if (ReadCompileErrors(output) is { } compileErrors)
        {
            return $"The scripts have errors:\n{(compileErrors.Length > 0 ? compileErrors : GameLog.ReadErrors(logPath))}".TrimEnd();
        }

        if (command == "compile")
        {
            return "The scripts compile without errors.";
        }

        return await TrySetPlayingAsync(directory, true, cancellationToken).ConfigureAwait(false) ? "The game is running." : throw new IOException("Unity did not start the game.");
    }

    public async Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (await FindEditorAsync(directory, true).ConfigureAwait(false) is not { } id)
        {
            if (await FindEditorAsync(directory, false).ConfigureAwait(false) is null)
            {
                return EngineResult.Closed();
            }

            await Task.Delay(Timeout.InfiniteTimeSpan, _timeProvider, cancellationToken).ConfigureAwait(false);
            return EngineResult.Closed();
        }

        try
        {
            using var process = Process.GetProcessById(id);

            while (!process.HasExited)
            {
                var question = ReadDialogFile(directory);

                if (question is not null != (known == EngineStatus.Question))
                {
                    return question ?? EngineResult.Open();
                }

                await Task.Delay(s_dialogInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (ArgumentException)
        {
        }

        return EngineResult.Closed();
    }

    public async Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(answer);

        var path = GetPath(directory, DialogAnswerFile);
        await File.WriteAllTextAsync(path + ".new", answer, cancellationToken).ConfigureAwait(false);
        File.Move(path + ".new", path, true);
    }

    public async Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var result = await CloseEditorAsync(directory, answer, cancellationToken).ConfigureAwait(false);

        if (result.Status == EngineStatus.Closed && !OperatingSystem.IsMacOS())
        {
            GetLink(directory).Stop();
        }

        return result;
    }

    internal static string? ReadText(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output.AsMemory(0, output.IndexOf('\n') is var end and >= 0 ? end : output.Length));
            return document.RootElement.ValueKind == JsonValueKind.String ? document.RootElement.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static bool IsBusy(string output)
    {
        using var document = Parse(output);
        return document is not null
            && document.RootElement.TryGetProperty("data"u8, out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("reason"u8, out var reason)
            && reason.ValueEquals("unsaved_unverified"u8);
    }

    internal static EngineResult ReadClose(string output)
    {
        if (ReadError(output) is not { } error)
        {
            return EngineResult.Closed();
        }

        using var document = Parse(output);

        if (document is not null
            && document.RootElement.TryGetProperty("data"u8, out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("unsaved"u8, out var unsaved)
            && unsaved.ValueKind == JsonValueKind.Array
            && unsaved.GetArrayLength() > 0)
        {
            return AskToSave(string.Join('\n', unsaved.EnumerateArray()));
        }

        return AskToForce(error);
    }

    internal static string? ReadCompileErrors(string output)
    {
        if (ReadError(output) is null)
        {
            return null;
        }

        using var document = Parse(output);

        return document is not null
            && document.RootElement.TryGetProperty("data"u8, out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("errors"u8, out var errors)
            && errors.ValueKind == JsonValueKind.Array
            ? string.Join('\n', errors.EnumerateArray().Select(static error => error.TryGetProperty("raw"u8, out var raw) ? raw.ToString() : string.Empty).Distinct().Take(MaxLines))
            : string.Empty;
    }

    internal static string? ReadError(string output)
    {
        using var document = Parse(output);

        if (document is null)
        {
            return "The unity command gave no answer.";
        }

        var root = document.RootElement;

        if (root.TryGetProperty("success"u8, out var success) && success.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        return root.TryGetProperty("errors"u8, out var errors)
            && errors.ValueKind == JsonValueKind.Array
            && errors.GetArrayLength() > 0
            && errors[0].TryGetProperty("message"u8, out var message)
            ? message.ToString()
            : "Unity did not start or close as expected.";
    }

    internal static EngineResult? ReadDialog(IReadOnlyList<string> log)
    {
        var errors = string.Join('\n', log.Where(line => line.Contains("): error ", StringComparison.Ordinal)).Distinct().Take(MaxLines));

        if (errors.Length > 0)
        {
            return EngineResult.Question(
                "Unity cannot open while the scripts have errors.",
                errors,
                [
                    new EngineChoice(EngineChoiceKind.AskAgent, "Ask to fix them", $"The project does not compile, so Unity cannot open. Fix these errors:\n\n{errors}"),
                    new EngineChoice(EngineChoiceKind.Answer, "Try again", string.Empty),
                ]);
        }

        if (!log.Contains(UpdaterMark))
        {
            return null;
        }

        var warnings = string.Join('\n', log.Where(line => line.Contains("(UnityUpgradable)", StringComparison.Ordinal)).Distinct().Take(MaxLines));
        return EngineResult.Question(
            "Some scripts use an old Unity API. Unity wants to update them.",
            warnings,
            [
                new EngineChoice(EngineChoiceKind.AskAgent, "Ask to update them", $"Some scripts use an old Unity API. Update all of them to the replacements Unity names:\n\n{warnings}"),
                new EngineChoice(EngineChoiceKind.Answer, "Open without updating", string.Empty),
            ]);
    }

    internal static EngineResult? ReadOpenDialog(string json)
    {
        using var document = Parse(json);

        if (document is null
            || !document.RootElement.TryGetProperty("id"u8, out var id)
            || !document.RootElement.TryGetProperty("texts"u8, out var texts)
            || !document.RootElement.TryGetProperty("buttons"u8, out var buttons)
            || texts.ValueKind != JsonValueKind.Array
            || buttons.ValueKind != JsonValueKind.Array
            || buttons.GetArrayLength() == 0)
        {
            return null;
        }

        var choices = buttons.EnumerateArray().Select((button, index) => new EngineChoice(EngineChoiceKind.Answer, button.ToString(), string.Create(CultureInfo.InvariantCulture, $"{id} {index}")));
        var lines = texts.EnumerateArray().Select(text => text.ToString()).ToArray();
        return EngineResult.Question(lines.Length > 0 ? $"Unity asks: {lines[0]}" : "Unity asks", string.Join("\n\n", lines.Skip(1)), [.. choices]);
    }

    internal static bool IsEditor(string arguments, string directory, bool isHidden)
    {
        if (arguments.Contains(" -adb2 ", StringComparison.Ordinal) || (isHidden && !arguments.Contains(HiddenArgument, StringComparison.Ordinal)))
        {
            return false;
        }

        const string option = "-projectPath ";
        var start = arguments.IndexOf(option, StringComparison.OrdinalIgnoreCase);

        if (start < 0)
        {
            return false;
        }

        var path = arguments[(start + option.Length)..].Replace("\"", string.Empty, StringComparison.Ordinal);
        var resolved = Project.Resolve(directory);

        for (var end = path.IndexOf(" -", StringComparison.Ordinal); end >= 0; end = path.IndexOf(" -", end + 1, StringComparison.Ordinal))
        {
            if (IsFolder(path[..end], directory, resolved))
            {
                return true;
            }
        }

        return IsFolder(path, directory, resolved);
    }

    internal static int CountEditors(IReadOnlyList<string> processes, IReadOnlyList<string> opening)
    {
        return processes.Count(IsAnyEditor) + opening.Count(directory => !processes.Any(process => IsEditor(process, directory, false)));
    }

    internal static void SetBackupsAside(string directory, string destination)
    {
        var backups = Path.Combine(directory, "Temp", "__Backupscenes");

        if (!Directory.Exists(backups))
        {
            return;
        }

        PrivateFiles.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(backups))
        {
            File.Move(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        Directory.Delete(backups, recursive: true);
    }

    private static EngineResult AskToAddPackage()
    {
        return EngineResult.Question(
            "This project needs the Canopy package.",
            "It shows the game here and passes on your clicks and keys. It works only in the Editor and adds nothing to your builds. Canopy adds one line to Packages/manifest.json.",
            [new EngineChoice(EngineChoiceKind.Answer, "Add the package", AddPackageAnswer)]);
    }

    private static EngineResult AskToOpenMore()
    {
        return EngineResult.Question(
            $"{MaxEditors} Unity Editors are already open on this computer.",
            "Unity's terms allow no more at the same time, unless your plan does. Close the tab of another Unity game, or an Editor you opened yourself, then try again.",
            [
                new EngineChoice(EngineChoiceKind.Answer, "Try again", string.Empty),
                new EngineChoice(EngineChoiceKind.Answer, "My plan allows more", OpenAnywayAnswer),
            ]);
    }

    private static EngineResult AskToSave(string unsaved)
    {
        return EngineResult.Question(
            "Unity has changes that are not saved.",
            unsaved,
            [
                new EngineChoice(EngineChoiceKind.Answer, "Save and close", SaveAnswer),
                new EngineChoice(EngineChoiceKind.Answer, "Close without saving", DiscardAnswer),
            ]);
    }

    private static EngineResult AskToForce(string reason)
    {
        return EngineResult.Question(
            "Unity did not close.",
            $"{reason}\n\nForcing it to close loses changes that are not saved.",
            [
                new EngineChoice(EngineChoiceKind.Answer, "Try again", string.Empty),
                new EngineChoice(EngineChoiceKind.Answer, "Force it to close", DiscardAnswer),
            ]);
    }

    private static bool IsAnyEditor(string process)
    {
        var program = process.AsSpan().TrimStart().TrimStart("0123456789").TrimStart().TrimStart('"');

        foreach (var name in s_editorPrograms)
        {
            var end = program.IndexOf(name, StringComparison.Ordinal);

            if (end < 0 || (program[0] != '/' && program[1] != ':') || program[..end].Contains(" /", StringComparison.Ordinal) || program[..end].Contains(" -", StringComparison.Ordinal))
            {
                continue;
            }

            var arguments = program[(end + name.Length)..];

            if (arguments.IsEmpty || arguments[0] is ' ' or '"')
            {
                return !arguments.Contains(" -adb2 ", StringComparison.Ordinal);
            }
        }

        return false;
    }

    private static bool IsRelevant(string line)
    {
        return line.Contains("): error ", StringComparison.Ordinal) || line.Contains("(UnityUpgradable)", StringComparison.Ordinal) || line == UpdaterMark;
    }

    private static JsonDocument? Parse(string output)
    {
        try
        {
            var document = JsonDocument.Parse(output);

            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<EngineResult> CloseEditorAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        if (await FindEditorAsync(directory, true).ConfigureAwait(false) is null || !await FindCommandAsync(cancellationToken).ConfigureAwait(false))
        {
            return EngineResult.Closed();
        }

        if (answer.Length > 0 && answer != DiscardAnswer && answer != SaveAnswer)
        {
            await AnswerAsync(directory, answer, cancellationToken).ConfigureAwait(false);
            await WaitForDialogToCloseAsync(directory, cancellationToken).ConfigureAwait(false);
        }

        if (answer == DiscardAnswer)
        {
            await EvaluateAsync(directory, ReadResource("discard.csx"), CommandTimeoutSeconds, cancellationToken).ConfigureAwait(false);
            return ReadClose(await RunAsync(["close", directory, "--force", "--json"], cancellationToken).ConfigureAwait(false));
        }

        var started = _timeProvider.GetTimestamp();
        var mustSave = answer == SaveAnswer;

        while (_timeProvider.GetElapsedTime(started) < s_closeTimeout)
        {
            if (ReadDialogFile(directory) is { } question)
            {
                return question;
            }

            await RunAsync(["command", "editor.playmode", "stop", "--project-path", directory, "--timeout", CommandTimeoutSeconds], cancellationToken).ConfigureAwait(false);
            var unsaved = ReadText(await EvaluateAsync(directory, ReadResource("unsaved.csx"), CommandTimeoutSeconds, cancellationToken).ConfigureAwait(false));

            if (unsaved is { Length: > 0 } && mustSave)
            {
                mustSave = false;
                await EvaluateAsync(directory, ReadResource("save.csx"), SaveTimeoutSeconds, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (unsaved is { Length: > 0 })
            {
                return AskToSave(unsaved);
            }

            if (unsaved is not null)
            {
                var output = await RunAsync(["close", directory, "--if-saved", "--json"], cancellationToken).ConfigureAwait(false);

                if (!IsBusy(output))
                {
                    return ReadClose(output);
                }
            }

            await Task.Delay(s_closeInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }

        return AskToForce("It has been busy for a minute.");
    }

    private PictureLink GetLink(string directory)
    {
        var project = new Project(directory, _dataDirectory);
        return _links.GetOrAdd(project.Key, _ => new PictureLink(project.SocketPath, project.PortPath, OperatingSystem.IsWindows()));
    }

    private async Task<EngineResult> OpenAsync(Project project, bool isOpen, CancellationToken cancellationToken)
    {
        var directory = project.Directory;

        if (!isOpen)
        {
            File.Delete(project.EngineLogPath);
            File.Delete(project.ConsoleLogPath);
            File.Delete(GetPath(directory, DialogFile));
            File.Delete(GetPath(directory, DialogAnswerFile));
            SetBackupsAside(directory, Path.Combine(project.RecoveredPath, _timeProvider.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)));
        }

        using var hider = isOpen ? null : StartHider();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            var arguments = $"{HiddenArgument} -logFile \"{project.EngineLogPath}\"";
            string[] window = OperatingSystem.IsMacOS() ? [] : ["--batchmode"];
            var open = RunAsync(["open", directory, .. window, "--args", arguments, "--until-ready", "--timeout", OpenTimeoutSeconds, "--json"], stop.Token);
            var dialog = WaitForDialogAsync(project.EngineLogPath, stop.Token);

            var openDialog = WaitForOpenDialogAsync(directory, true, stop.Token);
            var first = await Task.WhenAny(open, dialog, openDialog).ConfigureAwait(false);

            if (first == openDialog && !cancellationToken.IsCancellationRequested)
            {
                await stop.CancelAsync().ConfigureAwait(false);
                await IgnoreCancellationAsync(Task.WhenAll(open, dialog)).ConfigureAwait(false);
                return EngineResult.Open();
            }

            if (first == dialog && !cancellationToken.IsCancellationRequested)
            {
                await stop.CancelAsync().ConfigureAwait(false);
                await IgnoreCancellationAsync(Task.WhenAll(open, openDialog)).ConfigureAwait(false);
                await TerminateAsync(directory).ConfigureAwait(false);
                return await dialog.ConfigureAwait(false);
            }

            var output = await open.ConfigureAwait(false);
            await stop.CancelAsync().ConfigureAwait(false);
            await IgnoreCancellationAsync(Task.WhenAll(dialog, openDialog)).ConfigureAwait(false);

            if (ReadError(output) is not { } error)
            {
                return EngineResult.Open();
            }

            return ReadDialog(ReadRelevant(project.EngineLogPath)) ?? EngineResult.Failed(error);
        }
        catch (OperationCanceledException)
        {
            await TerminateAsync(directory).ConfigureAwait(false);
            throw;
        }
        finally
        {
            Stop(hider);
        }
    }

    private async Task<bool> TryTakePlaceAsync(string directory, bool isForced)
    {
        var processes = await CommandLines.ReadAsync(ProgramName).ConfigureAwait(false);

        lock (_openingLock)
        {
            if (!isForced && CountEditors(processes, _opening) >= MaxEditors)
            {
                return false;
            }

            _opening.Add(directory);
            return true;
        }
    }

    private static bool IsFolder(string path, string directory, string resolved)
    {
        return path.Length > 0
            && (string.Equals(path, directory, StringComparison.OrdinalIgnoreCase) || string.Equals(Project.Resolve(path), resolved, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> ReadRelevant(string logPath)
    {
        var lines = new List<string>();

        try
        {
            using var reader = new StreamReader(new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

            while (reader.ReadLine() is { } line)
            {
                if (IsRelevant(line))
                {
                    lines.Add(line);
                }
            }
        }
        catch (IOException)
        {
        }

        return lines;
    }

    private static async Task<int?> FindEditorAsync(string directory, bool isHidden)
    {
        foreach (var line in await CommandLines.ReadAsync(ProgramName).ConfigureAwait(false))
        {
            var process = line.AsSpan().TrimStart();
            var end = process.IndexOf(' ');

            if (end > 0 && IsEditor(line, directory, isHidden) && int.TryParse(process[..end], CultureInfo.InvariantCulture, out var id))
            {
                return id;
            }
        }

        return null;
    }

    private static async Task IgnoreCancellationAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static Process? StartHider()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            var startInfo = new ProcessStartInfo("/usr/bin/osascript", ["-l", "JavaScript", "-e", ReadResource("hide.js")]) { RedirectStandardOutput = true, RedirectStandardError = true };
            return Process.Start(startInfo);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    private static void Stop(Process? process)
    {
        if (process is { HasExited: false })
        {
            process.Kill();
        }
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(UnityCli).Assembly.GetManifestResourceStream($"{typeof(UnityCli).Namespace}.{name}")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task<bool> FindCommandAsync(CancellationToken cancellationToken)
    {
        _path ??= await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false);
        _command ??= LoginShell.Find(CommandName, _path);

        if (_command is null)
        {
            _command = LoginShell.Find(CommandName, LoginShell.AddUserFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".unity", "bin")));
        }

        return _command is not null;
    }

    private async Task TerminateAsync(string directory)
    {
        if (await FindEditorAsync(directory, true).ConfigureAwait(false) is not null)
        {
            await RunAsync(["close", directory, "--force", "--timeout", "5", "--json"], CancellationToken.None).ConfigureAwait(false);
        }
    }

    private string GetPath(string directory, string fileName)
    {
        return Path.Combine(Path.GetDirectoryName(new Project(directory, _dataDirectory).EngineLogPath)!, fileName);
    }

    private EngineResult? ReadDialogFile(string directory)
    {
        try
        {
            return ReadOpenDialog(File.ReadAllText(GetPath(directory, DialogFile)));
        }
        catch (IOException)
        {
            return null;
        }
    }

    private async Task WaitForOpenDialogAsync(string directory, bool isOpen, CancellationToken cancellationToken)
    {
        while (ReadDialogFile(directory) is not null != isOpen)
        {
            await Task.Delay(s_dialogInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WaitForDialogToCloseAsync(string directory, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(s_dialogTimeout, _timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        await IgnoreCancellationAsync(WaitForOpenDialogAsync(directory, false, either.Token)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private async Task<EngineResult> WaitForDialogAsync(string logPath, CancellationToken cancellationToken)
    {
        while (!File.Exists(logPath))
        {
            await Task.Delay(s_logInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }

        using var reader = new StreamReader(new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        var lines = new List<string>();
        var isFound = false;

        while (true)
        {
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (IsRelevant(line))
                {
                    lines.Add(line);
                }
            }

            var dialog = ReadDialog(lines);

            if (isFound)
            {
                return dialog!.Value;
            }

            isFound = dialog is not null;
            await Task.Delay(isFound ? s_dialogGrace : s_logInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<string> EvaluateAsync(string directory, string script, string timeoutSeconds, CancellationToken cancellationToken)
    {
        return RunAsync(["command", "eval", script, "--project-path", directory, "--timeout", timeoutSeconds, "--json"], cancellationToken);
    }

    private async Task<bool> TrySetPlayingAsync(string directory, bool isPlaying, CancellationToken cancellationToken)
    {
        var result = await RunCommandAsync(["command", "editor.playmode", isPlaying ? "start" : "stop", "--project-path", directory, "--json"], cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    private async Task<string> RunAsync(string[] arguments, CancellationToken cancellationToken)
    {
        return (await RunCommandAsync(arguments, cancellationToken).ConfigureAwait(false)).Output;
    }

    private Task<CommandResult> RunCommandAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(_command!, arguments);
        startInfo.Environment["PATH"] = _path;
        startInfo.Environment["UNITY_DONOTSTARTBUGREPORTER"] = "1";
        return CommandRunner.RunAsync(startInfo, cancellationToken);
    }
}
