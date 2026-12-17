using Microsoft.Extensions.DependencyInjection;
using Portfolio.Data.Entities;
using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Portfolio.Web.Tests.Templates;
using Xunit;

namespace Portfolio.Web.Tests.Services;

/// <summary>The "Characters" rule of the owner's CV check: it names the stored fields with text the bundled PDF fonts cannot draw, and says nothing otherwise.</summary>
public class CvScriptCheckTests
{
    private static TemplateView Template(string key = "software", SiteOptions? site = null) =>
        new TemplateResolver(new TemplateCatalog(Path.Combine(AppContext.BaseDirectory, "Templates"))).Resolve(site ?? new SiteOptions { TemplateKey = key });

    private static CvData Latin(IReadOnlyList<string>? order = null) => new(
        "Casey Morgan", "Staff Engineer", "Café-grade reliability: Ελληνικά and Русский are drawn too, as are €, £, ▸ and “curly quotes” … – —.",
        ["casey@owner.example", "+44 20 7946 0000"],
        [new Experience { Company = "Zażółć Ltd", Title = "Lead", Start = "Mar 2020", End = "2024", Summary = "Ran the place.", Highlights = ["Cut costs by 20%"] }],
        new[] { new Skill { Name = "Planning", Group = "Core" } }.GroupBy(s => s.Group).ToList(),
        [new Project { Title = "Rota", Slug = "rota", Summary = "A rota.", Impact = ["9 sites"] }],
        [new Certification { Name = "Cert", Issuer = "Body", Status = CertificationStatus.Earned }],
        "https://owner.example", null, order);

    private static IReadOnlyList<UnsupportedText> Find(CvData data, SiteOptions? site = null) =>
        CvScriptCheck.Find(data, site ?? new SiteOptions(), Template());

    private static UnsupportedText Field(IReadOnlyList<UnsupportedText> found, string field) => Assert.Single(found, f => f.Field == field);

    // ---------------------------------------------------------------- quiet

    [Fact]
    public void ALatinGreekCyrillicProfile_WithTheSymbolsTheCvPrints_RaisesNothing()
    {
        var found = Find(Latin());

        Assert.Empty(found);
        Assert.Null(CvScriptCheck.Row(found));
    }

    [Fact]
    public void ChineseAndKanaTheFallbackFontDraws_RaiseNothing()
    {
        var data = Latin() with { Name = "张伟", Title = "软件工程师", Summary = "こんにちは、世界。「引用」，全角！" };

        Assert.Empty(Find(data));
    }

    [Fact]
    public void LineBreaks_ZeroWidthJoinersAndVariationSelectors_AreNotCharactersToDraw()
    {
        var data = Latin() with { Summary = "Line one.\nLine two.\t​‍️ and a no-break space." };

        Assert.Empty(Find(data));
    }

