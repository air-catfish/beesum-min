using System.Net;
using System.Net.Sockets;

namespace Beesum.Core.Net;

/// <summary>
/// Validation policy for URLs supplied by callers. The CLI uses the permissive
/// <see cref="LocalUser"/> policy; the MCP server uses <see cref="UntrustedClient"/>
/// by default because tool arguments are model-controlled and may be prompt-injected.
/// </summary>
public sealed record UrlPolicyOptions
{
    /// <summary>Allows loopback hosts such as <c>localhost</c>, <c>127.0.0.1</c> and <c>::1</c>.</summary>
    public bool AllowLoopback { get; init; } = true;

    /// <summary>
    /// Allows private and carrier-grade NAT networks (RFC 1918, <c>100.64.0.0/10</c>,
    /// <c>fc00::/7</c>).
    /// </summary>
    public bool AllowPrivateNetworks { get; init; } = true;

    /// <summary>
    /// Allows single-label and local DNS names such as <c>nas</c>, <c>media.lan</c> or
    /// <c>printer.local</c>.
    /// </summary>
    public bool AllowLocalHostNames { get; init; } = true;

    /// <summary>Policy for a local user invoking the CLI directly.</summary>
    public static UrlPolicyOptions LocalUser { get; } = new();

    /// <summary>
    /// Conservative policy for URLs that arrive from an MCP client or another untrusted
    /// caller: public http(s) hosts only.
    /// </summary>
    public static UrlPolicyOptions UntrustedClient { get; } = new()
    {
        AllowLoopback = false,
        AllowPrivateNetworks = false,
        AllowLocalHostNames = false,
    };
}

/// <summary>
/// Validates URLs before they reach yt-dlp. Link-local and cloud metadata addresses are
/// always rejected; loopback, private networks and local host names are rejected unless
/// the caller opts in through <see cref="UrlPolicyOptions"/>.
/// </summary>
public static class UrlPolicy
{
    /// <summary>
    /// Validates <paramref name="url"/> against <paramref name="options"/>.
    /// </summary>
    /// <param name="url">URL to validate.</param>
    /// <param name="options">Policy to apply.</param>
    /// <param name="uri">Parsed URI on success; <c>null</c> on failure.</param>
    /// <param name="error">Human-readable failure reason; <c>null</c> on success.</param>
    /// <returns><c>true</c> when the URL is acceptable.</returns>
    public static bool TryValidate(
        string? url,
        UrlPolicyOptions options,
        out Uri? uri,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(options);

        uri = null;
        error = null;

        if (string.IsNullOrWhiteSpace(url))
        {
            error = "URL is empty.";
            return false;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed) ||
            parsed.HostNameType == UriHostNameType.Unknown)
        {
            error = "URL is not a valid absolute URI.";
            return false;
        }

        if (parsed.Scheme is not ("http" or "https"))
        {
            error = "Only http and https URLs are supported.";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            error = "URLs with embedded credentials are not supported.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parsed.Host))
        {
            error = "URL has no host.";
            return false;
        }

        // DnsSafeHost returns an IPv6 literal without brackets; strip a zone index such as
        // "fe80::1%eth0" before parsing.
        var host = parsed.DnsSafeHost;
        var zone = host.IndexOf('%');
        if (zone >= 0) host = host[..zone];

        if (IsMetadataHostName(host))
        {
            error = "Cloud metadata host names are blocked.";
            return false;
        }

        if (IPAddress.TryParse(host, out var address))
        {
            if (IsLinkLocal(address))
            {
                error = "Link-local and cloud metadata addresses are blocked.";
                return false;
            }

            if (IsLoopbackOrUnspecified(address))
            {
                if (!options.AllowLoopback)
                {
                    error = "Loopback addresses are blocked by this server.";
                    return false;
                }
            }
            else if (IsPrivateNetwork(address) && !options.AllowPrivateNetworks)
            {
                error = "Private network addresses are blocked by this server.";
                return false;
            }
        }
        else if (IsLocalHostName(host) && !options.AllowLocalHostNames)
        {
            error = "Local network host names are blocked by this server.";
            return false;
        }

        uri = parsed;
        return true;
    }

    private static bool IsLoopbackOrUnspecified(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        return IPAddress.IsLoopback(address) ||
               address.Equals(IPAddress.Any) ||
               address.Equals(IPAddress.IPv6Any);
    }

    private static bool IsLinkLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80; // fe80::/10
        }

        var v4 = address.GetAddressBytes();
        return v4[0] == 169 && v4[1] == 254; // 169.254.0.0/16, includes metadata endpoints
    }

    private static bool IsPrivateNetwork(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            return (bytes[0] & 0xFE) == 0xFC; // fc00::/7
        }

        var v4 = address.GetAddressBytes();
        return v4[0] == 10
            || (v4[0] == 172 && (v4[1] & 0xF0) == 16) // 172.16.0.0/12
            || (v4[0] == 192 && v4[1] == 168) // 192.168.0.0/16
            || (v4[0] == 100 && (v4[1] & 0xC0) == 64); // 100.64.0.0/10 (CGNAT)
    }

    private static bool IsMetadataHostName(string host)
    {
        var name = host.TrimEnd('.').ToLowerInvariant();
        return name is "metadata" or "metadata.goog" or "metadata.google.internal"
            or "metadata.google" or "instance-data" or "instance-data.ec2.internal"
            or "metadata.azure.com"
            || name.EndsWith(".metadata.google.internal", StringComparison.Ordinal);
    }

    private static bool IsLocalHostName(string host)
    {
        var name = host.TrimEnd('.').ToLowerInvariant();
        if (name.Length == 0) return true;
        if (name == "localhost") return true;

        // A single label such as "nas" or "printer" is resolved on the local network.
        if (!name.Contains('.', StringComparison.Ordinal)) return true;

        foreach (var suffix in LocalSuffixes)
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    private static readonly string[] LocalSuffixes =
    {
        ".local",
        ".localhost",
        ".localdomain",
        ".lan",
        ".home",
        ".internal",
        ".intranet",
        ".corp",
        ".test",
        ".invalid",
        ".example",
    };
}
