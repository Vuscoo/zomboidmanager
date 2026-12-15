namespace ZomboidManager.Tests;

public class ServerDataPathResolverTests
{
    private static AppConfig Config(
        string serverPath = "",
        string dataPath = "",
        string userPath = "",
        string lastIni = "",
        string startBat = "") => new()
        {
            ServerPath = serverPath,
            ZomboidDataPath = dataPath,
            ZomboidUserPath = userPath,
            LastIniFilePath = lastIni,
            StartBat = startBat
        };

    private static Func<string, bool> Existing(params string[] paths)
    {
        HashSet<string> set = new(paths, StringComparer.OrdinalIgnoreCase);
        return path => set.Contains(path);
    }

    private static string TempRoot()
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "zomboidmanager-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CreateDataRoot(string path)
    {
        Directory.CreateDirectory(Path.Combine(path, "Server"));
    }

    [Fact]
    public void ResolveRuntime_PrefersActualJavaCachedirOverExplicitConfig()
    {
        AppConfig config = Config(@"C:\srv", @"C:\configured");
        const string commandLine =
            "\"C:\\srv\\jre64\\bin\\java.exe\" -cachedir=C:\\srv\\Zomboid -servername test";

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(
            config,
            @"C:\srv\Start-Server.bat",
            commandLine,
            Existing(@"C:\configured", @"C:\srv\Zomboid"));

        Assert.Equal(@"C:\srv\Zomboid", result.DataPath);
        Assert.Equal(ServerDataPathSource.ActualCachedir, result.Source);
        Assert.True(result.IsRuntimeAuthoritative);
    }

    [Fact]
    public void ResolveRuntime_UsesExplicitDataPathWhenLaunchPathIsUnknown()
    {
        AppConfig config = Config(@"C:\srv", @"C:\configured");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(
            config,
            null,
            null,
            Existing(@"C:\configured"));

        Assert.Equal(@"C:\configured", result.DataPath);
        Assert.Equal(ServerDataPathSource.ExplicitDataPath, result.Source);
        Assert.False(result.IsRuntimeAuthoritative);
    }

