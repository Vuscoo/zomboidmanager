using System.Net;
using System.Net.Sockets;

namespace ZomboidManager;

/// <summary>
/// Builds the public game address from the server INI. RCON host is intentionally not
/// used as a fallback: it is a management endpoint, not the player-facing address.
/// </summary>
public static class ServerGameAddressResolver
{
    public static string? TryFormat(IReadOnlyDictionary<string, string> ini)
    {
        if (ini is null
            || !TryGetValue(ini, "DefaultPort", out string? rawPort)
            || !int.TryParse(rawPort, out int port)
            || port is < 1 or > 65535)
        {
            return null;
        }

        string? host = null;
        if (TryGetValue(ini, "server_browser_announced_ip", out string? announced)
            && IsUsableHost(announced))
        {
            host = announced!.Trim();
        }
        else if (TryGetValue(ini, "PublicIP", out string? publicIp)
            && IsUsableHost(publicIp))
        {
            host = publicIp!.Trim();
        }

        if (host is null)
            return null;

        string formattedHost = host;
        if (host.Contains(':', StringComparison.Ordinal)
            && IPAddress.TryParse(host.Trim('[', ']'), out IPAddress? address)
            && address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            formattedHost = $"[{address}]";
        }

        return $"{formattedHost}:{port}";
    }

    private static bool IsUsableHost(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string host = value.Trim();
        if (IPAddress.TryParse(host.Trim('[', ']'), out IPAddress? address))
        {
            return !address.Equals(IPAddress.Any)
                && !address.Equals(IPAddress.IPv6Any);
        }

        return true;
    }

    private static bool TryGetValue(
        IReadOnlyDictionary<string, string> ini,
        string key,
        out string? value)
    {
        foreach (KeyValuePair<string, string> pair in ini)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }
}
