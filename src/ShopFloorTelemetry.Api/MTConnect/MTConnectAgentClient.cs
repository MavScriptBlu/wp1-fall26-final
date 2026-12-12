namespace ShopFloorTelemetry.Api.MTConnect;

/* ==========================================================
   MTCONNECT AGENT CLIENT
   Typed HttpClient for reading an agent's /current
   ========================================================== */

/// <summary>
/// Comes from IHttpClientFactory, so connections get pooled and reused instead of opening a new one every poll.
/// </summary>
public class MTConnectAgentClient
{
    private readonly HttpClient _httpClient;

    public MTConnectAgentClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    /// <summary>
    /// Pulls the raw /current XML. Parsing happens somewhere else so this stays easy to swap for a real agent.
    /// </summary>
    public async Task<string> GetCurrentAsync(Uri agentUrl, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(agentUrl, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }
}
