namespace ZomboidManager.Tests;

public class WindowsAutostartTests
{
    [Fact]
    public void Command_QuotesPathWithSpaces_AndCanBeReadBack()
    {
        const string exe = @"C:\My Servers\ZomboidManager.exe";
        string command = WindowsAutostart.BuildCommand(exe);

        Assert.Equal("\"C:\\My Servers\\ZomboidManager.exe\" --autostart", command);
        Assert.Equal(exe, WindowsAutostart.ParseExePath(command));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("C:\\other.exe --x")]
    [InlineData("\"unterminated")]
    public void ParseExePath_IgnoresForeignCommands(string? command) =>
        Assert.Null(WindowsAutostart.ParseExePath(command));

    [Fact]
    public void IsAutostartLaunch_NeedsTheArgument()
    {
        Assert.True(WindowsAutostart.IsAutostartLaunch(["app.exe", "--AUTOSTART"]));
        Assert.False(WindowsAutostart.IsAutostartLaunch(["app.exe"]));
    }
}
