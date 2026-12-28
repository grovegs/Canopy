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

    [Theory]
    [InlineData("codex,ChatGPT,explorer", 2, "ChatGPT", true)]
    [InlineData("codex,Code,Code,explorer", 3, "Code", true)]
    [InlineData("codex,node,pwsh,WindowsTerminal,explorer", 1, "Codex in a terminal", false)]
    [InlineData("codex,explorer", 1, "Codex in the background", false)]
    public void Choose_WindowsProcesses_NamesWhatTheUserKnows(string names, int programId, string name, bool isApp)
    {
        var parts = names.Split(',');
        string?[] windows = ["ChatGPT", "Code", "WindowsTerminal", "explorer"];

        var holder = HoldingProgram.Choose([.. parts.Select(static (part, i) => (i + 1, part))], 0, "Codex", id => windows.Contains(parts[id - 1]) ? parts[id - 1] : null);

        Assert.NotNull(holder);
        Assert.Equal((1, programId, name, isApp), (holder.ProcessId, holder.ProgramId, holder.Name, holder.IsApp));
    }

    private static async Task<Process> HoldAsync(string path)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", $"$f = [IO.File]::Open('{path}', 'Open', 'ReadWrite', 'ReadWrite, Delete'); 'open'; [Console]::In.ReadLine()"])
            : new ProcessStartInfo("/bin/sh", ["-c", $"exec 3< '{path}'; echo open; read -r line"]);
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        var process = Process.Start(startInfo)!;
        Assert.Equal("open", await process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken));
        return process;
    }

    [Fact]
    public async Task FindByFileAsync_FileNobodyHolds_IsNull()
    {
        var path = Path.GetTempFileName();

        var holder = await HoldingProgram.FindByFileAsync(path, 0, "Codex", TestContext.Current.CancellationToken);

        File.Delete(path);
        Assert.Null(holder);
    }

    [Fact]
    public async Task FindByFileAsync_HeldFile_FindsTheProcessUnlessItIsItsOwn()
    {
        var path = Path.GetTempFileName();
        using var process = await HoldAsync(path);

        var holder = await HoldingProgram.FindByFileAsync(path, 0, "Codex", TestContext.Current.CancellationToken);
        var own = await HoldingProgram.FindByFileAsync(path, Environment.ProcessId, "Codex", TestContext.Current.CancellationToken);

        process.Kill();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        File.Delete(path);
        Assert.Equal(process.Id, holder?.ProcessId);
        Assert.Null(own);
    }

    [Fact]
    public async Task CloseAsync_ProcessWithoutAWindow_EndsIt()
    {
        var path = Path.GetTempFileName();
        using var process = await HoldAsync(path);

        var isClosed = await new HoldingProgram(process.Id, process.Id, "Codex in the background", false).CloseAsync(TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.True(isClosed);
        Assert.True(process.HasExited);
        File.Delete(path);
    }

    [Fact]
    public async Task CloseAsync_WindowsApp_ClosesItsWindow()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows needs it.");
        using var process = Process.Start("charmap.exe");
        process.WaitForInputIdle();

        var program = new HoldingProgram(process.Id, process.Id, "Character Map", true);

        Assert.True(await program.CloseAsync(TimeProvider.System, TestContext.Current.CancellationToken));
    }
}
