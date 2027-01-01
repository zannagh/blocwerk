// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The shared hold products for the companion app, through <see cref="IHoldProductService"/>: the lists and one product,
/// and finding or making a product by its names. Changing a product is not offered.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. The catalogue belongs to no wall: any signed-in caller reads it, shaped by the
/// service's approval rules. Adding one is for a wall's hold editors: anyone who is not a member (and an unknown wall) gets
/// a bare 404, a member without the role 403 <c>{ message }</c>, a refused name 400 <c>{ message }</c>.
/// </remarks>
[ApiController]
[Route("api/v1")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceHoldProductsController(
    IHoldProductService products,
    IWallHoldProductService wallProducts,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ApiWriteAudit audit) : ControllerBase
{
    /// <summary>The refusal for a product list without a manufacturer.</summary>
    public const string ManufacturerMissing = "Send manufacturerId.";

    /// <summary>The change journal action of finding or making a product.</summary>
    public const string EnsureAction = "hold-products.ensure";

    /// <summary>The manufacturers offered to the caller, by name.</summary>
    [HttpGet("hold-products/manufacturers")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceHoldManufacturer>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Manufacturers() =>
        Ok((await products.ListManufacturersAsync()).Select(m => new DeviceHoldManufacturer(m.Id, m.Name)).ToList());

    /// <summary>A manufacturer's products offered to the caller, by name.</summary>
    [HttpGet("hold-products")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceHoldProduct>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] Guid? manufacturerId) =>
        manufacturerId is { } id
            ? Ok((await products.ListProductsAsync(id)).Select(v => DeviceHoldProduct.Of(v)).ToList())
            : BadRequest(new ApiErrorResponse(ManufacturerMissing));

    /// <summary>One product; a merged one's id answers with the product it became.</summary>
    [HttpGet("hold-products/{productId:guid}")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceHoldProduct>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid productId) =>
        await products.GetAsync(productId) is { } view ? Ok(DeviceHoldProduct.Of(view)) : NotFound();

    /// <summary>
    /// The product as a wall shows it, with the wall's own changes. A 404 for none, and for a wall the caller may not read.
    /// </summary>
    [HttpGet("walls/{wallId:guid}/hold-products/{productId:guid}")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceHoldProduct>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetForWall(Guid wallId, Guid productId) =>
        await wallProducts.GetAsync(wallId, productId) is { } view ? Ok(DeviceHoldProduct.Of(view, wallId)) : NotFound();

    /// <summary>The product of these names, made when there is none yet (names match by their letters and digits).</summary>
    [HttpPost("walls/{wallId:guid}/hold-products")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceHoldProduct>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Ensure(Guid wallId, [FromBody] DeviceHoldProductRequest? body, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (DeviceWallRefusal.UnlessEditor(caller) is { } refused)
        {
            return refused;
        }

        return await audit.RunAsync(User, wallId, EnsureAction, async () =>
        {
            try
            {
                var view = await products.EnsureAsync(wallId, body?.Manufacturer ?? string.Empty, body?.Name ?? string.Empty);
                return Ok(DeviceHoldProduct.Of(view));
            }
            catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
            {
                return answer;
            }
        });
    }
}
