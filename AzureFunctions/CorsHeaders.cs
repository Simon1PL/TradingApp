using Microsoft.Azure.Functions.Worker.Http;

namespace AzureFunctions;

internal static class CorsHeaders
{
    private static readonly string[] AllowedOrigins =
    [
        "https://simon1pl.github.io"
    ];

    internal static bool Apply(HttpRequestData request, HttpResponseData response)
    {
        response.Headers.Add("Vary", "Origin");
        if (!request.Headers.TryGetValues("Origin", out var origins))
            return false;

        var values = origins.ToArray();
        if (values.Length != 1)
            return false;

        var origin = values[0];
        if (!AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase) && !IsLocalhost(origin))
            return false;

        response.Headers.Add("Access-Control-Allow-Origin", origin);
        return true;
    }

    private static bool IsLocalhost(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttp &&
        (uri.Host is "localhost" or "127.0.0.1") &&
        (string.Equals(origin, $"http://{uri.Host}", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(origin, $"http://{uri.Host}:{uri.Port}", StringComparison.OrdinalIgnoreCase));
}
