// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>A person of a public wall as the server knows them, before a visitor is shown anything.</summary>
/// <param name="Id">The user id; never sent to a visitor.</param>
/// <param name="Name">The display name; sent only when <paramref name="Shares"/>.</param>
/// <param name="Shares">True when the person allows sharing their info on public walls (<see cref="PublicSharingConsent"/>).</param>
/// <param name="HasAvatar">True when the person has a profile picture.</param>
public sealed record VisitorPerson(Guid Id, string Name, bool Shares, bool HasAvatar);
