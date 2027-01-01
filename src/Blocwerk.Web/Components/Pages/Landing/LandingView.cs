// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Landing;

/// <summary>One app view on the landing page.</summary>
/// <param name="Screen">Its number among the screens of a phone.</param>
/// <param name="Image">The name of its pictures in img/landing/phone.</param>
/// <param name="Y">Where the view starts inside the picture on an upright phone, in its pixels.</param>
/// <param name="Ly">The same for a phone on its side.</param>
/// <param name="Title">The heading.</param>
/// <param name="Text">One sentence under it.</param>
/// <param name="Alt">What the picture shows.</param>
internal sealed record LandingView(int Screen, string Image, int Y, int Ly, string Title, string Text, string Alt);
