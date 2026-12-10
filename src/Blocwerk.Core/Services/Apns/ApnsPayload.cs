// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// Turns the web push message (<see cref="PushPayload"/>) into the APNs JSON body. The app reads <c>url</c> (a path on
/// the instance, as the web uses it) and <c>instance</c> (the instance address the app registered with) to open the
/// page on tap; <c>thread-id</c> groups a boulder's or wall's notices. Nothing else about anyone is added.
/// </summary>
public static class ApnsPayload
{
    /// <summary>The longest <c>apns-collapse-id</c> Apple accepts, in bytes.</summary>
    public const int MaxCollapseIdBytes = 64;

    /// <summary>The APNs body for <paramref name="payload"/>.</summary>
    public static string Build(PushPayload payload, string? instanceUrl)
    {
        var body = new JsonObject
        {
            ["aps"] = new JsonObject
            {
                ["alert"] = new JsonObject { ["title"] = payload.Title, ["body"] = payload.Body },
                ["sound"] = "default",
                ["thread-id"] = payload.Tag,
            },
            ["url"] = payload.Url,
            ["tag"] = payload.Tag,
        };
        if (!string.IsNullOrWhiteSpace(instanceUrl))
        {
            body["instance"] = instanceUrl;
        }

        return body.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    /// <summary>The tag as an <c>apns-collapse-id</c>: a newer notice with the same tag replaces the older one.</summary>
    public static string CollapseId(string tag)
    {
        if (Encoding.UTF8.GetByteCount(tag) <= MaxCollapseIdBytes)
        {
            return tag;
        }

        var cut = tag.Length;
        while (Encoding.UTF8.GetByteCount(tag.AsSpan(0, cut)) > MaxCollapseIdBytes)
        {
            cut--;
        }

        return tag[..cut];
    }
}
