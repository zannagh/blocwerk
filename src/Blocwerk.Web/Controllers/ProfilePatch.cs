// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The body of <c>PATCH /api/v1/me/profile</c>, read as a merge patch: a field that is absent stays as it is, a field
/// that is present is set, and <c>null</c> clears the fields that may be empty (display name, home wall, home gym).
/// </summary>
/// <param name="SetsDisplayName">True when <c>displayName</c> was sent.</param>
/// <param name="DisplayName">The custom display name; null or blank resets to the account name.</param>
/// <param name="SetsHomeWall">True when <c>homeWallId</c> was sent.</param>
/// <param name="HomeWallId">The home wall, or null for none.</param>
/// <param name="SetsHomeGym">True when <c>homeGymId</c> was sent.</param>
/// <param name="HomeGymId">The home gym, or null for none.</param>
/// <param name="PreferFontGrades">True for Fontainebleau, false for the V scale, null when <c>gradeScale</c> was not sent.</param>
/// <param name="SharesInfoOnPublicWalls">The "allow sharing my info on public walls" switch, null when <c>sharesInfoOnPublicWalls</c> was not sent.</param>
/// <param name="SharesInfoInGyms">The "allow sharing my info in gyms" switch, null when <c>sharesInfoInGyms</c> was not sent.</param>
/// <param name="ShownOnPublicWalls">The answer to what visitors of public walls see, null when <c>shownOnPublicWalls</c> was not sent.</param>
/// <param name="ShownInGyms">The same for gyms, null when <c>shownInGyms</c> was not sent.</param>
/// <param name="TimeZone">A known zone name ("Europe/Berlin"), or null when <c>timeZone</c> was not sent.</param>
/// <param name="Notifications">Per notification type: true to receive it, false to opt out.</param>
/// <param name="PrefersUsualScaleInGyms">True for the person's usual scale in gyms with grades of their own, false for the gym's, null when <c>gymGrades</c> was not sent.</param>
public sealed record ProfilePatch(
    bool SetsDisplayName,
    string? DisplayName,
    bool SetsHomeWall,
    Guid? HomeWallId,
    bool SetsHomeGym,
    Guid? HomeGymId,
    bool? PreferFontGrades,
    bool? SharesInfoOnPublicWalls,
    bool? SharesInfoInGyms,
    ShownAs? ShownOnPublicWalls,
    ShownAs? ShownInGyms,
    string? TimeZone,
    IReadOnlyDictionary<NotificationType, bool> Notifications,
    bool? PrefersUsualScaleInGyms = null)
{
    /// <summary>The longest display name the web's field accepts.</summary>
    public const int MaxDisplayNameLength = 256;

    /// <summary>The grade scale names on the wire.</summary>
    public const string FontScale = "font";

    /// <summary>The V scale's name on the wire.</summary>
    public const string VScale = "v";

    /// <summary>In gyms with grades of their own, the gym's grades, as <c>gymGrades</c> names them.</summary>
    public const string GymsGrades = "gym";

    /// <summary>There, the person's usual scale.</summary>
    public const string UsualScale = "usual";

    /// <summary>Reads <paramref name="body"/>, or names the first thing wrong with it.</summary>
    public static (ProfilePatch? Patch, string? Error) Parse(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
        {
            return (null, "The body must be a JSON object.");
        }

        var patch = new ProfilePatch(false, null, false, null, false, null, null, null, null, null, null, null, new Dictionary<NotificationType, bool>());
        foreach (var property in body.EnumerateObject())
        {
            var (next, error) = Apply(patch, property);
            if (error is not null)
            {
                return (null, error);
            }

            patch = next!;
        }

        if (patch is { HomeWallId: not null, HomeGymId: not null })
        {
            return (null, "Send either homeWallId or homeGymId, not both.");
        }

        // The switch and the answer set the same thing: together they could contradict each other.
        var both = patch is { SharesInfoOnPublicWalls: not null, ShownOnPublicWalls: not null }
            or { SharesInfoInGyms: not null, ShownInGyms: not null };
        return both
            ? (null, "Send either the sharesInfo switch or the shown answer of a place, not both.")
            : (patch, null);
    }

    private static (ProfilePatch? Patch, string? Error) Apply(ProfilePatch patch, JsonProperty property) =>
        property.Name switch
        {
            "displayName" => ReadDisplayName(patch, property.Value),
            "homeWallId" => ReadHomeWall(patch, property.Value),
            "homeGymId" => ReadHomeGym(patch, property.Value),
            "gradeScale" => ReadGradeScale(patch, property.Value),
            "gymGrades" => ReadGymGrades(patch, property.Value),
            "sharesInfoOnPublicWalls" => ReadSharesInfo(patch, property.Value),
            "sharesInfoInGyms" => ReadSharesInfoInGyms(patch, property.Value),
            "shownOnPublicWalls" => ProfileShownAs.TryParse(property.Value, out var walls)
                ? (patch with { ShownOnPublicWalls = walls }, null) : (null, ProfileShownAs.Message(property.Name)),
            "shownInGyms" => ProfileShownAs.TryParse(property.Value, out var gyms)
                ? (patch with { ShownInGyms = gyms }, null) : (null, ProfileShownAs.Message(property.Name)),
            "timeZone" => ReadTimeZone(patch, property.Value),
            "notifications" => ReadNotifications(patch, property.Value),
            _ => (null, $"Unknown field '{property.Name}'."),
        };

    private static (ProfilePatch? Patch, string? Error) ReadDisplayName(ProfilePatch patch, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return (patch with { SetsDisplayName = true, DisplayName = null }, null);
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return (null, "displayName must be a string or null.");
        }

        var name = value.GetString()!;
        if (DisplayNameRules.HasInvisibleCharacters(name))
        {
            return (null, DisplayNameRules.InvisibleCharacterMessage);
        }

        return name.Trim().Length > MaxDisplayNameLength
            ? (null, $"displayName must be at most {MaxDisplayNameLength} characters.")
            : (patch with { SetsDisplayName = true, DisplayName = name }, null);
    }

    private static (ProfilePatch? Patch, string? Error) ReadSharesInfo(ProfilePatch patch, JsonElement value) =>
        value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? (patch with { SharesInfoOnPublicWalls = value.GetBoolean() }, null)
            : (null, "sharesInfoOnPublicWalls must be true or false.");

    private static (ProfilePatch? Patch, string? Error) ReadSharesInfoInGyms(ProfilePatch patch, JsonElement value) =>
        value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? (patch with { SharesInfoInGyms = value.GetBoolean() }, null)
            : (null, "sharesInfoInGyms must be true or false.");

    private static (ProfilePatch? Patch, string? Error) ReadTimeZone(ProfilePatch patch, JsonElement value) =>
        value.ValueKind == JsonValueKind.String && PersonDay.IsZone(value.GetString())
            ? (patch with { TimeZone = value.GetString() }, null)
            : (null, "timeZone must be a known zone name such as \"Europe/Berlin\".");

    private static (ProfilePatch? Patch, string? Error) ReadHomeWall(ProfilePatch patch, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return (patch with { SetsHomeWall = true, HomeWallId = null }, null);
        }

        return value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var wallId)
            ? (patch with { SetsHomeWall = true, HomeWallId = wallId }, null)
            : (null, "homeWallId must be a wall id or null.");
    }

    private static (ProfilePatch? Patch, string? Error) ReadHomeGym(ProfilePatch patch, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return (patch with { SetsHomeGym = true, HomeGymId = null }, null);
        }

        return value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var gymId)
            ? (patch with { SetsHomeGym = true, HomeGymId = gymId }, null)
            : (null, "homeGymId must be a gym id or null.");
    }

    private static (ProfilePatch? Patch, string? Error) ReadGradeScale(ProfilePatch patch, JsonElement value)
    {
        var scale = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return scale switch
        {
            FontScale => (patch with { PreferFontGrades = true }, null),
            VScale => (patch with { PreferFontGrades = false }, null),
            _ => (null, "gradeScale must be \"font\" or \"v\"."),
        };
    }

    private static (ProfilePatch? Patch, string? Error) ReadGymGrades(ProfilePatch patch, JsonElement value)
    {
        var shown = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return shown switch
        {
            GymsGrades => (patch with { PrefersUsualScaleInGyms = false }, null),
            UsualScale => (patch with { PrefersUsualScaleInGyms = true }, null),
            _ => (null, "gymGrades must be \"gym\" or \"usual\"."),
        };
    }

    private static (ProfilePatch? Patch, string? Error) ReadNotifications(ProfilePatch patch, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return (null, "notifications must be an object of type names to true or false.");
        }

        var settings = new Dictionary<NotificationType, bool>(patch.Notifications);
        foreach (var entry in value.EnumerateObject())
        {
            if (!ProfileNotifications.TryParse(entry.Name, out var type))
            {
                return (null, $"Unknown notification type '{entry.Name}'.");
            }

            if (entry.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return (null, $"notifications.{entry.Name} must be true or false.");
            }

            settings[type] = entry.Value.GetBoolean();
        }

        return (patch with { Notifications = settings }, null);
    }
}
