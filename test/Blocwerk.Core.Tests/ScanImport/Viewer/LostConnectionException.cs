// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>A database error as a provider throws it (NpgsqlException is one), for a commit that fails.</summary>
internal sealed class LostConnectionException() : DbException("The connection was lost during the commit.");
