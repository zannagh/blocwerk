using System.Security.Claims;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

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
    /// A request made with an API key (a bearer key, or a session signed in with one) never changes the role: the
    /// key's identity is not the owner's sign-in identity, so comparing it with AdminIdentifiers flipped the owner's
    /// role on every key request.
    /// </para>
    /// </summary>
    private async Task SyncAdminRoleAsync(BlocwerkDbContext dbContext, User user, string identifier, ClaimsIdentity identity)
    {
        if (IsApiKeyRequest(identity))
        {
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

    private bool IsApiKeyRequest(ClaimsIdentity identity) =>
        string.Equals(identity.AuthenticationType, ApiKeyAuthenticationHandler.SchemeName, StringComparison.Ordinal)
        || identity.HasClaim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod)
        || _apiKeySession?.IsApiKeySession == true;
}
