using System.Reflection;

namespace NewDesk.Services;

public static class AppVersionService
{
    public const string Current = "2.4.0";
    public static string Version => Current;

    public static string DisplayVersion => $"NewDesk v{Version}";
}
