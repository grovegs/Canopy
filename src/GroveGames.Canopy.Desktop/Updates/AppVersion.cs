using System.Reflection;

namespace GroveGames.Canopy.Desktop.Updates;

internal readonly struct AppVersion
{
    private const string DevelopmentSuffix = "-dev";

    private readonly Version? _number;
    private readonly bool _isDevelopment;

    public bool IsDevelopment => _isDevelopment;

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

    public static string Describe()
    {
        var version = FindOfThisApp();
        return version.IsLocal ? "Local build" : $"Version {version}";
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
