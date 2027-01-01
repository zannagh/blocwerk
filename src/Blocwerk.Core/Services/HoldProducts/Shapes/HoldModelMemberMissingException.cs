// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>A shape of a set sent without saying which hold of it.</summary>
public sealed class HoldModelMemberMissingException()
    : UserFacingException("This product is a set. Say which hold of the set this shape is.");
