using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

internal static class AgentModes
{
    public const string AskFirst = "Ask first";
    public const string AcceptEdits = "Accept edits";
    public const string Auto = "Auto";
    public const string PlanFirst = "Plan first";
    public const string Own = "Your settings";

    private static readonly ImmutableArray<string> s_order = [Own, AskFirst, AcceptEdits, Auto, PlanFirst];

    public static AgentChoice Create(string value, string name)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new AgentChoice(value, name, Describe(name));
    }

    public static ImmutableArray<AgentChoice> Arrange(ImmutableArray<AgentChoice> offered, ImmutableArray<AgentChoice> known)
    {
        return [.. offered.Select(choice => Name(choice, known)).OrderBy(static choice => s_order.IndexOf(choice.Name) is >= 0 and var index ? index : s_order.Length)];
    }

    private static AgentChoice Name(AgentChoice choice, ImmutableArray<AgentChoice> known)
    {
        foreach (var mode in known)
        {
            if (mode.Value == choice.Value)
            {
                return new AgentChoice(choice.Value, mode.Name, choice.Description.Length > 0 ? choice.Description : mode.Description);
            }
        }

        return choice;
    }

    private static string Describe(string name)
    {
        return name switch
        {
            AskFirst => "Asks before it changes a file or runs a command",
            AcceptEdits => "Changes files of the project without asking, and asks before most commands",
            Auto => "Asks only when its own check finds something risky",
            PlanFirst => "Changes nothing until you have agreed to a plan",
            _ => "Works as you have set it up outside Canopy",
        };
    }
}
