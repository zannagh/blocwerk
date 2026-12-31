// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Allowances;
using Blocwerk.Core.Attention;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Attention;

/// <summary>
/// Gives an answer to the service that owns the entry, which alone says who may and refuses a second answer. Returns the
/// sentence of a refusal, or null.
/// </summary>
public sealed class AttentionAnswering(
    IWallAccessRequestService accessRequests,
    IGymRequestService gymRequests,
    IWallAllowanceService allowances,
    IGradeVoteService votes,
    IGymService gyms,
    ILogger<AttentionAnswering> logger)
{
    /// <summary>The line where the person may not answer this (any more).</summary>
    public const string Refused = "This can't be answered by you any more.";

    /// <summary>The line where the thing answered is not there any more.</summary>
    public const string Gone = "This is gone already.";

    /// <summary>The line for anything that went wrong without a sentence of its own.</summary>
    public const string Failed = "That didn't work. The list shows what still waits.";

    public async Task<string?> AnswerAsync(AttentionReply reply)
    {
        try
        {
            await SendAsync(reply);
            return null;
        }
        catch (UserFacingException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or AccessRequestsUnavailableException
            || ex is InvalidOperationException { Message: GymService.NotFoundMessage })
        {
            return Refused;
        }
        catch (InvalidOperationException ex) when (ex.Message == "Boulder not found")
        {
            return Gone;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An answer to a {Kind} entry failed", reply.Entry.Kind);
            return Failed;
        }
    }

    private Task SendAsync(AttentionReply reply)
    {
        var (entry, answer, reason) = reply;
        var approve = answer == AttentionAnswer.Approve;
        return entry.Kind switch
        {
            AttentionKind.AccessRequest => accessRequests.DecideAsync(entry.WallId!.Value, entry.Id, Access(answer)),
            AttentionKind.GymSuggestion => approve
                ? gymRequests.ApproveAsync(entry.Id, entry.Name, entry.Address)
                : gymRequests.DeclineAsync(entry.Id, reason),
            AttentionKind.WallRequest => approve ? allowances.ApproveAsync(entry.Id) : allowances.DeclineAsync(entry.Id, reason),
            AttentionKind.DisputedGrade => votes.DecideAsync(entry.Id, Decision(entry.Grade!, answer)),
            AttentionKind.NewGym => answer == AttentionAnswer.Hide ? gyms.HideNewAsync(entry.Id) : gyms.MarkLookedAtAsync(entry.Id),
            _ => Task.CompletedTask,
        };
    }

    private static GradeDecision Decision(AttentionGradeQuestion question, AttentionAnswer answer) =>
        new(answer == AttentionAnswer.MoveGrade ? question.MoveTo : null, question.Lap, question.Seen) { OnlyWhileDisputed = true };

    private static AccessRequestAction Access(AttentionAnswer answer) => answer switch
    {
        AttentionAnswer.Approve => AccessRequestAction.Approve,
        AttentionAnswer.ApproveAsGuest => AccessRequestAction.ApproveAsGuest,
        AttentionAnswer.DeclineAndBlock => AccessRequestAction.DeclineAndBlock,
        _ => AccessRequestAction.Decline,
    };
}
