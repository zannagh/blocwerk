using System.Runtime.CompilerServices;
using Blocwerk.Core.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>The legal pages name one contact address, from <see cref="BlocwerkContact"/>, and no contact placeholder.</summary>
public class LegalContactTests
{
    [Fact]
    public void ThePrivacyPage_NamesTheContactAddress_FromOneConstant()
    {
        var page = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Privacy.razor"));

        Assert.Equal("info@blocwerk.app", BlocwerkContact.Email);
        Assert.DoesNotContain("[[CONTACT", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(BlocwerkContact.Email, page, StringComparison.Ordinal);
        Assert.Contains("@BlocwerkContact.Email", page, StringComparison.Ordinal);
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
