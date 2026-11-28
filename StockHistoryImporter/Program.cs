using ExchangeDataHandler.CoinMarketCap;
using ExchangeDataHandler.MyData;
using ExchangeDataHandler.MyData.AzureContainer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Python.Runtime;
using SixLabors.ImageSharp;
using StockHistoryImporter;
using StockHistoryImporter.Stooq;
using System;
using Trading.Domain.Models.Crypto;
using Trading.Domain.Repositories;
using TradingApp.Persistence;

// await CalculateAndSaveInstrumentsPriceHistoryFromStooqDailyData(new DateTimeOffset(2026, 6, 9, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 6, 11, 0, 0, 0, TimeSpan.Zero));
//await TestGettingPrice();
await CalculateAndSaveInstrumentsBaseInfoFromStooqData();
//await CalculateAndSaveInstrumentsPriceHistoryFromStooqHistoricalData();
//await ImportGivenDayFromStooq(DateTimeOffset.UtcNow.AddDays(-1));
//await CheckIfThereAreAnyDuplicatesInInstrumentsBaseInfo();
//await GetTop500Cryptos();

return 0;

static async Task CalculateAndSaveInstrumentsPriceHistoryFromStooqDailyData(DateTimeOffset from, DateTimeOffset? to = null)
{
    // It takes so long, to make it faster add "dbContext.ChangeTracker.AutoDetectChangesEnabled = false;" in context InstrumentsPriceHistoryDbContext and remove it after running this method.
    var services = new ServiceCollection();
    services.AddInstrumentsInfoPersistenceAndApplyMigrations();
    services.AddInstrumentsPriceHistoryPersistenceAndApplyMigrations();
    services.AddSingleton<InstrumentsInfoSaver>();
    var provider = services.BuildServiceProvider();
    var instrumentsInfoSaver = provider.GetRequiredService<InstrumentsInfoSaver>();

    using var pythonRuntimeSession = PythonRuntimeSession.Initialize(@"C:\Python311\python311.dll");

    for (var date = from; date <= (to ?? from); date = date.AddDays(1))
    {
        Console.WriteLine($"Downloading file for {date:yyyy-MM-dd}...");
        await ImportGivenDayFromStooq(date);
    }

    await instrumentsInfoSaver.SaveDailyPriceHistoryFromStooqDailyData(from, to);
}

static async Task TestGettingPrice()
{
    var services = new ServiceCollection();
    services.AddInstrumentsInfoPersistenceAndApplyMigrations();
    services.AddInstrumentsPriceHistoryPersistenceAndApplyMigrations();
    var provider = services.BuildServiceProvider();

    var instrumentsBaseInfoRepository = provider.GetRequiredService<IInstrumentsBaseInfoRepository>();
    var instrumentsPriceHistoryRepository = provider.GetRequiredService<IInstrumentsPriceHistoryRepository>();
    var instruments = await instrumentsBaseInfoRepository.GetAll("11BIT");
    var appleForGivenDay = await instrumentsPriceHistoryRepository.GetByDate(DateTimeOffset.Parse("2026-05-28"), [instruments[0].Id]);
    Console.WriteLine($"Found price {appleForGivenDay.FirstOrDefault()?.EndPrice} for {instruments[0].Name}.");
}

static async Task CalculateAndSaveInstrumentsPriceHistoryFromStooqHistoricalData()
{
    // It takes so long, to make it faster add "dbContext.ChangeTracker.AutoDetectChangesEnabled = false;" in context InstrumentsPriceHistoryDbContext and remove it after running this method.
    var services = new ServiceCollection();
    services.AddInstrumentsInfoPersistenceAndApplyMigrations();
    services.AddInstrumentsPriceHistoryPersistenceAndApplyMigrations();
    services.AddSingleton<InstrumentsInfoSaver>();
    var provider = services.BuildServiceProvider();
    var instrumentsInfoSaver = provider.GetRequiredService<InstrumentsInfoSaver>();

    await instrumentsInfoSaver.SaveDailyPriceHistoryFromStooqHistoricalData();
}

