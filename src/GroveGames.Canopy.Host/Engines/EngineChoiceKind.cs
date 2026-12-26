namespace GroveGames.Canopy.Host.Engines;

public enum EngineChoiceKind
{
    // Repeats what led to the question, with the value as the answer.
    Answer,

    // Sends the value to the agent as a message, and opens the engine when it is done.
    AskAgent,
}
