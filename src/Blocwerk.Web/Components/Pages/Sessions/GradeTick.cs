// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>One climb tapped on the grade pad: its grade, in the scale the pad showed, and how it went.</summary>
public sealed record GradeTick(string Grade, AttemptType Type);
