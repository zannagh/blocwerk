// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Blocwerk.Authentication.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.OpenApi;

namespace Blocwerk.Web;

/// <summary>
/// The OpenAPI description of the API that clients call: every route an API key may call (the companion app's device
/// key, a personal key, a wall key) and the app's other routes. Served at <see cref="Route"/> and checked in as <c>docs/openapi/blocwerk-v1.json</c>.
/// </summary>
/// <remarks>
/// A route is described when it sits under an <see cref="ApiKeySurface"/> prefix and does not reject API-key
/// callers (<see cref="DeniesApiKeyPrincipals"/>, unless it lets device keys through), or when it is marked
/// <see cref="OpenApiAppRouteAttribute"/> (the app's sign-in, account-less reads and media); the browser's other routes
/// stay out.
/// <c>build/update-openapi.sh</c> regenerates the checked-in file from a running app, and CI fails when they differ.
/// </remarks>
public static class OpenApiDescription
{
    /// <summary>The document name.</summary>
    public const string DocumentName = "v1";

    /// <summary>Where the running app serves the document.</summary>
    public const string Route = "/openapi/" + DocumentName + ".json";

    private const string VersionsOnTheWire =
        "A client names the contract version it was built against in the request header X-Blocwerk-Client: "
        + "ios/0.3.0 (contract 1.1.0). Every answer carries X-Blocwerk-Contract and X-Blocwerk-Contract-Oldest. An /api "
        + "request from a client older than the oldest served is answered 426 with the code client-update-required.";

    public static IServiceCollection AddBlocwerkOpenApi(this IServiceCollection services)
    {
        // Controllers without [ApiController] are invisible to the API explorer by default; the covered ones are not.
        services.Configure<MvcOptions>(options => options.Conventions.Add(new OpenApiVisibleRoutes()));

        services.AddSingleton<OpenApiDocumentCache>();
        services.AddOpenApi(DocumentName, options =>
        {
            options.ShouldInclude = IsDescribed;
            options.AddSchemaTransformer((schema, context, _) =>
            {
                MarkRequired(schema, context.JsonTypeInfo);
                NameEnumDefault(schema, context.JsonTypeInfo.Type);
                OpenApiEnumNumbers.Separate(schema, context.JsonTypeInfo.Type);
                return Task.CompletedTask;
            });
            options.AddOperationTransformer(OpenApiOperations.DescribeAsync);
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "Blocwerk API";
                document.Info.Version = AppApiContract.Version;
                document.Info.Description = VersionsOnTheWire;
                document.AddComponent(OpenApiOperations.ApiKeyScheme, OpenApiOperations.Scheme());

                // The request's own host would otherwise land here, and the checked-in file would differ per machine.
                document.Servers?.Clear();
                return Task.CompletedTask;
            });
        });
        return services;
    }

    public static IEndpointRouteBuilder MapBlocwerkOpenApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, async (OpenApiDocumentCache cache, CancellationToken ct) =>
                Results.Text(await cache.GetAsync(ct), "application/json; charset=utf-8"))
            .AllowAnonymous()
            .ExcludeFromDescription();
        return endpoints;
    }

    /// <summary>Whether a route template (without its leading slash) lies on the API-key surface.</summary>
    internal static bool IsCovered(string? relativePath) =>
        relativePath is not null && ApiKeySurface.Covers(new PathString("/" + relativePath.TrimStart('/')));

    private static bool IsDescribed(ApiDescription description)
    {
        if (description.ActionDescriptor.EndpointMetadata.OfType<OpenApiAppRouteAttribute>().Any())
        {
            return true;
        }

        var denies = description.ActionDescriptor.EndpointMetadata.OfType<DeniesApiKeyPrincipals>().FirstOrDefault();
        return IsCovered(description.RelativePath) && (denies is null || denies.ExceptDeviceKeys);
    }

    // The serializer writes these enums by name, while a parameter's default arrives here as its number.
    private static void NameEnumDefault(OpenApiSchema schema, Type type)
    {
        var enumType = Nullable.GetUnderlyingType(type) ?? type;
        if (enumType.IsEnum && schema.Enum?.Count > 0 && schema.Default is JsonValue value && value.TryGetValue<int>(out var number))
        {
            schema.Default = JsonValue.Create(Enum.GetName(enumType, number));
        }
    }

    /// <summary>Lists the <see cref="OpenApiRequiredAttribute"/> properties as required and drops null from their type.</summary>
    private static void MarkRequired(OpenApiSchema schema, JsonTypeInfo type)
    {
        foreach (var property in type.Properties.Where(p => p.AttributeProvider?.IsDefined(typeof(OpenApiRequiredAttribute), true) == true))
        {
            schema.Required ??= new HashSet<string>();
            schema.Required.Add(property.Name);
            if (schema.Properties?.TryGetValue(property.Name, out var value) == true && value is OpenApiSchema inline)
            {
                inline.Type &= ~JsonSchemaType.Null;
            }
        }
    }
}
