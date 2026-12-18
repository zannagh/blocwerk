// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Who the people of a public wall are to one visit: by name only if they agreed, otherwise under a made-up name with a
/// blurred picture, and never by user id. Nothing makes a wall public in the product yet, so the tests flag one by hand.
/// </summary>
public sealed class VisitorIdentityTests
{
    private static readonly Guid WallA = Guid.NewGuid();

    [Fact]
    public void ThePool_HasHundredsOfDistinctNames_NoNumbers_AndNoneThatReadsAsAPerson()
    {
        Assert.True(PseudonymPool.Names.Count >= 300, $"{PseudonymPool.Names.Count} names");
        Assert.Equal(PseudonymPool.Names.Count, PseudonymPool.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(PseudonymPool.Names, n => n.Contains('#', StringComparison.Ordinal) || n.Any(char.IsDigit));
        string[] nameLike = ["Hazel", "Amber", "Ivory", "Sunny", "Velvet", "Wren", "Heron", "Raven", "Swift", "Marten", "Falcon", "Kestrel"];
        Assert.DoesNotContain(PseudonymPool.Names, n => n.Split(' ').Any(nameLike.Contains));
        Assert.True(PseudonymPool.Prefixes.Count >= 20);
    }

    [Fact]
    public void APersonWhoShares_KeepsTheirName_EveryoneElse_GetsAPseudonymAndThePill_AndNoIdIsInTheAnswer()
    {
        var sharing = new VisitorPerson(Guid.NewGuid(), "Real Name", Shares: true, HasAvatar: true);
        var hidden = new VisitorPerson(Guid.NewGuid(), "Private Person", Shares: false, HasAvatar: true);
        var faceless = new VisitorPerson(Guid.NewGuid(), "No Picture", Shares: false, HasAvatar: false);

        var identities = VisitorIdentities.Assign(VisitKey.New(WallA), [sharing, hidden, faceless]);
        var sent = JsonSerializer.Serialize(identities.Values);

        Assert.Equal(new VisitorIdentity("Real Name", false, identities[sharing.Id].AvatarHandle), identities[sharing.Id]);
        Assert.True(identities[hidden.Id].Hidden);
        Assert.Contains(PseudonymPool.Names, n => identities[hidden.Id].Name.EndsWith(" " + n, StringComparison.Ordinal));
        Assert.DoesNotContain(identities[hidden.Id].Name, char.IsDigit);
        Assert.NotNull(identities[hidden.Id].AvatarHandle);
        Assert.Null(identities[faceless.Id].AvatarHandle);
        Assert.DoesNotContain("Private Person", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("No Picture", sent, StringComparison.Ordinal);
        foreach (var person in new[] { sharing, hidden, faceless })
        {
            Assert.DoesNotContain(person.Id.ToString(), sent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(person.Id.ToString("N"), sent, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void APseudonym_IsStableInsideAVisit_AndChangesWithTheVisit_AndWithTheWall()
    {
        var people = Enumerable.Range(0, 25).Select(i => new VisitorPerson(Guid.NewGuid(), $"P{i}", false, true)).ToList();
        var visit = VisitKey.New(WallA);
        var sameSecretOtherWall = VisitKey.Restore(Guid.NewGuid(), visit.ExportSecret());

        var first = VisitorIdentities.Assign(visit, people);
        var again = VisitorIdentities.Assign(visit, people.AsEnumerable().Reverse());
        var next = VisitorIdentities.Assign(VisitKey.New(WallA), people);
        var elsewhere = VisitorIdentities.Assign(sameSecretOtherWall, people);

        Assert.All(people, p => Assert.Equal(first[p.Id], again[p.Id]));
        Assert.True(people.Count(p => first[p.Id].Name != next[p.Id].Name) >= 23, "names change with the visit");
        Assert.All(people, p => Assert.NotEqual(first[p.Id].AvatarHandle, next[p.Id].AvatarHandle));
        Assert.True(people.Count(p => first[p.Id].Name != elsewhere[p.Id].Name) >= 23, "names change with the wall");
        Assert.All(people, p => Assert.NotEqual(first[p.Id].AvatarHandle, elsewhere[p.Id].AvatarHandle));
    }

    [Fact]
    public void WithoutACollision_JoiningLeavingOrChangingConsent_MovesNobodyElsesName()
    {
        // Fixed ids and a fixed secret: the same names on every run. People whose own first name nobody else has.
        var visit = VisitKey.Restore(WallA, Enumerable.Range(1, VisitKey.SecretBytes).Select(i => (byte)i).ToArray());
        var people = Numbered(0, 400).GroupBy(p => SoloName(visit, p)).Where(g => g.Count() == 1).Select(g => g.Single()).Take(40).ToList();
        var newcomer = Numbered(1000, 400).First(p => people.All(q => SoloName(visit, q) != SoloName(visit, p)));
        var before = VisitorIdentities.Assign(visit, people);

        var joined = VisitorIdentities.Assign(visit, people.Append(newcomer));
        var left = VisitorIdentities.Assign(visit, people.Skip(1));
        var consented = VisitorIdentities.Assign(visit, people.Skip(1).Append(people[0] with { Shares = true }));

        Assert.Equal(40, people.Count);
        Assert.All(people, p => Assert.Equal(SoloName(visit, p), before[p.Id].Name));
        Assert.All(people, p => Assert.Equal(before[p.Id].Name, joined[p.Id].Name));
        Assert.All(people.Skip(1), p => Assert.Equal(before[p.Id].Name, left[p.Id].Name));
        Assert.All(people.Skip(1), p => Assert.Equal(before[p.Id].Name, consented[p.Id].Name));
        Assert.Equal(people[0].Name, consented[people[0].Id].Name);
    }

    [Fact]
    public void InACollision_OnlyTheCollisionPartnerMoves()
    {
        var visit = VisitKey.Restore(WallA, Enumerable.Range(1, VisitKey.SecretBytes).Select(i => (byte)i).ToArray());
        var pair = Numbered(0, 4000).GroupBy(p => SoloName(visit, p)).First(g => g.Count() == 2).ToList();
        var others = Numbered(5000, 400).Where(p => SoloName(visit, p) != SoloName(visit, pair[0])).Take(20).ToList();
        var together = VisitorIdentities.Assign(visit, others.Concat(pair));
        var keeper = pair.Single(p => together[p.Id].Name == SoloName(visit, p));
        var mover = pair.Single(p => p != keeper);

        var withoutTheKeeper = VisitorIdentities.Assign(visit, others.Append(mover));

        Assert.NotEqual(together[keeper.Id].Name, together[mover.Id].Name);
        Assert.NotEqual(SoloName(visit, mover), together[mover.Id].Name);
        Assert.Equal(SoloName(visit, mover), withoutTheKeeper[mover.Id].Name);
        Assert.All(others, p => Assert.Equal(together[p.Id].Name, withoutTheKeeper[p.Id].Name));
    }

    [Fact]
    public void WhenNoFreeNameIsLeft_APersonIsLeftOut_NotShownUnderATakenOrRealName()
    {
        var visit = VisitKey.New(WallA);
        var real = new VisitorPerson(Guid.NewGuid(), "Bold Calm Otter", Shares: false, HasAvatar: false);
        var people = Numbered(0, 12).Append(real).ToList();

        // A pool of one name and two prefixes: two possible names, one of which is a member's real name.
        var identities = VisitorIdentities.Assign(visit, people, ["Calm Otter"], ["Bold", "Keen"]);

        var only = Assert.Single(identities);
        Assert.Equal("Keen Calm Otter", only.Value.Name);
        Assert.Equal(1, identities.Values.Select(i => i.Name).Distinct().Count());
    }

    [Theory]
    [InlineData(200)]
    [InlineData(3000)]
    public void TwoPeople_NeverShareAName_NoNameCarriesANumber_AndNoneIsAMembersRealOrBlankName(int count)
    {
        var visit = VisitKey.New(WallA);
        var probe = new VisitorPerson(Guid.NewGuid(), "Probe", false, false);
        var wanted = VisitorIdentities.Assign(visit, [probe])[probe.Id].Name;

        // Someone on the wall really is called what the probe would be named, and does not even share it; another has no name.
        var namesake = new VisitorPerson(Guid.NewGuid(), wanted.ToUpperInvariant(), Shares: false, HasAvatar: false);
        var blank = new VisitorPerson(Guid.NewGuid(), " ", Shares: false, HasAvatar: false);
        var people = Enumerable.Range(0, count).Select(i => new VisitorPerson(Guid.NewGuid(), $"P{i}", false, false))
            .Append(probe).Append(namesake).Append(blank).ToList();

        var identities = VisitorIdentities.Assign(visit, people);

        Assert.Equal(people.Count, identities.Values.Select(i => i.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(identities.Values, i => i.Name.Any(char.IsDigit) || string.IsNullOrWhiteSpace(i.Name));
        Assert.DoesNotContain(identities.Values, i => string.Equals(i.Name, wanted, StringComparison.OrdinalIgnoreCase));
        Assert.All(identities.Values, i => Assert.True(i.Hidden));
    }

    [Fact]
    public void AHandle_NeedsTheVisitsSecret_AKnownUserIdIsNotEnough()
    {
        var user = Guid.NewGuid();
        var visit = VisitKey.New(WallA);
        var handle = VisitorIdentities.HandleOf(visit, user);

        Assert.Matches("^[0-9a-f]{32}$", handle);
        Assert.NotEqual(user.ToString("N"), handle);
        Assert.NotEqual(handle, VisitorIdentities.HandleOf(VisitKey.New(WallA), user));
        Assert.NotEqual(handle, VisitorIdentities.HandleOf(VisitKey.Restore(Guid.NewGuid(), visit.ExportSecret()), user));
        Assert.Equal(handle, VisitorIdentities.HandleOf(VisitKey.Restore(WallA, visit.ExportSecret()), user));
        Assert.Throws<ArgumentException>(() => VisitKey.Restore(WallA, new byte[16]));
        Assert.DoesNotContain(typeof(VisitKey).GetConstructors(), c => c.IsPublic);
    }

    [Fact]
    public void AVisitToken_IsIssuedByTheServer_ForOneWall_AndExpires()
    {
        var clock = new VisitTestClock(DateTimeOffset.UtcNow);
        var keys = new DataProtectedVisitKeys(new EphemeralDataProtectionProvider(), clock);
        var otherInstance = new DataProtectedVisitKeys(new EphemeralDataProtectionProvider(), clock);
        var token = keys.Issue(WallA);
        var user = Guid.NewGuid();

        var opened = keys.Open(token, WallA)!;
        Assert.Equal(WallA, opened.WallId);
        Assert.Equal(VisitorIdentities.HandleOf(opened, user), VisitorIdentities.HandleOf(keys.Open(token, WallA)!, user));
        Assert.NotEqual(VisitorIdentities.HandleOf(opened, user), VisitorIdentities.HandleOf(keys.Open(keys.Issue(WallA), WallA)!, user));
        Assert.Null(keys.Open(token, Guid.NewGuid()));
        Assert.Null(otherInstance.Open(token, WallA));
        Assert.Null(keys.Open(new string('a', 32), WallA));
        Assert.Null(keys.Open(token[..^2] + "zz", WallA));
        Assert.Null(keys.Open(string.Empty, WallA));
        Assert.Null(keys.Open(null, WallA));
        Assert.DoesNotContain(Convert.ToHexStringLower(opened.ExportSecret()), token, StringComparison.OrdinalIgnoreCase);

        clock.Now += DataProtectedVisitKeys.Lifetime - TimeSpan.FromSeconds(5);
        Assert.NotNull(keys.Open(token, WallA));
        clock.Now += TimeSpan.FromSeconds(10);
        Assert.Null(keys.Open(token, WallA));
        Assert.Throws<ArgumentNullException>(() => new DataProtectedVisitKeys(null!));
    }

    [Fact]
    public void ABlurredAvatar_DiffersFromVisitToVisit_IsTheSameInsideOne_AndIsNotTheOriginal()
    {
        var original = ExifJpeg.Build(TestImages.Noise(800, 800));
        var user = Guid.NewGuid();
        var visit = VisitKey.New(WallA);

        var blurred = HiddenAvatar.For(original, visit, user)!;
        var again = HiddenAvatar.For(original, VisitKey.Restore(WallA, visit.ExportSecret()), user)!;
        var nextVisit = HiddenAvatar.For(original, VisitKey.New(WallA), user)!;
        var otherWall = HiddenAvatar.For(original, VisitKey.Restore(Guid.NewGuid(), visit.ExportSecret()), user)!;
        using var decoded = SKBitmap.Decode(blurred);

        Assert.Equal((BlurredAvatar.Size, BlurredAvatar.Size), (decoded.Width, decoded.Height));
        Assert.True(blurred.Length < 4000, $"{blurred.Length} bytes");
        Assert.Equal(blurred, again);
        Assert.NotEqual(blurred, nextVisit);
        Assert.NotEqual(blurred, otherWall);
        Assert.False(StoredPhotoSanitizer.Inspect(blurred).HasLocation);
        Assert.DoesNotContain("Exif", System.Text.Encoding.Latin1.GetString(blurred), StringComparison.Ordinal);
        Assert.Null(BlurredAvatar.Make([1, 2, 3, 4], new byte[BlurredAvatar.VariationBytes]));

        // The colours themselves move with the visit, by more than rounding: over a few visits the mean colour spreads.
        var means = Enumerable.Range(0, 8).Select(_ => MeanColour(HiddenAvatar.For(original, VisitKey.New(WallA), user)!)).ToList();
        var spread = new[] { means.Max(m => m.R) - means.Min(m => m.R), means.Max(m => m.G) - means.Min(m => m.G), means.Max(m => m.B) - means.Min(m => m.B) };
        Assert.True(spread.Max() > 3, $"mean colour spread {string.Join(",", spread)}");
    }

    [Fact]
    public void TheLeaderboard_PutsExactScoresUnderTheVisitsIdentities_WithoutIds_AndBreaksTiesByTheVisit()
    {
        var sharing = new VisitorPerson(Guid.NewGuid(), "Real Name", true, false);
        var hidden = new VisitorPerson(Guid.NewGuid(), "Private Person", false, true);
        var tied = Enumerable.Range(0, 6).Select(i => new VisitorPerson(Guid.NewGuid(), $"Tied {i}", false, false)).ToList();
        var gone = Guid.NewGuid();
        var board = new List<WallLeaderboardEntry>
        {
            new(hidden.Id, "Private Person", true, "7a", 700, 950, 120),
            new(sharing.Id, "Real Name", false, "6b", 600, 800, 60),
            new(gone, "Left The Wall", false, "6a", 500, 100, 5),
        };
        board.AddRange(tied.Select(t => new WallLeaderboardEntry(t.Id, t.Name, false, "5a", 300, 400, 1)));
        IReadOnlyList<string> Order(VisitKey visit)
        {
            var identities = VisitorIdentities.Assign(visit, tied.Append(sharing).Append(hidden));
            var names = identities.ToDictionary(i => i.Value.Name, i => i.Key);
            return PublicLeaderboard.For(board, identities).Skip(2).Select(r => names[r.Name].ToString()).ToList();
        }

        var visit = VisitKey.New(WallA);
        var identities = VisitorIdentities.Assign(visit, tied.Append(sharing).Append(hidden));
        var rows = PublicLeaderboard.For(board, identities);
        var sent = JsonSerializer.Serialize(rows);

        Assert.Equal(new[] { 950, 800, 400, 400, 400, 400, 400, 400 }, rows.Select(r => r.Score).ToArray());
        Assert.True(rows[0].Hidden);
        Assert.Equal(identities[hidden.Id].Name, rows[0].Name);
        Assert.Equal(("Real Name", false), (rows[1].Name, rows[1].Hidden));
        Assert.DoesNotContain("Private Person", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("Left The Wall", sent, StringComparison.Ordinal);
        Assert.DoesNotContain(hidden.Id.ToString(), sent, StringComparison.OrdinalIgnoreCase);

        // No volume and no time: checked on the field names, not on digits (the handles are random hex).
        Assert.DoesNotContain("volume", sent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(6, JsonDocument.Parse(sent).RootElement[0].EnumerateObject().Count());
        Assert.Equal(rows.Skip(2).Select(r => r.Name).Order(StringComparer.Ordinal), rows.Skip(2).Select(r => r.Name));
        Assert.Contains(Enumerable.Range(0, 6), _ => !Order(VisitKey.New(WallA)).SequenceEqual(Order(visit)));
    }

    private static IEnumerable<VisitorPerson> Numbered(int from, int count) =>
        Enumerable.Range(from, count).Select(i => new VisitorPerson(new Guid(i + 1, 0, 0, new byte[8]), $"P{i}", false, false));

    private static string SoloName(VisitKey visit, VisitorPerson person) => VisitorIdentities.Assign(visit, [person])[person.Id].Name;

    private static (double R, double G, double B) MeanColour(byte[] jpeg)
    {
        using var bitmap = SKBitmap.Decode(jpeg);
        var pixels = bitmap.Pixels;
        return (pixels.Average(p => (double)p.Red), pixels.Average(p => (double)p.Green), pixels.Average(p => (double)p.Blue));
    }
}
