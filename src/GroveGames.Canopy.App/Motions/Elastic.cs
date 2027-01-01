namespace GroveGames.Canopy.App.Motions;

internal static class Elastic
{
    private const double Resistance = 0.55;
    private const double Throw = 0.15;

    public static double Stretch(double pull, double size)
    {
        return Math.CopySign(size * (1 - (1 / ((Math.Abs(pull) * Resistance / size) + 1))), pull);
    }

    public static double Unstretch(double shift, double size)
    {
        var stretched = Math.Min(Math.Abs(shift), size * 0.9);
        return Math.CopySign(size * stretched / (size - stretched) / Resistance, shift);
    }

    public static double Settle(double distance, double speed, double stiffness, double seconds)
    {
        return (distance + ((speed + (stiffness * distance)) * seconds)) * Math.Exp(-stiffness * seconds);
    }

    public static bool IsThrownPastHalf(double distance, double speed, double length)
    {
        return distance + (speed * Throw) > length / 2;
    }
}
