using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class ChatLogTests : IDisposable
{
    private readonly string _root;
    private readonly string _path;

    public ChatLogTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _path = Path.Combine(_root, "project", "chat.jsonl");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Load_AfterAppend_ReturnsTheConversationAndSession()
    {
        var log = new ChatLog(_path);
        log.Append(new ChatEntry(ChatEntryKind.User, "daha \"yüksek\"\nzıplasın"));
        log.SetSession("s1");
        log.Append(new ChatEntry(ChatEntryKind.Agent, "Done."));

        var loaded = new ChatLog(_path);
        var entries = loaded.Load();

        Assert.Equal(["daha \"yüksek\"\nzıplasın", "Done."], entries.Select(e => e.Text));
        Assert.Equal([ChatEntryKind.User, ChatEntryKind.Agent], entries.Select(e => e.Kind));
        Assert.Equal("s1", loaded.SessionId);
    }

    [Fact]
    public void Load_HalfALineFromACrash_SkipsIt()
    {
        new ChatLog(_path).Append(new ChatEntry(ChatEntryKind.User, "one"));
        File.AppendAllText(_path, "{\"kind\":\"ag");

        Assert.Equal("one", Assert.Single(new ChatLog(_path).Load()).Text);
    }

    [Fact]
    public void Load_VeryLongConversation_KeepsTheNewestAndTheSession()
    {
        var log = new ChatLog(_path);
        log.SetSession("s1");

        for (var i = 0; i < 450; i++)
        {
            log.Append(new ChatEntry(ChatEntryKind.User, i.ToString()));
        }

        log.Load();
        Assert.Equal("0", log.Title);
        var reloaded = new ChatLog(_path);
        var entries = reloaded.Load();

        Assert.Equal(400, entries.Length);
        Assert.Equal("449", entries[^1].Text);
        Assert.Equal("s1", reloaded.SessionId);
        Assert.Equal("0", reloaded.Title);
    }

    [Fact]
    public void Title_Named_StaysWithTheConversation()
    {
        var log = new ChatLog(_path);
        Assert.Empty(log.Title);
        log.Append(new ChatEntry(ChatEntryKind.User, "fix this\nplease"));
        Assert.Equal("fix this", log.Title);

        log.Append(new ChatEntry(ChatEntryKind.Title, "Jump"));
        log.StartNew();

        Assert.Empty(log.Title);
        var saved = Assert.Single(log.ListSaved());
        Assert.Equal("Jump", saved.Title);
        log.Open(saved.Id);
        log.Load();
        Assert.Equal("Jump", log.Title);
        log.Append(new ChatEntry(ChatEntryKind.Title, string.Empty));
        Assert.Equal("fix this", log.Title);
    }

    [Fact]
    public void StartNew_NothingSaid_SavesNothing()
    {
        var log = new ChatLog(_path);
        log.SetSession("s1");

        log.StartNew();

        Assert.Null(log.SessionId);
        Assert.Empty(log.Load());
        Assert.Empty(log.ListSaved());
    }

    [Fact]
    public void Open_SavedChat_SwapsItWithTheCurrentOneAndItsSession()
    {
        var log = new ChatLog(_path);
        log.Append(new ChatEntry(ChatEntryKind.User, "jump higher\nplease"));
        log.SetSession("s1");
        log.StartNew();
        Assert.Empty(log.Load());
        log.Append(new ChatEntry(ChatEntryKind.User, "add a menu"));
        log.SetSession("s2");

        log.Open("../chat");
        log.Open(Assert.Single(log.ListSaved()).Id);

        Assert.Equal("jump higher\nplease", Assert.Single(log.Load()).Text);
        Assert.Equal("s1", log.SessionId);
        Assert.Equal("add a menu", Assert.Single(log.ListSaved()).Title);
    }

    [Fact]
    public void ListSaved_SeveralChats_NewestFirstByTheirFirstLine()
    {
        var log = new ChatLog(_path);
        log.Append(new ChatEntry(ChatEntryKind.User, "older\nmore"));
        File.SetLastWriteTime(_path, new DateTime(2026, 1, 1));
        log.StartNew();
        log.Append(new ChatEntry(ChatEntryKind.User, "newer"));
        log.StartNew();

        Assert.Equal(["newer", "older"], log.ListSaved().Select(chat => chat.Title));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Append_NewFile_IsPrivateToTheUser()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes. The user's folder is private there.");
        new ChatLog(_path).Append(new ChatEntry(ChatEntryKind.User, "one"));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_path));
    }
}
