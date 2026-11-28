using Trading.Domain.Constants;

namespace TradingApp.Persistence.Constants;

public static class SqlLiteDbPaths
{
    public static string InstrumentsBaseInfoDBPath = Path.Combine(MachinePaths.MainTradingAppDirectory, "Database", "InstrumentsBaseInfo.db");

    public static string InstrumentsPriceHistoryDBPath = Path.Combine(MachinePaths.MainTradingAppDirectory, "Database", "InstrumentsPriceHistory.db");
}
