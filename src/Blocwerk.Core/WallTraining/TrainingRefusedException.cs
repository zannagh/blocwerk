// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.WallTraining;

/// <summary>A Wall Training request that is refused, with a message for the person who made it.</summary>
public sealed class TrainingRefusedException(string message) : UserFacingException(message);
