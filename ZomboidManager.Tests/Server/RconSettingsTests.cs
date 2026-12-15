namespace ZomboidManager.Tests;

public class RconSettingsTests
{
    [Theory]
    [InlineData("127.0.0.1", 27015, "secret", true)]
    [InlineData("127.0.0.1", 27015, "", false)]
    [InlineData("", 27015, "secret", false)]
    [InlineData("127.0.0.1", 0, "secret", false)]
    [InlineData("127.0.0.1", 70000, "secret", false)]
    public void IsConfigured_RequiresHostPortAndPassword(
        string host,
        int port,
        string password,
        bool expected)
    {
        Assert.Equal(expected, RconSettings.IsConfigured(host, port, password));
    }
}
