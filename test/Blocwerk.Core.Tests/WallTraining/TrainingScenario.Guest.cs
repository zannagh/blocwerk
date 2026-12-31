// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The services as a visitor without an account gets them, on an instance open to everybody.</summary>
internal sealed partial class TrainingScenario
{
    public TrainingGate GuestGate(ITrainingVisitor visitor, IKioskContext? kiosk = null) =>
        new(Harness.CurrentUser, kiosk, null, Settings, visitor);

    public TrainingProjectService GuestProjects(ITrainingVisitor visitor) =>
        new(
            Harness.DbContextFactory,
            GuestGate(visitor),
            new TrainingQuota(Settings),
            new TrainingImageIntake(Settings, Converter),
            Store,
            Slots,
            NullLogger<TrainingProjectService>.Instance,
            settings: Settings,
            visitor: visitor);

    public TrainingGuestService Guests() => new(Harness.RootContextFactory, Store, Settings, NullLogger<TrainingGuestService>.Instance);

    /// <summary>Puts every guest's last visit this long ago.</summary>
    public async Task LastSeenAsync(TimeSpan ago)
    {
        await using var db = Harness.CreateContext();
        var then = DateTimeOffset.UtcNow - ago;
        await db.TrainingGuests.ExecuteUpdateAsync(s => s.SetProperty(g => g.LastSeenAt, then));
    }
}
