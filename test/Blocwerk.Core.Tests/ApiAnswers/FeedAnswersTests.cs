// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// The index of a wall's data documents. The feed pages, the documents and the reader's marks are not declared: they carry
/// free JSON or a version of their own.
/// </summary>
public sealed class FeedAnswersTests
{
    [Fact]
    public async Task TheDocumentIndex_AnswersAsDescribed()
    {
        using var fixture = new DataDocumentFixture();
        await fixture.SeedAsync();
        await using (var db = fixture.Harness.CreateContext())
        {
            db.WallRemovedPhotos.Add(
                new WallRemovedPhoto { WallId = fixture.WallId, PhotoSha256 = new byte[32], RemovedByUserId = fixture.Harness.Owner.Id });
            await db.SaveChangesAsync();
        }

        await using var host = await AnswerHost.StartAsync(
            fixture.Harness,
            services =>
            {
                fixture.AddServices(services);
                services.AddHttpContextAccessor();
                services.AddSingleton<IAuthorizationHandler, WallGalleryImageHandler>();
            },
            app => app.MapWallDocuments());

        await host.AnswersAsDescribedAsync("GET", $"/api/walls/{fixture.WallId}/docs");
    }
}
