using System.Security.Claims;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;

namespace Blocwerk.Authentication.Authorization;

/// <summary>
/// Reads the API-key specific claims back off a <see cref="ClaimsPrincipal"/>, so controllers do
/// not have to know the claim type strings.
/// </summary>
public static class ApiKeyPrincipalExtensions
{
    /// <summary>True when the principal authenticated through the API key scheme.</summary>
    public static bool IsApiKeyPrincipal(this ClaimsPrincipal principal)
    {
        return principal.Identities.Any(i =>
            i.IsAuthenticated
            && string.Equals(i.AuthenticationType, ApiKeyAuthenticationHandler.SchemeName, StringComparison.Ordinal));
    }

    /// <summary>The scope of the API key the request authenticated with, or null when there is none.</summary>
    public static ApiKeyScope? GetApiKeyScope(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ApiKeyClaimTypes.Scope);
        if (value is null || !Enum.TryParse<ApiKeyScope>(value, ignoreCase: false, out var scope))
        {
            return null;
        }

        return scope;
    }

    /// <summary>
    /// True when the request authenticated with a PERSONAL key (User scope, no wall) that its owner
    /// allowed to change walls. The one test the widened write routes apply to personal keys.
    /// </summary>
    public static bool IsWritablePersonalKey(this ClaimsPrincipal principal)
    {
        return principal.IsApiKeyPrincipal()
            && principal.GetApiKeyScope() == ApiKeyScope.User
            && principal.GetApiKeyWallId() is null
            && principal.HasClaim(ApiKeyClaimTypes.AllowWrite, "true");
    }

    /// <summary>
    /// True when the request authenticated with a WALL key for <paramref name="wallId"/> that its owner
    /// allowed to change the wall. Wall keys sit on devices and must be assumed to leak, so the wall-admin
    /// machine API (captures, 3D model, hold shapes) needs this explicit grant on top of the wall binding.
    /// </summary>
    public static bool IsWritableWallKey(this ClaimsPrincipal principal, Guid wallId)
    {
        return principal.IsApiKeyPrincipal()
            && principal.GetApiKeyScope() == ApiKeyScope.Wall
            && principal.GetApiKeyWallId() == wallId
            && principal.HasClaim(ApiKeyClaimTypes.AllowWrite, "true");
    }

    /// <summary>
    /// True when the request authenticated with a personal key minted by linking a device (the companion app). Plain
    /// personal keys answer false.
    /// </summary>
    public static bool IsDeviceKey(this ClaimsPrincipal principal)
    {
        return principal.IsApiKeyPrincipal()
            && principal.GetApiKeyScope() == ApiKeyScope.User
            && principal.HasClaim(ApiKeyClaimTypes.Device, "true");
    }

    /// <summary>True for a linked device, and for a personal key its owner allowed to log climbs.</summary>
    public static bool MayLogClimbs(this ClaimsPrincipal principal)
    {
        return principal.IsDeviceKey()
            || (principal.IsApiKeyPrincipal()
                && principal.GetApiKeyScope() == ApiKeyScope.User
                && principal.HasClaim(ApiKeyClaimTypes.AllowLogging, "true"));
    }

    /// <summary>The id of the API key the request authenticated with, or null when there is none.</summary>
    public static Guid? GetApiKeyId(this ClaimsPrincipal principal)
    {
        return ParseGuid(principal.FindFirstValue(ApiKeyClaimTypes.ApiKeyId));
    }

    /// <summary>The wall a wall-scoped key is bound to, or null for any other principal.</summary>
    public static Guid? GetApiKeyWallId(this ClaimsPrincipal principal)
    {
        return ParseGuid(principal.FindFirstValue(ApiKeyClaimTypes.WallId));
    }

    private static Guid? ParseGuid(string? value)
    {
        if (value is null || !Guid.TryParse(value, out var parsed))
        {
            return null;
        }

        return parsed;
    }
}
