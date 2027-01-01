using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Tests.Processes;

public sealed class NewProgramTests : IDisposable
{
    private sealed class TestTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            return true;
        }

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private readonly Action _whileWaiting;
        private int _waits;

        public int Waits => _waits;

        public TestTimeProvider(Action whileWaiting)
        {
            _whileWaiting = whileWaiting;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _waits++;
            _whileWaiting();
            ThreadPool.QueueUserWorkItem(_ => callback(state));
            return new TestTimer();
        }
    }

    private readonly string _directory;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public NewProgramTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task WaitUntilItStarts_FileStillOpenForWriting_TriesAgainOnceItIsClosed()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux refuses to start it.");
        var program = Path.Combine(_directory, "program");
        File.Copy("/bin/true", program);
        var writer = new FileStream(program, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        var time = new TestTimeProvider(writer.Dispose);

        await NewProgram.WaitUntilItStartsAsync(program, time, Token);

        Assert.InRange(time.Waits, 1, int.MaxValue);
    }

    [Fact]
    public async Task WaitUntilItStarts_FileThatIsNoProgram_DoesNotWait()
    {
        var program = Path.Combine(_directory, "program");
        await File.WriteAllTextAsync(program, "text", Token);
        var time = new TestTimeProvider(static () => { });

        await NewProgram.WaitUntilItStartsAsync(program, time, Token);

        Assert.Equal(0, time.Waits);
    }
}
