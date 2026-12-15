namespace ZomboidManager.Tests;

public class ServerDataPathInfoBuilderTests
{
    [Fact]
    public void Build_ManualPathMatchingAuto_HidesUseAuto()
    {
        string dataPath = @"C:\PZ\Zomboid";
        AppConfig config = new()
        {
            ServerPath = @"C:\PZ",
            ZomboidDataPath = dataPath
        };

        ServerDataPathInfo info = Build(config, Existing(dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(dataPath, info.EffectivePath);
        Assert.False(info.IsAuto);
        Assert.False(info.ShowUseAuto);
        Assert.Equal("settings.zomboidMatchesAuto", info.Hint);
    }

    [Fact]
    public void Build_ManualPathDifferentFromAuto_ShowsUseAuto()
    {
        const string dataPath = @"C:\PZ\Zomboid";
        AppConfig config = new()
        {
            ServerPath = @"C:\PZ",
            ZomboidDataPath = @"D:\OtherData"
        };

        ServerDataPathInfo info = Build(
            config,
            Existing(@"D:\OtherData", dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(@"D:\OtherData", info.EffectivePath);
        Assert.False(info.IsAuto);
        Assert.True(info.ShowUseAuto);
        Assert.Equal("settings.zomboidManualOverride", info.Hint);
    }

    [Fact]
    public void Build_AutoPath_ShowsEffectivePathWithoutUseAuto()
    {
        const string dataPath = @"C:\PZ\Zomboid";
        AppConfig config = new() { ServerPath = @"C:\PZ" };

        ServerDataPathInfo info = Build(config, Existing(dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(dataPath, info.EffectivePath);
        Assert.True(info.IsAuto);
        Assert.False(info.ShowUseAuto);
        Assert.Equal("settings.zomboidAutoDetected", info.Hint);
    }

    [Fact]
    public void Build_InstallFolderOverride_SuggestsAutoAndShowsUseAuto()
    {
        const string dataPath = @"C:\PZ\Zomboid";
        string installPath = Path.Combine(@"C:\PZ", "server");
        AppConfig config = new()
        {
            ServerPath = @"C:\PZ",
            ZomboidDataPath = installPath
        };

        ServerDataPathInfo info = Build(
            config,
            Existing(installPath, dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(installPath, info.EffectivePath);
        Assert.True(info.ShowUseAuto);
        Assert.Equal(dataPath, info.SuggestedPath);
        Assert.Equal("settings.zomboidInstallFolder", info.Warning);
    }

    private static ServerDataPathInfo Build(AppConfig config, Func<string, bool> directoryExists) =>
        ServerDataPathInfoBuilder.Build(
            config,
            (key, _) => key,
            source => source.ToString(),
            directoryExists);

    private static Func<string, bool> Existing(params string[] paths)
    {
        HashSet<string> set = new(paths, StringComparer.OrdinalIgnoreCase);
        return path => set.Contains(path);
    }
}
