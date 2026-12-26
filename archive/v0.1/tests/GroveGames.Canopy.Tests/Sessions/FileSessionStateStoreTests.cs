using GroveGames.Canopy.Sessions;

namespace GroveGames.Canopy.Tests.Sessions;

public sealed class FileSessionStateStoreTests : IDisposable
{
    private readonly string _directory;
    private readonly string _filePath;

    public FileSessionStateStoreTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "canopy-tests-" + Guid.NewGuid().ToString("N"));
        _filePath = Path.Combine(_directory, "nested", "state.json");
    }

    [Fact]
    public async Task GetAgentSessionIdAsync_MissingFile_ReturnsNull()
    {
        // Arrange
        var store = new FileSessionStateStore(_filePath);

        // Act
        var sessionId = await store.GetAgentSessionIdAsync("/projects/game", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(sessionId);
    }

    [Fact]
    public async Task SetAgentSessionIdAsync_ThenGetFromNewStore_ReturnsStoredId()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await new FileSessionStateStore(_filePath).SetAgentSessionIdAsync("/projects/game", "session-1", cancellationToken);
        var store = new FileSessionStateStore(_filePath);

        // Act
        var sessionId = await store.GetAgentSessionIdAsync("/projects/game", cancellationToken);

        // Assert
        Assert.Equal("session-1", sessionId);
    }

    [Fact]
    public async Task SetAgentSessionIdAsync_TwoProjects_KeepsEachSeparately()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = new FileSessionStateStore(_filePath);

        // Act
        await store.SetAgentSessionIdAsync("/projects/a", "session-a", cancellationToken);
        await store.SetAgentSessionIdAsync("/projects/b", "session-b", cancellationToken);
        await store.SetAgentSessionIdAsync("/projects/a", "session-a2", cancellationToken);

        // Assert
        Assert.Equal("session-a2", await store.GetAgentSessionIdAsync("/projects/a", cancellationToken));
        Assert.Equal("session-b", await store.GetAgentSessionIdAsync("/projects/b", cancellationToken));
    }

    [Fact]
    public async Task GetAgentSessionIdAsync_PathWithTrailingSeparator_MatchesSameProject()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = new FileSessionStateStore(_filePath);
        await store.SetAgentSessionIdAsync("/projects/game", "session-1", cancellationToken);

        // Act
        var sessionId = await store.GetAgentSessionIdAsync("/projects/game/", cancellationToken);

        // Assert
        Assert.Equal("session-1", sessionId);
    }

    [Fact]
    public async Task GetAgentSessionIdAsync_CorruptFile_ReturnsNull()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, "{ not json", cancellationToken);
        var store = new FileSessionStateStore(_filePath);

        // Act
        var sessionId = await store.GetAgentSessionIdAsync("/projects/game", cancellationToken);

        // Assert
        Assert.Null(sessionId);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
