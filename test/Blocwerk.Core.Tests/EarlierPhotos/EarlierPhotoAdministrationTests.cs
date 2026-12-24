// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>An administrator of the installation, no member of the wall: the earlier photos and nothing else, each look in the log.</summary>
public class EarlierPhotoAdministrationTests
{
    [Fact]
    public async Task AnAdministrator_FindsTheWall_LooksAndRemoves_AndTheLogSaysSo()
    {
        using var k = new EarlierPhotoKit();
        var admin = await SeedAsync(k);
        var log = new Lines();
        IEarlierPhotoAdministration service = k.Service(log: log);
        await using var db = k.H.CreateContext();
        var name = (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == k.H.WallId)).Name;

        Assert.Equal([new EarlierPhotoWall(k.H.WallId, name)], await service.FindWallsAsync(name[1..].ToUpperInvariant()));
        Assert.Equal([k.H.WallId], (await service.FindWallsAsync($" https://blocwerk.example/walls/{k.H.WallId}/boulders ")).Select(w => w.Id));
        Assert.Empty(log.Written);

        var photo = Assert.Single(await service.LookAsync(k.H.WallId));
        Assert.Equal(k.OldPanel, photo.Id);
        var file = await service.PhotoAsync(k.H.WallId, photo.Kind, photo.Id);
        Assert.Equal(k.Shown, file!.Bytes);
        Assert.Equal(
            [
                $"Administrator {admin.Id} looks at the earlier photos of wall {k.H.WallId}",
                $"Administrator {admin.Id} looks at earlier photo Panel {k.OldPanel} of wall {k.H.WallId}",
            ],
            log.Written);

        await service.RemoveAsAdministratorAsync(k.H.WallId, photo.Kind, photo.Id);

