// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>An entry of a gym's log as a sentence for the app admins.</summary>
internal static class GymLogText
{
    private const string Gone = "a deleted account";

    /// <summary>The sentence; an entry of a kind that is not known here reads as its kind.</summary>
    public static string Of(GymLogView entry)
    {
        var (who, whom) = (entry.Who ?? Gone, entry.Whom ?? Gone);
        return entry.Type switch
        {
            GymLogType.HandedOver => $"{who} handed the gym over to {whom}. Before that it was run by {entry.Former ?? Gone}.",
            GymLogType.Hidden => entry.Who is null ? "Hidden, because nobody was left to run it." : $"{who} hid the gym.",
            GymLogType.Shown => $"{who} showed the gym again.",
            GymLogType.MemberSet => $"{who} made {whom} {Role(entry.Details)}.",
            GymLogType.MemberRemoved => MemberRemoved(entry, who, whom),
            GymLogType.Deleted => $"{who} deleted the gym.",
            GymLogType.WallTakenOut => $"{who} took a wall out of the gym.",
            GymLogType.Barred => $"{who} barred {whom}.",
            GymLogType.BarLifted => $"The bar of {whom} was lifted by {who}.",
            GymLogType.SectionAdded => $"{who} added the section {entry.Details}.",
            GymLogType.SectionRenamed => $"{who} renamed a section to {entry.Details}.",
            GymLogType.SectionArchived => $"{who} closed the section {entry.Details}.",
            GymLogType.SectionReopened => $"{who} opened the section {entry.Details} again.",
            GymLogType.SectionReset when entry.ByPlan => $"The setting plan reset a section: {entry.Details}.",
            GymLogType.SectionReset => $"{who} reset a section: {entry.Details}.",
            GymLogType.SectionResetUndone => $"{who} undid the reset of a section: {entry.Details}.",
            GymLogType.ContentTakenDown => $"{who} took down what {whom} had added.",
            GymLogType.ClimbersMayAdd => $"{who} let climbers add boulders and mark them as gone.",
            GymLogType.OnlyOwnRunnersOn => $"{who} set the gym to only use its own runners.",
            GymLogType.OnlyOwnRunnersOff => $"{who} no longer limits the gym to its own runners.",
            GymLogType.ClimbersMayNotAdd => $"{who} no longer lets climbers add boulders or mark them as gone.",
            GymLogType.BouldersBroughtBack => $"{who} brought back what {whom} had marked as gone.",
            GymLogType.MapPublished => $"{who} published {entry.Details} of the gym's map.",
            GymLogType.GradeLevelsChanged => $"{who} changed the gym's grades: {entry.Details}.",
            GymLogType.GradeLevelsOn => $"{who} switched the gym's own grades on.",
            GymLogType.GradeLevelsOff => $"{who} switched the gym's own grades off.",
            _ => $"{who}: {entry.Type}",
        };
    }

    // The role is kept since a takeover can take many at once: it says what to give back.
    private static string MemberRemoved(GymLogView entry, string who, string whom)
    {
        var said = entry.Who is not null && entry.Who == entry.Whom ? $"{who} gave up their role" : $"{who} took {whom}'s role away";
        return entry.Details is null ? $"{said}." : $"{said}: {entry.Details.ToLowerInvariant()}.";
    }

    // "Admin", "Moderator", or either "by invitation".
    private static string Role(string? details)
    {
        var text = (details ?? "a helper").ToLowerInvariant();
        return text.StartsWith("admin", StringComparison.Ordinal) ? $"an {text}" : text.StartsWith("mod", StringComparison.Ordinal) ? $"a {text}" : text;
    }
}
