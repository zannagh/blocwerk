// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>What the person chose for themselves, taken off the row that stays.</summary>
public partial class AccountDeletionService
{
    private static void ResetChoices(User user)
    {
        var unset = new User { Identifier = string.Empty };
        user.PreferFontGrades = unset.PreferFontGrades;
        user.PrefersUsualScaleInGyms = unset.PrefersUsualScaleInGyms;
        user.ProgressionWindowDays = unset.ProgressionWindowDays;
        user.ProgressionGroupBy = unset.ProgressionGroupBy;
        user.DisabledNotifications = unset.DisabledNotifications;
    }
}
