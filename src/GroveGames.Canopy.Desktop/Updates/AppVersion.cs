using System.Reflection;

namespace GroveGames.Canopy.Desktop.Updates;

// Such as 1.2.3 for Canopy and 1.2.3-dev for Canopy Dev.
internal readonly struct AppVersion
{
    private const string DevelopmentSuffix = "-dev";

    private readonly Version? _number;
    private readonly bool _isDevelopment;

    public bool IsDevelopment => _isDevelopment;

    // Only the release gives a version. What somebody builds has none, and is not replaced by ours.
    public bool IsLocal => _number is null or { Major: 0, Minor: 0, Build: 0 };

    public AppVersion(Version number, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(number);

        _number = number;
        _isDevelopment = isDevelopment;
    }

    public static AppVersion FindOfThisApp()
    {
        var text = typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        return TryParse(text.Split('+')[0], out var version) ? version : default;
    }

    public static bool TryParse(string text, out AppVersion version)
    {
        ArgumentNullException.ThrowIfNull(text);

        var isDevelopment = text.EndsWith(DevelopmentSuffix, StringComparison.Ordinal);
        var isVersion = Version.TryParse(isDevelopment ? text[..^DevelopmentSuffix.Length] : text, out var number) && number.Build >= 0 && number.Revision < 0;
        version = isVersion ? new AppVersion(number!, isDevelopment) : default;
        return isVersion;
    }

    public bool IsNewerThan(AppVersion other)
    {
        return _number is not null && _number > other._number;
    }

    public override string ToString()
    {
        return _number + (_isDevelopment ? DevelopmentSuffix : string.Empty);
    }
}
