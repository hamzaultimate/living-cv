using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Portfolio.Data.Entities;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Xunit;
using G = Portfolio.Web.Tests.Templates.GalleryArchetypeTests;

namespace Portfolio.Web.Tests.Templates;

/// <summary>
/// The hero buttons ("Download CV", "LinkedIn", "GitHub"), the contact page's "Download CV" and the work filter's "All" chip read their words from the
/// template's copy on every layout. A manifest override must reach the page, and a manifest that leaves the keys out must render the previous English
/// (Software's byte-for-byte output is guarded separately by <see cref="SoftwareParityTests"/>).
/// </summary>
public class HeroWordingTests
{
    private static readonly (string Group, string Key)[] Keys =
    [
        ("home", "downloadCv"), ("home", "linkedIn"), ("home", "gitHub"), ("contact", "downloadCv"), ("projects", "filterAll"),
    ];

    /// <summary>One template per layout, plus every shipped template that is not Software, so a layout and a manifest are both covered.</summary>
    public static TheoryData<string> AllKeys => new(
        [.. ShowcaseArchetypeTests.Keys, .. CredentialsArchetypeTests.Keys, .. GalleryArchetypeTests.Keys, .. ResultsArchetypeTests.Keys, "software"]);

    private static readonly string[] SourceFiles =
    [
        "Pages/Shared/Layouts/showcase/_Home.cshtml", "Pages/Shared/Layouts/credentials/_Home.cshtml", "Pages/Shared/Layouts/gallery/_Home.cshtml",
        "Pages/Shared/Layouts/gallery/_Projects.cshtml", "Pages/Projects.cshtml", "Pages/Contact.cshtml",
    ];

