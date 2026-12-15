namespace ZomboidManager.Tests;

public class SteamCmdLocatorTests
{
    [Fact]
    public void Resolve_PrefersConfiguredPath_WhenItExists()
    {
        string root = CreateTempRoot();
        try
        {
            string configured = Path.Combine(root, "custom", "steamcmd.exe");
            string fallback = Path.Combine(root, "fallback", "steamcmd.exe");
            CreateFile(configured);
            CreateFile(fallback);

            string? resolved = SteamCmdLocator.Resolve(configured, new[] { fallback });

            Assert.Equal(configured, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Resolve_FallsBackToFirstExistingCandidate_WhenConfiguredPathIsMissing()
    {
        string root = CreateTempRoot();
        try
        {
            string missing = Path.Combine(root, "missing", "steamcmd.exe");
            string existing = Path.Combine(root, "managed", "steamcmd.exe");
            string later = Path.Combine(root, "later", "steamcmd.exe");
            CreateFile(existing);
            CreateFile(later);

            string? resolved = SteamCmdLocator.Resolve(missing, new[] { null, "", existing, later });

            Assert.Equal(existing, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Resolve_ReturnsNull_WhenNoCandidateExists()
    {
        string root = CreateTempRoot();
        try
        {
            string missing = Path.Combine(root, "missing", "steamcmd.exe");
            string alsoMissing = Path.Combine(root, "also-missing", "steamcmd.exe");

            string? resolved = SteamCmdLocator.Resolve(missing, new[] { alsoMissing });

            Assert.Null(resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("_steamcmd")]
    [InlineData("steamcmd")]
    public void Resolve_FindsSteamCmdInsideConfiguredServerFolder(string subfolder)
    {
        string root = CreateTempRoot();
        try
        {
            string server = Path.Combine(root, "server");
            string expected = subfolder.Length == 0
                ? Path.Combine(server, "steamcmd.exe")
                : Path.Combine(server, subfolder, "steamcmd.exe");
            CreateFile(expected);

            string? resolved = SteamCmdLocator.Resolve(null, server);

            Assert.Equal(expected, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Resolve_PrefersConfiguredPathOverServerFolder()
    {
        string root = CreateTempRoot();
        try
        {
            string configured = Path.Combine(root, "custom", "steamcmd.exe");
            string serverExe = Path.Combine(root, "server", "_steamcmd", "steamcmd.exe");
            CreateFile(configured);
            CreateFile(serverExe);

            string? resolved = SteamCmdLocator.Resolve(configured, Path.Combine(root, "server"));

            Assert.Equal(configured, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Resolve_SkipsManagedExecutable_WithoutReadyMarker()
    {
        string root = CreateTempRoot();
        try
        {
            string managedDirectory = Path.Combine(root, "managed");
            string managed = Path.Combine(managedDirectory, "steamcmd.exe");
            string later = Path.Combine(root, "later", "steamcmd.exe");
            CreateFile(managed);
            CreateFile(later);

            Assert.Null(SteamCmdLocator.Resolve(null, new[] { managed }, managedDirectory));
            Assert.Equal(later, SteamCmdLocator.Resolve(null, new[] { managed, later }, managedDirectory));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Resolve_SkipsConfiguredManagedExecutable_WithoutReadyMarker()
    {
        string root = CreateTempRoot();
        try
        {
            string managedDirectory = Path.Combine(root, "managed");
            string managed = Path.Combine(managedDirectory, "steamcmd.exe");
            CreateFile(managed);

            Assert.Null(SteamCmdLocator.Resolve(managed, Array.Empty<string>(), managedDirectory));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Resolve_UsesManagedExecutable_AfterReadyMarkerIsWritten()
    {
        string root = CreateTempRoot();
        try
        {
            string managedDirectory = Path.Combine(root, "managed");
            string managed = Path.Combine(managedDirectory, "steamcmd.exe");
            CreateFile(managed);
            CreateFile(Path.Combine(managedDirectory, SteamCmdInstaller.ReadyMarkerFileName));

            Assert.Equal(managed, SteamCmdLocator.Resolve(null, new[] { managed }, managedDirectory));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void DefaultCandidates_PutServerFolderBeforeManagedInstall()
    {
        string server = Path.Combine("C:", "server");

        IReadOnlyList<string> candidates = SteamCmdLocator.DefaultCandidates(server);

        Assert.Equal(Path.Combine(server, "steamcmd.exe"), candidates[0]);
        Assert.Equal(Path.Combine(server, "_steamcmd", "steamcmd.exe"), candidates[1]);
        Assert.Equal(Path.Combine(server, "steamcmd", "steamcmd.exe"), candidates[2]);
        Assert.Contains(SteamCmdLocator.ManagedExecutablePath, candidates);
    }

    [Fact]
    public void PathCandidates_AppendsSteamCmdExe_AndSkipsBlankEntries()
    {
        IEnumerable<string> candidates = SteamCmdLocator.PathCandidates(@"C:\one;; C:\two ");

        Assert.Equal(
            new[] { @"C:\one\steamcmd.exe", @"C:\two\steamcmd.exe" },
            candidates);
    }

    [Fact]
    public void DefaultCandidates_StartWithTheManagedInstall()
    {
        IReadOnlyList<string> candidates = SteamCmdLocator.DefaultCandidates();

        Assert.Equal(SteamCmdLocator.ManagedExecutablePath, candidates[0]);
    }

    private static string CreateTempRoot()
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "zm-steamcmd-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CreateFile(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "test");
    }
}
