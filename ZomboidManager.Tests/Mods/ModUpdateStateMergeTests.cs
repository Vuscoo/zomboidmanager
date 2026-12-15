namespace ZomboidManager.Tests;

public class ModUpdateStateMergeTests
{
    [Fact]
    public void Merge_KeepsNewerCurrentTimestamp()
    {
        var merged = ModUpdateStateMerge.Merge(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 },
            new Dictionary<string, long> { ["1"] = 100 });

        Assert.Equal(200, merged["1"]);
    }

    [Fact]
    public void Merge_UsesNewerNextTimestamp()
    {
        var merged = ModUpdateStateMerge.Merge(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 100 },
            new Dictionary<string, long> { ["1"] = 200 });

        Assert.Equal(200, merged["1"]);
    }

    [Fact]
    public void Merge_KeepsConfiguredIdsThatExistInEitherState()
    {
        var merged = ModUpdateStateMerge.Merge(
            new[] { "1", "2" },
            new Dictionary<string, long> { ["1"] = 100 },
            new Dictionary<string, long> { ["2"] = 200 });

        Assert.Equal(100, merged["1"]);
        Assert.Equal(200, merged["2"]);
    }

    [Fact]
    public void Merge_DropsIdsThatAreNoLongerConfigured()
    {
        var merged = ModUpdateStateMerge.Merge(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 100, ["stale"] = 500 },
            new Dictionary<string, long> { ["1"] = 100, ["stale"] = 500 });

        Assert.Single(merged);
        Assert.True(merged.ContainsKey("1"));
    }

    [Fact]
    public void HasPending_ReturnsTrueWhenCurrentTimestampIsBehind()
    {
        Assert.True(ModUpdateStateMerge.HasPending(
            new Dictionary<string, long> { ["1"] = 100 },
            new Dictionary<string, long> { ["1"] = 200 },
            new[] { "1" }));
    }

    [Fact]
    public void HasPending_ReturnsFalseWhenCurrentAlreadyHasTheUpdate()
    {
        Assert.False(ModUpdateStateMerge.HasPending(
            new Dictionary<string, long> { ["1"] = 200 },
            new Dictionary<string, long> { ["1"] = 200 },
            new[] { "1" }));
    }

    [Fact]
    public void HasPending_ReturnsTrueWhenCurrentHasNoTimestamp()
    {
        Assert.True(ModUpdateStateMerge.HasPending(
            new Dictionary<string, long>(),
            new Dictionary<string, long> { ["1"] = 200 },
            new[] { "1" }));
    }

    [Fact]
    public void HasPending_ReturnsFalseWithoutUpdatedIds()
    {
        Assert.False(ModUpdateStateMerge.HasPending(
            new Dictionary<string, long>(),
            new Dictionary<string, long> { ["1"] = 200 },
            Array.Empty<string>()));
    }
}