    [Fact]
    public void AnUnsupportedField_OfASectionNotOnTheCv_IsNotListed()
    {
        var data = Latin(order: [SectionRegistry.Skills]) with
        {
            Experience = [new Experience { Company = "삼성", Title = "Lead", Start = "2020", Summary = "x" }],
        };

        Assert.Empty(Find(data));
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task EveryShippedTemplatesSampleContent_RaisesNothing(string key)
    {
        using var app = new AdminApp();
        await CvOutputTests.ApplyContentAsync(app, key);

        var result = await CheckAsync(app);

        Assert.DoesNotContain(result.Rows, r => r.Category == CvScriptCheck.Category);
        Assert.Equal(8, result.Rows.Count);
    }

    // ---------------------------------------------------------------- fires

    [Fact]
    public void Text_InScriptsNoBundledFontCovers_IsListedFieldByField_WithTheCharacters()
    {
        var data = Latin() with
        {
            Name = "محمد Ali",                       // Arabic
            Title = "מהנדס תוכנה",                  // Hebrew
            Summary = "วิศวกรซอฟต์แวร์ with a rocket 🚀 and a 🚀 again", // Thai, emoji (outside the BMP, listed once)
            Experience = [new Experience { Company = "삼성", Title = "Lead", Start = "2020", Summary = "x", Highlights = ["Cut costs by 20%"] }], // Hangul
            Projects = [new Project { Title = "Rota 龘", Slug = "rota", Summary = "A rota.", Impact = ["9 sites"] }], // a rare hanzi outside the subset
        };

        var found = Find(data);

        Assert.Equal(["م", "ح", "د"], Field(found, "Full name").Characters);          // distinct, in order of first appearance; "Ali" is drawn
        Assert.Equal(["מ", "ה", "נ", "ד", "ס", "ת", "ו", "כ"], Field(found, "Role line").Characters);
        Assert.Equal(["ว", "ศ", "ก", "ร", "ซ", "อ", "ฟ", "ต", "แ"], Field(found, "Summary").Characters.Where(c => c != "🚀" && !"ิ์ั".Contains(c)).ToList()); // the Thai, minus its combining marks
        Assert.Single(Field(found, "Summary").Characters, c => c == "🚀");               // an emoji outside the BMP is one entry, listed once
        Assert.Equal(["삼", "성"], Field(found, "Experience: company").Characters);
        var projects = new EditorView(Template(), SectionRegistry.Projects).SectionLabel;
        Assert.Equal(["龘"], Field(found, $"{projects}: title").Characters);
        Assert.Equal(5, found.Count);                                                  // nothing else is listed: "Cut costs by 20%", "Rota", "9 sites" are drawn
    }

    [Fact]
    public void AField_WithOnlyDrawableText_IsNotListed_NextToOneThatIsNot()
    {
        var found = Find(Latin() with { Title = "מהנדס" });

        Assert.Equal("Role line", Assert.Single(found).Field);
    }

    [Fact]
    public void TheHeadlineOnTheShareImage_IsChecked_UnderTheTemplatesNameForThatPage()
    {
        var site = new SiteOptions { TemplateKey = "software", Hero = new HeroOptions { Headline = "ينشئ أنظمة", HeadlineAccent = "calm" } };
        var template = Template(site: site);

        var found = CvScriptCheck.Find(Latin(), site, template);

        var hero = Assert.Single(found);
        Assert.Equal(new EditorView(template, ProfileParts.Hero).Heading, hero.Field);
        Assert.Equal("/admin/profile/hero", hero.Fix.Url);
    }

    [Fact]
    public void ASectionIsNamedInTheTemplatesWords_AndLinksToItsEditor()
    {
        var data = Latin() with { Experience = [new Experience { Company = "삼성", Title = "Lead", Start = "2020", Summary = "x" }] };
        var template = Template("healthcare");

        var found = CvScriptCheck.Find(data, new SiteOptions { TemplateKey = "healthcare" }, template);

        var label = new EditorView(template, SectionRegistry.Experience).SectionLabel;
        var item = Assert.Single(found);
        Assert.Equal($"{label}: company", item.Field);
        Assert.Equal(new CvCheckFix(label, "/admin/content/experience"), item.Fix);
    }

    // ---------------------------------------------------------------- the row

    [Fact]
    public void TheRow_NamesEveryField_WithItsCharacters_AndLinksToEachEditorOnce()
    {
        var data = Latin() with
        {
            Name = "محمد",
            Summary = "สวัสดี",
            Experience = [new Experience { Company = "삼성", Title = "Lead", Start = "2020", Summary = "x" }],
        };

        var row = CvScriptCheck.Row(Find(data))!;

        Assert.Equal(CvScriptCheck.Category, row.Category);
        Assert.Equal(CvCheckStatus.Fail, row.Status);
        Assert.StartsWith("3 fields have characters", row.Message);
        Assert.Contains("Full name (", row.Message);
        Assert.Contains("Summary (", row.Message);
        Assert.Contains("Experience: company (삼성)", row.Message);
        Assert.Equal(["/admin/profile", "/admin/content/experience"], row.Fixes.Select(f => f.Url));
    }

    [Fact]
    public void ALongRunOfCharacters_IsCutAfterSix_WithAnEllipsis()
    {
        var row = CvScriptCheck.Row(Find(Latin() with { Name = "אבגדהוזחט" }))!;

        Assert.Contains("(אבגדהו…)", row.Message);
    }

    [Fact]
    public void TheRow_IsAddedAfterTheScoredRows_AndChangesNeitherScoreNorPoints_ButCountsAsOneToFix()
    {
        var report = new CvAtsRuleReport(83, [new CvAtsFinding("Contact", true, "ok")], 75, 90);
        var without = CvCheckService.Build(report, Template());

        var with = CvCheckService.Build(report, Template(), Find(Latin() with { Name = "محمد" }));

        Assert.Equal(["Contact", "Characters"], with.Rows.Select(r => r.Category));
        Assert.Equal((without.Score, without.PointsEarned, without.PointsAvailable), (with.Score, with.PointsEarned, with.PointsAvailable));
        Assert.Equal(without.ToFix + 1, with.ToFix);
        Assert.Equal(without.Rows, with.Rows.Take(1));
    }

    [Fact]
    public void WithNothingToReport_BuildReturnsExactlyTheScoredRows()
    {
        var report = new CvAtsRuleReport(83, [new CvAtsFinding("Contact", true, "ok")], 75, 90);

        Assert.Equal(CvCheckService.Build(report, Template()).Rows, CvCheckService.Build(report, Template(), Find(Latin())).Rows);
    }

    // ---------------------------------------------------------------- against the database

    private static async Task<CvCheckResult> CheckAsync(AdminApp app)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CvCheckService>().CheckAsync();
    }

    [Fact]
    public async Task AStoredProfileAndEntryInUnsupportedScripts_AreListed_AndTheScoreIsTheSameAsBefore()
    {
        using var app = new AdminApp();
        await DemoSite.ApplyStarterAsync(app, "education");
        var before = await CheckAsync(app);
        Assert.DoesNotContain(before.Rows, r => r.Category == CvScriptCheck.Category);

        using (var db = app.CreateDbContext())
        {
            db.SiteProfiles.Single().OwnerName = "محمد الأحمد";
            db.Experiences.OrderBy(e => e.SortOrder).First().Company = "삼성전자";
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();

        var after = await CheckAsync(app);

        var row = Assert.Single(after.Rows, r => r.Category == CvScriptCheck.Category);
        Assert.Equal(CvCheckStatus.Fail, row.Status);
        Assert.Contains("Full name (", row.Message);
        Assert.Contains(": company (", row.Message);
        Assert.Contains("/admin/profile", row.Fixes.Select(f => f.Url));
        Assert.Equal((before.Score, before.PointsEarned, before.PointsAvailable), (after.Score, after.PointsEarned, after.PointsAvailable));
        Assert.Equal(before.ToFix + 1, after.ToFix);
    }
}
