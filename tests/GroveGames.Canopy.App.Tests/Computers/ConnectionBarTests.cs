using Avalonia.Controls;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Tests.Computers;

public sealed class ConnectionBarTests
{
    private sealed class TestTimeProvider : TimeProvider
    {
        private Action? _fire;

        public void Fire()
        {
            _fire!();
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _fire = () => callback(state);
            return System.CreateTimer(static _ => { }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    [Fact]
    public async Task Grace_EndsAfterTheAppIsGone_LeavesTheNextOneAlone()
    {
        var time = new TestTimeProvider();
        var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        Directory.CreateDirectory(Path.Combine(data, "remote"));
        new RemotePeersFile(Path.Combine(data, "remote", "computers.json")).Set(new RemotePeer("AA", "Studio Mac", DateTimeOffset.UnixEpoch, []));

        await HeadlessApplication.RunAsync(async () =>
        {
            await using var computers = new RemoteComputers(data, "Phone", null, TimeProvider.System);
            computers.Start();
            var bar = new ConnectionBar(time);
            bar.Show(computers.All.Single());
        });

        using var stop = new CancellationTokenSource();
        var firing = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                time.Fire();
                Thread.SpinWait(200);
            }
        }, TestContext.Current.CancellationToken);

        for (var i = 0; i < 200; i++)
        {
            await HeadlessApplication.RunAsync(() =>
            {
                new Window().Show();
                return Task.CompletedTask;
            });
        }

        await stop.CancelAsync();
        await firing;
        Directory.Delete(data, recursive: true);
    }
}
