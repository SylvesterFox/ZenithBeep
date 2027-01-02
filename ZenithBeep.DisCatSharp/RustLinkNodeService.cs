using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace ZenithBeep.DisCatSharp;

public sealed record RustLinkNodeStatus(string Version, long Players, long PlayingPlayers, long Uptime);

public sealed class RustLinkNodeService(
    BotOptions options,
    IHttpClientFactory httpClientFactory,
    ILogger<RustLinkNodeService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public bool Enabled => options.RUSTLINK_CONTROL_PLANE_ENABLED;

    public async Task<RustLinkNodeStatus?> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!Enabled) return null;

        var client = httpClientFactory.CreateClient("RustLink");
        try
        {
            var info = await client.GetFromJsonAsync<RustLinkInfoResponse>(
                "v4/info", JsonOptions, cancellationToken);
            var stats = await client.GetFromJsonAsync<RustLinkStatsResponse>(
                "v4/stats", JsonOptions, cancellationToken);

            if (info?.Version is null || stats is null)
                return null;

            return new RustLinkNodeStatus(
                info.Version.Semver,
                stats.Players,
                stats.PlayingPlayers,
                stats.Uptime);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "RustLink control plane is unavailable");
            return null;
        }
    }

    private sealed record RustLinkInfoResponse(RustLinkVersionResponse? Version);
    private sealed record RustLinkVersionResponse(string Semver);
    private sealed record RustLinkStatsResponse(long Players, long PlayingPlayers, long Uptime);
}
