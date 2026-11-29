namespace TradingApp.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using Trading.Domain.Models.Instruments;
using Trading.Domain.Repositories;
using TradingApp.Persistence.Data;
using TradingApp.Persistence.Entities.Instruments;

public class InstrumentsBaseInfoRepository : IInstrumentsBaseInfoRepository
{
    private readonly InstrumentsBaseInfoDbContext InstrumentsBaseInfoDb;

    public InstrumentsBaseInfoRepository(InstrumentsBaseInfoDbContext instrumentsBaseInfoDb)
    {
        InstrumentsBaseInfoDb = instrumentsBaseInfoDb;
    }

    public Task Add(InstrumentBaseInfo instrumentBaseInfo)
    {
        InstrumentsBaseInfoDb.InstrumentsBaseInfo.Add(instrumentBaseInfo.ToEntity());
        return InstrumentsBaseInfoDb.SaveChangesAsync();
    }

    public async Task<Guid> AddOrUpdate(InstrumentBaseInfo instrument)
    {
        await InstrumentsBaseInfoDb.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "InstrumentsBaseInfo" ("Id", "Ticker", "Name", "Country", "Exchange", "Type", "InstrumentPriceHistoryPath")
            VALUES ({instrument.Id}, {instrument.Ticker}, {instrument.Name}, {instrument.Country.ToString()},
                    {instrument.Exchange.ToString()}, {instrument.Type.ToString()}, {instrument.InstrumentPriceHistoryPath})
            ON CONFLICT ("Ticker") DO UPDATE SET
                "Name" = excluded."Name",
                "Country" = excluded."Country",
                "Exchange" = excluded."Exchange",
                "Type" = excluded."Type",
                "InstrumentPriceHistoryPath" = excluded."InstrumentPriceHistoryPath";
            """);

        return await InstrumentsBaseInfoDb.InstrumentsBaseInfo
            .Where(existing => existing.Ticker == instrument.Ticker)
            .Select(existing => existing.Id)
            .SingleAsync();
    }

    public Task<List<InstrumentBaseInfo>> GetAll(string? search = null)
    {
        if (string.IsNullOrEmpty(search))
        {
            return InstrumentsBaseInfoDb.InstrumentsBaseInfo.Select(x => x.ToDomain()).ToListAsync();
        }

        return InstrumentsBaseInfoDb.InstrumentsBaseInfo
            .Where(x => x.Ticker.Contains(search.ToUpper()) || x.Name.Contains(search.ToUpper()))
            .Select(x => x.ToDomain()).ToListAsync();
    }

    public Task<InstrumentBaseInfo?> GetByTicker(string ticker)
    {
        ticker = ticker.ToUpper();
        return InstrumentsBaseInfoDb.InstrumentsBaseInfo
            .Where(x => x.Ticker == ticker)
            .Select(x => x.ToDomain())
            .SingleOrDefaultAsync();
    }
}
