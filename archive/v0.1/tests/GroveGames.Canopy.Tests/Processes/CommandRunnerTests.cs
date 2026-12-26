using System.Collections.Immutable;
using System.Diagnostics;
using GroveGames.Canopy.Processes;

namespace GroveGames.Canopy.Tests.Processes;

public sealed class CommandRunnerTests
{
    private const string Shell = "/bin/sh";

    [Fact]
    public async Task RunAsync_CommandWritesOutput_CapturesStreamsAndExitCode()
    {
        // Arrange
        var runner = new CommandRunner(TimeProvider.System);
        var spec = ShellCommand("printf out; printf err >&2; exit 3");

        // Act
        var result = await runner.RunAsync(spec, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new CommandResult(3, "out", "err", false), result);
    }

    [Fact]
    public async Task RunAsync_ArgumentsWithSpacesAndQuotes_ArePassedUnchanged()
    {
        // Arrange
        var runner = new CommandRunner(TimeProvider.System);
        var spec = new CommandSpec(Shell, ["-c", "printf '%s|' \"$@\"", "sh", "a b", "it's", "--flag=\"x\""]);

        // Act
        var result = await runner.RunAsync(spec, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("a b|it's|--flag=\"x\"|", result.StandardOutput);
    }

    [Fact]
    public async Task RunAsync_EnvironmentOverride_IsVisibleToProcess()
    {
        // Arrange
        var runner = new CommandRunner(TimeProvider.System);
        var spec = ShellCommand("printf %s \"$CANOPY_TEST_VALUE\"") with
        {
            Environment = ImmutableDictionary<string, string?>.Empty.Add("CANOPY_TEST_VALUE", "set"),
        };

        // Act
        var result = await runner.RunAsync(spec, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("set", result.StandardOutput);
    }

    [Fact]
    public async Task RunAsync_WorkingDirectory_RunsThere()
    {
        // Arrange
        var runner = new CommandRunner(TimeProvider.System);
        var spec = ShellCommand("pwd") with { WorkingDirectory = "/" };

        // Act
        var result = await runner.RunAsync(spec, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("/", result.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task RunAsync_TimeoutExceeded_KillsProcessAndReportsTimedOut()
    {
        // Arrange
        var runner = new CommandRunner(TimeProvider.System);
        var spec = ShellCommand("sleep 30") with { Timeout = TimeSpan.FromMilliseconds(200) };
        var stopwatch = Stopwatch.StartNew();

        // Act
        var result = await runner.RunAsync(spec, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.TimedOut);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task RunAsync_Cancelled_ThrowsOperationCanceled()
    {
        // Arrange
        var runner = new CommandRunner(TimeProvider.System);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));

        // Act
        var exception = await Record.ExceptionAsync(() => runner.RunAsync(ShellCommand("sleep 30"), cancellation.Token));

        // Assert
        Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
    }

    private static CommandSpec ShellCommand(string script)
    {
        return new CommandSpec(Shell, ["-c", script]);
    }
}
