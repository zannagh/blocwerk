// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Client.Views;

/// <summary>The wall's styles as its saved boulders document lists them.</summary>
public static class DocumentStyles
{
    /// <summary>The catalog of a document; the built-in styles when there is none.</summary>
    /// <param name="document">The boulders document, or null.</param>
    /// <returns>The catalog.</returns>
    public static BoulderStyleCatalog Of(BouldersDocument? document) => document?.WallStyles is { } own
        ? new(own.Select(s => new WallStyleDefinition((BoulderStyle)s.Flag, s.Name, s.Hidden)))
        : BoulderStyleCatalog.BuiltIn;
}
