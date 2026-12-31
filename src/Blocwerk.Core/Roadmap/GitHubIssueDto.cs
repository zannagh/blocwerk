// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Blocwerk.Core.Roadmap;

/// <summary>An issue as GitHub's REST API answers it, as far as the roadmap reads it.</summary>
internal sealed record GitHubIssueDto(
    [property: JsonPropertyName("number")] int Number,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("state")] string? State,
    [property: JsonPropertyName("state_reason")] string? StateReason,
    [property: JsonPropertyName("author_association")] string? AuthorAssociation,
    [property: JsonPropertyName("milestone")] GitHubMilestoneDto? Milestone,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt,
    [property: JsonPropertyName("pull_request")] JsonElement? PullRequest);
