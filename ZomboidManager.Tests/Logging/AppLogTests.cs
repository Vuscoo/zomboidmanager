namespace ZomboidManager.Tests;

public class AppLogTests
{
    [Fact]
    public void Write_AppendsMessageToErrorLog()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "zomboidmanager-tests",
            "logs",
            Guid.NewGuid().ToString("N"));

        AppLog.Write("server console exited with code 1", directory);

        string path = Path.Combine(directory, "error.log");
        Assert.True(File.Exists(path));
        Assert.Contains("server console exited with code 1", File.ReadAllText(path));
    }
}
