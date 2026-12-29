// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.RegularExpressions;
using Blocwerk.Authentication.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Blocwerk.Web;

/// <summary>What every described operation carries: an <c>operationId</c> and how a caller signs in.</summary>
internal static partial class OpenApiOperations
{
    /// <summary>The security scheme of an API key (a device, personal or wall key), sent as a bearer.</summary>
    public const string ApiKeyScheme = "apiKey";

    public static IOpenApiSecurityScheme Scheme() => new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        Description = "A device, personal or wall key: Authorization: Bearer <key>.",
    };

    public static Task DescribeAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var description = context.Description;
        operation.OperationId = OperationId(description.HttpMethod!, description.RelativePath!);
        operation.Security = Security(description.ActionDescriptor.EndpointMetadata, context.Document);
        return Task.CompletedTask;
    }

    /// <summary>
    /// The method and the path in camel case (<c>GET api/v1/walls/{wallId}</c> is <c>getApiV1WallsByWallId</c>): it
    /// changes only when the route does, not when a controller or method is renamed.
    /// </summary>
    internal static string OperationId(string method, string path)
    {
        var id = new StringBuilder(method.ToLowerInvariant());
        // A route constraint, default or optional mark ({id:guid}) is not part of the name.
        foreach (var segment in Parameter().Replace(path, "{$1}").Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.StartsWith('{'))
            {
                id.Append("By");
            }

            foreach (var word in segment.Split(['{', '}', '-', '_', '.', '*'], StringSplitOptions.RemoveEmptyEntries))
            {
                id.Append(char.ToUpperInvariant(word[0])).Append(word.AsSpan(1));
            }
        }

        return id.ToString();
    }

    [GeneratedRegex(@"\{\**([^}:=?]+)[^}]*\}")]
    private static partial Regex Parameter();

    // None where no key is asked for (or one is refused); a public wall's reads and a wall's manifest (a share link) take a key
    // or nothing.
    private static List<OpenApiSecurityRequirement> Security(IList<object> metadata, OpenApiDocument? document)
    {
        if (metadata.OfType<IAllowAnonymous>().Any() || metadata.OfType<OpenApiAppRouteAttribute>().Any())
        {
            return [];
        }

        var key = new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(ApiKeyScheme, document)] = [] };
        return metadata.OfType<IAuthorizeData>().Any(a => a.Policy is BlocwerkPolicies.PublicRead or BlocwerkPolicies.WallSync)
            ? [key, new OpenApiSecurityRequirement()]
            : [key];
    }
}
