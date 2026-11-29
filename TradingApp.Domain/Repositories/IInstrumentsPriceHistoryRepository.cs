namespace Trading.Domain.Repositories;

using Trading.Domain.Models.Instruments;

public interface IInstrumentsPriceHistoryRepository
{
    Task Add(PriceHistory instrumentBaseInfo, CancellationToken cancellationToken = default);
    Task Update(PriceHistory instrumentBaseInfo, bool saveChanges = true, CancellationToken cancellationToken = default);
    Task AddMany(IEnumerable<PriceHistory> instrumentBaseInfo, CancellationToken cancellationToken = default);
    Task<DateTimeOffset?> GetLatestDate(Guid instrumentId, CancellationToken cancellationToken = default);
    Task<List<PriceHistory>> GetByInstrumentId(Guid instrumentId, CancellationToken cancellationToken = default);
    Task<List<PriceHistory>> GetByDate(DateTimeOffset date, IEnumerable<Guid>? instrumentsIds, CancellationToken cancellationToken = default);
}
