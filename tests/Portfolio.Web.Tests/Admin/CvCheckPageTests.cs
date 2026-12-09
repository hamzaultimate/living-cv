using System.Net;
using System.Text.RegularExpressions;
using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Portfolio.Web.Tests.Templates;
using Xunit;

namespace Portfolio.Web.Tests.Admin;

/// <summary>The owner-only CV check page: access, the menu, the owner's own numbers, wording and accessibility.</summary>
public class CvCheckPageTests
{
    private const string Path = "/admin/cv";

    private static string Row(string html, string category) =>
        Regex.Match(html, $@"<tr data-check=""{category}"".*?</tr>", RegexOptions.Singleline).Value;

    [Fact]
    public async Task AnonymousVisitors_AreSentToTheLoginPage()
    {
        using var app = new AdminApp();

        var response = await app.NewClient().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task TheOwner_SeesTheScoreAndTheEightChecks()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);

        var html = await owner.GetStringAsync(Path);

        Assert.Single(Regex.Matches(html, "<h1[ >]"));
        Assert.Contains(">CV check</h1>", html);
        Assert.Matches(@"<strong data-cv-score>\d+</strong>", html);
        foreach (var category in new[] { "Contact", "Summary", "Experience", "Impact", "Length", "Skills", "Dates", "Bonus" })
            Assert.NotEmpty(Row(html, category));
    }

    [Fact]
    public async Task TheMenu_HasACvCheckItem_UnderTools_ThatIsCurrentOnThePage()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);

        var html = await owner.GetStringAsync(Path);

        Assert.Contains("href=\"/admin/cv\"", html);
        Assert.Contains("<span aria-current=\"page\">CV check</span>", html); // the breadcrumb's last crumb is the menu item
    }

    [Fact]
    public async Task TheMenuItem_IsOnEveryOtherAdminPage_SoThePageCanBeReached()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);

        var dashboard = await owner.GetStringAsync("/admin");

        Assert.Contains("href=\"/admin/cv\"", dashboard);
    }

    [Fact]
    public async Task EveryCheck_ShowsItsResultAsWords_AndTheTableHasHeaders()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);

        var html = await owner.GetStringAsync(Path);

        Assert.Equal(4, Regex.Matches(html, @"<th scope=""col"">").Count);
        foreach (Match row in Regex.Matches(html, @"<tr data-check=""[A-Za-z]+"".*?</tr>", RegexOptions.Singleline))
            Assert.Matches(@">(Pass|Fix|Not applicable)<", row.Value);
    }

    [Fact]
    public async Task OnASiteWithNoContent_EveryFailingContentCheckHasAFixLink_ThatOpens()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);

        var html = await owner.GetStringAsync(Path);

        var failing = Regex.Matches(html, @"<tr data-check=""[A-Za-z]+"".*?</tr>", RegexOptions.Singleline).Select(m => m.Value).Where(r => r.Contains(">Fix<")).ToList();
        Assert.NotEmpty(failing);
        foreach (var row in failing)
        {
            var links = Regex.Matches(row, @"<a [^>]*href=""(/admin/[^""]+)""").Select(m => m.Groups[1].Value).ToList();
            Assert.NotEmpty(links);
            foreach (var link in links)
                Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(link)).StatusCode);
        }
    }

    [Fact]
    public async Task ASitesOwnEntries_AreCounted_NotTheDemoPersonas()
    {
        using var app = new AdminApp();
        await DemoSite.ApplyStarterAsync(app, "education");
        var owner = await app.SignedInClientAsync();
        int entries;
        using (var db = app.CreateDbContext()) entries = db.Experiences.Count();

        var html = await owner.GetStringAsync(Path);

        Assert.Contains($"{entries} entries under teaching experience", Row(html, "Experience"));
    }

    [Fact]
    public async Task OnTheEducationStarter_TheFixLinksUseTheEducationTemplatesOwnWords()
    {
        using var app = new AdminApp();
        await DemoSite.ApplyStarterAsync(app, "education");
        var owner = await app.SignedInClientAsync();
        var catalog = new TemplateCatalog(System.IO.Path.Combine(AppContext.BaseDirectory, "Templates"));
        var resolver = new TemplateResolver(catalog);
        var education = resolver.Resolve(new SiteOptions { TemplateKey = "education" });
        var software = resolver.Resolve(new SiteOptions { TemplateKey = "software" });
        foreach (var section in new[] { "experience", "projects" })
            Assert.NotEqual(new EditorView(software, section).SectionLabel, new EditorView(education, section).SectionLabel);

        var html = await owner.GetStringAsync(Path);

        var impact = Row(html, "Impact");
        Assert.Contains(">Fix<", impact);
        foreach (var section in new[] { "experience", "projects" })
        {
            var label = new EditorView(education, section).SectionLabel.ToLowerInvariant();
            Assert.Contains($"Edit {System.Net.WebUtility.HtmlEncode(label)}</a>", impact);
            Assert.DoesNotContain($"Edit {System.Net.WebUtility.HtmlEncode(new EditorView(software, section).SectionLabel.ToLowerInvariant())}</a>", impact);
        }
    }

    [Fact]
    public async Task SwitchingASectionOff_MakesItsCheckNotApplicable_AndTheScoreRescales()
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);
        var owner = await app.SignedInClientAsync();
        var before = await owner.GetStringAsync(Path);

        var saved = await SectionsFlow.SaveAsync(owner, SectionsFlow.Set("skills", enabled: false));
        Assert.True(saved.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK);
        var after = await owner.GetStringAsync(Path);

        Assert.Contains(">Pass<", Row(before, "Skills"));
        Assert.Contains(">Not applicable<", Row(after, "Skills"));
        Assert.Contains("Not applicable: the skills section is not on your CV.", Row(after, "Skills"));
        Assert.Contains("of 90 points", after);
        var link = Regex.Match(Row(after, "Skills"), @"<a [^>]*href=""(/admin/sections)""");
        Assert.True(link.Success, "a not-applicable row points to the Sections page");
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(link.Groups[1].Value)).StatusCode);
        Assert.DoesNotContain("<a ", Row(before, "Skills"));
    }

    [Fact]
    public async Task ThePageIsNotLinkedFromThePublicSite()
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);
        var anonymous = app.NewClient();

        foreach (var path in new[] { "/", "/cv", "/sitemap.xml" })
            Assert.DoesNotContain("/admin/cv", await anonymous.GetStringAsync(path));
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task ThePublicCvPage_ShowsNoScoreAtAll_ForEveryTemplate(string key)
    {
        using var app = new AdminApp();
        if (key == "software") await DemoSite.SeedAsync(app);
        else await DemoSite.ApplyStarterAsync(app, key);

        var html = await app.NewClient().GetStringAsync("/cv");

        Assert.DoesNotContain("ATS", html);
        Assert.DoesNotContain("<details", html);
        Assert.DoesNotContain("Rules ", html);
        Assert.DoesNotContain("quantified", html);
    }

    [Fact]
    public void NothingInTheApp_ReadsTheCommittedReport_OrNamesItsProvider()
    {
        var src = System.IO.Path.GetFullPath(System.IO.Path.Combine(TemplateDirs.Web, ".."));
        var offenders = new[] { System.IO.Path.Combine(src, "Portfolio.Web"), System.IO.Path.Combine(src, "Portfolio.Data") }
            .SelectMany(d => Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}") && !f.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}"))
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".cshtml") || f.EndsWith(".csproj") || f.EndsWith(".json"))
            .Where(f => File.ReadAllText(f).Contains("CvAtsReportProvider") || File.ReadAllText(f).Contains("ats-report.json"))
            .ToList();

        Assert.Empty(offenders);
        Assert.False(File.Exists(System.IO.Path.Combine(src, "Portfolio.Data", "Seed", "ats-report.json")));
    }

    [Fact]
    public async Task WhenTheContentCannotBeRead_ThePageSaysSo_AndShowsNoScore()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        Assert.Matches(@"<strong data-cv-score>\d+</strong>", await owner.GetStringAsync(Path)); // healthy: a score

        app.FailReadsOf = "Experiences";
        var html = await owner.GetStringAsync(Path);

        Assert.Contains("We could not read your content just now; try again", html);
        Assert.DoesNotContain("data-cv-score", html);
        Assert.DoesNotContain("data-check=", html);
        Assert.DoesNotContain("out of 100", html);

        app.FailReadsOf = null;
        Assert.Matches(@"<strong data-cv-score>\d+</strong>", await owner.GetStringAsync(Path)); // and it recovers
    }

    [Fact]
    public async Task TheMessages_UseTheTemplatesSectionWords_InEveryTemplate_WithTheSameRules()
    {
        using var education = new AdminApp();
        var teacher = await ContentFlow.BlankSiteAsync(education, "education");
        var html = await teacher.GetStringAsync(Path);

        var impact = Row(html, "Impact");
        Assert.Contains("teaching experience", impact);
        Assert.Contains("curriculum &amp; initiatives", impact);
        Assert.DoesNotContain("highlight/impact", impact);
        Assert.Contains("teaching skills", Row(html, "Skills"));

        using var software = new AdminApp();
        var dev = await ContentFlow.BlankSiteAsync(software);
        var neutral = Row(await dev.GetStringAsync(Path), "Impact");
        Assert.DoesNotContain("highlight/impact", neutral); // Software now reads "experience" and "work" in its own words too
        Assert.Contains("experience", neutral);
    }
}
