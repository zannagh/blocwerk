// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>That the check of real answers finds what it is there for.</summary>
public sealed class DescribedAnswerTests
{
    private const string Schema =
        """
        {"type":"object","required":["id"],"properties":{
          "id":{"type":"string"},
          "count":{"type":["null","integer"]},
          "kind":{"enum":["Red","Blue"]},
          "next":{"oneOf":[{"type":"null"},{"type":"object","properties":{"at":{"type":"string"}}}]},
          "tags":{"type":"array","items":{"type":"string"}},
          "byName":{"type":"object","additionalProperties":{"type":"boolean"}}}}
        """;

    [Theory]
    [InlineData("""{"id":"a"}""", null)]
    [InlineData("""{"id":"a","count":null,"kind":"Red","next":null,"tags":["x"],"byName":{"y":true}}""", null)]
    [InlineData("""{"id":"a","next":{"at":"now"}}""", null)]
    [InlineData("""{"count":1}""", "$.id is described as always there, and is missing")]
    [InlineData("""{"id":"a","colour":"red"}""", "$.colour is not described")]
    [InlineData("""{"id":"a","count":1.5}""", "$.count is Number, described as null or integer")]
    [InlineData("""{"id":"a","kind":"Green"}""", "$.kind is \"Green\", which is not one of the described names")]
    [InlineData("""{"id":"a","kind":1}""", "$.kind is Number, described by names")]
    [InlineData("""{"id":"a","next":{"then":"later"}}""", "$.next.then is not described")]
    [InlineData("""{"id":"a","tags":["x",1]}""", "$.tags[1] is Number, described as string")]
    [InlineData("""{"id":"a","byName":{"y":"yes"}}""", "$.byName.y is String, described as boolean")]
    public void AValue_IsComparedFieldByField(string value, string? difference)
    {
        using var sent = JsonDocument.Parse(value);

        Assert.Equal(difference, AnswerSchema.Mismatch(JsonNode.Parse(Schema)!, sent.RootElement));
    }

    [Theory]
    [InlineData("{}", false)]
    [InlineData("""{"type":"object"}""", false)]
    [InlineData("""{"type":"array","items":{}}""", false)]
    [InlineData("""{"oneOf":[{"type":"null"},{"type":"object"}]}""", false)]
    [InlineData("""{"type":"array","items":{"type":"string"}}""", true)]
    [InlineData("""{"type":"object","properties":{"id":{"type":"string"}}}""", true)]
    [InlineData("""{"$ref":"#/components/schemas/ServerInfoResponse"}""", true)]
    public void ASchema_ThatSaysNothing_DoesNotCount(string schema, bool counts) =>
        Assert.Equal(counts, AnswerSchema.HasContent(JsonNode.Parse(schema)));

    [Theory]
    [InlineData("200", """{"description":"OK"}""", false)]
    [InlineData("200", """{"description":"OK","content":{"application/json":{}}}""", false)]
    [InlineData("201", """{"description":"Created"}""", false)]
    [InlineData("404", """{"description":"Not Found"}""", false)]
    [InlineData("202", """{"description":"Accepted"}""", false)]
    [InlineData("204", """{"description":"No Content","content":{"application/json":{}}}""", true)]
    [InlineData("200", """{"description":"OK","content":{"image/jpeg":{"schema":{"type":"string"}}}}""", true)]
    public void AnAnswer_IsSaid_WithASchema_OrAsEmpty(string status, string response, bool said)
    {
        var responses = new JsonObject { [status] = JsonNode.Parse(response) };

        Assert.Equal(said, new ApiOperation("GET", "/api/v1/things", responses).SaysItsAnswer());
    }

    [Fact]
    public async Task ARealAnswer_IsHeldAgainstItsStatus_ItsType_AndItsFields()
    {
        Assert.Null(await Answer("DELETE", "/api/v1/me/api-key", HttpStatusCode.NoContent));
        Assert.StartsWith("answered 200, described are", await Answer("DELETE", "/api/v1/me/api-key", HttpStatusCode.OK));
        Assert.Equal("answered 204 with 2 bytes, described as empty", await Answer("DELETE", "/api/v1/me/api-key", HttpStatusCode.NoContent, "{}"));
        Assert.Equal("is not described", await Answer("GET", "/api/v1/nothing-here", HttpStatusCode.OK, "{}"));
        Assert.StartsWith("sent text/plain", await Answer("GET", "/api/v1/info", HttpStatusCode.OK, "hello", "text/plain"));
        Assert.Equal("$.surprise is not described", await Answer("GET", "/api/v1/info", HttpStatusCode.OK, """{"surprise":1}"""));
    }

    [Fact]
    public void APathSpelledOut_WinsOverAParameter() =>
        Assert.Equal("/api/v1/gyms/mine", ApiDocument.Find("GET", "/api/v1/gyms/mine")!.Path);

    private static async Task<string?> Answer(
        string method, string path, HttpStatusCode status, string body = "", string type = "application/json")
    {
        using var response = new HttpResponseMessage(status)
        {
            RequestMessage = new HttpRequestMessage(new HttpMethod(method), $"http://localhost{path}"),
            Content = new StringContent(body, Encoding.UTF8, type),
        };
        return await DescribedAnswer.DifferenceAsync(response);
    }
}
