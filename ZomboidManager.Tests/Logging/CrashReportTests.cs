namespace ZomboidManager.Tests;

public class CrashReportTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 18, 0, 0, DateTimeKind.Utc);

    private static readonly ModWorkshopCandidate CarMod =
        new("CarMod", "123456", "Car Mod", ModMetadataSource.WorkshopContent, "path");

    private static string Error(string text) =>
        $"[12-08-26 20:34:37.671] ERROR: General      f:0 st:0> {text}";

    private static CrashReport Build(string[] lines, string[]? java = null) =>
        CrashReportBuilder.Build(Now, 1, "log.txt", lines, java ?? [], [CarMod]);

    [Fact]
    public void Suspects_AreReadFromLuaStacksAndWorkshopPaths_MostErrorsFirst()
    {
        CrashReport report = Build(
        [
            Error("Other failed"),
            "\tfunction: run -- file: B.lua line # 2 | MOD: Other Mod",
            Error("Car failed"),
            "\tfunction: init -- file: A.lua line # 12 | MOD: Car Mod",
            "\tfunction: boot -- file: A.lua line # 30 | MOD: Car Mod",
            Error("Cannot read D:\\steamapps\\workshop\\content\\108600\\123456\\mods\\x.lua")
        ]);

        Assert.Equal(
            [new CrashSuspect("Car Mod", "123456", 2), new CrashSuspect("Other Mod", "", 1)],
            report.Suspects);
        Assert.Contains("Cannot read", report.Errors[0]);
        Assert.Equal(3, report.Errors.Count);
        Assert.Equal("", report.Cause);
    }

    [Theory]
    [InlineData("java.lang.OutOfMemoryError: Java heap space", "memory")]
    [InlineData("java.net.BindException: Address already in use", "port")]
    [InlineData("Something else", "")]
    public void KnownCauses_AreNamed(string text, string cause) =>
        Assert.Equal(cause, Build([Error(text)]).Cause);

    [Fact]
    public void JavaCrashFile_NamesTheFailingLibrary()
    {
        CrashReport report = Build([], ["# EXCEPTION_ACCESS_VIOLATION", "# Problematic frame:", "# C  [nvoglv64.dll+0x1]"]);
        Assert.Equal("java", report.Cause);
        Assert.Equal(["Java: C  [nvoglv64.dll+0x1]"], report.Errors);
    }

    [Fact]
    public void RepeatedErrors_AreShownOnce()
    {
        CrashReport report = Build(Enumerable.Range(0, 20).Select(i => Error("Error " + i % 8)).ToArray());
        Assert.Equal(CrashReportBuilder.MaxErrors, report.Errors.Count);
        Assert.Equal(report.Errors.Count, report.Errors.Distinct().Count());
        Assert.Empty(Build([]).Errors);
    }

    [Fact]
    public void Store_KeepsTheReportUntilItIsDeleted()
    {
        string path = Path.Combine(Path.GetTempPath(), "zm-crash-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new CrashReportStore(path);
        try
        {
            Assert.Null(store.Load());
            store.Save(Build([Error("Boom")]));
            Assert.Equal(Now, store.Load()!.TimeUtc);
            Assert.Contains("Boom", Assert.Single(store.Load()!.Errors));
            File.WriteAllText(path, "{ broken");
            Assert.Null(store.Load());
            store.Delete();
            Assert.False(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
