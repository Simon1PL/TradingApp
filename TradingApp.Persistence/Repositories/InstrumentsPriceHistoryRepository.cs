namespace TradingApp.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Trading.Domain.Models.Instruments;
using Trading.Domain.Repositories;
using TradingApp.Persistence.Data;
using TradingApp.Persistence.Entities.Instruments;

public class InstrumentsPriceHistoryRepository : IInstrumentsPriceHistoryRepository
{
    private readonly InstrumentsPriceHistoryDbContext InstrumentsPriceHistoryDb;

    public InstrumentsPriceHistoryRepository(InstrumentsPriceHistoryDbContext instrumentsPriceHistoryDb)
    {
        InstrumentsPriceHistoryDb = instrumentsPriceHistoryDb;
    }

    public async Task Add(PriceHistory instrumentBaseInfo, CancellationToken cancellationToken = default)
    {
        await InstrumentsPriceHistoryDb.InstrumentsPriceHistory.AddAsync(instrumentBaseInfo.ToEntity(), cancellationToken);
        await InstrumentsPriceHistoryDb.SaveChangesAsync(cancellationToken);
    }

    public Task Update(PriceHistory instrumentBaseInfo, bool saveChanges = true, CancellationToken cancellationToken = default)
    {
        InstrumentsPriceHistoryDb.InstrumentsPriceHistory.Update(instrumentBaseInfo.ToEntity());
        if (saveChanges)
        {
            return InstrumentsPriceHistoryDb.SaveChangesAsync(cancellationToken);
        }

        return Task.CompletedTask;
    }

    public async Task AddMany(IEnumerable<PriceHistory> instrumentBaseInfo, CancellationToken cancellationToken = default)
    {
        await InstrumentsPriceHistoryDb.InstrumentsPriceHistory.AddRangeAsync(instrumentBaseInfo.Select(x => x.ToEntity()), cancellationToken);
        await InstrumentsPriceHistoryDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<DateTimeOffset?> GetLatestDate(Guid instrumentId, CancellationToken cancellationToken = default)
    {
        // SQLite stores the import's UTC dates as sortable text.
        var dates = await InstrumentsPriceHistoryDb.Database.SqlQuery<DateTimeOffset>($"""
            SELECT "Date"
            FROM "InstrumentsPriceHistory"
            WHERE "InstrumentId" = {instrumentId}
            ORDER BY "Date" DESC
            LIMIT 1
            """).ToListAsync(cancellationToken);

        return dates.Count == 0 ? null : dates[0];
    }

    public Task<List<PriceHistory>> GetByDate(DateTimeOffset date, IEnumerable<Guid>? instrumentsIds, CancellationToken cancellationToken = default)
    {
        date = new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, TimeSpan.Zero);
        return InstrumentsPriceHistoryDb.InstrumentsPriceHistory.AsNoTracking()
            .Where(x => x.Date == date && (instrumentsIds == null || instrumentsIds.Contains(x.InstrumentId)))
            .Select(x => x.ToDomain())
            .ToListAsync(cancellationToken);
    }

    public Task<List<PriceHistory>> GetByInstrumentId(Guid instrumentId, CancellationToken cancellationToken = default)
    {
        return InstrumentsPriceHistoryDb.InstrumentsPriceHistory.AsNoTracking()
            .Where(x => x.InstrumentId == instrumentId)
            .Select(x => x.ToDomain())
            .ToListAsync(cancellationToken);
    }
}
