// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.AppApi;

/// <summary>
/// The <c>426</c> answer to a client built against a contract version older than the server still serves.
/// </summary>
/// <param name="Message">What to tell the person.</param>
/// <param name="MinimumContract">The oldest contract version served.</param>
/// <param name="Code">Always <see cref="ErrorCode"/>.</param>
/// <param name="Permanent">False: a queued write is kept and sent again by an updated app.</param>
public sealed record ClientUpdateRequiredResponse(
    string Message,
    string MinimumContract,
    string Code = ClientUpdateRequiredResponse.ErrorCode,
    bool Permanent = false)
{
    public const string ErrorCode = "client-update-required";
}
