// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <summary>
/// Where "Next not checked" stands in the list of holds not checked yet. It follows the hold, not the place in the list:
/// when a save takes holds off the list, the view stays where it is (nothing is focused anew), and the next step goes
/// on from the place the focused hold had.
/// </summary>
public sealed class TrainingFocusCursor
{
    private int place;

    /// <summary>The hold looked at, or null when none (yet, or it left the list).</summary>
    public Guid? Hold { get; private set; }

    /// <summary>Raised by every step, so stepping onto the same hold centres it again.</summary>
    public int Request { get; private set; }

    /// <summary>The 1-based place of <see cref="Hold"/> in <paramref name="list"/>, or null.</summary>
    public int? PlaceIn(IReadOnlyList<Guid> list) => Hold is { } id && IndexOf(list, id) is >= 0 and var i ? i + 1 : null;

    public void Step(IReadOnlyList<Guid> list, int by)
    {
        if (list.Count == 0)
        {
            return;
        }

        var at = Hold is { } id ? IndexOf(list, id) : -1;
        var next = at >= 0
            ? (at + by + list.Count) % list.Count
            : by > 0 ? place % list.Count : (place - 1 + list.Count) % list.Count;
        (Hold, place) = (list[next], next);
        Request++;
    }

    /// <summary>After the list changed: a hold that left it is no longer looked at; the place stays for the next step.</summary>
    public void Follow(IReadOnlyList<Guid> list)
    {
        if (Hold is { } id && IndexOf(list, id) is >= 0 and var i)
        {
            place = i;
            return;
        }

        Hold = null;
    }

    private static int IndexOf(IReadOnlyList<Guid> list, Guid id)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == id)
            {
                return i;
            }
        }

        return -1;
    }
}
