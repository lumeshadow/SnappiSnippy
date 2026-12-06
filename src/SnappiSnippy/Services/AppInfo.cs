using System.Reflection;

namespace SnappiSnippy.Services;

public static class AppInfo
{
    public const string Name = "SnappiSnippy";

    /// <summary>
    /// The version from the project file (&lt;Version&gt; in SnappiSnippy.csproj), e.g. "1.0.0".
    /// That is the only place the version number is set.
    /// </summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var info = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        // The SDK appends "+<commit hash>" to the informational version; keep just the number.
        return string.IsNullOrWhiteSpace(info) ? "0.0.0" : info.Split('+')[0];
    }
}
