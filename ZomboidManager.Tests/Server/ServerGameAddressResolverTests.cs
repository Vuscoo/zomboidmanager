namespace ZomboidManager.Tests;

public class ServerGameAddressResolverTests
{
    private static Dictionary<string, string> Ini(params (string Key, string Value)[] values) =>
        values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void TryFormat_UsesAnnouncedIpAndDefaultPort()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", "203.0.113.10"));

        Assert.Equal("203.0.113.10:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_SupportsLegacyPublicIp()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("PublicIP", "play.example.com"));

        Assert.Equal("play.example.com:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_PrefersAnnouncedIpOverLegacyPublicIp()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", "203.0.113.10"),
            ("PublicIP", "198.51.100.20"));

        Assert.Equal("203.0.113.10:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_FallsBackToPublicIpWhenAnnouncedIsBlank()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", "   "),
            ("PublicIP", "play.example.com"));

        Assert.Equal("play.example.com:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_FallsBackToPublicIpWhenAnnouncedIsUnspecified()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", "0.0.0.0"),
            ("PublicIP", "play.example.com"));

        Assert.Equal("play.example.com:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Theory]
    [InlineData("::")]
    [InlineData("[::]")]
    [InlineData("0:0:0:0:0:0:0:0")]
    public void TryFormat_FallsBackToPublicIpWhenAnnouncedIsIpv6Any(string announced)
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", announced),
            ("PublicIP", "play.example.com"));

        Assert.Equal("play.example.com:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_ReturnsNullWithoutAnnouncedHost()
    {
        var ini = Ini(("DefaultPort", "16261"), ("UDPPort", "16262"));

        Assert.Null(ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_ReturnsNullForUnspecifiedHost()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", "0.0.0.0"));

        Assert.Null(ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_WrapsIpv6Host()
    {
        var ini = Ini(
            ("DefaultPort", "16261"),
            ("server_browser_announced_ip", "2001:db8::1"));

        Assert.Equal("[2001:db8::1]:16261", ServerGameAddressResolver.TryFormat(ini));
    }

    [Fact]
    public void TryFormat_ReturnsNullWithoutDefaultPort()
    {
        var ini = Ini(
            ("UDPPort", "16262"),
            ("server_browser_announced_ip", "203.0.113.10"));

        Assert.Null(ServerGameAddressResolver.TryFormat(ini));
    }
}
