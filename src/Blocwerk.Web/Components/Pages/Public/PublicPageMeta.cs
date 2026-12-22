// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>
/// The head tags of the static public pages: a link preview with the wall's name, description and photo, and "noindex".
/// Never a person's name: not the setter, not a commenter, so a preview or a search engine keeps nothing of somebody who
/// turns sharing off later.
/// </summary>
public static class PublicPageMeta
{
    private const int DescriptionLimit = 200;

    /// <summary>The tags of a wall page.</summary>
    /// <param name="wall">The wall's document.</param>
    /// <param name="origin">The site's scheme and host (no trailing slash), for the absolute image address; null for a relative one.</param>
    /// <returns>Name and content pairs (<c>og:*</c> ones are properties).</returns>
    public static IReadOnlyList<(string Key, string Value)> ForWall(WallDocument wall, string? origin) =>
        Tags(wall.Name, wall.Description, PhotoUrl(wall), origin);

    /// <summary>The tags of a boulder page.</summary>
    /// <param name="wall">The wall's document.</param>
    /// <param name="boulder">The boulder.</param>
    /// <param name="origin">The site's scheme and host, or null.</param>
    /// <returns>Name and content pairs.</returns>
    public static IReadOnlyList<(string Key, string Value)> ForBoulder(WallDocument wall, BouldersDocumentBoulder boulder, string? origin)
    {
        // A circuit shows its range, as in the lists.
        var grade = string.IsNullOrWhiteSpace(boulder.Grade) ? null : LapGrades.Label(boulder.Grade, boulder.LapGrades);
        return Tags(
            grade is null ? $"{boulder.Name} on {wall.Name}" : $"{boulder.Name} ({grade}) on {wall.Name}",
            $"{boulder.Name}, a {(grade is null ? string.Empty : grade + " ")}{(boulder.LapGrades is { Count: > 0 } ? "circuit" : "boulder")} on {wall.Name}, a public wall on Blocwerk.",
            PhotoUrl(wall),
            origin);
    }

    /// <summary>The site's scheme and host as this request saw them.</summary>
    /// <param name="http">The request, or null.</param>
    /// <returns>For example <c>https://blocwerk.example</c>; null without a request.</returns>
    public static string? Origin(Microsoft.AspNetCore.Http.HttpContext? http) =>
        http is null ? null : $"{http.Request.Scheme}://{http.Request.Host}";

    /// <summary>The wall's photo: its own, else the first panel's.</summary>
    /// <param name="wall">The wall's document.</param>
    /// <returns>The path, or null when the wall has no photo.</returns>
    public static string? PhotoUrl(WallDocument wall)
    {
        if (AssetUrls.IsSha(wall.PhotoSha))
        {
            return AssetUrls.WallPhoto(wall.WallId, wall.PhotoSha);
        }

        var panel = wall.Panels.OrderBy(p => p.Row).ThenBy(p => p.Col).FirstOrDefault(p => AssetUrls.IsSha(p.Sha));
        return panel is null ? null : AssetUrls.Hashed(wall.WallId, panel.Sha);
    }

    private static List<(string Key, string Value)> Tags(string title, string? description, string? image, string? origin)
    {
        var tags = new List<(string, string)>
        {
            ("robots", "noindex"),
            ("og:type", "website"),
            ("og:site_name", "Blocwerk"),
            ("og:title", title),
            ("og:description", Clip(string.IsNullOrWhiteSpace(description) ? "A public climbing wall on Blocwerk." : description)),
        };
        if (image is not null)
        {
            tags.Add(("og:image", origin is null ? image : origin + image));
        }

        return tags;
    }

    private static string Clip(string text)
    {
        var one = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (one.Length <= DescriptionLimit)
        {
            return one;
        }

        // Whole characters only: a cut inside a surrogate pair or an emoji sequence would leave half of it.
        var end = 0;
        while (end < one.Length && end + System.Globalization.StringInfo.GetNextTextElementLength(one, end) <= DescriptionLimit - 1)
        {
            end += System.Globalization.StringInfo.GetNextTextElementLength(one, end);
        }

        return one[..end] + "…";
    }
}
