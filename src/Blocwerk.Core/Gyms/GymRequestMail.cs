// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The e-mail about a new request for a gym, to the address in the settings (<c>GYMS__REQUESTEMAIL</c>). Best effort: a
/// failed send is logged and never fails the request.
/// </summary>
internal static class GymRequestMail
{
    public static async Task SendAsync(IEmailSender mail, string to, GymRequest request, string askedBy, ILogger logger, CancellationToken ct)
    {
        var lines = new[]
        {
            $"Gym: {request.Name}",
            $"Address: {request.Address}",
            $"Website: {request.Website ?? "-"}",
            $"Asked by: {askedBy} ({request.UserId}), {request.Relation}",
            $"Why: {request.Reason}",
            "Approve or decline it under Administration, Gym requests.",
        };
        try
        {
            await mail.SendAsync(
                to,
                $"Blocwerk gym request: {request.Name.ReplaceLineEndings(" ")}",
                string.Join("<br>", lines.Select(WebUtility.HtmlEncode)),
                string.Join("\n", lines),
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The e-mail for gym request {RequestId} could not be sent", request.Id);
        }
    }
}
