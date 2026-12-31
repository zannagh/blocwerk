// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.WallTraining;

public static class TrainingGuestRegistration
{
    public static IServiceCollection AddTrainingGuests(this IServiceCollection services)
    {
        services.AddSingleton<GuestUploadLimit>();
        services.AddScoped<TrainingVisitor>();
        services.AddScoped<ITrainingVisitor>(sp => sp.GetRequiredService<TrainingVisitor>());
        services.AddScoped<CircuitHandler>(sp => sp.GetRequiredService<TrainingVisitor>());
        return services;
    }
}
