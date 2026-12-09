using Microsoft.Extensions.DependencyInjection;
using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Portfolio.Web.Tests.Templates;
using Xunit;

namespace Portfolio.Web.Tests.Services;

/// <summary>The owner's CV check: the scorer's report as rows with fix links, and the whole thing against a real database.</summary>
public class CvCheckServiceTests
{
    private static TemplateView Software() =>
        new TemplateResolver(new TemplateCatalog(Path.Combine(AppContext.BaseDirectory, "Templates"))).Resolve(new SiteOptions { TemplateKey = "software" });

    private static CvAtsRuleReport Report(params CvAtsFinding[] findings) => new(0, findings, 0, 100);

    private static CvCheckRow Row(CvCheckResult result, string category) => Assert.Single(result.Rows, r => r.Category == category);

    [Fact]
    public void Build_MapsPassFailAndNotApplicable_ToStatuses()
    {
        var result = CvCheckService.Build(Report(
            new CvAtsFinding("Contact", true, "ok"),
            new CvAtsFinding("Summary", false, "short"),
            new CvAtsFinding("Skills", false, "Not applicable: x", Applicable: false)), Software());

        Assert.Equal(CvCheckStatus.Pass, Row(result, "Contact").Status);
        Assert.Equal(CvCheckStatus.Fail, Row(result, "Summary").Status);
        Assert.Equal(CvCheckStatus.NotApplicable, Row(result, "Skills").Status);
        Assert.Equal(1, result.ToFix);
    }

    [Fact]
    public void Build_CarriesTheScoreAndPointsThrough()
    {
        var result = CvCheckService.Build(new CvAtsRuleReport(83, [], 75, 90), Software());

        Assert.Equal(83, result.Score);
        Assert.Equal(75, result.PointsEarned);
        Assert.Equal(90, result.PointsAvailable);
    }

    [Fact]
    public void AFailingProfileRule_LinksToTheProfileBasics()
    {
        var result = CvCheckService.Build(Report(
            new CvAtsFinding("Contact", false, "x"),
            new CvAtsFinding("Summary", false, "y")), Software());

        Assert.Equal([new CvCheckFix("Profile basics", "/admin/profile")], Row(result, "Contact").Fixes);
        Assert.Equal([new CvCheckFix("Profile basics", "/admin/profile")], Row(result, "Summary").Fixes);
    }

    [Theory]
    [InlineData("Experience", new[] { "experience" })]
    [InlineData("Dates", new[] { "experience" })]
    [InlineData("Impact", new[] { "experience", "projects" })]
    [InlineData("Length", new[] { "experience", "projects" })]
    [InlineData("Skills", new[] { "skills" })]
    [InlineData("Bonus", new[] { "certifications", "projects" })]
    public void AFailingContentRule_LinksToTheEditorsOfTheSectionsItReads_InTheTemplatesWording(string category, string[] sections)
    {
        var template = Software();

        var result = CvCheckService.Build(Report(new CvAtsFinding(category, false, "x")), template);

        Assert.Equal(
            sections.Select(s => new CvCheckFix(new EditorView(template, s).SectionLabel, "/admin/content/" + s)),
            Row(result, category).Fixes);
    }

    [Fact]
    public void APassingRow_HasNoFixLinks()
    {
        var result = CvCheckService.Build(Report(new CvAtsFinding("Skills", true, "ok")), Software());

        Assert.Empty(Row(result, "Skills").Fixes);
    }

    [Fact]
    public void ANotApplicableRow_PointsToTheSectionsPage_InTheTemplatesWording()
    {
        var template = Software();

        var result = CvCheckService.Build(Report(
            new CvAtsFinding("Experience", false, "Not applicable: x", Applicable: false)), template);

        var fix = Assert.Single(Row(result, "Experience").Fixes);
        Assert.Equal("/admin/sections", fix.Url);
        Assert.Equal(new EditorView(template, ProfileParts.Sections).Heading, fix.Label);
        Assert.Equal("Open " + fix.Label.ToLowerInvariant(), fix.LinkText);
    }

    [Fact]
    public void AFailingRow_LinksAreWorded_AsEditLinks()
    {
        var result = CvCheckService.Build(Report(new CvAtsFinding("Contact", false, "x")), Software());

        Assert.Equal("Edit profile basics", Assert.Single(Row(result, "Contact").Fixes).LinkText);
    }

    [Fact]
    public void AFixLink_IsLeftOut_ForASectionTheTemplateHasSwitchedOff()
    {
        var site = new SiteOptions { TemplateKey = "software", Sections = [new SectionOption { Key = "projects", Enabled = false }] };
        var template = new TemplateResolver(new TemplateCatalog(Path.Combine(AppContext.BaseDirectory, "Templates"))).Resolve(site);

        var result = CvCheckService.Build(Report(new CvAtsFinding("Impact", false, "x")), template);

        Assert.Equal(["/admin/content/experience"], Row(result, "Impact").Fixes.Select(f => f.Url));
    }

    // ---------------------------------------------------------------- against the database

    private static async Task<CvCheckResult> CheckAsync(AdminApp app)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CvCheckService>().CheckAsync();
    }

    [Fact]
    public async Task TheCheck_DescribesTheSitesOwnRows_NotTheDemoPersona()
    {
        using var app = new AdminApp();
        await DemoSite.ApplyStarterAsync(app, "education");
        int entries;
        using (var db = app.CreateDbContext()) entries = db.Experiences.Count();

        var result = await CheckAsync(app);

        var experience = Row(result, "Experience");
        Assert.Equal(CvCheckStatus.Pass, experience.Status);
        Assert.StartsWith($"{entries} entries under teaching experience", experience.Message);
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task EveryShippedTemplate_ProducesTheEightRows_AndAScoreInRange(string key)
    {
        using var app = new AdminApp();
        if (key == "software") await DemoSite.SeedAsync(app);
        else await DemoSite.ApplyStarterAsync(app, key);

        var result = await CheckAsync(app);

        Assert.Equal(["Contact", "Summary", "Experience", "Impact", "Length", "Skills", "Dates", "Bonus"], result.Rows.Select(r => r.Category));
        Assert.InRange(result.Score, 0, 100);
        Assert.InRange(result.PointsAvailable, 35, 100);
    }

    [Fact]
    public async Task TheSoftwareDemo_ScoresLikeTheOfflineToolDid()
    {
        // The committed report this phase replaces scored the demo persona 80/100 (Impact failing at 29%): the in-app check must agree.
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);

        var result = await CheckAsync(app);

        Assert.Equal(80, result.Score);
        Assert.Equal(CvCheckStatus.Fail, Row(result, "Impact").Status);
    }
}
