// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// Every operation of the described API says what it answers, so that the contract check sees a removed field. Those that did
/// not when this began are listed in <c>operations-without-answer.txt</c>, which only gets shorter.
/// </summary>
public sealed class OperationsSayTheirAnswerTests
{
    // How many the list holds. Lower it with every one that leaves; it never goes up.
    private const int Listed = 243;

    private const string HowTo =
        "Declare it on the action ([ProducesResponseType<T>(200)], or [ProducesResponseType(204)] for no content) or on the "
        + "endpoint (.Produces<T>()), run build/update-openapi.sh, and call it once over HTTP with DescribedAnswer.AssertAsync. ";

    [Fact]
    public void AnOperation_SaysWhatItAnswers()
    {
        var silent = ApiDocument.Operations.Where(o => !o.SaysItsAnswer()).Select(o => o.Name).Except(ApiDocument.WithoutAnswer()).ToList();

        Assert.True(silent.Count == 0, $"{HowTo}Missing: {string.Join("; ", silent)}");
    }

    [Fact]
    public void TheList_HoldsNoOperationThatIsDescribedOrGone()
    {
        var listed = ApiDocument.WithoutAnswer();
        var stale = listed.Except(ApiDocument.Operations.Where(o => !o.SaysItsAnswer()).Select(o => o.Name)).ToList();

        Assert.True(stale.Count == 0, $"Take these out of operations-without-answer.txt: {string.Join("; ", stale)}");
        Assert.Equal(listed.Count, listed.Distinct().Count());
    }

    [Fact]
    public void TheList_OnlyGetsShorter()
    {
        var count = ApiDocument.WithoutAnswer().Count;

        Assert.True(count <= Listed, $"{HowTo}The list grew from {Listed} to {count}; it takes no new operation.");
        Assert.True(count == Listed, $"The list is down to {count}: set {nameof(Listed)} to that, so that it stays there.");
    }

    [Theory]
    [InlineData("/api/walls/{wallId}/refresh/{refreshId}/sort", "202", true)]
    [InlineData("/api/walls/{wallId}/refresh/{refreshId}/start", "202", true)]
    [InlineData("/api/walls/{wallId}/refresh/{refreshId}/apply", "202", false)]
    [InlineData("/api/walls/{wallId}/refresh/{refreshId}/sort", "200", false)]
    [InlineData("/api/walls/{wallId}/refresh/{refreshId}/apply", "204", true)]
    public void AnAnswerWithoutASchema_CountsOnlyWhereItIsEmpty(string path, string status, bool said)
    {
        var responses = new JsonObject { [status] = new JsonObject { ["content"] = new JsonObject { ["application/json"] = new JsonObject() } } };

        Assert.Equal(said, new ApiOperation("POST", path, responses).SaysItsAnswer());
    }
}
