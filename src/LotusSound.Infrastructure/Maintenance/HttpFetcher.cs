using System.Net.Http.Headers;
using LotusSound.Core.Maintenance;

namespace LotusSound.Infrastructure.Maintenance;

/// <summary>HTTPS only, generic client name (no personal data), 30 s timeout.</summary>
public sealed class HttpFetcher : IHttpFetcher
{
    private static readonly HttpClient Client = Create();

    private static HttpClient Create()
    {
        // The installer is tens of MB: no global timeout; each call sets its own (30 s for text, 10 min for files).
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LotusSound", "1"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<string> GetStringAsync(Uri uri, CancellationToken cancellation)
    {
        using var limit = Limit(uri, TimeSpan.FromSeconds(30), cancellation);
        return await Client.GetStringAsync(uri, limit.Token);
    }

    public async Task<byte[]> GetBytesAsync(Uri uri, CancellationToken cancellation)
    {
        using var limit = Limit(uri, TimeSpan.FromMinutes(10), cancellation);
        return await Client.GetByteArrayAsync(uri, limit.Token);
    }

    private static CancellationTokenSource Limit(Uri uri, TimeSpan time, CancellationToken cancellation)
    {
        if (uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("HTTPS only");
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        source.CancelAfter(time);
        return source;
    }
}
