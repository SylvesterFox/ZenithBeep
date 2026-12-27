using System.Net;

namespace ZenithBeep.DisCatSharp;

internal static class DashboardOrigin
{
    public static Uri? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.UserInfo.Length != 0)
            throw new InvalidOperationException("WEB_PUBLIC_URL must be empty or an HTTPS origin (HTTP only for localhost).");
        return uri;
    }

    public static bool Allows(HttpRequest request, Uri? configured)
    {
        var host = request.Host.Host;
        if (configured is not null)
            return string.Equals(host, configured.Host, StringComparison.OrdinalIgnoreCase) &&
                (request.Host.Port ?? (request.IsHttps ? 443 : 80)) == configured.Port &&
                request.Scheme == configured.Scheme;

        // OAuth uses the incoming origin for /signin-discord. In automatic mode
        // accept only local address literals and localhost, never arbitrary DNS names.
        if (request.Scheme is not ("http" or "https")) return false;
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host, out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6UniqueLocal) return true;
        return ip.GetAddressBytes() is [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _];
    }
}
