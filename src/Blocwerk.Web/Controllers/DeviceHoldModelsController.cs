// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>Linking a scanned 3D shape to a hold product for a wall, and taking it away again.</summary>
/// <remarks>
/// A linked device key of somebody who may edit the wall's holds. Others get the refusals of the other hold-product
/// routes. Reading a shape is <see cref="Endpoints.HoldModelEndpoints"/>, open to whoever may see the wall.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/hold-products/{productId:guid}/model")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceHoldModelsController(
    IWallHoldProductService wallProducts,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ApiWriteAudit audit) : ControllerBase
{
    /// <summary>The change journal action of linking or unlinking a shape.</summary>
    public const string Action = "hold-products.model";

    /// <summary>Links the binary glTF in the body to the product, or to the hold of its set.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [RequestSizeLimit(GlbLimits.MaxBytes * 2)]
    [ProducesResponseType<DeviceHoldProduct>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)]
    public Task<IActionResult> Put(Guid wallId, Guid productId, [FromQuery] Guid? setMember, CancellationToken ct) =>
        WriteAsync(wallId, productId, async () =>
        {
            var glb = await ReadAsync(ct);
            return await wallProducts.SetModelAsync(wallId, productId, setMember, glb, ct);
        }, ct);

    /// <summary>Takes the wall's own shape away; the shared one shows again, if there is one.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceHoldProduct>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(
        Guid wallId,
        Guid productId,
        [FromQuery] Guid? setMember,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken ct) =>
        WriteAsync(wallId, productId, () => wallProducts.RemoveModelAsync(wallId, productId, setMember, ifMatch?.Trim().Trim('"')), ct);

    private async Task<IActionResult> WriteAsync(
        Guid wallId, Guid productId, Func<Task<HoldProductView>> write, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (DeviceWallRefusal.UnlessEditor(caller) is { } refused)
        {
            return refused;
        }

        if (await wallProducts.GetAsync(wallId, productId) is null)
        {
            return NotFound();
        }

        return await audit.RunAsync(User, wallId, Action, async () =>
        {
            try
            {
                return Ok(DeviceHoldProduct.Of(await write(), wallId));
            }
            catch (Exception ex) when (Refusal(ex) is { } answer)
            {
                return answer;
            }
        });
    }

    private static IActionResult? Refusal(Exception ex) => ex switch
    {
        HoldModelTooLargeException => DeviceWallRefusal.Refused(StatusCodes.Status413PayloadTooLarge, ex.Message),
        HoldModelBusyException => DeviceWallRefusal.Refused(StatusCodes.Status429TooManyRequests, ex.Message),
        HoldModelRefusedException or HoldModelFullException => DeviceWallRefusal.Refused(StatusCodes.Status422UnprocessableEntity, ex.Message),
        WallProductChangedException or HoldModelMemberMissingException => DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message),
        _ => DeviceWallRefusal.FromService(ex),
    };

    // Never more in memory than the limit and one byte.
    private async Task<byte[]> ReadAsync(CancellationToken ct)
    {
        if (Request.ContentLength > GlbLimits.MaxBytes)
        {
            throw new HoldModelTooLargeException();
        }

        using var body = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await Request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (body.Length + read > GlbLimits.MaxBytes)
            {
                throw new HoldModelTooLargeException();
            }

            body.Write(buffer, 0, read);
        }

        return body.ToArray();
    }
}
