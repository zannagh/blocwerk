// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>No room for another shape; the message says what to do.</summary>
public sealed class HoldModelFullException(string message) : UserFacingException(message);
