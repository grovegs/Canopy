using System.Text.Json;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Tests.Workspaces;

public sealed class WorkspaceStateTests
{
    private static WorkspaceState Create(params WaitingMessage[] queue)
    {
        return new WorkspaceState("Game", string.Empty, true, true, false, false, false, false, string.Empty, string.Empty, string.Empty, default, null, new WorkspaceNotice(string.Empty, string.Empty, []), null, null, [], [.. queue]);
    }

    private static WorkspaceState Read(string json)
    {
        return JsonSerializer.Deserialize(json, RemoteJsonContext.Default.RemoteState)!.State!;
    }

    [Fact]
    public void Queue_SentToAnotherDevice_ArrivesWithItsPlaces()
    {
        var state = Create(new WaitingMessage(1, "second", ["/a.png"]), new WaitingMessage(3, "third", []));

        var queue = Read(JsonSerializer.Serialize(new RemoteState(1, state), RemoteJsonContext.Default.RemoteState)).Queue;

        Assert.Equal([1, 3], queue.Select(static message => message.Id));
        Assert.Equal(["second", "third"], queue.Select(static message => message.Text));
        Assert.Equal(["/a.png"], queue[0].Files);
    }

    [Fact]
    public void Usage_SentToAnotherDevice_Arrives()
    {
        var meter = new AgentMeter("5 hours", "Opus", 38.5, new DateTimeOffset(2026, 12, 30, 19, 0, 0, TimeSpan.Zero));
        var state = new WorkspaceState("Game", string.Empty, true, true, false, false, false, false, string.Empty, string.Empty, string.Empty, default, null, new WorkspaceNotice(string.Empty, string.Empty, []), null, null, [], [], [meter]);

        var read = Read(JsonSerializer.Serialize(new RemoteState(1, state), RemoteJsonContext.Default.RemoteState));

        Assert.Equal(meter, Assert.Single(read.Usage));
        Assert.Equal(meter, Assert.Single(state.HideGame(new WorkspaceNotice("Hidden", string.Empty, [])).Usage));
        Assert.Empty(Read("""{"state":{"title":"Game"}}""").Usage);
    }

    [Fact]
    public void Waiting_SeveralMessages_IsOneForDevicesThatKnowOnlyOne()
    {
        var state = Create(new WaitingMessage(1, "second", ["/a.png"]), new WaitingMessage(3, "third", ["/b.png"]));

        Assert.Equal("second\n\nthird", state.Waiting!.Text);
        Assert.Equal(["/a.png", "/b.png"], state.Waiting.Files);
        Assert.Null(Create().Waiting);
    }

    [Fact]
    public void HideGame_RunningGame_OnlyChangesTheGame()
    {
        var state = new WorkspaceState("Game", "main", true, true, false, true, true, true, "Reading", "Claude", "M0", new GameSize(100, 200), null, new WorkspaceNotice("Runs", string.Empty, []), null, null, [], [new WaitingMessage(1, "next", [])], default, "Fireflies");

        var hidden = state.HideGame(new WorkspaceNotice("Hidden", string.Empty, []));

        Assert.Equal((false, "Hidden"), (hidden.IsGameRunning, hidden.Engine.Text));
        Assert.Equal("Fireflies", hidden.Repository);
        Assert.Equal((state.Title, state.Branch, state.IsStarted, state.IsWorking, state.HasSaved, state.CanChooseAgent, state.Activity, state.AgentName, state.Size), (hidden.Title, hidden.Branch, hidden.IsStarted, hidden.IsWorking, hidden.HasSaved, hidden.CanChooseAgent, hidden.Activity, hidden.AgentName, hidden.Size));
        Assert.Equal("next", Assert.Single(hidden.Queue).Text);
    }

    [Fact]
    public void Queue_FromAComputerThatSendsOnlyOne_HasThatOne()
    {
        var state = Read("""{"state":{"title":"Game","waiting":{"text":"second","files":[]}}}""");

        Assert.Equal("second", Assert.Single(state.Queue).Text);
        Assert.Empty(Read("""{"state":{"title":"Game"}}""").Queue);
    }
}
