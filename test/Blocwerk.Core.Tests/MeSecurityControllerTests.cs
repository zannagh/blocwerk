// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/me/security</c>: the owner's security set-up, read-only, never a secret. Who may call at all is
/// <see cref="DeviceApiRoutePostureTests"/>; the writes stay refused in a key session (<c>ApiKeySessionGuard</c>).
/// </summary>
public sealed class MeSecurityControllerTests
{
    [Fact]
    public async Task TheOwner_ReadsWhatIsSetUp_ButNoSecret()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        // The harness's current user is the acting user object itself.
        h.Owner.Email = "climber@example.test";
        h.Owner.EmailVerified = true;
        h.Owner.LoginUsername = "climber";
        h.Owner.PasswordHash = "hash";
        h.Owner.TotpEnabled = true;
        h.Owner.TotpSecretProtected = "secret";

        await using (var db = h.CreateContext())
        {
            db.RecoveryCodes.AddRange(new RecoveryCode { UserId = h.Owner.Id, CodeHash = "hash-1" }, new RecoveryCode { UserId = h.Owner.Id, CodeHash = "hash-2" });
            await db.SaveChangesAsync();
        }

        var codes = new RecoveryCodeService(h.CurrentUser, Substitute.For<IAccountReauthService>(), h.DbContextFactory, null!);
        var controller = new MeSecurityController(h.CurrentUser, codes)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
        var state = Assert.IsType<DeviceSecurityState>(Assert.IsType<OkObjectResult>(await controller.Get()).Value);

        Assert.Equal(("climber@example.test", true, true, "climber", true), (state.Email, state.EmailVerified, state.HasPassword, state.LoginUsername, state.TotpEnabled));
        Assert.Equal((2, MeSecurityController.ManagePath), (state.RecoveryCodesLeft, state.ManageUrl));
        var json = System.Text.Json.JsonSerializer.Serialize(state);
        Assert.DoesNotContain("hash", json, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", json, StringComparison.Ordinal);
    }
}
