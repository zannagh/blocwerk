// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests;

/// <summary>A caller on a given side.</summary>
internal sealed record TestCallerSide(SessionSide? Side) : ICallerSide;
