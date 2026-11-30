using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace AzureFunctions;

public class GetAliorBlikTransfers(ILogger<GetAliorBlikTransfers> logger)
{
    private static readonly DateOnly FirstTransferDate = new(2026, 11, 1);
    private static readonly TransferSnapshot SampleTransfers = new(
    [
        new("ch-test2", "35.00"),
        new("d-test", "20.00"),
        new("d-test", "20.00"),
        new("d-test", "40.00"),
        new("ch-saicxs123", "20.00")
    ]);
    private static readonly Regex AcceptedTitlePrefix = new(
        @"^\s*(?:c\s*h|d)\s*-",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly HttpClient BankApi = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("https://api.enablebanking.com/")
    };

    private static readonly Regex PhoneBlik = new(
        @"\b(?:przelew\s+na\s+telefon\s+blik|blik\s+(?:przelew\s+)?na\s+telefon)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    [Function(nameof(AliorBlikTransfersPreflight))]
    public HttpResponseData AliorBlikTransfersPreflight(
        [HttpTrigger(AuthorizationLevel.Anonymous, "options", Route = "alior/blik-transfers")] HttpRequestData request)
    {
        var response = request.CreateResponse(HttpStatusCode.NoContent);
        if (CorsHeaders.Apply(request, response))
        {
            response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
            response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, x-functions-key, Psu-Ip-Address");
        }

        return response;
    }

    [Function(nameof(GetAliorBlikTransfers))]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "get", "post", Route = "alior/blik-transfers")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        string? userAgent = null;
        IPAddress? psuIpAddress = null;
        if (request.Method == "POST")
        {
            if (request.Headers.TryGetValues("User-Agent", out var values))
                userAgent = values.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(userAgent))
                return await Respond(request, HttpStatusCode.BadRequest, new { error = "A browser user agent is required for manual refresh." });

