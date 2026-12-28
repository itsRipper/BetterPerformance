using System.Globalization;

namespace BetterPerformance.Game;

internal static class Reports
{
    public static string Write(string kind, string text)
    {
        var folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "BetterPerformance");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{kind}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.txt");
        File.WriteAllText(path, text);
        return path;
    }
}
