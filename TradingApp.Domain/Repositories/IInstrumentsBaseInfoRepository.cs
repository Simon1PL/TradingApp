namespace Trading.Domain.Repositories;

using Trading.Domain.Models.Instruments;

public interface IInstrumentsBaseInfoRepository
{
    Task Add(InstrumentBaseInfo instrumentBaseInfo);
    Task<Guid> AddOrUpdate(InstrumentBaseInfo instrumentBaseInfo);
    Task<List<InstrumentBaseInfo>> GetAll(string? search = null);
    Task<InstrumentBaseInfo?> GetByTicker(string ticker);
}
