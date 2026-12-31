// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// The cookie of a visitor without an account: a random secret, set by their first upload and renewed by each visit.
/// It signs nobody in; only Wall Training's services read it, and only on <see cref="TrainingGuestPaths"/>.
/// </summary>
public static class TrainingGuestCookie
{
    public const string Name = "__Host-bw_training_guest";

    /// <summary>Set by "Not mine": the signed-in person is not asked again until they sign out.</summary>
    public const string DeclinedName = "__Host-bw_training_declined";

    private const int SecretLength = 64;

    /// <summary>The secret this request sends, or null.</summary>
    public static string? Read(HttpContext http) =>
        http.Request.Cookies.TryGetValue(Name, out var value) && value.Length == SecretLength ? value : null;

    public static void Write(HttpContext http, string secret) =>
        http.Response.Cookies.Append(Name, secret, Options(TrainingGuests.KeptFor));

    public static void Delete(HttpContext http) => http.Response.Cookies.Delete(Name, Options(null));

    public static bool IsDeclined(HttpContext http) => http.Request.Cookies.ContainsKey(DeclinedName);

    public static void Decline(HttpContext http) => http.Response.Cookies.Append(DeclinedName, "1", Options(null));

    public static void ForgetDecline(HttpContext http) => http.Response.Cookies.Delete(DeclinedName, Options(null));

    private static CookieOptions Options(TimeSpan? lifetime) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        MaxAge = lifetime,
        Path = "/",
    };
}
