using System.Text;
using Trading.Domain.Constants;
using Trading.Domain.Enums;
using Trading.Domain.Models.Instruments;
using Trading.Domain.Repositories;
using TradingApp.Persistence.LogFiles;

namespace StockHistoryImporter.Stooq;

internal class InstrumentsInfoSaver
{
    private static readonly string PriceHistoryDirectory = Path.Combine(MachinePaths.MainTradingAppDirectory, "DownloadedFiles", "PriceHistory");
    private static readonly string DailyHistoricalDataDirectory = Path.Combine(PriceHistoryDirectory, "PerInstrument");
    private static readonly string DailyCurrentDataDirectory = Path.Combine(PriceHistoryDirectory, "PerDay");
    private static readonly string SkippedTickersFile = Path.Combine(PriceHistoryDirectory, "skipped_tickers.csv");
    private const string OutputFileName = "instruments.csv";

    private readonly IInstrumentsBaseInfoRepository InstrumentsBaseInfoRepository;
    private readonly IInstrumentsPriceHistoryRepository InstrumentsPriceHistoryRepository;

    public InstrumentsInfoSaver(IInstrumentsBaseInfoRepository instrumentsBaseInfoRepository, IInstrumentsPriceHistoryRepository instrumentsPriceHistoryRepository)
    {
        InstrumentsBaseInfoRepository = instrumentsBaseInfoRepository;
        InstrumentsPriceHistoryRepository = instrumentsPriceHistoryRepository;
    }

    public async Task SaveDailyPriceHistoryFromStooqDailyData(DateTimeOffset dateFrom, DateTimeOffset? dateTo = null, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(DailyCurrentDataDirectory))
            throw new DirectoryNotFoundException($"Directory '{DailyCurrentDataDirectory}' was not found.");

