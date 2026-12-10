using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Web;

namespace StockMarket.Infrastructure.Tests.Helpers;

/// <summary>
/// Plays Finnhub's <c>stock/symbol</c> endpoint for the symbol catalogue's tests. It serves one JSON list per MIC
/// (an empty list for any other MIC), can refuse or throw on the next request for a MIC, can hold every response
/// until released, and records which MICs were asked for and how many requests overlapped.
/// </summary>
public sealed class FakeSymbolListHandler : HttpMessageHandler
{
    // A held request gives up after this long, so a broken implementation fails its test instead of hanging it.
    private static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<string, string> _lists = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ConcurrentQueue<Func<HttpResponseMessage>>> _nextResponses =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> _requestedMics = new();
    private readonly SemaphoreSlim _arrivals = new(0);
    private volatile TaskCompletionSource _gate = OpenGate();
    private int _inFlight;
    private int _maxInFlight;

    /// <summary>The MIC of every request, in the order the requests arrived.</summary>
    public IReadOnlyCollection<string> RequestedMics => _requestedMics;

    public int RequestCount => _requestedMics.Count;

    /// <summary>The most requests that were in flight at the same moment.</summary>
    public int MaxConcurrentRequests => Volatile.Read(ref _maxInFlight);

    /// <summary>A pause before every response, so overlapping requests show up.</summary>
    public TimeSpan ResponseDelay { get; set; } = TimeSpan.Zero;

    public void SetList(string mic, string json) => _lists[mic] = json;

    /// <summary>
    /// The next request for <paramref name="mic"/> gets <paramref name="status"/> instead of the list.
    /// </summary>
    public void RefuseNext(
        string mic, HttpStatusCode status = HttpStatusCode.TooManyRequests, TimeSpan? retryAfter = null) =>
        Enqueue(mic, () =>
        {
            var response = new HttpResponseMessage(status);
            if (retryAfter is { } delay)
            {
                response.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
            }

            return response;
        });

    /// <summary>
    /// The next request for <paramref name="mic"/> throws <paramref name="exception"/>, as a bug would.
    /// </summary>
    public void ThrowNext(string mic, Exception exception) => Enqueue(mic, () => throw exception);

    /// <summary>From now on, requests wait for <see cref="Release"/> before they're answered.</summary>
    public void Hold() =>
        _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() => _gate.TrySetResult();

    /// <summary>Waits until <paramref name="count"/> more requests have arrived, held or not.</summary>
    public async Task WaitForRequestsAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Assert.True(await _arrivals.WaitAsync(HoldLimit), $"Expected {count} request(s) to reach Finnhub.");
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.EndsWith("/stock/symbol", request.RequestUri!.AbsolutePath);
        string mic = HttpUtility.ParseQueryString(request.RequestUri.Query)["mic"] ?? string.Empty;

        _requestedMics.Enqueue(mic);
        RecordInFlight(Interlocked.Increment(ref _inFlight));
        _arrivals.Release();

        try
        {
            await _gate.Task.WaitAsync(HoldLimit, cancellationToken);

            if (ResponseDelay > TimeSpan.Zero)
            {
                await Task.Delay(ResponseDelay, cancellationToken);
            }

            if (_nextResponses.TryGetValue(mic, out var scripted) && scripted.TryDequeue(out var next))
            {
                return next();
            }

            string json = _lists.TryGetValue(mic, out var list) ? list : "[]";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    private void Enqueue(string mic, Func<HttpResponseMessage> response) =>
        _nextResponses.GetOrAdd(mic, _ => new ConcurrentQueue<Func<HttpResponseMessage>>()).Enqueue(response);

    private void RecordInFlight(int inFlight)
    {
        int seen = Volatile.Read(ref _maxInFlight);
        while (inFlight > seen)
        {
            int previous = Interlocked.CompareExchange(ref _maxInFlight, inFlight, seen);
            if (previous == seen)
            {
                return;
            }

            seen = previous;
        }
    }

    private static TaskCompletionSource OpenGate()
    {
        var gate = new TaskCompletionSource();
        gate.SetResult();
        return gate;
    }
}
