using System.Reflection;
using System.Windows.Forms;

namespace ZomboidManager.Tests;

public class TrayNotificationTests
{
    /// <summary>The silent notification needs these WinForms internals; without them Windows plays its own sound again.</summary>
    [Theory]
    [InlineData("_window")]
    [InlineData("_id")]
    public void NotifyIcon_StillHasTheFieldsForSilentNotifications(string field) =>
        Assert.NotNull(typeof(NotifyIcon).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic));
}
