// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A wall with an instance administrator, a switched-on user and one who is not, over a private file folder.</summary>
internal sealed partial class TrainingScenario : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "blocwerk-training-tests", Guid.NewGuid().ToString("N"));

    private TrainingScenario(WallTestHarness harness)
    {
        Harness = harness;
        Settings = new BlocwerkSettings();
        Settings.WallImage.StoragePath = folder;
        Settings.Training.OpenToEverybody = false;
        Store = TrainingFileStore.For(Settings);
        Slots = new TrainingUploadSlots(Settings);
    }

    public WallTestHarness Harness { get; }

    public BlocwerkSettings Settings { get; }

    public TrainingFileStore Store { get; }

    /// <summary>Shared by every service this scenario makes, as the app's singleton is.</summary>
    public TrainingUploadSlots Slots { get; private set; }

    /// <summary>The HEIC converter the photo intake gets; none by default.</summary>
    public ICapturePhotoConverter? Converter { get; set; }

    /// <summary>Makes <see cref="Slots"/> again, after a test changed <see cref="Settings"/>.</summary>
    public void RenewSlots() => Slots = new TrainingUploadSlots(Settings);

    public User Admin { get; private set; } = null!;

    public User Trainer { get; private set; } = null!;

    public User Stranger { get; private set; } = null!;

    /// <param name="noticeRead">They and the wall's owner have read what the photos are used for; false leaves that to the test.</param>
    public static async Task<TrainingScenario> SeedAsync(WallTestHarness h, bool noticeRead = true)
    {
        await h.SeedWallAsync(holdCount: 2);
        var s = new TrainingScenario(h)
        {
            Admin = await h.AddMemberAsync("admin@training", WallRole.Member),
            Trainer = await h.AddMemberAsync("trainer@training", WallRole.Member),
            Stranger = await h.AddMemberAsync("stranger@training", WallRole.Guest),
        };

        await using (var db = h.CreateContext())
        {
            var admin = await db.Users.FindAsync(s.Admin.Id);
            admin!.Role = IdentityRole.Admin;
            foreach (var user in noticeRead ? new[] { s.Admin, s.Trainer, s.Stranger, h.Owner } : [])
            {
                db.TrainingNoticeReads.Add(new TrainingNoticeRead { UserId = user.Id, TextVersion = TrainingNotice.Version, ReadAt = DateTimeOffset.UtcNow });
            }

            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, true);
        s.ActAs(s.Trainer);
        return s;
    }

    public void ActAs(User user) => Harness.ActingUser = user;

    public TrainingGate Gate(IKioskContext? kiosk = null, IApiKeySessionContext? apiKey = null) =>
        new(Harness.CurrentUser, kiosk, apiKey, Settings);

    public TrainingAccessService Access(TrainingGate? gate = null) => new(Harness.DbContextFactory, gate ?? Gate(), new TrainingQuota(Settings));

    public TrainingProjectService Projects(
        TrainingGate? gate = null, ITrainingDetectionQueue? detections = null) =>
        new(
            Harness.DbContextFactory,
            gate ?? Gate(),
            new TrainingQuota(Settings),
            new TrainingImageIntake(Settings, Converter),
            Store,
            Slots,
            NullLogger<TrainingProjectService>.Instance,
            detections);

    /// <summary>The background detection, with the given detector (and outliner) in its services.</summary>
    public TrainingDetectionRunner Runner(
        IHoldDetectionService detector, IHoldOutlineBatch? outliner = null, Recognition.Live.RecognitionPreviews? previews = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(detector);
        if (outliner is not null)
        {
            services.AddSingleton(outliner);
        }

        return new TrainingDetectionRunner(
            Harness.RootContextFactory,
            Store,
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Settings,
            NullLogger<TrainingDetectionRunner>.Instance,
            previews: previews);
    }

    public TrainingDraftService Drafts(ITrainingDetectionQueue? queue = null, TrainingGate? gate = null) =>
        new(Harness.DbContextFactory, gate ?? Gate(), queue ?? Substitute.For<ITrainingDetectionQueue>());

    public static IKioskContext Kiosk(Guid wallId)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(wallId);
        return kiosk;
    }

    public static IKioskContext Visitor(Guid wallId)
    {
        var visitor = Substitute.For<IKioskContext>();
        visitor.VisitorWallId.Returns(wallId);
        return visitor;
    }

    public static IApiKeySessionContext ApiKey()
    {
        var session = Substitute.For<IApiKeySessionContext>();
        session.IsApiKeySession.Returns(true);
        return session;
    }

    public int StoredFiles() => Store.Files.ListFiles().Count;

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