static async Task CheckIfThereAreAnyDuplicatesInInstrumentsBaseInfo()
{
    var services = new ServiceCollection();
    services.AddInstrumentsInfoPersistenceAndApplyMigrations();
    var provider = services.BuildServiceProvider();

    var instrumentsBaseInfoRepository = provider.GetRequiredService<IInstrumentsBaseInfoRepository>();
    var instruments = await instrumentsBaseInfoRepository.GetAll();
    var duplicateTickers = instruments
        .GroupBy(x => x.Ticker)
        .Where(g => g.Count() > 1)
        .Select(g => g.Key)
        .ToList();

    if (duplicateTickers.Count > 0)
    {
        Console.WriteLine($"Found duplicate tickers: {string.Join(", ", duplicateTickers)}");
    }
    else
    {
        Console.WriteLine("No duplicate tickers found.");
    }
}

static async Task CalculateAndSaveInstrumentsBaseInfoFromStooqData()
{
    var services = new ServiceCollection();
    services.AddInstrumentsInfoPersistenceAndApplyMigrations();
    services.AddInstrumentsPriceHistoryPersistenceAndApplyMigrations();
    services.AddSingleton<InstrumentsInfoSaver>();
    var provider = services.BuildServiceProvider();
    var instrumentsInfoSaver = provider.GetRequiredService<InstrumentsInfoSaver>();

    Console.WriteLine("It will add elements to the InstrumentsBaseInfo database and recalculate instruments.csv files in data, are you sure you want to continue? (y/n)");
    var confirmation = Console.ReadLine();
    if (confirmation?.ToLower() != "y")
    {
        Console.WriteLine("Operation canceled.");
        Environment.Exit(1);
    }

    await instrumentsInfoSaver.SaveInstruments();
}

static async Task ImportGivenDayFromStooq(DateTimeOffset date)
{
    // It needs this:
    //using var pythonRuntimeSession = PythonRuntimeSession.Initialize(@"C:\Python311\python311.dll");

    var directoryWithDownloadedFiles = $@"C:\Users\sxz04011\Desktop\Trade\TradingApp\DownloadedFiles\data\per day\{date:yyyy}";
    var fileName = $"{date:yyyyMMdd}_d.txt";
    await DataImporter.ImportUsingPlaywright(date, Path.Combine(directoryWithDownloadedFiles, fileName));
}

static async Task GetTop500Cryptos()
{
    var configuration = new ConfigurationBuilder()
        .SetBasePath(Directory.GetCurrentDirectory())
        .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
        .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true)
        .AddEnvironmentVariables()
        .Build();

    var dataWriter = new FileSaver(configuration);
    var cryptoList = await new CoinListImporter().Get500CoinsList();
    await dataWriter.SaveCryptoList(cryptoList.Select(x => new Crypto(x.Symbol, x.Name)), default);
    //await new AzureBlobUploader(configuration).UploadFileToGoogleDrive("Files/coinmarketcap_500coins_list.csv", "text/csv");
}

file sealed class PythonRuntimeSession : IDisposable
{
    private readonly IntPtr threadState;
    private bool disposed;

    private PythonRuntimeSession(IntPtr threadState)
    {
        this.threadState = threadState;
    }

    public static PythonRuntimeSession Initialize(string pythonDllPath)
    {
        if (!PythonEngine.IsInitialized)
        {
            Runtime.PythonDLL = pythonDllPath;
            PythonEngine.Initialize();
        }

        var threadState = PythonEngine.BeginAllowThreads();
        return new PythonRuntimeSession(threadState);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        try
        {
            PythonEngine.EndAllowThreads(threadState);
        }
        finally
        {
            if (PythonEngine.IsInitialized)
            {
                PythonEngine.Shutdown();
            }

            disposed = true;
        }
    }
}
