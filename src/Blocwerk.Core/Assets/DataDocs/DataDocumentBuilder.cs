// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// Builds one data document of one class, always from the database (never from a circuit's cached wall), and returns its
/// canonical bytes (<see cref="DataDocumentSchema.Options"/>): the same rows give the same bytes, so the sha moves only
/// when what the class sees does. The caller has decided the class already; the build depends on the wall, the class and
/// the kind only, which is what lets one build serve every caller of the class.
/// </summary>
public sealed class DataDocumentBuilder(
    RootDbContextFactory dbContextFactory, IWallImageStorage imageStorage, PublicOnlyDbContextFactory? publicReads = null)
{
    /// <summary>The document's bytes and the people it names, or null when the wall is gone.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a data document kind.</exception>
    public async Task<BuiltDataDocument?> BuildAsync(Guid wallId, DocumentAudience audience, string kind, CancellationToken ct)
    {
        if (!DocumentAudiences.Kinds(audience).Contains(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, $"Not a document kind of the {audience} audience.");
        }

        if (audience == DocumentAudience.Public)
        {
            return await BuildPublicAsync(wallId, kind, ct);
        }

        await using var db = dbContextFactory.CreateDbContext();
        if (kind == DataDocumentKinds.Boulders)
        {
            return await BouldersDocumentBuilder.BuildAsync(db, wallId, audience, ct) is var (boulders, people)
                ? new BuiltDataDocument(Serialize(boulders), people)
                : null;
        }

        if (kind == DataDocumentKinds.Comments)
        {
            return await CommentsDocumentBuilder.BuildAsync(db, wallId, audience, ct) is var (comments, authors, consented)
                ? new BuiltDataDocument(Serialize(comments), authors, consented)
                : null;
        }

        object? document = kind switch
        {
            DataDocumentKinds.Wall => await WallDocumentBuilder.BuildAsync(db, wallId, ct),
            DataDocumentKinds.Holds => await HoldsDocumentBuilder.BuildAsync(db, wallId, ct, DocumentAudiences.SeesSuggestions(audience)),
            DataDocumentKinds.Gallery => await GalleryDocumentBuilder.BuildAsync(db, imageStorage, wallId, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a data document kind."),
        };
        return document is null ? null : new BuiltDataDocument(Serialize(document), []);
    }

    // The public class is built on a public-only context, never on the open one: the closed sets back what it can read.
    private async Task<BuiltDataDocument?> BuildPublicAsync(Guid wallId, string kind, CancellationToken ct)
    {
        if (publicReads is null)
        {
            return null;
        }

        await using var db = publicReads.CreateDbContext();
        if (kind == DataDocumentKinds.Boulders)
        {
            return await BuildPublicBouldersAsync(db, wallId, ct);
        }

        object? document = kind switch
        {
            DataDocumentKinds.Wall => await PublicDocumentBuilder.WallAsync(db, wallId, ct),
            DataDocumentKinds.Holds => await PublicDocumentBuilder.HoldsAsync(db, wallId, ct),
            _ => null,
        };
        return document is null ? null : new BuiltDataDocument(Serialize(document), []);
    }

    // The boulders come from the public-only context; who is credited by name comes from an ordinary one, by consent only.
    // The people the bylines stand for go beside the document, so a rename or a changed consent rebuilds it.
    private async Task<BuiltDataDocument?> BuildPublicBouldersAsync(BlocwerkDbContext publicDb, Guid wallId, CancellationToken ct)
    {
        PublicSetterCredits credits;
        await using (var people = dbContextFactory.CreateDbContext())
        {
            credits = await PublicSetterCredits.LoadAsync(people, wallId, ct);
        }

        if (await PublicDocumentBuilder.BouldersAsync(publicDb, wallId, credits, ct) is not { } document)
        {
            return null;
        }

        var credited = document.Boulders.SelectMany(b => credits.People.GetValueOrDefault(b.Id) ?? []).ToHashSet();
        return new BuiltDataDocument(Serialize(document), credited, credits.Sharing.Where(credited.Contains).ToHashSet(), credits.Reported);
    }

    private static byte[] Serialize(object document) =>
        JsonSerializer.SerializeToUtf8Bytes(document, document.GetType(), DataDocumentSchema.Options);
}
