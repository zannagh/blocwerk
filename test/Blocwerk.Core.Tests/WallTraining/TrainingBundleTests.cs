// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Confirming into frozen versions, editing again, withdrawing; and what a bundle holds.</summary>
public sealed class TrainingBundleTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task Confirm_FreezesAVersion_WhoseZipReadsBackAndNamesNoPerson()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();

        var version = await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));

        Assert.Equal(1, version);
        await using var db = h.CreateContext();
        var bundle = await db.TrainingBundles.SingleAsync(b => b.ProjectId == id);
        var zip = (await s.Store.Files.ReadAsync(bundle.File, CancellationToken.None))!;
        Assert.Equal(bundle.Hash, Convert.ToHexStringLower(SHA256.HashData(zip)));
        var files = BundleZip.Read(zip);
        var json = Encoding.UTF8.GetString(files[BundleZip.BundleEntry]);
        var document = JsonSerializer.Deserialize<BundleDocument>(json, BundleZip.Json)!;
        Assert.Equal((BundleDocument.FormatName, 1, (int?)null), (document.Format, document.Version, document.Replaces));
        Assert.Equal(2, document.Holds.Count);
        Assert.All(document.Holds, x => Assert.Equal(BundleCheckedRule.WholeImage, x.CheckedBy));
        Assert.Equal("OwnPhoto", document.Rights.Source);
        Assert.DoesNotContain(s.Trainer.Id.ToString(), json);
        Assert.DoesNotContain("trainer@training", json);
        Assert.Equal(TrainingProjectState.Confirmed, (await db.TrainingProjects.SingleAsync(p => p.Id == id)).State);
    }

    [Fact]
    public async Task TheSameInput_GivesTheSameBundle_AndAChangedFileFailsItsHash()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await using var db = h.CreateContext();
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == id);
        var image = (await s.Store.Files.ReadAsync(project.ImageFile, CancellationToken.None))!;
        var (bundleId, at) = (Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        byte[] Zip()
        {
            var (document, painted, _) = TrainingBundleBuilder.Build(project, image, bundleId, 1, null, at);
            return BundleZip.Write(document, painted, project.ProposalJson!);
        }

        var first = Zip();
        Assert.Equal(first, Zip());

        using var changed = new MemoryStream();
        changed.Write(first);
        using (var archive = new ZipArchive(changed, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(BundleZip.ImageEntry)!.Delete();
            using var entry = archive.CreateEntry(BundleZip.ImageEntry).Open();
            entry.Write(DrawnPhoto.Jpeg(9));
        }

        Assert.Throws<InvalidDataException>(() => BundleZip.Read(changed.ToArray()));
    }

    [Fact]
    public async Task ConfirmIsRefused_WithoutASource_WithNothingChecked_OrFromAnOlderPage()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();

        var noSource = await Assert.ThrowsAsync<TrainingRefusedException>(async () => await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));
        Assert.Equal("Say where the photo comes from.", noSource.Message);

        await s.Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true));
        var nothing = await Assert.ThrowsAsync<TrainingRefusedException>(async () => await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));
        Assert.Equal(TrainingConfirmGates.NothingChecked, nothing.Message);

        await Assert.ThrowsAsync<TrainingRefusedException>(async () => await s.Bundles().ConfirmAsync(id, await s.StampAsync(id) - 1));
        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingBundles.ToListAsync());
        Assert.Equal(2, s.StoredFiles());
    }

    [Fact]
    public async Task AnEditedHoldTakenBack_IsNamedAmongTheOnesNotUsed()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var hold = TrainingHoldMapper.ToHold((await s.Drafts().GetAsync(id))!.Labels.Holds[0], id);
        hold.X += 0.05;
        var saved = await s.Drafts().SaveAsync(id, await s.StampAsync(id), new TrainingDraftChanges([], [hold], []));
        Assert.Contains((await s.Bundles().CheckAsync(id))!.Warnings, w => w.StartsWith("1 detected hold(s) were not checked", StringComparison.Ordinal));

        await s.Drafts().SayRightAsync(id, saved.Stamp, hold.Id, right: false);

        Assert.Contains((await s.Bundles().CheckAsync(id))!.Warnings, w => w.StartsWith("2 detected hold(s) were not checked", StringComparison.Ordinal));

        // As if the whole image were checked, and nothing of that is saved.
        Assert.DoesNotContain((await s.Bundles().CheckAsync(id, wholeImageChecked: true))!.Warnings, w => w.Contains("not checked", StringComparison.Ordinal));
        Assert.False((await s.Drafts().GetAsync(id))!.Labels.WholeImageChecked);
    }

    [Fact]
    public async Task EditingAgain_OpensADraft_AndTheNextConfirmIsVersionTwo()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        Assert.False(await s.Projects().RenameAsync(id, "renamed after confirm"));

        Assert.True(await s.Bundles().EditAgainAsync(id));
        var version = await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));

        Assert.Equal(2, version);
        var versions = await s.Bundles().VersionsAsync(id);
        Assert.Equal([1, 2], versions.Select(v => v.Version));
        Assert.All(versions, v => Assert.False(v.Approved));
    }

    [Fact]
    public async Task Withdrawing_RemovesEveryFileAtOnce_AndKeepsOnlyIdsHashesAndDates()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));

        // Switched off: no new work, but taking the photo back still works.
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);
        Assert.True(await s.Bundles().WithdrawAsync(id));

        Assert.Equal(0, s.StoredFiles());
        await using var db = h.CreateContext();
        var bundle = await db.TrainingBundles.SingleAsync();
        Assert.NotNull(bundle.WithdrawnAt);
        Assert.NotEmpty(bundle.Hash);
        Assert.Empty(bundle.File);
        var project = await db.TrainingProjects.SingleAsync();
        Assert.Equal((TrainingProjectState.Withdrawn, (string?)null, 0L), (project.State, project.DraftJson, project.StoredBytes));
        Assert.Equal(TrainingWithdrawal.Title, project.Title);
        Assert.Null(project.RightsDetail ?? project.LicenceText ?? project.AuthorCredit ?? project.LicenceName);
        Assert.NotEmpty(project.ImageHash);

        // Deleting it now succeeds and leaves the same; it no longer counts against the quota.
        Assert.True(await s.Projects().DeleteAsync(project.Id));
        Assert.Equal(0, (await s.Projects().UsageAsync()).Projects);
    }

    [Fact]
    public async Task DeletingAConfirmedProject_WithdrawsIt_AndAnAccountDeletionLeavesNoBundleFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var first = await s.ReadyAsync(seed: 1);
        await s.Bundles().ConfirmAsync(first, await s.StampAsync(first));
        Assert.True(await s.Projects().DeleteAsync(first));
        await using (var db = h.CreateContext())
        {
            Assert.Equal(TrainingProjectState.Withdrawn, (await db.TrainingProjects.SingleAsync()).State);
        }

        var second = await s.ReadyAsync(seed: 2);
        await s.Bundles().ConfirmAsync(second, await s.StampAsync(second));
        var deletion = new AccountDeletionService(
            h.DbContextFactory, h.BetaStorage, h.CurrentUser, NullLogger<AccountDeletionService>.Instance, trainingFiles: s.Store);
        Assert.True(await deletion.DeleteAsync(s.Trainer.Id));

        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task APersonMarkedOnThePhoto_IsGreyInTheBundleImage()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var person = new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Ignore, Reason = TrainingIgnoreReason.Person, Points = TrainingArea.Box(0.6, 0.6, 0.9, 0.9) };
        var stamp = (await s.Drafts().SaveAreasAsync(id, await s.StampAsync(id), [person], true)).Stamp;

        await s.Bundles().ConfirmAsync(id, stamp);

        await using var db = h.CreateContext();
        var zip = (await s.Store.Files.ReadAsync((await db.TrainingBundles.SingleAsync()).File, CancellationToken.None))!;
        using var bitmap = SKBitmap.Decode(BundleZip.Read(zip)[BundleZip.ImageEntry]);
        var pixel = bitmap.GetPixel((int)(bitmap.Width * 0.75), (int)(bitmap.Height * 0.75));
        Assert.InRange(pixel.Red, 120, 136);
        Assert.InRange(pixel.Green, 120, 136);
        Assert.InRange(pixel.Blue, 120, 136);
    }

    [Fact]
    public async Task WhoGavePermission_StaysOnTheServer_TheAuthorCreditGoesIntoTheBundle()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.Permission, "Anna Example, gym owner", null, null, null, true));

        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));

        await using var db = h.CreateContext();
        var json = Encoding.UTF8.GetString(BundleZip.Read((await s.Store.Files.ReadAsync((await db.TrainingBundles.SingleAsync()).File, CancellationToken.None))!)[BundleZip.BundleEntry]);
        Assert.Contains("Permission", json);
        Assert.DoesNotContain("Anna Example", json);
    }

    [Fact]
    public async Task ASwitchedOffOwner_CannotRunTheCheck_AndDetectionWritesNothingIntoAWithdrawnPhoto()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await using (var db = h.CreateContext())
        {
            var project = await db.TrainingProjects.SingleAsync(p => p.Id == id);
            project.DetectionState = TrainingDetectionState.Pending;
            await db.SaveChangesAsync();
        }

        await s.Bundles().WithdrawAsync(id);
        await s.Runner(NSubstitute.Substitute.For<Blocwerk.Core.Abstractions.IHoldDetectionService>()).RunAsync(id, CancellationToken.None);
        await using (var db = h.CreateContext())
        {
            var project = await db.TrainingProjects.SingleAsync(p => p.Id == id);
            Assert.Equal((TrainingProjectState.Withdrawn, (string?)null), (project.State, project.ProposalJson));
        }

        var other = await s.ReadyAsync(seed: 2);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Bundles().CheckAsync(other));
    }

    [Fact]
    public async Task OnlyTheSwitchedOnOwner_Confirms()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var stamp = await s.StampAsync(id);

        s.ActAs(s.Stranger);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Bundles().ConfirmAsync(id, stamp));
        Assert.False(await s.Bundles().WithdrawAsync(id));
        Assert.Empty(await s.Bundles().VersionsAsync(id));

        s.ActAs(s.Trainer);
        await Assert.ThrowsAnyAsync<Exception>(() => s.Bundles(s.Gate(TrainingScenario.Kiosk(h.WallId))).ConfirmAsync(id, stamp));
        await Assert.ThrowsAnyAsync<Exception>(() => s.Bundles(s.Gate(apiKey: TrainingScenario.ApiKey())).WithdrawAsync(id));
    }
}
