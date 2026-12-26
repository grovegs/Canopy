using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeOptionsTests
{
    private static string ReadRecording()
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Agents", "Claude", "Recordings", "initialize.jsonl"));
    }

    [Fact]
    public void Create_NothingChosen_OffersTheModelsOfTheCli()
    {
        var models = ClaudeOptions.ReadModels(ReadRecording());

        var options = ClaudeOptions.Create(models, []);

        Assert.Equal(["model", "effort"], options.Select(static option => option.Id));
        Assert.Equal("default", options[0].Value);
        Assert.Equal(["Default (Opus 5.6)", "Opus 5.6", "Fable 5.2", "Sonnet 5.6", "Haiku 5.5"], options[0].Choices.Select(static choice => choice.Name));
        Assert.Equal(string.Empty, options[1].Value);
        Assert.Equal(["Default", "Low", "Medium", "High", "Extra high", "Max"], options[1].Choices.Select(static choice => choice.Name));
    }

    [Fact]
    public void Create_ModelThatIsGone_GoesBackToTheDefault()
    {
        var models = ClaudeOptions.ReadModels(ReadRecording());

        var options = ClaudeOptions.Create(models, [new AgentSetting("model", "claude-2"), new AgentSetting("effort", "high")]);

        Assert.Equal(["default", "high"], options.Select(static option => option.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Not logged in")]
    [InlineData("""{"type":"control_response","response":{"response":{}}}""")]
    [InlineData("""{"response":7}""")]
    public void ReadModels_OtherOutput_OffersNothing(string output)
    {
        Assert.Empty(ClaudeOptions.Create(ClaudeOptions.ReadModels(output), []));
    }

    [Fact]
    public void AddArguments_Settings_AreFlagsOfTheCli()
    {
        List<string> arguments = [];

        ClaudeOptions.AddArguments(arguments, [new AgentSetting("model", "sonnet"), new AgentSetting("effort", string.Empty), new AgentSetting("other", "x")]);

        Assert.Equal(["--model", "sonnet"], arguments);
    }
}
