using System.Net.Http.Headers;
using LotusSound.Core.Maintenance;

namespace LotusSound.Infrastructure.Maintenance;

/// <summary>HTTPS only, generic client name (no personal data), 30 s timeout.</summary>
public sealed class HttpFetcher : IHttpFetcher
{
    private static readonly HttpClient Client = Create();

    private static HttpClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LotusSound", "1"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public Task<string> GetStringAsync(Uri uri, CancellationToken cancellation) => uri.Scheme == Uri.UriSchemeHttps
        ? Client.GetStringAsync(uri, cancellation) : throw new InvalidOperationException("HTTPS only");

    public Task<byte[]> GetBytesAsync(Uri uri, CancellationToken cancellation) => uri.Scheme == Uri.UriSchemeHttps
        ? Client.GetByteArrayAsync(uri, cancellation) : throw new InvalidOperationException("HTTPS only");
}
