namespace Blocwerk.Authentication.Authorization;

/// <summary>
/// Names of the authorization policies registered by
/// <see cref="AuthenticationServices.ConfigureAuthenticationAndAuthorization"/>. Controllers
/// reference these constants instead of repeating the strings.
/// </summary>
public static class BlocwerkPolicies
{
    /// <summary>Requires an API-key principal whose key is scoped to a single wall.</summary>
    public const string WallApiKey = "WallApiKey";

    /// <summary>Requires an API-key principal whose key stands in for its owning user.</summary>
    public const string UserApiKey = "UserApiKey";

    /// <summary>Requires an API-key principal of either scope.</summary>
    public const string AnyApiKey = "AnyApiKey";

    /// <summary>
    /// Requires an API-key principal minted for the whole installation — the deploy hook, not a
    /// wall device and not a person's script. Never satisfied by a wall, user or kiosk key.
    /// </summary>
    public const string InstallationApiKey = "InstallationApiKey";

    /// <summary>
    /// A signed-in human (cookie) OR a PERSONAL API key (<c>User</c> scope, no wall) with
    /// <c>AllowWrite</c>, standing in for its owner. Never satisfied by a wall, kiosk or installation key,
    /// nor by a personal key without write access. For routes whose service
    /// already decides per wall from the acting user, so the key meets exactly the cookie user's checks.
    /// </summary>
    public const string HumanOrUserApiKey = "HumanOrUserApiKey";

    /// <summary>
    /// Guards the browser's gallery byte route: a signed-in human or an anonymous share-token
    /// viewer, never an API key.
    /// </summary>
    public const string WallGalleryImage = "WallGalleryImage";

    /// <summary>
    /// Guards the offline client's sync routes (documents, assets, manifest, wall feed): everything
    /// <see cref="WallGalleryImage"/> admits, plus a linked device key (the companion app). Never a plain personal key, nor
    /// a wall, kiosk or installation key.
    /// </summary>
    public const string WallSync = "WallSync";

    /// <summary>
    /// Guards the routes a reader of a public wall uses (documents, assets, the wall feed, the share reads, a visit's avatars): everything
    /// <see cref="WallSync"/> admits, plus a caller with no credential and no share token while the instance switch for
    /// public walls is on. It only lets the caller ask; the route's grant decides whether the wall is public. With the
    /// switch off it is <see cref="WallSync"/>. Never a plain personal key, nor a wall, kiosk or installation key.
    /// </summary>
    public const string PublicRead = "PublicRead";

    /// <summary>
    /// A linked device key only (a personal key minted by the companion app's sign-in): the <c>/api/v1/me</c> aliases of the
    /// offline client's own-data routes. Never satisfied by a cookie, a plain personal key or any other key.
    /// </summary>
    public const string DeviceApiKey = "DeviceApiKey";

    /// <summary>
    /// A linked device key, or a personal key its owner allowed to log climbs (<c>ApiKey.AllowLogging</c>): finding a gym,
    /// the caller's own climbs there and in no gym, and adding a past session. Never satisfied by any other key or a cookie.
    /// </summary>
    public const string LoggingApiKey = "LoggingApiKey";

    /// <summary>
    /// Guards the app-wide administration area: a signed-in user whose role is
    /// <see cref="Blocwerk.Core.Enums.IdentityRole.Admin"/>. The role is not a claim, so the policy
    /// is decided by <see cref="AppAdminHandler"/> against the database, not the principal.
    /// </summary>
    public const string AppAdmin = "AppAdmin";
}
