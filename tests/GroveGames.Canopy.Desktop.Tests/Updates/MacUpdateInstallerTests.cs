using System.Diagnostics;
using GroveGames.Canopy.Desktop.Updates;

namespace GroveGames.Canopy.Desktop.Tests.Updates;

public sealed class MacUpdateInstallerTests
{
    private static void Run(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardError = true })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static string CreateApp(string directory, string content)
    {
        var app = Path.Combine(directory, "Test.app");
        Directory.CreateDirectory(Path.Combine(app, "Contents", "MacOS"));
        File.Copy("/usr/bin/true", Path.Combine(app, "Contents", "MacOS", "Test"));
        File.WriteAllText(Path.Combine(app, "Contents", "Info.plist"), $"<plist version=\"1.0\"><dict><key>CFBundleExecutable</key><string>Test</string><key>CFBundleIdentifier</key><string>test.{content}</string></dict></plist>");
        Run("/usr/bin/codesign", "--force", "-s", "-", app);
        return app;
    }

    [Theory]
    [InlineData("/Applications/Canopy Dev.app/Contents/MacOS/Canopy", "/Applications/Canopy Dev.app")]
    [InlineData("/work/bin/Debug/Canopy", null)]
    [InlineData(null, null)]
    public void FindBundle_Program_IsTheAppAroundIt(string? program, string? bundle)
    {
        Assert.Equal(bundle, MacUpdateInstaller.FindBundle(program));
    }

    [Fact]
    public async Task PrepareAsync_AppOfSomebodyElse_IsRefusedAndNothingChanges()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS has these apps.");
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        var installed = CreateApp(Directory.CreateDirectory(Path.Combine(root, "installed")).FullName, "ours");
        var image = Path.Combine(root, "new.dmg");
        Run("/usr/bin/hdiutil", "makehybrid", "-quiet", "-hfs", "-o", image, Path.GetDirectoryName(CreateApp(Directory.CreateDirectory(Path.Combine(root, "image")).FullName, "theirs"))!);
        var installer = new MacUpdateInstaller(installed);

        await Assert.ThrowsAsync<InvalidDataException>(() => installer.PrepareAsync(image, TestContext.Current.CancellationToken));

        Assert.Equal([installed], Directory.GetFileSystemEntries(Path.GetDirectoryName(installed)!));
        Directory.Delete(root, recursive: true);
    }
}