        Assert.Contains($"Administrator {admin.Id} removes earlier photo Panel {k.OldPanel} of wall {k.H.WallId}", log.Written);
        Assert.DoesNotContain(await k.EverythingAsync(), f => k.Unwanted.Select(EarlierPhotoKit.Hex).Contains(f.Sha));
        Assert.Null(await service.PhotoAsync(k.H.WallId, photo.Kind, photo.Id));
        var left = Assert.Single(await service.LookAsync(k.H.WallId));
        Assert.True(left is { RemovedAt: not null, RemovedBy: null });
        Assert.All(await db.WallRemovedPhotos.IgnoreQueryFilters().Where(p => p.WallId == k.H.WallId).ToListAsync(), p => Assert.Equal(admin.Id, p.RemovedByUserId));
    }

    [Fact]
    public async Task TodaysPhotos_AreNotShown()
    {
        using var k = new EarlierPhotoKit();
        await SeedAsync(k);
        IEarlierPhotoAdministration service = k.Service();

        Assert.Null(await service.PhotoAsync(k.H.WallId, EarlierPhotoKind.Panel, k.LivePanel));
        Assert.Null(await service.PhotoAsync(k.H.WallId, EarlierPhotoKind.Panel, k.SidePanel));

        // The same picture on the wall again: today's, also under its old row.
        await k.ChangeAsync(async db => (await db.WallPanels.SingleAsync(p => p.Id == k.LivePanel)).Photo = k.Shown);
        Assert.Empty(await service.LookAsync(k.H.WallId));
        Assert.Null(await service.PhotoAsync(k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel));
    }

    [Fact]
    public async Task APhotoOfAnotherWall_IsNotFoundThroughThisOne_NorADemo()
    {
        using var k = new EarlierPhotoKit();
        await SeedAsync(k);
        var other = new Wall { Name = "Other", OwnerId = k.H.Owner.Id };
        await k.ChangeAsync(db =>
        {
            db.Walls.Add(other);
            return Task.CompletedTask;
        });
        IEarlierPhotoAdministration service = k.Service();

        Assert.Null(await service.PhotoAsync(other.Id, EarlierPhotoKind.Panel, k.OldPanel));
        Assert.Empty(await service.FindWallsAsync(k.DemoWall.ToString()));
        await Assert.ThrowsAsync<UserFacingException>(() => service.LookAsync(k.DemoWall));
        await Assert.ThrowsAsync<UserFacingException>(() => service.LookAsync(Guid.NewGuid()));
        Assert.Empty(await service.FindWallsAsync("o"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NobodyElse_NotEvenTheWallsOwner_AndNeverATablet(bool tablet)
    {
        using var k = new EarlierPhotoKit();
        await SeedAsync(k);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(tablet);
        kiosk.KioskWallId.Returns(k.H.WallId);
        if (!tablet)
        {
            k.H.ActingUser = k.H.Owner;
        }

        IEarlierPhotoAdministration service = k.Service(kiosk);

        await Assert.ThrowsAnyAsync<Exception>(() => service.FindWallsAsync("wall"));
        await Assert.ThrowsAnyAsync<Exception>(() => service.LookAsync(k.H.WallId));
        await Assert.ThrowsAnyAsync<Exception>(() => service.PhotoAsync(k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel));
        await Assert.ThrowsAnyAsync<Exception>(() => service.RemoveAsAdministratorAsync(k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel));
        Assert.Contains(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(k.Shown));
    }

    [Fact]
    public async Task TheWayOfTheWallsAdmins_StaysClosedToAnAdministrator()
    {
        using var k = new EarlierPhotoKit();
        await SeedAsync(k);

        // It logs no look, so it must not answer them.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => k.Service().ListAsync(k.H.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(k.RemoveAsync);
    }

    [Fact]
    public async Task AnAdministrator_IsToldAboutTheUndo_AndRefusedWhileAnUpdateIsOpen()
    {
        using var k = new EarlierPhotoKit();
        await SeedAsync(k);
        IEarlierPhotoAdministration service = k.Service();
        await k.ChangeAsync(db =>
        {
            db.WallUpdateRecords.Add(new WallUpdateRecord
            {
                WallId = k.H.WallId, FromGeneration = 2, ToGeneration = 3,
                AfterJson = new WallState([], [], [k.LivePanel], new Dictionary<Guid, string>(), false).ToJson(),
            });
            return Task.CompletedTask;
        });
        Assert.NotNull(Assert.Single(await service.LookAsync(k.H.WallId)).EndsUndoOf);

        await k.ChangeAsync(db =>
        {
            WallUpdateSessions.Open(db, k.H.WallId, 4, k.H.Owner.Id);
            return Task.CompletedTask;
        });
        var ex = await Assert.ThrowsAsync<UserFacingException>(
            () => service.RemoveAsAdministratorAsync(k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel));
        Assert.Equal(WallUndoGuard.OtherUpdateMessage, ex.Message);
    }

    [Fact]
    public async Task TheRoute_KeepsNoCopy_AndAnswers404ToEverybodyElse()
    {
        using var k = new EarlierPhotoKit();
        await SeedAsync(k);
        var http = new DefaultHttpContext();
        Task<IResult> Get(int width = 640) => EarlierPhotoAdministrationEndpoint.HandleAsync(
            k.H.WallId, EarlierPhotoKind.Panel, k.OldPanel, width, http, k.Service(), k.Variants, CancellationToken.None);

        Assert.IsType<FileContentHttpResult>(await Get());
        Assert.Equal("private, no-store", http.Response.Headers.CacheControl);
        Assert.IsType<NotFound>(await Get(width: 641));
        k.H.ActingUser = k.H.Owner;
        Assert.IsType<NotFound>(await Get());
    }

    [Theory]
    [InlineData("the administrators of this server can look at the earlier photos of any wall, also one they are not a member of")]
    [InlineData("every look and every removal is logged with who it was")]
    [InlineData("Of a removed photo we keep a fingerprint")]
    public void ThePrivacyPage_Says(string claim)
    {
        var page = Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Privacy.razor");

        Assert.Contains(claim, Regex.Replace(File.ReadAllText(page), @"\s+", " "), StringComparison.Ordinal);
    }

    private static async Task<User> SeedAsync(EarlierPhotoKit k)
    {
        await k.SeedAsync();
        var admin = new User { Identifier = "operator@test", DisplayName = "Operator", Role = IdentityRole.Admin };
        await k.ChangeAsync(db =>
        {
            db.Users.Add(admin);
            return Task.CompletedTask;
        });
        k.H.ActingUser = admin;
        return admin;
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }

    /// <summary>The lines about administrators.</summary>
    private sealed class Lines : ILogger<EarlierPhotoService>
    {
        public List<string> Written { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var line = formatter(state, exception);
            if (logLevel >= LogLevel.Information && line.StartsWith("Administrator", StringComparison.Ordinal))
            {
                Written.Add(line);
            }
        }
    }
}
