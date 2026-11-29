using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Portfolio.Data.Entities;
using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using QuestPDF.Fluent;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>What visitors get on /cv and /cv.pdf: the template's section order, wording and accent.</summary>
public class CvOutputTests
{
    private static string TemplatesDir => Path.Combine(AppContext.BaseDirectory, "Templates");

    static CvOutputTests()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        PdfFonts.Configure();
    }

    // ---------------------------------------------------------------- /cv (HTML)

    /// <summary>The template's sample content. Software has no starter file (its content is the demo persona in the seed), so it is seeded instead.</summary>
    internal static async Task ApplyContentAsync(AdminApp app, string key)
    {
        if (key == "software") await DemoSite.SeedAsync(app);
        else await DemoSite.ApplyStarterAsync(app, key);
    }

    private static string HeadingOf(CvCopy cv, string key) => key switch
    {
        "experience" => cv.ExperienceHeading,
        "skills" => cv.SkillsHeading,
        "projects" => cv.ProjectsHeading,
        _ => cv.CertificationsHeading,
    };

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task TheCvPage_ListsItsSectionsInTheTemplatesOrder_WithItsHeadings(string key)
    {
        using var app = new AdminApp();
        await ApplyContentAsync(app, key);
        var cv = new TemplateCatalog(TemplatesDir).Get(key).Copy.Cv;

        var html = await app.NewClient().GetStringAsync("/cv");

        var positions = CvManifestTests.Expected[key].Order
            .Select(k => (Key: k, At: html.IndexOf($">{TemplateView.Text(HeadingOf(cv, k))}</h2>", StringComparison.Ordinal))).ToList();
        Assert.All(positions, p => Assert.True(p.At >= 0, $"{key}: the {p.Key} heading is missing from /cv."));
        Assert.Equal(positions.Select(p => p.At).OrderBy(x => x), positions.Select(p => p.At));
        Assert.Equal(CvManifestTests.Expected[key].Order.Length, Regex.Matches(html, "<h2 class=\"mt-12 text-xl\">").Count);
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task TheCvPage_PrintsTheTemplatesCertificationStatusWords_NotTheEnumNames(string key)
    {
        using var app = new AdminApp();
        await ApplyContentAsync(app, key);
        var words = new TemplateCatalog(TemplatesDir).Get(key).Copy.Certifications;
        List<Certification> certs;
        using (var db = app.CreateDbContext()) certs = db.Certifications.ToList();

        var html = WebUtility.HtmlDecode(await app.NewClient().GetStringAsync("/cv")); // Razor encodes apostrophes and typographic marks; compare the words, not the entities

        Assert.NotEmpty(certs);
        foreach (var c in certs)
        {
            var word = c.Status switch { CertificationStatus.Earned => words.StatusEarned, CertificationStatus.InProgress => words.StatusInProgress, _ => words.StatusPlanned };
            Assert.Contains($"{c.Issuer} ({word})", html);
        }
        Assert.DoesNotContain("(InProgress)", html);
    }

    [Fact]
    public async Task AnOwnerPickedAccent_StylesTheCvPage_ThroughTheSameVariablesAsEveryPage()
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app); // software has no starter file: its content is the demo persona
        await app.Services.GetRequiredService<ISiteProfileProvider>().GetAsync(); // the first read saves the profile row that the configuration describes
        using (var db = app.CreateDbContext())
        {
            db.SiteProfiles.Single().AccentColor = "rose";
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();
        var css = new TemplateResolver(new TemplateCatalog(TemplatesDir)).Resolve(new SiteOptions { TemplateKey = "software", AccentColor = "rose" }).AccentStyle!;

        var html = await app.NewClient().GetStringAsync("/cv");

        Assert.Contains(css, html);
    }

    // ---------------------------------------------------------------- /cv.pdf

    private static CvData Data(IReadOnlyList<string>? order = null, string? accent = null) => new(
        "Casey Morgan", "Specialist", "A short summary.", new[] { "casey@owner.example" },
        new List<Experience> { new() { Company = "Example Co", Title = "Lead", Start = "2020", End = "2024", Summary = "Ran the place." } },
        new[] { new Skill { Name = "Planning", Group = "Core" } }.GroupBy(s => s.Group).ToList(),
        new List<Project> { new() { Title = "Rota", Slug = "rota", Summary = "A rota." } },
        new List<Certification> { new() { Name = "Cert", Issuer = "Body", Status = CertificationStatus.Earned } },
        "https://owner.example", null, order, accent);

    /// <summary>The PDF with its creation time masked: QuestPDF stamps the time of rendering, so two renders a second apart differ in that field alone.</summary>
    private static string Mask(byte[] pdf) => Regex.Replace(Encoding.Latin1.GetString(pdf), @"D:\d{14}[^)]*\)", "D:X)");

    private static string Pdf(CvData data) => Mask(new CvDocument(data).GeneratePdf());

    /// <summary>Full content: highlight lines and impact lines, which print the "▸" marker that a host without the right fonts cannot draw.</summary>
    internal static CvData FullData(CvPdfStyle? style = null, string? accent = null) => Data(accent: accent) with
    {
        Contacts = new[] { "casey@owner.example", "+44 20 7946 0000" },
        Experience = new List<Experience>
        {
            new() { Company = "Example Co", Title = "Lead", Start = "2020", End = "2024", Summary = "Ran the place.", Highlights = new List<string> { "Cut costs by 20% in a year" } },
        },
        Projects = new List<Project>
        {
            new() { Title = "Rota", Slug = "rota", Summary = "A rota.", Impact = new List<string> { "9 sites", "40% faster" } },
        },
        Style = style,
    };

    [Fact]
    public void ThePdf_WithNoStyle_IsThePdfOfTheShowcasePreset()
    {
        Assert.Equal(Pdf(FullData(CvPdfStyle.Showcase)), Pdf(FullData()));
    }

    [Fact]
    public void ThePdfs_OfTheFourArchetypes_AreAllDifferent_ForTheSameContent()
    {
        var pdfs = new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results }
            .Select(s => Pdf(FullData(s))).ToList();

        Assert.Equal(4, pdfs.Distinct().Count());
    }

    [Fact]
    public void EveryParameterOfTheStyle_ChangesThePdf()
    {
        var baseline = Pdf(FullData(CvPdfStyle.Showcase));
        var variants = new Dictionary<string, CvPdfStyle>
        {
            ["header"] = CvPdfStyle.Showcase with { Header = CvHeader.Banded },
            ["scale compact"] = CvPdfStyle.Showcase with { Scale = CvScale.Compact },
            ["scale airy"] = CvPdfStyle.Showcase with { Scale = CvScale.Airy },
            ["heading plain"] = CvPdfStyle.Showcase with { Heading = CvHeading.Plain },
            ["heading block"] = CvPdfStyle.Showcase with { Heading = CvHeading.Block },
            ["marker dot"] = CvPdfStyle.Showcase with { Marker = "•" },
            ["marker dash"] = CvPdfStyle.Showcase with { Marker = "–" },
            ["contacts stacked"] = CvPdfStyle.Showcase with { Contacts = CvContacts.Stacked },
        };

        foreach (var (name, style) in variants)
            Assert.True(baseline != Pdf(FullData(style)), $"{name} does not change the PDF"); // a parameter the renderer ignores would pass here as equal
    }

    [Fact]
    public void EveryPreset_StillFollowsTheSectionOrder_AndTheAccent()
    {
        foreach (var style in new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results })
        {
            var a = FullData(style, "#115e59") with { SectionOrder = new[] { "experience", "projects" } };
            var b = a with { SectionOrder = new[] { "projects", "experience" } };
            Assert.NotEqual(Pdf(a), Pdf(b));
            Assert.NotEqual(Pdf(a), Pdf(a with { Accent = "#92400e" }));
        }
    }

    [Fact]
    public void TheShareImage_RendersWithTheBundledFont()
    {
        var png = OgImage.Generate("Casey Morgan", "Specialist", "OWNER.EXAMPLE", "A short tagline", OgStyle.Showcase, "#60A5FA");

        Assert.True(png.Length > 1000);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task TheServedPdf_RendersForEveryTemplate_WithItsSampleContent(string key)
    {
        using var app = new AdminApp();
        await ApplyContentAsync(app, key);

        var response = await app.NewClient().GetAsync("/cv.pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("%PDF", Encoding.Latin1.GetString(bytes, 0, 4));
    }

    private static string TextOf(byte[] pdf)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return string.Join("\n", doc.GetPages().Select(p => p.Text));
    }

    /// <summary>One template per archetype: showcase, credentials, gallery, results.</summary>
    [Theory]
    [InlineData("software")]
    [InlineData("healthcare")]
    [InlineData("design-ux")]
    [InlineData("finance-accounting")]
    public async Task TheServedPdfText_ListsTheTemplatesHeadingsInOrder(string key)
    {
        using var app = new AdminApp();
        await ApplyContentAsync(app, key);
        var cv = new TemplateCatalog(TemplatesDir).Get(key).Copy.Cv;

        var text = TextOf(await app.NewClient().GetByteArrayAsync("/cv.pdf"));

        // Each heading must be found at or after the previous one: the sections come out in the template's order, as real text.
        var from = 0;
        foreach (var section in CvManifestTests.Expected[key].Order)
        {
            var heading = HeadingOf(cv, section);
            var at = text.IndexOf(heading, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"{key}: '{heading}' not found in the PDF text after position {from}.");
            from = at + heading.Length;
        }
    }

    [Fact]
    public void ThePdfText_HoldsTheImpactMarkerAsText_ForEveryPreset()
    {
        foreach (var style in new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results })
            Assert.Contains($"{style.Marker}  9 sites", TextOf(new CvDocument(FullData(style)).GeneratePdf()).Replace(' ', ' '));
    }

    [Fact]
    public void ThePdf_WithNoOrderAndNoAccent_IsThePdfOfTodaysDefaults()
    {
        Assert.Equal(Pdf(Data(CvSections.Default, CvSections.DefaultAccent)), Pdf(Data()));
    }

    [Fact]
    public void ThePdf_FollowsTheSectionOrder()
    {
        var experienceFirst = Pdf(Data(new[] { "experience", "skills", "projects", "certifications" }));
        var certificationsFirst = Pdf(Data(new[] { "certifications", "projects", "skills", "experience" }));

        Assert.NotEqual(experienceFirst, certificationsFirst);
        Assert.Equal(certificationsFirst, Pdf(Data(new[] { "certifications", "projects", "skills", "experience" })));
    }

    [Fact]
    public void ThePdf_LeavesOutASectionThatIsNotInTheOrder()
    {
        Assert.NotEqual(Pdf(Data(new[] { "experience", "skills" })), Pdf(Data(new[] { "experience" })));
        Assert.NotEqual(Pdf(Data(new[] { "experience" })), Pdf(Data(Array.Empty<string>())));
    }

    [Theory]
    [InlineData("experience")]
    [InlineData("skills")]
    [InlineData("projects")]
    [InlineData("certifications")]
    public void ThePdf_DrawsEachSectionKeyAsItsOwnSection(string key)
    {
        // The order names one section, over full content ...
        var named = Pdf(Data(new[] { key }));
        // ... must draw what a CV holding only that section's content draws in the default order.
        var full = Data();
        var onlyThat = full with
        {
            Experience = key == "experience" ? full.Experience : new List<Experience>(),
            SkillGroups = key == "skills" ? full.SkillGroups : new List<IGrouping<string, Skill>>(),
            Projects = key == "projects" ? full.Projects : new List<Project>(),
            Certifications = key == "certifications" ? full.Certifications : new List<Certification>(),
        };

        Assert.Equal(Pdf(onlyThat), named);
        Assert.NotEqual(Pdf(Data(Array.Empty<string>())), named); // the section drew something
    }

    [Fact]
    public void ThePdf_UsesTheAccentOfTheData()
    {
        var teal = Pdf(Data(accent: "#115e59"));
        var brown = Pdf(Data(accent: "#92400e"));

        Assert.NotEqual(teal, brown);
        Assert.NotEqual(teal, Pdf(Data())); // not the default blue
        Assert.Equal(teal, Pdf(Data(accent: "#115e59")));
    }

    [Fact]
    public async Task TheServedPdf_FollowsTheOwnersAccentPick_OnceTheProfileIsSaved()
    {
        // A blank site: no experience highlights or impact lines, so no "▸" glyph (the test host's known font gap).
        using var app = new AdminApp();
        await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var before = Mask(await visitor.GetByteArrayAsync("/cv.pdf"));
        Assert.Equal(before, Mask(await visitor.GetByteArrayAsync("/cv.pdf"))); // unchanged profile: same document

        using (var db = app.CreateDbContext())
        {
            db.SiteProfiles.Single().AccentColor = "rose";
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();
        var after = Mask(await visitor.GetByteArrayAsync("/cv.pdf"));

        Assert.NotEqual(before, after);
    }
}
