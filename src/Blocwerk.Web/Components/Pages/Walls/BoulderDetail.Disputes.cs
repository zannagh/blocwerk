// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>The mark on a disputed grade in the header and the lap table, from the votes the page shows.</content>
public partial class BoulderDetail
{
    // The votes as the card below read them last; newer than those read with the page.
    private GradeVotesRead? _readVotes;

    private GradeMarks DisputeMarks
    {
        get
        {
            if (_viewer.IsAnonymous || _boulder is not { IsDraft: false } boulder)
            {
                return GradeMarks.None;
            }

            var read = _readVotes?.BoulderId == boulder.Id ? _readVotes : _firstVotes;
            return read?.BoulderId == boulder.Id ? GradeMarks.Of(boulder.Id, read.Blocks) : GradeMarks.None;
        }
    }
}
