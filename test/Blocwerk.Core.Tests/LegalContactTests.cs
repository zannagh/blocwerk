using System.Runtime.CompilerServices;
using Blocwerk.Core.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>The privacy page names one contact address, from <see cref="BlocwerkContact"/>, and has no placeholder left.</summary>
public class LegalContactTests
{
    [Fact]
    public void ThePrivacyPage_NamesTheContactAddress_FromOneConstant_AndHasNoPlaceholderLeft()
    {
        var page = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Privacy.razor"));

        Assert.Equal("info@blocwerk.app", BlocwerkContact.Email);
        Assert.DoesNotContain("[[", page, StringComparison.Ordinal);
        Assert.DoesNotContain(BlocwerkContact.Email, page, StringComparison.Ordinal);
        Assert.Contains("@BlocwerkContact.Email", page, StringComparison.Ordinal);
        Assert.Contains("HostingProvider.All", page, StringComparison.Ordinal);
        Assert.Equal(new[] { "IONOS SE", "Hetzner Online GmbH" }, HostingProvider.All.Select(p => p.Name).ToArray());
    }

    private static string FindRepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }
}