    [Fact]
    public void ResolveRuntime_KeepsExplicitAsFallbackWhenExistingBatWins()
    {
        string root = TempRoot();
        string explicitPath = Path.Combine(root, "ExplicitData");
        string staleBatData = Path.Combine(root, "StaleData");
        CreateDataRoot(explicitPath);
        CreateDataRoot(staleBatData);

        string wrapper = Path.Combine(root, "Start-Server.bat");
        File.WriteAllText(wrapper, "\"%~dp0jre64\\bin\\java.exe\" -servername test\n");
        File.WriteAllText(
            Path.Combine(root, "StartServer32.bat"),
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0StaleData\" -servername test\n");

        AppConfig config = Config(root, explicitPath, startBat: "Start-Server.bat");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(config, wrapper, null);

        Assert.Equal(staleBatData, result.DataPath);
        Assert.Equal(ServerDataPathSource.StartBat, result.Source);
        Assert.Contains(result.Candidates, candidate =>
            string.Equals(candidate, explicitPath, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ResolveRuntime_ExpandsBatCachedirRelativeToBatFolder()
    {
        const string batText =
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0Zomboid\" -servername test";

        string? result = ServerDataPathResolver.TryGetCachedirFromBatText(
            batText,
            @"C:\games\zomboid\PZ-Server-Portable\Start-Server.bat");

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result);
    }

    [Fact]
    public void ResolveRuntime_InfersDataRootFromLastIniFile()
    {
        AppConfig config = Config(
            @"C:\games\zomboid\PZ-Server-Portable",
            lastIni: @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server\777-Copy-Copy.ini");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(
            config,
            null,
            null,
            Existing(
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server"));

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result.DataPath);
        Assert.Equal(ServerDataPathSource.LastIniFile, result.Source);
    }

    [Fact]
    public void ResolveRuntime_UsesPortableZomboidFolderUnderServerPath()
    {
        AppConfig config = Config(@"C:\games\zomboid\PZ-Server-Portable");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(
            config,
            null,
            null,
            Existing(
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server"));

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result.DataPath);
        Assert.Equal(ServerDataPathSource.PortableServerPath, result.Source);
    }

    [Fact]
    public void ResolveRuntime_FallsBackToUserProfileZomboid()
    {
        AppConfig config = Config();
        string expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Zomboid");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(
            config,
            null,
            null,
            Existing(expected, Path.Combine(expected, "Server")));

        Assert.Equal(expected, result.DataPath);
        Assert.Equal(ServerDataPathSource.UserProfile, result.Source);
    }

    [Fact]
    public void ResolveRuntime_DoesNotDuplicateCandidateRoots()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable\Zomboid";
        AppConfig config = Config(
            @"C:\games\zomboid\PZ-Server-Portable",
            root,
            root);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(
            config,
            null,
            null,
            Existing(root));

        Assert.Single(result.Candidates, candidate =>
            string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ResolveRuntime_PrefersExistingExplicitOverMissingBatCachedir()
    {
        string root = TempRoot();
        string explicitPath = Path.Combine(root, "ExplicitData");
        CreateDataRoot(explicitPath);
        string batPath = Path.Combine(root, "Start-Server.bat");
        File.WriteAllText(
            batPath,
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0NotCreatedYet\" -servername test\n");

        AppConfig config = Config(root, explicitPath, startBat: "Start-Server.bat");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(config, batPath, null);

        Assert.Equal(explicitPath, result.DataPath);
        Assert.Equal(ServerDataPathSource.ExplicitDataPath, result.Source);
        Assert.False(result.IsAuto);
    }

    [Fact]
    public void ResolveRuntime_UsesExpectedBatCachedirWhenNoExplicitPathExists()
    {
        string root = TempRoot();
        string expectedData = Path.Combine(root, "NotCreatedYet");
        string batPath = Path.Combine(root, "Start-Server.bat");
        File.WriteAllText(
            batPath,
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0NotCreatedYet\" -servername test\n");

        AppConfig config = Config(root);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveRuntime(config, batPath, null);

        Assert.Equal(expectedData, result.DataPath);
        Assert.Equal(ServerDataPathSource.StartBat, result.Source);
        Assert.True(result.IsAuto);
        Assert.False(result.DataPathExists);
    }

    [Fact]
    public void ResolveConfigured_PrefersLoadedIniOverStalePortableFolder()
    {
        const string root = @"C:\PZ";
        string iniData = Path.Combine(root, "Data");
        string portable = Path.Combine(root, "Zomboid");
        AppConfig config = Config(root, lastIni: Path.Combine(iniData, "Server", "servertest.ini"));

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(
                iniData,
                Path.Combine(iniData, "Server"),
                portable,
                Path.Combine(portable, "Server")));

        Assert.Equal(iniData, result.DataPath);
        Assert.Equal(ServerDataPathSource.LastIniFile, result.Source);
    }

    [Fact]
    public void ResolveConfigured_UsesExternalIniWhenNoLocalCandidateExists()
    {
        const string root = @"C:\PZ";
        const string iniData = @"D:\Data";
        AppConfig config = Config(root, lastIni: Path.Combine(iniData, "Server", "servertest.ini"));

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(iniData, Path.Combine(iniData, "Server")));

        Assert.Equal(iniData, result.DataPath);
        Assert.Equal(ServerDataPathSource.LastIniFile, result.Source);
        Assert.True(result.IsAuto);
    }

    [Fact]
    public void ResolveConfigured_DoesNotTakeCachedirFromKnownBatWhenSelectedBatIsCustom()
    {
        string root = TempRoot();
        string portable = Path.Combine(root, "Zomboid");
        string knownData = Path.Combine(root, "KnownData");
        CreateDataRoot(portable);
        File.WriteAllText(Path.Combine(root, "MyStart.bat"), "echo custom launcher\n");
        File.WriteAllText(
            Path.Combine(root, "StartServer64.bat"),
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0KnownData\" -servername test\n");

        AppConfig config = Config(root, startBat: "MyStart.bat");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(config);

        Assert.Equal(portable, result.DataPath);
        Assert.Equal(ServerDataPathSource.PortableServerPath, result.Source);
        Assert.NotEqual(knownData, result.DataPath);
    }

    [Fact]
    public void ResolveConfigured_KeepsExplicitPathEvenWhenRuntimePathDiffers()
    {
        AppConfig config = Config(
            @"C:\games\zomboid\PZ-Server-Portable",
            @"C:\explicit",
            lastIni: @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server\777.ini");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(
                @"C:\explicit",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server"));

        Assert.Equal(@"C:\explicit", result.DataPath);
        Assert.Equal(ServerDataPathSource.ExplicitDataPath, result.Source);
        Assert.Null(result.SuggestedDataPath);
        Assert.Equal(ServerDataPathConflict.None, result.Conflict);
        Assert.False(result.MatchesAuto);
    }

    [Fact]
    public void ResolveConfigured_FlagsManualPathThatMatchesAutoCandidate()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable";
        string dataPath = Path.Combine(root, "Zomboid");
        AppConfig config = Config(root, dataPath);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(dataPath, result.DataPath);
        Assert.Equal(ServerDataPathSource.ExplicitDataPath, result.Source);
        Assert.True(result.MatchesAuto);
        Assert.Equal(ServerDataPathConflict.None, result.Conflict);
    }

    [Fact]
    public void ResolveConfigured_PrefersSelectedIniOverLegacyUserPath()
    {
        AppConfig config = Config(
            @"C:\games\zomboid\PZ-Server-Portable",
            userPath: @"C:\Users\user\Zomboid",
            lastIni: @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server\777.ini");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(
                @"C:\Users\user\Zomboid",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server"));

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result.DataPath);
        Assert.Equal(ServerDataPathSource.LastIniFile, result.Source);
    }

    [Fact]
    public void ResolveConfigured_KeepsExplicitPathWhenDirectoryIsMissing()
    {
        AppConfig config = Config(
            @"C:\games\zomboid\PZ-Server-Portable",
            @"E:\PZ\Zomboid",
            lastIni: @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server\777.ini");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid",
                @"C:\games\zomboid\PZ-Server-Portable\Zomboid\Server"));

        Assert.Equal(@"E:\PZ\Zomboid", result.DataPath);
        Assert.Equal(ServerDataPathSource.ExplicitDataPath, result.Source);
        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result.SuggestedDataPath);
        Assert.Equal(ServerDataPathConflict.ExplicitPathMissing, result.Conflict);
        Assert.False(result.MatchesAuto);
    }

