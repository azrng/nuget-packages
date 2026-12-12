using Azrng.Core.Helpers;
using FluentAssertions;
using Xunit;

namespace Azrng.Core.Test.Helpers;

public class SnowflakeTests
{
    private const int ConfiguredWorkerId = 37;

    static SnowflakeTests()
    {
        Snowflake.ConfigureWorkerId(ConfiguredWorkerId);
    }

    [Fact]
    public void NewId_ShouldGenerateDifferentValues()
    {
        var id1 = Snowflake.NewId();
        var id2 = Snowflake.NewId();

        id2.Should().NotBe(id1);
    }

    [Fact]
    public void ConfigureWorkerId_ShouldEncodeConfiguredWorkerId()
    {
        var id = Snowflake.NewId();

        Snowflake.TryParse(id, out _, out var workerId, out _).Should().BeTrue();
        workerId.Should().Be(ConfiguredWorkerId);
        Snowflake.WorkerId.Should().Be(ConfiguredWorkerId);
    }

    [Fact]
    public void ConfigureWorkerId_ShouldRejectOutOfRangeValues()
    {
        var belowMinimum = () => Snowflake.ConfigureWorkerId(-1);
        var aboveMaximum = () => Snowflake.ConfigureWorkerId(1024);

        belowMinimum.Should().Throw<ArgumentOutOfRangeException>();
        aboveMaximum.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ConfigureWorkerId_ShouldNotAllowChangingAfterIdGeneration()
    {
        Snowflake.NewId();

        var action = () => Snowflake.ConfigureWorkerId(ConfiguredWorkerId + 1);

        action.Should().Throw<InvalidOperationException>();
        Snowflake.ConfigureWorkerId(ConfiguredWorkerId);
    }

    [Fact]
    public void NewId_ShouldIncludeTimestampBits()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);

        var id = Snowflake.NewId();

