using System.Text;
using GroveGames.Canopy.Host.Terminals;

namespace GroveGames.Canopy.Host.Tests.Terminals;

public sealed class TerminalSessionTests
{
    private const string Shell = "/bin/sh";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    private sealed class TestOutput
    {
        private readonly Lock _lock;
        private readonly MemoryStream _bytes;

        public string Text
        {
            get
            {
                lock (_lock)
                {
                    return Encoding.UTF8.GetString(_bytes.ToArray());
                }
            }
        }

        public TestOutput()
        {
            _lock = new Lock();
            _bytes = new MemoryStream();
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> data)
        {
            lock (_lock)
            {
                _bytes.Write(data.Span);
            }

            return ValueTask.CompletedTask;
        }

        public async Task WaitForAsync(string text, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(s_timeout);

            while (!Text.Contains(text, StringComparison.Ordinal))
            {
                await Task.Delay(5, timeout.Token);
            }
        }
    }

    private static Task<TerminalSession> StartAsync(string script, CancellationToken cancellationToken)
    {
        return TerminalSession.StartAsync(new TerminalCommand(Shell, ["-c", script], "/"), 80, 24, cancellationToken);
    }

    [Fact]
    public async Task Start_ProgramWritesText_DeliversItAsUtf8()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = new TestOutput();
        await using var session = await StartAsync("printf 'ığüşöç İĞÜŞÖÇ 😀 done'", cancellationToken);

        session.Start(output.WriteAsync);
        await output.WaitForAsync("done", cancellationToken);

        Assert.Equal("ığüşöç İĞÜŞÖÇ 😀 done", output.Text);
    }

    [Fact]
    public async Task Start_Environment_DescribesTheTerminal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = new TestOutput();
        await using var session = await StartAsync("printf \"$TERM $COLORTERM $TERM_PROGRAM $(pwd) done\"", cancellationToken);

        session.Start(output.WriteAsync);
        await output.WaitForAsync("done", cancellationToken);

        Assert.Equal("xterm-256color truecolor Canopy / done", output.Text);
    }

    [Fact]
    public async Task Start_CalledTwice_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = new TestOutput();
        await using var session = await StartAsync("sleep 5", cancellationToken);
        session.Start(output.WriteAsync);

        Assert.Throws<InvalidOperationException>(() => session.Start(output.WriteAsync));
    }

    [Fact]
    public async Task Write_ManyChunks_ArriveInOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = new TestOutput();
        await using var session = await StartAsync("stty raw -echo; printf ready; cat", cancellationToken);
        session.Start(output.WriteAsync);
        await output.WaitForAsync("ready", cancellationToken);
        var expected = new StringBuilder("ready");

        for (var i = 0; i < 2000; i++)
        {
            var chunk = i + ";";
            expected.Append(chunk);
            session.Write(Encoding.UTF8.GetBytes(chunk));
        }

        await output.WaitForAsync("1999;", cancellationToken);

        Assert.Equal(expected.ToString(), output.Text);
    }

    [Fact]
    public async Task Resize_RunningProgram_SeesTheNewSize()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = new TestOutput();
        await using var session = await StartAsync("stty size; read line; stty size; printf done", cancellationToken);
        session.Start(output.WriteAsync);
        await output.WaitForAsync("24 80", cancellationToken);

        session.Resize(132, 43);
        session.Write("\r"u8);
        await output.WaitForAsync("done", cancellationToken);

        Assert.Contains("43 132", output.Text);
    }

    [Theory]
    [InlineData("exit 7", 7)]
    [InlineData("sleep 0.2; exit 3", 3)]
    public async Task Exited_ProgramEnds_ReportsItsExitCode(string script, int exitCode)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var session = await StartAsync(script, cancellationToken);
        session.Start(new TestOutput().WriteAsync);

        var actual = await session.Exited.WaitAsync(s_timeout, cancellationToken);

        Assert.Equal(exitCode, actual);
    }

    [Fact]
    public async Task DisposeAsync_RunningProgram_EndsItAndIgnoresLaterCalls()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = new TestOutput();
        var session = await StartAsync("printf ready; sleep 60", cancellationToken);
        session.Start(output.WriteAsync);
        await output.WaitForAsync("ready", cancellationToken);

        await session.DisposeAsync().AsTask().WaitAsync(s_timeout, cancellationToken);
        session.Write("x"u8);
        session.Resize(10, 10);
        await session.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => session.Start(output.WriteAsync));
    }

    [Fact]
    public async Task Write_AfterWarmUp_DoesNotAllocateOnTheCallingThread()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var session = await StartAsync("cat > /dev/null", cancellationToken);
        session.Start(new TestOutput().WriteAsync);
        Span<byte> key = stackalloc byte[1];

        for (var i = 0; i < 1000; i++)
        {
            session.Write(key);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 1000; i++)
        {
            session.Write(key);
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4096);
    }
}
