namespace ZomboidManager.Tests;

public class IniManagerStampTests
{
    [Fact]
    public void GetFileStamp_ReturnsEmpty_WhenFileMissing()
    {
        string root = Path.Combine(Path.GetTempPath(), "zm-ini-stamp-tests", Guid.NewGuid().ToString("N"));
        string path = Path.Combine(root, "servertest.ini");

        Assert.Equal(string.Empty, IniManager.GetFileStamp(path));
    }

    [Fact]
    public void GetFileStamp_ChangesWhenFileContentLengthChanges()
    {
        string root = Path.Combine(Path.GetTempPath(), "zm-ini-stamp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "servertest.ini");
            File.WriteAllText(path, "MaxPlayers=32\n");
            string before = IniManager.GetFileStamp(path);

            File.WriteAllText(path, "MaxPlayers=32\nMods=ModA\n");
            string after = IniManager.GetFileStamp(path);

            Assert.NotEqual(string.Empty, before);
            Assert.NotEqual(before, after);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
