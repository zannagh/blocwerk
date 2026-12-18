// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What the pipeline tests of the public read routes share: a seeded wall, a server over its routes, and the flags.</summary>
internal static class PublicReadKit
{
    public static async Task UpdateModeAsync(WallTestHarness h, Guid wallId, bool on)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.UnderMaintenance, on));
    }

    public static Task<PublicReadPipeline> DocumentServerAsync(DataDocumentFixture f, PublicWallsSwitch publicWalls) =>
        PublicReadPipeline.StartAsync(publicWalls, f.AddServices, app => app.MapWallDocuments());

    public static async Task<DataDocumentFixture> DocumentsAsync(bool isPublic)
    {
        var f = new DataDocumentFixture();
        await f.SeedAsync();
        await FlagAsync(f.Harness, f.WallId, isPublic);
        f.Caller = null;
        return f;
    }

    // The members' current document of a kind: a sha a visitor must not be able to fetch from the public class.
    public static async Task<string> MemberShaAsync(DataDocumentFixture f, string kind)
    {
        var index = await f.Service().IndexAsync(f.WallId, DocumentAudience.Members, default);
        return DataDocumentFixture.Sha(index!, kind);
    }

    public static async Task FlagAsync(WallTestHarness h, Guid wallId, bool isPublic)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, isPublic));
    }
}
