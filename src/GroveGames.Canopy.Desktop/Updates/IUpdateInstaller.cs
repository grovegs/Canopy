namespace GroveGames.Canopy.Desktop.Updates;

internal interface IUpdateInstaller
{
    // How the name of its file ends in a release.
    string FileEnding { get; }

    // Does all that can go wrong while Canopy still runs.
    Task PrepareAsync(string file, CancellationToken cancellationToken);

    // The last thing Canopy does. The new version opens by itself.
    void Install();

    // Removes what the last update left behind.
    void CleanUp();
}
