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
    /// called the user at sign-in and may differ from the stored one, so a subject match is enough. An entry names no
    /// provider, though: a subject another account carries too (issued by a different provider) does not count.
    /// </summary>
    private async Task<bool> AnyStoredIdentityIsAdminAsync(BlocwerkDbContext dbContext, User user)
    {
        if (_settings.AdminIdentifiers.Contains(user.Identifier, StringComparer.Ordinal))
        {
            return true;
        }

        var subjects = await dbContext.UserIdentities
            .Where(i => i.UserId == user.Id)
            .Select(i => i.ProviderUserId)
            .ToListAsync();
        subjects.Add(user.UserAuthId);
        foreach (var subject in _settings.AdminIdentifiers.Select(c => c.Split("__").Last()))
        {
            if (subjects.Contains(subject, StringComparer.Ordinal) && !await AnotherAccountCarriesAsync(dbContext, user.Id, subject))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<bool> AnotherAccountCarriesAsync(BlocwerkDbContext dbContext, Guid userId, string subject) =>
        await dbContext.UserIdentities.IgnoreQueryFilters().AnyAsync(i => i.UserId != userId && i.ProviderUserId == subject)
        || await dbContext.Users.IgnoreQueryFilters().AnyAsync(u => u.Id != userId && u.Identifier.EndsWith("__" + subject));

    private bool IsApiKeyRequest(ClaimsIdentity identity) =>
        string.Equals(identity.AuthenticationType, ApiKeyAuthenticationHandler.SchemeName, StringComparison.Ordinal)
        || identity.HasClaim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod)
        || _apiKeySession?.IsApiKeySession == true;
}