            if (!request.Headers.TryGetValues("Psu-Ip-Address", out var addresses)
                || !IPAddress.TryParse(addresses.FirstOrDefault(), out psuIpAddress)
                || IPAddress.IsLoopback(psuIpAddress))
            {
                return await Respond(request, HttpStatusCode.BadRequest,
                    new { error = "Supply your public IP address in the Psu-Ip-Address header for manual refresh." });
            }
        }

        var privateKey = Environment.GetEnvironmentVariable("AliorEnableBankingPrivateKeyPem");
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("AliorEnableBankingApplicationId"), out var applicationId)
            || !Guid.TryParse(Environment.GetEnvironmentVariable("AliorEnableBankingAccountUid"), out var accountUid)
            || string.IsNullOrWhiteSpace(privateKey))
        {
            return await Respond(request, HttpStatusCode.ServiceUnavailable,
                new { error = "Configure the Enable Banking application, private key and Alior account UID." });
        }

        string token;
        try
        {
            token = CreateToken(applicationId, privateKey);
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            return await Respond(request, HttpStatusCode.ServiceUnavailable,
                new { error = "The Enable Banking RSA private key is invalid." });
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var path = FormattableString.Invariant($"accounts/{accountUid}/transactions?date_from={FirstTransferDate:yyyy-MM-dd}&date_to={today:yyyy-MM-dd}");
        var transfers = new List<Transfer>();
        var snapshot = GetSnapshotBlob(applicationId, accountUid);
        var seenPageKeys = new HashSet<string>(StringComparer.Ordinal);
        string? pageKey = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));

        try
        {
            do
            {
                var pagePath = pageKey is null ? path : path + "&continuation_key=" + Uri.EscapeDataString(pageKey);
                using var query = new HttpRequestMessage(HttpMethod.Get, pagePath);
                query.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (userAgent is not null && psuIpAddress is not null)
                {
                    query.Headers.Add("Psu-User-Agent", userAgent);
                    query.Headers.Add("Psu-Ip-Address", psuIpAddress.ToString());
                }
                using var result = await BankApi.SendAsync(query, timeout.Token);
                if (userAgent is not null && result.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    logger.LogWarning("Enable Banking rate-limited the manual refresh.");
                    return await RespondWithFallback(request, snapshot, cancellationToken, result.Headers.RetryAfter);
                }

                if (!result.IsSuccessStatusCode)
                {
                    logger.LogWarning("Enable Banking rejected the Alior transaction request (HTTP {Status}).", (int)result.StatusCode);
                    return await RespondWithFallback(request, snapshot, cancellationToken);
                }

                await using var content = await result.Content.ReadAsStreamAsync(timeout.Token);
                var page = await JsonSerializer.DeserializeAsync<TransactionPage>(content, cancellationToken: timeout.Token);
                if (page?.Transactions is null)
                    throw new JsonException("Missing transactions.");

                foreach (var transaction in page.Transactions)
                {
                    if (transaction.Direction == "CRDT" && transaction.Status == "BOOK"
                        && (PhoneBlik.IsMatch(transaction.BankCode?.Description ?? "")
                            || (transaction.Remittance?.Any(line =>
                                PhoneBlik.IsMatch(line ?? "")
                                || string.Equals(line?.Trim(), "Przelew P2P", StringComparison.OrdinalIgnoreCase)) ?? false)))
                    {
                        var title = transaction.Remittance?.FirstOrDefault(line =>
                            !string.IsNullOrWhiteSpace(line)
                            && !string.Equals(line.Trim(), "Przelew P2P", StringComparison.OrdinalIgnoreCase));
                        if (title is not null && AcceptedTitlePrefix.IsMatch(title))
                            transfers.Add(new Transfer(TrimSender(title), transaction.Amount?.Amount));
                    }
                }

                pageKey = string.IsNullOrEmpty(page.ContinuationKey) ? null : page.ContinuationKey;
                if (pageKey is not null && !seenPageKeys.Add(pageKey))
                    throw new JsonException("Repeated continuation key.");
            } while (pageKey is not null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            logger.LogWarning("Could not retrieve the full Alior transfer history ({ErrorType}).", ex.GetType().Name);
            return await RespondWithFallback(request, snapshot, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Enable Banking transaction retrieval timed out.");
            return await RespondWithFallback(request, snapshot, cancellationToken);
        }

        if (transfers.Count == 0)
            return await RespondWithFallback(request, snapshot, cancellationToken);

        var payload = new TransferSnapshot(transfers);
        if (snapshot is not null)
        {
            using var storageTimeout = CreateStorageTimeout(cancellationToken);
            try
            {
                await snapshot.GetParentBlobContainerClient().CreateIfNotExistsAsync(
                    PublicAccessType.None, cancellationToken: storageTimeout.Token);
                await snapshot.UploadAsync(BinaryData.FromObjectAsJson(payload), overwrite: true,
                    cancellationToken: storageTimeout.Token);
            }
            catch (Exception ex) when (IsSnapshotFailure(ex, cancellationToken))
            {
                logger.LogWarning("Could not save the Alior transfer snapshot ({ErrorType}).", ex.GetType().Name);
            }
        }

        var response = await Respond(request, HttpStatusCode.OK, payload);
        response.Headers.Add("X-Blik-Data-Source", "live");
        return response;
    }

    private BlobClient? GetSnapshotBlob(Guid applicationId, Guid accountUid)
    {
        var connectionString = Environment.GetEnvironmentVariable("AliorBlikCacheStorage");
        if (string.IsNullOrWhiteSpace(connectionString))
            connectionString = Environment.GetEnvironmentVariable("AzureWebJobsStorage");
        if (string.IsNullOrWhiteSpace(connectionString))
            return null;

        try
        {
            return new BlobContainerClient(connectionString, "alior-blik-cache",
                new BlobClientOptions { Retry = { MaxRetries = 0 } })
                .GetBlobClient($"{applicationId:N}/{accountUid:N}/latest.json");
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            logger.LogWarning("The Alior transfer snapshot storage connection string is invalid.");
            return null;
        }
    }

    private async Task<HttpResponseData> RespondWithFallback(HttpRequestData request, BlobClient? snapshot,
        CancellationToken cancellationToken, RetryConditionHeaderValue? retryAfter = null)
    {
        if (snapshot is not null)
        {
            using var storageTimeout = CreateStorageTimeout(cancellationToken);
            BlobRequestConditions? seedConditions = null;
            try
            {
                var cached = (await snapshot.DownloadContentAsync(storageTimeout.Token)).Value;
                var payload = cached.Content.ToObjectFromJson<TransferSnapshot>();
                if (payload?.Transfers is { Count: > 0 })
                {
                    var cleaned = new TransferSnapshot(payload.Transfers.Select(transfer =>
                        transfer with { Title = TrimSender(transfer.Title) }).ToList());
                    var response = await Respond(request, HttpStatusCode.OK, cleaned, retryAfter);
                    var fromSamples = cached.Details.Metadata.TryGetValue("source", out var source) && source == "sample";
                    response.Headers.Add("X-Blik-Data-Source", fromSamples ? "sample" : "cache");
                    response.Headers.Add("X-Blik-Cached-At", cached.Details.LastModified.ToString("O"));
                    return response;
                }
                seedConditions = new BlobRequestConditions { IfMatch = cached.Details.ETag };
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                seedConditions = new BlobRequestConditions { IfNoneMatch = ETag.All };
            }
            catch (Exception ex) when (IsSnapshotFailure(ex, cancellationToken))
            {
                logger.LogWarning("Could not read the Alior transfer snapshot ({ErrorType}).", ex.GetType().Name);
            }

            if (seedConditions is not null)
            {
                try
                {
                    await snapshot.GetParentBlobContainerClient().CreateIfNotExistsAsync(
                        PublicAccessType.None, cancellationToken: storageTimeout.Token);
                    await snapshot.UploadAsync(BinaryData.FromObjectAsJson(SampleTransfers), new BlobUploadOptions
                    {
                        Conditions = seedConditions,
                        Metadata = new Dictionary<string, string> { ["source"] = "sample" }
                    }, storageTimeout.Token);
                }
                catch (Exception ex) when (IsSnapshotFailure(ex, cancellationToken))
                {
                    logger.LogWarning("Could not seed the Alior transfer snapshot ({ErrorType}).", ex.GetType().Name);
                }
            }
        }

        var fallback = await Respond(request, HttpStatusCode.OK, SampleTransfers, retryAfter);
        fallback.Headers.Add("X-Blik-Data-Source", "sample");
        return fallback;
    }

    private static CancellationTokenSource CreateStorageTimeout(CancellationToken cancellationToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        return timeout;
    }

    private static bool IsSnapshotFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is RequestFailedException or IOException or HttpRequestException or JsonException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static string? TrimSender(string? title)
    {
        var suffix = title?.IndexOf("od:", StringComparison.OrdinalIgnoreCase) ?? -1;
        return suffix >= 0 ? title![..suffix].TrimEnd() : title;
    }

    private static string CreateToken(Guid applicationId, string privateKey)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT", kid = applicationId }));
        var claims = Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = "enablebanking.com",
            aud = "api.enablebanking.com",
            iat = now,
            exp = now + 300
        }));
        var unsignedToken = $"{header}.{claims}";
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKey.Replace("\\n", "\n", StringComparison.Ordinal));
        var signature = rsa.SignData(System.Text.Encoding.ASCII.GetBytes(unsignedToken),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{unsignedToken}.{Encode(signature)}";
    }

    private static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<HttpResponseData> Respond(HttpRequestData request, HttpStatusCode status, object body,
        RetryConditionHeaderValue? retryAfter = null)
    {
        var response = request.CreateResponse(status);
        if (CorsHeaders.Apply(request, response))
            response.Headers.Add("Access-Control-Expose-Headers", "Retry-After, X-Blik-Data-Source, X-Blik-Cached-At");
        response.Headers.Add("Cache-Control", "no-store");
        if (retryAfter is not null)
            response.Headers.Add("Retry-After", retryAfter.ToString());
        await response.WriteAsJsonAsync(body);
        return response;
    }

    private sealed record TransactionPage(
        [property: JsonPropertyName("transactions")] BankTransaction[] Transactions,
        [property: JsonPropertyName("continuation_key")] string? ContinuationKey);

    private sealed record BankTransaction(
        [property: JsonPropertyName("credit_debit_indicator")] string Direction,
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("remittance_information")] string?[]? Remittance,
        [property: JsonPropertyName("bank_transaction_code")] BankCode? BankCode,
        [property: JsonPropertyName("transaction_amount")] TransactionAmount? Amount);

    private sealed record BankCode([property: JsonPropertyName("description")] string? Description);

    private sealed record TransactionAmount([property: JsonPropertyName("amount")] string Amount);
    private sealed record TransferSnapshot([property: JsonPropertyName("transfers")] IReadOnlyList<Transfer> Transfers);

    private sealed record Transfer(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("amount")] string? Amount);
}