    [Fact]
    public void ResolveConfigured_AutoUsesSelectedBatCachedirOverPortableFolder()
    {
        string root = TempRoot();
        string customData = Path.Combine(root, "CustomData");
        string portableData = Path.Combine(root, "Zomboid");
        CreateDataRoot(customData);
        CreateDataRoot(portableData);
        File.WriteAllText(
            Path.Combine(root, "MyStart.bat"),
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0CustomData\" -servername test\n");

        AppConfig config = Config(root, startBat: "MyStart.bat");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(config);

        Assert.Equal(customData, result.DataPath);
        Assert.Equal(ServerDataPathSource.StartBat, result.Source);
        Assert.True(result.IsAuto);
        Assert.True(result.DataPathExists);
    }

    [Fact]
    public void ResolveConfigured_AutoUsesSiblingZomboidForNestedServerFolder()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable";
        string serverPath = Path.Combine(root, "server");
        string dataPath = Path.Combine(root, "Zomboid");
        AppConfig config = Config(serverPath);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(dataPath, result.DataPath);
        Assert.Equal(ServerDataPathSource.SiblingServerPath, result.Source);
        Assert.True(result.IsAuto);
    }

    [Fact]
    public void ResolveConfigured_AutoRequiresDataMarkers()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable";
        string portable = Path.Combine(root, "Zomboid");
        AppConfig config = Config(root);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(portable));

        Assert.Null(result.DataPath);
        Assert.Equal(ServerDataPathSource.None, result.Source);
        Assert.True(result.IsAuto);
        Assert.Equal(ServerDataPathConflict.None, result.Conflict);
    }

    [Fact]
    public void ResolveConfigured_KeepsInstallFolderOverrideButSuggestsDetectedData()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable";
        string installPath = Path.Combine(root, "server");
        string dataPath = Path.Combine(root, "Zomboid");
        AppConfig config = Config(root, installPath);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(installPath, dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(installPath, result.DataPath);
        Assert.Equal(ServerDataPathSource.ExplicitDataPath, result.Source);
        Assert.False(result.IsAuto);
        Assert.Equal(ServerDataPathConflict.ExplicitPathLooksLikeInstallFolder, result.Conflict);
        Assert.Equal(dataPath, result.SuggestedDataPath);
        Assert.Equal(ServerDataPathSource.PortableServerPath, result.SuggestedSource);
    }

    [Fact]
    public void ResolveConfigured_AutoUsesPortableFolderWhenInstallOverrideIsCleared()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable";
        string installPath = Path.Combine(root, "server");
        string dataPath = Path.Combine(root, "Zomboid");
        AppConfig config = Config(root, installPath);
        config.ZomboidDataPath = string.Empty;

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(installPath, dataPath, Path.Combine(dataPath, "Server")));

        Assert.Equal(dataPath, result.DataPath);
        Assert.Equal(ServerDataPathSource.PortableServerPath, result.Source);
        Assert.True(result.IsAuto);
        Assert.Equal(ServerDataPathConflict.None, result.Conflict);
    }

    [Fact]
    public void ResolveConfigured_DoesNotUseIniFromAnotherServer()
    {
        const string root = @"C:\games\zomboid\PZ-Server-Portable";
        string dataPath = Path.Combine(root, "Zomboid");
        AppConfig config = Config(
            root,
            lastIni: @"D:\OtherServer\Zomboid\Server\other.ini");

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(
            config,
            Existing(
                dataPath,
                Path.Combine(dataPath, "Server"),
                @"D:\OtherServer\Zomboid",
                @"D:\OtherServer\Zomboid\Server"));

        Assert.Equal(dataPath, result.DataPath);
        Assert.Equal(ServerDataPathSource.PortableServerPath, result.Source);
    }

    [Fact]
    public void ResolveConfigured_KeepsExpectedBatFolderWhenItDoesNotExistYet()
    {
        string root = TempRoot();
        string expectedData = Path.Combine(root, "NotCreatedYet");
        File.WriteAllText(
            Path.Combine(root, "Start-Server.bat"),
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0NotCreatedYet\" -servername test\n");

        AppConfig config = Config(root);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(config);

        Assert.Equal(expectedData, result.DataPath);
        Assert.Equal(ServerDataPathSource.StartBat, result.Source);
        Assert.True(result.IsAuto);
        Assert.False(result.DataPathExists);
    }

    [Fact]
    public void ResolveConfigured_ReportsAmbiguousUnselectedBats()
    {
        string root = TempRoot();
        string dataA = Path.Combine(root, "DataA");
        string dataB = Path.Combine(root, "DataB");
        CreateDataRoot(dataA);
        CreateDataRoot(dataB);
        File.WriteAllText(
            Path.Combine(root, "Start-Server.bat"),
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0DataA\" -servername test\n");
        File.WriteAllText(
            Path.Combine(root, "StartServer64.bat"),
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0DataB\" -servername test\n");

        AppConfig config = Config(root);

        ServerDataPathResolution result = ServerDataPathResolver.ResolveConfigured(config);

        Assert.Null(result.DataPath);
        Assert.True(result.IsAuto);
        Assert.Equal(ServerDataPathConflict.AmbiguousAuto, result.Conflict);
    }

    [Fact]
    public void TryGetCachedirFromCommandLine_HandlesQuotedPathWithSpaces()
    {
        const string commandLine =
            "\"C:\\Program Files\\Java\\bin\\java.exe\" -cachedir=\"C:\\Games\\My PZ\\Zomboid\" -servername test";

        string? result = ServerDataPathResolver.TryGetCachedirFromCommandLine(commandLine);

        Assert.Equal(@"C:\Games\My PZ\Zomboid", result);
    }

    [Fact]
    public void TryGetCachedirFromBatText_HandlesSpacesAroundEquals()
    {
        const string batText =
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir = \"%~dp0Zomboid\" -servername test";

        string? result = ServerDataPathResolver.TryGetCachedirFromBatText(
            batText,
            @"C:\games\zomboid\PZ-Server-Portable\Start-Server.bat");

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result);
    }

    [Fact]
    public void TryGetCachedirFromBatText_HandlesCachedirWithoutEquals()
    {
        const string batText =
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir \"%~dp0Zomboid\" -servername test";

        string? result = ServerDataPathResolver.TryGetCachedirFromBatText(
            batText,
            @"C:\games\zomboid\PZ-Server-Portable\Start-Server.bat");

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result);
    }

    [Fact]
    public void TryGetCachedirFromBatText_IgnoresRemAndColonComments()
    {
        const string batText =
            "REM \"%JAVA%\" -cachedir=\"C:\\OldData\" -servername old\n" +
            ":: \"%JAVA%\" -cachedir=\"C:\\OldData2\" -servername old\n" +
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0Zomboid\" -servername test\n";

        string? result = ServerDataPathResolver.TryGetCachedirFromBatText(
            batText,
            @"C:\games\zomboid\PZ-Server-Portable\Start-Server.bat");

        Assert.Equal(@"C:\games\zomboid\PZ-Server-Portable\Zomboid", result);
    }

    [Fact]
    public void TryGetCachedirFromBatText_ReturnsNullForUnresolvedVariables()
    {
        const string batText =
            "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%SOME_VAR%\\Zomboid\" -servername test";

        string? result = ServerDataPathResolver.TryGetCachedirFromBatText(
            batText,
            @"C:\games\zomboid\PZ-Server-Portable\Start-Server.bat");

        Assert.Null(result);
    }
}
