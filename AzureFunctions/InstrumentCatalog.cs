using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Trading.Domain.Constants;

namespace AzureFunctions;

public class InstrumentCatalog(IConfiguration configuration, ILogger<InstrumentCatalog> logger)
{
    [Function("InstrumentSearch")]
    public Task<HttpResponseData> Search(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "options", Route = "instruments")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        var query = request.Query["q"]?.Trim() ?? "";
        return Read(request, "InstrumentsBaseInfo.db", async response =>
        {
            if (query.Length is < 1 or > 100)
            {
                response.StatusCode = HttpStatusCode.BadRequest;
                return;
            }

            await using var connection = OpenDatabase("InstrumentsBaseInfo.db");
            await connection.OpenAsync(cancellationToken);
            await using var attach = connection.CreateCommand();
            attach.CommandText = "ATTACH DATABASE $path AS history";
            attach.Parameters.AddWithValue("$path", GetDatabasePath("InstrumentsPriceHistory.db"));
            await attach.ExecuteNonQueryAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT i.Id, i.Ticker, i.Name, i.Country, i.Exchange, i.Type,
                       (SELECT p.EndPrice * p.Volume
                        FROM history.InstrumentsPriceHistory AS p
                        WHERE p.InstrumentId = i.Id
                          AND p.EndPrice BETWEEN p.MinPrice AND p.MaxPrice
                          AND p.Volume >= 0
                          AND p.EndPrice BETWEEN 0 AND 1.7976931348623157e308 / max(1, p.Volume)
                        ORDER BY p.Date DESC
                        LIMIT 1) AS TradedValue
                FROM InstrumentsBaseInfo AS i
                WHERE instr(upper(i.Ticker), upper($query)) > 0
                   OR instr(upper(i.Name), upper($query)) > 0
                ORDER BY TradedValue DESC, i.Ticker
                LIMIT 25
                """;
            command.Parameters.AddWithValue("$query", query);
            var results = new List<Instrument>();
            await using var rows = await command.ExecuteReaderAsync(cancellationToken);
            while (await rows.ReadAsync(cancellationToken))
            {
                results.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetString(2),
                    rows.GetString(3), rows.GetString(4), rows.GetString(5),
                    rows.IsDBNull(6) ? null : rows.GetDouble(6)));
            }

            await response.WriteAsJsonAsync(results, cancellationToken);
        });
    }

    [Function("InstrumentPriceHistory")]
    public Task<HttpResponseData> History(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "options", Route = "instruments/{id:guid}/history")] HttpRequestData request,
        Guid id, CancellationToken cancellationToken)
    {
        return Read(request, "InstrumentsPriceHistory.db", async response =>
        {
            await using var connection = OpenDatabase("InstrumentsPriceHistory.db");
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT Date, EndPrice, MinPrice, MaxPrice, StartPrice, Volume, Ticker
                FROM InstrumentsPriceHistory
                WHERE InstrumentId = $id
                ORDER BY Date
                """;
            command.Parameters.AddWithValue("$id", id);
            var results = new List<ClosePrice>();
            var skipped = new List<SkippedPrice>();
            await using var rows = await command.ExecuteReaderAsync(cancellationToken);
            while (await rows.ReadAsync(cancellationToken))
            {
                var date = rows.GetDateTimeOffset(0).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var close = rows.GetDouble(1);
                if (double.IsFinite(close) && close >= rows.GetDouble(2) && close <= rows.GetDouble(3))
                    results.Add(new(date, close));
                else
                    skipped.Add(new(id, rows.GetString(6), date, rows.GetString(4), rows.GetString(3),
                        rows.GetString(2), rows.GetString(1), rows.GetInt64(5)));
            }

            await response.WriteAsJsonAsync(new { prices = results, skipped }, cancellationToken);
        });
    }

    private string GetDatabasePath(string fileName)
    {
        var directory = configuration["InstrumentDatabaseDirectory"]
            ?? Path.Combine(MachinePaths.MainTradingAppDirectory, "Database");
        return Path.GetFullPath(Path.Combine(directory, fileName));
    }

    private SqliteConnection OpenDatabase(string fileName)
    {
        return new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = GetDatabasePath(fileName),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
    }

    private async Task<HttpResponseData> Read(
        HttpRequestData request, string database, Func<HttpResponseData, Task> read)
    {
        var response = request.CreateResponse(HttpStatusCode.OK);
        if (request.Headers.TryGetValues("Origin", out var origins) &&
            origins.FirstOrDefault() is "http://localhost:4200" or "http://127.0.0.1:4200" or "https://simon1pl.github.io")
        {
            response.Headers.Add("Access-Control-Allow-Origin", origins.First());
            response.Headers.Add("Vary", "Origin");
            response.Headers.Add("Access-Control-Allow-Methods", "GET, OPTIONS");
        }

        if (request.Method == "OPTIONS")
            return response;

        try
        {
            await read(response);
        }
        catch (Exception exception) when (exception is SqliteException or IOException or TypeInitializationException)
        {
            logger.LogError(exception, "Could not read {Database}", database);
            response.StatusCode = HttpStatusCode.ServiceUnavailable;
            await response.WriteAsJsonAsync(new { error = "Instrument database is unavailable." });
        }

        return response;
    }

    private sealed record Instrument(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("ticker")] string Ticker,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("country")] string Country,
        [property: JsonPropertyName("exchange")] string Exchange,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("tradedValue")] double? TradedValue);

    private sealed record ClosePrice(
        [property: JsonPropertyName("date")] string Date,
        [property: JsonPropertyName("close")] double Close);

    private sealed record SkippedPrice(
        [property: JsonPropertyName("instrumentId")] Guid InstrumentId,
        [property: JsonPropertyName("ticker")] string Ticker,
        [property: JsonPropertyName("date")] string Date,
        [property: JsonPropertyName("open")] string Open,
        [property: JsonPropertyName("high")] string High,
        [property: JsonPropertyName("low")] string Low,
        [property: JsonPropertyName("close")] string Close,
        [property: JsonPropertyName("volume")] long Volume);
}
