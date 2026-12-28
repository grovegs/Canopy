using GroveGames.Canopy.App.Examples;
using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.App.Tests.Examples;

public sealed class ExampleWorkspaceTests
{
    private sealed class TestTimer : ITimer
    {
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private bool _isDue;

        public TestTimer(TimerCallback callback, object? state, TimeSpan dueTime)
        {
            _callback = callback;
            _state = state;
            _isDue = dueTime != Timeout.InfiniteTimeSpan;
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _isDue = dueTime != Timeout.InfiniteTimeSpan;
            return true;
        }

        public void Fire()
        {
            if (_isDue)
            {
                _isDue = false;
                _callback(_state);
            }
        }

        public void Dispose()
        {
            _isDue = false;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private readonly List<TestTimer> _timers;

        public TestTimeProvider()
        {
            _timers = [];
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new TestTimer(callback, state, dueTime);
            _timers.Add(timer);
            return timer;
        }

        public void Pass()
        {
            foreach (var timer in _timers.ToArray())
            {
                timer.Fire();
            }
        }
    }

    [Theory]
    [InlineData("Make the leaves faster", nameof(ExampleChange.Faster))]
    [InlineData("make them SLOWER", nameof(ExampleChange.Slower))]
    [InlineData("add more leaves", nameof(ExampleChange.More))]
    [InlineData("Golden leaves please", nameof(ExampleChange.Golden))]
    [InlineData("Hello", nameof(ExampleChange.None))]
    public void FindChange_Text_IsWhatItAsksFor(string text, string expected)
    {
        Assert.Equal(expected, ExampleWorkspace.FindChange(text).ToString());
    }

    [Fact]
    public Task Answer_Allow_ChangesTheGame()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var time = new TestTimeProvider();
            var game = new ExampleGame(time);
            using var workspace = new ExampleWorkspace(game, time);

            await workspace.AskAsync("Make the leaves golden");
            Assert.True(workspace.State.IsWorking);
            await PassAsync(time);
            Assert.False(game.IsGolden);
            workspace.Answer(workspace.State.Permission!.Id, AgentPermissionAnswer.Allow);
            await PassAsync(time);

            Assert.True(game.IsGolden);
            Assert.False(workspace.State.IsWorking);
            Assert.Null(workspace.State.Permission);
        });
    }

    [Fact]
    public Task Answer_Deny_LeavesTheGame()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var time = new TestTimeProvider();
            var game = new ExampleGame(time);
            using var workspace = new ExampleWorkspace(game, time);

            await workspace.AskAsync("faster");
            await PassAsync(time);
            workspace.Answer(workspace.State.Permission!.Id, AgentPermissionAnswer.Deny);
            await PassAsync(time);

            Assert.Equal(1, game.Speed);
            Assert.False(workspace.State.IsWorking);
        });
    }

    [Fact]
    public Task Interrupt_WhileItThinks_SaysNothingMore()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var time = new TestTimeProvider();
            using var workspace = new ExampleWorkspace(new ExampleGame(time), time);

            await workspace.AskAsync("faster");
            var messages = workspace.Messages.Count;
            workspace.Interrupt();
            await PassAsync(time);

            Assert.Equal(messages, workspace.Messages.Count);
            Assert.Null(workspace.State.Permission);
            Assert.True(await workspace.AskAsync("slower"));
        });
    }

    private static async Task PassAsync(TestTimeProvider time)
    {
        time.Pass();
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { }, Avalonia.Threading.DispatcherPriority.Background);
    }
}
