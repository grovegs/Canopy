using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Tests.Processes;

public sealed class HoldingProgramTests
{
    private const string Processes = """
            1     0 ??       /sbin/launchd
          100     1 ??       /Applications/ChatGPT.app/Contents/MacOS/ChatGPT
          101   100 ??       /Applications/ChatGPT.app/Contents/Resources/codex
          200     1 ??       /Applications/Visual Studio Code.app/Contents/MacOS/Electron
          201   200 ??       /Applications/Visual Studio Code.app/Contents/Frameworks/Code Helper (Plugin).app/Contents/MacOS/Code Helper (Plugin)
          202   201 ??       /Users/me/.vscode/extensions/openai/bin/codex
          300     1 ??       /System/Applications/Utilities/Terminal.app/Contents/MacOS/Terminal
          301   300 ttys001  -zsh
          302   301 ttys001  codex
          400     1 ??       /Applications/Canopy.app/Contents/MacOS/Canopy
          401   400 ??       /Users/me/.local/bin/codex
          500     1 ??       /Users/me/.local/bin/codex
          600     1 ??       /Applications/ChatGPT.app/Contents/Resources/codex
        """;

    [Theory]
    [InlineData(101, 100, "ChatGPT", true)]
    [InlineData(202, 200, "Visual Studio Code", true)]
    [InlineData(302, 302, "Codex in a terminal", false)]
    [InlineData(500, 500, "Codex in the background", false)]
    [InlineData(600, 600, "ChatGPT", false)]
    public void Read_ProcessOfAProgram_NamesWhatTheUserKnows(int processId, int programId, string name, bool isApp)
    {
        var holder = HoldingProgram.Read(Processes, processId, 400, "Codex");

        Assert.NotNull(holder);
        Assert.Equal((processId, programId, name, isApp), (holder.ProcessId, holder.ProgramId, holder.Name, holder.IsApp));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(999)]
    public void Read_OwnOrUnknownProcess_IsNull(int processId)
    {
        Assert.Null(HoldingProgram.Read(Processes, processId, 400, "Codex"));
    }

    [Fact]
    public void Read_AnotherCanopy_IsNamed()
    {
        Assert.Equal("Canopy", HoldingProgram.Read(Processes, 401, 7, "Codex")?.Name);
    }

    [Fact]
    public async Task FindByFileAsync_FileNobodyHolds_IsNull()
    {
        var path = Path.GetTempFileName();

        var holder = await HoldingProgram.FindByFileAsync(path, "Codex", TestContext.Current.CancellationToken);

        File.Delete(path);
        Assert.Null(holder);
    }

    [Fact]
    public async Task FindByFileAsync_FileOfItsOwnChild_IsNull()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no lsof.");
        var path = Path.GetTempFileName();
        using var process = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", $"exec 3< '{path}'; echo open; read -r line"]) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        await process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken);

        var holder = await HoldingProgram.FindByFileAsync(path, "Codex", TestContext.Current.CancellationToken);

        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        File.Delete(path);
        Assert.Null(holder);
    }
}
