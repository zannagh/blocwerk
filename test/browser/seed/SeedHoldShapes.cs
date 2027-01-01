// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts.Shapes;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// A wall per engine for hold-shapes.spec.mjs: one hold of a set with a 3D shape that waits for an app admin, and a
/// boulder on it.
/// </summary>
internal static class SeedHoldShapes
{
    public static async Task<Guid> AddAsync(BlocwerkDbContext db, BlocwerkSettings settings, Wall wall, WallPanel panel, Guid ownerId, string engine)
    {
        wall.CurrentGeneration = panel.Generation;
        var maker = new HoldManufacturer { Name = $"Formwerk {engine}", Approval = HoldApproval.Approved };
        var member = new HoldSetMember(Guid.NewGuid(), "1/2");
        var crimp = new HoldProduct
        {
            ManufacturerId = maker.Id, Name = "Shaped Crimp", Approval = HoldApproval.Approved,
            SetMembers = [member, new HoldSetMember(Guid.NewGuid(), "2/2")],
        };
        var hold = new Hold
        {
            WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, X = 0.3, Y = 0.5, Radius = 0.06,
            HoldProductId = crimp.Id, SetMemberId = member.Id,
        };
        var boulder = new Boulder { WallId = wall.Id, Name = "On a shape", Grade = "6A", CreatedByUserId = ownerId, Generation = panel.Generation };
        db.AddRange(maker, crimp, hold, boulder);
        db.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = hold.Id });

        var stored = GlbRewriter.Rewrite(SeedShapeFile.Make());
        db.HoldProductModels.Add(new HoldProductModel
        {
            ProductId = crimp.Id, SetMemberId = member.Id, WallId = wall.Id, ChangedByUserId = ownerId, InQueue = true,
            FileName = await new HoldModelFiles(settings).SaveAsync(stored),
            Sha256 = System.Security.Cryptography.SHA256.HashData(stored), Bytes = stored.Length,
        });
        return boulder.Id;
    }
}
