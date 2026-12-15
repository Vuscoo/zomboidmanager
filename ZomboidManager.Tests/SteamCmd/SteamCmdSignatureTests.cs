using System.Security.Cryptography.X509Certificates;

namespace ZomboidManager.Tests;

public class SteamCmdSignatureTests
{
    [Theory]
    [InlineData("CN=Valve Corp., O=Valve Corp., L=Bellevue, S=Washington, C=US", true)]
    [InlineData("CN=Valve, OU=Digital ID Class 3 - Microsoft Software Validation v2, O=Valve, S=Washington, C=US", true)]
    [InlineData("CN=Valve Software, O=Valve Software", false)]
    [InlineData("CN=Someone Else, O=Valve Corp.", true)]
    [InlineData("CN=Valve Corp.", true)]
    [InlineData("CN=Valve Corp. Fake, O=Evil Inc.", false)]
    [InlineData("CN=Evil Inc., O=Evil Inc., OU=Valve Corp. lookalike", false)]
    public void IsExpectedPublisher_MatchesValveOrganizationOrCommonName(string subject, bool expected)
    {
        Assert.Equal(expected, SteamCmdSignature.IsExpectedPublisher(new X500DistinguishedName(subject)));
    }

    [Fact]
    public void Verify_RejectsUnsignedFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"zm-unsigned-{Guid.NewGuid():N}.exe");
        File.WriteAllText(path, "not signed");
        try
        {
            Assert.NotNull(SteamCmdSignature.Verify(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
