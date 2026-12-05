// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>One zoom or mesh of an import.</summary>
/// <param name="Kind"><c>zoom</c> or <c>mesh</c>.</param>
/// <param name="Id">Its id.</param>
/// <param name="Outcome">What happens to it.</param>
/// <param name="Detail">Why, for a refusal or a skip.</param>
public sealed record ScanViewImportItem(string Kind, Guid Id, ScanViewImportOutcome Outcome, string? Detail);
