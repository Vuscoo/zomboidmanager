namespace ZomboidManager;

public static class RconSettings
{
    public static bool IsConfigured(string? host, int port, string? password) =>
        !string.IsNullOrWhiteSpace(host)
        && !string.IsNullOrWhiteSpace(password)
        && port is >= 1 and <= 65535;
}
