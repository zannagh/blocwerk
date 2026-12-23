// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests;

/// <summary>How PIN tries on a wall tablet count: over a short time and over hours, before the PIN is checked.</summary>
public sealed class KioskPinCountingTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 18, 0, 0, TimeSpan.Zero);

    private readonly KioskThrottleRegistry registry = new();
    private readonly Guid wall = Guid.NewGuid();
    private readonly Guid device = Guid.NewGuid();
    private readonly Guid member = Guid.NewGuid();

    [Fact]
    public void WrongPinsForOneMember_StayWithinTheDaysNumber_HoweverTheyArePaced()
    {
        foreach (var pace in new[] { 1, 15, 16, 61, 300, 1801 })
        {
            var counting = new KioskThrottleRegistry();

            // A tablet of its own for each try, so only the member's counters decide.
            int Day(int day) => Allowed(counting, day, pace, () => KioskThrottleRegistry.PinScopes(wall, Guid.NewGuid(), member));

            Assert.InRange(Day(0), 20, 68);
            Assert.InRange(Day(1), 1, 48);
        }
    }

    [Fact]
    public void WrongPinsOnOneTablet_StayWithinTheDaysNumber_AcrossAllMembers()
    {
        foreach (var pace in new[] { 1, 61, 65, 601 })
        {
            var counting = new KioskThrottleRegistry();
            Assert.InRange(Allowed(counting, 0, pace, () => KioskThrottleRegistry.PinScopes(wall, device, Guid.NewGuid())), 40, 184);
        }
    }

    [Fact]
    public void AfterSomebodyElsesTries_TheMemberWaitsHalfAnHourAtMost_AndThenStartsFresh()
    {
        var now = Start;
        for (; now < Start.AddHours(3); now = now.AddSeconds(5))
        {
            registry.TryBegin(Scopes(member), now);
        }

        now = now.AddMinutes(30);
        var attempt = registry.TryBegin(KioskThrottleRegistry.PinScopes(wall, Guid.NewGuid(), member), now);
        Assert.NotNull(attempt);
        registry.Succeeded(attempt);

        for (var i = 0; i < KioskThrottleRegistry.MaxAttempts; i++)
        {
            Assert.NotNull(registry.TryBegin(KioskThrottleRegistry.PinScopes(wall, Guid.NewGuid(), member), now));
        }
    }

    [Fact]
    public void ASuccessInBetween_GivesTheTabletBackItsOwnTryOnly()
    {
        for (var i = 0; i < 14; i++)
        {
            Assert.NotNull(registry.TryBegin(Scopes(Guid.NewGuid()), Start));
        }

        // The fifteenth try fills the tablet's counter; it was right, so the lockout it started ends with it.
        for (var i = 0; i < 3; i++)
        {
            var own = registry.TryBegin(Scopes(member), Start);
            Assert.NotNull(own);
            Assert.True(registry.IsLocked(Scopes(Guid.NewGuid()), Start));
            registry.Succeeded(own);
            Assert.False(registry.IsLocked(Scopes(Guid.NewGuid()), Start));
        }

        Assert.NotNull(registry.TryBegin(Scopes(Guid.NewGuid()), Start));
        Assert.Null(registry.TryBegin(Scopes(Guid.NewGuid()), Start));
    }

    [Fact]
    public void ATryDuringALockout_IsNotCounted_AndMakesItNoLonger()
    {
        for (var i = 0; i < KioskThrottleRegistry.MaxAttempts; i++)
        {
            Assert.NotNull(registry.TryBegin(Scopes(member), Start));
        }

        for (var second = 0; second < 60; second++)
        {
            Assert.Null(registry.TryBegin(Scopes(member), Start.AddSeconds(second)));
            registry.RegisterFailure(Scopes(member), Start.AddSeconds(second));
        }

        // Free after the first minute, and the tablet counted the five tries only: ten more fill it.
        var later = Start.AddMinutes(1);
        Assert.False(registry.IsLocked(Scopes(member), later));
        for (var i = 0; i < 10; i++)
        {
            Assert.NotNull(registry.TryBegin(Scopes(Guid.NewGuid()), later));
        }

        Assert.Null(registry.TryBegin(Scopes(Guid.NewGuid()), later));
    }

    [Fact]
    public void ManyTriesAtOnce_AreAllowedAsOftenAsOneAfterTheOther()
    {
        Assert.Equal(KioskThrottleRegistry.MaxAttempts, AtOnce(Scopes(member)));
        Assert.Equal(KioskThrottleRegistry.MaxAttempts, AtOnce(KioskThrottleRegistry.PairingGuessScopes(member, "424242")));
    }

    [Fact]
    public void ATryGivenBack_LeavesNothingBehind()
    {
        for (var i = 0; i < 50; i++)
        {
            var attempt = registry.TryBegin(KioskThrottleRegistry.PairingGuessScopes(member, "424242"), Start);
            Assert.NotNull(attempt);
            registry.GiveBack(attempt);
        }

        Assert.False(registry.IsLocked(KioskThrottleRegistry.PairingGuessScopes(member, "424242"), Start));
    }

    [Fact]
    public void ATryGivenBackAfterAPause_LeavesTheDoublingAsItWas()
    {
        // A pairing code that was found, and a right PIN of one's own on the tablet.
        AssertSecondPauseIsDoubled(
            () => KioskThrottleRegistry.PairingGuessScopes(member, $"{Guid.NewGuid():N}"),
            KioskThrottleRegistry.MaxAttempts,
            TimeSpan.FromMinutes(1),
            registry.GiveBack);
        AssertSecondPauseIsDoubled(() => Scopes(Guid.NewGuid()), 15, TimeSpan.FromMinutes(5), registry.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SixHoursOfTries_GetNoFurtherWithAGoodOneAfterEachPause(bool goodOnes)
    {
        // 80 and 210 are what the short counters allow in six hours when nothing is ever given back.
        var codes = SixHours(
            () => KioskThrottleRegistry.PairingGuessScopes(member, $"{Guid.NewGuid():N}"),
            KioskThrottleRegistry.MaxAttempts,
            TimeSpan.FromMinutes(1),
            goodOnes ? registry.GiveBack : null);
        var tablet = SixHours(
            () => [Scopes(Guid.NewGuid())[1]], 15, TimeSpan.FromMinutes(15), goodOnes ? registry.Succeeded : null);

        Assert.InRange(codes, 1, 80);
        Assert.InRange(tablet, 1, 210);
    }

    private static int Allowed(KioskThrottleRegistry counting, int day, int paceSeconds, Func<IReadOnlyList<KioskThrottleScope>> scopes)
    {
        var allowed = 0;
        var end = Start.AddDays(day + 1);
        for (var now = Start.AddDays(day); now < end; now = now.AddSeconds(paceSeconds))
        {
            allowed += counting.TryBegin(scopes(), now) is null ? 0 : 1;
        }

        return allowed;
    }

    private void AssertSecondPauseIsDoubled(
        Func<IReadOnlyList<KioskThrottleScope>> scopes, int tries, TimeSpan pause, Action<KioskThrottleAttempt> giveBack)
    {
        Fill(Start);
        Assert.True(registry.IsLocked(scopes(), Start + pause - TimeSpan.FromSeconds(1)));
        Assert.False(registry.IsLocked(scopes(), Start + pause));

        // Pause and window are over.
        var later = Start.AddMinutes(16);
        var attempt = registry.TryBegin(scopes(), later);
        Assert.NotNull(attempt);
        giveBack(attempt);

        Fill(later);
        Assert.True(registry.IsLocked(scopes(), later + (2 * pause) - TimeSpan.FromSeconds(1)));
        Assert.False(registry.IsLocked(scopes(), later + (2 * pause)));

        void Fill(DateTimeOffset now)
        {
            for (var i = 0; i < tries; i++)
            {
                Assert.NotNull(registry.TryBegin(scopes(), now));
            }
        }
    }

    // As many wrong tries as the counter takes, then a wait for the end of pause and window, one good try, and again.
    private int SixHours(
        Func<IReadOnlyList<KioskThrottleScope>> scopes, int tries, TimeSpan window, Action<KioskThrottleAttempt>? giveBack)
    {
        var wrong = 0;
        for (var now = Start; now < Start.AddHours(6);)
        {
            for (var i = 0; i < tries; i++)
            {
                wrong += registry.TryBegin(scopes(), now) is null ? 0 : 1;
            }

            now += window + TimeSpan.FromSeconds(1);
            while (registry.IsLocked(scopes(), now))
            {
                now = now.AddSeconds(1);
            }

            if (giveBack is not null && registry.TryBegin(scopes(), now) is { } good)
            {
                giveBack(good);
            }
        }

        return wrong;
    }

    private int AtOnce(IReadOnlyList<KioskThrottleScope> scopes)
    {
        var allowed = 0;
        Parallel.For(0, 50, _ =>
        {
            if (registry.TryBegin(scopes, Start) is not null)
            {
                Interlocked.Increment(ref allowed);
            }
        });
        return allowed;
    }

    private IReadOnlyList<KioskThrottleScope> Scopes(Guid target) => KioskThrottleRegistry.PinScopes(wall, device, target);
}
