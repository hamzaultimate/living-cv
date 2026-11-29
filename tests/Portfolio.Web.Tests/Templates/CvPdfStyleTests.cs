using Portfolio.Web.Services;
using Portfolio.Web.Tests.Services;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The four CV PDF presets, one per layout archetype.</summary>
public class CvPdfStyleTests
{
    private static readonly CvPdfStyle[] All = [CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results];

    private static int Differences(CvPdfStyle a, CvPdfStyle b) =>
        new[] { a.Header != b.Header, a.Scale != b.Scale, a.Heading != b.Heading, a.Marker != b.Marker, a.Contacts != b.Contacts }.Count(x => x);

    [Fact]
    public void For_GivesEachKnownArchetypeItsOwnPreset()
    {
        Assert.Equal(CvPdfStyle.Showcase, CvPdfStyle.For(Archetypes.Showcase));
        Assert.Equal(CvPdfStyle.Credentials, CvPdfStyle.For(Archetypes.Credentials));
        Assert.Equal(CvPdfStyle.Gallery, CvPdfStyle.For(Archetypes.Gallery));
        Assert.Equal(CvPdfStyle.Results, CvPdfStyle.For(Archetypes.Results));
        Assert.Equal(Archetypes.Known.Count, All.Length); // a new archetype needs a preset and a line above
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-archetype")]
    public void For_FallsBackToShowcase_ForAnythingElse(string? archetype)
    {
        Assert.Equal(CvPdfStyle.Showcase, CvPdfStyle.For(archetype));
    }

    [Fact]
    public void Showcase_IsTodaysLook()
    {
        Assert.Equal(new CvPdfStyle(CvHeader.Stacked, CvScale.Regular, CvHeading.Ruled, "▸", CvContacts.Line), CvPdfStyle.Showcase);
        Assert.Equal(10f, CvPdfStyle.Showcase.Size(10f));
        Assert.Equal(12f, CvPdfStyle.Showcase.SectionGap);
    }

    [Fact]
    public void TheFourPresets_AreAllDifferent()
    {
        Assert.Equal(4, All.Distinct().Count());
    }

    [Fact]
    public void EveryOtherPreset_DiffersFromShowcase_InAtLeastTwoParameters()
    {
        foreach (var style in All.Skip(1))
            Assert.True(Differences(style, CvPdfStyle.Showcase) >= 2, $"{style} is too close to Showcase.");
    }

    [Fact]
    public void EveryPresetMarker_IsOneOfTheListedMarkers_AndIsInAFontTheDocumentUses()
    {
        foreach (var style in All)
        {
            Assert.Contains(style.Marker, CvPdfStyle.Markers);
            var inBody = PdfFontsTests.HasEveryGlyph("Inter-Regular.ttf", style.Marker);
            var inSymbols = PdfFontsTests.HasEveryGlyph("CvSymbols-Regular.ttf", style.Marker);
            Assert.True(inBody || inSymbols, $"No bundled font has the marker '{style.Marker}'.");
        }
    }

    [Fact]
    public void TheScale_ChangesSizeAndSpacing_AndRegularChangesNothing()
    {
        var compact = CvPdfStyle.Showcase with { Scale = CvScale.Compact };
        var airy = CvPdfStyle.Showcase with { Scale = CvScale.Airy };

        Assert.True(compact.Size(10f) < 10f && compact.SectionGap < 12f);
        Assert.True(airy.Size(10f) > 10f && airy.SectionGap > 12f);
    }
}
