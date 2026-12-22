using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

public partial class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor? _accessor;
    private readonly AuthenticationStateProvider? _authenticationStateProvider;
    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly IPasswordLoginService _passwordLoginService;
    private readonly ITotpService _totpService;
    private readonly BlocwerkSettings _settings;
    private readonly IKioskContext? _kioskContext;
    private readonly IApiKeySessionContext? _apiKeySession;
    private readonly ActingUser? _actingUser;
    private readonly PublicOnlyDbContextFactory? _publicReads;
    private readonly AccountReauthThrottle _throttle;

    // Scoped service = one instance per circuit / HTTP request. The signed-in identity is stable for
    // that lifetime (sign-in/out does a full reload that starts a fresh scope), so resolve the User
    // once and reuse it. Without this a single page render fanned out to 5-6 identical Users lookups
    // (GetWall + GetSegments + GetBoulderList + GetActivity + GetHoldUsage each re-queried the user).
    private User? _cachedUser;

    // The mirror image of the cache above, for the other outcome. Resolution can also end in a
    // refusal — a tombstone, the Ghost row, a stale cookie for an account that no longer exists — and
    // that answer is just as stable for this scope. Without it the same 5-6 lookups each re-queried,
    // re-threw and re-signed-out, stacking a duplicate cookie-deletion header per call.
    private bool _resolutionRefused;

    public CurrentUserService(
        BlocwerkSettings settings,
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        IPasswordLoginService passwordLoginService,
        ITotpService totpService,
        AuthenticationStateProvider? authenticationStateProvider = null,
        IHttpContextAccessor? accessor = null,
        IKioskContext? kioskContext = null,
        IApiKeySessionContext? apiKeySession = null,
        ActingUser? actingUser = null,
        PublicOnlyDbContextFactory? publicReads = null,
        AccountReauthThrottle? throttle = null)
    {
        _throttle = throttle ?? new AccountReauthThrottle();
        _publicReads = publicReads;
        _actingUser = actingUser;
        _kioskContext = kioskContext;
        _apiKeySession = apiKeySession;
        _accessor = accessor;
        _authenticationStateProvider = authenticationStateProvider;
        _dbContextFactory = dbContextFactory;
        _passwordLoginService = passwordLoginService;
        _totpService = totpService;
        _settings = settings;
    }

    public void InvalidateCache()
    {
        if (_actingUser is not null)
        {
            _actingUser.Id = null;
        }

        _cachedUser = null;
        _resolutionRefused = false;
    }

    public async Task SetHomeWallAsync(Guid? wallId)
    {
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();

        if (wallId is { } targetWallId)
        {
            bool isMember = await dbContext.WallMembers
                .AnyAsync(m => m.WallId == targetWallId && m.UserId == user.Id);
            if (!isMember
                && await GymWallAccess.RoleAsync(dbContext, targetWallId, user.Id) is null
                && !await IsPublicAsync(targetWallId))
            {
                throw new NotAWallMemberException(
                    $"Cannot set home wall {targetWallId}: user {user.Id} is not a member of that wall, and it is not public.");
            }
        }

        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        dbUser.HomeWallId = wallId;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    private async Task<bool> IsPublicAsync(Guid wallId)
    {
        if (_publicReads is null)
        {
            return false;
        }

        await using var db = _publicReads.CreateDbContext();
        return (await PublicWalls.GrantAsync(db, wallId)).IsGranted;
    }

    public async Task SetSharesInfoOnPublicWallsAsync(bool shares)
    {
        // A person's own consent: not from a shared wall tablet, and not from a session signed in with an API key.
        EnsureNotKiosk("Changing what public walls show of you");
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        dbUser.SharedInfoBefore |= shares || dbUser.SharesInfoOnPublicWalls;
        dbUser.SharesInfoOnPublicWalls = shares;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    public async Task SetPreferFontGradesAsync(bool preferFont)
    {
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        dbUser.PreferFontGrades = preferFont;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    public async Task SetNotificationDisabledAsync(NotificationType type, bool disabled)
    {
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);

        // The stored mask is opt-OUT: set the bit to disable the type, clear it to re-enable.
        if (disabled)
        {
            dbUser.DisabledNotifications |= type;
        }
        else
        {
            dbUser.DisabledNotifications &= ~type;
        }

        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    private const int MaxDisplayNameLength = 256;

    // Blazor Server streams the upload over SignalR, so a generous ceiling is fine here — the image is
    // downscaled to at most AvatarImageEncoder.MaxEdge px before it is ever persisted, so the stored
    // bytes stay tiny.
    private const long MaxAvatarBytes = 30L * 1024 * 1024;

    private static readonly HashSet<string> AllowedAvatarContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
    };

    public async Task SetDisplayNameAsync(string? name)
    {
        var user = await GetCurrentUserAsync();

        if (DisplayNameRules.HasInvisibleCharacters(name))
        {
            throw new ArgumentException(DisplayNameRules.InvisibleCharacterMessage, nameof(name));
        }

        ProhibitedWordList.EnsureAllowedChange(name, user.CustomDisplayName);
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            trimmed = null;
        }
        else if (trimmed.Length > MaxDisplayNameLength)
        {
            trimmed = trimmed[..MaxDisplayNameLength];
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        dbUser.CustomDisplayName = trimmed;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    public async Task SetAvatarAsync(byte[]? image, string? contentType)
    {
        var user = await GetCurrentUserAsync();

        byte[]? storedImage = null;
        string? storedContentType = null;

        if (image is { Length: > 0 })
        {
            if (image.LongLength > MaxAvatarBytes)
            {
                throw new InvalidOperationException("Avatar image is too large (max 30 MB).");
            }

            if (string.IsNullOrEmpty(contentType) || !AllowedAvatarContentTypes.Contains(contentType))
            {
                throw new InvalidOperationException("Avatar image must be a JPEG, PNG or WebP file.");
            }

            if (!AvatarImageSignature.Matches(image, contentType))
            {
                throw new InvalidOperationException("That file is not the image type it says it is.");
            }

            // Downscale + re-encode server-side so avatars are stored small regardless of the source
            // resolution. Original bytes may be many MB from a phone camera; the stored copy is a
            // <=512px WebP. A decode failure surfaces to the caller's error field.
            (storedImage, storedContentType) = AvatarImageEncoder.Scale(image);
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);

        dbUser.AvatarImage = storedImage;
        dbUser.AvatarContentType = storedContentType;

        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    public async Task<DateTimeOffset> SetPasswordAsync(string loginUsername, string password, string? currentPassword)
    {
        EnsureNotKiosk("Changing the password");

        // Resolve the signed-in user first: this asserts an authenticated identity and gives the id
        // the credential is attached to. There is no path here that creates a user.
        var user = await GetCurrentUserAsync();

        EnsureNotThrottled(user.Id, AccountProof.CurrentPassword);
        try
        {
            var ended = await _passwordLoginService.SetPasswordAsync(user.Id, loginUsername, password, currentPassword);
            _throttle.Reset(user.Id, AccountProof.CurrentPassword);
            InvalidateCache();
            return ended;
        }
        catch (WrongCurrentPasswordException)
        {
            _throttle.RegisterFailure(user.Id, AccountProof.CurrentPassword);
            throw;
        }
    }

    public async Task<TotpEnrollment> BeginTotpEnrollmentAsync(string? currentPassword)
    {
        EnsureNotKiosk("Enrolling a second factor");

        var user = await GetCurrentUserAsync();

        // TOTP is a second factor on top of the password, never a standalone credential: refuse to enrol
        // until a password exists so the account can never end up with 2FA but no first factor.
        if (!user.HasPassword)
        {
            throw new InvalidOperationException("Set a password before enabling two-factor authentication.");
        }

        EnsureNotThrottled(user.Id, AccountProof.CurrentPassword);
        if (!await _passwordLoginService.IsPasswordAsync(user.Id, currentPassword))
        {
            _throttle.RegisterFailure(user.Id, AccountProof.CurrentPassword);
            throw new WrongCurrentPasswordException();
        }

        _throttle.Reset(user.Id, AccountProof.CurrentPassword);

        var secret = _totpService.GenerateSecret();
        var label = string.IsNullOrWhiteSpace(user.LoginUsername) ? user.Name : user.LoginUsername;
        var uri = _totpService.BuildOtpAuthUri(secret, label);
        var qr = _totpService.BuildQrPng(uri);

        // Store the secret PROTECTED; TotpEnabled stays false, this enrolment is pending until a code is confirmed.
        // Overwriting a previous pending secret is intentional (a restarted enrolment), overwriting one in use never
        // happens: the write itself asks, so a page from before two-factor was switched on cannot switch it off.
        var protectedSecret = _totpService.Protect(secret);
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var stored = await dbContext.Users.Where(u => u.Id == user.Id && !u.TotpEnabled)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TotpSecretProtected, protectedSecret));

        InvalidateCache();
        if (stored == 0)
        {
            throw new TotpAlreadyOnException();
        }

        return new TotpEnrollment(secret, uri, qr);
    }

    public async Task<bool> ConfirmTotpAsync(string code)
    {
        EnsureNotKiosk("Enrolling a second factor");

        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);

        if (dbUser.TotpEnabled)
        {
            InvalidateCache();
            throw new TotpAlreadyOnException();
        }

        var pending = dbUser.TotpSecretProtected;
        if (string.IsNullOrEmpty(pending))
        {
            return false;
        }

        string secret;
        try
        {
            secret = _totpService.Unprotect(pending);
        }
        catch (Exception)
        {
            return false;
        }

        if (!_totpService.Verify(secret, code))
        {
            return false;
        }

        // Only the secret whose code was just checked is switched on, not one that another page stored meanwhile.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var switchedOn = await dbContext.Users.Where(u => u.Id == user.Id && !u.TotpEnabled && u.TotpSecretProtected == pending)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TotpEnabled, true));
        if (switchedOn == 0)
        {
            return false;
        }

        await AppleLinkReset.StageAsync(dbContext, user.Id);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        InvalidateCache();
        return true;
    }

    public async Task<bool> DisableTotpAsync(string code)
    {
        EnsureNotKiosk("Disabling the second factor");

        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);

        // Step-up re-auth: a current, valid authenticator code is required to turn 2FA off, so a hijacked
        // session cannot strip the second factor. Refuse (without change) when TOTP isn't actually on.
        if (!dbUser.TotpEnabled || string.IsNullOrEmpty(dbUser.TotpSecretProtected))
        {
            return false;
        }

        string secret;
        try
        {
            secret = _totpService.Unprotect(dbUser.TotpSecretProtected);
        }
        catch (Exception)
        {
            return false;
        }

        EnsureNotThrottled(user.Id, AccountProof.TotpOff);
        if (!_totpService.Verify(secret, code))
        {
            _throttle.RegisterFailure(user.Id, AccountProof.TotpOff);
            return false;
        }

        _throttle.Reset(user.Id, AccountProof.TotpOff);
        dbUser.TotpSecretProtected = null;
        dbUser.TotpEnabled = false;
        dbUser.TotpLastUsedStep = null;
        await AppleLinkReset.StageAsync(dbContext, user.Id);
        await dbContext.SaveChangesAsync();

        InvalidateCache();
        return true;
    }

    public async Task<User?> GetUserByIdAsync(Guid id)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        return await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
    }

    public async Task<IReadOnlyList<string>> GetLinkedProvidersAsync()
    {
        var user = await GetCurrentUserAsync();

        // Only UserIdentities can name a provider. A legacy account's ORIGINAL provider is NOT recorded
        // anywhere — the legacy Identifier ("{name}__{sub}") stores the subject but no provider name, and
        // no other column or claim carries it — so a provider used ONLY on a legacy account (never
        // re-linked) cannot be shown as "Linked" here and is still offered as "Link". That is harmless:
        // the first login/link through that provider back-fills its UserIdentity (login) or a legacy
        // merge (link), after which it registers correctly. A sub-format heuristic would be fragile and
        // is deliberately avoided.
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        return await dbContext.UserIdentities
            .AsNoTracking()
            .Where(i => i.UserId == user.Id)
            .Select(i => i.Provider)
            .ToListAsync();
    }


    // Signing in stays possible: this count is not the sign-in's lockout.
    private void EnsureNotThrottled(Guid userId, AccountProof proof)
    {
        if (_throttle.IsBlocked(userId, proof))
        {
            throw new UserFacingException("Too many wrong attempts. Please wait 15 minutes and try again.");
        }
    }

    /// <summary>
    /// Refuses an account-security change while the session belongs to a kiosk tablet.
    /// </summary>
    /// <remarks>
    /// A kiosk session keeps the picked user's full authority over the WALL, but it must never be
    /// able to take over the ACCOUNT: whoever is standing at the tablet would still own the login
    /// long after the 30 minutes are up. The check lives here, next to the mutation, because these
    /// are called straight from interactive Blazor components inside the circuit, where no route
    /// middleware ever runs — hiding the buttons is not a gate.
    /// </remarks>
    // Every caller is a change only the person may make on their own device (password, second factor,
    // what public walls show of them), which a session signed in with an API key is refused as well.
    private void EnsureNotKiosk(string action)
    {
        ApiKeySessionGuard.EnsureNotApiKeySession(_apiKeySession);
        if (_kioskContext is { IsKiosk: true })
        {
            throw new KioskRestrictedException($"{action} is not available from a kiosk session.");
        }
    }
}
