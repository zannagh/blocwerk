// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Controllers;

/// <summary>The names of <see cref="ShownAs"/> on the wire.</summary>
internal static class ProfileShownAs
{
    /// <summary>The answer's name.</summary>
    public static string Name(ShownAs answer) => answer switch
    {
        ShownAs.Name => "name",
        ShownAs.MadeUp => "madeUp",
        _ => "nothing",
    };

    /// <summary>Reads one of the three names, spelled exactly so.</summary>
    public static bool TryParse(JsonElement value, out ShownAs answer)
    {
        var sent = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        foreach (var known in Enum.GetValues<ShownAs>())
        {
            if (Name(known) == sent)
            {
                answer = known;
                return true;
            }
        }

        answer = default;
        return false;
    }

    /// <summary>What a field with anything else is answered.</summary>
    public static string Message(string field) => $"{field} must be \"nothing\", \"madeUp\" or \"name\".";
}
