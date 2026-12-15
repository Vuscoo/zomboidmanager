using System.Reflection;

namespace ZomboidManager.Tests;

public class MainFormBackupConfigTests
{
    [Fact]
    public void CloneConfigForBackup_KeepsPortablePathSources()
    {
        var source = new AppConfig
        {
            ServerPath = @"C:\games\zomboid\PZ-Server-Portable",
            ZomboidUserPath = @"D:\ZomboidUser",
            ZomboidDataPath = string.Empty,
            LastIniFilePath = string.Empty
        };

        MethodInfo method = typeof(MainForm).GetMethod(
            "CloneConfigForBackup",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("CloneConfigForBackup not found.");

        var clone = (AppConfig)method.Invoke(null, new object[] { source })!;

        Assert.Equal(source.ServerPath, clone.ServerPath);
        Assert.Equal(source.ZomboidUserPath, clone.ZomboidUserPath);
    }
}
