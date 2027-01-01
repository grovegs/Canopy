namespace GroveGames.Canopy.Host.Games;

public interface IGameStream
{
    bool IsRunning { get; }

    bool HasFrame { get; }

    event Action? RunningChanged;
    event Action? FrameReady;

    bool TryTakeFrame(ref byte[] buffer, out int length);

    void SetView(int width, int height, double scale);

    void SetPaused(bool isPaused);

    void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y);
    void SendScroll(double x, double y);

    void SendKey(ushort usage, string text, bool isPressed);
    void ResetInput();
}