        //if (!File.Exists(SkippedTickersFile))
        //{
        //    using var _ = File.Create(SkippedTickersFile);
        //}
        var skippedTickers = await File.ReadAllLinesAsync(SkippedTickersFile, cancellationToken);
        var dateToDate = (dateTo ?? dateFrom).Date;
        while (dateFrom.Date <= dateToDate)
        {
            var year = dateFrom.Year;
            var month = dateFrom.Month.ToString("D2");
            var day = dateFrom.Day.ToString("D2");
            var existingPriceHistoryListFromDB = await InstrumentsPriceHistoryRepository.GetByDate(dateFrom, null, cancellationToken);
            var file = Directory.EnumerateFiles(DailyCurrentDataDirectory, $"{year}{month}{day}_d.txt", SearchOption.AllDirectories).FirstOrDefault();
            if (file != null)
            {
                var lines = await File.ReadAllLinesAsync(file);
                var priceHistoryList = new List<PriceHistory>();
                var updatedList = new List<PriceHistory>();
                foreach (var line in lines.Skip(1))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var lineParts = line.Split(',', StringSplitOptions.TrimEntries);
                    try
                    {
                        var ticker = lineParts[0];
                        var instrumentInfo = await InstrumentsBaseInfoRepository.GetByTicker(ticker);
                        if (instrumentInfo == null)
                        {
                            if (ticker.StartsWith("OW20") ||
                                ticker.StartsWith("OW40") ||
                                ticker.StartsWith("INT") ||
                                ticker.StartsWith("RCT") ||
                                ticker.StartsWith("RCF") ||
                                ticker.StartsWith("BNPP") ||
                                ticker.StartsWith("SGO") ||
                                ticker.StartsWith("RBI"))
                            {
                                continue;
                            }

                            if (ticker.Split('.').Length == 2 &&
                                ticker.Split('.')[0].All(char.IsDigit) &&
                                ticker.Split('.')[1].Equals("JP", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (ticker.Split('.').Length == 2 &&
                                ticker.Split('.')[0].All(char.IsDigit) &&
                                ticker.Split('.')[1].Equals("HK", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (ticker.StartsWith('0') &&
                                ticker.EndsWith(".UK"))
                            {
                                continue;
                            }

                            if (!skippedTickers.Contains(ticker.ToUpper()))
                            {
                                File.AppendAllText(SkippedTickersFile, ticker.ToUpper() + Environment.NewLine, Encoding.UTF8);
                                var color = ConsoleColor.Magenta;
                                if (!ticker.Contains('.') || ticker.EndsWith(".PL") || ticker.EndsWith(".US"))
                                {
                                    color = ConsoleColor.Red;
                                }

                                LogToFileAndConsole.Log($"Instrument with ticker '{ticker}' from file '{file}' was not found in database, skipping it.", color);
                            }
                            
                            continue;
                        }

                        var date = new DateTimeOffset(int.Parse(lineParts[2][0..4]), int.Parse(lineParts[2][4..6]), int.Parse(lineParts[2][6..8]), 0, 0, 0, TimeSpan.Zero);
                        if (date.Date != dateFrom.Date)
                        {
                            //LogToFileAndConsole.Log($"Date parsed from line '{line}' in file '{file}' does not match date from file name, skipping it.", ConsoleColor.Magenta);
                            continue;
                        }

                        if (priceHistoryList.Any(x => x.InstrumentId == instrumentInfo.Id) || updatedList.Any(x => x.InstrumentId == instrumentInfo.Id))
                        {
                            LogToFileAndConsole.Log($"Price history for ticker '{ticker}' and date {dateFrom:yyyy-MM-dd} has more than one entry in file, skipping duplicate.", ConsoleColor.Yellow);
                            continue;
                        }

                        var newPriceHistory = new PriceHistory(
                            instrumentInfo!.Id,
                            ticker,
                            long.Parse(lineParts[7].Split('.')[0]),
                            date,
                            double.Parse(lineParts[5]),
                            double.Parse(lineParts[6]),
                            double.Parse(lineParts[4]),
                            double.Parse(lineParts[8])
                        );

                        var existingPriceHistory = existingPriceHistoryListFromDB.FirstOrDefault(x => x.InstrumentId == instrumentInfo.Id);
                        if (existingPriceHistory == null)
                        {
                            priceHistoryList.Add(newPriceHistory);
                            continue;
                        }

                        await InstrumentsPriceHistoryRepository.Update(newPriceHistory, saveChanges: false, cancellationToken);
                        updatedList.Add(newPriceHistory);
                        //LogToFileAndConsole.Log($"Price history for ticker '{ticker}' and date {dateFrom:yyyy-MM-dd} already exists in database, skipping it.", ConsoleColor.Yellow);
                        continue;
                    }
                    catch (Exception ex)
                    {
                        LogToFileAndConsole.Log($"Error parsing line '{line}' in file '{file}': {ex.Message}", ConsoleColor.Red);
                    }
                }

                await InstrumentsPriceHistoryRepository.AddMany(priceHistoryList, cancellationToken);
                LogToFileAndConsole.Log($"Data for date {dateFrom:yyyy-MM-dd} uploaded.", ConsoleColor.Green);
            }
            else
            {
                LogToFileAndConsole.Log($"File for date {dateFrom:yyyy-MM-dd} was not found in '{DailyCurrentDataDirectory}'.", ConsoleColor.Magenta);
            }

            dateFrom = dateFrom.AddDays(1);
        }
    }

    public async Task SaveDailyPriceHistoryFromStooqHistoricalData()
    {
        if (!Directory.Exists(DailyHistoricalDataDirectory))
            throw new DirectoryNotFoundException($"Directory '{DailyHistoricalDataDirectory}' was not found.");

        foreach (var countryDirectory in Directory.EnumerateDirectories(DailyHistoricalDataDirectory))
        {
            foreach (var typeDirectory in Directory.EnumerateDirectories(countryDirectory))
            {
                var rawType = Path.GetFileName(typeDirectory);
                var (exchange, type) = ParseExchangeAndType(rawType);
                if (!TryParseInstrumentType(type, out var typeEnum))
                {
                    LogToFileAndConsole.Log($"Unknown instrument type '{type}' in directory '{typeDirectory}'.", ConsoleColor.Magenta);
                    continue;
                }

                if (!TryParseExchange(exchange, out var exchangeEnum))
                {
                    LogToFileAndConsole.Log($"Unknown exchange '{exchange}' in directory '{typeDirectory}'.", ConsoleColor.Magenta);
                    continue;
                }

                foreach (var txtFile in Directory.EnumerateFiles(typeDirectory, "*.txt", SearchOption.AllDirectories))
                {
                    var fileInfo = new FileInfo(txtFile);
                    if (fileInfo.Length == 0)
                    {
                        continue;
                    }

                    var ticker = Path.GetFileNameWithoutExtension(txtFile);
                    var instrumentInfo = await InstrumentsBaseInfoRepository.GetByTicker(ticker);
                    if (instrumentInfo == null)
                    {
                        LogToFileAndConsole.Log($"Instrument with ticker '{ticker}' from file '{txtFile}' was not found in database, skipping it.", ConsoleColor.Magenta);
                        continue;
                    }

                    using var file = File.OpenRead(txtFile);
                    using var reader = new StreamReader(file);
                    var firstLine = await reader.ReadLineAsync();
                    var priceHistoryList = new List<PriceHistory>();
                    while (!reader.EndOfStream)
                    {
                        var line = await reader.ReadLineAsync();
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        var lineParts = line.Split(',', StringSplitOptions.TrimEntries);
                        try
                        {
                            var year = int.Parse(lineParts[2][0..4]);
                            var month = int.Parse(lineParts[2][4..6]);
                            var day = int.Parse(lineParts[2][6..8]);
                            priceHistoryList.Add(new PriceHistory(
                                instrumentInfo.Id,
                                ticker,
                                long.Parse(lineParts[8].Split('.')[0]),
                                new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero),
                                double.Parse(lineParts[5]),
                                double.Parse(lineParts[6]),
                                double.Parse(lineParts[4]),
                                double.Parse(lineParts[7])
                            ));
                        }
                        catch (Exception ex)
                        {
                            LogToFileAndConsole.Log($"Error parsing line '{line}' in file '{txtFile}': {ex.Message}", ConsoleColor.Red);
                        }
                    }

                    await InstrumentsPriceHistoryRepository.AddMany(priceHistoryList);
                    LogToFileAndConsole.Log($"Saved price history for ticker '{ticker}' from '{txtFile}' to database.", ConsoleColor.Green);
                }
            }
        }
    }

    /// <summary>
    /// It reads the data from downloaded from stooq + data from stooq 'Preferred folders structure' saved in files with names 'ticker-name.csv'.
    /// Then creates new file 'instruments.csv' in each folder with 'ticker-name.csv' file with the following content:
    /// Id,Ticker,Name,Country,Exchange,Type,Path for each correct instrument.
    /// It saves the data from all files also to InstrumentsBaseInfoRepository (database).
    /// Additionally, it logs all the issues with files and data to console and log file.
    /// </summary>
    public async Task SaveInstruments(string? dailyDataDirectory = null, string? outputFilePath = null)
    {
        dailyDataDirectory ??= DailyHistoricalDataDirectory;
        if (!Directory.Exists(dailyDataDirectory))
            throw new DirectoryNotFoundException($"Directory '{dailyDataDirectory}' was not found.");
        
        foreach (var countryDirectory in Directory.EnumerateDirectories(dailyDataDirectory))
        {
            var country = Path.GetFileName(countryDirectory);
            if (!TryParseCountry(country, out var countryEnum))
            {
                LogToFileAndConsole.Log($"Unknown country '{country}' in file '{countryDirectory}'.", ConsoleColor.Magenta);
                continue;
            }

            foreach (var typeDirectory in Directory.EnumerateDirectories(countryDirectory))
            {
                var outputPath = outputFilePath ?? Path.Combine(typeDirectory, OutputFileName);
                var rows = new List<string>
                {
                    "Id,Ticker,Name,Country,Exchange,Type,Path"
                };

                var tickerNameFilePath = Path.Combine(typeDirectory, "ticker-name.csv");
                if (!File.Exists(tickerNameFilePath))
                {
                    LogToFileAndConsole.Log($"File '{tickerNameFilePath}' was not found, skipping.");
                    continue;
                }

                var rawType = Path.GetFileName(typeDirectory);
                var (exchange, type) = ParseExchangeAndType(rawType);
                if (!TryParseInstrumentType(type, out var typeEnum))
                {
                    LogToFileAndConsole.Log($"Unknown instrument type '{type}' in directory '{typeDirectory}'.", ConsoleColor.Magenta);
                    continue;
                }

                if (!TryParseExchange(exchange, out var exchangeEnum))
                {
                    LogToFileAndConsole.Log($"Unknown exchange '{exchange}' in directory '{typeDirectory}'.", ConsoleColor.Magenta);
                    continue;
                }

                var lines = await File.ReadAllLinesAsync(tickerNameFilePath);
                foreach (var line in lines.Skip(1))
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    var parts = line.Split([' ', '\t', ','], 2, StringSplitOptions.TrimEntries);
                    var ticker = parts.Length > 0 ? parts[0] : string.Empty;
                    var name = parts.Length > 1 ? parts[1] : string.Empty;
                    if (string.IsNullOrWhiteSpace(ticker) || string.IsNullOrWhiteSpace(name))
                    {
                        LogToFileAndConsole.Log($"Invalid line '{line}' in file '{tickerNameFilePath}'.", ConsoleColor.Magenta);
                        continue;
                    }

                    var directoriesWithDataFiles = new List<string>
                    {
                        typeDirectory,
                    };

                    var x = 1;
                    while (Directory.Exists(Path.Combine(typeDirectory, x.ToString())))
                    {
                        directoriesWithDataFiles.Add(Path.Combine(directoriesWithDataFiles.Last(), x.ToString()));
                        x++;
                    }

                    var matchingHistoricalFiles = Directory
                        .EnumerateFiles(typeDirectory, $"{ticker}.txt", SearchOption.AllDirectories)
                        .ToList();

                    if (matchingHistoricalFiles.Count == 0)
                    {
                        LogToFileAndConsole.Log($"File with historical data for ticker '{ticker}' was not found in '{typeDirectory}'.", ConsoleColor.Magenta);
                        continue;
                    }
                    else if (matchingHistoricalFiles.Any(file => new FileInfo(file).Length == 0))
                    {
                        //LogToFileAndConsole.Log($"File with historical data for ticker '{ticker}' exists but has 0B size in '{typeDirectory}', skipping it.", ConsoleColor.Yellow);
                        continue;
                    }

                    var id = Guid.NewGuid();
                    var path = tickerNameFilePath.Replace(dailyDataDirectory, string.Empty).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    rows.Add(ToCsvLine(id.ToString(), ticker, name, country, exchange, type, path));
                    await InstrumentsBaseInfoRepository.Add(new InstrumentBaseInfo(id, ticker, name, countryEnum, exchangeEnum, typeEnum, path));
                }

                await File.WriteAllLinesAsync(outputPath, rows, Encoding.UTF8);
                LogToFileAndConsole.Log($"Saved instruments info '{outputPath}'.", ConsoleColor.Green);
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Logs saved to file: {LogToFileAndConsole.GetLogFilePath()}");
    }

    private static (string Exchange, string Type) ParseExchangeAndType(string rawType)
    {
        if (rawType.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length == 1)
            return (string.Empty, rawType);

        if (rawType.StartsWith("funds", StringComparison.OrdinalIgnoreCase))
            return (string.Empty, rawType);

        var split = rawType.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (split.Length == 0)
            return (string.Empty, string.Empty);

        if (split.Length == 1)
            return (split[0], string.Empty);

        return (split[0], split[1]);
    }

    private static string ToCsvLine(params string[] values)
        => string.Join(',', values.Select(EscapeCsv));

    private static string EscapeCsv(string value)
    {
        if (value.Contains('"'))
            value = value.Replace("\"", "\"\"");

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value}\"";

        return value;
    }

    private static bool TryParseInstrumentType(string? value, out InstrumentType instrumentType)
    {
        instrumentType = value?.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant() switch
        {
            "STOCK" or "STOCKS" => InstrumentType.Stock,
            "CRYPTO" or "CRYPTOCURRENCY" or "CRYPTOCURRENCIES" => InstrumentType.Crypto,
            "FOREX" or "FEATURES" => InstrumentType.Forex,
            "COMMODITY" => InstrumentType.Commodity,
            "INDEX" or "INDICES" or "STOCKSINDICES" or "INDICESINDICATORS" => InstrumentType.Index,
            "BOND" or "BONDS" => InstrumentType.Bond,
            "ETF" or "ETFS" => InstrumentType.ETF,
            "CURRENCY" or "CURRENCIES" => InstrumentType.Currency,
            _ => InstrumentType.None
        };

        return instrumentType != InstrumentType.None;
    }

    private static bool TryParseCountry(string? value, out Country country)
    {
        country = value?.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant() switch
        {
            "POLAND" or "PL" => Country.Poland,
            "USA" or "US" or "UNITEDSTATES" => Country.USA,
            "GERMANY" or "DE" => Country.Germany,
            "FRANCE" or "FR" => Country.France,
            "UK" or "UNITEDKINGDOM" => Country.UK,
            "JAPAN" or "JP" => Country.Japan,
            "CHINA" or "CN" => Country.China,
            "CANADA" or "CA" => Country.Canada,
            "AUSTRALIA" or "AU" => Country.Australia,
            "SWITZERLAND" or "CH" => Country.Switzerland,
            "NETHERLANDS" or "NL" => Country.Netherlands,
            "SWEDEN" or "SE" => Country.Sweden,
            "NORWAY" or "NO" => Country.Norway,
            "FINLAND" or "FI" => Country.Finland,
            "DENMARK" or "DK" => Country.Denmark,
            "SPAIN" or "ES" => Country.Spain,
            "ITALY" or "IT" => Country.Italy,
            "BRAZIL" or "BR" => Country.Brazil,
            "INDIA" or "IN" => Country.India,
            "RUSSIA" or "RU" => Country.Russia,
            "WORLD" => Country.World,
            _ => Country.None
        };

        return country != Country.None;
    }

    private static bool TryParseExchange(string? value, out Exchange exchange)
    {
        exchange = value?.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant() switch
        {
            "NYSE" => Exchange.NYSE,
            "NASDAQ" => Exchange.NASDAQ,
            "NEWCONNECT" or "NC" => Exchange.NewConnect,
            "WARSAWSTOCKEXCHANGE" or "WSE" or "GPW" => Exchange.WarsawStockExchange,
            "NYSEMKT" or "AMEX" => Exchange.NYSEMKT,
            _ => Exchange.None
        };

        return string.IsNullOrEmpty(value) || exchange != Exchange.None;
    }
}
