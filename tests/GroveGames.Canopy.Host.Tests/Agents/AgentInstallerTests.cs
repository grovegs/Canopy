using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.Host.Tests.Agents;

public sealed class AgentInstallerTests
{
    [Fact]
    public async Task RunAsync_CommandSucceeds_IsInstalled()
    {
        var result = await AgentInstaller.RunAsync("echo ok", TestContext.Current.CancellationToken);

        Assert.Equal(AgentInstallResult.Installed, result);
    }

    [Fact]
    public async Task RunAsync_CommandFails_Fails()
    {
        var result = await AgentInstaller.RunAsync(OperatingSystem.IsWindows() ? "cmd /c exit 3" : "exit 3", TestContext.Current.CancellationToken);

        Assert.Equal(AgentInstallResult.Failed, result);
    }

    [Fact]
    public async Task RunAsync_DownloadFails_Fails()
    {
        var command = OperatingSystem.IsWindows() ? "irm http://127.0.0.1:1/install.ps1 | iex" : "curl -fsSL http://127.0.0.1:1/install.sh | bash";

        var result = await AgentInstaller.RunAsync(command, TestContext.Current.CancellationToken);

        Assert.Equal(AgentInstallResult.Failed, result);
    }
}
