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
using static Blocwerk.Core.Tests.Public.PublicReadKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The document and asset routes for a reader with no credential and no share token, through authentication and the app's
/// own authorization (<see cref="PublicReadPipeline"/>): a public wall answers its public documents and photos, a private
/// wall and a missing wall answer the same refusal, and with the instance switch off a wall whose flag is set is a
/// private wall again. Share links and members read as before.
/// </summary>
public sealed class PublicReadPipelineTests
{
    [Fact]
    public async Task Anonymous_OnAPublicWall_ReadsTheIndexAndEachPublicDocument_AndNothingElse()
    {
        using var f = await DocumentsAsync(isPublic: true);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);

        using var response = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");
        var index = JsonSerializer.Deserialize<DataDocumentIndex>(await response.Content.ReadAsByteArrayAsync(), DataDocumentSchema.Options)!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            DocumentAudiences.Kinds(DocumentAudience.Public).Order().ToArray(),
            index.Docs.Select(d => d.Kind).Order().ToArray());
        foreach (var doc in index.Docs)
        {
            using var document = await server.Client.GetAsync($"/api/walls/{f.WallId}/d/{doc.Kind}/{doc.Sha}");
            Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        }

        var members = await MemberShaAsync(f, DataDocumentKinds.Boulders);
        using var foreign = await server.Client.GetAsync($"/api/walls/{f.WallId}/d/{DataDocumentKinds.Boulders}/{members}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    }

    [Fact]
    public async Task Anonymous_OnAPrivateWall_GetsWhatAMissingWallGets_AndNeverContent()
    {
        using var f = await DocumentsAsync(isPublic: true);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);

        using var privateWall = await server.Client.GetAsync($"/api/walls/{f.OtherWallId}/docs");
        using var missing = await server.Client.GetAsync($"/api/walls/{Guid.NewGuid()}/docs");

        Assert.NotEqual(HttpStatusCode.OK, privateWall.StatusCode);
        Assert.Equal(missing.StatusCode, privateWall.StatusCode);
        Assert.Equal(await missing.Content.ReadAsStringAsync(), await privateWall.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task WithTheSwitchOff_AFlaggedWall_IsRefusedBeforeItsHandler_AsAPrivateWallIs()
    {
        using var f = await DocumentsAsync(isPublic: true);
        f.PublicWalls = PublicWallsSwitch.Off;
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.Off);

        using var flagged = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");
        using var privateWall = await server.Client.GetAsync($"/api/walls/{f.OtherWallId}/docs");

        Assert.Equal(HttpStatusCode.Unauthorized, flagged.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, privateWall.StatusCode);
    }

    [Fact]
    public async Task WithTheSwitchOff_ASignedInStranger_GetsNoPublicDocuments_FromAFlaggedWall()
    {
        using var f = await DocumentsAsync(isPublic: true);
        f.PublicWalls = PublicWallsSwitch.Off;
        f.Caller = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.Off);

        using var response = await server.Client.SendAsync(PublicReadPipeline.SignedIn($"/api/walls/{f.WallId}/docs"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ASignedInStranger_ReadsAPublicWallAsAVisitor_AndAPrivateWallNotAtAll()
    {
        using var f = await DocumentsAsync(isPublic: true);
        f.Caller = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);

        using var open = await server.Client.SendAsync(PublicReadPipeline.SignedIn($"/api/walls/{f.WallId}/docs"));
        using var closed = await server.Client.SendAsync(PublicReadPipeline.SignedIn($"/api/walls/{f.OtherWallId}/docs"));
        var index = JsonSerializer.Deserialize<DataDocumentIndex>(await open.Content.ReadAsByteArrayAsync(), DataDocumentSchema.Options)!;

        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Equal(DocumentAudiences.Kinds(DocumentAudience.Public).Count, index.Docs.Count);
        Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AShareLink_OnAPrivateWall_ReadsAsBefore_WhateverTheSwitch(bool switchedOn)
    {
        using var f = await DocumentsAsync(isPublic: false);
        var publicWalls = switchedOn ? PublicWallsSwitch.On : PublicWallsSwitch.Off;
        f.PublicWalls = publicWalls;
        await using var server = await DocumentServerAsync(f, publicWalls);

        using var shared = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs?token={DataDocumentFixture.ShareToken}");
        using var wrong = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs?token=not-the-token");
        var index = JsonSerializer.Deserialize<DataDocumentIndex>(await shared.Content.ReadAsByteArrayAsync(), DataDocumentSchema.Options)!;

        Assert.Equal(HttpStatusCode.OK, shared.StatusCode);
        Assert.Equal(DocumentAudiences.Kinds(DocumentAudience.Outsider).Count, index.Docs.Count);
        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
    }

    [Fact]
    public async Task MadePrivateByItsOwner_TheNextAnonymousRead_IsRefused()
    {
        using var f = await DocumentsAsync(isPublic: false);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);
        f.Caller = f.Harness.Owner;
        var owner = new PublicWallService(
            f.Harness.DbContextFactory, f.CurrentUser, PublicWallsSwitch.On, f.Store, NullLogger<PublicWallService>.Instance);
        await owner.MakePublicAsync(f.WallId, new PublicWallChecklist(true, true, true));
        f.Caller = null;
        using var open = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");
        var index = JsonSerializer.Deserialize<DataDocumentIndex>(await open.Content.ReadAsByteArrayAsync(), DataDocumentSchema.Options)!;
        var held = index.Docs[0];

        f.Caller = f.Harness.Owner;
        await owner.MakePrivateAsync(f.WallId);
        f.Caller = null;
        using var closed = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");
        using var document = await server.Client.GetAsync($"/api/walls/{f.WallId}/d/{held.Kind}/{held.Sha}");

        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, closed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, document.StatusCode);
        Assert.Null(f.Store.Find(f.WallId, DocumentAudience.Public, held.Kind, held.Sha));
    }

    [Fact]
    public async Task TheView3DDocument_IsNotAPublicDocument_AVisitorGets404()
    {
        using var f = await DocumentsAsync(isPublic: true);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);

        using var response = await server.Client.GetAsync($"/api/walls/{f.WallId}/d/view3d/{new string('a', 64)}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
