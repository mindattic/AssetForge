using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>What a finished download was.</summary>
/// <param name="Version">Its ETag, else its modification date.</param>
/// <param name="Bytes">Its size.</param>
public sealed record Downloaded(string? Version, long Bytes);

/// <summary>
/// Polite, resumable HTTP: obeys robots.txt, spaces requests per host, tries again on 429 and 5xx as long as the host
/// asks, and carries on a broken download where it stopped.
/// </summary>
public sealed class Downloader : IDisposable
{
    /// <summary>The user agent, also the name looked for in robots.txt.</summary>
    public const string UserAgent = "MindAttic-AssetForge";

    private const int MaxAttempts = 5;
    private const int MaxPageBytes = 64 * 1024 * 1024;
    private static readonly TimeSpan PageTimeout = TimeSpan.FromSeconds(100);
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly HostThrottle _throttle;
    private readonly FreeSpaceGuard _guard;
    private readonly TimeProvider _time;
    private readonly IReadOnlyCollection<string> _permittedHosts;
    private readonly Dictionary<string, RobotsTxt> _robots = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A downloader over <paramref name="handler"/>, which it disposes. <paramref name="permittedHosts"/> are
    /// <see cref="IFetchAdapter.PermittedHosts"/>.</summary>
    public Downloader(HttpMessageHandler handler, HostThrottle throttle, FreeSpaceGuard guard, TimeProvider? time = null,
        IReadOnlyCollection<string>? permittedHosts = null)
    {
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxPageBytes };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        _throttle = throttle;
        _guard = guard;
        _time = time ?? TimeProvider.System;
        _permittedHosts = permittedHosts ?? [];
    }

    /// <summary>A page or API answer as text.</summary>
    public async Task<string> GetText(Uri url, CancellationToken cancel = default)
    {
        await CheckRobots(url, cancel);
        return await Retry(url, async () =>
        {
            using var response = await SendForText(url, cancel);
            ThrowIfFailed(url, response);
            return await response.Content.ReadAsStringAsync(cancel);
        }, cancel);
    }

    /// <summary>Downloads to <paramref name="target"/> by way of <c>target.part</c>, which a later call resumes.</summary>
    public async Task<Downloaded> Download(Uri url, string target, CancellationToken cancel = default)
    {
        await CheckRobots(url, cancel);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
        return await Retry(url, () => DownloadOnce(url, target, cancel), cancel);
    }

    /// <inheritdoc/>
    public void Dispose() => _http.Dispose();

    private async Task<Downloaded> DownloadOnce(Uri url, string target, CancellationToken cancel)
    {
        var part = target + ".part";
        var tag = part + ".tag";
        // Without the server's own mark for what the part belongs to, it may be half of an older file.
        var validator = File.Exists(part) && File.Exists(tag) ? await File.ReadAllTextAsync(tag, cancel) : null;
        var have = validator is null ? 0 : new FileInfo(part).Length;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0)
        {
            request.Headers.Range = new RangeHeaderValue(have, null);
            request.Headers.TryAddWithoutValidation("If-Range", validator);
        }
        await _throttle.Wait(url.Host, _robots.GetValueOrDefault(url.Authority)?.CrawlDelay, cancel);
        using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        headerTimeout.CancelAfter(PageTimeout);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headerTimeout.Token);

        var partial = response.StatusCode == HttpStatusCode.PartialContent;
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable
            || (partial && (have == 0 || response.Content.Headers.ContentRange?.From != have)))
        {
            File.Delete(part);
            File.Delete(tag);
            throw new TryAgainException($"{url}: the server could not resume the download");
        }
        ThrowIfFailed(url, response);
        if (!partial) have = 0;

        var length = response.Content.Headers.ContentLength;
        _guard.CheckDownload(length ?? 0);
        var etag = response.Headers.ETag;
        var modified = response.Content.Headers.LastModified?.ToString("R");
        // If-Range takes a strong ETag or a date only.
        if ((etag is { IsWeak: false } ? etag.ToString() : modified) is { } mark) await File.WriteAllTextAsync(tag, mark, cancel);
        else File.Delete(tag);

        await using (var file = new FileStream(part, partial ? FileMode.Append : FileMode.Create, FileAccess.Write))
        await using (var body = await response.Content.ReadAsStreamAsync(cancel))
        {
            var buffer = new byte[1024 * 1024];
            while (true)
            {
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                stall.CancelAfter(ReadTimeout);
                var read = await body.ReadAsync(buffer, stall.Token);
                if (read == 0) break;
                _guard.Spend(read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancel);
            }
        }

        var bytes = new FileInfo(part).Length;
        if (length is { } expected && bytes != have + expected)
            throw new TryAgainException($"{url}: got {bytes} of {have + expected} bytes");
        File.Move(part, target, overwrite: true);
        File.Delete(tag);
        return new Downloaded(etag?.ToString() ?? modified, bytes);
    }

    private async Task CheckRobots(Uri url, CancellationToken cancel)
    {
        if (url.Scheme is not ("https" or "http")) throw new FetchException($"{url}: only web addresses are downloaded");
        if (!_robots.TryGetValue(url.Authority, out var robots))
        {
            var address = new Uri(url, "/robots.txt");
            string text;
            try
            {
                text = await Retry(address, async () =>
                {
                    using var response = await SendForText(address, cancel);
                    // No robots.txt means no rules; a server in trouble means ask again later.
                    if ((int)response.StatusCode is >= 400 and < 500 and not (408 or 429)) return "";
                    ThrowIfFailed(address, response);
                    return await response.Content.ReadAsStringAsync(cancel);
                }, cancel);
            }
            catch (FetchException ex) when (ex is not FetchStoppedException && _permittedHosts.Contains(url.Host, StringComparer.OrdinalIgnoreCase))
            {
                // Its owner's terms allow the downloads, see IFetchAdapter.PermittedHosts.
                text = "";
            }
            catch (FetchException ex) when (ex is not FetchStoppedException)
            {
                // Its rules are unknown, so every other file there would fail the same way.
                throw new FetchStoppedException($"{ex.Message}; nothing is downloaded from {url.Host} without its robots.txt");
            }
            _robots[url.Authority] = robots = RobotsTxt.Parse(text, UserAgent);
        }
        if (!robots.Allows(url.PathAndQuery)) throw new FetchStoppedException($"{url.Host}'s robots.txt does not allow {url.PathAndQuery}");
    }

    private async Task<HttpResponseMessage> SendForText(Uri url, CancellationToken cancel)
    {
        await _throttle.Wait(url.Host, _robots.GetValueOrDefault(url.Authority)?.CrawlDelay, cancel);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(PageTimeout);
        return await _http.GetAsync(url, timeout.Token);
    }

    private void ThrowIfFailed(Uri url, HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var status = (int)response.StatusCode;
        var message = $"{url}: {status} {response.ReasonPhrase}";
        if (status is not (408 or 429 or >= 500)) throw new FetchException(message);
        var after = response.Headers.RetryAfter;
        throw new TryAgainException(message) { Wait = after?.Delta ?? (after?.Date - _time.GetUtcNow()) };
    }

    private async Task<T> Retry<T>(Uri url, Func<Task<T>> attempt, CancellationToken cancel)
    {
        for (var tries = 1; ; tries++)
        {
            Exception failure;
            try
            {
                return await attempt();
            }
            catch (Exception ex) when (ex is TryAgainException or HttpRequestException or HttpIOException or IOException { InnerException: SocketException }
                || (ex is OperationCanceledException && !cancel.IsCancellationRequested))
            {
                failure = ex;
            }
            var reason = failure is OperationCanceledException ? $"{url}: no answer in time" : failure.Message;
            if (tries == MaxAttempts) throw new FetchException($"{reason} (tried {tries} times)");
            var wait = (failure as TryAgainException)?.Wait ?? TimeSpan.FromSeconds(Math.Pow(2, tries));
            if (wait > LongestWait) throw new FetchStoppedException($"{reason}; {url.Host} asks to wait {wait.TotalMinutes:0} minutes");
            if (wait > TimeSpan.Zero) await _throttle.Pause(wait, cancel);
        }
    }

    private sealed class TryAgainException(string message) : Exception(message)
    {
        public TimeSpan? Wait { get; init; }
    }
}
