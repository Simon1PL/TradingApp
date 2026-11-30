using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace AzureFunctions;

public class GetAliorTransferEmails(ILogger<GetAliorTransferEmails> logger)
{
    private const string SubjectPrefix = "Uznanie rachunku 51";
    private const string MessagesUrl = "https://gmail.googleapis.com/gmail/v1/users/me/messages";
    private static readonly HttpClient Google = new(new HttpClientHandler { AllowAutoRedirect = false });
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly Regex AcceptedTitlePrefix = new(
        @"^\s*(?:c\s*h|d)\s*-",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly JsonSerializerOptions ResponseJson = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Latin1Supplement, UnicodeRanges.LatinExtendedA)
    };
    private static readonly Regex AmountPattern = new(
        @"został\s+uznany\s+kwotą\s+(?<amount>[0-9]+(?:[^\S\r\n]+[0-9]{3})*(?:,[0-9]{2})?)\s*PLN\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    [Function(nameof(GetAliorTransferEmails))]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "options", Route = "alior/transfer-emails")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (request.Method == "OPTIONS")
        {
            var preflight = request.CreateResponse(HttpStatusCode.NoContent);
            if (CorsHeaders.Apply(request, preflight))
                preflight.Headers.Add("Access-Control-Allow-Methods", "GET, OPTIONS");
            return preflight;
        }

        var clientId = Environment.GetEnvironmentVariable("AliorGmailClientId");
        var clientSecret = Environment.GetEnvironmentVariable("AliorGmailClientSecret");
        var refreshToken = Environment.GetEnvironmentVariable("AliorGmailRefreshToken");
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret)
            || string.IsNullOrWhiteSpace(refreshToken))
        {
            return await Respond(request, HttpStatusCode.ServiceUnavailable,
                new { error = "Configure the Alior Gmail OAuth client ID, secret and refresh token." });
        }

        try
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
                ["refresh_token"] = refreshToken
            });
            using var tokenResponse = await Google.PostAsync("https://oauth2.googleapis.com/token", form, cancellationToken);
            tokenResponse.EnsureSuccessStatusCode();
            var token = await tokenResponse.Content.ReadFromJsonAsync<AccessToken>(cancellationToken);
            if (string.IsNullOrWhiteSpace(token?.Value))
                throw new JsonException("Missing Gmail access token.");

            var entries = new List<TransferEmail>();
            var listUrl = MessagesUrl + "?maxResults=500&q=" + Uri.EscapeDataString("subject:\"Uznanie rachunku\"");
            string? pageToken = null;
            do
            {
                var url = pageToken is null ? listUrl : listUrl + "&pageToken=" + Uri.EscapeDataString(pageToken);
                var page = await GetAsync<MessagePage>(url, token.Value, cancellationToken);
                foreach (var message in page.Messages ?? [])
                {
                    var detail = await GetAsync<Message>(
                        $"{MessagesUrl}/{Uri.EscapeDataString(message.Id)}?format=full", token.Value, cancellationToken);
                    var subject = detail.Payload?.Headers?.FirstOrDefault(header =>
                        string.Equals(header.Name, "Subject", StringComparison.OrdinalIgnoreCase))?.Value;
                    if (subject?.StartsWith(SubjectPrefix, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        var entry = Parse(detail.Payload!);
                        if (entry.Title is not null && AcceptedTitlePrefix.IsMatch(entry.Title))
                            entries.Add(entry);
                    }
                }
                pageToken = page.NextPageToken;
            } while (!string.IsNullOrEmpty(pageToken));

            return await Respond(request, HttpStatusCode.OK, entries);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
            ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            logger.LogWarning("Alior Gmail request failed (HTTP status {Status}).",
                (ex as HttpRequestException)?.StatusCode);
            return await Respond(request, HttpStatusCode.BadGateway, new { error = "Could not read Alior notifications from Gmail." });
        }
    }

    private static async Task<T> GetAsync<T>(string url, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Google.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new JsonException("Missing Gmail response.");
    }

    private static TransferEmail Parse(Part payload)
    {
        string? title = null;
        decimal? amount = null;
        foreach (var body in ReadTextParts(payload))
        {
            title ??= ReadLabel(body, "Tytuł zlecenia");
            if (amount is null)
            {
                var value = Regex.Replace(AmountPattern.Match(body).Groups["amount"].Value, @"\s+", "");
                if (decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Polish, out var parsed))
                    amount = parsed;
            }
        }

        if (title is not null)
        {
            var suffix = title.IndexOf("od:", StringComparison.OrdinalIgnoreCase);
            if (suffix >= 0)
                title = title[..suffix];
            title = Regex.Replace(title, @"\s+", "");
        }

        return new TransferEmail(title, amount);
    }

    private static string? ReadLabel(string text, string label)
    {
        var value = Regex.Match(text, $@"(?im)^[^\S\r\n]*{Regex.Escape(label)}(?:[^\S\r\n]*:|(?=[^\S\r\n]|\r?$))\s*([^\r\n]+)")
            .Groups[1].Value.Trim();
        return value.Length == 0 ? null : value;
    }

    private static IEnumerable<string> ReadTextParts(Part part)
    {
        if (string.IsNullOrEmpty(part.Filename) && part.Body?.Data is { Length: > 0 } data &&
            part.MimeType is "text/plain" or "text/html")
        {
            var encoded = data.Replace('-', '+').Replace('_', '/');
            var buffer = new byte[encoded.Length];
            if (Convert.TryFromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '='), buffer, out var length))
            {
                var text = Encoding.UTF8.GetString(buffer, 0, length);
                if (part.MimeType == "text/html")
                {
                    text = Regex.Replace(text, @"(?is)<(head|script|style)\b[^>]*>.*?</\1\s*>", "");
                    text = Regex.Replace(text, @"(?i)<br\b[^>]*>|</(?:p|div|tr|td|th|li)\s*>", "\n");
                    text = WebUtility.HtmlDecode(Regex.Replace(text, @"<[^>]*>", ""));
                }
                yield return text;
            }
        }

        foreach (var child in part.Parts ?? [])
        foreach (var text in ReadTextParts(child))
            yield return text;
    }

    private static async Task<HttpResponseData> Respond(HttpRequestData request, HttpStatusCode status, object body)
    {
        var response = request.CreateResponse(status);
        CorsHeaders.Apply(request, response);
        response.Headers.Add("Cache-Control", "no-store");
        response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        await JsonSerializer.SerializeAsync(response.Body, body, ResponseJson);
        return response;
    }

    private sealed record AccessToken([property: JsonPropertyName("access_token")] string Value);
    private sealed record MessagePage(MessageReference[]? Messages, string? NextPageToken);
    private sealed record MessageReference(string Id);
    private sealed record Message(Part? Payload);
    private sealed record Part(string? MimeType, string? Filename, Header[]? Headers, Body? Body, Part[]? Parts);
    private sealed record Header(string Name, string Value);
    private sealed record Body(string? Data);
    private sealed record TransferEmail(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("amount")] decimal? Amount);
}
