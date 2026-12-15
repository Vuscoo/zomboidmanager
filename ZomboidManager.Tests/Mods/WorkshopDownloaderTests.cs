using System.Diagnostics;

namespace ZomboidManager.Tests;

public class WorkshopDownloaderTests
{
    [Fact]
    public void IsProcessAlive_ReturnsFalse_WhenNoProcessId()
    {
        Assert.False(WorkshopDownloader.IsProcessAlive(null, null));
    }

    [Fact]
    public void IsProcessAlive_ReturnsTrue_ForCurrentProcessWithMatchingStartTime()
    {
        using Process current = Process.GetCurrentProcess();

        Assert.True(WorkshopDownloader.IsProcessAlive(
            current.Id,
            current.StartTime.ToUniversalTime()));
    }

    [Fact]
    public void IsProcessAlive_ReturnsFalse_WhenStartTimeDoesNotMatch()
    {
        using Process current = Process.GetCurrentProcess();

        Assert.False(WorkshopDownloader.IsProcessAlive(
            current.Id,
            current.StartTime.ToUniversalTime().AddHours(-1)));
    }

    [Fact]
    public void IsProcessAlive_ReturnsFalse_WhenProcessDoesNotExist()
    {
        Assert.False(WorkshopDownloader.IsProcessAlive(int.MaxValue, null));
    }

    [Fact]
    public void BuildArguments_UsesProjectZomboidWorkshopAppAndValidatedId()
    {
        string arguments = WorkshopDownloader.BuildArguments("3811483602");

        Assert.Equal(
            "+login anonymous +workshop_download_item 108600 3811483602 +quit",
            arguments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123;456")]
    [InlineData("123 456")]
    [InlineData("-123")]
    public void BuildArguments_RejectsInvalidWorkshopIds(string workshopId)
    {
        Assert.Throws<ArgumentException>(() => WorkshopDownloader.BuildArguments(workshopId));
    }

    [Fact]
    public void ResolveContentPath_UsesSteamCmdLibraryWorkshopFolder()
    {
        string steamCmd = Path.Combine("C:", "steamcmd", "steamcmd.exe");

        string? contentPath = WorkshopDownloader.ResolveContentPath(steamCmd, "3811483602");

        Assert.Equal(
            Path.Combine("C:", "steamcmd", "steamapps", "workshop", "content", "108600", "3811483602"),
            contentPath);
    }

    [Fact]
    public void FindInstalledModInfoFiles_FindsNestedModInfoFiles()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "zm-downloader-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string modInfo = Path.Combine(root, "mods", "TestMod", "42", "mod.info");
            Directory.CreateDirectory(Path.GetDirectoryName(modInfo)!);
            File.WriteAllText(modInfo, "id=TestMod\nname=Test Mod\n");

            IReadOnlyList<string> files = WorkshopDownloader.FindInstalledModInfoFiles(root);

            Assert.Equal(new[] { modInfo }, files);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
