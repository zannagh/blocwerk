// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Endpoints;

/// <summary>One comment as a visitor of a public wall reads it.</summary>
/// <param name="Name">The author's name, or this answer's made-up one.</param>
/// <param name="MadeUp">True when the name is made up.</param>
/// <param name="Text">The text, without the names of people who do not share, mail addresses and phone numbers.</param>
/// <param name="On">The day (UTC); never the time.</param>
public sealed record VisitorCommentRow(string Name, bool MadeUp, string Text, DateOnly On);
