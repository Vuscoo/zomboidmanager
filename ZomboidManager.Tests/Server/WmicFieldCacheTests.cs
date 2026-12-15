namespace ZomboidManager.Tests;

public class WmicFieldCacheTests
{
    private static readonly DateTime Origin = new(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void GetOrProbe_ReusesSuccessfulResultForSameProcess()
    {
        var cache = new WmicFieldCache();
        int probes = 0;

        WmicFieldResult first = cache.GetOrProbe(123, "CommandLine", Origin, Origin, () =>
        {
            probes++;
            return new WmicFieldResult("first", false);
        });
        WmicFieldResult second = cache.GetOrProbe(123, "CommandLine", Origin, Origin.AddSeconds(1), () =>
        {
            probes++;
            return new WmicFieldResult("second", false);
        });

        Assert.Equal(new WmicFieldResult("first", false), first);
        Assert.Equal(first, second);
        Assert.Equal(1, probes);
    }

    [Fact]
    public void GetOrProbe_ReprobesWhenProcessStartTimeChanges()
    {
        var cache = new WmicFieldCache();
        int probes = 0;
        DateTime replacementStart = Origin.AddMinutes(1);

        cache.GetOrProbe(123, "CommandLine", Origin, Origin, () =>
        {
            probes++;
            return new WmicFieldResult("old process", false);
        });
        WmicFieldResult replacement = cache.GetOrProbe(
            123,
            "CommandLine",
            replacementStart,
            replacementStart,
            () =>
            {
                probes++;
                return new WmicFieldResult("replacement process", false);
            });

        Assert.Equal("replacement process", replacement.Value);
        Assert.Equal(2, probes);
    }

    [Fact]
    public void GetOrProbe_CachesSuccessfulNullResult()
    {
        var cache = new WmicFieldCache();
        int probes = 0;

        WmicFieldResult first = cache.GetOrProbe(123, "ExecutablePath", Origin, Origin, () =>
        {
            probes++;
            return new WmicFieldResult(null, false);
        });
        WmicFieldResult second = cache.GetOrProbe(123, "ExecutablePath", Origin, Origin.AddHours(1), () =>
        {
            probes++;
            return new WmicFieldResult("must not be used", false);
        });

        Assert.False(first.Failed);
        Assert.Null(first.Value);
        Assert.Equal(first, second);
        Assert.Equal(1, probes);
    }

    [Fact]
    public void GetOrProbe_ReprobesFailureOnlyAfterRetryWindow()
    {
        var cache = new WmicFieldCache(TimeSpan.FromSeconds(10));
        int probes = 0;

        WmicFieldResult initial = cache.GetOrProbe(123, "CommandLine", Origin, Origin, () =>
        {
            probes++;
            return new WmicFieldResult(null, true);
        });
        WmicFieldResult cached = cache.GetOrProbe(123, "CommandLine", Origin, Origin.AddSeconds(5), () =>
        {
            probes++;
            return new WmicFieldResult(null, true);
        });
        WmicFieldResult retried = cache.GetOrProbe(123, "CommandLine", Origin, Origin.AddSeconds(10), () =>
        {
            probes++;
            return new WmicFieldResult("recovered", false);
        });

        Assert.True(initial.Failed);
        Assert.Equal(initial, cached);
        Assert.Equal("recovered", retried.Value);
        Assert.Equal(2, probes);
    }

    [Fact]
    public void GetOrProbe_UpdatesCachedValueAfterFailureThenSuccess()
    {
        var cache = new WmicFieldCache(TimeSpan.FromSeconds(10));
        int probes = 0;

        cache.GetOrProbe(123, "CommandLine", Origin, Origin, () =>
        {
            probes++;
            return new WmicFieldResult(null, true);
        });
        WmicFieldResult recovered = cache.GetOrProbe(123, "CommandLine", Origin, Origin.AddSeconds(10), () =>
        {
            probes++;
            return new WmicFieldResult("recovered command", false);
        });
        WmicFieldResult cached = cache.GetOrProbe(123, "CommandLine", Origin, Origin.AddMinutes(1), () =>
        {
            probes++;
            return new WmicFieldResult("must not be used", false);
        });

        Assert.Equal("recovered command", recovered.Value);
        Assert.Equal(recovered, cached);
        Assert.Equal(2, probes);
    }

    [Fact]
    public void GetOrProbe_ClearsCacheWhenCapacityExceededButKeepsWorking()
    {
        var cache = new WmicFieldCache();
        for (int pid = 0; pid < 128; pid++)
        {
            cache.GetOrProbe(pid, "CommandLine", Origin, Origin, () =>
                new WmicFieldResult("existing", false));
        }

        int probes = 0;
        cache.GetOrProbe(500, "CommandLine", Origin, Origin, () =>
        {
            probes++;
            return new WmicFieldResult("new entry", false);
        });
        WmicFieldResult cached = cache.GetOrProbe(500, "CommandLine", Origin, Origin.AddSeconds(1), () =>
        {
            probes++;
            return new WmicFieldResult("must not be used", false);
        });

        Assert.Equal("new entry", cached.Value);
        Assert.Equal(1, probes);

        int oldProbes = 0;
        cache.GetOrProbe(0, "CommandLine", Origin, Origin.AddSeconds(1), () =>
        {
            oldProbes++;
            return new WmicFieldResult("existing", false);
        });
        Assert.Equal(1, oldProbes);
    }

    [Fact]
    public void GetOrProbe_ExpiresUnknownStartTimeEntryAfterRetryWindow()
    {
        var cache = new WmicFieldCache(TimeSpan.FromSeconds(10));
        int probes = 0;
        DateTime unknownStart = DateTime.MinValue;

        cache.GetOrProbe(123, "CommandLine", unknownStart, unknownStart, () =>
        {
            probes++;
            return new WmicFieldResult("first", false);
        });
        WmicFieldResult cached = cache.GetOrProbe(
            123,
            "CommandLine",
            unknownStart,
            unknownStart.AddSeconds(5),
            () =>
            {
                probes++;
                return new WmicFieldResult("second", false);
            });
        WmicFieldResult refreshed = cache.GetOrProbe(
            123,
            "CommandLine",
            unknownStart,
            unknownStart.AddSeconds(10),
            () =>
            {
                probes++;
                return new WmicFieldResult("second", false);
            });

        Assert.Equal("first", cached.Value);
        Assert.Equal("second", refreshed.Value);
        Assert.Equal(2, probes);
    }
}
