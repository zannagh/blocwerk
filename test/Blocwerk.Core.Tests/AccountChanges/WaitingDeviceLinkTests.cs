// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What was begun before a new password and waits: a device link, a code to reset the password.</summary>
public sealed class WaitingDeviceLinkTests : IDisposable
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Device = "Phone";

    private readonly WallTestHarness h = new();
    private readonly IApiKeyService keys = Substitute.For<IApiKeyService>();

    public WaitingDeviceLinkTests() => keys.CreateDeviceKeyAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
        .Returns(c => (new ApiKey { UserId = c.ArgAt<Guid>(0), Name = c.ArgAt<string>(1), KeyHash = "hash", Prefix = "bw" }, "token"));

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task AWaitingLink_IsFinished_OnlyByAnAccountInGoodOrder(bool newPassword, bool suspended, bool linked)
    {
        var (user, other) = (await AddUserAsync("anna"), await AddUserAsync("bert"));
        var (code, othersCode) = (await AddLinkAsync(user), await AddLinkAsync(other));
        if (newPassword)
        {
            await Passwords().ResetPasswordAsync(user, "another-horse-2");
        }

        if (suspended)
        {
            await using var db = h.CreateContext();
            await db.Users.Where(u => u.Id == user).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        Assert.Equal(linked, await Links().ExchangeAsync(code, Verifier, Device) is not null);
        Assert.NotNull(await Links().ExchangeAsync(othersCode, Verifier, Device));
    }

    [Fact]
    public async Task ANewPassword_UsesUpTheAccountsOwnResetCodes_AndNoOthers()
    {
        var (user, other) = (await AddUserAsync("anna"), await AddUserAsync("bert"));
        await using (var db = h.CreateContext())
        {
            db.EmailVerificationCodes.AddRange(
                Code(user, EmailVerificationPurpose.PasswordReset), Code(user, EmailVerificationPurpose.VerifyEmail), Code(other, EmailVerificationPurpose.PasswordReset));
            await db.SaveChangesAsync();
        }

        await Passwords().SetPasswordAsync(user, "anna", "another-horse-2", null);

        await using var after = h.CreateContext();
        var open = await after.EmailVerificationCodes.Where(c => c.ConsumedUtc == null).ToListAsync();
        Assert.Equal(2, open.Count);
        Assert.DoesNotContain(open, c => c.UserId == user && c.Purpose == EmailVerificationPurpose.PasswordReset);
    }

    public void Dispose() => h.Dispose();

    private static EmailVerificationCode Code(Guid user, EmailVerificationPurpose purpose) => new()
    {
        Purpose = purpose, Email = $"{user:N}@example.test", CodeHash = "hash", UserId = user, ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(10),
    };

    private PasswordLoginService Passwords() => new(h.DbContextFactory, h.PasswordService);

    private DeviceLinkService Links() => new(h.DbContextFactory, keys, NullLogger<DeviceLinkService>.Instance);

    private async Task<string> AddLinkAsync(Guid user)
    {
        var code = DeviceLinkPkce.CreateCode();
        await using var db = h.CreateContext();
        db.DeviceLinkCodes.Add(new DeviceLinkCode
        {
            UserId = user,
            CodeHash = DeviceLinkPkce.Hash(code),
            CodeChallenge = DeviceLinkPkce.Challenge(Verifier),
            DeviceName = Device,
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(1),
        });
        await db.SaveChangesAsync();
        return code;
    }

    private async Task<Guid> AddUserAsync(string name)
    {
        var user = new User { Identifier = $"{name}__{Guid.NewGuid():N}", DisplayName = name };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }
}
