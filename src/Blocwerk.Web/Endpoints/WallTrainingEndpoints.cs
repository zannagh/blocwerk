// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.WallTraining;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Wall Training's two browser routes: the photo upload, over HTTP rather than the page's live connection, and the
/// owner's preview picture. No API or device key reaches them; a visitor without an account does, and the service
/// decides who may.
/// </summary>
public static class WallTrainingEndpoints
{
    public const string UploadHeader = "X-Blocwerk-Upload";

    public static void MapWallTraining(this WebApplication app)
    {
        // Antiforgery is off because the body is streamed, as for beta clips; the cookies are SameSite=Lax, and a
        // visitor's upload needs a header that another site's form cannot send.
        app.MapPost("/api/wall-training/projects", UploadAsync)
            .AllowAnonymous()
            .DenyApiKeyPrincipals()
            .DisableAntiforgery();

        app.MapGet("/api/wall-training/projects/{projectId:guid}/preview", PreviewAsync)
            .AllowAnonymous()
            .DenyApiKeyPrincipals();

        // The image of a confirmed version, for the administrator who decides on it.
        app.MapGet("/api/wall-training/admin/bundles/{bundleId:guid}/image", BundleImageAsync)
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();

        app.MapGet("/api/wall-training/admin/bundles/{bundleId:guid}/thumbnail", BundleThumbnailAsync)
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();

        app.MapTrainingGuestAnswers();

        // The training download: approved versions as bundles, COCO, YOLO and Label Studio tasks. Signed-in administrators only.
        app.MapGet("/api/wall-training/admin/export", WallTrainingExportEndpoint.DownloadAsync)
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();
    }

    private static async Task<IResult> UploadAsync(
        HttpContext http,
        ITrainingProjectService projects,
        BlocwerkSettings settings,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        using var permit = GuestPermit(http, out var refused);
        if (refused is not null)
        {
            return refused;
        }

        try
        {
            // Decide first, read second.
            await projects.EnsureCanUploadAsync(0, ct);
            var id = await WallTrainingUploadBody.ReadAsync(http, settings.Training.MaxUploadBytes, photo => projects.CreateAsync(photo, ct), ct);
            return Results.Ok(new WallTrainingUploadResponse(id));
        }
        catch (TrainingRefusedException ex)
        {
            return Refusal(ex.Message, StatusCodes.Status400BadRequest);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or ApiKeySessionRestrictedException or UserFacingException)
        {
            return Refusal(ex.Message, StatusCodes.Status403Forbidden);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not BadHttpRequestException)
        {
            loggerFactory.CreateLogger("WallTrainingUpload").LogError(ex, "A training photo upload failed.");
            return Refusal("The upload could not be processed.", StatusCodes.Status500InternalServerError);
        }
    }

    // A visitor's upload is limited by address; a signed-in person's is not.
    private static IDisposable? GuestPermit(HttpContext http, out IResult? refused)
    {
        refused = null;
        if (!http.RequestServices.GetRequiredService<ITrainingVisitor>().IsGuest)
        {
            return null;
        }

        if (!http.Request.Headers.ContainsKey(UploadHeader))
        {
            refused = Refusal("Upload the photo on the Wall Training page.", StatusCodes.Status400BadRequest);
            return null;
        }

        var permit = http.RequestServices.GetRequiredService<GuestUploadLimit>().TryEnter(http.Connection.RemoteIpAddress);
        if (permit is null)
        {
            refused = Refusal("Too many uploads from here. Try again in an hour, or sign in.", StatusCodes.Status429TooManyRequests);
        }

        return permit;
    }

    private static async Task<IResult> PreviewAsync(Guid projectId, HttpContext http, ITrainingProjectService projects, CancellationToken ct)
    {
        try
        {
            var path = await projects.PreviewPathAsync(projectId, ct);
            if (path is null)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "private, no-store";
            return Results.File(path, "image/jpeg");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or ApiKeySessionRestrictedException or UserFacingException)
        {
            return Results.NotFound();
        }
    }

    private static Task<IResult> BundleImageAsync(
        Guid bundleId, HttpContext http, [FromServices] ITrainingReviewService review, CancellationToken ct) =>
        PictureAsync(http, () => review.ImageAsync(bundleId, ct));

    private static Task<IResult> BundleThumbnailAsync(
        Guid bundleId, HttpContext http, [FromServices] ITrainingReviewService review, CancellationToken ct) =>
        PictureAsync(http, () => review.ThumbnailAsync(bundleId, ct));

    private static async Task<IResult> PictureAsync(HttpContext http, Func<Task<byte[]?>> picture)
    {
        try
        {
            var image = await picture();
            if (image is null)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "private, no-store";
            return Results.File(image, "image/jpeg");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or ApiKeySessionRestrictedException or UserFacingException)
        {
            return Results.NotFound();
        }
    }

    private static IResult Refusal(string message, int status) =>
        Results.Json(new WallTrainingUploadRefusal(message), statusCode: status);
}
