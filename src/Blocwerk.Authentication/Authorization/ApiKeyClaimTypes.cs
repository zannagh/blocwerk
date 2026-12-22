namespace Blocwerk.Authentication.Authorization;

/// <summary>
/// Claim types carried by a principal that authenticated with an API key. They are namespaced with
/// <c>blocwerk:</c> so they cannot collide with the OAuth/JWT claims of a signed-in user.
/// </summary>
public static class ApiKeyClaimTypes
{
    /// <summary>The key's scope, as the name of an <c>ApiKeyScope</c> value ("Wall" or "User").</summary>
    public const string Scope = "blocwerk:apikey_scope";

    /// <summary>The id of the <c>ApiKey</c> row the request authenticated with.</summary>
    public const string ApiKeyId = "blocwerk:apikey_id";

    /// <summary>The wall a wall-scoped key is bound to. Absent on user-scoped keys.</summary>
    public const string WallId = "blocwerk:wall_id";

    /// <summary>
    /// Present (value "true") only on a personal or wall key its owner allowed to change walls
    /// (<c>ApiKey.AllowWrite</c>). Absent otherwise.
    /// </summary>
    public const string AllowWrite = "blocwerk:apikey_write";

    /// <summary>Present (value "true") only on a personal key its owner allowed to log climbs (<c>ApiKey.AllowLogging</c>).</summary>
    public const string AllowLogging = "blocwerk:apikey_log";

    /// <summary>Present (value "true") only on a personal key minted by a device link (<c>ApiKey.IsDevice</c>).</summary>
    public const string Device = "blocwerk:apikey_device";
}
