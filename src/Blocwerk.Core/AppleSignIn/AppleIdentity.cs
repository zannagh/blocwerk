// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.AppleSignIn;

/// <summary>What a verified Apple identity token says.</summary>
/// <param name="Subject">Apple's stable user id for this team.</param>
/// <param name="Audience">The client the token was issued to: the app's bundle id, or the website's Services ID.</param>
public sealed record AppleIdentity(string Subject, string Audience);
