// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The picked hold's card (WallHoldCard.razor). It stands in the options of the Select tool, before the fields every editor
/// has; wall-editor-face.css lays both out as one card, below the photo on a phone and at the right on a wide screen.
/// </summary>
public partial class WallPhotoEditor
{
    private Guid? selectedHoldId;

    /// <summary>Whether the card shows all fields on a phone; a wide screen always does. It stays so from hold to hold, until none is picked.</summary>
    private bool holdCardOpen;

    private Guid? _selectedHoldId
    {
        get => selectedHoldId;
        set
        {
            selectedHoldId = value;
            holdCardOpen &= value is not null;
        }
    }

    /// <summary>The classes that make the options a card, after those of today's editor.</summary>
    private string? HoldCardClass =>
        !HasPhoneFace || HoldById(_selectedHoldId) is not { } hold || pendingDeleteHoldId == hold.Id ? null
        : " wall-hold-card" + (holdCardOpen ? " is-open" : null) + (stackPickHoldId == hold.Id ? " is-picking" : null);

    private bool IsMarkedChanged(Hold hold) => ChangeReview ? hold.NeedsReview : _markChangedHoldIds.Contains(hold.Id);

    /// <summary>What the options offer for it: at once where an update is reviewed, with the save elsewhere.</summary>
    private Task ToggleChangedAsync(Hold hold) =>
        !ChangeReview ? ToggleMarkChangedAsync(hold.Id)
        : hold.NeedsReview ? MarkSelectedUnchanged(hold.Id) : MarkSelectedModified(hold.Id);

    private string AboutHold(Hold hold)
    {
        var parts = new List<string>();
        if (shownUsage is not null)
        {
            var boulders = ShownUsageOf(hold).Count;
            parts.Add(boulders switch { 0 => "no boulder uses it", 1 => "used by 1 boulder", _ => $"used by {boulders} boulders" });
        }

        if (_markChangedHoldIds.Contains(hold.Id))
        {
            parts.Add("changed on save");
        }
        else if (hold.NeedsReview)
        {
            parts.Add("marked as changed");
        }

        if (BaseOf(hold) is { } lower)
        {
            parts.Add($"sits on {StackLabel(lower)}");
        }

        var line = string.Join(", ", parts);
        return line.Length == 0 ? line : char.ToUpperInvariant(line[0]) + line[1..];
    }

    private void LetGo()
    {
        CancelStackPick();
        _selectedHoldId = null;
    }

    private void EditShapeOf(Hold hold)
    {
        PickOnPhone(HoldTouchupTool.Shape);
        BeginShapeEdit(hold);
    }

    private void RenameHold(Hold hold, string? name)
    {
        if ((string.IsNullOrWhiteSpace(name) ? null : name.Trim()) != hold.Name)
        {
            SetHoldName(hold, name);
        }
    }
}
