// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>Writes what an edit says about a hold's pull direction and about the one a model suggests.</summary>
internal static class HoldPullWriter
{
    /// <summary>
    /// Writes the edit's direction. One that is a kept suggestion only while the hold still has a suggestion: otherwise somebody
    /// set or removed it meanwhile, and a guess must not replace that.
    /// </summary>
    /// <exception cref="UserFacingException">The direction has none.</exception>
    public static void Write(Hold hold, HoldEdit edit)
    {
        if (edit.Pull.HasValue && !(edit.PullWasSuggested && hold.GetProposedPull() is null))
        {
            if (edit.Pull.Value is { } pull && !Hold.IsValidPull(pull))
            {
                throw new UserFacingException("That pull direction has no direction on the photo. Draw it again.");
            }

            hold.SetPull(edit.Pull.Value);
        }

        if (edit.DropProposedPull)
        {
            hold.DropProposedPull();
        }
    }
}
