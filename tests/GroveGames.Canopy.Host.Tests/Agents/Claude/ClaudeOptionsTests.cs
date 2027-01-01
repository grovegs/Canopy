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
        var offer = ClaudeOptions.Read(ReadRecording())!;

        var options = ClaudeOptions.Create(offer, []);

        Assert.Equal(["model", "effort", "mode"], options.Select(static option => option.Id));
        Assert.Equal("default", options[0].Value);
        Assert.Equal(["Default (Opus 5.6)", "Opus 5.6", "Fable 5.2", "Sonnet 5.6", "Haiku 5.5"], options[0].Choices.Select(static choice => choice.Name));
        Assert.Equal(string.Empty, options[1].Value);
        Assert.Equal(["Default", "Low", "Medium", "High", "Extra high", "Max"], options[1].Choices.Select(static choice => choice.Name));
    }

    [Fact]
    public void Create_ModelThatIsGone_GoesBackToTheDefault()
    {
        var offer = ClaudeOptions.Read(ReadRecording())!;

        var options = ClaudeOptions.Create(offer, [new AgentSetting("model", "claude-2"), new AgentSetting("effort", "high")]);

        Assert.Equal(["default", "high", "manual"], options.Select(static option => option.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Not logged in")]
    [InlineData("""{"type":"control_response","response":{"response":{}}}""")]
    [InlineData("""{"response":7}""")]
    public void Read_OtherOutput_OffersNothing(string output)
    {
        Assert.Null(ClaudeOptions.Read(output));
    }

    [Fact]
    public void AddArguments_Settings_AreFlagsOfTheCli()
    {
        List<string> arguments = [];

        ClaudeOptions.AddArguments(arguments, [new AgentSetting("model", "sonnet"), new AgentSetting("effort", string.Empty), new AgentSetting("mode", "plan"), new AgentSetting("other", "x")]);

        Assert.Equal(["--model", "sonnet", "--permission-mode", "plan"], arguments);
    }

    [Fact]
    public void Read_Commands_KeepsTheOnesOfTheUserAndUsefulOnes()
    {
        var offer = ClaudeOptions.Read(ReadRecording())!;

        Assert.Equal(["greet", "batch", "code-review", "compact"], offer.Commands.Select(static command => command.Name));
    }

    [Theory]
    [InlineData("manual", true, "manual,acceptEdits,auto,plan")]
    [InlineData("manual", false, "manual,acceptEdits,plan")]
    [InlineData("auto", true, "manual,acceptEdits,auto,plan")]
    [InlineData("auto", false, "manual,acceptEdits,plan")]
    [InlineData("dontAsk", false, "dontAsk,manual,acceptEdits,plan")]
    [InlineData("bypassPermissions", true, "")]
    public void Create_ModeOfTheUser_IsOfferedUnlessItSkipsPermissions(string own, bool hasAuto, string expected)
    {
        var options = ClaudeOptions.Create(new ClaudeOffer([new ClaudeModel("default", "Default", string.Empty, [], hasAuto)], [], own), []);

        var modes = options.Where(static option => option.Id == "mode").ToArray();
        Assert.Equal(expected, string.Join(',', modes.SelectMany(static option => option.Choices).Select(static choice => choice.Value)));
        Assert.All(modes, option => Assert.Equal(own == "auto" && !hasAuto ? "manual" : own, option.Value));
    }

    [Theory]
    [InlineData("acceptEdits")]
    [InlineData("auto")]
    public void Create_ModeWasChosen_KeepsIt(string mode)
    {
        var options = ClaudeOptions.Create(ClaudeOptions.Read(ReadRecording())!, [new AgentSetting("mode", mode)]);

        Assert.Equal(mode, options.Single(static option => option.Id == "mode").Value);
    }
}
