// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST …/grade-discussion</c>.</summary>
/// <param name="Text">The message, up to 1024 characters.</param>
/// <param name="Lap">The graded number of laps; 1 when left out.</param>
/// <param name="ClientRequestId">A key of the caller's: the same one again answers with the message already stored.</param>
public sealed record DeviceGradeDiscussionRequest(string? Text, int Lap = 1, Guid? ClientRequestId = null);
