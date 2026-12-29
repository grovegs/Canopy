using System.Text.Json;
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
    public void Waiting_SeveralMessages_IsOneForDevicesThatKnowOnlyOne()
    {
        var state = Create(new WaitingMessage(1, "second", ["/a.png"]), new WaitingMessage(3, "third", ["/b.png"]));

        Assert.Equal("second\n\nthird", state.Waiting!.Text);
        Assert.Equal(["/a.png", "/b.png"], state.Waiting.Files);
        Assert.Null(Create().Waiting);
    }

    [Fact]
    public void Queue_FromAComputerThatSendsOnlyOne_HasThatOne()
    {
        var state = Read("""{"state":{"title":"Game","waiting":{"text":"second","files":[]}}}""");

        Assert.Equal("second", Assert.Single(state.Queue).Text);
        Assert.Empty(Read("""{"state":{"title":"Game"}}""").Queue);
    }
}
