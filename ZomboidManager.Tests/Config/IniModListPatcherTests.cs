using System.Text;

namespace ZomboidManager.Tests;

public class IniModListPatcherTests : IDisposable
{
    private readonly string _root;

    public IniModListPatcherTests()
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            "zm-ini-patcher-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string WriteIni(string content, Encoding? encoding = null)
    {
        string path = Path.Combine(_root, "servertest.ini");
        File.WriteAllText(path, content, encoding ?? new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public void Rearrange_SortsAndRemoves_AndKeepsEverythingElse()
    {
        const string original = "# comment\r\nMods=\\A;\\B;\\C\r\nWorkshopItems=111;222\r\nOther=keep\r\n";
        string path = WriteIni(original);

        string? backup = IniModListPatcher.Rearrange(
            path, ["111", "222"], ["\\A", "\\B", "\\C"], [2, 0], ["222", "999"]);

        Assert.Equal(
            "# comment\r\nMods=\\C;\\A\r\nWorkshopItems=111\r\nOther=keep\r\n",
            File.ReadAllText(path));
        Assert.NotNull(backup);
        Assert.Equal(original, File.ReadAllText(backup));
    }

    [Fact]
    public void Rearrange_CanRemoveEverything()
    {
        string path = WriteIni("Mods=A\nWorkshopItems=111");

        IniModListPatcher.Rearrange(path, ["111"], ["A"], [], ["111"]);

        Assert.Equal("Mods=\nWorkshopItems=", File.ReadAllText(path));
    }

    [Fact]
    public void Rearrange_AddsNewModsAndWorkshopItemsAtRequestedPositions()
    {
        string path = WriteIni("Mods=A;B\nWorkshopItems=111\nOther=keep\n");

        string? backup = IniModListPatcher.Rearrange(
            path,
            ["111"],
            ["A", "B"],
            [0, -1, 1],
            [],
            ["C"],
            ["222"]);

        Assert.NotNull(backup);
        Assert.Equal(
            "Mods=A;C;B\nWorkshopItems=111;222\nOther=keep\n",
            File.ReadAllText(path));
    }

    [Fact]
    public void Rearrange_RejectsInvalidAddedEntriesWithoutWriting()
    {
        string content = "Mods=A\nWorkshopItems=111\n";
        string path = WriteIni(content);

        Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.Rearrange(path, ["111"], ["A"], [-2], [], ["C"]));
        Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.Rearrange(path, ["111"], ["A"], [-1], [], ["Bad;Mod"]));

        Assert.Equal(content, File.ReadAllText(path));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Fact]
    public void Rearrange_DoesNotWrite_WhenNothingChangesOrTheListIsOutdated()
    {
        string path = WriteIni("Mods=A;B\nWorkshopItems=111\n");

        Assert.Null(IniModListPatcher.Rearrange(path, ["111"], ["A", "B"], [0, 1], []));
        Assert.Throws<InvalidOperationException>(() =>
            IniModListPatcher.Rearrange(path, ["111"], ["A"], [0], []));
        Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.Rearrange(path, ["111"], ["A", "B"], [0, 0], []));

        Assert.Equal("Mods=A;B\nWorkshopItems=111\n", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Fact]
    public void AppendMissing_AddsOnlyMissingIdsAndPreservesEverythingElse()
    {
        string path = WriteIni(
            "# comment\nWorkshopItems=111;222\nMods=A;B\nOther=keep\n");

        IniModListPatchResult result = IniModListPatcher.AppendMissing(
            path,
            new[] { "333", "111" },
            new[] { "C", "B" });

        Assert.True(result.Changed);
        Assert.Equal(new[] { "333" }, result.AddedWorkshopIds);
        Assert.Equal(new[] { "C" }, result.AddedModIds);
        Assert.Equal(
            "# comment\nWorkshopItems=111;222;333\nMods=A;B;C\nOther=keep\n",
            File.ReadAllText(path));
    }

    [Fact]
    public void AppendMissing_IsNoOpWhenEverythingIsAlreadyConfigured()
    {
        string content = "WorkshopItems=111;222\nMods=A;B\n";
        string path = WriteIni(content);
        byte[] before = File.ReadAllBytes(path);

        IniModListPatchResult result = IniModListPatcher.AppendMissing(
            path,
            new[] { "111" },
            new[] { "A" });

        Assert.False(result.Changed);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Fact]
    public void AppendMissing_PreservesUtf8BomAndCrlf()
    {
        string path = WriteIni(
            "WorkshopItems=111\r\nMods=A\r\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        IniModListPatcher.AppendMissing(path, new[] { "222" }, new[] { "B" });

        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        string text = File.ReadAllText(path);
        Assert.Contains("WorkshopItems=111;222\r\n", text);
        Assert.Contains("Mods=A;B\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", "", StringComparison.Ordinal));
    }

