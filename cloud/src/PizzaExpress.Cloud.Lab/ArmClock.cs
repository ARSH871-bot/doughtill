namespace PizzaExpress.Cloud.PeLab;

/// <summary>Azure's idea of the current time, so <c>pe-lab up</c> can refuse to write an expiry from a wrong local clock.</summary>
public interface IAzureClock
{
    /// <summary>Azure's current time, or <c>null</c> when it cannot be read (offline, blocked): the caller must refuse, never guess.</summary>
    Task<DateTimeOffset?> GetAzureTimeAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the <c>Date</c> header of an Azure Resource Manager response. ARM puts it on EVERY answer, including the 401 it gives to a
/// request with no credentials, so nothing secret is sent. The caller owns the <see cref="HttpClient"/>.
/// </summary>
public sealed class ArmClock : IAzureClock
{
    private static readonly Uri Probe = new("https://management.azure.com/subscriptions?api-version=2022-12-01");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly HttpClient _http;

    public ArmClock(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
    }

    public async Task<DateTimeOffset?> GetAzureTimeAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Patience);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Probe);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.Headers.Date;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }
}
