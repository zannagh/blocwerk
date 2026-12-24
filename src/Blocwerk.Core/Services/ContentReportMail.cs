// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The e-mail a report sends to the operator (<see cref="BlocwerkContact.Email"/>), the backstop for the
/// promise to look at reports as soon as possible. Best effort: a failed send is logged and never fails the report.
/// </summary>
internal static class ContentReportMail
{
    public static async Task SendAsync(
        IEmailSender mail,
        ContentReport report,
        string placeName,
        string reporterName,
        bool inSection,
        ILogger logger)
    {
        var isGym = report.GymId is not null;
        var (place, staff) = inSection ? ("Section", "gym's admins and moderators") : ("Wall", "wall's admins");
        var subject = $"Blocwerk report: {report.TargetKind} {(isGym ? string.Empty : "on ")}{placeName}";
        var lines = new[]
        {
            isGym ? $"Gym: {placeName} ({report.GymId})" : $"{place}: {placeName} ({report.WallId})",
            $"What: {report.TargetKind} {report.TargetId}",
            $"Reason: {report.Reason}",
            $"Note: {report.Note ?? "-"}",
            $"Content: {report.Snapshot ?? "-"}",
            $"Reported by: {reporterName} ({report.ReporterId})",
            isGym ? "Only app admins see it." : report.AppAdminsOnly ? $"About one of the {staff}: only app admins see it." : $"The {staff} were told too.",
            "Please handle it as soon as possible.",
        };
        var text = string.Join("\n", lines);
        var html = string.Join("<br>", lines.Select(WebUtility.HtmlEncode));
        try
        {
            await mail.SendAsync(BlocwerkContact.Email, subject, html, text, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The e-mail for report {ReportId} could not be sent", report.Id);
        }
    }
}
