namespace GroveGames.Canopy.Host.Games;

// A running game whose picture comes as JPEGs, or as a RawPicture when it was video on the way here. Events come from any thread.
public interface IGameStream
{
    bool IsRunning { get; }

    // Only the newest frame waits to be taken.
    bool HasFrame { get; }

    event Action? RunningChanged;
    event Action? FrameReady;

    // Trades the caller's buffer for the one with the newest frame, so nothing is copied.
    bool TryTakeFrame(ref byte[] buffer, out int length);

    // The size in points, and the pixels in one of them.
    void SetView(int width, int height, double scale);

    // The game goes on, but sends no frames.
    void SetPaused(bool isPaused);

    // Positions are 0 to 1 from the top left of the picture.
    void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y);
    void SendScroll(double x, double y);

    // A key is a USB HID keyboard usage. The text is what it types with the user's layout.
    void SendKey(ushort usage, string text, bool isPressed);
    void ResetInput();
}
