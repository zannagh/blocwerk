using Microsoft.AspNetCore.Authorization;

namespace Blocwerk.Authentication.Authorization;

/// <summary>
/// Marker for the browser's gallery byte route: satisfied by a signed-in human or by an anonymous
/// viewer who brought a wall share token, never by an API key. See
/// <see cref="WallGalleryImageHandler"/>. The sync routes' variant (<see cref="BlocwerkPolicies.WallSync"/>) also admits a
/// linked device key, and the public read routes' variant (<see cref="BlocwerkPolicies.PublicRead"/>) a caller with no
/// credential and no token while the instance runs public walls.
/// </summary>
/// <param name="admitsDeviceKeys">True to let a linked device key through as well.</param>
/// <param name="admitsNoCredential">True to let a caller with no credential and no token through while public walls are on.</param>
public sealed class WallGalleryImageRequirement(bool admitsDeviceKeys = false, bool admitsNoCredential = false) : IAuthorizationRequirement
{
    /// <summary>
    /// True when a caller with nothing at all satisfies the requirement while the instance switch for public walls is on
    /// (the public read routes). The endpoint's grant then decides whether the wall is public; with the switch off the
    /// requirement is the sync routes' one.
    /// </summary>
    public bool AdmitsNoCredential { get; } = admitsNoCredential;

    /// <summary>True when a linked device key satisfies the requirement (the sync routes); every other key never does.</summary>
    public bool AdmitsDeviceKeys { get; } = admitsDeviceKeys;
}
