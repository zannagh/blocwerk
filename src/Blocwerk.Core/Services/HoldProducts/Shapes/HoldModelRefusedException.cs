// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>A file that is not a model the site takes; the message is for the person who sent it.</summary>
public sealed class HoldModelRefusedException(string message) : UserFacingException(message);
