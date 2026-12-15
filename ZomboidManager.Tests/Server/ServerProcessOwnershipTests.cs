namespace ZomboidManager.Tests;

public class ServerProcessOwnershipTests
{
    private const string ServerDir = @"C:\PZ-Server";
    private const string BatPath = @"C:\PZ-Server\StartServer64.bat";

    [Fact]
    public void IsOwnedByThisServer_MatchesImageUnderServerDirectory()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            @"C:\PZ-Server\jre64\bin\java.exe",
            null,
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsForeignPzServer()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\PZ-Second\jre64\bin\java.exe",
            @"java -cp C:\PZ-Second zombie.network.GameServer",
            @"C:\PZ-Second\jre64\bin\java.exe",
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsSiblingDirectoryWithSharedPrefix()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\PZ-Server-2\jre64\bin\java.exe",
            null,
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsSiblingServerInCommandLine()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"java -cp C:\PZ-Server-2 zombie.network.GameServer",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesImageUnderBatDirectory()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            @"C:\PZ-Launcher\jre64\bin\java.exe",
            null,
            null,
            null,
            @"C:\PZ-Launcher\StartServer64.bat"));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesConfiguredBatInCommandLine()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"cmd.exe /c C:\PZ-Server\StartServer64.bat",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsForeignBatInCommandLine()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"cmd.exe /c C:\PZ-Second\StartServer64.bat",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_WithoutContextOwnsNothing()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\PZ-Server\jre64\bin\java.exe",
            @"java -cp C:\PZ-Server zombie.network.GameServer",
            null,
            null,
            null));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsPartialBatNameInsideForeignPath()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"cmd.exe /c C:\Other\MyStartServer64.bat",
            null,
            null,
            "StartServer64.bat"));
    }

    [Fact]
    public void SetServerContext_NewFolderWithoutLauncherDropsOldBat()
    {
        var manager = new ServerProcessManager();
        manager.SetServerContext(@"C:\PZ-Old", "StartServer64.bat");
        Assert.Equal(@"C:\PZ-Old\StartServer64.bat", manager.ConfiguredContext.StartBatPath);

        manager.SetServerContext(@"C:\PZ-New", "");
        Assert.Equal(@"C:\PZ-New", manager.ConfiguredContext.ServerDirectory);
        Assert.Null(manager.ConfiguredContext.StartBatPath);
    }

    [Fact]
    public void SetServerContext_EmptyPathsClearPreviousContext()
    {
        var manager = new ServerProcessManager();
        manager.SetServerContext(@"C:\PZ-Old", @"C:\PZ-Old\StartServer64.bat");

        manager.SetServerContext("", "");
        Assert.Null(manager.ConfiguredContext.ServerDirectory);
        Assert.Null(manager.ConfiguredContext.StartBatPath);
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_MatchesConfiguredBat()
    {
        Assert.True(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c C:\PZ-Server\StartServer64.bat",
            BatPath,
            ServerDir));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_RejectsForeignStartServer()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c C:\PZ-Second\StartServer64.bat",
            BatPath,
            ServerDir));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_RejectsSiblingDirectory()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c C:\PZ-Server-2\StartServer64.bat",
            BatPath,
            ServerDir));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_WithoutContextMatchesNothing()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c StartServer64.bat",
            null,
            null));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_RejectsPartialBatNameInsideForeignPath()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c C:\Other\MyStartServer64.bat",
            "StartServer64.bat",
            null));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsQuotedSiblingPathWithSpace()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"java -cp ""C:\PZ-Server Backup\mods"" zombie.network.GameServer",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsParentTraversalIntoAnotherServer()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"java -cp ""C:\PZ-Server\..\PZ-Second\mods"" zombie.network.GameServer",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesExactServerDirectoryInCommandLine()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"java -cp C:\PZ-Server zombie.network.GameServer",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesClasspathWildcardUnderServerDirectory()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"java -cp ""C:\PZ-Server\lib\*"" zombie.network.GameServer",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesOptionPathUnderServerDirectory()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"java -Dfoo=C:\PZ-Server zombie.network.GameServer",
            null,
            ServerDir,
            BatPath));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsForeignServerUnderExternalBatDirectory()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\Launch\OtherServer\java.exe",
            null,
            null,
            @"D:\PZ-A",
            @"C:\Launch\StartServer.bat"));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesOwnImageUnderConfiguredDirectoryWithExternalBat()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            @"D:\PZ-A\java.exe",
            null,
            null,
            @"D:\PZ-A",
            @"C:\Launch\StartServer.bat"));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsDriveRootAsServerDirectory()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\Other\java.exe",
            null,
            null,
            @"C:\",
            null));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsForeignImageUnderDriveRootBatDirectory()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\Other\java.exe",
            null,
            null,
            null,
            @"C:\StartServer64.bat"));
    }

    [Fact]
    public void IsOwnedByThisServer_MatchesExactBatAtDriveRoot()
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            null,
            @"cmd.exe /c C:\StartServer64.bat",
            null,
            null,
            @"C:\StartServer64.bat"));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_RejectsQuotedSiblingWithSpace()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c ""C:\PZ-Server Backup\StartServer64.bat""",
            BatPath,
            ServerDir));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_RejectsParentTraversal()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /c ""C:\PZ-Server\..\PZ-Second\StartServer64.bat""",
            BatPath,
            ServerDir));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_MatchesDoubleQuotedBat()
    {
        Assert.True(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /s /c """"C:\PZ-Server\StartServer64.bat""""",
            BatPath,
            ServerDir));
    }

    [Theory]
    [InlineData(@"cmd.exe /s /c """"C:\PZ Server\StartServer64.bat""""")]
    [InlineData(@"cmd.exe /c """"C:\PZ Server\StartServer64.bat"" """)]
    [InlineData(@"cmd.exe /s /c """"C:\PZ Server\StartServer64_nosteam.bat""""")]
    public void IsOurServerConsoleCommandLine_MatchesDoubleQuotedPathWithSpaces(string commandLine)
    {
        Assert.True(ServerProcessManager.IsOurServerConsoleCommandLine(
            commandLine,
            @"C:\PZ Server\StartServer64.bat",
            @"C:\PZ Server"));
    }

    [Fact]
    public void IsOurServerConsoleCommandLine_RejectsDoubleQuotedSiblingWithSpace()
    {
        Assert.False(ServerProcessManager.IsOurServerConsoleCommandLine(
            @"cmd.exe /s /c """"C:\PZ-Server Backup\StartServer64.bat""""",
            BatPath,
            ServerDir));
    }

    [Theory]
    [InlineData(@"java -cp ""java/;C:\PZ-Server\java\projectzomboid.jar"" zombie.network.GameServer")]
    [InlineData(@"java -cp ""C:\libs\a.jar;C:\PZ-Server\java\projectzomboid.jar"" zombie.network.GameServer")]
    [InlineData(@"java -cp ""C:\libs\*;C:\PZ-Server\lib\*"" zombie.network.GameServer")]
    public void IsOwnedByThisServer_MatchesLaterEntryOfQuotedClasspath(string commandLine)
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            null,
            commandLine,
            null,
            ServerDir,
            BatPath));
    }

    [Theory]
    [InlineData(@"C:\jre64\bin\java.exe", null)]
    [InlineData(null, @"C:\jre64\bin\javaw.exe")]
    [InlineData(@"C:\jre\bin\java.exe", null)]
    public void IsOwnedByThisServer_MatchesBundledJavaOfServerAtDriveRoot(
        string? imagePath,
        string? executablePath)
    {
        Assert.True(ServerProcessManager.IsOwnedByThisServer(
            imagePath,
            null,
            executablePath,
            @"C:\",
            @"C:\StartServer64.bat"));
    }

    [Fact]
    public void IsOwnedByThisServer_RejectsNestedServerBelowDriveRootServer()
    {
        Assert.False(ServerProcessManager.IsOwnedByThisServer(
            @"C:\PZ-Second\jre64\bin\java.exe",
            null,
            null,
            @"C:\",
            @"C:\StartServer64.bat"));
    }

    [Fact]
    public void SetLaunchContext_KeepsConfiguredServerDirectory()
    {
        var manager = new ServerProcessManager();
        manager.SetServerContext(@"D:\PZ-A", @"C:\Launch\StartServer.bat");

        manager.SetLaunchContext(@"C:\Launch", @"C:\Launch\StartServer.bat");

        Assert.Equal(@"D:\PZ-A", manager.ConfiguredContext.ServerDirectory);
        Assert.Equal(@"C:\Launch\StartServer.bat", manager.ConfiguredContext.StartBatPath);
    }

    [Fact]
    public void SetLaunchContext_UsesLaunchDirectoryWithoutConfiguration()
    {
        var manager = new ServerProcessManager();

        manager.SetLaunchContext(@"C:\Launch", @"C:\Launch\StartServer.bat");

        Assert.Equal(@"C:\Launch", manager.ConfiguredContext.ServerDirectory);
        Assert.Equal(@"C:\Launch\StartServer.bat", manager.ConfiguredContext.StartBatPath);
    }
}
