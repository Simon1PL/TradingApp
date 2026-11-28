using Trading.Domain.Enums;
using Trading.Domain.Models.Instruments;
using TradingApp.Persistence.Data;

namespace TradingApp.Persistence.Entities.Instruments;

public record InstrumentBaseInfoEntity(Guid Id, string Ticker, string Name, [property: StringEnum] Country Country, [property: StringEnum] Exchange Exchange, [property: StringEnum] InstrumentType Type, string InstrumentPriceHistoryPath);

public static class InstrumentBaseInfoMappings
{
    public static InstrumentBaseInfo ToDomain(this InstrumentBaseInfoEntity entity)
    {
        return new InstrumentBaseInfo(
            entity.Id,
            entity.Ticker,
            entity.Name,
            entity.Country,
            entity.Exchange,
            entity.Type,
            entity.InstrumentPriceHistoryPath);
    }

    public static InstrumentBaseInfoEntity ToEntity(this InstrumentBaseInfo model)
    {
        return new InstrumentBaseInfoEntity(
            model.Id,
            model.Ticker,
            model.Name,
            model.Country,
            model.Exchange,
            model.Type,
            model.InstrumentPriceHistoryPath);
    }
}