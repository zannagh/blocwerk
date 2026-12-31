// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Attention;

/// <summary>Who is asking.</summary>
/// <param name="User">The signed-in person.</param>
/// <param name="AppAdmin">Whether they administer the installation.</param>
internal sealed record AttentionViewer(User User, bool AppAdmin);
