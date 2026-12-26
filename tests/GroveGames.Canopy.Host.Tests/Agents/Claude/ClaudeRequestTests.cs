using System.Buffers;
using System.Text;
using System.Text.Json;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeRequestTests
{
    private static JsonElement WriteAnswer(AgentPermissionAnswer answer)
    {
        using var request = JsonDocument.Parse("""{"input":{"command":"ls"},"permission_suggestions":[{"type":"setMode"}]}""");
        var output = new ArrayBufferWriter<byte>();
        ClaudeRequest.WriteAnswer(output, "r1", request.RootElement, answer);
        return JsonDocument.Parse(output.WrittenMemory).RootElement.GetProperty("response").GetProperty("response");
    }

    [Fact]
    public void WritePrompt_MultilineText_StaysOnOneLine()
    {
        var output = new ArrayBufferWriter<byte>();

        ClaudeRequest.WritePrompt(output, "zıpla\n\"şimdi\"", []);

        var line = Encoding.UTF8.GetString(output.WrittenSpan);
        Assert.Equal(line.Length - 1, line.IndexOf('\n'));
        using var json = JsonDocument.Parse(line);
        Assert.Equal("zıpla\n\"şimdi\"", json.RootElement.GetProperty("message").GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void WritePrompt_Files_AreMentionedSoTheAgentReadsThemRightAway()
    {
        var output = new ArrayBufferWriter<byte>();

        ClaudeRequest.WritePrompt(output, "use these", ["/art/my hero.png", "/art/a\"b.png"]);

        using var json = JsonDocument.Parse(output.WrittenMemory);
        Assert.Equal("use these\n\n@\"/art/my hero.png\"\n/art/a\"b.png", json.RootElement.GetProperty("message").GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void WriteAnswer_Deny_NeverAllows()
    {
        var answer = WriteAnswer(AgentPermissionAnswer.Deny);

        Assert.Equal("deny", answer.GetProperty("behavior").GetString());
        Assert.False(answer.TryGetProperty("updatedPermissions", out _));
    }

    [Theory]
    [InlineData(AgentPermissionAnswer.Allow, false)]
    [InlineData(AgentPermissionAnswer.AlwaysAllow, true)]
    public void WriteAnswer_Allow_KeepsTheInputAndOnlyAlwaysAllowChangesRules(AgentPermissionAnswer value, bool changesRules)
    {
        var answer = WriteAnswer(value);

        Assert.Equal("allow", answer.GetProperty("behavior").GetString());
        Assert.Equal("ls", answer.GetProperty("updatedInput").GetProperty("command").GetString());
        Assert.Equal(changesRules, answer.TryGetProperty("updatedPermissions", out _));
    }
}
