using System.Net;
using System.Text;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using QuestPDF.Fluent;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>Defines the collection that runs alone: QuestPDF's glyph checking is a process-wide setting, and booting a host
/// (any test class) resets it to off. Nothing may run beside a test that turns it on.</summary>
[CollectionDefinition("QuestPdfGlobals", DisableParallelization = true)]
public class QuestPdfGlobalsCollection;

/// <summary>The CV PDF with QuestPDF's glyph checking on, so a character the bundled fonts lack fails the test.
/// At runtime the check is off (an owner's text in another script must not return HTTP 500).</summary>
[Collection("QuestPdfGlobals")]
public class CvPdfGlyphTests
{
    static CvPdfGlyphTests()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        PdfFonts.Configure();
    }

    [Fact]
    public void ThePdf_RendersWithTheBundledFonts_ForEveryPreset_WithGlyphCheckingOn()
    {
        var previous = QuestPDF.Settings.ThrowOnMissingTextGlyphs;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true; // here a missing glyph must fail
        try
        {
            foreach (var style in new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results })
            {
                var bytes = new CvDocument(CvOutputTests.FullData(style)).GeneratePdf();
                Assert.Equal("%PDF", Encoding.Latin1.GetString(bytes, 0, 4));
            }
        }
        finally { QuestPDF.Settings.ThrowOnMissingTextGlyphs = previous; }
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task TheServedPdf_RendersForEveryTemplate_WithItsSampleContent_WithGlyphCheckingOn(string key)
    {
        using var app = new AdminApp();
        await CvOutputTests.ApplyContentAsync(app, key);

        var previous = QuestPDF.Settings.ThrowOnMissingTextGlyphs;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true; // after the boot, which resets it to off
        try
        {
            var response = await app.NewClient().GetAsync("/cv.pdf");
            var bytes = await response.Content.ReadAsByteArrayAsync();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("%PDF", Encoding.Latin1.GetString(bytes, 0, 4));
        }
        finally { QuestPDF.Settings.ThrowOnMissingTextGlyphs = previous; }
    }
}
