namespace GroveGames.Canopy.Desktop.Updates;

internal interface IUpdateInstaller
{
    string FileEnding { get; }

    Task PrepareAsync(string file, CancellationToken cancellationToken);

    void Install();

    void CleanUp();
}
