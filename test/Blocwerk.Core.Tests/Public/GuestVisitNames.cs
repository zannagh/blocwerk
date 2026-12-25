// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Visits in tests that do not ask which part of the pool the names come from.</summary>
internal static class GuestVisitNames
{
    public static GuestCast Meet(this GuestVisit visit, IReadOnlyList<GuestPerson> people) => visit.Meet(people, GuestNamePart.Whole);
}
