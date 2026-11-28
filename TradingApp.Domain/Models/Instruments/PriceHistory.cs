namespace Trading.Domain.Models.Instruments;

public record PriceHistory(Guid InstrumentId, string Ticker, long Volume, DateTimeOffset Date, double MaxPrice, double MinPrice, double StartPrice, double EndPrice);