        id.Should().BeGreaterOrEqualTo(1L << 22);
        Snowflake.TryParse(id, out var time, out _, out _).Should().BeTrue();
        time.Should().BeOnOrAfter(before);
        time.Should().BeOnOrBefore(DateTime.UtcNow.AddSeconds(1));
    }

    [Fact]
    public void TryParse_ShouldReturnReasonableParts()
    {
        var id = Snowflake.NewId();

        var result = Snowflake.TryParse(id, out var time, out var workerId, out var sequence);

        result.Should().BeTrue();
        time.Should().BeAfter(new DateTime(2018, 3, 15));
        workerId.Should().BeGreaterOrEqualTo(0);
        sequence.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public void TryParse_ShouldReturnFalseForInvalidIds()
    {
        var shortIdWithoutTimestamp = (930L << 12) | 1L;

        Snowflake.TryParse(0, out _, out _, out _).Should().BeFalse();
        Snowflake.TryParse(-1, out _, out _, out _).Should().BeFalse();
        Snowflake.TryParse(shortIdWithoutTimestamp, out _, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void NewId_WithSpecifiedTime_ShouldRoundTripTimestamp()
    {
        var time = new DateTime(2024, 1, 1, 0, 0, 0, 123, DateTimeKind.Utc);

        var id = Snowflake.NewId(time);
        var result = Snowflake.TryParse(id, out var parsedTime, out _, out _);

        result.Should().BeTrue();
        parsedTime.Should().Be(time);
    }

    [Fact]
    public void NewId_WithLocalTime_ShouldRoundTripAsUtc()
    {
        var localTime = new DateTime(2024, 1, 1, 8, 0, 0, 123, DateTimeKind.Local);

        var id = Snowflake.NewId(localTime);

        Snowflake.TryParse(id, out var parsedTime, out _, out _).Should().BeTrue();
        parsedTime.Should().Be(localTime.ToUniversalTime());
    }

    [Fact]
    public void NewId_WithUnspecifiedTime_ShouldTreatTimeAsUtc()
    {
        var unspecifiedTime = new DateTime(2024, 1, 1, 0, 0, 0, 123, DateTimeKind.Unspecified);

        var id = Snowflake.NewId(unspecifiedTime);

        Snowflake.TryParse(id, out var parsedTime, out _, out _).Should().BeTrue();
        parsedTime.Should().Be(DateTime.SpecifyKind(unspecifiedTime, DateTimeKind.Utc));
    }

    [Fact]
    public void NewId_WithSpecifiedTime_ShouldGenerateUniqueValuesConcurrently()
    {
        var time = new DateTime(2024, 1, 1, 0, 0, 0, 123, DateTimeKind.Utc);

        var ids = Enumerable.Range(0, 1000)
            .AsParallel()
            .Select(_ => Snowflake.NewId(time))
            .ToArray();

        ids.Distinct().Should().HaveCount(ids.Length);
        foreach (var id in ids)
        {
            Snowflake.TryParse(id, out var parsedTime, out _, out _).Should().BeTrue();
            parsedTime.Should().Be(time);
        }
    }

    [Fact]
    public void NewId_ShouldRemainUniqueWhenSequenceRollsOver()
    {
        var ids = Enumerable.Range(0, 5000)
            .AsParallel()
            .Select(_ => Snowflake.NewId())
            .ToArray();

        ids.Distinct().Should().HaveCount(ids.Length);
    }

    [Fact]
    public void NewId_WithSpecifiedTime_ShouldUseAllSequenceValuesWithoutDuplicates()
    {
        var time = new DateTime(2024, 1, 2, 0, 0, 0, 123, DateTimeKind.Utc);

        var ids = Enumerable.Range(0, 1 << 12)
            .AsParallel()
            .Select(_ => Snowflake.NewId(time))
            .ToArray();

        ids.Distinct().Should().HaveCount(ids.Length);
        foreach (var id in ids)
        {
            Snowflake.TryParse(id, out var parsedTime, out var workerId, out var sequence).Should().BeTrue();
            parsedTime.Should().Be(time);
            workerId.Should().Be(ConfiguredWorkerId);
            sequence.Should().BeInRange(0, 4095);
        }
    }

    [Fact]
    public void NewId_ShouldNotReuseSequenceAfterInterleavedTimestamps()
    {
        var time = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var first = Snowflake.NewId(time);
        for (var i = 0; i < 4095; i++)
            Snowflake.NewId(time.AddMilliseconds(1));

        Assert.NotEqual(first, Snowflake.NewId(time));
    }

    [Fact]
    public void NewId_ShouldAdvanceAndSkipPreviouslyAllocatedSlots()
    {
        var start = new DateTime(2022, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var adjacent = Snowflake.NewId(start.AddMilliseconds(1));
        var ids = Enumerable.Range(0, 8193).AsParallel().Select(_ => Snowflake.NewId(start)).ToArray();

        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.DoesNotContain(adjacent, ids);
        var timestamps = ids.Select(id =>
        {
            Assert.True(Snowflake.TryParse(id, out var time, out var worker, out _));
            Assert.Equal(ConfiguredWorkerId, worker);
            return time;
        }).ToArray();
        Assert.Equal(4096, timestamps.Count(t => t == start));
        Assert.Equal(4095, timestamps.Count(t => t == start.AddMilliseconds(1)));
        Assert.Equal(2, timestamps.Count(t => t == start.AddMilliseconds(2)));
        Assert.DoesNotContain(Snowflake.NewId(start.AddMilliseconds(2)), ids);
    }

    [Fact]
    public void NewId_ShouldNotReuseRealtimeSlots()
    {
        var realtime = Snowflake.NewId();
        Assert.True(Snowflake.TryParse(realtime, out var time, out _, out _));
        var ids = Enumerable.Range(0, 4096).Select(_ => Snowflake.NewId(time)).ToArray();
        Assert.DoesNotContain(realtime, ids);
        Assert.DoesNotContain(Snowflake.NewId(), ids);
    }

    [Fact]
    public void NewId_ShouldRejectReservedZeroTimestamp()
    {
        var epoch = new DateTime(2018, 3, 15, 0, 0, 0, DateTimeKind.Utc);
        Assert.Throws<ArgumentOutOfRangeException>(() => Snowflake.NewId(epoch));
        Assert.Throws<ArgumentOutOfRangeException>(() => Snowflake.NewId(epoch.AddTicks(9999)));
    }

    [Fact]
    public void NewId_ShouldNeverWrapPastMaximumTimestamp()
    {
        var last = new DateTime(2018, 3, 15, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds((1L << 41) - 1);
        for (var i = 0; i < 4096; i++)
            Assert.True(Snowflake.TryParse(Snowflake.NewId(last), out _, out _, out _));
        Assert.Throws<InvalidOperationException>(() => Snowflake.NewId(last));
    }

    [Fact]
    public void NewId_WithSpecifiedTime_ShouldRejectTimeBeforeStartTimestamp()
    {
        var time = new DateTime(2018, 3, 14, 23, 59, 59, DateTimeKind.Utc);

        var action = () => Snowflake.NewId(time);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void NewId_WithSpecifiedTime_ShouldRejectTimeOutsideTimestampRange()
    {
        var time = new DateTime(2090, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var action = () => Snowflake.NewId(time);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    #region 默认 WorkerId 派生

    [Fact]
    public void DeriveDefaultWorkerId_ShouldBeStableWithinProcess()
    {
        var first = Snowflake.DeriveDefaultWorkerId();
        var second = Snowflake.DeriveDefaultWorkerId();

        first.Should().Be(second);
    }

    [Fact]
    public void DeriveDefaultWorkerId_ShouldBeInRange()
    {
        Snowflake.DeriveDefaultWorkerId().Should().BeInRange(0, 1023);
    }

    [Fact]
    public void DeriveDefaultWorkerId_ShouldUseProcessIdInLowBits()
    {
        var expected = (System.Diagnostics.Process.GetCurrentProcess().Id >> 2) & 0x1F;

        (Snowflake.DeriveDefaultWorkerId() & 0x1F).Should().Be(expected);
    }

    [Fact]
    public void StableHash_ShouldBeDeterministicPerInput()
    {
        Snowflake.StableHash("192.168.1.10").Should().Be(Snowflake.StableHash("192.168.1.10"));
        Snowflake.StableHash("192.168.1.10").Should().NotBe(Snowflake.StableHash("192.168.1.11"));
    }

    #endregion
}
