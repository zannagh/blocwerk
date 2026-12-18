// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>
/// The wall takes no requests for this caller: the instance switch is off, the wall is not public now, it is the demo, or it is
/// not a wall the caller may ask about. Answered as a bare 404, so it says nothing about which of these it was.
/// </summary>
public sealed class AccessRequestsUnavailableException() : InvalidOperationException("Not found");
