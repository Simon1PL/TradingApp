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