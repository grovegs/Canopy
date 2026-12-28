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
    private const string PackageName = "com.grovegames.canopy";
    private const string HiddenArgument = "-canopyHidden";
    private const string DiscardAnswer = "discard";
    private const string SaveAnswer = "save";
    private const string DialogFile = "dialog.json";
    private const string DialogAnswerFile = "dialog-answer";
    private const string UpdaterMark = "[API Updater] Updated Files:";
    private const string OpenAnywayAnswer = "more";
    private const string EditorProgram = "/Unity.app/Contents/MacOS/Unity";
    private const int MaxLines = 10;

    // Section 2.8 of Unity's Editor terms. A plan can allow more, which nothing on this computer tells.
    private const int MaxEditors = 3;

    // Without a limit a command waits forever for an Editor that hangs.
    private const string CommandTimeoutSeconds = "10";
    private const string SaveTimeoutSeconds = "60";

    // The first import of a large project can take a long time.
    private const string OpenTimeoutSeconds = "3600";

    private static readonly TimeSpan s_closeInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_dialogInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan s_dialogTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_resizeInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_resizeTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_logInterval = TimeSpan.FromMilliseconds(500);

    // Unity can compile again at start and get further, so a dialog is only assumed when nothing follows.
    private static readonly TimeSpan s_dialogGrace = TimeSpan.FromSeconds(8);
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
    private string? _path;

    public string Name => "Unity";

    // A plain cube, because the Unity logo is a trademark.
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
    }

    public bool Supports(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return File.Exists(Path.Combine(directory, "ProjectSettings", "ProjectVersion.txt"));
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
        return null;
    }

    public async Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (size.IsEmpty || await FindEditorAsync(directory, false).ConfigureAwait(false) is null || !await FindCommandAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // Unity keeps one size with this name and changes it, so the user's own list stays as it is.
        var script = string.Create(CultureInfo.InvariantCulture, $"UnityEditor.PlayModeWindow.SetCustomRenderingResolution({size.Width}, {size.Height}, \"Canopy\"); return \"done\";");
        var started = _timeProvider.GetTimestamp();

        // An Editor that compiles takes no commands.
        while (ReadText(await EvaluateAsync(directory, script, CommandTimeoutSeconds, cancellationToken).ConfigureAwait(false)) is null
            && _timeProvider.GetElapsedTime(started) < s_resizeTimeout)
        {
            await Task.Delay(s_resizeInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        // Its picture reaches Canopy through macOS, and only there Canopy can hide the Editor.
        if (!OperatingSystem.IsMacOS())
        {
            return EngineResult.Failed("Unity games only run on macOS for now. You can use one on a Mac from here: add that Mac in the menu with the computers.");
        }

        if (!HasPackage(directory))
        {
            return EngineResult.Failed($"This project doesn't have the Canopy package. Add {PackageName} to it, then try again.");
        }

        if (!await FindCommandAsync(cancellationToken).ConfigureAwait(false))
        {
            return EngineResult.Failed("The unity command was not found. Install the Unity CLI, then try again.");
        }

        var project = new Project(directory, _dataDirectory);
        PrivateFiles.CreateDirectory(Path.GetDirectoryName(project.EngineLogPath)!);
        var isOpen = await FindEditorAsync(directory, false).ConfigureAwait(false) is not null;

        if (isOpen && ReadDialogFile(directory) is not null)
        {
            // The command would wait for the dialog. WaitAsync asks about it.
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

        // Unity does not compile while the game runs.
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
            // Unity names old errors only the first time.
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

            // The user opened this one, sees its dialogs, and may close it whenever they like.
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
            // Gone already.
        }

        return EngineResult.Closed();
    }

    public async Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(answer);

        // Moved into place, so the Editor never reads half of it.
        var path = GetPath(directory, DialogAnswerFile);
        await File.WriteAllTextAsync(path + ".new", answer, cancellationToken).ConfigureAwait(false);
        File.Move(path + ".new", path, true);
    }

    public async Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        // An Editor the user opened is theirs to close.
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
            // The Editor cannot close while a dialog is open.
            if (ReadDialogFile(directory) is { } question)
            {
                return question;
            }

            // Closing in Play mode leads to a recovery dialog at the next start.
            await RunAsync(["command", "editor.playmode", "stop", "--project-path", directory, "--timeout", CommandTimeoutSeconds], cancellationToken).ConfigureAwait(false);
            // The unity command only looks at scenes, so a prefab that is being edited would be lost without a word.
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

    // The text a script returned. Null means that the Editor is too busy to run it.
    internal static string? ReadText(string output)
    {
        try
        {
            // The command can add a line of its own.
            using var document = JsonDocument.Parse(output.AsMemory(0, output.IndexOf('\n') is var end and >= 0 ? end : output.Length));
            return document.RootElement.ValueKind == JsonValueKind.String ? document.RootElement.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // An Editor that compiles or reloads cannot tell yet whether something is unsaved.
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

    // Null when the scripts compile, and empty when Unity does not say what is wrong with them.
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

    // Finds out from the log which dialog Unity shows, or null when it shows none.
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

        // Unity asks this once per change, so opening again without an update works. Its own update is skipped then, so the agent does it.
        var warnings = string.Join('\n', log.Where(line => line.Contains("(UnityUpgradable)", StringComparison.Ordinal)).Distinct().Take(MaxLines));
        return EngineResult.Question(
            "Some scripts use an old Unity API. Unity wants to update them.",
            warnings,
            [
                new EngineChoice(EngineChoiceKind.AskAgent, "Ask to update them", $"Some scripts use an old Unity API. Update all of them to the replacements Unity names:\n\n{warnings}"),
                new EngineChoice(EngineChoiceKind.Answer, "Open without updating", string.Empty),
            ]);
    }

    // What the Editor's plugin wrote about the dialog that is open.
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
        // Import workers name the project too, but are not the Editor.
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

        // The command opens a project by the path that Unity Hub knows, which may lead there through a link.
        var path = arguments[(start + option.Length)..];
        var resolved = Project.Resolve(directory);

        // Nothing marks the end of a path that may have spaces, so every place where an option could follow is tried.
        for (var end = path.IndexOf(" -", StringComparison.Ordinal); end >= 0; end = path.IndexOf(" -", end + 1, StringComparison.Ordinal))
        {
            if (IsFolder(path[..end], directory, resolved))
            {
                return true;
            }
        }

        return IsFolder(path, directory, resolved);
    }

    // Counts the Editors of all projects, and the ones on their way that are not running yet.
    internal static int CountEditors(IReadOnlyList<string> processes, IReadOnlyList<string> opening)
    {
        return processes.Count(IsAnyEditor) + opening.Count(directory => !processes.Any(process => IsEditor(process, directory, false)));
    }

    internal static bool HasPackage(string directory)
    {
        var packages = Path.Combine(directory, "Packages");

        if (Directory.Exists(Path.Combine(packages, PackageName)))
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(packages, "manifest.json")));
            return document.RootElement.TryGetProperty("dependencies"u8, out var dependencies) && dependencies.TryGetProperty(PackageName, out _);
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    // A crash leaves scene backups that make the next start ask a question. They may hold unsaved work, so they are kept.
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
        var program = process.AsSpan().TrimStart().TrimStart("0123456789").TrimStart();
        var end = program.IndexOf(EditorProgram, StringComparison.Ordinal);

        // Another program can have the path of an Editor among its arguments.
        if (end < 0 || program[0] != '/' || program[..end].Contains(" /", StringComparison.Ordinal) || program[..end].Contains(" -", StringComparison.Ordinal))
        {
            return false;
        }

        var arguments = program[(end + EditorProgram.Length)..];
        return (arguments.IsEmpty || arguments[0] == ' ') && !arguments.Contains(" -adb2 ", StringComparison.Ordinal);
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
            var open = RunAsync(["open", directory, "--args", arguments, "--until-ready", "--timeout", OpenTimeoutSeconds, "--json"], stop.Token);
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
                // Unity waits for an answer where nobody can see it, and takes no commands. The user is asked in the tab instead.
                await stop.CancelAsync().ConfigureAwait(false);
                await IgnoreCancellationAsync(Task.WhenAll(open, openDialog)).ConfigureAwait(false);
                await TerminateAsync(directory).ConfigureAwait(false);
                return await dialog.ConfigureAwait(false);
            }

            var output = await open.ConfigureAwait(false);
            await stop.CancelAsync().ConfigureAwait(false);
            await IgnoreCancellationAsync(Task.WhenAll(dialog, openDialog)).ConfigureAwait(false);
            return ReadError(output) is { } error ? EngineResult.Failed(error) : EngineResult.Open();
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

    // Tabs can open at the same time, and it takes a while until their Editors are among the running programs.
    private async Task<bool> TryTakePlaceAsync(string directory, bool isForced)
    {
        var processes = await ReadProcessesAsync().ConfigureAwait(false);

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

    private static async Task<string[]> ReadProcessesAsync()
    {
        var result = await CommandRunner.RunAsync(new ProcessStartInfo("/bin/ps", ["-axww", "-o", "pid=,args="]), CancellationToken.None).ConfigureAwait(false);
        return result.Output.Split('\n');
    }

    // Asking the running programs also finds an Editor that an earlier Canopy left behind.
    private static async Task<int?> FindEditorAsync(string directory, bool isHidden)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        foreach (var line in await ReadProcessesAsync().ConfigureAwait(false))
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
            // It was asked to stop.
        }
    }

    // The package hides the Editor for good, but it loads late. Until then this keeps the splash screen away.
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
            var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".unity", "bin", CommandName);
            _command = File.Exists(installed) ? installed : null;
        }

        return _command is not null;
    }

    // Only for an Editor that is still starting: it is not in Play mode, holds nothing to save and takes no commands yet.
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
            // No dialog is open.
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

    // The command writes nothing when it worked.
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
