using System.Security.Claims;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The app-wide admin bit of <see cref="CurrentUserService"/>: kept in line with the configured
/// AdminIdentifiers when the owner signs in themselves, never when a request acts through one of their API keys.
/// </summary>
public partial class CurrentUserService
{
    /// <summary>
    /// AdminIdentifiers is authoritative for the app-wide admin bit in BOTH directions: Role == Admin IFF the
    /// identifier is configured. Promote a configured admin that isn't yet Admin, and demote an identifier that is
    /// Admin but no longer configured, so removing someone from AdminIdentifiers actually revokes their admin. Only
    /// the Admin/User toggle is touched (Guest and other role semantics are left alone), and the branches are
    /// mutually exclusive so a single resolution never promotes and demotes.
    /// <para>
    /// A request made with an API key (a bearer key, or a session signed in with one) never promotes: the identity
    /// rebuilt from the key is not the owner's sign-in identity. It still demotes, so removing someone from
    /// AdminIdentifiers also ends their admin through their keys, but only when none of the user's stored identities
    /// is configured (<see cref="AnyStoredIdentityIsAdminAsync"/>): a configured admin keeps Admin on key requests.
    /// </para>
    /// </summary>
    private async Task SyncAdminRoleAsync(BlocwerkDbContext dbContext, User user, string identifier, ClaimsIdentity identity)
    {
        if (IsApiKeyRequest(identity))
        {
            if (user.Role == IdentityRole.Admin && !await AnyStoredIdentityIsAdminAsync(dbContext, user))
            {
                user.Role = IdentityRole.User;
                await dbContext.SaveChangesAsync();
            }

            return;
        }

        bool shouldBeAdmin = _settings.AdminIdentifiers.Contains(identifier);
        if (shouldBeAdmin && user.Role != IdentityRole.Admin)
        {
            user.Role = IdentityRole.Admin;
            await dbContext.SaveChangesAsync();
        }
        else if (!shouldBeAdmin && user.Role == IdentityRole.Admin)
        {
            user.Role = IdentityRole.User;
            await dbContext.SaveChangesAsync();
        }
    }

    /// <summary>
    /// True when a configured admin identifier ("{name}__{subject}") is the user's stored identifier, or names the
    /// subject of the stored identifier or of one of the user's linked sign-ins. The name part is what the provider
    /// called the user at sign-in and may differ from the stored one, so a subject match is enough.
    /// </summary>
    private async Task<bool> AnyStoredIdentityIsAdminAsync(BlocwerkDbContext dbContext, User user)
    {
        var subjects = await dbContext.UserIdentities
            .Where(i => i.UserId == user.Id)
            .Select(i => i.ProviderUserId)
            .ToListAsync();
        subjects.Add(user.UserAuthId);
        return _settings.AdminIdentifiers.Any(configured =>
            string.Equals(configured, user.Identifier, StringComparison.Ordinal)
            || subjects.Contains(configured.Split("__").LastOrDefault() ?? configured, StringComparer.Ordinal));
    }

    private bool IsApiKeyRequest(ClaimsIdentity identity) =>
        string.Equals(identity.AuthenticationType, ApiKeyAuthenticationHandler.SchemeName, StringComparison.Ordinal)
        || identity.HasClaim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod)
        || _apiKeySession?.IsApiKeySession == true;
}