    [Fact]
    public void AppendMissing_CreatesBackupOnChange()
    {
        string path = WriteIni("WorkshopItems=111\nMods=A\n");

        IniModListPatchResult result = IniModListPatcher.AppendMissing(
            path,
            new[] { "222" },
            Array.Empty<string>());

        Assert.True(result.Changed);
        Assert.Equal(path + ".bak", result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal("WorkshopItems=111\nMods=A\n", File.ReadAllText(result.BackupPath!));
    }

    [Fact]
    public void AppendMissing_ReplacesAnOlderBackupWithThePreviousIniContent()
    {
        string path = WriteIni("WorkshopItems=111\nMods=A\n");
        File.WriteAllText(path + ".bak", "older backup");

        IniModListPatchResult result = IniModListPatcher.AppendMissing(
            path,
            new[] { "222" },
            Array.Empty<string>());

        Assert.True(result.Changed);
        Assert.Equal(
            "WorkshopItems=111\nMods=A\n",
            File.ReadAllText(result.BackupPath!));
    }

    [Fact]
    public void AppendMissing_RefusesDuplicateTargetKeysWithoutTouchingTheFile()
    {
        string content = "WorkshopItems=111\nMods=A\nMods=B\n";
        string path = WriteIni(content);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            IniModListPatcher.AppendMissing(path, new[] { "222" }, new[] { "C" }));

        Assert.Contains("Mods", error.Message, StringComparison.Ordinal);
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void AppendMissing_RejectsUnsafeModIdsWithoutTouchingTheFile()
    {
        string content = "WorkshopItems=111\nMods=A\n";
        string path = WriteIni(content);

        Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.AppendMissing(path, Array.Empty<string>(), new[] { "Bad;Mod" }));
        Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.AppendMissing(path, Array.Empty<string>(), new[] { "Bad\nMod" }));
        Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.AppendMissing(path, new[] { "not-digits" }, Array.Empty<string>()));

        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void AppendMissing_AddsMissingKeysAtTheEnd()
    {
        string path = WriteIni("Other=keep\n");

        IniModListPatchResult result = IniModListPatcher.AppendMissing(
            path,
            new[] { "222" },
            new[] { "B" });

        Assert.True(result.Changed);
        Assert.Equal(
            "Other=keep\nWorkshopItems=222\nMods=B\n",
            File.ReadAllText(path));
    }

    [Fact]
    public void AppendMissing_KeepsEachLinesOriginalEnding()
    {
        string path = WriteIni("WorkshopItems=111\r\nMods=A\nOther=keep\r\n");

        IniModListPatcher.AppendMissing(path, new[] { "222" }, new[] { "B" });

        Assert.Equal(
            "WorkshopItems=111;222\r\nMods=A;B\nOther=keep\r\n",
            File.ReadAllText(path));
    }

    [Fact]
    public void AppendMissing_RefusesAnIdTheFileEncodingCannotRepresent()
    {
        string content = "WorkshopItems=111\nMods=A\n# caf\u00e9\n";
        string path = Path.Combine(_root, "servertest.ini");
        File.WriteAllText(path, content, Encoding.Latin1);

        ArgumentException error = Assert.Throws<ArgumentException>(() =>
            IniModListPatcher.AppendMissing(path, Array.Empty<string>(), new[] { "\u041c\u043e\u0434" }));

        Assert.Contains("encoding", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(content, File.ReadAllText(path, Encoding.Latin1));
    }

    [Fact]
    public void AppendMissing_KeepsExistingSpacingAndDoesNotRewriteUnchangedLines()
    {
        string path = WriteIni("WorkshopItems = 111 ; 222 \nMods= A ;B\n");

        IniModListPatchResult result = IniModListPatcher.AppendMissing(
            path,
            Array.Empty<string>(),
            new[] { "C" });

        Assert.True(result.Changed);
        string text = File.ReadAllText(path);
        Assert.Contains("WorkshopItems = 111 ; 222 \n", text);
        Assert.Contains("Mods= A ;B;C\n", text);
    }

    [Fact]
    public void RemoveDuplicates_KeepsTheFirstEntryAndTheOrder()
    {
        string path = WriteIni("Mods=\\B;\\A;B;\\a\nWorkshopItems=2;1;2\nOther=keep\n");

        Assert.NotNull(IniModListPatcher.RemoveDuplicates(path));
        Assert.Equal("Mods=\\B;\\A\nWorkshopItems=2;1\nOther=keep\n", File.ReadAllText(path));
        Assert.Null(IniModListPatcher.RemoveDuplicates(path));
    }
}
