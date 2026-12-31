// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>One read of a section boulder's page, committed as a whole.</summary>
internal sealed record SectionBoulderRead(Guid ReaderId, GradeReader Reads, RatingInfo Rating, SectionBoulderDetail? Detail);
