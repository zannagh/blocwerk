// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Public;

/// <summary>Registers what shows people to strangers: a public wall's visitors and the readers of a gym's sections.</summary>
internal static class GuestNameServices
{
    /// <summary>Adds the readers and the made-up names they give. The key comes from the authentication layer.</summary>
    /// <param name="services">The app's services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddGuestNames(this IServiceCollection services)
    {
        services.AddSingleton<GuestNameParts>();
        services.AddScoped<PublicGuestReader>();
        services.AddSingleton<SectionNameHandoff>();
        services.AddScoped<SectionNames>();
        return services;
    }
}
