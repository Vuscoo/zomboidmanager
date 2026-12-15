namespace ZomboidManager.Tests;

public class AppConfigCloneTests
{
    [Fact]
    public void CloneForSave_KeepsTopLevelValuesIndependent()
    {
        var config = new AppConfig
        {
            Announce10MinBeforeRestart = true,
            Announce5MinBeforeRestart = false,
            ServerPath = @"C:\PZ"
        };

        AppConfig clone = config.CloneForSave();
        clone.Announce10MinBeforeRestart = false;
        clone.ServerPath = @"D:\PZ";

        Assert.True(config.Announce10MinBeforeRestart);
        Assert.Equal(@"C:\PZ", config.ServerPath);
    }
}
