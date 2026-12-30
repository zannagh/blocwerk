// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <see cref="OfflineActionResponse"/> as the API description names it: the same fields, with the type of the result, which the
/// envelope itself leaves open. For declaring an answer only; nothing sends it.
/// </summary>
/// <typeparam name="T">What the action answers.</typeparam>
/// <param name="Applied">True when the action is now stored, by this call or an earlier one with the same id.</param>
/// <param name="ClientRequestId">The id the client sent.</param>
/// <param name="Result">What the action answers, or null.</param>
public sealed record OfflineActionAnswer<T>(bool Applied, Guid? ClientRequestId, T? Result)
    where T : class;
