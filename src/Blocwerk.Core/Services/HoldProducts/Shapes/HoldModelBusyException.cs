// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Too many uploads at once or in an hour; the message is for the person who sent one.</summary>
public sealed class HoldModelBusyException(string message) : UserFacingException(message);
