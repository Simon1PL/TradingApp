namespace Trading.Domain.Constants;

public static class MachinePaths
{
    public static string MainTradingAppDirectory { get; } = FindDatabaseDirectory();

    private static string FindDatabaseDirectory()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TradingApp.sln")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException($"Could not find TradingApp.sln above '{AppContext.BaseDirectory}'.");
    }
}
