using Trading.Domain.Models.Instruments;

namespace TradingApp.Persistence.Entities.Instruments;

public record PriceHistoryEntity(Guid InstrumentId, string Ticker, long Volume, DateTimeOffset Date, double MaxPrice, double MinPrice, double StartPrice, double EndPrice);

public static class PriceHistoryEntityMappings
{
    public static PriceHistory ToDomain(this PriceHistoryEntity entity)
    {
        return new PriceHistory(
            entity.InstrumentId,
            entity.Ticker,
            entity.Volume,
            entity.Date,
            entity.MaxPrice,
            entity.MinPrice,
            entity.StartPrice,
            entity.EndPrice);
    }

    public static PriceHistoryEntity ToEntity(this PriceHistory model)
    {
        return new PriceHistoryEntity(
            model.InstrumentId,
            model.Ticker,
            model.Volume,
            model.Date,
            model.MaxPrice,
            model.MinPrice,
            model.StartPrice,
            model.EndPrice);
    }
}