    private static async Task<(string Home, string Projects, string Contact)> RenderAsync(string dir, string key)
    {
        using var app = AdminApp.WithTemplates(dir);
        await ContentFlow.BlankSiteAsync(app, key);
        using (var db = app.CreateDbContext())
        {
            var profile = await db.SiteProfiles.SingleAsync();
            profile.LinkedIn = "https://www.linkedin.com/in/example/";
            profile.GitHub = "https://github.com/example";
            db.Projects.AddRange(
                new Project { Title = "Alpha", Slug = "alpha", Summary = "First.", Category = "Cat one", Featured = true, SortOrder = 1 },
                new Project { Title = "Beta", Slug = "beta", Summary = "Second.", Category = "Cat two", Featured = true, SortOrder = 2 });
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();
        var client = app.NewClient();
        return (await G.GetAsync(client, "/"), await G.GetAsync(client, "/projects"), await G.GetAsync(client, "/contact"));
    }

    [Theory]
    [MemberData(nameof(AllKeys))]
    public async Task AManifestOverride_ReachesTheHeroTheContactPageAndTheFilter(string key)
    {
        var dir = TemplateDirs.WithExtra("zork-hero", node =>
        {
            node["name"] = "Zork Hero";
            foreach (var (group, name) in Keys) node["copy"]![group]![name] = $"zork-{group}-{name}";
        }, baseTemplate: key, starterFrom: key == "software" ? null : key);
        try
        {
            var (home, projects, contact) = await RenderAsync(dir, "zork-hero");

            Assert.Contains(">zork-home-downloadCv<", home);
            Assert.Contains(">zork-home-linkedIn<", home);
            Assert.DoesNotContain(">Download CV<", home);
            // Only the showcase hero has a GitHub button; the other heroes have none, so the key is simply unused there.
            var showcase = G.Definition(key).Archetype == Archetypes.Showcase;
            Assert.Equal(showcase, home.Contains(">zork-home-gitHub<"));
            var hero = home[..home.IndexOf("</section>", StringComparison.Ordinal)]; // the contact block further down keeps its own fixed "GitHub"
            if (showcase) Assert.DoesNotContain(">GitHub<", hero);
            Assert.Contains(">zork-contact-downloadCv<", contact);
            Assert.DoesNotContain(">Download CV<", contact);
            Assert.Contains("data-filter=\"all\"", projects);
            Assert.Matches(@"data-filter=""all""[^>]*>zork-projects-filterAll</button>", projects);
            Assert.DoesNotMatch(@"data-filter=""all""[^>]*>All</button>", projects);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [MemberData(nameof(AllKeys))]
    public async Task WithTheKeysLeftOut_EveryLayoutKeepsThePreviousEnglish(string key)
    {
        var dir = TemplateDirs.WithExtra("plain-hero", node =>
        {
            node["name"] = "Plain Hero";
            foreach (var (group, name) in Keys) node["copy"]![group]!.AsObject().Remove(name);
        }, baseTemplate: key, starterFrom: key == "software" ? null : key);
        try
        {
            var (home, projects, contact) = await RenderAsync(dir, "plain-hero");

            Assert.Contains(">Download CV<", home);
            Assert.Contains(">LinkedIn<", home);
            if (G.Definition(key).Archetype == Archetypes.Showcase) Assert.Contains(">GitHub<", home);
            Assert.Contains(">Download CV<", contact);
            Assert.Matches(@"data-filter=""all""[^>]*>All</button>", projects);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void TheOptionalWords_DefaultToEnglish_AndUseTheirOwnTextWhenSet()
    {
        Assert.Equal("GitHub", new HomeCopy().GitHubText());
        Assert.Equal("GitHub", new HomeCopy { GitHub = " \t" }.GitHubText());
        Assert.Equal("Code", new HomeCopy { GitHub = "Code" }.GitHubText());
        Assert.Equal("Download CV", new ContactCopy().DownloadCvText());
        Assert.Equal("Download CV", new ContactCopy { DownloadCv = "" }.DownloadCvText());
        Assert.Equal("Save my CV", new ContactCopy { DownloadCv = "Save my CV" }.DownloadCvText());
    }

    [Fact]
    public void TheNewKeys_AreOptional_PlainText_TakeNoPlaceholders_AndAreInTheSchema()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(G.TemplatesDir, "template.schema.json")))!;
        foreach (var (group, name) in new[] { ("home", "gitHub"), ("contact", "downloadCv") })
        {
            var path = $"copy.{group}.{name}";
            Assert.True(CopyText.AllowedTokens.ContainsKey(path), $"{path} has no token rule");
            Assert.Empty(CopyText.AllowedTokens[path]);
            var def = schema["properties"]!["copy"]!["properties"]![group]!;
            Assert.NotNull(def["properties"]![name]);
            Assert.DoesNotContain(name, def["required"]!.AsArray().Select(n => n!.GetValue<string>()));
        }

        TemplateDefinition Fresh() => G.Definition("healthcare");
        var t = Fresh();
        t.Copy.Home.GitHub = "<b>x</b>";
        Assert.Contains(TemplateValidator.Validate(t, "healthcare"), e => e.Contains("copy.home.gitHub") && e.Contains("plain text"));
        t = Fresh();
        t.Copy.Contact.DownloadCv = "Get {name}";
        Assert.Contains(TemplateValidator.Validate(t, "healthcare"), e => e.Contains("copy.contact.downloadCv") && e.Contains("no placeholders"));
        t = Fresh();
        t.Copy.Home.GitHub = "";
        t.Copy.Contact.DownloadCv = "";
        Assert.Empty(TemplateValidator.Validate(t, "healthcare"));
    }

    [Fact]
    public void TheLayouts_ReadTheseWordsFromCopy_NotFromTheMarkup()
    {
        var web = TemplateDirs.Web;
        foreach (var file in SourceFiles)
        {
            var text = File.ReadAllText(Path.Combine(web, file));
            Assert.DoesNotMatch(@">\s*(Download CV|LinkedIn|GitHub|All)\s*<", text);
        }
        Assert.Contains("heroCopy.GitHubText()", File.ReadAllText(Path.Combine(web, SourceFiles[0])));
        Assert.Contains("copy.DownloadCvText()", File.ReadAllText(Path.Combine(web, "Pages/Contact.cshtml")));
        Assert.Contains("copy.FilterAllText()", File.ReadAllText(Path.Combine(web, "Pages/Projects.cshtml")));
        Assert.Contains("copy.FilterAllText()", File.ReadAllText(Path.Combine(web, "Pages/Shared/Layouts/gallery/_Projects.cshtml")));
    }

    [Theory]
    [InlineData("education")]
    [InlineData("healthcare")]
    public void TheCredentialsManifests_WordTheFilterChipAfterTheirAreas(string key)
    {
        var template = G.Definition(key);

        Assert.Equal("All areas", template.Copy.Projects.FilterAllText());
        Assert.Contains("by area", template.Copy.Projects.FilterLabel); // the chip filters by "area", as its group label says
        Assert.Equal("Download CV", template.Copy.Home.DownloadCvText()); // these professions apply with a "CV", so the default stays
        Assert.Equal("LinkedIn", template.Copy.Home.LinkedInText());
    }
}
