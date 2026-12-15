namespace ZomboidManager.Tests;

public class RconResponseTests
{
    [Theory]
    [InlineData("World saved", true)]
    [InlineData("save complete", true)]
    [InlineData("Save completed", true)]
    [InlineData("Save successful", true)]
    [InlineData("Saved successfully", true)]
    [InlineData("successfully saved", true)]
    [InlineData("World saved.", true)]
    [InlineData("Saved.", true)]
    [InlineData("Not saved", false)]
    [InlineData("Unsaved changes", false)]
    [InlineData("Not successfully saved", false)]
    [InlineData("Unsuccessfully saved", false)]
    [InlineData("Save completed with error", false)]
    [InlineData("World saved with errors", false)]
    [InlineData("Save completed with errors", false)]
    [InlineData("Save failed: not saved", false)]
    [InlineData("Saving...", false)]
    [InlineData("save", false)]
    [InlineData("RCON error: auth failed", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSaveConfirmed_RequiresExplicitSaveAcknowledgement(string? response, bool expected)
    {
        Assert.Equal(expected, RconResponse.IsSaveConfirmed(response));
    }

    [Theory]
    [InlineData("Players connected (0)", true)]
    [InlineData("World saved", true)]
    [InlineData("RCON error: no connection", false)]
    [InlineData("", false)]
    public void IsSuccess_RejectsTransportAndAuthErrors(string? response, bool expected)
    {
        Assert.Equal(expected, RconResponse.IsSuccess(response));
    }
}
