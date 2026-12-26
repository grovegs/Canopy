using System.Text;
using System.Threading.Channels;
using GroveGames.Canopy.Processes;

namespace GroveGames.Canopy.Tests.Processes;

public sealed class ProcessHostTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Start_Cat_EchoesStandardInputLinesToStandardOutput()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new ProcessHost();
        await using var process = host.Start(new ProcessSpec("/bin/cat", []));

        // Act
        await process.WriteLineAsync("""{"type":"user"}"""u8.ToArray(), cancellationToken);
        await process.WriteLineAsync("second"u8.ToArray(), cancellationToken);
        var first = await ReadLineAsync(process.StandardOutput, cancellationToken);
        var second = await ReadLineAsync(process.StandardOutput, cancellationToken);

        // Assert
        Assert.Equal("""{"type":"user"}""", first);
        Assert.Equal("second", second);
    }

    [Fact]
    public async Task Start_ProcessWritesStandardError_ReadsLinesThenCompletes()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new ProcessHost();
        await using var process = host.Start(new ProcessSpec("/bin/sh", ["-c", "printf 'a\\r\\nb' >&2"]));

        // Act
        var lines = await ReadAllAsync(process.StandardError, cancellationToken);

        // Assert
        Assert.Equal(["a", "b"], lines);
    }

    [Fact]
    public async Task Start_ProcessExits_ReportsExitCode()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new ProcessHost();
        await using var process = host.Start(new ProcessSpec("/bin/sh", ["-c", "exit 7"]));

        // Act
        var exitCode = await process.Exited.WaitAsync(s_timeout, cancellationToken);

        // Assert
        Assert.Equal(7, exitCode);
    }

    [Fact]
    public async Task Kill_RunningProcess_ExitsAndCompletesOutput()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new ProcessHost();
        await using var process = host.Start(new ProcessSpec("/bin/sh", ["-c", "sleep 30"]));

        // Act
        process.Kill();
        await process.Exited.WaitAsync(s_timeout, cancellationToken);
        var lines = await ReadAllAsync(process.StandardOutput, cancellationToken);

        // Assert
        Assert.Empty(lines);
    }

    [Fact]
    public async Task WriteLineAsync_AfterDispose_Throws()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = new ProcessHost();
        var process = host.Start(new ProcessSpec("/bin/cat", []));
        await process.DisposeAsync();

        // Act
        var exception = await Record.ExceptionAsync(() => process.WriteLineAsync("x"u8.ToArray(), cancellationToken).AsTask());

        // Assert
        Assert.IsType<ObjectDisposedException>(exception);
    }

    [Fact]
    public void Start_MissingExecutable_Throws()
    {
        // Arrange
        var host = new ProcessHost();

        // Act
        var exception = Record.Exception(() => host.Start(new ProcessSpec("/nonexistent/canopy-test-binary", [])));

        // Assert
        Assert.NotNull(exception);
    }

    private static async Task<string> ReadLineAsync(ChannelReader<ReadOnlyMemory<byte>> reader, CancellationToken cancellationToken)
    {
        var line = await reader.ReadAsync(cancellationToken).AsTask().WaitAsync(s_timeout, cancellationToken);
        return Encoding.UTF8.GetString(line.Span);
    }

    private static async Task<List<string>> ReadAllAsync(ChannelReader<ReadOnlyMemory<byte>> reader, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_timeout);
        var lines = new List<string>();
        await foreach (var line in reader.ReadAllAsync(timeout.Token))
        {
            lines.Add(Encoding.UTF8.GetString(line.Span));
        }

        return lines;
    }
}
