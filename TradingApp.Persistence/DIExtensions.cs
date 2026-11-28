using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trading.Domain.Repositories;
using TradingApp.Persistence.Constants;
using TradingApp.Persistence.Data;
using TradingApp.Persistence.Repositories;

namespace TradingApp.Persistence;

public static class DIExtensions
{
    public static IServiceCollection AddInstrumentsInfoPersistenceAndApplyMigrations(
        this IServiceCollection services)
    {
        services.AddDbContext<InstrumentsBaseInfoDbContext>(
            options => options.UseSqlite(
                $"Data Source={SqlLiteDbPaths.InstrumentsBaseInfoDBPath}"));

        services.AddDbContext<InstrumentsPriceHistoryDbContext>(
            options => options.UseSqlite(
                $"Data Source={SqlLiteDbPaths.InstrumentsPriceHistoryDBPath}"));

        services.AddScoped<IInstrumentsBaseInfoRepository, InstrumentsBaseInfoRepository>();

        var options = new DbContextOptionsBuilder<InstrumentsBaseInfoDbContext>()
            .UseSqlite($"Data Source={SqlLiteDbPaths.InstrumentsBaseInfoDBPath}")
            .Options;

        using var instrumentsBaseInfoDb = new InstrumentsBaseInfoDbContext(options);
        //instrumentsBaseInfoDb.Database.EnsureCreated();
        instrumentsBaseInfoDb.Database.Migrate();

        return services;
    }

    public static IServiceCollection AddInstrumentsPriceHistoryPersistenceAndApplyMigrations(
        this IServiceCollection services)
    {
        services.AddDbContext<InstrumentsPriceHistoryDbContext>(
            options => options.UseSqlite(
                $"Data Source={SqlLiteDbPaths.InstrumentsPriceHistoryDBPath}"));

        services.AddScoped<IInstrumentsPriceHistoryRepository, InstrumentsPriceHistoryRepository>();

        var options = new DbContextOptionsBuilder<InstrumentsPriceHistoryDbContext>()
            .UseSqlite($"Data Source={SqlLiteDbPaths.InstrumentsPriceHistoryDBPath}")
            .Options;

        using var instrumentsPriceHistoryDb = new InstrumentsPriceHistoryDbContext(options);
        //instrumentsPriceHistoryDb.Database.EnsureCreated();
        instrumentsPriceHistoryDb.Database.Migrate();

        return services;
    }
}
